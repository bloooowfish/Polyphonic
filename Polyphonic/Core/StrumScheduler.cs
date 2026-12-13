namespace Polyphonic.Core;

public readonly record struct ScheduledNetworkEvent(
    double DueMs,
    byte WireNote,
    byte ToneIndex,
    int StringIndex);

public readonly record struct ScheduledLocalEvent(
    double DueMs,
    int StringIndex,
    int WireNote,
    bool IsStop);

public sealed class SchedulerTickResult
{
    public List<ScheduledNetworkEvent> NetworkEvents { get; } = [];
    public List<ScheduledLocalEvent> LocalEvents { get; } = [];
}

/// <summary>
/// Deterministic dual-leg scheduler:
/// - Network leg enforces a hard >= 50 ms slot spacing and protects the 8-slot PerfMgr FIFO ring buffer.
/// - Local leg (Mode B) schedules independent 6-string SoundManager voices at 0 or 15..35 ms micro-arpeggio spacing
///   plus per-string auto-release gates.
/// </summary>
public sealed class StrumScheduler
{
    public const int MaxNetworkFifoSlots = 8;
    public const double NetworkSlotQuantumMs = 50.0;
    public const int DefaultMaxSustainMs = 4000;

    private readonly List<ScheduledNetworkEvent> pendingNetwork = [];
    private readonly List<ScheduledLocalEvent> pendingLocal = [];

    private double nextNetworkSlotMs;
    private int estimatedFifoDepth;
    private double lastFifoDrainMs;

    public int EstimatedFifoDepth => estimatedFifoDepth;
    public long DroppedOverflowCount { get; private set; }
    public long TotalScheduledNetworkNotes { get; private set; }

    public void Reset()
    {
        pendingNetwork.Clear();
        pendingLocal.Clear();
        nextNetworkSlotMs = 0;
        estimatedFifoDepth = 0;
        lastFifoDrainMs = 0;
    }

    public void EnqueuePluck(
        int stringIndex,
        int midi,
        int autoReleaseGateMs,
        double nowMs,
        DispatchMode mode,
        byte toneIndex = 0,
        bool holdUntilRelease = false,
        int maxSustainMs = DefaultMaxSustainMs,
        double localDelayOffsetMs = 0.0,
        bool enqueueNetwork = true)
    {
        if (stringIndex is < 0 or >= PitchConstants.StringCount)
            return;

        if (midi is < 0 or >= PitchConstants.MidiNoteCount)
            return;

        var netWire = PitchConstants.MidiToWire(GmInstrumentMapper.FoldMidiToFfxiv(midi));
        var localWire = PitchConstants.MidiToExtendedWire(midi);
        var effectiveGateMs = holdUntilRelease
            ? (maxSustainMs <= 0 ? 0 : Math.Clamp(maxSustainMs, 500, 60000))
            : Math.Clamp(autoReleaseGateMs, 50, 10000);

        if (enqueueNetwork)
        {
            var netGateMs = effectiveGateMs > 0 ? effectiveGateMs : 30000;
            ScheduleNetworkSingle(nowMs, netWire, toneIndex, stringIndex, netGateMs);
        }

        if (mode == DispatchMode.LocalPolyphonicHybrid)
        {
            var localAttackMs = nowMs + Math.Clamp(localDelayOffsetMs, 0.0, 150.0);
            ScheduleLocalString(localAttackMs, stringIndex, localWire, effectiveGateMs);
        }
    }

