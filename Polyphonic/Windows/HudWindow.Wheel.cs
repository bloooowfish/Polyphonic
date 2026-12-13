using System.Numerics;
using Dalamud.Bindings.ImGui;
using Polyphonic.Core;

namespace Polyphonic.Windows;

internal sealed partial class HudWindow
{
    private const float WheelOuterRadius = 166f;
    private const float WheelInnerRadius = 96f;
    private const float WheelPadding = 14f;
    private const float WedgeGapPx = 6f;
    private const int WedgeSegments = 24;

    private static Vector4 MagentaActiveFill => PolyTheme.Accent with { W = 0.88f };
    private static Vector4 MagentaActiveBorder => PolyTheme.AccentHover;
    private static Vector4 WedgeNormalFill => PolyTheme.Surface with { W = 0.94f };
    private static Vector4 WedgeHoverFill => PolyTheme.SurfaceHover with { W = 0.96f };
    private static Vector4 WedgeNormalBorder => PolyTheme.BorderStrong;

    private static Vector4 InnerBezelFill => PolyTheme.Sidebar with { W = 0.97f };
    private static Vector4 InnerBezelBorder => PolyTheme.Accent with { W = 0.85f };
    private static Vector4 StringIdleColor => Vector4.Lerp(PolyTheme.Accent, PolyTheme.TextMuted, 0.25f) with { W = 0.78f };
    private static Vector4 StringActiveColor => Vector4.Lerp(PolyTheme.AccentHover, Vector4.One, 0.28f) with { W = 1.0f };
    private static readonly Vector4 StringMutedColor = new(0.45f, 0.47f, 0.52f, 0.55f);
    private static readonly Vector4 StringHoverBg = new(0.18f, 0.85f, 1.0f, 0.14f);

