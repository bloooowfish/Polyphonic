using Dalamud.Game.ClientState.Keys;
using Polyphonic.Core;

namespace Polyphonic.Tests;

public sealed class BugfixRegressionTests
{
    [Fact]
    public void ConsumedKeyTracker_KeepsConsumedModifierHeldUntilPhysicalRelease()
    {
        var tracker = new ConsumedKeyTracker();
        var physicallyDown = true;

        // Frame 1: raw Dalamud key is down, consumed via SetRawValue(W, 0).
        Assert.True(tracker.IsDown(VirtualKey.W, rawDalamudDown: true, _ => physicallyDown));
        tracker.MarkConsumed(VirtualKey.W);

        // Frame 2+: raw Dalamud key reads false, but key is still physically held -> must remain down.
        Assert.True(tracker.IsDown(VirtualKey.W, rawDalamudDown: false, _ => physicallyDown));
        Assert.True(tracker.IsDown(VirtualKey.R, rawDalamudDown: true, _ => true));
        tracker.MarkConsumed(VirtualKey.R);
        Assert.True(tracker.IsDown(VirtualKey.R, rawDalamudDown: false, _ => true));

        // Physical release drops W immediately without touching R.
        physicallyDown = false;
        Assert.False(tracker.IsDown(VirtualKey.W, rawDalamudDown: false, _ => physicallyDown));
        Assert.True(tracker.IsDown(VirtualKey.R, rawDalamudDown: false, _ => true));

        // Clear resets all tracked keys.
        tracker.Clear();
        Assert.Equal(0, tracker.Count);
        Assert.False(tracker.IsDown(VirtualKey.R, rawDalamudDown: false, _ => true));
    }

    [Theory]
    [InlineData(5u, "Flute", "sound/instruments/005flute.scd", InstrumentCategory.Woodwinds)]
    [InlineData(19u, "Saxophone", "sound/instruments/019sax.scd", InstrumentCategory.Woodwinds)]
    [InlineData(15u, "Trumpet", "sound/instruments/015trumpet.scd", InstrumentCategory.Brass)]
    [InlineData(16u, "Trombone", "sound/instruments/016trombone.scd", InstrumentCategory.Brass)]
    [InlineData(17u, "Tuba", "sound/instruments/017tuba.scd", InstrumentCategory.Brass)]
    [InlineData(18u, "Horn", "sound/instruments/018horn.scd", InstrumentCategory.Brass)]
    [InlineData(6u, "Oboe", "sound/instruments/006oboe.scd", InstrumentCategory.Woodwinds)]
    [InlineData(7u, "Clarinet", "sound/instruments/007clarinet.scd", InstrumentCategory.Woodwinds)]
    [InlineData(8u, "Fife", "sound/instruments/008fife.scd", InstrumentCategory.Woodwinds)]
    [InlineData(9u, "Panpipes", "sound/instruments/009panflute.scd", InstrumentCategory.Woodwinds)]
    [InlineData(99u, "Pan Flute", "", InstrumentCategory.Woodwinds)]
    [InlineData(100u, "フルート", "", InstrumentCategory.Woodwinds)]
    [InlineData(101u, "サックス", "", InstrumentCategory.Woodwinds)]
    public void InstrumentClassifier_KeepsFluteAndSaxophoneInWoodwinds_WithoutLuteSubstringCollision(
        uint rowId,
        string name,
        string scdPath,
        InstrumentCategory expected)
    {
        var info = new PerformInstrumentInfo(rowId, name, scdPath, 0, 0, false);
        Assert.Equal(expected, InstrumentClassifier.Classify(info));
    }
}
