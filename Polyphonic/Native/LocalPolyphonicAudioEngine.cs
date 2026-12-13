using System.Text;
using FFXIVClientStructs.FFXIV.Client.Sound;
using InteropGenerator.Runtime;
using Polyphonic.Core;

namespace Polyphonic.Native;

/// <summary>
/// Mode B 6-voice local polyphonic audio engine backed directly by FFXIVClientStructs SoundManager.PlaySound.
/// Allocates independent SoundData* slots for guitar strings and MIDI/keyboard voices while safely handling
/// async SCD resource loading and leak-free voice termination on stop or plugin unload.
/// </summary>
public sealed unsafe class LocalPolyphonicAudioEngine : ILocalAudioEngine
{
    public const int NativeSafeMaxVoices = 14;

    private readonly struct PolyVoiceSlot(SoundData* data, int wireNote, double startedMs, bool isSustained)
    {
        public SoundData* Data { get; } = data;
        public int WireNote { get; } = wireNote;
        public double StartedMs { get; } = startedMs;
        public bool IsSustained { get; } = isSustained;
    }

    private readonly struct PendingStopSlot(SoundData* data, int wireNote, uint fadeOutMs, double requestedAtMs)
    {
        public SoundData* Data { get; } = data;
        public int WireNote { get; } = wireNote;
        public uint FadeOutMs { get; } = fadeOutMs;
        public double RequestedAtMs { get; } = requestedAtMs;
    }

    private readonly struct OwnedVoiceHandle(SoundData* data, int wireNote)
    {
        public SoundData* Data { get; } = data;
        public int WireNote { get; } = wireNote;
    }

    private readonly SoundData*[] voiceSlots = new SoundData*[PitchConstants.StringCount];
    private readonly int[] slotMidiNotes = new int[PitchConstants.StringCount];
    private readonly Dictionary<int, PolyVoiceSlot> polyVoices = [];
    private readonly List<PendingStopSlot> pendingStops = [];
    private readonly List<OwnedVoiceHandle> ownedHistory = [];
    private readonly HashSet<string> prewarmedPaths = new(StringComparer.OrdinalIgnoreCase);
    private int maxPolyphonyVoices = NativeSafeMaxVoices;
    private double lastClockMs;
    private bool disposed;

    public int MaxPolyphonyVoices
    {
        get => this.maxPolyphonyVoices;
        set => this.maxPolyphonyVoices = Math.Clamp(value, 8, NativeSafeMaxVoices);
    }

    public int ActivePolyVoiceCount
    {
        get
        {
            if (this.disposed || SafeGetSoundManager() == null)
                return 0;

            var count = 0;
            foreach (var slot in this.polyVoices.Values)
            {
                if (IsSlotStillOwned(slot.Data, slot.WireNote))
                    count++;
            }

            return count;
        }
    }

    public bool IsAvailable
    {
        get
        {
            if (this.disposed)
                return false;

            try
            {
                return SoundManager.Instance() != null;
            }
            catch
            {
                return false;
            }
        }
    }

    public int ActiveVoiceCount
    {
        get
        {
            if (this.disposed)
                return 0;

            var soundManager = SafeGetSoundManager();
            if (soundManager == null)
                return 0;

            var count = 0;
            for (var i = 0; i < PitchConstants.StringCount; i++)
            {
                var slot = this.voiceSlots[i];
                if (slot == null)
                    continue;

                if (IsSlotStillOwned(slot, this.slotMidiNotes[i]))
                {
                    count++;
                }
                else
                {
                    this.voiceSlots[i] = null;
                    this.slotMidiNotes[i] = 0;
                }
            }

            return count;
        }
    }

