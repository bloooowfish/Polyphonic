using System.Buffers.Binary;
using System.Text;

namespace Polyphonic.Core;

public sealed record MidiTrackInfo(
    int TrackIndex,
    string Name,
    int GmProgram,
    bool IsPercussion,
    int NoteCount,
    uint DefaultPerformRowId);

public sealed record MidiNoteEvent(
    int TrackIndex,
    int Channel,
    int RawMidi,
    int Velocity,
    double StartMs,
    double EndMs);

public sealed class MidiSong
{
    public string Title { get; init; } = "Untitled MIDI";
    public int Format { get; init; }
    public int TicksPerQuarterNote { get; init; }
    public double DurationMs { get; init; }
    public IReadOnlyList<MidiTrackInfo> Tracks { get; init; } = [];
    public IReadOnlyList<MidiNoteEvent> Notes { get; init; } = [];
}

/// <summary>
/// Pure C# Standard MIDI File (SMF Format 0 and 1) binary parser with:
/// - Piecewise-linear tempo-map conversion
/// - CC 64 Damper/Sustain Pedal note extension + CC 120/123 panic flush
/// - Multi-channel splitting for SMF Format 0 / merged MTrk chunks.
/// </summary>
public static class MidiParser
{
    private sealed record TempoPoint(long Tick, double MsAtTick, double UsPerTick);

    private readonly record struct RawTempoEvent(long Tick, int MicrosecondsPerQuarter);

    private readonly record struct ActiveNoteKey(int ChunkIndex, int Channel, int RawMidi);

    private readonly record struct LogicalTrackKey(int ChunkIndex, int Channel);

    private sealed class ActiveNoteStart
    {
        public long StartTick { get; init; }
        public int Velocity { get; init; }
    }

    private sealed class ChunkParseState
    {
        public string Name { get; set; } = string.Empty;
        public int FirstProgram { get; set; } = -1;
        public int[] ChannelPrograms { get; } = CreateDefaultProgramArray();
        public int[] ChannelNoteCounts { get; } = new int[16];

        private static int[] CreateDefaultProgramArray()
        {
            var arr = new int[16];
            Array.Fill(arr, -1);
            return arr;
        }
    }

    public static MidiSong ParseFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            throw new FileNotFoundException("MIDI file not found.", path);

