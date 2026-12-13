using System.Diagnostics;
using Polyphonic.Core;

namespace Polyphonic.Native;

/// <summary>
/// Central runtime orchestrator connecting input capture, VoicingEngine, StrumScheduler,
/// NativePerformanceBridge (Mode A &amp; Mode B network leg), and LocalPolyphonicAudioEngine (Mode B local leg).
/// </summary>
public sealed class DispatchCoordinator : IDispatchController
{
    private const int KeyboardVoiceChannel = 1;

    private readonly Configuration configuration;
    private readonly VoicingEngine voicingEngine = new();
    private readonly StrumScheduler scheduler = new();
    private readonly InputCaptureService inputCapture;
    private readonly bool[] heldStringKeys = new bool[PitchConstants.StringCount];
    private readonly HashSet<int> heldKeyboardNotes = [];
    private readonly Dictionary<int, double> pendingKeyboardStops = [];

    private SongPreset activePreset;
    private double lastUpdateMs;
    private double lastPluginDispatchMs;
    private double lastPruneMs;
    private int lastSentToneIndex = -1;
    private bool strumKeyHeld;
    private bool wasPerforming;
    private bool clientEventsHooked;
    private bool disposed;

    public DispatchCoordinator(Configuration configuration)
        : this(
            configuration,
            new NativePerformanceBridge(),
            new CompositeLocalAudioEngine(configuration.LocalAudioBackend, configuration.SyncCustomAudioWithGameVolume))
    {
    }

    public DispatchCoordinator(
        Configuration configuration,
        INativePerformanceBridge nativeBridge,
        ILocalAudioEngine localAudio)
    {
        this.configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        this.configuration.Sanitize();

        this.NativeBridge = nativeBridge ?? throw new ArgumentNullException(nameof(nativeBridge));
        this.LocalAudio = localAudio ?? throw new ArgumentNullException(nameof(localAudio));
        this.LocalAudio.MaxPolyphonyVoices = this.configuration.MaxPolyphonyVoices;
        this.MidiSequencer.UnlockExtendedRange = this.configuration.UnlockExtendedLocalRange;

        this.activePreset = ResolveConfiguredPreset();
        this.inputCapture = new InputCaptureService(this.configuration, this);

        HookClientEvents();
        RefreshVoicing();
    }

    public event Action<bool>? PerformingChanged;
    public event Action<PlayMode>? PlayModeChanged;

    public PerformanceRuntimeState RuntimeState { get; } = new();
    public INativePerformanceBridge NativeBridge { get; }
    public ILocalAudioEngine LocalAudio { get; }
    public SongPreset ActivePreset => this.activePreset;
    public MidiSequencer MidiSequencer { get; } = new();

    public void SelectPreset(string title)
    {
        if (this.disposed)
            return;

        var match = this.configuration.Presets.FirstOrDefault(
            p => string.Equals(p.Title, title, StringComparison.OrdinalIgnoreCase));

        if (match == null)
            return;

        this.activePreset = match;
        this.configuration.SelectedPresetName = match.Title;
        this.configuration.Capo = Math.Clamp(match.Capo, -12, 24);
        this.configuration.RegisterMode = match.RegisterMode;
        this.configuration.OutOfRangePolicy = match.OutOfRangePolicy;
        this.configuration.NetworkStrumIntervalMs = Math.Clamp(match.NetworkStrumIntervalMs, 50, 250);
        this.configuration.LocalStrumDelayMs = Math.Clamp(match.LocalStrumDelayMs, 0, 150);
        this.configuration.UpStrumStringCount = Math.Clamp(match.UpStrumStringCount, 3, 6);
        if (match.InstrumentRowId != 0)
            this.configuration.SelectedInstrumentRowId = match.InstrumentRowId;

        this.RuntimeState.ActivePageIndex = 0;
        this.RuntimeState.ActiveSlotIndex = 0;
        RefreshVoicing();
    }

    public void SelectPage(int pageIndex)
    {
        if (this.disposed)
            return;

        var prevChord = this.RuntimeState.LastResolvedChord;
        var count = Math.Max(1, this.activePreset.Pages.Count);
        var wrapped = ((pageIndex % count) + count) % count;
        var changed = this.RuntimeState.ActivePageIndex != wrapped;
        this.RuntimeState.ActivePageIndex = wrapped;

        var slotCount = this.activePreset.Pages[wrapped].Slots.Count;
        if (slotCount > 0 && this.RuntimeState.ActiveSlotIndex >= slotCount)
            this.RuntimeState.ActiveSlotIndex = 0;

        RefreshVoicing();
        var nextChord = this.RuntimeState.LastResolvedChord;

        if (changed && this.configuration.SustainMode != SustainMode.FixedGate)
            this.HandleChordTransition(prevChord, nextChord);
    }

    public void SelectChordSlot(int slotIndex, bool triggerOnly = false)
    {
        if (this.disposed)
            return;

        var page = GetActivePage();
        if (page == null || page.Slots.Count == 0)
            return;

        var prevChord = this.RuntimeState.LastResolvedChord;
        var clamped = Math.Clamp(slotIndex, 0, page.Slots.Count - 1);
        var changed = this.RuntimeState.ActiveSlotIndex != clamped;
        this.RuntimeState.ActiveSlotIndex = clamped;

        RefreshVoicing();
        var nextChord = this.RuntimeState.LastResolvedChord;

        if (changed && this.configuration.SustainMode != SustainMode.FixedGate)
            this.HandleChordTransition(prevChord, nextChord);

        if (triggerOnly)
            TriggerStrum(StrumDirection.Down);
    }

