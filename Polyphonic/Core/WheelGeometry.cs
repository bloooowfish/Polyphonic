namespace Polyphonic.Core;

public static class WheelGeometry
{
    /// <summary>
    /// Computes inner and outer half-gap angular insets so adjacent radial wedges keep a
    /// uniform parallel pixel gap from inner radius to outer radius instead of fanning outward.
    /// </summary>
    public static (float InnerInsetRad, float OuterInsetRad) ComputeParallelWedgeInsets(
        float innerR,
        float outerR,
        float gapPx)
    {
        var halfGap = MathF.Max(0f, gapPx * 0.5f);
        var innerInset = MathF.Asin(Math.Clamp(halfGap / MathF.Max(1f, innerR), 0f, 0.45f));
        var outerInset = MathF.Asin(Math.Clamp(halfGap / MathF.Max(1f, outerR), 0f, 0.45f));
        return (innerInset, outerInset);
    }
}
