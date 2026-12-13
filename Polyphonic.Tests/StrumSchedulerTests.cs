using Polyphonic.Core;

namespace Polyphonic.Tests;

public class StrumSchedulerTests
{
    private readonly VoicingEngine voicing = new();

    private ResolvedChord BuildEm7() => voicing.Resolve(
        new ChordSlot { Roman = "I", Label = "Em7", Frets = [0, 2, 2, 0, 3, 3], StrumMask = "111111" },
        PitchConstants.StandardTuning,
        capo: 0,
        RegisterMode.WrittenPlus12,
        OutOfRangePolicy.FoldOctave);

    [Fact]
    public void NetworkStrum_EnforcesHard50MsMinimumInterval()
    {
        var scheduler = new StrumScheduler();
        var chord = BuildEm7();

        // Request an unsafe 15 ms network interval; scheduler must clamp >= 50 ms.
        scheduler.EnqueueStrum(
            chord,
            StrumDirection.Down,
            strumMaskOverride: null,
            networkIntervalMs: 15,
            localDelayMs: 22,
            chordThinningMaxStrings: 6,
            upStrumStringCount: 4,
            autoReleaseGateMs: 450,
            nowMs: 1000.0,
            DispatchMode.LocalPolyphonicHybrid);

        var collectedNet = new List<ScheduledNetworkEvent>();
        var collectedLocal = new List<ScheduledLocalEvent>();

        for (var t = 1000.0; t <= 1400.0; t += 10.0)
        {
            var tick = scheduler.Tick(t);
            collectedNet.AddRange(tick.NetworkEvents);
            collectedLocal.AddRange(tick.LocalEvents);
        }

        var noteOns = collectedNet.Where(e => e.WireNote != PitchConstants.WireNoteOff).ToList();
        Assert.Equal(6, noteOns.Count);

        for (var i = 1; i < noteOns.Count; i++)
        {
            Assert.True(noteOns[i].DueMs - noteOns[i - 1].DueMs >= 50.0);
        }

        // Local leg must pace independently at 22 ms!
        var localAttacks = collectedLocal.Where(e => !e.IsStop).ToList();
        Assert.Equal(6, localAttacks.Count);
        for (var i = 1; i < localAttacks.Count; i++)
        {
            Assert.Equal(22.0, localAttacks[i].DueMs - localAttacks[i - 1].DueMs, 0.01);
        }
    }

    [Fact]
    public void ChordThinning_ReducesNetworkStringsWhileKeepingFullLocalPolyphony()
    {
        var scheduler = new StrumScheduler();
        var chord = BuildEm7();

        scheduler.EnqueueStrum(
            chord,
            StrumDirection.Down,
            strumMaskOverride: null,
            networkIntervalMs: 50,
            localDelayMs: 0,
            chordThinningMaxStrings: 4,
            upStrumStringCount: 4,
            autoReleaseGateMs: 300,
            nowMs: 500.0,
            DispatchMode.LocalPolyphonicHybrid);

        var netNotes = new List<ScheduledNetworkEvent>();
        var localAttacks = new List<ScheduledLocalEvent>();
        for (var t = 500.0; t <= 900.0; t += 25.0)
        {
            var tick = scheduler.Tick(t);
            netNotes.AddRange(tick.NetworkEvents.Where(e => e.WireNote != PitchConstants.WireNoteOff));
            localAttacks.AddRange(tick.LocalEvents.Where(e => !e.IsStop));
        }

        Assert.Equal(4, netNotes.Count);
        Assert.Equal(0, netNotes[0].StringIndex); // Preserves bass S6
        Assert.Equal(5, netNotes[^1].StringIndex); // Preserves treble S1
        Assert.Equal(6, localAttacks.Count); // Full 6-string local attack at 0 ms
        Assert.All(localAttacks, a => Assert.Equal(500.0, a.DueMs, 0.01));
    }

    [Fact]
    public void UpStrum_RespectsUpStrumStringCountAndOrder()
    {
        var scheduler = new StrumScheduler();
        var chord = BuildEm7();

        scheduler.EnqueueStrum(
            chord,
            StrumDirection.Up,
            strumMaskOverride: null,
            networkIntervalMs: 50,
            localDelayMs: 20,
            chordThinningMaxStrings: 6,
            upStrumStringCount: 3,
            autoReleaseGateMs: 400,
            nowMs: 100.0,
            DispatchMode.VanillaNetwork);

        var tick = scheduler.Tick(300.0);
        var noteOns = tick.NetworkEvents.Where(e => e.WireNote != PitchConstants.WireNoteOff).ToList();

        Assert.Equal(3, noteOns.Count);
        Assert.Equal(new[] { 5, 4, 3 }, noteOns.Select(n => n.StringIndex).ToArray());
        Assert.Empty(tick.LocalEvents); // Mode A produces zero Mode B local events
    }