    private void HandleChordTransition(ResolvedChord? prevChord, ResolvedChord? nextChord)
    {
        switch (this.configuration.ChordTransition)
        {
            case ChordTransitionMode.ImmediateDamp:
                this.TriggerSoftDamp();
                break;

            case ChordTransitionMode.SoftCrossfade:
                var legatoFadeMs = (uint)Math.Clamp(Math.Max(this.configuration.ReleaseFadeMs * 2, 420), 250, 1500);
                for (var i = 0; i < PitchConstants.StringCount; i++)
                {
                    if (prevChord is not null &&
                        nextChord is not null &&
                        !prevChord.Strings[i].IsMuted &&
                        !nextChord.Strings[i].IsMuted &&
                        prevChord.Strings[i].MappedMidi == nextChord.Strings[i].MappedMidi)
                    {
                        continue;
                    }

                    this.LocalAudio.StopStringVoice(i, legatoFadeMs);
                }
                break;

            default:
                // Seamless: allow the sounding chord to carry naturally until the next strum or mute.
                break;
        }
    }

    public void SetModifiers(ChordQualityModifier modifiers)
    {
        if (this.disposed)
            return;

        if (this.RuntimeState.ActiveModifiers == modifiers)
            return;

        this.RuntimeState.ActiveModifiers = modifiers;
        RefreshVoicing();
    }

    public void SetHammerOn(int semitones)
    {
        if (this.disposed)
            return;

        var clamped = Math.Clamp(semitones, 0, 3);
        if (this.RuntimeState.HammerOnSemitones == clamped)
            return;

        this.RuntimeState.HammerOnSemitones = clamped;
        RefreshVoicing();
    }

    public void TriggerPluck(int stringIndex, bool holdControlled = false, double localDelayOffsetMs = 0.0)
    {
        if (this.disposed)
            return;

        if (stringIndex is < 0 or >= PitchConstants.StringCount)
            return;

        var chord = this.RuntimeState.LastResolvedChord;
        if (chord == null)
        {
            RefreshVoicing();
            chord = this.RuntimeState.LastResolvedChord;
        }

        if (chord == null)
            return;

        var str = chord.Strings[stringIndex];
        if (str.IsMuted || str.MappedMidi < 0 || str.MappedMidi >= PitchConstants.MidiNoteCount)
            return;

        var nowMs = GetCurrentClockMs();
        var toneIndex = GetActiveToneIndex();
        var holdUntilRelease = this.configuration.SustainMode switch
        {
            SustainMode.LetRing => true,
            SustainMode.HoldToSustain => holdControlled,
            _ => false,
        };
        var maxSustainMs = this.configuration.SustainMode == SustainMode.LetRing && !holdControlled
            ? this.GetEffectiveLetRingMs()
            : this.configuration.MaxSustainMs;

        if (holdControlled)
            this.heldStringKeys[stringIndex] = true;

        var sendNet = this.NativeBridge.IsPerforming &&
                      (this.configuration.FretSendToNetwork || this.configuration.DispatchMode == DispatchMode.VanillaNetwork);

        this.scheduler.EnqueuePluck(
            stringIndex: stringIndex,
            midi: str.MappedMidi,
            autoReleaseGateMs: this.configuration.AutoReleaseGateMs,
            nowMs: nowMs,
            mode: this.configuration.DispatchMode,
            toneIndex: toneIndex,
            holdUntilRelease: holdUntilRelease,
            maxSustainMs: maxSustainMs,
            localDelayOffsetMs: localDelayOffsetMs,
            enqueueNetwork: sendNet);

        this.lastPluginDispatchMs = nowMs;
        SyncNativeFlags(nowMs);
        FlushDueEvents(nowMs);
    }

    public void ReleasePluck(int stringIndex)
    {
        if (this.disposed || stringIndex is < 0 or >= PitchConstants.StringCount)
            return;

        this.heldStringKeys[stringIndex] = false;
        if (this.configuration.SustainMode == SustainMode.FixedGate)
            return;

        var anyOtherHeld = this.strumKeyHeld;
        for (var i = 0; i < this.heldStringKeys.Length; i++)
        {
            if (this.heldStringKeys[i])
            {
                anyOtherHeld = true;
                break;
            }
        }

        var nowMs = GetCurrentClockMs();
        var sendNet = this.NativeBridge.IsPerforming &&
                      (this.configuration.FretSendToNetwork || this.configuration.DispatchMode == DispatchMode.VanillaNetwork);
        this.scheduler.EnqueueReleaseString(stringIndex, nowMs, sendNetworkNoteOff: sendNet && !anyOtherHeld);
        FlushDueEvents(nowMs);
    }

