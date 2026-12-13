using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Polyphonic.Core;

namespace Polyphonic.Windows;

internal sealed partial class HudWindow
{
    private void DrawCompactStrip(
        PerformanceRuntimeState state,
        SongPreset preset,
        ResolvedChord? resolved,
        double nowMs,
        double frameDtMs)
    {
        var pageCount = Math.Max(1, preset.Pages.Count);
        var page = preset.Pages[Math.Clamp(state.ActivePageIndex, 0, pageCount - 1)];

        // 6-slot horizontal chord strip.
        var availW = ImGui.GetContentRegionAvail().X;
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var btnW = MathF.Max(46f, (availW - (spacing * (PitchConstants.SlotsPerPage - 1))) / PitchConstants.SlotsPerPage);

        for (var i = 0; i < PitchConstants.SlotsPerPage; i++)
        {
            if (i > 0)
                ImGui.SameLine();

            var slot = page.Slots[i];
            var isActive = i == state.ActiveSlotIndex;
            if (isActive)
            {
                ImGui.PushStyleColor(ImGuiCol.Button, MagentaActiveFill);
                ImGui.PushStyleColor(ImGuiCol.ButtonHovered, MagentaActiveBorder);
                ImGui.PushStyleColor(ImGuiCol.Text, PolyTheme.ContrastText(MagentaActiveFill));
            }

            if (ImGui.Button($"{slot.Roman}\n{slot.Label}##CompactSlot_{i}", new Vector2(btnW, 38f)))
                this.controller.SelectChordSlot(i);

            if (isActive)
                ImGui.PopStyleColor(3);
        }

        ImGui.Spacing();

        // Compact horizontal 6-string visualizer.
        var stripHeight = 6f * 20f + 8f;
        var stripPos = ImGui.GetCursorScreenPos();
        var stripWidth = MathF.Max(220f, ImGui.GetContentRegionAvail().X);
        var drawList = ImGui.GetWindowDrawList();

        drawList.AddRectFilled(
            stripPos,
            new Vector2(stripPos.X + stripWidth, stripPos.Y + stripHeight),
            ImGui.GetColorU32(InnerBezelFill),
            6f);
        drawList.AddRect(
            stripPos,
            new Vector2(stripPos.X + stripWidth, stripPos.Y + stripHeight),
            ImGui.GetColorU32(InnerBezelBorder),
            6f);

        ImGui.InvisibleButton("##CompactStringStripCanvas", new Vector2(stripWidth, stripHeight));
        var isHovered = ImGui.IsItemHovered();
        var mousePos = ImGui.GetMousePos();
        var hoveredStringIdx = -1;
        Span<StringGeometry> geometries = stackalloc StringGeometry[PitchConstants.StringCount];

        for (var displayRow = 0; displayRow < PitchConstants.StringCount; displayRow++)
        {
            var stringIdx = this.GetStringIndexForDisplayRow(displayRow);
            var stringNum = PitchConstants.StringCount - stringIdx;
            var yCenter = stripPos.Y + 14f + (displayRow * 20f);
            var rowMin = new Vector2(stripPos.X + 4f, yCenter - 9f);
            var rowMax = new Vector2(stripPos.X + stripWidth - 4f, yCenter + 9f);
            geometries[displayRow] = new StringGeometry(stringIdx, yCenter, rowMin.X + 20f, rowMax.X - 76f);

            if (isHovered &&
                mousePos.X >= rowMin.X && mousePos.X <= rowMax.X &&
                mousePos.Y >= rowMin.Y && mousePos.Y <= rowMax.Y)
            {
                hoveredStringIdx = stringIdx;
                drawList.AddRectFilled(rowMin, rowMax, ImGui.GetColorU32(StringHoverBg), 3f);
            }

            this.DrawSingleStringRow(
                drawList,
                stringIdx,
                stringNum,
                rowMin.X + 2f,
                rowMax.X - 2f,
                yCenter,
                state,
                resolved,
                nowMs,
                compactInner: false);
        }

        if (isHovered)
        {
            if (ImGui.IsMouseClicked(ImGuiMouseButton.Left))
            {
                this.swipingOnCompact = true;
                var hit = this.pickSwipe.BeginSwipe(mousePos.X, mousePos.Y, geometries, 9.5f, nowMs);
                if (hit.HasValue)
                    this.DispatchPickHit(hit.Value, delayOffsetMs: 0.0);
            }
            else if (ImGui.IsMouseClicked(ImGuiMouseButton.Right))
            {
                this.controller.TriggerPalmMute();
            }
        }

        if (this.swipingOnCompact)
            this.ProcessActiveSwipe(drawList, mousePos, geometries, nowMs, frameDtMs);

        if (!this.pickSwipe.IsSwiping && hoveredStringIdx >= 0)
        {
            var resolvedStr = resolved is not null ? resolved.Strings[hoveredStringIdx] : default;
            var sNum = PitchConstants.StringCount - hoveredStringIdx;
            var sKey = FormatVirtualKeyShort(this.configuration.Keybinds.GetStringKey(hoveredStringIdx));
            ImGui.SetTooltip(resolved is not null && !resolvedStr.IsMuted
                ? Loc.Tf("hud.compact.string_tip", sNum, sKey, resolvedStr.NoteName, resolvedStr.Fret)
                : Loc.Tf("hud.compact.string_muted_tip", sNum, sKey));
        }
    }