        var bytes = File.ReadAllBytes(path);
        var title = Path.GetFileNameWithoutExtension(path);
        return Parse(bytes, title);
    }

    public static MidiSong Parse(byte[] data, string title = "MIDI Song")
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.Length < 14)
            throw new InvalidDataException("MIDI file is too small.");

        if (data[0] != (byte)'M' || data[1] != (byte)'T' || data[2] != (byte)'h' || data[3] != (byte)'d')
            throw new InvalidDataException("Missing MThd MIDI header.");

        var headerLen = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(4, 4));
        if (headerLen < 6 || 8 + headerLen > data.Length)
            throw new InvalidDataException("Invalid MThd header length.");

        var format = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(8, 2));
        var trackCount = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(10, 2));
        var divisionRaw = BinaryPrimitives.ReadInt16BigEndian(data.AsSpan(12, 2));
        if (divisionRaw <= 0)
            throw new NotSupportedException("SMPTE timecode MIDI division is not supported; use ticks-per-quarter-note SMF.");

        var tpqn = (int)divisionRaw;
        var pos = 8 + (int)headerLen;

        var tempoEvents = new List<RawTempoEvent> { new(0, 500_000) }; // Default 120 BPM
        var rawPairs = new List<(int ChunkIndex, int Channel, int RawMidi, int Velocity, long StartTick, long EndTick)>();
        var chunkStates = new List<ChunkParseState>();
        long maxTick = 0;

        for (var chunkIdx = 0; chunkIdx < trackCount && pos + 8 <= data.Length; chunkIdx++)
        {
            if (data[pos] != (byte)'M' || data[pos + 1] != (byte)'T' || data[pos + 2] != (byte)'r' || data[pos + 3] != (byte)'k')
            {
                var skipLen = (int)BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(pos + 4, 4));
                pos += 8 + Math.Max(0, skipLen);
                continue;
            }

            var chunkLen = (int)BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(pos + 4, 4));
            var chunkStart = pos + 8;
            var chunkEnd = Math.Min(data.Length, chunkStart + Math.Max(0, chunkLen));
            pos = chunkEnd;

            var state = new ChunkParseState();
            var logicalChunkIndex = chunkStates.Count;
            chunkStates.Add(state);

            var active = new Dictionary<ActiveNoteKey, Stack<ActiveNoteStart>>();
            var pedalHeld = new Dictionary<ActiveNoteKey, List<ActiveNoteStart>>();
            var pedalDown = new bool[16];
            long tick = 0;
            byte runningStatus = 0;
            var cursor = chunkStart;

            while (cursor < chunkEnd)
            {
                var delta = ReadVlq(data, ref cursor, chunkEnd);
                tick += delta;
                if (tick > maxTick)
                    maxTick = tick;

                if (cursor >= chunkEnd)
                    break;

                var b = data[cursor];
                byte status;
                if ((b & 0x80) != 0)
                {
                    status = b;
                    cursor++;
                    if (status < 0xF0)
                        runningStatus = status;
                }
                else
                {
                    if (runningStatus == 0)
                        break;
                    status = runningStatus;
                }

                if (status == 0xFF)
                {
                    if (cursor >= chunkEnd)
                        break;
                    var metaType = data[cursor++];
                    var metaLen = ReadVlq(data, ref cursor, chunkEnd);
                    var metaEnd = Math.Min(chunkEnd, cursor + metaLen);

                    if (metaType == 0x03 && string.IsNullOrWhiteSpace(state.Name) && metaEnd > cursor)
                    {
                        state.Name = Encoding.UTF8.GetString(data, cursor, metaEnd - cursor).Trim('\0', ' ');
                    }
                    else if (metaType == 0x51 && metaEnd - cursor >= 3)
                    {
                        var usPerQuarter = (data[cursor] << 16) | (data[cursor + 1] << 8) | data[cursor + 2];
                        if (usPerQuarter > 0)
                            tempoEvents.Add(new RawTempoEvent(tick, usPerQuarter));
                    }
                    else if (metaType == 0x2F)
                    {
                        cursor = metaEnd;
                        break;
                    }

                    cursor = metaEnd;
                    continue;
                }

                if (status is 0xF0 or 0xF7)
                {
                    var sysExLen = ReadVlq(data, ref cursor, chunkEnd);
                    cursor = Math.Min(chunkEnd, cursor + sysExLen);
                    runningStatus = 0;
                    continue;
                }

                if (status >= 0xF1)
                {
                    var skip = status switch
                    {
                        0xF2 => 2,
                        0xF1 or 0xF3 => 1,
                        _ => 0,
                    };
                    cursor = Math.Min(chunkEnd, cursor + skip);
                    continue;
                }

                var msgType = status & 0xF0;
                var channel = status & 0x0F;

                switch (msgType)
                {
                    case 0x80: // Note Off
                    {
                        if (cursor + 2 > chunkEnd) { cursor = chunkEnd; break; }
                        var note = data[cursor++] & 0x7F;
                        cursor++; // release velocity
                        HandleNoteOff(active, pedalHeld, pedalDown[channel], rawPairs, logicalChunkIndex, channel, note, tick);
                        break;
                    }
                    case 0x90: // Note On
                    {
                        if (cursor + 2 > chunkEnd) { cursor = chunkEnd; break; }
                        var note = data[cursor++] & 0x7F;
                        var vel = data[cursor++] & 0x7F;
                        if (vel == 0)
                        {
                            HandleNoteOff(active, pedalHeld, pedalDown[channel], rawPairs, logicalChunkIndex, channel, note, tick);
                        }
                        else
                        {
                            state.ChannelNoteCounts[channel]++;
                            var key = new ActiveNoteKey(logicalChunkIndex, channel, note);

                            // Re-triggering the same pitch while pedal holds an earlier instance closes the older hold cleanly.
                            if (pedalHeld.TryGetValue(key, out var heldList) && heldList.Count > 0)
                            {
                                for (var h = 0; h < heldList.Count; h++)
                                {
                                    var start = heldList[h];
                                    rawPairs.Add((logicalChunkIndex, channel, note, start.Velocity, start.StartTick, Math.Max(start.StartTick + 1, tick)));
                                }

                                heldList.Clear();
                            }

                            if (!active.TryGetValue(key, out var stack))
                            {
                                stack = new Stack<ActiveNoteStart>();
                                active[key] = stack;
                            }
                            stack.Push(new ActiveNoteStart { StartTick = tick, Velocity = vel });
                        }
                        break;
                    }
                    case 0xB0: // Control Change (CC 64 Sustain Pedal, CC 120/123 All Sound/Notes Off)
                    {
                        if (cursor + 2 > chunkEnd) { cursor = chunkEnd; break; }
                        var cc = data[cursor++] & 0x7F;
                        var val = data[cursor++] & 0x7F;
                        if (cc == 64)
                        {
                            var isDown = val >= 64;
                            if (pedalDown[channel] && !isDown)
                                ReleasePedalHeldChannel(pedalHeld, rawPairs, channel, tick);

                            pedalDown[channel] = isDown;
                        }
                        else if (cc is 120 or 123)
                        {
                            pedalDown[channel] = false;
                            CloseAllChannelNotes(active, rawPairs, channel, tick);
                            ReleasePedalHeldChannel(pedalHeld, rawPairs, channel, tick);
                        }
                        break;
                    }
                    case 0xC0: // Program Change
                    {
                        if (cursor + 1 > chunkEnd) { cursor = chunkEnd; break; }
                        var prog = data[cursor++] & 0x7F;
                        if (channel != 9 && state.ChannelPrograms[channel] < 0)
                            state.ChannelPrograms[channel] = prog;
                        if (channel != 9 && state.FirstProgram < 0)
                            state.FirstProgram = prog;
                        break;
                    }
                    case 0xD0: // Channel Pressure
                        cursor = Math.Min(chunkEnd, cursor + 1);
                        break;
                    default: // 0xA0, 0xE0 (2 data bytes)
                        cursor = Math.Min(chunkEnd, cursor + 2);
                        break;
                }
            }

            // Close any orphan or pedal-held notes left active at track end.
            foreach (var (key, stack) in active)
            {
                while (stack.Count > 0)
                {
                    var start = stack.Pop();
                    var endTick = Math.Max(start.StartTick + 1, tick);
                    rawPairs.Add((key.ChunkIndex, key.Channel, key.RawMidi, start.Velocity, start.StartTick, endTick));
                }
            }

            foreach (var (key, heldList) in pedalHeld)
            {
                for (var h = 0; h < heldList.Count; h++)
                {
                    var start = heldList[h];
                    var endTick = Math.Max(start.StartTick + 1, tick);
                    rawPairs.Add((key.ChunkIndex, key.Channel, key.RawMidi, start.Velocity, start.StartTick, endTick));
                }
            }
        }

        var tempoMap = BuildTempoMap(tempoEvents, tpqn);
        var durationMs = TickToMs(tempoMap, maxTick);

        // Map populated chunks into dense 0..N-1 tracks. Multi-channel chunks (e.g. SMF Format 0) split cleanly per channel.
        var trackRemap = new Dictionary<LogicalTrackKey, int>();
        var trackInfos = new List<MidiTrackInfo>();
        for (var chunkIdx = 0; chunkIdx < chunkStates.Count; chunkIdx++)
        {
            var st = chunkStates[chunkIdx];
            var activeChannels = new List<int>();
            for (var ch = 0; ch < 16; ch++)
            {
                if (st.ChannelNoteCounts[ch] > 0)
                    activeChannels.Add(ch);
            }

            if (activeChannels.Count == 0)
                continue;

            var splitChannels = activeChannels.Count > 1;
            for (var c = 0; c < activeChannels.Count; c++)
            {
                var ch = activeChannels[c];
                var denseIdx = trackInfos.Count;
                trackRemap[new LogicalTrackKey(chunkIdx, ch)] = denseIdx;

                var isPerc = ch == 9;
                var rawProg = st.ChannelPrograms[ch] >= 0 ? st.ChannelPrograms[ch] : st.FirstProgram;
                var prog = Math.Max(0, rawProg);
                var defaultRowId = GmInstrumentMapper.MapProgramToPerformRowId(prog, isPerc);

                string name;
                if (splitChannels)
                {
                    name = isPerc
                        ? "Percussion (Ch 10)"
                        : (!string.IsNullOrWhiteSpace(st.Name)
                            ? $"{st.Name} (Ch {ch + 1})"
                            : $"Track {denseIdx + 1} (Ch {ch + 1})");
                }
                else
                {
                    name = !string.IsNullOrWhiteSpace(st.Name)
                        ? st.Name
                        : (isPerc ? $"Percussion #{denseIdx + 1}" : $"Track {denseIdx + 1}");
                }

                trackInfos.Add(new MidiTrackInfo(denseIdx, name, prog, isPerc, st.ChannelNoteCounts[ch], defaultRowId));
            }
        }

        var notes = new List<MidiNoteEvent>(rawPairs.Count);
        for (var i = 0; i < rawPairs.Count; i++)
        {
            var p = rawPairs[i];
            if (!trackRemap.TryGetValue(new LogicalTrackKey(p.ChunkIndex, p.Channel), out var denseIdx))
                continue;

            var startMs = TickToMs(tempoMap, p.StartTick);
            var endMs = Math.Min(TickToMs(tempoMap, p.EndTick), startMs + 60000.0);
            if (endMs <= startMs)
                endMs = startMs + 50.0;

            if (endMs > durationMs)
                durationMs = endMs;

            notes.Add(new MidiNoteEvent(denseIdx, p.Channel, p.RawMidi, p.Velocity, startMs, endMs));
        }

        notes.Sort((a, b) => a.StartMs.CompareTo(b.StartMs));

        return new MidiSong
        {
            Title = string.IsNullOrWhiteSpace(title) ? "MIDI Song" : title,
            Format = format,
            TicksPerQuarterNote = tpqn,
            DurationMs = durationMs,
            Tracks = trackInfos,
            Notes = notes,
        };
    }

    private static void HandleNoteOff(
        Dictionary<ActiveNoteKey, Stack<ActiveNoteStart>> active,
        Dictionary<ActiveNoteKey, List<ActiveNoteStart>> pedalHeld,
        bool isPedalDown,
        List<(int ChunkIndex, int Channel, int RawMidi, int Velocity, long StartTick, long EndTick)> rawPairs,
        int chunkIndex,
        int channel,
        int note,
        long endTick)
    {
        var key = new ActiveNoteKey(chunkIndex, channel, note);
        if (!active.TryGetValue(key, out var stack) || stack.Count == 0)
            return;

        var start = stack.Pop();
        if (isPedalDown)
        {
            if (!pedalHeld.TryGetValue(key, out var heldList))
            {
                heldList = [];
                pedalHeld[key] = heldList;
            }

            heldList.Add(start);
        }
        else
        {
            rawPairs.Add((chunkIndex, channel, note, start.Velocity, start.StartTick, Math.Max(start.StartTick + 1, endTick)));
        }
    }

    private static void ReleasePedalHeldChannel(
        Dictionary<ActiveNoteKey, List<ActiveNoteStart>> pedalHeld,
        List<(int ChunkIndex, int Channel, int RawMidi, int Velocity, long StartTick, long EndTick)> rawPairs,
        int channel,
        long endTick)
    {
        if (pedalHeld.Count == 0)
            return;

        foreach (var (key, heldList) in pedalHeld)
        {
            if (key.Channel != channel || heldList.Count == 0)
                continue;

            for (var i = 0; i < heldList.Count; i++)
            {
                var start = heldList[i];
                rawPairs.Add((key.ChunkIndex, key.Channel, key.RawMidi, start.Velocity, start.StartTick, Math.Max(start.StartTick + 1, endTick)));
            }

            heldList.Clear();
        }
    }

    private static void CloseAllChannelNotes(
        Dictionary<ActiveNoteKey, Stack<ActiveNoteStart>> active,
        List<(int ChunkIndex, int Channel, int RawMidi, int Velocity, long StartTick, long EndTick)> rawPairs,
        int channel,
        long endTick)
    {
        foreach (var (key, stack) in active)
        {
            if (key.Channel != channel)
                continue;

            while (stack.Count > 0)
            {
                var start = stack.Pop();
                rawPairs.Add((key.ChunkIndex, key.Channel, key.RawMidi, start.Velocity, start.StartTick, Math.Max(start.StartTick + 1, endTick)));
            }
        }
    }

    private static int ReadVlq(byte[] data, ref int cursor, int limit)
    {
        var value = 0;
        for (var i = 0; i < 4 && cursor < limit; i++)
        {
            var b = data[cursor++];
            value = (value << 7) | (b & 0x7F);
            if ((b & 0x80) == 0)
                break;
        }
        return value;
    }

    private static List<TempoPoint> BuildTempoMap(List<RawTempoEvent> events, int tpqn)
    {
        events.Sort((a, b) => a.Tick.CompareTo(b.Tick));
        var map = new List<TempoPoint>(events.Count);

        double curMs = 0.0;
        long prevTick = 0;
        double curUsPerTick = 500_000.0 / tpqn;

        for (var i = 0; i < events.Count; i++)
        {
            var ev = events[i];
            if (ev.Tick > prevTick)
                curMs += (ev.Tick - prevTick) * curUsPerTick / 1000.0;

            prevTick = ev.Tick;
            curUsPerTick = ev.MicrosecondsPerQuarter / (double)tpqn;

            if (map.Count > 0 && map[^1].Tick == ev.Tick)
                map[^1] = new TempoPoint(ev.Tick, curMs, curUsPerTick);
            else
                map.Add(new TempoPoint(ev.Tick, curMs, curUsPerTick));
        }

        return map;
    }

    private static double TickToMs(List<TempoPoint> map, long tick)
    {
        if (map.Count == 0)
            return tick;

        var lo = 0;
        var hi = map.Count - 1;
        while (lo <= hi)
        {
            var mid = (lo + hi) / 2;
            if (map[mid].Tick <= tick)
                lo = mid + 1;
            else
                hi = mid - 1;
        }

        var idx = Math.Max(0, hi);
        var pt = map[idx];
        return pt.MsAtTick + ((tick - pt.Tick) * pt.UsPerTick / 1000.0);
    }
}