    public void TriggerStrum(StrumDirection direction, bool holdControlled = false)
    {
        if (this.disposed)
            return;

        var chord = this.RuntimeState.LastResolvedChord;
        if (chord == null)
        {
            RefreshVoicing();
            chord = this.RuntimeState.LastResolvedChord;
        }

        if (chord == null)
            return;

        var slot = GetActiveSlot();
        bool[]? mask = null;
        if (slot != null)
        {
            mask = new bool[PitchConstants.StringCount];
            for (var i = 0; i < PitchConstants.StringCount; i++)
                mask[i] = slot.IsStringInStrumMask(i);
        }

        var nowMs = GetCurrentClockMs();
        var toneIndex = GetActiveToneIndex();
        var holdUntilRelease = this.configuration.SustainMode switch
        {
            SustainMode.LetRing => true,
            SustainMode.HoldToSustain => holdControlled,
            _ => false,
        };
        var maxSustainMs = this.configuration.SustainMode == SustainMode.LetRing
            ? this.GetEffectiveLetRingMs()
            : this.configuration.MaxSustainMs;

        if (holdControlled)
            this.strumKeyHeld = true;

        var sendNet = this.NativeBridge.IsPerforming &&
                      (this.configuration.FretSendToNetwork || this.configuration.DispatchMode == DispatchMode.VanillaNetwork);

        this.scheduler.EnqueueStrum(
            chord: chord,
            direction: direction,
            strumMaskOverride: mask,
            networkIntervalMs: this.configuration.NetworkStrumIntervalMs,
            localDelayMs: this.configuration.LocalStrumDelayMs,
            chordThinningMaxStrings: this.configuration.ChordThinningMaxStrings,
            upStrumStringCount: this.configuration.UpStrumStringCount,
            autoReleaseGateMs: this.configuration.AutoReleaseGateMs,
            nowMs: nowMs,
            mode: this.configuration.DispatchMode,
            toneIndex: toneIndex,
            holdUntilRelease: holdUntilRelease,
            maxSustainMs: maxSustainMs,
            enqueueNetwork: sendNet);

        this.lastPluginDispatchMs = nowMs;
        SyncNativeFlags(nowMs);
        FlushDueEvents(nowMs);
    }

    public void ReleaseStrum()
    {
        if (this.disposed)
            return;

        this.strumKeyHeld = false;
        if (this.configuration.SustainMode != SustainMode.HoldToSustain)
            return;

        Array.Clear(this.heldStringKeys);
        TriggerSoftDamp();
    }

    public void TriggerKeyboardNote(int midi, bool holdControlled = false)
    {
        if (this.disposed || midi is < 0 or >= PitchConstants.MidiNoteCount)
            return;

        var nowMs = GetCurrentClockMs();
        var localWire = PitchConstants.MidiToExtendedWire(midi);
        var activeInstrument = this.NativeBridge.GetInstrument(this.configuration.SelectedInstrumentRowId);
        var scdPath = activeInstrument?.ScdPath ?? PerformanceSignatures.DefaultElectricGuitarScdPath;
        var isSustained = activeInstrument?.IsSustained ?? (this.configuration.SelectedInstrumentRowId is 24 or 25 or 27);

        this.pendingKeyboardStops.Remove(midi);
        if (holdControlled && this.configuration.SustainMode != SustainMode.FixedGate)
            this.heldKeyboardNotes.Add(midi);

        this.RuntimeState.SetUserPianoKey(midi, true);
        this.LocalAudio.MaxPolyphonyVoices = this.configuration.MaxPolyphonyVoices;

        if (this.configuration.DispatchMode == DispatchMode.LocalPolyphonicHybrid)
        {
            var voiceKey = (KeyboardVoiceChannel << 8) | midi;
            this.LocalAudio.PlayPolyVoice(voiceKey, localWire, scdPath, this.configuration.LocalVolume, isSustained, nowMs);

            if (this.configuration.SustainMode == SustainMode.FixedGate)
            {
                this.pendingKeyboardStops[midi] = nowMs + Math.Clamp(this.configuration.AutoReleaseGateMs, 50, 10000);
            }
            else if (this.configuration.SustainMode == SustainMode.LetRing && !holdControlled)
            {
                this.pendingKeyboardStops[midi] = nowMs + this.GetEffectiveLetRingMs();
            }
            else if (this.configuration.MaxSustainMs > 0)
            {
                this.pendingKeyboardStops[midi] = nowMs + Math.Clamp(this.configuration.MaxSustainMs, 500, 60000);
            }
        }

        if (this.NativeBridge.IsPerforming &&
            (this.configuration.KeyboardSendToNetwork || this.configuration.DispatchMode == DispatchMode.VanillaNetwork))
        {
            var toneIdx = GetActiveToneIndex();
            var netMidi = GmInstrumentMapper.FoldMidiToFfxiv(midi);
            var netHold = holdControlled && this.configuration.SustainMode != SustainMode.FixedGate;
            var netMaxSustain = this.configuration.SustainMode == SustainMode.LetRing
                ? this.GetEffectiveLetRingMs()
                : this.configuration.MaxSustainMs;
            this.scheduler.EnqueuePluck(
                stringIndex: 0,
                midi: netMidi,
                autoReleaseGateMs: this.configuration.AutoReleaseGateMs,
                nowMs: nowMs,
                mode: DispatchMode.VanillaNetwork, // local leg already handled by PlayPolyVoice in Mode B
                toneIndex: toneIdx,
                holdUntilRelease: netHold,
                maxSustainMs: netMaxSustain);
        }

        this.lastPluginDispatchMs = nowMs;
        SyncNativeFlags(nowMs);
        FlushDueEvents(nowMs);
    }