    private int GetStringIndexForDisplayRow(int displayRow)
        => this.configuration.FlipStringOrder
            ? displayRow
            : (PitchConstants.StringCount - 1 - displayRow);

    private void ProcessActiveSwipe(
        ImDrawListPtr drawList,
        Vector2 mousePos,
        ReadOnlySpan<StringGeometry> geometries,
        double nowMs,
        double frameDtMs)
    {
        if (!this.pickSwipe.IsSwiping)
            return;

        if (ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            var hits = this.pickSwipe.UpdateSwipe(mousePos.X, mousePos.Y, geometries, nowMs);
            var flickWindowMs = Math.Clamp(frameDtMs, 8.0, 24.0);
            for (var i = 0; i < hits.Count; i++)
            {
                var hit = hits[i];
                var delay = hits.Count > 1 ? hit.FractionT * flickWindowMs : 0.0;
                this.DispatchPickHit(hit, delay);
            }

            this.DrawPickTrail(drawList, mousePos, nowMs);
        }
        else
        {
            var hadHit = this.pickSwipe.EndSwipe();
            if (hadHit)
            {
                if (this.configuration.SustainMode == SustainMode.HoldToSustain)
                    this.controller.ReleaseStrum();
                else if (this.configuration.DampOnPickSwipeRelease)
                    this.controller.TriggerSoftDamp();
            }
        }
    }

    private void DispatchPickHit(PickCrossHit hit, double delayOffsetMs)
    {
        if (hit.StringIndex is >= 0 and < PitchConstants.StringCount)
            this.stringWaveSign[hit.StringIndex] = hit.Direction < 0 ? -1f : 1f;

        var holdControlled = this.configuration.SustainMode == SustainMode.HoldToSustain ||
                             this.configuration.DampOnPickSwipeRelease;
        this.controller.TriggerPluck(hit.StringIndex, holdControlled: holdControlled, localDelayOffsetMs: delayOffsetMs);
    }

    private void DrawPickTrail(ImDrawListPtr drawList, Vector2 mousePos, double nowMs)
    {
        var trail = this.pickSwipe.GetActiveTrail(nowMs);
        for (var i = 1; i < trail.Count; i++)
        {
            var p0 = trail[i - 1];
            var p1 = trail[i];
            var age = nowMs - p1.TimeMs;
            var alpha = Math.Clamp((float)(1.0 - (age / PickSwipeEngine.TrailLifetimeMs)), 0.08f, 0.9f);
            var col = ImGui.GetColorU32(new Vector4(0.22f, 0.92f, 1.0f, alpha));
            drawList.AddLine(new Vector2(p0.X, p0.Y), new Vector2(p1.X, p1.Y), col, 1.5f + (alpha * 2.5f));
        }

        // Draw small glowing guitar pick triangle at cursor tip.
        var tip = mousePos;
        var topLeft = new Vector2(mousePos.X - 6f, mousePos.Y - 10f);
        var topRight = new Vector2(mousePos.X + 6f, mousePos.Y - 10f);
        drawList.AddTriangleFilled(tip, topLeft, topRight, ImGui.GetColorU32(new Vector4(1.0f, 0.42f, 0.78f, 0.92f)));
        drawList.AddTriangle(tip, topLeft, topRight, ImGui.GetColorU32(new Vector4(1.0f, 1.0f, 1.0f, 0.95f)), 1.3f);
    }

