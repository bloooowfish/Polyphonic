using System.Collections.Concurrent;
using FFXIVClientStructs.FFXIV.Client.Sound;
using Polyphonic.Core;

namespace Polyphonic.Native;

/// <summary>
/// Custom C# 48 kHz polyphonic local audio engine backed by FFXIV .scd sample banks decoded from Lumina
/// and streamed via Win32 waveOut, breaking FFXIV's 16-voice BUS Instruments limit cleanly (up to 256 voices, full MIDI 0..127).
/// </summary>
public sealed unsafe class CustomScdAudioEngine : ILocalAudioEngine
{
    private readonly ScdPolyphonicMixer mixer = new();
    private readonly WaveOutAudioHost host;
    private readonly ConcurrentDictionary<string, ScdInstrumentBank?> bankCache = new(StringComparer.OrdinalIgnoreCase);

    private double lastClockMs;
    private bool initAttempted;
    private bool disposed;

    public CustomScdAudioEngine()
    {
        this.host = new WaveOutAudioHost(this.mixer);
    }

    public bool SyncWithGameVolume { get; set; } = true;

    public bool IsAvailable
    {
        get
        {
            if (this.disposed)
                return false;

            if (!this.initAttempted)
            {
                this.initAttempted = true;
                this.host.EnsureStarted();
            }

            return this.host.IsRunning;
        }
    }

    public int ActiveVoiceCount => this.disposed ? 0 : this.mixer.ActiveStringVoiceCount;

    public int MaxPolyphonyVoices
    {
        get => this.mixer.MaxPolyphonyVoices;
        set => this.mixer.MaxPolyphonyVoices = value;
    }

    public int ActivePolyVoiceCount => this.disposed ? 0 : this.mixer.ActivePolyVoiceCount;

    public string StatusSummary
    {
        get
        {
            if (this.disposed)
                return "Custom SCD Mixer (Disposed)";

            if (this.host.IsRunning)
                return $"Custom SCD Mixer (48kHz · Full MIDI · {this.MaxPolyphonyVoices}v)";

            return string.IsNullOrWhiteSpace(this.host.LastError)
                ? "Custom SCD Mixer (Idle)"
                : $"Custom SCD Mixer (Unavailable: {this.host.LastError})";
        }
    }

    public void PlayStringVoice(int stringIndex, int wireNote, string scdPath, float volume, bool isSustained = true)
    {
        if (this.disposed || stringIndex is < 0 or >= PitchConstants.StringCount)
            return;

        if (!this.IsAvailable)
            return;

        var bank = this.GetOrLoadBank(scdPath);
        if (bank == null)
            return;

        this.RefreshGameVolume();
        this.mixer.PlayVoice(-(stringIndex + 1), bank, wireNote, volume, isSustained, this.lastClockMs);
    }

    public void StopStringVoice(int stringIndex, uint fadeOutMs = 150)
    {
        if (this.disposed || stringIndex is < 0 or >= PitchConstants.StringCount)
            return;

        this.mixer.StopVoice(-(stringIndex + 1), fadeOutMs);
    }

    public void StopAll(uint fadeOutMs = 150)
    {
        if (this.disposed)
            return;

        this.mixer.StopAll(fadeOutMs);
    }

    public void PrewarmScd(string scdPath)
    {
        if (this.disposed || string.IsNullOrWhiteSpace(scdPath))
            return;

        this.GetOrLoadBank(scdPath);
    }

    public void PlayPolyVoice(int voiceKey, int wireNote, string scdPath, float volume, bool isSustained = true, double nowMs = 0)
    {
        if (this.disposed || voiceKey < 0)
            return;

        if (nowMs > 0)
            this.lastClockMs = nowMs;

        if (!this.IsAvailable)
            return;

        var bank = this.GetOrLoadBank(scdPath);
        if (bank == null)
            return;

        this.RefreshGameVolume();
        this.mixer.PlayVoice(voiceKey, bank, wireNote, volume, isSustained, nowMs);
    }

    public void StopPolyVoice(int voiceKey, uint fadeOutMs = 150)
    {
        if (this.disposed || voiceKey < 0)
            return;

        this.mixer.StopVoice(voiceKey, fadeOutMs);
    }

    public void StopPolyVoicesByChannel(int channelId, uint fadeOutMs = 150)
    {
        if (this.disposed)
            return;

        this.mixer.StopChannel(channelId, fadeOutMs);
    }

    public void StopAllPolyVoices(uint fadeOutMs = 150)
    {
        if (this.disposed)
            return;

        this.mixer.StopAllPoly(fadeOutMs);
    }

    public void PruneExpiredPolyVoices(double nowMs, double maxAgeMs = 6000.0)
    {
        if (this.disposed)
            return;

        if (nowMs > 0)
            this.lastClockMs = nowMs;

        this.mixer.PruneExpired(nowMs, maxAgeMs);
    }

    public void ServicePendingStops(double nowMs)
    {
        if (this.disposed)
            return;

        if (nowMs > 0)
            this.lastClockMs = nowMs;

        this.RefreshGameVolume();
    }

    public void Dispose()
    {
        if (this.disposed)
            return;

        this.disposed = true;
        this.mixer.StopAll(0);
        this.host.Dispose();
        this.bankCache.Clear();
    }

    private ScdInstrumentBank? GetOrLoadBank(string scdPath)
    {
        if (string.IsNullOrWhiteSpace(scdPath))
            return null;

        return this.bankCache.GetOrAdd(scdPath, static path =>
        {
            try
            {
                var file = PluginServices.DataManager?.GetFile(path);
                if (file?.Data is { Length: > 0 } data)
                    return ScdInstrumentBank.TryParse(data, path);
            }
            catch (Exception ex)
            {
                PluginServices.Log?.Warning(ex, "CustomScdAudioEngine failed loading {Path}", path);
            }

            return null;
        });
    }

    private void RefreshGameVolume()
    {
        if (!this.SyncWithGameVolume)
        {
            this.mixer.MasterGain = 1.0f;
            return;
        }

        try
        {
            var soundManager = SoundManager.Instance();
            if (soundManager == null)
            {
                this.mixer.MasterGain = 1.0f;
                return;
            }

            if (soundManager->Disabled)
            {
                this.mixer.MasterGain = 0.0f;
                return;
            }

            var eff = soundManager->GetEffectiveVolume(SoundBus.Instruments);
            var master = soundManager->MasterVolume;
            var gain = eff * master * soundManager->ActiveVolume;
            this.mixer.MasterGain = float.IsFinite(gain) ? Math.Clamp(gain * 1.45f, 0.0f, 1.5f) : 1.0f;
        }
        catch
        {
            this.mixer.MasterGain = 1.0f;
        }
    }
}