    public void ReleaseKeyboardNote(int midi)
    {
        if (this.disposed || midi is < 0 or >= PitchConstants.MidiNoteCount)
            return;

        this.heldKeyboardNotes.Remove(midi);
        this.RuntimeState.SetUserPianoKey(midi, false);

        if (this.configuration.SustainMode == SustainMode.FixedGate)
            return;

        var nowMs = GetCurrentClockMs();
        if (this.configuration.SustainMode == SustainMode.LetRing)
        {
            // Sustain-pedal feel: keep the note ringing after release until LetRing decay completes.
            var decayMs = this.GetEffectiveLetRingMs();
            this.pendingKeyboardStops[midi] = nowMs + decayMs;
            return;
        }

        this.pendingKeyboardStops.Remove(midi);
        var voiceKey = (KeyboardVoiceChannel << 8) | midi;
        var releaseFadeMs = (uint)Math.Clamp(this.configuration.ReleaseFadeMs, 10, 3000);
        this.LocalAudio.StopPolyVoice(voiceKey, releaseFadeMs);

        if (this.heldKeyboardNotes.Count == 0 && this.pendingKeyboardStops.Count == 0 && !this.strumKeyHeld &&
            this.heldStringKeys.All(static h => !h))
        {
            this.scheduler.EnqueueReleaseString(0, nowMs, sendNetworkNoteOff: this.NativeBridge.IsPerforming);
            FlushDueEvents(nowMs);
        }
    }

    public void SetPlayMode(PlayMode mode)
    {
        if (this.disposed || !Enum.IsDefined(mode))
            return;

        if (this.configuration.PlayMode == mode)
            return;

        this.configuration.PlayMode = mode;
        this.heldKeyboardNotes.Clear();
        this.pendingKeyboardStops.Clear();
        this.LocalAudio.StopPolyVoicesByChannel(KeyboardVoiceChannel, 80);
        this.RuntimeState.ClearUserPianoKeys();

        this.PlayModeChanged?.Invoke(mode);
    }

    public void TogglePlayMode()
        => SetPlayMode(this.configuration.PlayMode == PlayMode.Fret ? PlayMode.Keyboard : PlayMode.Fret);

    public bool TryLoadMidiFile(string path, out string message)
    {
        try
        {
            var song = MidiParser.ParseFile(path);
            var stopCmds = this.MidiSequencer.LoadSong(song);
            ProcessMidiCommands(stopCmds, GetCurrentClockMs());
            this.configuration.LastMidiFilePath = path;
            this.configuration.RecordRecentMidi(path);
            this.PrewarmMidiInstruments();
            message = Loc.Tf("midi.status.loaded", song.Title, song.Tracks.Count, song.Notes.Count);
            return true;
        }
        catch (Exception ex)
        {
            message = Loc.Tf("midi.status.load_failed", ex.Message);
            PluginServices.Log?.Warning(ex, "Failed loading MIDI file {Path}", path);
            return false;
        }
    }

    public void PrewarmMidiInstruments()
    {
        if (this.disposed)
            return;

        var tracks = this.MidiSequencer.Tracks;
        for (var i = 0; i < tracks.Count; i++)
        {
            var inst = this.NativeBridge.GetInstrument(tracks[i].PerformRowId);
            var scdPath = inst?.ScdPath ?? PerformanceSignatures.DefaultElectricGuitarScdPath;
            this.LocalAudio.PrewarmScd(scdPath);
        }
    }

    public void PlayMidi()
    {
        if (this.disposed || this.MidiSequencer.LoadedSong == null)
            return;

        this.PrewarmMidiInstruments();
        this.MidiSequencer.Play();
    }

    public void PauseMidi()
    {
        if (this.disposed)
            return;

        var stops = this.MidiSequencer.Pause();
        ProcessMidiCommands(stops, GetCurrentClockMs());
        this.LocalAudio.StopAllPolyVoices(80);
        this.RuntimeState.ClearAllPianoKeys();
    }

    public void SeekMidi(double targetMs)
    {
        if (this.disposed)
            return;

        var stops = this.MidiSequencer.Seek(targetMs);
        ProcessMidiCommands(stops, GetCurrentClockMs());
        this.LocalAudio.StopAllPolyVoices(60);
        this.RuntimeState.ClearAllPianoKeys();
    }

    public void StopMidiAndVoices()
    {
        if (this.disposed)
            return;

        var stopCmds = this.MidiSequencer.Stop();
        ProcessMidiCommands(stopCmds, GetCurrentClockMs());
        this.LocalAudio.StopAll(80);
        this.RuntimeState.ClearAllPianoKeys();
        this.RuntimeState.NotifyAllDamped();
    }

    public void TriggerSoftDamp()
    {
        if (this.disposed)
            return;

        var fadeMs = (uint)Math.Clamp(this.configuration.ReleaseFadeMs, 10, 3000);
        this.StopGuitarAndKeyboardVoices(fadeMs, clearHeldStates: false);
    }

    public void TriggerPalmMute()
    {
        if (this.disposed)
            return;

        if (this.MidiSequencer.IsPlaying || this.MidiSequencer.IsPaused)
            this.StopMidiAndVoices();

        this.StopGuitarAndKeyboardVoices(70, clearHeldStates: true);
    }

