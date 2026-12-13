using Polyphonic.Core;

namespace Polyphonic.Native;

/// <summary>
/// Dual local audio backend switcher:
/// - Custom SCD Mixer (48 kHz stereo 8..128 voices via Lumina .scd decoding + Win32 waveOut)
/// - Native SoundManager (FFXIV SoundManager.PlaySound with 14-voice smart LRU fitting inside BUS Instruments 16).
/// </summary>
public sealed class CompositeLocalAudioEngine : ILocalAudioEngine
{
    private readonly CustomScdAudioEngine customEngine = new();
    private readonly LocalPolyphonicAudioEngine nativeEngine = new();
    private bool disposed;

    public CompositeLocalAudioEngine(LocalAudioBackend initialBackend, bool syncWithGameVolume)
    {
        this.RequestedBackend = Enum.IsDefined(initialBackend) ? initialBackend : LocalAudioBackend.CustomScdMixer;
        this.customEngine.SyncWithGameVolume = syncWithGameVolume;
        this.ActiveBackend = this.ResolveActiveBackend(this.RequestedBackend);
    }

    public LocalAudioBackend RequestedBackend { get; private set; }
    public LocalAudioBackend ActiveBackend { get; private set; }

    public bool SyncWithGameVolume
    {
        get => this.customEngine.SyncWithGameVolume;
        set => this.customEngine.SyncWithGameVolume = value;
    }

    public string BackendDetail
    {
        get
        {
            if (this.ActiveBackend == LocalAudioBackend.CustomScdMixer)
                return this.customEngine.StatusSummary;

            if (this.RequestedBackend == LocalAudioBackend.CustomScdMixer)
                return $"Fallback Native ({this.nativeEngine.MaxPolyphonyVoices}v LRU) — {this.customEngine.StatusSummary}";

            return $"Native SoundManager ({this.nativeEngine.MaxPolyphonyVoices}v Smart LRU · BUS 16)";
        }
    }

    public bool IsAvailable => this.Current.IsAvailable;
    public int ActiveVoiceCount => this.Current.ActiveVoiceCount;
    public int ActivePolyVoiceCount => this.Current.ActivePolyVoiceCount;

    public int MaxPolyphonyVoices
    {
        get => this.Current.MaxPolyphonyVoices;
        set
        {
            this.customEngine.MaxPolyphonyVoices = value;
            this.nativeEngine.MaxPolyphonyVoices = value;
        }
    }

    private ILocalAudioEngine Current => this.ActiveBackend == LocalAudioBackend.CustomScdMixer
        ? this.customEngine
        : this.nativeEngine;

    public void SetBackend(LocalAudioBackend backend)
    {
        if (this.disposed)
            return;

        if (!Enum.IsDefined(backend))
            backend = LocalAudioBackend.CustomScdMixer;

        this.customEngine.StopAll(60);
        this.nativeEngine.StopAll(60);

        this.RequestedBackend = backend;
        this.ActiveBackend = this.ResolveActiveBackend(backend);
    }

    public void PlayStringVoice(int stringIndex, int wireNote, string scdPath, float volume, bool isSustained = true)
        => this.Current.PlayStringVoice(stringIndex, wireNote, scdPath, volume, isSustained);

    public void StopStringVoice(int stringIndex, uint fadeOutMs = 150)
        => this.Current.StopStringVoice(stringIndex, fadeOutMs);

    public void StopAll(uint fadeOutMs = 150)
    {
        this.customEngine.StopAll(fadeOutMs);
        this.nativeEngine.StopAll(fadeOutMs);
    }

    public void PrewarmScd(string scdPath)
        => this.Current.PrewarmScd(scdPath);

    public void PlayPolyVoice(int voiceKey, int wireNote, string scdPath, float volume, bool isSustained = true, double nowMs = 0)
        => this.Current.PlayPolyVoice(voiceKey, wireNote, scdPath, volume, isSustained, nowMs);

    public void StopPolyVoice(int voiceKey, uint fadeOutMs = 150)
        => this.Current.StopPolyVoice(voiceKey, fadeOutMs);

    public void StopPolyVoicesByChannel(int channelId, uint fadeOutMs = 150)
        => this.Current.StopPolyVoicesByChannel(channelId, fadeOutMs);

    public void StopAllPolyVoices(uint fadeOutMs = 150)
    {
        this.customEngine.StopAllPolyVoices(fadeOutMs);
        this.nativeEngine.StopAllPolyVoices(fadeOutMs);
    }

    public void PruneExpiredPolyVoices(double nowMs, double maxAgeMs = 6000.0)
    {
        this.customEngine.PruneExpiredPolyVoices(nowMs, maxAgeMs);
        this.nativeEngine.PruneExpiredPolyVoices(nowMs, maxAgeMs);
    }

    public void ServicePendingStops(double nowMs)
    {
        this.customEngine.ServicePendingStops(nowMs);
        this.nativeEngine.ServicePendingStops(nowMs);
    }

    public void Dispose()
    {
        if (this.disposed)
            return;

        this.disposed = true;
        this.customEngine.Dispose();
        this.nativeEngine.Dispose();
    }

    private LocalAudioBackend ResolveActiveBackend(LocalAudioBackend requested)
    {
        if (requested == LocalAudioBackend.CustomScdMixer && this.customEngine.IsAvailable)
            return LocalAudioBackend.CustomScdMixer;

        return LocalAudioBackend.NativeSoundManager;
    }
}
