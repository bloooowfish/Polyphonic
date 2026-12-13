namespace Polyphonic.Core;

public interface ILocalAudioEngine : IDisposable
{
    bool IsAvailable { get; }
    int ActiveVoiceCount { get; }
    int MaxPolyphonyVoices { get; set; }
    int ActivePolyVoiceCount { get; }

    void PlayStringVoice(int stringIndex, int wireNote, string scdPath, float volume, bool isSustained = true);
    void StopStringVoice(int stringIndex, uint fadeOutMs = 150);
    void StopAll(uint fadeOutMs = 150);

    void PrewarmScd(string scdPath);
    void PlayPolyVoice(int voiceKey, int wireNote, string scdPath, float volume, bool isSustained = true, double nowMs = 0);
    void StopPolyVoice(int voiceKey, uint fadeOutMs = 150);
    void StopPolyVoicesByChannel(int channelId, uint fadeOutMs = 150);
    void StopAllPolyVoices(uint fadeOutMs = 150);
    void PruneExpiredPolyVoices(double nowMs, double maxAgeMs = 6000.0);
    void ServicePendingStops(double nowMs);
}
