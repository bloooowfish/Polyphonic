using System.Text.RegularExpressions;
using Dalamud.Game.ClientState.Keys;
using Polyphonic.Core;
using Polyphonic.Native;

namespace Polyphonic.Tests;

public class PerformanceSignaturesTests
{
    private static readonly Regex SigTokenRegex = new(@"^([0-9A-Fa-f]{2}|\?\?)( ([0-9A-Fa-f]{2}|\?\?))*$", RegexOptions.Compiled);

    [Fact]
    public void AllSignatures_ContainsExpectedSevenEntriesWithValidPatternTokens()
    {
        Assert.Equal(7, PerformanceSignatures.AllSignatures.Count);
        Assert.Contains(PerformanceSignatures.PerfMgrStaticName, PerformanceSignatures.AllSignatures.Keys);
        Assert.Contains(PerformanceSignatures.PerfMgrEnqueueNoteName, PerformanceSignatures.AllSignatures.Keys);
        Assert.Contains(PerformanceSignatures.PerfMgrSetToneName, PerformanceSignatures.AllSignatures.Keys);
        Assert.Contains(PerformanceSignatures.PerfMgrPlayNoteName, PerformanceSignatures.AllSignatures.Keys);
        Assert.Contains(PerformanceSignatures.InputIdPressedName, PerformanceSignatures.AllSignatures.Keys);
        Assert.Contains(PerformanceSignatures.InputIdDownName, PerformanceSignatures.AllSignatures.Keys);
        Assert.Contains(PerformanceSignatures.InputIdHeldName, PerformanceSignatures.AllSignatures.Keys);

        foreach (var (_, sig) in PerformanceSignatures.AllSignatures)
        {
            Assert.False(string.IsNullOrWhiteSpace(sig));
            Assert.Matches(SigTokenRegex, sig);
        }

        Assert.Matches(SigTokenRegex, PerformanceSignatures.PerfMgrFifoCountAobSig);
    }

    [Fact]
    public void PerformanceSignatures_TryExtractFifoCountOffset_ParsesLiveInstructionBytes()
    {
        // Verified prologue/body bytes from PerfMgr_EnqueueNote (+0x3D..+0x54) containing movzx eax, byte ptr [rbx + 0x2B8D]; cmp al, 8; jae
        byte[] bytes =
        [
            0x48, 0x83, 0xC4, 0x20, 0x5F, 0xC3,
            0x0F, 0xB6, 0x83, 0x8D, 0x2B, 0x00, 0x00, 0x3C, 0x08, 0x73, 0x3D,
            0x0F, 0xB6, 0x8B, 0x8C, 0x2B, 0x00, 0x00,
        ];

        Assert.True(PerformanceSignatures.TryExtractFifoCountOffset(bytes, out var offset));
        Assert.Equal(0x2B8D, offset);

        Assert.False(PerformanceSignatures.TryExtractFifoCountOffset([0x90, 0x90, 0xC3], out _));
    }

    [Fact]
    public void WireNoteBounds_MatchPitchConstants()
    {
        Assert.Equal(PitchConstants.WireBase, PerformanceSignatures.MinWireNote);
        Assert.Equal(PitchConstants.WireBase + PitchConstants.NoteCount - 1, PerformanceSignatures.MaxWireNote);

        Assert.False(PerformanceSignatures.IsValidWireNote(0));
        Assert.False(PerformanceSignatures.IsValidWireNote(23));
        Assert.True(PerformanceSignatures.IsValidWireNote(24));
        Assert.True(PerformanceSignatures.IsValidWireNote(60));
        Assert.False(PerformanceSignatures.IsValidWireNote(61));
        Assert.False(PerformanceSignatures.IsValidWireNote(PitchConstants.WireNoteOff));
        Assert.False(PerformanceSignatures.IsValidWireNote(PitchConstants.WireRest));
    }

    [Theory]
    [InlineData(null, "sound/instruments/030driveguitar.scd")]
    [InlineData("", "sound/instruments/030driveguitar.scd")]
    [InlineData("028cleanguitar", "sound/instruments/028cleanguitar.scd")]
    [InlineData("sound/instruments/026steelguitar", "sound/instruments/026steelguitar.scd")]
    [InlineData("sound/instruments/047harp.scd", "sound/instruments/047harp.scd")]
    public void BuildScdPath_FormatsExpectedInstrumentResourcePath(string? input, string expected)
    {
        Assert.Equal(expected, PerformanceSignatures.BuildScdPath(input));
    }