    private void StopGuitarAndKeyboardVoices(uint localFadeOutMs, bool clearHeldStates)
    {
        var nowMs = GetCurrentClockMs();
        if (clearHeldStates)
        {
            Array.Clear(this.heldStringKeys);
            this.heldKeyboardNotes.Clear();
            this.pendingKeyboardStops.Clear();
            this.strumKeyHeld = false;
        }

        this.scheduler.EnqueueDampAll(nowMs);
        for (var i = 0; i < PitchConstants.StringCount; i++)
            this.LocalAudio.StopStringVoice(i, localFadeOutMs);

        this.LocalAudio.StopPolyVoicesByChannel(KeyboardVoiceChannel, localFadeOutMs);
        this.RuntimeState.ClearUserPianoKeys();

        this.RuntimeState.NotifyAllDamped();

        if (this.NativeBridge.IsPerforming)
        {
            this.NativeBridge.EnqueueNativeNote(0);
            this.RuntimeState.LastNetworkNote = "NoteOff";
            this.RuntimeState.LastNetworkWire = PitchConstants.WireNoteOff;
        }

        this.scheduler.Reset();
    }

    public void SetArmed(bool armed)
    {
        if (this.disposed)
            return;

        if (this.RuntimeState.IsArmed == armed)
            return;

        this.RuntimeState.IsArmed = armed;
        if (!armed)
            StopAllAndReset(stopMidi: false);

        SyncNativeFlags();
    }

    public void ToggleArmed()
        => SetArmed(!this.RuntimeState.IsArmed);

    public void AdjustCapo(int delta)
    {
        if (this.disposed || delta == 0)
            return;

        this.configuration.Capo = Math.Clamp(this.configuration.Capo + delta, -12, 24);
        RefreshVoicing();
    }

    public void SetDispatchMode(DispatchMode mode)
    {
        if (this.disposed)
            return;

        if (this.configuration.DispatchMode == mode)
            return;

        this.configuration.DispatchMode = mode;
        if (mode == DispatchMode.VanillaNetwork)
            this.StopGuitarAndKeyboardVoices(80, clearHeldStates: false);

        SyncNativeFlags();
    }

    public void SetLocalAudioBackend(LocalAudioBackend backend)
    {
        if (this.disposed)
            return;

        if (!Enum.IsDefined(backend))
            backend = LocalAudioBackend.CustomScdMixer;

        this.configuration.LocalAudioBackend = backend;
        if (this.LocalAudio is CompositeLocalAudioEngine composite)
            composite.SetBackend(backend);

        SyncNativeFlags();
    }

    public void SetSustainMode(SustainMode mode)
    {
        if (this.disposed)
            return;

        if (!Enum.IsDefined(mode))
            mode = SustainMode.LetRing;

        if (this.configuration.SustainMode == mode)
            return;

        this.configuration.SustainMode = mode;
        this.pendingKeyboardStops.Clear();
        this.StopGuitarAndKeyboardVoices(80, clearHeldStates: true);
    }

    public void SetSelectedInstrument(uint rowId)
    {
        if (this.disposed || rowId == 0)
            return;

        this.configuration.SelectedInstrumentRowId = rowId;
        this.lastSentToneIndex = -1;

        var info = this.NativeBridge.GetInstrument(rowId);
        if (info != null && info.PerformGroup == 1 && this.NativeBridge.IsPerforming)
        {
            if (this.NativeBridge.SetNativeTone(info.ToneIndex))
                this.lastSentToneIndex = info.ToneIndex;
        }
    }

    public void RefreshVoicing()
    {
        if (this.disposed)
            return;

        // Keep activePreset synced if configuration.Presets was modified in ConfigWindow.
        if (!this.configuration.Presets.Contains(this.activePreset))
            this.activePreset = ResolveConfiguredPreset();

        var slot = GetActiveSlot();
        if (slot == null)
            return;

        this.RuntimeState.LastResolvedChord = this.voicingEngine.Resolve(
            slot: slot,
            tuning: this.activePreset.Tuning,
            capo: this.configuration.Capo,
            registerMode: this.configuration.RegisterMode,
            oorPolicy: this.configuration.OutOfRangePolicy,
            modifiers: this.RuntimeState.ActiveModifiers,
            hammerOnSemitones: this.RuntimeState.HammerOnSemitones);
    }

    public void Update(double nowMs)
    {
        if (this.disposed)
            return;

        var deltaMs = (this.lastUpdateMs > 0 && nowMs > this.lastUpdateMs)
            ? Math.Clamp(nowMs - this.lastUpdateMs, 0.0, 100.0)
            : 0.0;

        if (deltaMs > 0)
            this.RuntimeState.DecayEnergies(deltaMs / 1000.0);

        this.lastUpdateMs = nowMs;

        var performing = this.NativeBridge.IsPerforming;
        this.RuntimeState.IsPerforming = performing;

        if (performing != this.wasPerforming)
        {
            this.wasPerforming = performing;
            if (!performing)
                StopAllAndReset(stopMidi: false);

            PerformingChanged?.Invoke(performing);
        }

        SyncNativeFlags(nowMs);
        this.inputCapture.Update();

        this.LocalAudio.ServicePendingStops(nowMs);

        if (deltaMs > 0 && this.MidiSequencer.IsPlaying)
        {
            var midiCmds = this.MidiSequencer.Tick(deltaMs);
            if (midiCmds.Count > 0)
                ProcessMidiCommands(midiCmds, nowMs);
        }

        if (nowMs - this.lastPruneMs >= 500.0)
        {
            this.lastPruneMs = nowMs;
            var pruneAgeMs = this.configuration.MaxSustainMs <= 0
                ? 0.0
                : Math.Max(6000.0, this.configuration.MaxSustainMs + 1000.0);
            this.LocalAudio.PruneExpiredPolyVoices(nowMs, pruneAgeMs);
        }

        this.ProcessPendingKeyboardStops(nowMs);
        FlushDueEvents(nowMs);
    }

