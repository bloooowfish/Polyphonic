using System.Numerics;
using Dalamud.Bindings.ImGui;
using Polyphonic.Core;

namespace Polyphonic.Windows;

internal sealed partial class HudWindow
{
    private const float WheelOuterRadius = 166f;
    private const float WheelInnerRadius = 96f;
    private const float WheelPadding = 12f;
    private const int WedgeSegments = 18;

    private static readonly Vector4 MagentaActiveFill = new(0.86f, 0.16f, 0.54f, 0.86f);
    private static readonly Vector4 MagentaActiveBorder = new(1.0f, 0.48f, 0.80f, 1.0f);
    private static readonly Vector4 WedgeNormalFill = new(0.11f, 0.12f, 0.17f, 0.92f);
    private static readonly Vector4 WedgeHoverFill = new(0.18f, 0.21f, 0.30f, 0.95f);
    private static readonly Vector4 WedgeNormalBorder = new(0.34f, 0.37f, 0.46f, 0.85f);

    private static readonly Vector4 InnerBezelFill = new(0.07f, 0.08f, 0.11f, 0.96f);
    private static readonly Vector4 InnerBezelBorder = new(0.90f, 0.32f, 0.66f, 0.85f);
    private static readonly Vector4 StringIdleColor = new(0.88f, 0.42f, 0.68f, 0.78f);
    private static readonly Vector4 StringActiveColor = new(1.0f, 0.58f, 0.84f, 1.0f);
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

        // Hit-test radial wedges (suppressed while actively pick-swiping across inner strings).
        var relVec = mousePos - center;
        var dist = relVec.Length();
        var hoveredWedge = -1;
        if (!this.pickSwipe.IsSwiping && isCanvasHovered && dist >= WheelInnerRadius && dist <= WheelOuterRadius)
        {
            // Slot I (0) is centered at -90 deg (-PI/2), spanning [-120 deg, -60 deg].
            var angle = MathF.Atan2(relVec.Y, relVec.X);
            var shifted = angle + (2f * MathF.PI / 3f);
            shifted = ((shifted % (2f * MathF.PI)) + (2f * MathF.PI)) % (2f * MathF.PI);
            hoveredWedge = Math.Clamp((int)(shifted / (MathF.PI / 3f)), 0, PitchConstants.SlotsPerPage - 1);
        }

        // Draw the 6 wedges clockwise starting from 12 o'clock.
        const float startBase = -2f * MathF.PI / 3f;
        const float wedgeSpan = MathF.PI / 3f;
        const float gapRad = 0.025f;