    [Fact]
    public void ConfigurationSanitize_ClampsFieldsAndPopulatesStarterPresets()
    {
        var config = new Configuration
        {
            Capo = 50,
            NetworkStrumIntervalMs = 5,
            LocalStrumDelayMs = 200,
            ChordThinningMaxStrings = 1,
            UpStrumStringCount = 9,
            AutoReleaseGateMs = 10,
            LocalVolume = 5.0f,
            SelectedInstrumentRowId = 0,
            Presets = [],
        };

        config.Sanitize();

        Assert.Equal(24, config.Capo);
        Assert.Equal(50, config.NetworkStrumIntervalMs);
        Assert.Equal(150, config.LocalStrumDelayMs);
        Assert.Equal(3, config.ChordThinningMaxStrings);
        Assert.Equal(6, config.UpStrumStringCount);
        Assert.Equal(50, config.AutoReleaseGateMs);
        Assert.Equal(2.0f, config.LocalVolume);
        Assert.Equal(24u, config.SelectedInstrumentRowId);
        Assert.Equal(2, config.Presets.Count);
    }

    [Fact]
    public void DefaultSustainAndUpStrumConfig_AreExpectedValues()
    {
        var config = new Configuration();
        var preset = new SongPreset();
        var builtIns = PresetSerializer.CreateBuiltInPresets();

        Assert.Equal(6, config.UpStrumStringCount);
        Assert.Equal(6, preset.UpStrumStringCount);
        Assert.All(builtIns, p => Assert.Equal(6, p.UpStrumStringCount));
        Assert.Equal(SustainMode.LetRing, config.SustainMode);
        Assert.Equal(ChordTransitionMode.Seamless, config.ChordTransition);
        Assert.False(config.DampOnChordChange);
        Assert.Equal(0, config.MaxSustainMs);
        Assert.Equal(180, config.ReleaseFadeMs);
        Assert.Equal(PlayMode.Fret, config.PlayMode);
        Assert.True(config.HideVanillaPerformanceUiWhenArmed);
        Assert.Equal(128, config.MaxPolyphonyVoices);
        Assert.True(config.UnlockExtendedLocalRange);
        Assert.True(config.AllowLocalPlayOutsidePerform);
        Assert.Equal(KeyboardSpan.Keys61, config.KeyboardSpan);
        Assert.False(config.MidiSendMainTrackToNetwork);
    }

    [Fact]
    public void DispatchCoordinator_ArmDisarm_TogglesVanillaUiHide_And_KeyboardModePlaysPolyphony()
    {
        var config = new Configuration
        {
            DispatchMode = DispatchMode.LocalPolyphonicHybrid,
            PlayMode = PlayMode.Keyboard,
            SustainMode = SustainMode.HoldToSustain,
            HideVanillaPerformanceUiWhenArmed = true,
            SelectedInstrumentRowId = 25,
        };
        config.Sanitize();

        var bridge = new FakeNativeBridge();
        var audio = new FakeLocalAudioEngine();
        using var coordinator = new DispatchCoordinator(config, bridge, audio);

        coordinator.Update(1000.0);
        Assert.False(bridge.IsVanillaUiHidden);

        coordinator.SetArmed(true);
        Assert.True(bridge.IsVanillaUiHidden);

        // Trigger simultaneous C4 + E4 + G4 + low C2 chord in Keyboard Mode
        coordinator.TriggerKeyboardNote(60, holdControlled: true);
        coordinator.TriggerKeyboardNote(64, holdControlled: true);
        coordinator.TriggerKeyboardNote(67, holdControlled: true);
        coordinator.TriggerKeyboardNote(36, holdControlled: true);
        Assert.Equal(4, audio.ActivePolyVoiceCount);
        Assert.True(coordinator.RuntimeState.IsUserPianoKeyActive(60));
        Assert.True(coordinator.RuntimeState.IsUserPianoKeyActive(64));
        Assert.True(coordinator.RuntimeState.IsUserPianoKeyActive(67));
        Assert.True(coordinator.RuntimeState.IsUserPianoKeyActive(36));

        coordinator.ReleaseKeyboardNote(64);
        coordinator.ReleaseKeyboardNote(36);
        Assert.Equal(2, audio.ActivePolyVoiceCount);
        Assert.False(coordinator.RuntimeState.IsUserPianoKeyActive(64));
        Assert.False(coordinator.RuntimeState.IsUserPianoKeyActive(36));

        coordinator.SetArmed(false);
        Assert.False(bridge.IsVanillaUiHidden);
    }

    [Fact]
    public void DispatchCoordinator_ModeBHudTriggerSuppressesNativeLocalAudioEvenWhenDisarmed()
    {
        var config = new Configuration
        {
            DispatchMode = DispatchMode.LocalPolyphonicHybrid,
            SuppressNativeLocalAudioInHybrid = true,
            SelectedInstrumentRowId = 25, // Clean (sustained)
        };
        config.Sanitize();

        var bridge = new FakeNativeBridge();
        var audio = new FakeLocalAudioEngine();
        using var coordinator = new DispatchCoordinator(config, bridge, audio);

        coordinator.Update(1000.0);
        Assert.False(bridge.SuppressLocalNativeAudio);

        // Trigger a HUD pluck while DISARMED: must suppress native local audio & pass isSustained=true
        coordinator.TriggerPluck(5);

        Assert.True(bridge.SuppressLocalNativeAudio);
        Assert.False(bridge.BlockNativePerfInput);
        Assert.Single(audio.PlayedVoices);
        Assert.True(audio.PlayedVoices[0].IsSustained);
    }