    public void PlayStringVoice(int stringIndex, int wireNote, string scdPath, float volume, bool isSustained = true)
    {
        if (this.disposed)
            return;

        if (stringIndex is < 0 or >= PitchConstants.StringCount)
            return;

        var nativeWireNote = FoldWireToNative(wireNote);
        if (nativeWireNote < 0)
            return;

        if (string.IsNullOrWhiteSpace(scdPath))
            return;

        var soundManager = SafeGetSoundManager();
        if (soundManager == null || soundManager->Disabled)
            return;

        // Stop any previously active voice sitting in this string's slot before re-plucking.
        if (isSustained || this.voiceSlots[stringIndex] != null)
            StopSlotInternal(stringIndex, 60);

        var clampedVolume = Math.Clamp(volume, 0.0f, 1.0f);
        if (clampedVolume <= 0.0001f)
            return;

        var (posX, posY, posZ) = GetLocalPlayerPosition();

        var byteCount = Encoding.UTF8.GetByteCount(scdPath);
        if (byteCount <= 0 || byteCount > 511)
            return;

        Span<byte> utf8Path = stackalloc byte[byteCount + 1];
        Encoding.UTF8.GetBytes(scdPath, utf8Path);
        utf8Path[byteCount] = 0;

        try
        {
            fixed (byte* pPath = utf8Path)
            {
                // Matches PerfMgr_PlayNote (0x14196ad24..0x14196ae02): speed = 1.0f, autoRelease = !isSustained, defaultFadeOut = false, isPositional = true.
                var data = soundManager->PlaySound(
                    path: new CStringPointer(pPath),
                    volume: clampedVolume,
                    fadeInDuration: 0u,
                    posX: posX,
                    posY: posY,
                    posZ: posZ,
                    speed: 1.0f,
                    a9: 0,
                    soundNumber: 0u,
                    autoRelease: !isSustained,
                    volumeCategory: SoundVolumeCategory.BypassVolumeRules,
                    a13: false,
                    midiNote: nativeWireNote,
                    a15: false,
                    defaultFadeOut: false,
                    isPositional: true,
                    a18: false);

                if (data != null)
                {
                    this.TrackOwnedHandle(data, nativeWireNote);
                    if (isSustained)
                    {
                        this.voiceSlots[stringIndex] = data;
                        this.slotMidiNotes[stringIndex] = nativeWireNote;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            PluginServices.Log.Warning(ex, "LocalPolyphonicAudioEngine.PlayStringVoice failed for {Path} note {Note}", scdPath, nativeWireNote);
            this.voiceSlots[stringIndex] = null;
            this.slotMidiNotes[stringIndex] = 0;
        }
    }

    public void StopStringVoice(int stringIndex, uint fadeOutMs = 150)
    {
        if (this.disposed)
            return;

        if (stringIndex is < 0 or >= PitchConstants.StringCount)
            return;

        if (SafeGetSoundManager() == null)
        {
            this.voiceSlots[stringIndex] = null;
            this.slotMidiNotes[stringIndex] = 0;
            return;
        }

        StopSlotInternal(stringIndex, fadeOutMs);
    }

    public void StopAll(uint fadeOutMs = 150)
    {
        if (this.disposed)
            return;

        this.StopAllInternal(fadeOutMs, forceImmediate: false);
    }

    public void PrewarmScd(string scdPath)
    {
        if (this.disposed || string.IsNullOrWhiteSpace(scdPath) || this.prewarmedPaths.Contains(scdPath))
            return;

        var soundManager = SafeGetSoundManager();
        if (soundManager == null || soundManager->Disabled)
            return;

        var byteCount = Encoding.UTF8.GetByteCount(scdPath);
        if (byteCount <= 0 || byteCount > 511)
            return;

        Span<byte> utf8Path = stackalloc byte[byteCount + 1];
        Encoding.UTF8.GetBytes(scdPath, utf8Path);
        utf8Path[byteCount] = 0;

        try
        {
            fixed (byte* pPath = utf8Path)
            {
                var data = soundManager->PlaySound(
                    path: new CStringPointer(pPath),
                    volume: 0.0005f,
                    fadeInDuration: 0u,
                    posX: 0f,
                    posY: 0f,
                    posZ: 0f,
                    speed: 1.0f,
                    a9: 0,
                    soundNumber: 0u,
                    autoRelease: true,
                    volumeCategory: SoundVolumeCategory.BypassVolumeRules,
                    a13: false,
                    midiNote: 36,
                    a15: false,
                    defaultFadeOut: false,
                    isPositional: true,
                    a18: false);

                if (data != null)
                {
                    this.TrackOwnedHandle(data, 36);
                    this.RequestStopSlot(data, 36, 0, this.lastClockMs, forceImmediate: false);
                }

                this.prewarmedPaths.Add(scdPath);
            }
        }
        catch (Exception ex)
        {
            PluginServices.Log.Warning(ex, "LocalPolyphonicAudioEngine.PrewarmScd failed for {Path}", scdPath);
        }
    }

    public void PlayPolyVoice(int voiceKey, int wireNote, string scdPath, float volume, bool isSustained = true, double nowMs = 0)
    {
        if (this.disposed || string.IsNullOrWhiteSpace(scdPath))
            return;

        var nativeWireNote = FoldWireToNative(wireNote);
        if (nativeWireNote < 0)
            return;

        if (nowMs > 0)
            this.lastClockMs = nowMs;

        var soundManager = SafeGetSoundManager();
        if (soundManager == null || soundManager->Disabled)
            return;

        StopPolyVoice(voiceKey, 60);

        // Track both sustained and decaying voices inside FFXIV's 16-voice BUS Instruments ceiling (safe cap: 14).
        PruneDeadPolySlots(nowMs);
        while (this.polyVoices.Count >= this.maxPolyphonyVoices)
        {
            var victimKey = -1;
            var oldestTime = double.MaxValue;
            var preferNonSustained = false;

            foreach (var (k, slot) in this.polyVoices)
            {
                if (!slot.IsSustained)
                {
                    if (!preferNonSustained || slot.StartedMs < oldestTime)
                    {
                        preferNonSustained = true;
                        oldestTime = slot.StartedMs;
                        victimKey = k;
                    }
                }
                else if (!preferNonSustained && slot.StartedMs < oldestTime)
                {
                    oldestTime = slot.StartedMs;
                    victimKey = k;
                }
            }

            if (victimKey == -1)
                break;

            StopPolyVoice(victimKey, preferNonSustained ? 40u : 60u);
        }

        var clampedVolume = Math.Clamp(volume, 0.0f, 1.0f);
        if (clampedVolume <= 0.0001f)
            return;

        var (posX, posY, posZ) = GetLocalPlayerPosition();
        var byteCount = Encoding.UTF8.GetByteCount(scdPath);
        if (byteCount <= 0 || byteCount > 511)
            return;

        Span<byte> utf8Path = stackalloc byte[byteCount + 1];
        Encoding.UTF8.GetBytes(scdPath, utf8Path);
        utf8Path[byteCount] = 0;

        try
        {
            fixed (byte* pPath = utf8Path)
            {
                var data = soundManager->PlaySound(
                    path: new CStringPointer(pPath),
                    volume: clampedVolume,
                    fadeInDuration: 0u,
                    posX: posX,
                    posY: posY,
                    posZ: posZ,
                    speed: 1.0f,
                    a9: 0,
                    soundNumber: 0u,
                    autoRelease: !isSustained,
                    volumeCategory: SoundVolumeCategory.BypassVolumeRules,
                    a13: false,
                    midiNote: nativeWireNote,
                    a15: false,
                    defaultFadeOut: false,
                    isPositional: true,
                    a18: false);

                if (data != null)
                {
                    this.prewarmedPaths.Add(scdPath);
                    this.TrackOwnedHandle(data, nativeWireNote);
                    this.polyVoices[voiceKey] = new PolyVoiceSlot(data, nativeWireNote, nowMs, isSustained);
                }
            }
        }
        catch (Exception ex)
        {
            PluginServices.Log.Warning(ex, "LocalPolyphonicAudioEngine.PlayPolyVoice failed for {Path} note {Note}", scdPath, nativeWireNote);
        }
    }

    public void StopPolyVoice(int voiceKey, uint fadeOutMs = 150)
    {
        if (!this.polyVoices.Remove(voiceKey, out var slot))
            return;

        this.RequestStopSlot(slot.Data, slot.WireNote, fadeOutMs, this.lastClockMs, forceImmediate: false);
    }

    public void StopPolyVoicesByChannel(int channelId, uint fadeOutMs = 150)
    {
        if (this.polyVoices.Count == 0)
            return;

        List<int>? toRemove = null;
        foreach (var k in this.polyVoices.Keys)
        {
            if ((k >> 8) == channelId)
                (toRemove ??= []).Add(k);
        }

        if (toRemove == null)
            return;

        for (var i = 0; i < toRemove.Count; i++)
            StopPolyVoice(toRemove[i], fadeOutMs);
    }

    public void StopAllPolyVoices(uint fadeOutMs = 150)
    {
        if (this.polyVoices.Count == 0)
            return;

        var keys = new int[this.polyVoices.Count];
        this.polyVoices.Keys.CopyTo(keys, 0);
        for (var i = 0; i < keys.Length; i++)
            StopPolyVoice(keys[i], fadeOutMs);

        this.polyVoices.Clear();
    }

    public void PruneExpiredPolyVoices(double nowMs, double maxAgeMs = 6000.0)
    {
        if (this.disposed)
            return;

        if (nowMs > 0)
            this.lastClockMs = nowMs;

        this.ServicePendingStops(nowMs);
        this.PruneDeadPolySlots(nowMs);
        this.PruneOwnedHistory();

        if (this.polyVoices.Count == 0)
            return;

        var effectiveMaxAgeMs = maxAgeMs <= 0 ? 60000.0 : maxAgeMs;
        List<int>? expired = null;
        foreach (var (k, slot) in this.polyVoices)
        {
            if (slot.StartedMs > 0 && nowMs - slot.StartedMs > effectiveMaxAgeMs)
                (expired ??= []).Add(k);
        }

        if (expired != null)
        {
            for (var i = 0; i < expired.Count; i++)
                StopPolyVoice(expired[i], 150);
        }
    }

    public void ServicePendingStops(double nowMs)
    {
        if (nowMs > 0)
            this.lastClockMs = nowMs;

        if (this.disposed || this.pendingStops.Count == 0 || SafeGetSoundManager() == null)
            return;

        for (var i = this.pendingStops.Count - 1; i >= 0; i--)
        {
            var p = this.pendingStops[i];
            if (!IsSlotStillOwned(p.Data, p.WireNote))
            {
                this.pendingStops.RemoveAt(i);
                continue;
            }

            try
            {
                if (p.Data->IsPlaying())
                {
                    p.Data->IsDefaultFadeOut = false;
                    if (p.FadeOutMs == 0)
                    {
                        p.Data->SetVolume(0f, 0);
                        p.Data->Volume = 0f;
                    }

                    p.Data->Stop(p.FadeOutMs);
                    this.pendingStops.RemoveAt(i);
                }
                else if (nowMs > 0 && p.RequestedAtMs > 0 && (nowMs - p.RequestedAtMs >= 600.0) && !p.Data->GetIsLoadingSoundResource())
                {
                    p.Data->IsDefaultFadeOut = false;
                    p.Data->IsAutoReleaseEnabled = true;
                    p.Data->SetVolume(0f, 0);
                    p.Data->Volume = 0f;
                    p.Data->Stop(0);
                    this.pendingStops.RemoveAt(i);
                }
            }
            catch (Exception ex)
            {
                PluginServices.Log.Warning(ex, "LocalPolyphonicAudioEngine failed servicing pending stop for MIDI note {Note}", p.WireNote);
                this.pendingStops.RemoveAt(i);
            }
        }
    }

    public void Dispose()
    {
        if (this.disposed)
            return;

        this.StopAllInternal(0, forceImmediate: true);
        this.disposed = true;
    }

    private void StopAllInternal(uint fadeOutMs, bool forceImmediate)
    {
        var hasSoundManager = SafeGetSoundManager() != null;
        for (var i = 0; i < PitchConstants.StringCount; i++)
        {
            if (hasSoundManager)
            {
                StopSlotInternal(i, fadeOutMs, forceImmediate);
            }
            else
            {
                this.voiceSlots[i] = null;
                this.slotMidiNotes[i] = 0;
            }
        }

        if (this.polyVoices.Count > 0)
        {
            var keys = new int[this.polyVoices.Count];
            this.polyVoices.Keys.CopyTo(keys, 0);
            for (var i = 0; i < keys.Length; i++)
            {
                if (this.polyVoices.Remove(keys[i], out var slot))
                    this.RequestStopSlot(slot.Data, slot.WireNote, fadeOutMs, this.lastClockMs, forceImmediate);
            }

            this.polyVoices.Clear();
        }

        if (fadeOutMs == 0 || forceImmediate)
        {
            for (var i = this.pendingStops.Count - 1; i >= 0; i--)
            {
                var p = this.pendingStops[i];
                this.RequestStopSlot(p.Data, p.WireNote, 0, this.lastClockMs, forceImmediate);
            }

            if (forceImmediate)
                this.pendingStops.Clear();

            for (var i = this.ownedHistory.Count - 1; i >= 0; i--)
            {
                var h = this.ownedHistory[i];
                this.RequestStopSlot(h.Data, h.WireNote, 0, this.lastClockMs, forceImmediate);
            }

            if (forceImmediate)
                this.ownedHistory.Clear();
        }
    }

    private void PruneDeadPolySlots(double nowMs)
    {
        if (this.polyVoices.Count == 0)
            return;

        List<int>? deadInactive = null;
        List<int>? deadToStop = null;
        foreach (var (k, slot) in this.polyVoices)
        {
            if (!IsSlotStillOwned(slot.Data, slot.WireNote))
            {
                (deadInactive ??= []).Add(k);
            }
            else if (nowMs > 0 && slot.StartedMs > 0 && (nowMs - slot.StartedMs >= 500.0) &&
                     !slot.Data->GetIsLoadingSoundResource() && !slot.Data->IsPlaying())
            {
                (deadToStop ??= []).Add(k);
            }
        }

        if (deadInactive != null)
        {
            for (var i = 0; i < deadInactive.Count; i++)
                this.polyVoices.Remove(deadInactive[i]);
        }

        if (deadToStop != null)
        {
            for (var i = 0; i < deadToStop.Count; i++)
            {
                if (this.polyVoices.Remove(deadToStop[i], out var slot))
                    this.RequestStopSlot(slot.Data, slot.WireNote, 0, nowMs, forceImmediate: false);
            }
        }
    }

    private void PruneOwnedHistory()
    {
        if (this.ownedHistory.Count == 0)
            return;

        for (var i = this.ownedHistory.Count - 1; i >= 0; i--)
        {
            var h = this.ownedHistory[i];
            if (!IsSlotStillOwned(h.Data, h.WireNote))
                this.ownedHistory.RemoveAt(i);
        }

        if (this.ownedHistory.Count > 512)
        {
            var excess = this.ownedHistory.Count - 512;
            this.ownedHistory.RemoveRange(0, excess);
        }
    }

    private void TrackOwnedHandle(SoundData* data, int wireNote)
    {
        if (data == null)
            return;

        for (var i = this.ownedHistory.Count - 1; i >= 0; i--)
        {
            var h = this.ownedHistory[i];
            if (h.Data == data && h.WireNote == wireNote)
                return;
        }

        this.ownedHistory.Add(new OwnedVoiceHandle(data, wireNote));
    }

    private void StopSlotInternal(int stringIndex, uint fadeOutMs, bool forceImmediate = false)
    {
        var slot = this.voiceSlots[stringIndex];
        var expectedMidi = this.slotMidiNotes[stringIndex];

        this.voiceSlots[stringIndex] = null;
        this.slotMidiNotes[stringIndex] = 0;

        if (slot == null)
            return;

        this.RequestStopSlot(slot, expectedMidi, fadeOutMs, this.lastClockMs, forceImmediate);
    }

    private void RequestStopSlot(SoundData* slot, int expectedMidi, uint fadeOutMs, double nowMs, bool forceImmediate)
    {
        if (SafeGetSoundManager() == null || !IsSlotStillOwned(slot, expectedMidi))
            return;

        try
        {
            slot->IsDefaultFadeOut = false;

            if (slot->IsPlaying())
            {
                if (fadeOutMs == 0)
                {
                    slot->SetVolume(0f, 0);
                    slot->Volume = 0f;
                }

                slot->Stop(fadeOutMs);
            }
            else
            {
                // Still loading or waiting on background SoundManager thread (+0x58 == 0):
                // Mute immediately and defer Stop() until IsPlaying() turns true so private UnkBC (+0xBC)
                // is not prematurely set before SoundController exists, UNLESS we are force-tearing down.
                slot->SetVolume(0f, 0);
                slot->Volume = 0f;

                if (forceImmediate)
                {
                    slot->IsAutoReleaseEnabled = true;
                    slot->Stop(0);
                }
                else
                {
                    for (var i = 0; i < this.pendingStops.Count; i++)
                    {
                        if (this.pendingStops[i].Data == slot)
                            return;
                    }

                    this.pendingStops.Add(new PendingStopSlot(slot, expectedMidi, fadeOutMs, nowMs));
                }
            }
        }
        catch (Exception ex)
        {
            PluginServices.Log.Warning(ex, "LocalPolyphonicAudioEngine failed requesting stop for MIDI note {Note}", expectedMidi);
        }
    }

    private static bool IsSlotStillOwned(SoundData* slot, int expectedMidiNote)
    {
        if (slot == null || !slot->IsActive)
            return false;

        return slot->GetMidiNote() == expectedMidiNote;
    }

    private static int FoldWireToNative(int wireNote)
    {
        if (wireNote is < PitchConstants.ExtendedMinWire or > PitchConstants.ExtendedMaxWire)
            return -1;

        while (wireNote < PerformanceSignatures.MinWireNote)
            wireNote += 12;
        while (wireNote > PerformanceSignatures.MaxWireNote)
            wireNote -= 12;
        return wireNote;
    }

    private static SoundManager* SafeGetSoundManager()
    {
        try
        {
            return SoundManager.Instance();
        }
        catch
        {
            return null;
        }
    }

    private static (float X, float Y, float Z) GetLocalPlayerPosition()
    {
        try
        {
            var localPlayer = PluginServices.ObjectTable?.LocalPlayer;
            if (localPlayer != null)
            {
                var pos = localPlayer.Position;
                return (pos.X, pos.Y, pos.Z);
            }
        }
        catch
        {
            // Fall back to origin when outside framework/world state.
        }

        return (0f, 0f, 0f);
    }
}