    private void ProcessPendingKeyboardStops(double nowMs)
    {
        if (this.pendingKeyboardStops.Count == 0)
            return;

        List<int>? dueNotes = null;
        foreach (var (midi, dueMs) in this.pendingKeyboardStops)
        {
            if (dueMs <= nowMs)
            {
                dueNotes ??= [];
                dueNotes.Add(midi);
            }
        }

        if (dueNotes is null)
            return;

        var releaseFadeMs = (uint)Math.Clamp(this.configuration.ReleaseFadeMs, 10, 3000);
        for (var i = 0; i < dueNotes.Count; i++)
        {
            var midi = dueNotes[i];
            this.pendingKeyboardStops.Remove(midi);
            this.RuntimeState.SetUserPianoKey(midi, false);
            var voiceKey = (KeyboardVoiceChannel << 8) | midi;
            this.LocalAudio.StopPolyVoice(voiceKey, releaseFadeMs);
        }

        if (this.heldKeyboardNotes.Count == 0 &&
            this.pendingKeyboardStops.Count == 0 &&
            !this.strumKeyHeld &&
            this.heldStringKeys.All(static h => !h) &&
            this.NativeBridge.IsPerforming)
        {
            this.scheduler.EnqueueReleaseString(0, nowMs, sendNetworkNoteOff: true);
        }
    }

    public DiagnosticsSnapshot GetDiagnosticsSnapshot()
    {
        var sigs = this.NativeBridge.GetSignatureStatuses();
        var resolved = 0;
        for (var i = 0; i < sigs.Count; i++)
        {
            if (sigs[i].Resolved)
                resolved++;
        }

        var fifoDepth = this.scheduler.EstimatedFifoDepth;
        if (this.NativeBridge is NativePerformanceBridge nativeBridge)
        {
            var live = nativeBridge.GetLiveFifoDepth();
            if (live >= 0)
                fifoDepth = live;
        }

        var audioBackend = LocalAudioBackend.NativeSoundManager;
        var audioDetail = $"Native SoundManager ({this.LocalAudio.MaxPolyphonyVoices}v)";
        if (this.LocalAudio is CompositeLocalAudioEngine composite)
        {
            audioBackend = composite.ActiveBackend;
            audioDetail = composite.BackendDetail;
        }

        return new DiagnosticsSnapshot(
            SignaturesResolved: resolved,
            TotalSignatures: sigs.Count,
            Signatures: sigs,
            ActiveInstrument: this.NativeBridge.GetInstrument(this.configuration.SelectedInstrumentRowId),
            IsPerforming: this.RuntimeState.IsPerforming,
            IsArmed: this.RuntimeState.IsArmed,
            FifoDepth: fifoDepth,
            FifoCapacity: StrumScheduler.MaxNetworkFifoSlots,
            ActiveLocalVoices: this.LocalAudio.ActiveVoiceCount,
            LastNetworkNote: this.RuntimeState.LastNetworkNote,
            LastNetworkWire: this.RuntimeState.LastNetworkWire,
            LastError: this.RuntimeState.LastError,
            TotalNotesDispatched: this.RuntimeState.TotalNotesDispatched,
            TotalFifoDropsPrevented: this.scheduler.DroppedOverflowCount,
            ActivePolyVoices: this.LocalAudio.ActivePolyVoiceCount,
            MaxPolyVoices: this.LocalAudio.MaxPolyphonyVoices,
            VanillaUiHidden: this.NativeBridge.IsVanillaUiHidden,
            ActiveAudioBackend: audioBackend,
            AudioBackendDetail: audioDetail);
    }

    public void Dispose()
    {
        if (this.disposed)
            return;

        this.disposed = true;
        this.lastPluginDispatchMs = 0;
        Array.Clear(this.heldStringKeys);
        this.heldKeyboardNotes.Clear();
        this.pendingKeyboardStops.Clear();
        this.strumKeyHeld = false;
        this.MidiSequencer.Stop();
        this.RuntimeState.ClearAllPianoKeys();
        UnhookClientEvents();

        this.scheduler.Reset();
        this.inputCapture.ResetTracking();

        // Restore vanilla UI and disable/dispose all hooks BEFORE tearing down audio.
        this.NativeBridge.SetHideVanillaPerformanceUi(false);
        this.NativeBridge.SetSuppressLocalNativeAudio(false);
        this.NativeBridge.SetBlockNativePerformanceInput(false);
        this.NativeBridge.Dispose();

        this.LocalAudio.StopAll(0);
        this.LocalAudio.Dispose();
        this.RuntimeState.NotifyAllDamped();
    }