    [Fact]
    public void DispatchCoordinator_SustainModes_LetRing_HoldToSustain_And_FixedGate_BehaveAsDesigned()
    {
        var config = new Configuration
        {
            DispatchMode = DispatchMode.LocalPolyphonicHybrid,
            SustainMode = SustainMode.LetRing,
            ChordTransition = ChordTransitionMode.ImmediateDamp,
            DampOnChordChange = true,
            AutoReleaseGateMs = 450,
            MaxSustainMs = 4000,
            ReleaseFadeMs = 180,
            SelectedInstrumentRowId = 25,
        };
        config.Sanitize();

        var bridge = new FakeNativeBridge();
        var audio = new FakeLocalAudioEngine();
        using var coordinator = new DispatchCoordinator(config, bridge, audio);
        config.ChordTransition = ChordTransitionMode.Seamless;
        coordinator.SelectChordSlot(2); // Em (all 6 strings active)
        config.ChordTransition = ChordTransitionMode.ImmediateDamp;

        // Mode A (LetRing): pluck holds past 450 ms until ReleasePluck, and strum keeps ringing until chord change damp.
        coordinator.Update(1000.0);
        coordinator.TriggerPluck(0, holdControlled: true);
        coordinator.TriggerPluck(5, holdControlled: true);
        coordinator.Update(1600.0);
        Assert.Equal(2, audio.PlayedVoices.Count);
        Assert.Empty(audio.StoppedStrings);

        coordinator.ReleasePluck(5);
        Assert.Equal([5], audio.StoppedStrings);
        Assert.Equal(0, bridge.NoteOffCount); // string 0 is still held

        coordinator.ReleasePluck(0);
        Assert.Equal([5, 0], audio.StoppedStrings);
        Assert.True(bridge.NoteOffCount >= 1);

        // Strum in LetRing rings past AutoReleaseGateMs, then damps strings on chord change without killing MIDI StopAll.
        audio.StoppedStrings.Clear();
        coordinator.TriggerStrum(StrumDirection.Down, holdControlled: true);
        coordinator.Update(2200.0);
        Assert.Empty(audio.StoppedStrings);
        coordinator.ReleaseStrum(); // LetRing ignores strum key release
        Assert.Empty(audio.StoppedStrings);

        coordinator.SelectChordSlot(3); // F (all 6 strings active), DampOnChordChange = true
        Assert.Equal(6, audio.StoppedStrings.Count);
        Assert.Equal(0, audio.StopAllCalls);

        // Mode B (HoldToSustain): strum damps immediately on ReleaseStrum().
        coordinator.SetSustainMode(SustainMode.HoldToSustain);
        audio.StoppedStrings.Clear();
        coordinator.TriggerStrum(StrumDirection.Down, holdControlled: true);
        coordinator.Update(3000.0);
        Assert.Empty(audio.StoppedStrings);
        coordinator.ReleaseStrum();
        Assert.Equal(6, audio.StoppedStrings.Count);
        Assert.Equal(0, audio.StopAllCalls);

        // Mode C (FixedGate): stops at AutoReleaseGateMs and ignores ReleasePluck/ReleaseStrum.
        coordinator.SetSustainMode(SustainMode.FixedGate);
        audio.StoppedStrings.Clear();
        coordinator.TriggerPluck(2, holdControlled: true);
        coordinator.ReleasePluck(2);
        Assert.Empty(audio.StoppedStrings);
        coordinator.Update(3000.0 + 460.0);
        Assert.Contains(2, audio.StoppedStrings);
    }

    [Fact]
    public void DispatchCoordinator_SetPlayMode_RaisesPlayModeChanged()
    {
        var config = new Configuration();
        config.Sanitize();

        var bridge = new FakeNativeBridge();
        var audio = new FakeLocalAudioEngine();
        using var coordinator = new DispatchCoordinator(config, bridge, audio);

        var observed = new List<PlayMode>();
        coordinator.PlayModeChanged += observed.Add;

        coordinator.SetPlayMode(PlayMode.Keyboard);
        coordinator.SetPlayMode(PlayMode.Keyboard); // no duplicate event
        coordinator.SetPlayMode(PlayMode.Fret);

        Assert.Equal([PlayMode.Keyboard, PlayMode.Fret], observed);
    }

