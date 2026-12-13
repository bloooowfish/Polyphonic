namespace Polyphonic.Core;

public sealed class MidiTrackConfig
{
    public int TrackIndex { get; init; }
    public string Name { get; set; } = string.Empty;
    public int NoteCount { get; init; }
    public bool IsPercussion { get; init; }
    public uint PerformRowId { get; set; } = 2;
    public float Volume { get; set; } = 1.0f;
    public int OctaveShift { get; set; }
    public bool Muted { get; set; }
    public bool Solo { get; set; }
    public bool SendToNetwork { get; set; }
}

public readonly record struct MidiPlaybackCommand(
    bool IsNoteOn,
    int TrackIndex,
    int VoiceKey,
    int MappedMidi,
    int WireNote,
    uint PerformRowId,
    float EffectiveVolume,
    bool SendToNetwork,
    double DurationMs = 450.0);

/// <summary>
/// Multi-track MIDI transport and mixer sequencer.
/// Emits paired NoteOn / NoteOff commands across heterogeneous FFXIV instruments while guaranteeing
/// zero hanging voices on pause, stop, seek, or loop wrap.
/// </summary>
public sealed class MidiSequencer
{
    private readonly record struct ActiveSequencerVoice(
        int TrackIndex,
        int VoiceKey,
        int MappedMidi,
        uint PerformRowId,
        double EndMs,
        bool SendToNetwork);

    private readonly List<MidiTrackConfig> tracks = [];
    private readonly List<ActiveSequencerVoice> activeVoices = [];
    private int nextNoteIndex;
    private double playbackSpeed = 1.0;

    public MidiSong? LoadedSong { get; private set; }
    public IReadOnlyList<MidiTrackConfig> Tracks => tracks;
    public bool IsPlaying { get; private set; }
    public bool IsPaused { get; private set; }
    public bool Loop { get; set; }
    public bool UnlockExtendedRange { get; set; } = true;
    public double PositionMs { get; private set; }
    public double DurationMs => LoadedSong?.DurationMs ?? 0.0;

    public bool HasActiveNetworkVoice
    {
        get
        {
            for (var i = 0; i < activeVoices.Count; i++)
            {
                if (activeVoices[i].SendToNetwork)
                    return true;
            }

            return false;
        }
    }

    public double PlaybackSpeed
    {
        get => playbackSpeed;
        set => playbackSpeed = Math.Clamp(value, 0.25, 4.0);
    }

    public List<MidiPlaybackCommand> LoadSong(MidiSong song)
    {
        ArgumentNullException.ThrowIfNull(song);
        var stops = Stop();

        LoadedSong = song;
        tracks.Clear();
        for (var i = 0; i < song.Tracks.Count; i++)
        {
            var t = song.Tracks[i];
            tracks.Add(new MidiTrackConfig
            {
                TrackIndex = t.TrackIndex,
                Name = t.Name,
                NoteCount = t.NoteCount,
                IsPercussion = t.IsPercussion,
                PerformRowId = t.DefaultPerformRowId,
                Volume = 1.0f,
                OctaveShift = 0,
                Muted = false,
                Solo = false,
                SendToNetwork = i == 0,
            });
        }

        PositionMs = 0.0;
        nextNoteIndex = 0;
        return stops;
    }

    public void SetMainNetworkTrack(int trackIndex)
    {
        for (var i = 0; i < tracks.Count; i++)
            tracks[i].SendToNetwork = tracks[i].TrackIndex == trackIndex;
    }

    public void Play()
    {
        if (LoadedSong == null)
            return;

        if (PositionMs >= DurationMs && DurationMs > 0)
        {
            PositionMs = 0.0;
            nextNoteIndex = 0;
        }

        IsPlaying = true;
        IsPaused = false;
    }

    public List<MidiPlaybackCommand> Pause()
    {
        IsPlaying = false;
        IsPaused = LoadedSong != null;
        return FlushAllActiveNoteOffs();
    }

    public List<MidiPlaybackCommand> Stop()
    {
        IsPlaying = false;
        IsPaused = false;
        PositionMs = 0.0;
        nextNoteIndex = 0;
        return FlushAllActiveNoteOffs();
    }

    public List<MidiPlaybackCommand> Seek(double targetMs)
    {
        var stops = FlushAllActiveNoteOffs();
        if (LoadedSong == null)
            return stops;

        PositionMs = Math.Clamp(targetMs, 0.0, DurationMs);
        nextNoteIndex = FindFirstNoteAtOrAfter(PositionMs);
        return stops;
    }