    private void FlushDueEvents(double nowMs)
    {
        var tick = this.scheduler.Tick(nowMs);
        var activeInstrument = this.NativeBridge.GetInstrument(this.configuration.SelectedInstrumentRowId);

        if (tick.NetworkEvents.Count > 0 && this.NativeBridge.IsPerforming)
        {
            for (var i = 0; i < tick.NetworkEvents.Count; i++)
            {
                var netEv = tick.NetworkEvents[i];
                if (netEv.WireNote == PitchConstants.WireNoteOff)
                {
                    if (this.NativeBridge.EnqueueNativeNote(0))
                    {
                        this.RuntimeState.LastNetworkNote = "NoteOff";
                        this.RuntimeState.LastNetworkWire = PitchConstants.WireNoteOff;
                    }
                    continue;
                }

                if (activeInstrument != null && activeInstrument.PerformGroup == 1 &&
                    netEv.ToneIndex != this.lastSentToneIndex)
                {
                    if (this.NativeBridge.SetNativeTone(netEv.ToneIndex))
                        this.lastSentToneIndex = netEv.ToneIndex;
                }

                if (this.NativeBridge.EnqueueNativeNote(netEv.WireNote))
                {
                    var midi = netEv.WireNote - PitchConstants.WireBase + PitchConstants.MinMidi;
                    this.RuntimeState.LastNetworkNote = PitchConstants.FormatNoteName(midi);
                    this.RuntimeState.LastNetworkWire = netEv.WireNote;
                    this.RuntimeState.TotalNotesDispatched++;

                    if (this.configuration.DispatchMode == DispatchMode.VanillaNetwork &&
                        netEv.StringIndex is >= 0 and < PitchConstants.StringCount)
                    {
                        this.RuntimeState.NotifyStringPlucked(netEv.StringIndex, nowMs);
                    }
                }
            }
        }

        if (tick.LocalEvents.Count > 0)
        {
            var scdPath = activeInstrument?.ScdPath ?? PerformanceSignatures.DefaultElectricGuitarScdPath;
            var isSustained = activeInstrument?.IsSustained ?? (this.configuration.SelectedInstrumentRowId is 24 or 25 or 27);
            var releaseFadeMs = (uint)Math.Clamp(this.configuration.ReleaseFadeMs, 10, 3000);
            for (var i = 0; i < tick.LocalEvents.Count; i++)
            {
                var locEv = tick.LocalEvents[i];
                if (locEv.IsStop)
                {
                    this.LocalAudio.StopStringVoice(locEv.StringIndex, releaseFadeMs);
                }
                else
                {
                    this.LocalAudio.PlayStringVoice(locEv.StringIndex, locEv.WireNote, scdPath, this.configuration.LocalVolume, isSustained);
                    this.RuntimeState.NotifyStringPlucked(locEv.StringIndex, nowMs);
                }
            }
        }
    }

    private void SyncNativeFlags(double nowMs = 0)
    {
        if (this.LocalAudio is CompositeLocalAudioEngine composite)
            composite.SyncWithGameVolume = this.configuration.SyncCustomAudioWithGameVolume;

        this.LocalAudio.MaxPolyphonyVoices = this.configuration.MaxPolyphonyVoices;
        this.MidiSequencer.UnlockExtendedRange = this.configuration.UnlockExtendedLocalRange;

        var clock = nowMs > 0 ? nowMs : GetCurrentClockMs();
        var effectiveSustainWindow = this.configuration.MaxSustainMs > 0 ? this.configuration.MaxSustainMs : 30000;
        var recentWindowMs = Math.Max(1500.0, effectiveSustainWindow + 500.0);
        var hasRecentPluginDispatch = this.lastPluginDispatchMs > 0 && (clock - this.lastPluginDispatchMs) <= recentWindowMs;
        var suppressLocal = this.RuntimeState.IsPerforming &&
                            this.configuration.DispatchMode == DispatchMode.LocalPolyphonicHybrid &&
                            this.configuration.SuppressNativeLocalAudioInHybrid &&
                            (this.RuntimeState.IsArmed || hasRecentPluginDispatch || this.LocalAudio.ActiveVoiceCount > 0 || this.LocalAudio.ActivePolyVoiceCount > 0);
        var blockNativeInput = this.RuntimeState.IsArmed &&
                               this.RuntimeState.IsPerforming &&
                               this.configuration.BlockNativePerfKeybindsWhenArmed;
        var hideVanillaUi = this.RuntimeState.IsArmed &&
                            this.RuntimeState.IsPerforming &&
                            this.configuration.HideVanillaPerformanceUiWhenArmed;

        this.NativeBridge.SetSuppressLocalNativeAudio(suppressLocal);
        this.NativeBridge.SetBlockNativePerformanceInput(blockNativeInput);
        this.NativeBridge.SetHideVanillaPerformanceUi(hideVanillaUi);
    }