    [Fact]
    public void DispatchCoordinator_ChangeSustainAndDispatchMode_DuringMidiPlayback_KeepsMidiVoicesAlive()
    {
        var config = new Configuration
        {
            DispatchMode = DispatchMode.LocalPolyphonicHybrid,
            SustainMode = SustainMode.LetRing,
            SelectedInstrumentRowId = 25,
        };
        config.Sanitize();

        var bridge = new FakeNativeBridge();
        var audio = new FakeLocalAudioEngine();
        using var coordinator = new DispatchCoordinator(config, bridge, audio);

        var song = new MidiSong
        {
            Title = "TestSong",
            DurationMs = 2000.0,
            Tracks = [new MidiTrackInfo(0, "Track 1", 0, false, 1, 2)],
            Notes = [new MidiNoteEvent(0, 0, 60, 100, 10.0, 1500.0)],
        };
        coordinator.MidiSequencer.LoadSong(song);
        coordinator.MidiSequencer.Play();
        coordinator.Update(100.0);
        coordinator.Update(150.0); // delta = 50ms -> triggers MIDI voice on channel (0+10)=10

        Assert.Equal(1, audio.ActivePolyVoiceCount);
        Assert.True(audio.ServicePendingStopsCalls >= 2);

        coordinator.SetSustainMode(SustainMode.HoldToSustain);
        coordinator.SetDispatchMode(DispatchMode.VanillaNetwork);
        coordinator.SetArmed(false);
        coordinator.TriggerSoftDamp();

        // Changing sustain/dispatch/arm/soft-damp must stop guitar/keyboard voices without killing active MIDI playback.
        Assert.True(coordinator.MidiSequencer.IsPlaying);
        Assert.Equal(1, audio.ActivePolyVoiceCount);
        Assert.Equal(0, audio.StopAllCalls);
    }

    [Fact]
    public void DispatchCoordinator_Dispose_StopsMidiAndCallsLocalAudioStopAll()
    {
        var config = new Configuration { DispatchMode = DispatchMode.LocalPolyphonicHybrid };
        config.Sanitize();

        var bridge = new FakeNativeBridge();
        var audio = new FakeLocalAudioEngine();
        var coordinator = new DispatchCoordinator(config, bridge, audio);

        var song = new MidiSong
        {
            Title = "DisposeTest",
            DurationMs = 2000.0,
            Tracks = [new MidiTrackInfo(0, "Track 1", 0, false, 1, 2)],
            Notes = [new MidiNoteEvent(0, 0, 60, 100, 10.0, 1500.0)],
        };
        coordinator.MidiSequencer.LoadSong(song);
        coordinator.MidiSequencer.Play();
        coordinator.Update(100.0);
        coordinator.Update(150.0);
        Assert.Equal(1, audio.ActivePolyVoiceCount);

        coordinator.Dispose();

        Assert.False(coordinator.MidiSequencer.IsPlaying);
        Assert.True(audio.StopAllCalls >= 1);
        Assert.True(audio.Disposed);
        Assert.Equal(0, audio.ActivePolyVoiceCount);
    }

    [Fact]
    public void DispatchCoordinator_PlayPauseSeekMidi_ClearsPianoKeysAndStopsActivePolyVoices()
    {
        var config = new Configuration
        {
            DispatchMode = DispatchMode.LocalPolyphonicHybrid,
            SelectedInstrumentRowId = 25,
        };
        config.Sanitize();

        var bridge = new FakeNativeBridge();
        var audio = new FakeLocalAudioEngine();
        using var coordinator = new DispatchCoordinator(config, bridge, audio);

        // No song loaded: PlayMidi is a no-op.
        coordinator.PlayMidi();
        Assert.False(coordinator.MidiSequencer.IsPlaying);
        Assert.Empty(audio.PrewarmedScds);

        var song = new MidiSong
        {
            Title = "TransportTest",
            DurationMs = 3000.0,
            Tracks = [new MidiTrackInfo(0, "Track 1", 0, false, 2, 25)],
            Notes =
            [
                new MidiNoteEvent(0, 0, 60, 100, 10.0, 1500.0),
                new MidiNoteEvent(0, 0, 64, 100, 80.0, 1500.0),
            ],
        };
        coordinator.MidiSequencer.LoadSong(song);

        coordinator.PlayMidi();
        Assert.True(coordinator.MidiSequencer.IsPlaying);
        Assert.False(coordinator.MidiSequencer.IsPaused);
        Assert.Contains("sound/instruments/028cleanguitar.scd", audio.PrewarmedScds);

        coordinator.Update(100.0);
        coordinator.Update(150.0); // delta = 50ms -> triggers note 60
        coordinator.RuntimeState.SetUserPianoKey(62, true);
        Assert.Equal(1, audio.ActivePolyVoiceCount);
        Assert.Equal(1, coordinator.RuntimeState.GetMidiPianoKeyCount(60));
        Assert.True(coordinator.RuntimeState.IsUserPianoKeyActive(62));

        coordinator.PauseMidi();
        Assert.False(coordinator.MidiSequencer.IsPlaying);
        Assert.True(coordinator.MidiSequencer.IsPaused);
        Assert.Equal(0, audio.ActivePolyVoiceCount);
        Assert.Equal(0, coordinator.RuntimeState.GetMidiPianoKeyCount(60));
        Assert.False(coordinator.RuntimeState.IsUserPianoKeyActive(62));
        Assert.Equal(1, audio.StopAllPolyVoicesCalls);
        Assert.Equal(80u, audio.LastStopAllPolyVoicesFadeMs);

        coordinator.PlayMidi();
        coordinator.Update(200.0); // delta = 50ms -> position 100ms -> triggers note 64
        coordinator.RuntimeState.SetUserPianoKey(65, true);
        Assert.Equal(1, audio.ActivePolyVoiceCount);
        Assert.Equal(1, coordinator.RuntimeState.GetMidiPianoKeyCount(64));
        Assert.True(coordinator.RuntimeState.IsUserPianoKeyActive(65));

        coordinator.SeekMidi(1800.0);
        Assert.Equal(1800.0, coordinator.MidiSequencer.PositionMs);
        Assert.Equal(0, audio.ActivePolyVoiceCount);
        Assert.Equal(0, coordinator.RuntimeState.GetMidiPianoKeyCount(64));
        Assert.False(coordinator.RuntimeState.IsUserPianoKeyActive(65));
        Assert.Equal(2, audio.StopAllPolyVoicesCalls);
        Assert.Equal(60u, audio.LastStopAllPolyVoicesFadeMs);
    }