    public List<MidiPlaybackCommand> Tick(double deltaMs)
    {
        var cmds = new List<MidiPlaybackCommand>();
        if (!IsPlaying || LoadedSong == null || deltaMs <= 0)
            return cmds;

        var newPos = PositionMs + (deltaMs * playbackSpeed);
        var hasAnySolo = false;
        for (var i = 0; i < tracks.Count; i++)
        {
            if (tracks[i].Solo)
            {
                hasAnySolo = true;
                break;
            }
        }

        // 1. Emit NoteOffs for voices whose end time has elapsed (or whose track became muted).
        for (var i = activeVoices.Count - 1; i >= 0; i--)
        {
            var v = activeVoices[i];
            var trackMuted = IsTrackMuted(v.TrackIndex, hasAnySolo);
            if (v.EndMs <= newPos || trackMuted)
            {
                cmds.Add(new MidiPlaybackCommand(
                    IsNoteOn: false,
                    TrackIndex: v.TrackIndex,
                    VoiceKey: v.VoiceKey,
                    MappedMidi: v.MappedMidi,
                    WireNote: PitchConstants.WireNoteOff,
                    PerformRowId: v.PerformRowId,
                    EffectiveVolume: 0f,
                    SendToNetwork: v.SendToNetwork));
                activeVoices.RemoveAt(i);
            }
        }

        // 2. Emit NoteOns up to newPos.
        var notes = LoadedSong.Notes;
        while (nextNoteIndex < notes.Count && notes[nextNoteIndex].StartMs <= newPos)
        {
            var ev = notes[nextNoteIndex++];
            if (ev.EndMs <= newPos)
                continue;

            if (ev.TrackIndex < 0 || ev.TrackIndex >= tracks.Count)
                continue;

            var trk = tracks[ev.TrackIndex];
            if (IsTrackMuted(ev.TrackIndex, hasAnySolo))
                continue;

            uint performRowId;
            int mappedMidi;
            int wireNote;
            if (ev.Channel == 9 || trk.IsPercussion)
            {
                performRowId = trk.PerformRowId is >= 10 and <= 14
                    ? GmInstrumentMapper.MapPercussionNoteToPerformRowId(ev.RawMidi)
                    : trk.PerformRowId;
                mappedMidi = GmInstrumentMapper.GetPercussionCenterMidi(performRowId);
                wireNote = PitchConstants.MidiToWire(mappedMidi);
            }
            else if (UnlockExtendedRange)
            {
                performRowId = trk.PerformRowId;
                mappedMidi = Math.Clamp(ev.RawMidi + (Math.Clamp(trk.OctaveShift, -3, 3) * 12), 0, PitchConstants.MidiNoteCount - 1);
                wireNote = PitchConstants.MidiToExtendedWire(mappedMidi);
            }
            else
            {
                performRowId = trk.PerformRowId;
                mappedMidi = GmInstrumentMapper.FoldMidiToFfxiv(ev.RawMidi, trk.OctaveShift);
                wireNote = PitchConstants.MidiToWire(mappedMidi);
            }

            var voiceKey = ((ev.TrackIndex + 10) << 8) | (mappedMidi & 0xFF);
            var velNorm = Math.Clamp(ev.Velocity / 127.0f, 0.15f, 1.0f);
            var effVol = Math.Clamp(velNorm * Math.Clamp(trk.Volume, 0.0f, 2.0f), 0.0f, 2.0f);

            // Replace any active voice with the same voiceKey cleanly.
            for (var j = activeVoices.Count - 1; j >= 0; j--)
            {
                if (activeVoices[j].VoiceKey == voiceKey)
                {
                    var prev = activeVoices[j];
                    cmds.Add(new MidiPlaybackCommand(
                        IsNoteOn: false,
                        TrackIndex: prev.TrackIndex,
                        VoiceKey: prev.VoiceKey,
                        MappedMidi: prev.MappedMidi,
                        WireNote: PitchConstants.WireNoteOff,
                        PerformRowId: prev.PerformRowId,
                        EffectiveVolume: 0f,
                        SendToNetwork: false));
                    activeVoices.RemoveAt(j);
                }
            }

            activeVoices.Add(new ActiveSequencerVoice(
                ev.TrackIndex,
                voiceKey,
                mappedMidi,
                performRowId,
                ev.EndMs,
                trk.SendToNetwork));

            cmds.Add(new MidiPlaybackCommand(
                IsNoteOn: true,
                TrackIndex: ev.TrackIndex,
                VoiceKey: voiceKey,
                MappedMidi: mappedMidi,
                WireNote: wireNote,
                PerformRowId: performRowId,
                EffectiveVolume: effVol,
                SendToNetwork: trk.SendToNetwork,
                DurationMs: Math.Max(50.0, ev.EndMs - ev.StartMs)));
        }

        PositionMs = newPos;

        // 3. Handle end of song / loop wrap.
        if (nextNoteIndex >= notes.Count && activeVoices.Count == 0 && PositionMs >= DurationMs)
        {
            if (Loop)
            {
                PositionMs = 0.0;
                nextNoteIndex = 0;
            }
            else
            {
                IsPlaying = false;
                IsPaused = false;
                PositionMs = DurationMs;
            }
        }

        return cmds;
    }

    private bool IsTrackMuted(int trackIndex, bool hasAnySolo)
    {
        if (trackIndex < 0 || trackIndex >= tracks.Count)
            return true;

        var trk = tracks[trackIndex];
        if (hasAnySolo)
            return !trk.Solo;
        return trk.Muted;
    }

    private int FindFirstNoteAtOrAfter(double ms)
    {
        if (LoadedSong == null)
            return 0;

        var notes = LoadedSong.Notes;
        var lo = 0;
        var hi = notes.Count;
        while (lo < hi)
        {
            var mid = (lo + hi) / 2;
            if (notes[mid].StartMs < ms)
                lo = mid + 1;
            else
                hi = mid;
        }

        return lo;
    }

    private List<MidiPlaybackCommand> FlushAllActiveNoteOffs()
    {
        var cmds = new List<MidiPlaybackCommand>(activeVoices.Count);
        for (var i = 0; i < activeVoices.Count; i++)
        {
            var v = activeVoices[i];
            cmds.Add(new MidiPlaybackCommand(
                IsNoteOn: false,
                TrackIndex: v.TrackIndex,
                VoiceKey: v.VoiceKey,
                MappedMidi: v.MappedMidi,
                WireNote: PitchConstants.WireNoteOff,
                PerformRowId: v.PerformRowId,
                EffectiveVolume: 0f,
                SendToNetwork: v.SendToNetwork));
        }

        activeVoices.Clear();
        return cmds;
    }
}