    public void EnqueueStrum(
        ResolvedChord chord,
        StrumDirection direction,
        bool[]? strumMaskOverride,
        int networkIntervalMs,
        int localDelayMs,
        int chordThinningMaxStrings,
        int upStrumStringCount,
        int autoReleaseGateMs,
        double nowMs,
        DispatchMode mode,
        byte toneIndex = 0,
        bool holdUntilRelease = false,
        int maxSustainMs = DefaultMaxSustainMs,
        bool enqueueNetwork = true)
    {
        ArgumentNullException.ThrowIfNull(chord);

        var safeNetInterval = Math.Max(50, networkIntervalMs);
        var safeLocalDelay = Math.Clamp(localDelayMs, 0, 150);
        var safeMaxStrings = Math.Clamp(chordThinningMaxStrings, 3, 6);
        var safeUpCount = Math.Clamp(upStrumStringCount, 3, 6);
        var effectiveGateMs = holdUntilRelease
            ? (maxSustainMs <= 0 ? 0 : Math.Clamp(maxSustainMs, 500, 60000))
            : Math.Clamp(autoReleaseGateMs, 50, 10000);

        var activeIndices = CollectStrumOrder(chord, direction, strumMaskOverride, safeUpCount);
        if (activeIndices.Count == 0)
            return;

        if (enqueueNetwork)
        {
            // Network leg may apply chord thinning to avoid flooding the 8-slot 50ms PerfMgr FIFO.
            var networkIndices = ThinStringsForNetwork(activeIndices, direction, safeMaxStrings);

            DrainFifo(nowMs);
            var baseNetTime = Math.Max(nowMs, nextNetworkSlotMs);

            for (var i = 0; i < networkIndices.Count; i++)
            {
                var strIdx = networkIndices[i];
                var str = chord.Strings[strIdx];
                var due = baseNetTime + (i * (double)safeNetInterval);

                if (!CanAcceptNetworkSlot(due))
                {
                    DroppedOverflowCount++;
                    continue;
                }

                pendingNetwork.Add(new ScheduledNetworkEvent(due, str.WireNote, toneIndex, strIdx));
                TotalScheduledNetworkNotes++;
                nextNetworkSlotMs = due + safeNetInterval;
            }

            // Schedule a trailing NoteOff after the last strummed network note completes its sustain/gate.
            if (networkIndices.Count > 0)
            {
                var lastIdx = networkIndices[^1];
                var netGateMs = effectiveGateMs > 0 ? effectiveGateMs : 30000;
                var releaseAt = nextNetworkSlotMs - safeNetInterval + netGateMs;
                RemovePendingNetworkNoteOffs();
                pendingNetwork.Add(new ScheduledNetworkEvent(releaseAt, PitchConstants.WireNoteOff, 0, lastIdx));
            }
        }

        if (mode == DispatchMode.LocalPolyphonicHybrid)
        {
            for (var i = 0; i < activeIndices.Count; i++)
            {
                var strIdx = activeIndices[i];
                var str = chord.Strings[strIdx];
                var localDue = nowMs + (i * (double)safeLocalDelay);
                var localWire = PitchConstants.MidiToExtendedWire(str.MappedMidi);
                ScheduleLocalString(localDue, strIdx, localWire, effectiveGateMs);
            }

            // Gently silence strings that are muted in the newly strummed chord so leftover bass notes do not clash.
            for (var s = 0; s < PitchConstants.StringCount; s++)
            {
                if (!chord.Strings[s].IsMuted)
                    continue;

                for (var k = pendingLocal.Count - 1; k >= 0; k--)
                {
                    if (pendingLocal[k].StringIndex == s)
                        pendingLocal.RemoveAt(k);
                }

                pendingLocal.Add(new ScheduledLocalEvent(nowMs, s, 0, IsStop: true));
            }
        }
    }

    public void EnqueueReleaseString(int stringIndex, double nowMs, bool sendNetworkNoteOff)
    {
        if (stringIndex is < 0 or >= PitchConstants.StringCount)
            return;

        for (var i = pendingLocal.Count - 1; i >= 0; i--)
        {
            if (pendingLocal[i].StringIndex == stringIndex)
                pendingLocal.RemoveAt(i);
        }

        pendingLocal.Add(new ScheduledLocalEvent(nowMs, stringIndex, 0, IsStop: true));

        if (sendNetworkNoteOff)
        {
            RemovePendingNetworkNoteOffs();
            pendingNetwork.Add(new ScheduledNetworkEvent(nowMs, PitchConstants.WireNoteOff, 0, stringIndex));
        }
    }

    public void EnqueueDampAll(double nowMs)
    {
        pendingNetwork.Clear();
        pendingLocal.Clear();
        nextNetworkSlotMs = nowMs;

        pendingNetwork.Add(new ScheduledNetworkEvent(nowMs, PitchConstants.WireNoteOff, 0, -1));
        for (var i = 0; i < PitchConstants.StringCount; i++)
            pendingLocal.Add(new ScheduledLocalEvent(nowMs, i, 0, IsStop: true));
    }

    public SchedulerTickResult Tick(double nowMs)
    {
        DrainFifo(nowMs);
        var result = new SchedulerTickResult();

        if (pendingNetwork.Count > 0)
        {
            pendingNetwork.Sort((a, b) => a.DueMs.CompareTo(b.DueMs));
            for (var i = 0; i < pendingNetwork.Count;)
            {
                var ev = pendingNetwork[i];
                if (ev.DueMs <= nowMs)
                {
                    if (ev.WireNote != PitchConstants.WireNoteOff)
                    {
                        if (estimatedFifoDepth >= MaxNetworkFifoSlots)
                        {
                            DroppedOverflowCount++;
                            pendingNetwork.RemoveAt(i);
                            continue;
                        }

                        estimatedFifoDepth++;
                    }

                    result.NetworkEvents.Add(ev);
                    pendingNetwork.RemoveAt(i);
                }
                else
                {
                    i++;
                }
            }
        }

        if (pendingLocal.Count > 0)
        {
            pendingLocal.Sort((a, b) => a.DueMs.CompareTo(b.DueMs));
            for (var i = 0; i < pendingLocal.Count;)
            {
                var ev = pendingLocal[i];
                if (ev.DueMs <= nowMs)
                {
                    result.LocalEvents.Add(ev);
                    pendingLocal.RemoveAt(i);
                }
                else
                {
                    i++;
                }
            }
        }

        return result;
    }