    [Fact]
    public void DefaultKeybinds_UseHomeRowSixKeyLayout_WithNoDuplicates()
    {
        var kb = new KeybindConfig();

        Assert.Equal(VirtualKey.S, kb.String6);
        Assert.Equal(VirtualKey.D, kb.String5);
        Assert.Equal(VirtualKey.F, kb.String4);
        Assert.Equal(VirtualKey.J, kb.String3);
        Assert.Equal(VirtualKey.K, kb.String2);
        Assert.Equal(VirtualKey.L, kb.String1);

        Assert.Equal(VirtualKey.Q, kb.ModMinor);
        Assert.Equal(VirtualKey.W, kb.ModDom7);
        Assert.Equal(VirtualKey.E, kb.ModMaj7);
        Assert.Equal(VirtualKey.R, kb.ModSus4);
        Assert.Equal(VirtualKey.T, kb.ModAdd9);
        Assert.Equal(VirtualKey.Y, kb.ModPower5);

        Assert.Equal(VirtualKey.U, kb.HammerOn1);
        Assert.Equal(VirtualKey.I, kb.HammerOn2);
        Assert.Equal(VirtualKey.A, kb.PalmMute);

        VirtualKey[] allDefaults =
        [
            kb.ChordSlot1, kb.ChordSlot2, kb.ChordSlot3, kb.ChordSlot4, kb.ChordSlot5, kb.ChordSlot6,
            kb.PagePrev, kb.PageNext,
            kb.ModMinor, kb.ModDom7, kb.ModMaj7, kb.ModSus4, kb.ModAdd9, kb.ModPower5,
            kb.CapoDown, kb.CapoUp,
            kb.String6, kb.String5, kb.String4, kb.String3, kb.String2, kb.String1,
            kb.DownStrum, kb.UpStrum, kb.HammerOn1, kb.HammerOn2, kb.PalmMute,
            kb.ArmToggle, kb.ModeToggle,
        ];

        Assert.Equal(29, allDefaults.Length);
        Assert.DoesNotContain(VirtualKey.NO_KEY, allDefaults);
        Assert.Equal(29, allDefaults.Distinct().Count());
    }

    [Fact]
    public void DispatchCoordinator_LetRing_DecaysStrumsAndUnheldPlucks_EvenWhenMaxSustainIsUnlimited()
    {
        var config = new Configuration
        {
            DispatchMode = DispatchMode.LocalPolyphonicHybrid,
            SustainMode = SustainMode.LetRing,
            MaxSustainMs = 0, // unlimited for held keys
            LetRingDecayMs = 2000,
            LocalStrumDelayMs = 0,
            DampOnChordChange = false,
            SelectedInstrumentRowId = 25,
        };
        config.Sanitize();

        var bridge = new FakeNativeBridge();
        var audio = new FakeLocalAudioEngine();
        using var coordinator = new DispatchCoordinator(config, bridge, audio);
        coordinator.SelectChordSlot(2); // Em (all 6 strings active)

        // Strum in LetRing rings at +600 ms, then decays naturally after LetRingDecayMs (2000 ms).
        coordinator.Update(1000.0);
        coordinator.TriggerStrum(StrumDirection.Down, holdControlled: true);
        coordinator.Update(1600.0);
        Assert.Equal(6, audio.PlayedVoices.Count);
        Assert.Empty(audio.StoppedStrings);

        coordinator.Update(3100.0);
        Assert.Equal(6, audio.StoppedStrings.Count);

        // Unheld HUD pluck (holdControlled: false) also decays naturally after LetRingDecayMs.
        audio.StoppedStrings.Clear();
        coordinator.TriggerPluck(0, holdControlled: false);
        coordinator.Update(3700.0);
        Assert.Empty(audio.StoppedStrings);
        coordinator.Update(5250.0);
        Assert.Contains(0, audio.StoppedStrings);

        // Held keyboard pluck (holdControlled: true) stays ringing past LetRingDecayMs until ReleasePluck.
        audio.StoppedStrings.Clear();
        coordinator.TriggerPluck(0, holdControlled: true);
        coordinator.Update(7800.0);
        Assert.Empty(audio.StoppedStrings);
        coordinator.ReleasePluck(0);
        Assert.Contains(0, audio.StoppedStrings);
    }

