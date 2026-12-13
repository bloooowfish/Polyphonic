using Polyphonic.Core;

namespace Polyphonic.Tests;

public class PickSwipeEngineTests
{
    private static StringGeometry[] BuildStandardGeometries() =>
    [
        new(5, 100f, 50f, 250f), // S1 top
        new(4, 120f, 50f, 250f), // S2
        new(3, 140f, 50f, 250f), // S3
        new(2, 160f, 50f, 250f), // S4
        new(1, 180f, 50f, 250f), // S5
        new(0, 200f, 50f, 250f), // S6 bottom
    ];

    [Fact]
    public void BeginSwipe_DirectClickHitsNearestString_WhileWhitespaceStartsQuietly()
    {
        var engine = new PickSwipeEngine();
        var strings = BuildStandardGeometries();

        var hit = engine.BeginSwipe(120f, 139f, strings, clickHalfHeightPx: 9f, nowMs: 100.0);
        Assert.NotNull(hit);
        Assert.Equal(3, hit.Value.StringIndex);
        Assert.True(engine.IsSwiping);
        Assert.True(engine.EndSwipe());

        var emptyHit = engine.BeginSwipe(120f, 80f, strings, clickHalfHeightPx: 9f, nowMs: 200.0);
        Assert.Null(emptyHit);
        Assert.True(engine.IsSwiping);
        Assert.False(engine.EndSwipe());
    }

    [Fact]
    public void FastSingleFrameFlick_CapturesAllSixStringsInExactCrossingOrder()
    {
        var engine = new PickSwipeEngine();
        var strings = BuildStandardGeometries();

        // Start above S1 and flick all the way below S6 in 1 frame.
        Assert.Null(engine.BeginSwipe(140f, 85f, strings, clickHalfHeightPx: 9f, nowMs: 500.0));
        var hits = engine.UpdateSwipe(145f, 215f, strings, nowMs: 516.0);

        Assert.Equal(6, hits.Count);
        Assert.Equal(new[] { 5, 4, 3, 2, 1, 0 }, hits.Select(h => h.StringIndex).ToArray());
        Assert.All(hits, h => Assert.Equal(1, h.Direction));
        for (var i = 1; i < hits.Count; i++)
            Assert.True(hits[i].FractionT > hits[i - 1].FractionT);
        Assert.True(engine.EndSwipe());
    }

    [Fact]
    public void BackAndForthSwipe_RespectsCooldownAndReTriggersOnReverseAfterCooldown()
    {
        var engine = new PickSwipeEngine();
        var strings = BuildStandardGeometries();

        engine.BeginSwipe(140f, 85f, strings, clickHalfHeightPx: 9f, nowMs: 1000.0);
        var downHits = engine.UpdateSwipe(140f, 150f, strings, nowMs: 1016.0);
        Assert.Equal(new[] { 5, 4, 3 }, downHits.Select(h => h.StringIndex).ToArray());

        // Immediate jitter back over S3 within 45 ms cooldown must be suppressed.
        var jitterHits = engine.UpdateSwipe(140f, 130f, strings, nowMs: 1030.0);
        Assert.Empty(jitterHits);

        // After cooldown (>= 45 ms), swiping upward over S4/S1 re-triggers in reverse direction.
        var upHits = engine.UpdateSwipe(140f, 90f, strings, nowMs: 1100.0);
        Assert.Equal(new[] { 4, 5 }, upHits.Select(h => h.StringIndex).ToArray());
        Assert.All(upHits, h => Assert.Equal(-1, h.Direction));
    }

    [Fact]
    public void SwipeOutsideHorizontalBounds_DoesNotTriggerStrings()
    {
        var engine = new PickSwipeEngine();
        var strings = BuildStandardGeometries();

        engine.BeginSwipe(20f, 80f, strings, clickHalfHeightPx: 9f, nowMs: 100.0);
        var hits = engine.UpdateSwipe(20f, 220f, strings, nowMs: 120.0);
        Assert.Empty(hits);
        Assert.False(engine.EndSwipe());
    }
}