        for (var i = 0; i < PitchConstants.SlotsPerPage; i++)
        {
            var slot = page.Slots[i];
            var isActive = i == state.ActiveSlotIndex;
            var isHovered = i == hoveredWedge;
            var a0 = startBase + (i * wedgeSpan) + gapRad;
            var a1 = startBase + ((i + 1) * wedgeSpan) - gapRad;

            var fillCol = ImGui.GetColorU32(
                isActive ? MagentaActiveFill : (isHovered ? WedgeHoverFill : WedgeNormalFill));
            var borderCol = ImGui.GetColorU32(
                isHovered ? UiPalette.CyanHover : (isActive ? MagentaActiveBorder : WedgeNormalBorder));
            var borderThickness = isHovered ? 2.6f : (isActive ? 2.2f : 1.2f);

            DrawAnnularWedge(drawList, center, WheelInnerRadius + 3f, WheelOuterRadius, a0, a1, fillCol, borderCol, borderThickness);

            // Draw Roman numeral and chord label inside wedge.
            var midAngle = (a0 + a1) * 0.5f;
            var midRadius = (WheelInnerRadius + WheelOuterRadius) * 0.5f;
            var textCenter = center + new Vector2(MathF.Cos(midAngle), MathF.Sin(midAngle)) * midRadius;

            var romanSize = ImGui.CalcTextSize(slot.Roman);
            var labelSize = ImGui.CalcTextSize(slot.Label);
            var romanPos = new Vector2(textCenter.X - (romanSize.X * 0.5f), textCenter.Y - romanSize.Y - 1f);
            var labelPos = new Vector2(textCenter.X - (labelSize.X * 0.5f), textCenter.Y + 1f);

            drawList.AddText(romanPos, ImGui.GetColorU32(isActive ? new Vector4(1f, 1f, 1f, 1f) : UiPalette.Muted), slot.Roman);
            drawList.AddText(labelPos, ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 1f)), slot.Label);
        }

        if (hoveredWedge >= 0)
        {
            var hoveredSlot = page.Slots[hoveredWedge];
            var keyText = FormatVirtualKeyShort(this.configuration.Keybinds.GetChordSlotKey(hoveredWedge));
            ImGui.SetTooltip($"{hoveredSlot.Roman}: {hoveredSlot.Label} [{keyText}]\nFrets (S6..S1): {FormatFretsCompact(hoveredSlot.Frets)}");
            if (ImGui.IsMouseClicked(ImGuiMouseButton.Left))
                this.controller.SelectChordSlot(hoveredWedge);
        }

        // Draw inner GUITAR circular bezel.
        drawList.AddCircleFilled(center, WheelInnerRadius, ImGui.GetColorU32(InnerBezelFill), 48);
        drawList.AddCircle(center, WheelInnerRadius, ImGui.GetColorU32(InnerBezelBorder), 48, 2.0f);

        var headerText = "GUITAR";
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

        // Begin or continue guitar pick swipe inside inner bezel, or palm-mute on right-click.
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
                    : $"MIDI {resolvedStr.MappedMidi}, Extended Local";
                ImGui.SetTooltip($"String {sNum} [{sKey}]: {resolvedStr.NoteName} ({rangeTag}, Fret {resolvedStr.Fret})\nClick or drag-swipe across strings to pick · Right-click to mute.");
            }
            else
            {
                ImGui.SetTooltip($"String {sNum} [{sKey}]: Muted (x)\nClick or drag-swipe to pick · Right-click to mute.");
            }
        }
    }

    private static void DrawAnnularWedge(
        ImDrawListPtr drawList,
        Vector2 center,
        float innerR,
        float outerR,
        float startAngle,
        float endAngle,
        uint fillCol,
        uint borderCol,
        float borderThickness)
    {
        var step = (endAngle - startAngle) / WedgeSegments;
        for (var s = 0; s < WedgeSegments; s++)
        {
            var a0 = startAngle + (s * step);
            var a1 = startAngle + ((s + 1) * step);
            var cos0 = MathF.Cos(a0);
            var sin0 = MathF.Sin(a0);
            var cos1 = MathF.Cos(a1);
            var sin1 = MathF.Sin(a1);

            var out0 = center + new Vector2(cos0, sin0) * outerR;
            var out1 = center + new Vector2(cos1, sin1) * outerR;
            var in1 = center + new Vector2(cos1, sin1) * innerR;
            var in0 = center + new Vector2(cos0, sin0) * innerR;

            drawList.AddQuadFilled(out0, out1, in1, in0, fillCol);
            drawList.AddLine(out0, out1, borderCol, borderThickness);
            drawList.AddLine(in0, in1, borderCol, borderThickness);
        }

        var pInStart = center + new Vector2(MathF.Cos(startAngle), MathF.Sin(startAngle)) * innerR;
        var pOutStart = center + new Vector2(MathF.Cos(startAngle), MathF.Sin(startAngle)) * outerR;
        var pInEnd = center + new Vector2(MathF.Cos(endAngle), MathF.Sin(endAngle)) * innerR;
        var pOutEnd = center + new Vector2(MathF.Cos(endAngle), MathF.Sin(endAngle)) * outerR;
        drawList.AddLine(pInStart, pOutStart, borderCol, borderThickness);
        drawList.AddLine(pInEnd, pOutEnd, borderCol, borderThickness);
    }
}