    [Fact]
    public void RadialWheel_ComputeParallelWedgeInsets_ProducesUniformPixelGap()
    {
        const float innerR = 100f;
        const float outerR = 166f;
        const float gapPx = 6f;

        var (inInset, outInset) = WheelGeometry.ComputeParallelWedgeInsets(innerR, outerR, gapPx);

        Assert.True(inInset > outInset);
        Assert.Equal(gapPx * 0.5f, innerR * MathF.Sin(inInset), precision: 3);
        Assert.Equal(gapPx * 0.5f, outerR * MathF.Sin(outInset), precision: 3);
    }

    [Fact]
    public void DispatchCoordinator_ChordTransition_Seamless_KeepsRingingUntilNextStrumAndCleansMutedStrings()
    {
        var config = new Configuration
        {
            DispatchMode = DispatchMode.LocalPolyphonicHybrid,
            SustainMode = SustainMode.LetRing,
            ChordTransition = ChordTransitionMode.Seamless,
            LocalStrumDelayMs = 0,
            SelectedInstrumentRowId = 25,
        };
        config.Sanitize();

        var bridge = new FakeNativeBridge();
        var audio = new FakeLocalAudioEngine();
        using var coordinator = new DispatchCoordinator(config, bridge, audio);

        coordinator.SelectChordSlot(2); // Em (all 6 strings active)
        coordinator.Update(1000.0);
        coordinator.TriggerStrum(StrumDirection.Down);
        Assert.Equal(6, audio.PlayedVoices.Count);
        Assert.Empty(audio.StoppedStrings);

        // Switching to Dm (strings 0 and 1 muted) in Seamless mode does NOT cut ringing strings on selection.
        audio.PlayedVoices.Clear();
        coordinator.SelectChordSlot(1); // Dm: [-1, -1, 0, 2, 3, 1]
        Assert.Empty(audio.StoppedStrings);

        // Strumming Dm plays strings 2..5 and cleanly stops muted strings 0 & 1 without cutting other strings.
        coordinator.Update(1050.0);
        coordinator.TriggerStrum(StrumDirection.Down);
        Assert.Equal(4, audio.PlayedVoices.Count);
        Assert.Contains(0, audio.StoppedStrings);
        Assert.Contains(1, audio.StoppedStrings);
        Assert.Equal(2, audio.StoppedStrings.Count);
    }

    [Fact]
    public void DispatchCoordinator_ChordTransition_SoftCrossfade_PreservesCommonTonesAndFadesChangedStrings()
    {
        var config = new Configuration
        {
            DispatchMode = DispatchMode.LocalPolyphonicHybrid,
            SustainMode = SustainMode.LetRing,
            ChordTransition = ChordTransitionMode.SoftCrossfade,
            SelectedInstrumentRowId = 25,
        };
        config.Sanitize();

        var bridge = new FakeNativeBridge();
        var audio = new FakeLocalAudioEngine();
        using var coordinator = new DispatchCoordinator(config, bridge, audio);

        // C major: [-1, 3, 2, 0, 1, 0] (S5=C4, S4=E4, S3=G4, S2=C5, S1=E5)
        // Am:      [-1, 0, 2, 2, 1, 0] (S5=A3, S4=E4, S3=A4, S2=C5, S1=E5) -> S4, S2, S1 are shared common tones!
        coordinator.SelectChordSlot(0); // C
        coordinator.Update(1000.0);
        coordinator.TriggerStrum(StrumDirection.Down);
        audio.StoppedStrings.Clear();

        coordinator.SelectChordSlot(5); // Am

        // Strings 4, 2, 1 (indices 2, 4, 5) share identical pitches and stay ringing; indices 0, 1, 3 fade softly.
        Assert.DoesNotContain(2, audio.StoppedStrings);
        Assert.DoesNotContain(4, audio.StoppedStrings);
        Assert.DoesNotContain(5, audio.StoppedStrings);
        Assert.Contains(0, audio.StoppedStrings);
        Assert.Contains(1, audio.StoppedStrings);
        Assert.Contains(3, audio.StoppedStrings);
    }