    [Fact]
    public void RePluck_CancelsPriorPendingStopForSameString_And_DampAllClearsQueue()
    {
        var scheduler = new StrumScheduler();

        scheduler.EnqueuePluck(stringIndex: 5, midi: 64, autoReleaseGateMs: 300, nowMs: 100.0, DispatchMode.LocalPolyphonicHybrid);
        var first = scheduler.Tick(100.0);
        Assert.Single(first.LocalEvents, e => !e.IsStop);

        // Re-pluck string 5 at 250 ms before first gate (400 ms) expires.
        scheduler.EnqueuePluck(stringIndex: 5, midi: 67, autoReleaseGateMs: 300, nowMs: 250.0, DispatchMode.LocalPolyphonicHybrid);
        var atOldGate = scheduler.Tick(400.0);
        Assert.DoesNotContain(atOldGate.LocalEvents, e => e.IsStop);

        var atNewGate = scheduler.Tick(550.0);
        Assert.Contains(atNewGate.LocalEvents, e => e.IsStop && e.StringIndex == 5);

        // Enqueue damp all
        scheduler.EnqueueDampAll(600.0);
        var damp = scheduler.Tick(600.0);
        Assert.Contains(damp.NetworkEvents, e => e.WireNote == PitchConstants.WireNoteOff);
        Assert.Equal(6, damp.LocalEvents.Count(e => e.IsStop));
    }

    [Fact]
    public void EightSlotFifoGuard_PreventsOverflowDropsBeyondEightQueuedNotes()
    {
        var scheduler = new StrumScheduler();
        for (var i = 0; i < 12; i++)
            scheduler.EnqueuePluck(i % 6, 60 + (i % 12), 200, nowMs: 1000.0, DispatchMode.VanillaNetwork);

        // Drain immediately at 1000 ms; only <= 8 slots fit in FIFO before 50 ms drains occur.
        var tick = scheduler.Tick(1000.0);
        var dispatched = tick.NetworkEvents.Count(e => e.WireNote != PitchConstants.WireNoteOff);
        Assert.True(dispatched <= StrumScheduler.MaxNetworkFifoSlots);
        Assert.True(scheduler.DroppedOverflowCount > 0);
    }

    [Fact]
    public void HoldUntilRelease_SustainsPastFixedGate_And_EnqueueReleaseStringStopsSingleString()
    {
        var scheduler = new StrumScheduler();
        scheduler.EnqueuePluck(
            stringIndex: 0,
            midi: 52,
            autoReleaseGateMs: 450,
            nowMs: 100.0,
            DispatchMode.LocalPolyphonicHybrid,
            holdUntilRelease: true,
            maxSustainMs: 4000);

        scheduler.EnqueuePluck(
            stringIndex: 5,
            midi: 76,
            autoReleaseGateMs: 450,
            nowMs: 150.0,
            DispatchMode.LocalPolyphonicHybrid,
            holdUntilRelease: true,
            maxSustainMs: 4000);

        var tInitial = scheduler.Tick(200.0);
        Assert.Equal(2, tInitial.LocalEvents.Count(e => !e.IsStop));

        // Past 450 ms gate (at 1000 ms), neither held string should auto-stop yet.
        var tMid = scheduler.Tick(1000.0);
        Assert.Empty(tMid.LocalEvents);
        Assert.DoesNotContain(tMid.NetworkEvents, e => e.WireNote == PitchConstants.WireNoteOff);

        // Release string 5 while string 0 stays held: stops string 5 locally without premature network NoteOff.
        scheduler.EnqueueReleaseString(5, 1100.0, sendNetworkNoteOff: false);
        var tRel5 = scheduler.Tick(1100.0);
        Assert.Single(tRel5.LocalEvents, e => e.IsStop && e.StringIndex == 5);
        Assert.DoesNotContain(tRel5.NetworkEvents, e => e.WireNote == PitchConstants.WireNoteOff);

        // Safety ceiling stops string 0 at 100 + 4000 = 4100 ms and trailing network NoteOff at 150 + 4000 = 4150 ms.
        var tBeforeCeiling = scheduler.Tick(4099.0);
        Assert.Empty(tBeforeCeiling.LocalEvents);

        var tCeiling = scheduler.Tick(4150.0);
        Assert.Contains(tCeiling.LocalEvents, e => e.IsStop && e.StringIndex == 0);
        Assert.Contains(tCeiling.NetworkEvents, e => e.WireNote == PitchConstants.WireNoteOff);
    }

    [Fact]
    public void UnlimitedSustain_AndExtendedLocalWireNote_SchedulesNoTimeoutAndFoldsOnlyNetworkLeg()
    {
        var scheduler = new StrumScheduler();
        scheduler.EnqueuePluck(
            stringIndex: 0,
            midi: 40, // E2 (outside C3..C6)
            autoReleaseGateMs: 450,
            nowMs: 100.0,
            DispatchMode.LocalPolyphonicHybrid,
            holdUntilRelease: true,
            maxSustainMs: 0);

        var tInitial = scheduler.Tick(100.0);
        var localAttack = Assert.Single(tInitial.LocalEvents, e => !e.IsStop);
        Assert.Equal(16, localAttack.WireNote); // 40 - 24 = 16 (unfolded local pitch)

        var netAttack = Assert.Single(tInitial.NetworkEvents, e => e.WireNote != PitchConstants.WireNoteOff);
        Assert.Equal(28, netAttack.WireNote); // Folded E3 (52) - 24 = 28 for network safety

        // Advance well past old 6000 ms cap: no local auto-stop should be scheduled when maxSustainMs == 0.
        var tLong = scheduler.Tick(25000.0);
        Assert.DoesNotContain(tLong.LocalEvents, e => e.IsStop);
    }
}