    private void DrawRadialWheelWithInnerStrings(
        PerformanceRuntimeState state,
        SongPreset preset,
        ResolvedChord? resolved,
        double nowMs,
        double frameDtMs)
    {
        var pageCount = Math.Max(1, preset.Pages.Count);
        var page = preset.Pages[Math.Clamp(state.ActivePageIndex, 0, pageCount - 1)];
        var availWidth = ImGui.GetContentRegionAvail().X;
        var wheelDiameter = (WheelOuterRadius + WheelPadding) * 2f;
        var startPos = ImGui.GetCursorScreenPos();
        var offsetX = MathF.Max(0f, (availWidth - wheelDiameter) * 0.5f);
        var canvasTopLeft = new Vector2(startPos.X + offsetX, startPos.Y);
        var center = canvasTopLeft + new Vector2(WheelOuterRadius + WheelPadding, WheelOuterRadius + WheelPadding);

        var drawList = ImGui.GetWindowDrawList();
        ImGui.SetCursorScreenPos(canvasTopLeft);
        ImGui.InvisibleButton("##PolyRadialWheelCanvas", new Vector2(wheelDiameter, wheelDiameter));
        var isCanvasHovered = ImGui.IsItemHovered();
        var mousePos = ImGui.GetMousePos();

        // Subtle outer studio halo around the radial wheel.
        drawList.AddCircleFilled(center, WheelOuterRadius + 6f, PolyTheme.U32(PolyTheme.Sidebar with { W = 0.55f }), 64);
        drawList.AddCircle(center, WheelOuterRadius + 6f, PolyTheme.U32(PolyTheme.Border), 64, 1.2f);

        // Hit-test radial wedges (suppressed while actively pick-swiping across inner strings).
        var relVec = mousePos - center;
        var dist = relVec.Length();
        var hoveredWedge = -1;
        if (!this.pickSwipe.IsSwiping && isCanvasHovered && dist >= WheelInnerRadius && dist <= WheelOuterRadius)
        {
            var angle = MathF.Atan2(relVec.Y, relVec.X);
            var shifted = angle + (2f * MathF.PI / 3f);
            shifted = ((shifted % (2f * MathF.PI)) + (2f * MathF.PI)) % (2f * MathF.PI);
            hoveredWedge = Math.Clamp((int)(shifted / (MathF.PI / 3f)), 0, PitchConstants.SlotsPerPage - 1);
        }

        // Draw the 6 wedges clockwise starting from 12 o'clock with parallel pixel-uniform gaps.
        const float startBase = -2f * MathF.PI / 3f;
        const float wedgeSpan = MathF.PI / 3f;
        const float innerWedgeRadius = WheelInnerRadius + 4f;
        var (inInset, outInset) = WheelGeometry.ComputeParallelWedgeInsets(innerWedgeRadius, WheelOuterRadius, WedgeGapPx);

        for (var i = 0; i < PitchConstants.SlotsPerPage; i++)
        {
            var slot = page.Slots[i];
            var isActive = i == state.ActiveSlotIndex;
            var isHovered = i == hoveredWedge;
            var rawStart = startBase + (i * wedgeSpan);
            var rawEnd = startBase + ((i + 1) * wedgeSpan);

            var fillCol = ImGui.GetColorU32(
                isActive ? MagentaActiveFill : (isHovered ? WedgeHoverFill : WedgeNormalFill));
            var borderCol = ImGui.GetColorU32(
                isHovered ? UiPalette.CyanHover : (isActive ? MagentaActiveBorder : WedgeNormalBorder));
            var borderThickness = isHovered ? 2.4f : (isActive ? 2.0f : 1.2f);

            DrawAnnularWedge(
                drawList,
                center,
                innerWedgeRadius,
                WheelOuterRadius,
                rawStart + inInset,
                rawEnd - inInset,
                rawStart + outInset,
                rawEnd - outInset,
                fillCol,
                borderCol,
                borderThickness);

            var midAngle = (rawStart + rawEnd) * 0.5f;
            var midRadius = (innerWedgeRadius + WheelOuterRadius) * 0.5f;
            var textCenter = center + new Vector2(MathF.Cos(midAngle), MathF.Sin(midAngle)) * midRadius;

            var romanSize = ImGui.CalcTextSize(slot.Roman);
            var labelSize = ImGui.CalcTextSize(slot.Label);
            var romanPos = new Vector2(textCenter.X - (romanSize.X * 0.5f), textCenter.Y - romanSize.Y - 1f);
            var labelPos = new Vector2(textCenter.X - (labelSize.X * 0.5f), textCenter.Y + 1f);

            var activeContrast = PolyTheme.ContrastText(MagentaActiveFill);
            var romanCol = isActive ? activeContrast with { W = 0.86f } : UiPalette.Muted;
            var labelCol = isActive ? activeContrast : PolyTheme.TextStrong;
            drawList.AddText(romanPos, ImGui.GetColorU32(romanCol), slot.Roman);
            drawList.AddText(labelPos, ImGui.GetColorU32(labelCol), slot.Label);
        }

        if (hoveredWedge >= 0)
        {
            var hoveredSlot = page.Slots[hoveredWedge];
            var keyText = FormatVirtualKeyShort(this.configuration.Keybinds.GetChordSlotKey(hoveredWedge));
            ImGui.SetTooltip(Loc.Tf("hud.wheel.wedge_tip", hoveredSlot.Roman, hoveredSlot.Label, keyText, FormatFretsCompact(hoveredSlot.Frets)));
            if (ImGui.IsMouseClicked(ImGuiMouseButton.Left))
                this.controller.SelectChordSlot(hoveredWedge);
        }

        // Draw inner GUITAR circular bezel.
        drawList.AddCircleFilled(center, WheelInnerRadius, ImGui.GetColorU32(InnerBezelFill), 56);
        drawList.AddCircle(center, WheelInnerRadius, ImGui.GetColorU32(InnerBezelBorder), 56, 2.0f);

        var headerText = resolved?.Label ?? Loc.T("hud.wheel.guitar");
        var headerSize = ImGui.CalcTextSize(headerText);
        drawList.AddText(
            new Vector2(center.X - (headerSize.X * 0.5f), center.Y - WheelInnerRadius + 10f),
            ImGui.GetColorU32(InnerBezelBorder),
            headerText);

        // Draw 6 inner horizontal strings and collect geometry for pick-swipe intersection.
        var stringsTop = center.Y - 56f;
        const float rowStep = 21f;
        var hoveredStringIdx = -1;
        Span<StringGeometry> geometries = stackalloc StringGeometry[PitchConstants.StringCount];

        for (var displayRow = 0; displayRow < PitchConstants.StringCount; displayRow++)
        {
            var stringIdx = this.GetStringIndexForDisplayRow(displayRow);
            var stringNum = PitchConstants.StringCount - stringIdx;
            var yCenter = stringsTop + (displayRow * rowStep);
            var dy = yCenter - center.Y;
            var halfChord = MathF.Sqrt(MathF.Max(100f, (WheelInnerRadius * WheelInnerRadius) - (dy * dy))) - 10f;
            var rowMin = new Vector2(center.X - halfChord, yCenter - (rowStep * 0.45f));
            var rowMax = new Vector2(center.X + halfChord, yCenter + (rowStep * 0.45f));
            geometries[displayRow] = new StringGeometry(stringIdx, yCenter, rowMin.X + 18f, rowMax.X - 58f);

            var isRowHovered = isCanvasHovered &&
                               mousePos.X >= rowMin.X && mousePos.X <= rowMax.X &&
                               mousePos.Y >= rowMin.Y && mousePos.Y <= rowMax.Y;

            if (isRowHovered)
            {
                hoveredStringIdx = stringIdx;
                drawList.AddRectFilled(rowMin, rowMax, ImGui.GetColorU32(StringHoverBg), 4f);
            }

            this.DrawSingleStringRow(
                drawList,
                stringIdx,
                stringNum,
                rowMin.X,
                rowMax.X,
                yCenter,
                state,
                resolved,
                nowMs,
                compactInner: true);
        }

        if (isCanvasHovered && dist < WheelInnerRadius)
        {
            if (ImGui.IsMouseClicked(ImGuiMouseButton.Left))
            {
                this.swipingOnCompact = false;
                var hit = this.pickSwipe.BeginSwipe(mousePos.X, mousePos.Y, geometries, rowStep * 0.48f, nowMs);
                if (hit.HasValue)
                    this.DispatchPickHit(hit.Value, delayOffsetMs: 0.0);
            }
            else if (ImGui.IsMouseClicked(ImGuiMouseButton.Right))
            {
                this.controller.TriggerPalmMute();
            }
        }

        if (!this.swipingOnCompact)
            this.ProcessActiveSwipe(drawList, mousePos, geometries, nowMs, frameDtMs);

        if (!this.pickSwipe.IsSwiping && hoveredStringIdx >= 0)
        {
            var resolvedStr = resolved is not null ? resolved.Strings[hoveredStringIdx] : default;
            var sNum = PitchConstants.StringCount - hoveredStringIdx;
            var sKey = FormatVirtualKeyShort(this.configuration.Keybinds.GetStringKey(hoveredStringIdx));
            if (resolved is not null && !resolvedStr.IsMuted)
            {
                var rangeTag = resolvedStr.MappedMidi is >= PitchConstants.MinMidi and <= PitchConstants.MaxMidi
                    ? $"Offset {resolvedStr.FfxivOffset:D2}"
                    : $"MIDI {resolvedStr.MappedMidi}, Ext";
                ImGui.SetTooltip(Loc.Tf("hud.wheel.string_tip", sNum, sKey, resolvedStr.NoteName, rangeTag, resolvedStr.Fret));
            }
            else
            {
                ImGui.SetTooltip(Loc.Tf("hud.wheel.string_muted_tip", sNum, sKey));
            }
        }
    }