    private void ScheduleNetworkSingle(double nowMs, byte wireNote, byte toneIndex, int stringIndex, int gateMs)
    {
        DrainFifo(nowMs);
        var due = Math.Max(nowMs, nextNetworkSlotMs);

        if (!CanAcceptNetworkSlot(due))
        {
            DroppedOverflowCount++;
            return;
        }

        pendingNetwork.Add(new ScheduledNetworkEvent(due, wireNote, toneIndex, stringIndex));
        TotalScheduledNetworkNotes++;
        nextNetworkSlotMs = due + NetworkSlotQuantumMs;

        RemovePendingNetworkNoteOffs();
        pendingNetwork.Add(new ScheduledNetworkEvent(due + gateMs, PitchConstants.WireNoteOff, 0, stringIndex));
    }

    private void ScheduleLocalString(double attackMs, int stringIndex, int wireNote, int gateMs)
    {
        // Cancel any stale pending local stop/attack for this exact string so re-pluck rings cleanly.
        for (var i = pendingLocal.Count - 1; i >= 0; i--)
        {
            if (pendingLocal[i].StringIndex == stringIndex)
                pendingLocal.RemoveAt(i);
        }

        pendingLocal.Add(new ScheduledLocalEvent(attackMs, stringIndex, wireNote, IsStop: false));
        if (gateMs > 0)
            pendingLocal.Add(new ScheduledLocalEvent(attackMs + gateMs, stringIndex, wireNote, IsStop: true));
    }

    private void RemovePendingNetworkNoteOffs()
    {
        for (var i = pendingNetwork.Count - 1; i >= 0; i--)
        {
            if (pendingNetwork[i].WireNote == PitchConstants.WireNoteOff)
                pendingNetwork.RemoveAt(i);
        }
    }

    private void DrainFifo(double nowMs)
    {
        if (lastFifoDrainMs <= 0)
        {
            lastFifoDrainMs = nowMs;
            return;
        }

        var elapsed = nowMs - lastFifoDrainMs;
        if (elapsed >= NetworkSlotQuantumMs)
        {
            var drained = (int)Math.Floor(elapsed / NetworkSlotQuantumMs);
            estimatedFifoDepth = Math.Max(0, estimatedFifoDepth - drained);
            lastFifoDrainMs += drained * NetworkSlotQuantumMs;
        }
    }

    private bool CanAcceptNetworkSlot(double dueMs)
    {
        var pendingNoteOns = 0;
        foreach (var ev in pendingNetwork)
        {
            if (ev.WireNote != PitchConstants.WireNoteOff && ev.DueMs <= dueMs)
                pendingNoteOns++;
        }

        var futureDrained = Math.Max(0, (int)Math.Floor((dueMs - lastFifoDrainMs) / NetworkSlotQuantumMs));
        var projectedDepth = Math.Max(0, estimatedFifoDepth - futureDrained) + pendingNoteOns;
        return projectedDepth < MaxNetworkFifoSlots;
    }

    private static List<int> CollectStrumOrder(
        ResolvedChord chord,
        StrumDirection direction,
        bool[]? maskOverride,
        int upStrumStringCount)
    {
        var list = new List<int>(PitchConstants.StringCount);
        if (direction == StrumDirection.Down)
        {
            for (var i = 0; i < PitchConstants.StringCount; i++)
            {
                if (chord.Strings[i].IsMuted) continue;
                if (maskOverride is { Length: PitchConstants.StringCount } && !maskOverride[i]) continue;
                list.Add(i);
            }
        }
        else
        {
            for (var i = PitchConstants.StringCount - 1; i >= 0; i--)
            {
                if (chord.Strings[i].IsMuted) continue;
                if (maskOverride is { Length: PitchConstants.StringCount } && !maskOverride[i]) continue;
                list.Add(i);
                if (list.Count >= upStrumStringCount)
                    break;
            }
        }

        return list;
    }

    private static List<int> ThinStringsForNetwork(List<int> active, StrumDirection direction, int maxStrings)
    {
        if (active.Count <= maxStrings)
            return active;

        // Preserve lowest bass/root note and highest melody notes when thinning for network pacing.
        var thinned = new List<int>(maxStrings);
        if (direction == StrumDirection.Down)
        {
            thinned.Add(active[0]);
            var tailStart = active.Count - (maxStrings - 1);
            for (var i = tailStart; i < active.Count; i++)
                thinned.Add(active[i]);
        }
        else
        {
            for (var i = 0; i < maxStrings - 1; i++)
                thinned.Add(active[i]);
            thinned.Add(active[^1]);
        }

        return thinned;
    }
}
