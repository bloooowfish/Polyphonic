using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Polyphonic.Core;

namespace Polyphonic.Windows;

internal static partial class PolyWidgets
{
    public static void VoiceMeterBar(string label, int active, int max, float width)
    {
        var safeMax = Math.Max(1, max);
        var ratio = Math.Clamp(active / (float)safeMax, 0f, 1f);
        var textLineH = ImGui.GetTextLineHeight();
        var barH = PolyTheme.Px(6f);
        var totalH = textLineH + PolyTheme.Px(4f) + barH;
        var pos = ImGui.GetCursorScreenPos();
        var draw = ImGui.GetWindowDrawList();

        ImGui.Dummy(new Vector2(width, totalH));

        var countText = string.Create(CultureInfo.InvariantCulture, $"{active}/{safeMax}");
        var countSize = ImGui.CalcTextSize(countText);
        var clipMax = new Vector2(pos.X + width, pos.Y + totalH);
        draw.PushClipRect(pos, clipMax, true);
        draw.AddText(pos, PolyTheme.U32(PolyTheme.TextMuted), label);
        draw.AddText(new Vector2(pos.X + MathF.Max(0f, width - countSize.X), pos.Y), PolyTheme.U32(PolyTheme.TextStrong), countText);
        draw.PopClipRect();

        var barMin = new Vector2(pos.X, pos.Y + textLineH + PolyTheme.Px(3f));
        var barMax = new Vector2(pos.X + width, barMin.Y + barH);
        var rounding = barH * 0.5f;
        draw.AddRectFilled(barMin, barMax, PolyTheme.U32(PolyTheme.Input), rounding);
        draw.AddRect(barMin, barMax, PolyTheme.U32(PolyTheme.Border), rounding);

        if (ratio > 0.005f)
        {
            var fillW = MathF.Max(barH, width * ratio);
            var fillMax = new Vector2(barMin.X + fillW, barMax.Y);
            var fillCol = ratio > 0.92f
                ? PolyTheme.Danger
                : (ratio > 0.75f ? PolyTheme.Warning : PolyTheme.Accent);
            draw.AddRectFilled(barMin, fillMax, PolyTheme.U32(fillCol), rounding);
        }
    }

    public static void InlineVoiceMeter(string label, int active, int max, float width = 156f)
    {
        var safeMax = Math.Max(1, max);
        var ratio = Math.Clamp(active / (float)safeMax, 0f, 1f);
        var h = ImGui.GetFrameHeight();
        var padX = PolyTheme.Px(8f);
        var gap = PolyTheme.Px(6f);
        var actualW = MathF.Max(PolyTheme.Px(120f), width);

        var pos = ImGui.GetCursorScreenPos();
        var size = new Vector2(actualW, h);
        ImGui.Dummy(size);

        var draw = ImGui.GetWindowDrawList();
        var rounding = PolyTheme.Px(PolyTheme.RadiusSm);
        draw.AddRectFilled(pos, pos + size, PolyTheme.U32(PolyTheme.Input), rounding);
        draw.AddRect(pos, pos + size, PolyTheme.U32(PolyTheme.Border), rounding);

        var lblSize = ImGui.CalcTextSize(label);
        var countText = string.Create(CultureInfo.InvariantCulture, $"{active}/{safeMax}");
        var maxCountText = string.Create(CultureInfo.InvariantCulture, $"{safeMax}/{safeMax}");
        var countReserve = MathF.Max(ImGui.CalcTextSize(countText).X, ImGui.CalcTextSize(maxCountText).X);
        var actualCountSize = ImGui.CalcTextSize(countText);

        var lblX = pos.X + padX;
        var countX = pos.X + actualW - padX - actualCountSize.X;
        draw.AddText(new Vector2(lblX, pos.Y + ((h - lblSize.Y) * 0.5f)), PolyTheme.U32(PolyTheme.TextMuted), label);
        draw.AddText(new Vector2(countX, pos.Y + ((h - actualCountSize.Y) * 0.5f)), PolyTheme.U32(PolyTheme.TextStrong), countText);

        var barStartX = lblX + lblSize.X + gap;
        var barEndX = pos.X + actualW - padX - countReserve - gap;
        if (barEndX > barStartX + PolyTheme.Px(18f))
        {
            var barH = PolyTheme.Px(6f);
            var barY = pos.Y + ((h - barH) * 0.5f);
            var barMin = new Vector2(barStartX, barY);
            var barMax = new Vector2(barEndX, barY + barH);
            var barRound = barH * 0.5f;

            draw.AddRectFilled(barMin, barMax, PolyTheme.U32(PolyTheme.Sidebar), barRound);
            draw.AddRect(barMin, barMax, PolyTheme.U32(PolyTheme.Border), barRound);
            if (ratio > 0.005f)
            {
                var fillW = MathF.Max(barH, (barEndX - barStartX) * ratio);
                var fillCol = ratio > 0.92f
                    ? PolyTheme.Danger
                    : (ratio > 0.75f ? PolyTheme.Warning : PolyTheme.Accent);
                draw.AddRectFilled(barMin, new Vector2(MathF.Min(barEndX, barStartX + fillW), barMax.Y), PolyTheme.U32(fillCol), barRound);
            }
        }
    }