    private void ProcessMidiCommands(List<MidiPlaybackCommand> cmds, double nowMs)
    {
        var releaseFadeMs = (uint)Math.Clamp(this.configuration.ReleaseFadeMs, 10, 3000);
        for (var i = 0; i < cmds.Count; i++)
        {
            var cmd = cmds[i];
            if (cmd.IsNoteOn)
            {
                var inst = this.NativeBridge.GetInstrument(cmd.PerformRowId);
                var scdPath = inst?.ScdPath ?? PerformanceSignatures.DefaultElectricGuitarScdPath;
                var isSustained = inst?.IsSustained ?? (cmd.PerformRowId is 24 or 25 or 27 or >= 5 and <= 9 or >= 15 and <= 23);
                var vol = Math.Clamp(cmd.EffectiveVolume * this.configuration.LocalVolume, 0.0f, 2.0f);

                this.LocalAudio.PlayPolyVoice(cmd.VoiceKey, cmd.WireNote, scdPath, vol, isSustained, nowMs);
                this.RuntimeState.IncrementMidiPianoKey(cmd.MappedMidi, cmd.TrackIndex);

                if (cmd.SendToNetwork && this.configuration.MidiSendMainTrackToNetwork && this.NativeBridge.IsPerforming)
                {
                    var toneIdx = inst is { PerformGroup: 1 } ? (byte)Math.Clamp(inst.ToneIndex, 0, 4) : (byte)0;
                    var netMidi = GmInstrumentMapper.FoldMidiToFfxiv(cmd.MappedMidi);
                    var netMaxSustain = this.configuration.MaxSustainMs > 0 ? this.configuration.MaxSustainMs : 30000;
                    var gateMs = (int)Math.Clamp(cmd.DurationMs, 60.0, netMaxSustain);
                    this.scheduler.EnqueuePluck(0, netMidi, gateMs, nowMs, DispatchMode.VanillaNetwork, toneIdx, holdUntilRelease: false, maxSustainMs: netMaxSustain);
                    this.lastPluginDispatchMs = nowMs;
                }
            }
            else
            {
                this.LocalAudio.StopPolyVoice(cmd.VoiceKey, releaseFadeMs);
                this.RuntimeState.DecrementMidiPianoKey(cmd.MappedMidi);

                if (cmd.SendToNetwork && this.configuration.MidiSendMainTrackToNetwork &&
                    this.NativeBridge.IsPerforming && !this.MidiSequencer.HasActiveNetworkVoice)
                {
                    this.scheduler.EnqueueReleaseString(0, nowMs, sendNetworkNoteOff: true);
                }
            }
        }
    }

    private void StopAllAndReset(bool stopMidi)
    {
        this.lastPluginDispatchMs = 0;
        Array.Clear(this.heldStringKeys);
        this.heldKeyboardNotes.Clear();
        this.pendingKeyboardStops.Clear();
        this.strumKeyHeld = false;
        this.scheduler.Reset();
        this.lastSentToneIndex = -1;

        if (stopMidi)
        {
            this.MidiSequencer.Stop();
            this.LocalAudio.StopAll(0);
            this.RuntimeState.ClearAllPianoKeys();
            this.RuntimeState.NotifyAllDamped();
            if (this.NativeBridge.IsPerforming)
                this.NativeBridge.EnqueueNativeNote(0);
        }
        else
        {
            this.StopGuitarAndKeyboardVoices(0, clearHeldStates: true);
        }
    }

    private void HookClientEvents()
    {
        if (this.clientEventsHooked || PluginServices.ClientState == null)
            return;

        try
        {
            PluginServices.ClientState.TerritoryChanged += this.OnTerritoryChanged;
            PluginServices.ClientState.Logout += this.OnLogout;
            this.clientEventsHooked = true;
        }
        catch (Exception ex)
        {
            PluginServices.Log?.Warning(ex, "Failed subscribing to ClientState zone/logout events.");
        }
    }

    private void UnhookClientEvents()
    {
        if (!this.clientEventsHooked || PluginServices.ClientState == null)
            return;

        try
        {
            PluginServices.ClientState.TerritoryChanged -= this.OnTerritoryChanged;
            PluginServices.ClientState.Logout -= this.OnLogout;
        }
        catch (Exception ex)
        {
            PluginServices.Log?.Warning(ex, "Failed unsubscribing from ClientState zone/logout events.");
        }
        finally
        {
            this.clientEventsHooked = false;
        }
    }

    private void OnTerritoryChanged(uint territoryId)
    {
        this.inputCapture.ResetTracking();
        StopAllAndReset(stopMidi: true);
    }

    private void OnLogout(int type, int code)
    {
        this.RuntimeState.IsArmed = false;
        this.inputCapture.ResetTracking();
        StopAllAndReset(stopMidi: true);
        SyncNativeFlags();
    }

    private SongPreset ResolveConfiguredPreset()
    {
        var match = this.configuration.Presets.FirstOrDefault(
            p => string.Equals(p.Title, this.configuration.SelectedPresetName, StringComparison.OrdinalIgnoreCase));

        if (match != null)
            return match;

        if (this.configuration.Presets.Count == 0)
            this.configuration.Sanitize();

        return this.configuration.Presets[0];
    }

    private ChordBankPage? GetActivePage()
    {
        if (this.activePreset.Pages.Count == 0)
            return null;

        var idx = Math.Clamp(this.RuntimeState.ActivePageIndex, 0, this.activePreset.Pages.Count - 1);
        return this.activePreset.Pages[idx];
    }

    private ChordSlot? GetActiveSlot()
    {
        var page = GetActivePage();
        if (page == null || page.Slots.Count == 0)
            return null;

        var idx = Math.Clamp(this.RuntimeState.ActiveSlotIndex, 0, page.Slots.Count - 1);
        return page.Slots[idx];
    }

    private byte GetActiveToneIndex()
    {
        var info = this.NativeBridge.GetInstrument(this.configuration.SelectedInstrumentRowId);
        return info != null && info.PerformGroup == 1 ? (byte)Math.Clamp(info.ToneIndex, 0, 4) : (byte)0;
    }

    private int GetEffectiveLetRingMs()
    {
        var decay = this.configuration.LetRingDecayMs > 0 ? this.configuration.LetRingDecayMs : 3000;
        return this.configuration.MaxSustainMs > 0
            ? Math.Min(decay, this.configuration.MaxSustainMs)
            : decay;
    }

    private double GetCurrentClockMs()
        => this.lastUpdateMs > 0 ? this.lastUpdateMs : Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;
}
