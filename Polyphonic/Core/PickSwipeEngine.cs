namespace Polyphonic.Core;

public readonly record struct StringGeometry(int StringIndex, float Y, float MinX, float MaxX);

public readonly record struct PickCrossHit(int StringIndex, float FractionT, int Direction);

public readonly record struct PickTrailPoint(float X, float Y, double TimeMs);

/// <summary>
/// Frame-interpolated guitar pick swipe engine.
/// Tracks mouse line-segment intersections against 6 horizontal strings so fast flicks
/// never skip strings, back-and-forth dragging strums continuously, and jitter cooldowns
/// prevent double-triggers at string boundaries.
/// </summary>
public sealed class PickSwipeEngine
{
    public const double DefaultRetriggerCooldownMs = 45.0;
    public const double TrailLifetimeMs = 140.0;
    public const float HorizontalMarginPx = 8.0f;
    private const int MaxTrailPoints = 20;

    private readonly double[] lastTriggeredMs = new double[PitchConstants.StringCount];
    private readonly List<PickTrailPoint> trail = [];
    private float lastX;
    private float lastY;

    public PickSwipeEngine()
    {
        Reset();
    }

    public bool IsSwiping { get; private set; }
    public bool HadHitInCurrentSwipe { get; private set; }

    public PickCrossHit? BeginSwipe(
        float x,
        float y,
        ReadOnlySpan<StringGeometry> strings,
        float clickHalfHeightPx,
        double nowMs)
    {
        IsSwiping = true;
        HadHitInCurrentSwipe = false;
        lastX = x;
        lastY = y;

        trail.Clear();
        trail.Add(new PickTrailPoint(x, y, nowMs));

        var bestIdx = -1;
        var bestDist = float.MaxValue;
        for (var i = 0; i < strings.Length; i++)
        {
            var s = strings[i];
            if (s.StringIndex is < 0 or >= PitchConstants.StringCount)
                continue;

            if (x < s.MinX - HorizontalMarginPx || x > s.MaxX + HorizontalMarginPx)
                continue;

            var dy = MathF.Abs(y - s.Y);
            if (dy <= clickHalfHeightPx && dy < bestDist)
            {
                bestDist = dy;
                bestIdx = s.StringIndex;
            }
        }

        if (bestIdx >= 0)
        {
            lastTriggeredMs[bestIdx] = nowMs;
            HadHitInCurrentSwipe = true;
            return new PickCrossHit(bestIdx, 0f, 0);
        }

        return null;
    }

    public List<PickCrossHit> UpdateSwipe(
        float x,
        float y,
        ReadOnlySpan<StringGeometry> strings,
        double nowMs,
        double cooldownMs = DefaultRetriggerCooldownMs)
    {
        var hits = new List<PickCrossHit>(PitchConstants.StringCount);
        if (!IsSwiping)
            return hits;

        AppendTrailPoint(x, y, nowMs);

        var dy = y - lastY;
        if (MathF.Abs(dy) < 0.25f)
        {
            lastX = x;
            lastY = y;
            return hits;
        }

        var direction = dy > 0f ? 1 : -1;
        for (var i = 0; i < strings.Length; i++)
        {
            var s = strings[i];
            if (s.StringIndex is < 0 or >= PitchConstants.StringCount)
                continue;

            var crossed = direction > 0
                ? (lastY < s.Y && y >= s.Y)
                : (lastY > s.Y && y <= s.Y);
            if (!crossed)
                continue;

            var t = Math.Clamp((s.Y - lastY) / dy, 0f, 1f);
            var crossX = lastX + ((x - lastX) * t);
            if (crossX < s.MinX - HorizontalMarginPx || crossX > s.MaxX + HorizontalMarginPx)
                continue;

            if (nowMs - lastTriggeredMs[s.StringIndex] < cooldownMs)
                continue;

            hits.Add(new PickCrossHit(s.StringIndex, t, direction));
        }

        if (hits.Count > 1)
            hits.Sort((a, b) => a.FractionT.CompareTo(b.FractionT));

        for (var i = 0; i < hits.Count; i++)
        {
            lastTriggeredMs[hits[i].StringIndex] = nowMs;
            HadHitInCurrentSwipe = true;
        }

        lastX = x;
        lastY = y;
        return hits;
    }

    public bool EndSwipe()
    {
        var hadHit = HadHitInCurrentSwipe;
        IsSwiping = false;
        HadHitInCurrentSwipe = false;
        trail.Clear();
        return hadHit;
    }

    public IReadOnlyList<PickTrailPoint> GetActiveTrail(double nowMs)
    {
        PruneTrail(nowMs);
        return trail;
    }

    public void Reset()
    {
        IsSwiping = false;
        HadHitInCurrentSwipe = false;
        lastX = 0f;
        lastY = 0f;
        trail.Clear();
        Array.Fill(lastTriggeredMs, -10000.0);
    }

    private void AppendTrailPoint(float x, float y, double nowMs)
    {
        PruneTrail(nowMs);
        trail.Add(new PickTrailPoint(x, y, nowMs));
        if (trail.Count > MaxTrailPoints)
            trail.RemoveAt(0);
    }

    private void PruneTrail(double nowMs)
    {
        for (var i = trail.Count - 1; i >= 0; i--)
        {
            if (nowMs - trail[i].TimeMs > TrailLifetimeMs)
                trail.RemoveAt(i);
        }
    }
}