    public static bool CenteredGainFader(
        string id,
        ref float value,
        float min = 0f,
        float max = 2f,
        float center = 1f,
        Vector4? tint = null,
        float width = 0f,
        string? tooltip = null)
    {
        var rawPos = ImGui.GetCursorScreenPos();
        var availW = width > 0f ? width : ImGui.GetContentRegionAvail().X;
        var w = MathF.Max(PolyTheme.Px(68f), MathF.Floor(availW));
        var h = MathF.Floor(ImGui.GetFrameHeight());
        var pos = new Vector2(MathF.Floor(rawPos.X), MathF.Floor(rawPos.Y));
        var rounding = PolyTheme.Px(PolyTheme.RadiusSm);

        var railPadX = PolyTheme.Px(7f);
        var railLeft = pos.X + railPadX;
        var railRight = pos.X + w - railPadX;
        var railSpan = MathF.Max(8f, railRight - railLeft);
        var railH = PolyTheme.Px(3f);
        var railY = pos.Y + h - PolyTheme.Px(5.5f);
        var railCenterX = MathF.Floor((railLeft + railRight) * 0.5f) + 0.5f;

        var changed = false;
        ImGui.SetCursorScreenPos(pos);
        ImGui.InvisibleButton(id, new Vector2(w, h));
        var hovered = ImGui.IsItemHovered();
        var active = ImGui.IsItemActive();

        if (hovered || active)
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);