    private static unsafe void DrawAnnularWedge(
        ImDrawListPtr drawList,
        Vector2 center,
        float innerR,
        float outerR,
        float innerStartAngle,
        float innerEndAngle,
        float outerStartAngle,
        float outerEndAngle,
        uint fillCol,
        uint borderCol,
        float borderThickness)
    {
        Span<Vector2> outline = stackalloc Vector2[(WedgeSegments + 1) * 2];

        for (var s = 0; s <= WedgeSegments; s++)
        {
            var t = s / (float)WedgeSegments;
            var outA = outerStartAngle + ((outerEndAngle - outerStartAngle) * t);
            var inA = innerStartAngle + ((innerEndAngle - innerStartAngle) * t);

            var outPt = center + new Vector2(MathF.Cos(outA), MathF.Sin(outA)) * outerR;
            var inPt = center + new Vector2(MathF.Cos(inA), MathF.Sin(inA)) * innerR;

            outline[s] = outPt;
            outline[((WedgeSegments + 1) * 2) - 1 - s] = inPt;

            if (s > 0)
            {
                var prevOut = outline[s - 1];
                var prevIn = outline[((WedgeSegments + 1) * 2) - s];
                drawList.AddQuadFilled(prevOut, outPt, inPt, prevIn, fillCol);
            }
        }

        fixed (Vector2* ptr = outline)
            drawList.AddPolyline(ptr, outline.Length, borderCol, ImDrawFlags.Closed, borderThickness);
    }
}