    [Fact]
    public void MidiSequencer_TrackVolumeBoost_AllowsGainUpToTwo()
    {
        var seq = new MidiSequencer();
        var song = new MidiSong
        {
            Title = "GainTest",
            DurationMs = 1000.0,
            Tracks = [new MidiTrackInfo(0, "Lead", 0, false, 2, 2)],
            Notes =
            [
                new MidiNoteEvent(0, 0, 60, 127, 0.0, 400.0),
                new MidiNoteEvent(0, 0, 62, 127, 500.0, 900.0),
            ],
        };

        seq.LoadSong(song);
        seq.Tracks[0].Volume = 2.0f;
        seq.Play();

        var cmdsBoosted = seq.Tick(100.0);
        var boostedOn = Assert.Single(cmdsBoosted, c => c.IsNoteOn);
        Assert.Equal(2.0f, boostedOn.EffectiveVolume, precision: 3);

        seq.Tracks[0].Volume = 0.0f;
        var cmdsMutedGain = seq.Tick(450.0);
        var zeroOn = Assert.Single(cmdsMutedGain, c => c.IsNoteOn);
        Assert.Equal(0.0f, zeroOn.EffectiveVolume, precision: 3);
    }

    [Fact]
    public void DispatchCoordinator_KeyboardMode_SustainModes_LetRing_Hold_And_FixedGate()
    {
        var config = new Configuration
        {
            DispatchMode = DispatchMode.LocalPolyphonicHybrid,
            PlayMode = PlayMode.Keyboard,
            SustainMode = SustainMode.LetRing,
            LetRingDecayMs = 1200,
            AutoReleaseGateMs = 300,
            SelectedInstrumentRowId = 25,
        };
        config.Sanitize();

        var bridge = new FakeNativeBridge();
        var audio = new FakeLocalAudioEngine();
        using var coordinator = new DispatchCoordinator(config, bridge, audio);

        // 1. LetRing: releasing a key keeps its sound ringing until LetRingDecayMs elapses after release.
        coordinator.Update(1000.0);
        coordinator.TriggerKeyboardNote(60, holdControlled: true);
        Assert.Equal(1, audio.ActivePolyVoiceCount);

        coordinator.ReleaseKeyboardNote(60);
        Assert.False(coordinator.RuntimeState.IsUserPianoKeyActive(60));
        coordinator.Update(1500.0);
        Assert.Equal(1, audio.ActivePolyVoiceCount);

        // Advance past release time + LetRingDecayMs -> voice decays cleanly.
        coordinator.Update(5000.0);
        Assert.Equal(0, audio.ActivePolyVoiceCount);

        // 2. HoldToSustain: releasing a key stops its voice immediately.
        coordinator.SetSustainMode(SustainMode.HoldToSustain);
        coordinator.Update(6000.0);
        coordinator.TriggerKeyboardNote(62, holdControlled: true);
        Assert.Equal(1, audio.ActivePolyVoiceCount);
        coordinator.ReleaseKeyboardNote(62);
        Assert.Equal(0, audio.ActivePolyVoiceCount);

        // 3. FixedGate: releasing early does not stop early; voice stops once AutoReleaseGateMs passes.
        coordinator.SetSustainMode(SustainMode.FixedGate);
        coordinator.Update(7000.0);
        coordinator.TriggerKeyboardNote(64, holdControlled: true);
        coordinator.ReleaseKeyboardNote(64);
        Assert.Equal(1, audio.ActivePolyVoiceCount);

        coordinator.Update(9000.0);
        Assert.Equal(0, audio.ActivePolyVoiceCount);
    }

    [Fact]
    public void InstrumentClassifier_ClassifiesKnownRowIdsAndNameFallbacks()
    {
        Assert.Equal(InstrumentCategory.KeysAndPlucked, InstrumentClassifier.Classify(new PerformInstrumentInfo(1, "Harp", "", 0, 0, false)));
        Assert.Equal(InstrumentCategory.KeysAndPlucked, InstrumentClassifier.Classify(new PerformInstrumentInfo(2, "Piano", "", 0, 0, false)));
        Assert.Equal(InstrumentCategory.Woodwinds, InstrumentClassifier.Classify(new PerformInstrumentInfo(5, "Flute", "", 0, 0, true)));
        Assert.Equal(InstrumentCategory.Woodwinds, InstrumentClassifier.Classify(new PerformInstrumentInfo(19, "Saxophone", "", 0, 0, true)));
        Assert.Equal(InstrumentCategory.Percussion, InstrumentClassifier.Classify(new PerformInstrumentInfo(12, "Bass Drum", "", 0, 0, false)));
        Assert.Equal(InstrumentCategory.Brass, InstrumentClassifier.Classify(new PerformInstrumentInfo(15, "Trumpet", "", 0, 0, true)));
        Assert.Equal(InstrumentCategory.Strings, InstrumentClassifier.Classify(new PerformInstrumentInfo(22, "Cello", "", 0, 0, true)));
        Assert.Equal(InstrumentCategory.ElectricGuitar, InstrumentClassifier.Classify(new PerformInstrumentInfo(24, "Electric Guitar: Overdriven", "", 1, 0, true)));

        // Unknown future RowId falls back to multilingual keyword matching.
        Assert.Equal(InstrumentCategory.Brass, InstrumentClassifier.Classify(new PerformInstrumentInfo(99, "トランペット改", "", 0, 0, true)));
        Assert.Equal(InstrumentCategory.KeysAndPlucked, InstrumentClassifier.Classify(new PerformInstrumentInfo(100, "그랜드 피아노", "", 0, 0, false)));
        Assert.Equal(InstrumentCategory.Other, InstrumentClassifier.Classify(new PerformInstrumentInfo(101, "Mystic Bell", "", 0, 0, false)));
    }