        if (active && ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            var mx = Math.Clamp(ImGui.GetMousePos().X, railLeft, railRight);
            var norm = (mx - railLeft) / railSpan;
            var rawVal = min + (norm * (max - min));
            if (!ImGui.GetIO().KeyShift && MathF.Abs(rawVal - center) < ((max - min) * 0.018f))
                rawVal = center;

            rawVal = MathF.Round(rawVal * 100f) / 100f;
            if (MathF.Abs(rawVal - value) > 0.0001f)
            {
                value = Math.Clamp(rawVal, min, max);
                changed = true;
            }
        }
        else if ((hovered && ImGui.IsMouseClicked(ImGuiMouseButton.Right)) ||
                 (hovered && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left)))
        {
            if (MathF.Abs(value - center) > 0.0001f)
            {
                value = center;
                changed = true;
            }
        }

        if (hovered && !active && !string.IsNullOrEmpty(tooltip))
            ImGui.SetTooltip(tooltip);

        var draw = ImGui.GetWindowDrawList();
        var bg = active ? PolyTheme.InputActive : (hovered ? PolyTheme.InputHover : PolyTheme.Input);
        var border = active ? (tint ?? PolyTheme.Accent) : PolyTheme.BorderStrong;
        draw.AddRectFilled(pos, new Vector2(pos.X + w, pos.Y + h), PolyTheme.U32(bg), rounding);
        draw.AddRect(pos, new Vector2(pos.X + w, pos.Y + h), PolyTheme.U32(border), rounding);

        var valText = string.Create(CultureInfo.InvariantCulture, $"{value:F2}");
        var valSize = ImGui.CalcTextSize(valText);
        var textAreaH = MathF.Max(valSize.Y, railY - pos.Y - 1f);
        draw.AddText(
            new Vector2(MathF.Floor(pos.X + ((w - valSize.X) * 0.5f)), MathF.Floor(pos.Y + ((textAreaH - valSize.Y) * 0.5f))),
            PolyTheme.U32(MathF.Abs(value - center) < 0.005f ? PolyTheme.TextStrong : (tint ?? PolyTheme.TextStrong)),
            valText);

        var railMin = new Vector2(railLeft, railY);
        var railMax = new Vector2(railRight, railY + railH);
        var railRound = railH * 0.5f;
        draw.AddRectFilled(railMin, railMax, PolyTheme.U32(PolyTheme.Sidebar), railRound);
        draw.AddLine(
            new Vector2(railCenterX, railY - PolyTheme.Px(1.5f)),
            new Vector2(railCenterX, railY + railH + PolyTheme.Px(1.5f)),
            PolyTheme.U32(PolyTheme.TextFaint with { W = 0.75f }),
            1f);

        var t = Math.Clamp((value - min) / MathF.Max(0.0001f, max - min), 0f, 1f);
        var thumbX = MathF.Floor(railLeft + (t * railSpan)) + 0.5f;
        var fillCol = tint ?? PolyTheme.Accent;
        if (MathF.Abs(thumbX - railCenterX) > 1f)
        {
            var fillMinX = MathF.Min(railCenterX, thumbX);
            var fillMaxX = MathF.Max(railCenterX, thumbX);
            draw.AddRectFilled(new Vector2(fillMinX, railY), new Vector2(fillMaxX, railY + railH), PolyTheme.U32(fillCol), railRound);
        }

        draw.AddCircleFilled(
            new Vector2(thumbX, railY + (railH * 0.5f)),
            PolyTheme.Px(active ? 3.6f : 3.0f),
            PolyTheme.U32(fillCol),
            12);

        return changed;
    }

    public static bool InstrumentPicker(
        string id,
        IReadOnlyList<PerformInstrumentInfo> instruments,
        uint selectedRowId,
        out uint nextRowId,
        float width = 0f,
        bool showRowIdInPreview = false)
    {
        nextRowId = selectedRowId;
        if (instruments.Count == 0)
            return false;

        PerformInstrumentInfo? current = null;
        for (var i = 0; i < instruments.Count; i++)
        {
            if (instruments[i].RowId == selectedRowId)
            {
                current = instruments[i];
                break;
            }
        }
        current ??= instruments[0];

        var preview = showRowIdInPreview
            ? $"#{current.RowId}: {current.Name}"
            : current.Name;

        var indentPx = PolyTheme.Px(12f);
        var maxRowW = 0f;
        for (var i = 0; i < instruments.Count; i++)
        {
            var inst = instruments[i];
            var tagText = string.Create(CultureInfo.InvariantCulture, $"#{inst.RowId}");
            var rowW = indentPx + ImGui.CalcTextSize(inst.Name).X + PolyTheme.Px(22f) + ImGui.CalcTextSize(tagText).X + PolyTheme.Px(8f);
            if (rowW > maxRowW)
                maxRowW = rowW;
        }

        var style = ImGui.GetStyle();
        var minPopupW = MathF.Max(
            width > 0f ? width : PolyTheme.Px(220f),
            maxRowW + (style.WindowPadding.X * 2f) + style.ScrollbarSize + PolyTheme.Px(8f));
        ImGui.SetNextWindowSizeConstraints(
            new Vector2(minPopupW, 0f),
            new Vector2(MathF.Max(minPopupW, PolyTheme.Px(560f)), float.MaxValue));

        ImGui.SetNextItemWidth(width > 0f ? width : -1f);
        var changed = false;
        if (ImGui.BeginCombo(id, preview, ImGuiComboFlags.HeightLarge))
        {
            var isPopupAppearing = ImGui.IsWindowAppearing();
            var categories = Enum.GetValues<InstrumentCategory>();
            var firstGroup = true;
            for (var c = 0; c < categories.Length; c++)
            {
                var cat = categories[c];
                List<PerformInstrumentInfo>? groupItems = null;
                for (var i = 0; i < instruments.Count; i++)
                {
                    if (InstrumentClassifier.Classify(instruments[i]) == cat)
                    {
                        groupItems ??= [];
                        groupItems.Add(instruments[i]);
                    }
                }

                if (groupItems is null)
                    continue;

                if (!firstGroup)
                {
                    ImGui.Spacing();
                    ImGui.Separator();
                }
                firstGroup = false;

                var catIcon = GetCategoryIcon(cat);
                ImGui.PushFont(UiBuilder.IconFont);
                ImGui.TextColored(PolyTheme.AccentHover, catIcon.ToIconString());
                ImGui.PopFont();
                ImGui.SameLine(0f, PolyTheme.Px(6f));
                ImGui.TextColored(PolyTheme.AccentHover, Loc.T(InstrumentClassifier.GetCategoryLocKey(cat)));

                for (var j = 0; j < groupItems.Count; j++)
                {
                    var inst = groupItems[j];
                    var isSel = inst.RowId == selectedRowId;
                    var rowTag = string.Create(CultureInfo.InvariantCulture, $"#{inst.RowId}");
                    ImGui.Indent(indentPx);
                    if (ImGui.Selectable($"{inst.Name}##InstOpt_{inst.RowId}", isSel))
                    {
                        nextRowId = inst.RowId;
                        changed = true;
                    }
                    if (isSel)
                    {
                        ImGui.SetItemDefaultFocus();
                        if (isPopupAppearing)
                            ImGui.SetScrollHereY(0.5f);
                    }

                    var itemMin = ImGui.GetItemRectMin();
                    var itemMax = ImGui.GetItemRectMax();
                    var tagSize = ImGui.CalcTextSize(rowTag);
                    if (itemMax.X - itemMin.X > tagSize.X + PolyTheme.Px(12f))
                    {
                        ImGui.GetWindowDrawList().AddText(
                            new Vector2(itemMax.X - tagSize.X - PolyTheme.Px(4f), itemMin.Y + ((itemMax.Y - itemMin.Y - tagSize.Y) * 0.5f)),
                            PolyTheme.U32(PolyTheme.TextFaint),
                            rowTag);
                    }

                    ImGui.Unindent(indentPx);
                }
            }

            ImGui.EndCombo();
        }

        return changed;
    }

    private static FontAwesomeIcon GetCategoryIcon(InstrumentCategory cat) => cat switch
    {
        InstrumentCategory.ElectricGuitar => FontAwesomeIcon.Guitar,
        InstrumentCategory.KeysAndPlucked => FontAwesomeIcon.Music,
        InstrumentCategory.Strings => FontAwesomeIcon.SlidersH,
        InstrumentCategory.Woodwinds => FontAwesomeIcon.Wind,
        InstrumentCategory.Brass => FontAwesomeIcon.Bullhorn,
        InstrumentCategory.Percussion => FontAwesomeIcon.Drum,
        _ => FontAwesomeIcon.EllipsisH,
    };
}