    private void DrawSingleStringRow(
        ImDrawListPtr drawList,
        int stringIdx,
        int stringNum,
        float xLeft,
        float xRight,
        float yCenter,
        PerformanceRuntimeState state,
        ResolvedChord? resolved,
        double nowMs,
        bool compactInner)
    {
        var rs = resolved is not null ? resolved.Strings[stringIdx] : default;
        var hasChord = resolved is not null;
        var isMuted = hasChord && rs.IsMuted;

        var numText = stringNum.ToString(CultureInfo.InvariantCulture);
        drawList.AddText(
            new Vector2(xLeft + 2f, yCenter - 7f),
            ImGui.GetColorU32(isMuted ? StringMutedColor : MagentaActiveBorder),
            numText);

        var keyShort = FormatVirtualKeyShort(this.configuration.Keybinds.GetStringKey(stringIdx));
        var noteLabel = !hasChord
            ? "-"
            : isMuted
                ? "x"
                : rs.NoteName;
        var keycapTag = string.IsNullOrEmpty(keyShort) || keyShort == "-" ? string.Empty : $" [{keyShort}]";

        var foldBadge = string.Empty;
        if (hasChord && !isMuted && rs.FoldDirection != 0)
            foldBadge = rs.FoldDirection > 0 ? " ^8" : " v8";

        var noteTextWidth = ImGui.CalcTextSize(noteLabel).X;
        var foldTextWidth = string.IsNullOrEmpty(foldBadge) ? 0f : ImGui.CalcTextSize(foldBadge).X;
        var keycapWidth = string.IsNullOrEmpty(keycapTag) ? 0f : ImGui.CalcTextSize(keycapTag).X;
        var rightReserve = compactInner ? 62f : 76f;
        var lineStartX = xLeft + 18f;
        var lineEndX = MathF.Max(lineStartX + 24f, xRight - rightReserve);

        var energy = (float)state.GetStringEnergy(stringIdx);
        var lineColor = isMuted
            ? ImGui.GetColorU32(StringMutedColor)
            : ImGui.GetColorU32(Vector4.Lerp(StringIdleColor, StringActiveColor, Math.Clamp(energy, 0f, 1f)));
        var thickness = isMuted ? 1.0f : (1.3f + (stringIdx < 3 ? 0.6f : 0f) + (energy * 1.4f));

        if (energy > 0.01f && !isMuted)
        {
            const int waveSegs = 14;
            var phase = (float)(nowMs * 0.065 + stringIdx * 1.1);
            var amp = energy * 5.2f * this.stringWaveSign[stringIdx];
            var prev = new Vector2(lineStartX, yCenter);
            for (var s = 1; s <= waveSegs; s++)
            {
                var t = s / (float)waveSegs;
                var envelope = MathF.Sin(MathF.PI * t);
                var y = yCenter + envelope * MathF.Sin(phase + t * MathF.PI * 2f) * amp;
                var next = new Vector2(lineStartX + ((lineEndX - lineStartX) * t), y);
                drawList.AddLine(prev, next, lineColor, thickness);
                prev = next;
            }
        }
        else
        {
            drawList.AddLine(new Vector2(lineStartX, yCenter), new Vector2(lineEndX, yCenter), lineColor, thickness);
        }

        var labelPos = new Vector2(lineEndX + 6f, yCenter - 7f);
        var noteColor = isMuted
            ? StringMutedColor
            : (rs.IsHammerOn ? UiPalette.HammerOn : new Vector4(0.95f, 0.96f, 0.99f, 1.0f));
        drawList.AddText(labelPos, ImGui.GetColorU32(noteColor), noteLabel);

        if (!string.IsNullOrEmpty(foldBadge))
        {
            drawList.AddText(
                new Vector2(labelPos.X + noteTextWidth, yCenter - 7f),
                ImGui.GetColorU32(UiPalette.Warn),
                foldBadge);
        }
        else if (hasChord && !isMuted && rs.IsHammerOn)
        {
            drawList.AddText(
                new Vector2(labelPos.X + noteTextWidth + foldTextWidth, yCenter - 7f),
                ImGui.GetColorU32(UiPalette.HammerOn),
                " H");
        }
        else if (!string.IsNullOrEmpty(keycapTag) && labelPos.X + noteTextWidth + keycapWidth <= xRight)
        {
            drawList.AddText(
                new Vector2(labelPos.X + noteTextWidth, yCenter - 7f),
                ImGui.GetColorU32(PolyTheme.TextFaint),
                keycapTag);
        }
    }
}