    private sealed class FakeNativeBridge : INativePerformanceBridge
    {
        private readonly PerformInstrumentInfo clean = new(25, "Electric Guitar: Clean", "sound/instruments/028cleanguitar.scd", 1, 1, true);

        public bool IsReady => true;
        public bool IsPerforming => true;
        public bool IsTextInputActive => false;
        public bool IsVanillaUiHidden { get; private set; }
        public IReadOnlyList<PerformInstrumentInfo> Instruments => [clean];
        public bool SuppressLocalNativeAudio { get; private set; }
        public bool BlockNativePerfInput { get; private set; }
        public int NoteOffCount { get; private set; }

        public PerformInstrumentInfo? GetInstrument(uint rowId) => rowId == 25 ? clean : null;
        public bool EnqueueNativeNote(byte wireNote)
        {
            if (wireNote == 0 || wireNote == PitchConstants.WireNoteOff)
                NoteOffCount++;
            return true;
        }
        public bool SetNativeTone(int toneIndex) => true;
        public void SetSuppressLocalNativeAudio(bool suppress) => SuppressLocalNativeAudio = suppress;
        public void SetBlockNativePerformanceInput(bool block) => BlockNativePerfInput = block;
        public void SetHideVanillaPerformanceUi(bool hide) => IsVanillaUiHidden = hide;
        public IReadOnlyList<SignatureStatusEntry> GetSignatureStatuses() => [];
        public void RefreshInstruments() { }
        public void Dispose() { }
    }

    private sealed class FakeLocalAudioEngine : ILocalAudioEngine
    {
        private readonly Dictionary<int, int> polyVoices = [];

        public List<(int StringIndex, int WireNote, string ScdPath, float Volume, bool IsSustained)> PlayedVoices { get; } = [];
        public List<int> StoppedStrings { get; } = [];
        public List<string> PrewarmedScds { get; } = [];
        public int StopAllCalls { get; set; }
        public int StopAllPolyVoicesCalls { get; private set; }
        public uint LastStopAllPolyVoicesFadeMs { get; private set; }
        public int ServicePendingStopsCalls { get; private set; }
        public bool Disposed { get; private set; }
        public bool IsAvailable => true;
        public int ActiveVoiceCount => PlayedVoices.Count;
        public int MaxPolyphonyVoices { get; set; } = 64;
        public int ActivePolyVoiceCount => polyVoices.Count;

        public void PlayStringVoice(int stringIndex, int wireNote, string scdPath, float volume, bool isSustained = true)
            => PlayedVoices.Add((stringIndex, wireNote, scdPath, volume, isSustained));

        public void StopStringVoice(int stringIndex, uint fadeOutMs = 150) => StoppedStrings.Add(stringIndex);
        public void StopAll(uint fadeOutMs = 150)
        {
            StopAllCalls++;
            PlayedVoices.Clear();
            polyVoices.Clear();
        }
        public void PrewarmScd(string scdPath) => PrewarmedScds.Add(scdPath);
        public void PlayPolyVoice(int voiceKey, int wireNote, string scdPath, float volume, bool isSustained = true, double nowMs = 0)
            => polyVoices[voiceKey] = wireNote;
        public void StopPolyVoice(int voiceKey, uint fadeOutMs = 150) => polyVoices.Remove(voiceKey);
        public void StopPolyVoicesByChannel(int channelId, uint fadeOutMs = 150)
        {
            foreach (var k in polyVoices.Keys.Where(k => (k >> 8) == channelId).ToList())
                polyVoices.Remove(k);
        }
        public void StopAllPolyVoices(uint fadeOutMs = 150)
        {
            StopAllPolyVoicesCalls++;
            LastStopAllPolyVoicesFadeMs = fadeOutMs;
            polyVoices.Clear();
        }
        public void PruneExpiredPolyVoices(double nowMs, double maxAgeMs = 6000.0) { }
        public void ServicePendingStops(double nowMs) => ServicePendingStopsCalls++;
        public void Dispose() => Disposed = true;
    }
}
