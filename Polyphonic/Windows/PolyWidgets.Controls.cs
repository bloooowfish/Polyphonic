using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Polyphonic.Core;

namespace Polyphonic.Windows;

internal static partial class PolyWidgets
{
    public static bool ToggleSwitch(string label, ref bool value)
    {
        var split = label.IndexOf("##", StringComparison.Ordinal);
        var text = split >= 0 ? label[..split] : label;
        var id = "##toggle_" + (split >= 0 ? label[split..] : label);

        var height = ImGui.GetFrameHeight() * 0.78f;
        var width = height * 1.82f;
        var size = new Vector2(width, height);

        var pos = ImGui.GetCursorScreenPos();
        pos.Y += (ImGui.GetFrameHeight() - height) * 0.5f;
        ImGui.SetCursorScreenPos(pos);

        var changed = false;
        if (ImGui.InvisibleButton(id, size))
        {
            value = !value;
            changed = true;
        }

        var hovered = ImGui.IsItemHovered();
        if (hovered)
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);

        var draw = ImGui.GetWindowDrawList();
        var radius = height * 0.5f;
        var cy = pos.Y + radius;

        if (value)
        {
            var from = hovered ? Vector4.Lerp(PolyTheme.AccentFrom, Vector4.One, 0.12f) : PolyTheme.AccentFrom;
            var to = hovered ? Vector4.Lerp(PolyTheme.AccentTo, Vector4.One, 0.12f) : PolyTheme.AccentTo;
            draw.AddCircleFilled(new Vector2(pos.X + radius, cy), radius, PolyTheme.U32(from));
            draw.AddCircleFilled(new Vector2(pos.X + width - radius, cy), radius, PolyTheme.U32(to));
            draw.AddRectFilledMultiColor(
                new Vector2(pos.X + radius, pos.Y),
                new Vector2(pos.X + width - radius, pos.Y + height),
                PolyTheme.U32(from),
                PolyTheme.U32(to),
                PolyTheme.U32(to),
                PolyTheme.U32(from));
        }
        else
        {
            var track = hovered ? PolyTheme.ButtonHover : PolyTheme.ButtonBg;
            draw.AddRectFilled(pos, pos + size, PolyTheme.U32(track), radius);
            draw.AddRect(pos, pos + size, PolyTheme.U32(PolyTheme.BorderStrong), radius);
        }

        var knobR = radius - PolyTheme.Px(2f);
        var knobX = value ? pos.X + width - radius : pos.X + radius;
        var knobColor = value ? PolyTheme.ContrastText(PolyTheme.Accent) : PolyTheme.TextMuted;
        draw.AddCircleFilled(new Vector2(knobX, cy), knobR, PolyTheme.U32(knobColor), 16);

        if (text.Length > 0)
        {
            ImGui.SameLine(0f, PolyTheme.Px(8f));
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(text);
            if (ImGui.IsItemClicked())
            {
                value = !value;
                changed = true;
            }
            if (ImGui.IsItemHovered())
                ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        }

        return changed;
    }

    public static bool SettingRowToggle(string id, string title, string? subtitle, ref bool value, string? tooltip = null)
    {
        var changed = false;
        var switchWidth = (ImGui.GetFrameHeight() * 0.78f * 1.82f) + PolyTheme.Px(4f);
        if (!ImGui.BeginTable($"##SetRowT_{id}", 2, ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.NoSavedSettings))
            return false;

        ImGui.TableSetupColumn("Label", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("Control", ImGuiTableColumnFlags.WidthFixed, switchWidth);
        ImGui.TableNextRow();

        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(PolyTheme.Text, title);
        if (ImGui.IsItemClicked())
        {
            value = !value;
            changed = true;
        }
        if (ImGui.IsItemHovered())
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            if (!string.IsNullOrEmpty(tooltip))
                ImGui.SetTooltip(tooltip);
        }

        if (!string.IsNullOrWhiteSpace(subtitle))
        {
            ImGui.PushStyleColor(ImGuiCol.Text, PolyTheme.TextMuted);
            ImGui.TextWrapped(subtitle);
            ImGui.PopStyleColor();
            if (!string.IsNullOrEmpty(tooltip) && ImGui.IsItemHovered())
                ImGui.SetTooltip(tooltip);
        }

        ImGui.TableNextColumn();
        if (ToggleSwitch($"##{id}", ref value))
            changed = true;
        if (!string.IsNullOrEmpty(tooltip) && ImGui.IsItemHovered())
            ImGui.SetTooltip(tooltip);

        ImGui.EndTable();
        return changed;
    }

    public static void SettingRowControl(
        string id,
        string title,
        string? subtitle,
        float desiredControlWidth,
        Action<float> drawControl,
        string? tooltip = null)
    {
        var availW = MathF.Max(PolyTheme.Px(260f), ImGui.GetContentRegionAvail().X);
        var controlW = MathF.Min(PolyTheme.Px(desiredControlWidth), MathF.Max(PolyTheme.Px(140f), availW * 0.48f));

        if (!ImGui.BeginTable($"##SetRowC_{id}", 2, ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.NoSavedSettings))
            return;

        ImGui.TableSetupColumn("Label", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("Control", ImGuiTableColumnFlags.WidthFixed, controlW + PolyTheme.Px(4f));
        ImGui.TableNextRow();

        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(PolyTheme.Text, title);
        if (!string.IsNullOrEmpty(tooltip) && ImGui.IsItemHovered())
            ImGui.SetTooltip(tooltip);

        if (!string.IsNullOrWhiteSpace(subtitle))
        {
            ImGui.PushStyleColor(ImGuiCol.Text, PolyTheme.TextMuted);
            ImGui.TextWrapped(subtitle);
            ImGui.PopStyleColor();
            if (!string.IsNullOrEmpty(tooltip) && ImGui.IsItemHovered())
                ImGui.SetTooltip(tooltip);
        }

        ImGui.TableNextColumn();
        ImGui.SetNextItemWidth(controlW);
        drawControl(controlW);
        if (!string.IsNullOrEmpty(tooltip) && ImGui.IsItemHovered())
            ImGui.SetTooltip(tooltip);

        ImGui.EndTable();
    }

    public static bool SegmentedControl(
        string id,
        IReadOnlyList<string> labels,
        ref int selectedIndex,
        float? totalWidth = null,
        float heightScale = 1.0f)
    {
        if (labels.Count == 0)
            return false;

        var clampedIdx = Math.Clamp(selectedIndex, 0, labels.Count - 1);
        var height = MathF.Max(PolyTheme.Px(22f), ImGui.GetFrameHeight() * heightScale);
        var width = totalWidth.HasValue && totalWidth.Value > 0f
            ? totalWidth.Value
            : MathF.Max(PolyTheme.Px(80f), ImGui.GetContentRegionAvail().X);
        var pos = ImGui.GetCursorScreenPos();
        var draw = ImGui.GetWindowDrawList();
        var outerRounding = PolyTheme.Px(PolyTheme.RadiusSm);
        var innerRounding = PolyTheme.Px(PolyTheme.RadiusSm - 1f);

        draw.AddRectFilled(pos, new Vector2(pos.X + width, pos.Y + height), PolyTheme.U32(PolyTheme.Input), outerRounding);
        draw.AddRect(pos, new Vector2(pos.X + width, pos.Y + height), PolyTheme.U32(PolyTheme.BorderStrong), outerRounding);

        var segW = width / labels.Count;
        var changed = false;

        ImGui.PushID(id);
        for (var i = 0; i < labels.Count; i++)
        {
            var segMin = new Vector2(pos.X + (i * segW) + PolyTheme.Px(2f), pos.Y + PolyTheme.Px(2f));
            var segMax = new Vector2(pos.X + ((i + 1) * segW) - PolyTheme.Px(2f), pos.Y + height - PolyTheme.Px(2f));
            var segSize = segMax - segMin;

            ImGui.SetCursorScreenPos(segMin);
            if (ImGui.InvisibleButton($"seg_{i}", segSize))
            {
                if (clampedIdx != i)
                {
                    clampedIdx = i;
                    selectedIndex = i;
                    changed = true;
                }
            }

            var hovered = ImGui.IsItemHovered();
            if (hovered)
                ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);

            var isSel = i == clampedIdx;
            if (isSel)
            {
                var bg = hovered ? PolyTheme.AccentHover : PolyTheme.Accent;
                draw.AddRectFilled(segMin, segMax, PolyTheme.U32(bg), innerRounding);
            }
            else if (hovered)
            {
                draw.AddRectFilled(segMin, segMax, PolyTheme.U32(PolyTheme.SurfaceHover), innerRounding);
            }

            var textCol = isSel
                ? PolyTheme.ContrastText(PolyTheme.Accent)
                : (hovered ? PolyTheme.Text : PolyTheme.TextMuted);
            var text = labels[i];
            var ts = ImGui.CalcTextSize(text);
            var tx = segMin.X + MathF.Max(PolyTheme.Px(4f), (segSize.X - ts.X) * 0.5f);
            var ty = segMin.Y + ((segSize.Y - ts.Y) * 0.5f);
            draw.PushClipRect(segMin, segMax, true);
            draw.AddText(new Vector2(tx, ty), PolyTheme.U32(textCol), text);
            draw.PopClipRect();
        }
        ImGui.PopID();

        ImGui.SetCursorScreenPos(pos);
        ImGui.Dummy(new Vector2(width, height));
        return changed;
    }

    public static bool AccentSwatchPicker(string id, UiAccentPreset current, out UiAccentPreset next)
    {
        next = current;
        var changed = false;
        var diameter = PolyTheme.Px(22f);
        var radius = diameter * 0.5f;
        var gap = PolyTheme.Px(8f);
        var presets = Enum.GetValues<UiAccentPreset>();
        var draw = ImGui.GetWindowDrawList();

        ImGui.PushID(id);
        for (var i = 0; i < presets.Length; i++)
        {
            if (i > 0)
                ImGui.SameLine(0f, gap);

            var preset = presets[i];
            var col = PolyTheme.GetPresetPreviewColor(preset);
            var pos = ImGui.GetCursorScreenPos();
            var center = pos + new Vector2(radius, radius);

            if (ImGui.InvisibleButton($"sw_{i}", new Vector2(diameter, diameter)))
            {
                next = preset;
                changed = true;
            }

            var hovered = ImGui.IsItemHovered();
            if (hovered)
            {
                ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                ImGui.SetTooltip(Loc.T($"accent.{preset.ToString().ToLowerInvariant()}"));
            }

            draw.AddCircleFilled(center, radius, PolyTheme.U32(col), 20);
            if (preset == current)
            {
                draw.AddCircle(center, radius + PolyTheme.Px(1.5f), PolyTheme.U32(PolyTheme.TextStrong), 20, PolyTheme.Px(1.8f));
                draw.AddCircleFilled(center, PolyTheme.Px(3.5f), PolyTheme.U32(PolyTheme.ContrastText(col)), 12);
            }
            else if (hovered)
            {
                draw.AddCircle(center, radius + PolyTheme.Px(1f), PolyTheme.U32(PolyTheme.TextMuted), 20, PolyTheme.Px(1.3f));
            }
        }
        ImGui.PopID();
        return changed;
    }

    public static void Keycap(string text, Vector4? accentBorder = null, float minWidth = 36f)
    {
        var frameH = ImGui.GetFrameHeight();
        var capH = MathF.Max(PolyTheme.Px(22f), frameH * 0.90f);
        var ts = ImGui.CalcTextSize(text);
        var capW = MathF.Max(PolyTheme.Px(minWidth), ts.X + PolyTheme.Px(16f));

        var pos = ImGui.GetCursorScreenPos();
        var capMin = new Vector2(pos.X, pos.Y + ((frameH - capH) * 0.5f));
        var capMax = new Vector2(capMin.X + capW, capMin.Y + capH);
        ImGui.Dummy(new Vector2(capW, frameH));

        var isUnbound = string.IsNullOrEmpty(text) || text == "-";
        var fill = isUnbound ? PolyTheme.Input : PolyTheme.SurfaceHover;
        var border = accentBorder ?? (isUnbound ? PolyTheme.Border : PolyTheme.BorderStrong);
        var textCol = isUnbound ? PolyTheme.TextFaint : PolyTheme.TextStrong;
        var rounding = PolyTheme.Px(PolyTheme.RadiusSm);
        var draw = ImGui.GetWindowDrawList();

        draw.AddRectFilled(
            capMin + new Vector2(0f, PolyTheme.Px(2f)),
            capMax + new Vector2(0f, PolyTheme.Px(2f)),
            PolyTheme.U32(new Vector4(0f, 0f, 0f, 0.45f)),
            rounding);
        draw.AddRectFilled(capMin, capMax, PolyTheme.U32(fill), rounding);
        draw.AddLine(
            new Vector2(capMin.X + rounding, capMin.Y + 1f),
            new Vector2(capMax.X - rounding, capMin.Y + 1f),
            PolyTheme.U32(new Vector4(1f, 1f, 1f, isUnbound ? 0.03f : 0.09f)));
        draw.AddRect(capMin, capMax, PolyTheme.U32(border), rounding);

        var textPos = new Vector2(
            capMin.X + ((capW - ts.X) * 0.5f),
            capMin.Y + ((capH - ts.Y) * 0.5f));
        draw.PushClipRect(capMin, capMax, true);
        draw.AddText(textPos, PolyTheme.U32(textCol), text);
        draw.PopClipRect();
    }

    public static void KeycapCentered(string text, Vector4? accentBorder = null, float minWidth = 36f)
    {
        var ts = ImGui.CalcTextSize(text);
        var capW = MathF.Max(PolyTheme.Px(minWidth), ts.X + PolyTheme.Px(16f));
        var availW = ImGui.GetContentRegionAvail().X;
        if (availW > capW)
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + ((availW - capW) * 0.5f));

        Keycap(text, accentBorder, minWidth);
    }

    public static int Stepper(string id, string label, string? minusTooltip = null, string? plusTooltip = null)
    {
        var h = ImGui.GetFrameHeight();
        var btnW = h;
        var textSize = ImGui.CalcTextSize(label);
        var centerW = MathF.Max(PolyTheme.Px(54f), textSize.X + PolyTheme.Px(18f));
        var totalW = (btnW * 2f) + centerW;
        var pos = ImGui.GetCursorScreenPos();
        var draw = ImGui.GetWindowDrawList();
        var rounding = PolyTheme.Px(PolyTheme.RadiusSm);

        draw.AddRectFilled(pos, new Vector2(pos.X + totalW, pos.Y + h), PolyTheme.U32(PolyTheme.Input), rounding);

        var delta = 0;
        ImGui.PushID(id);

        ImGui.SetCursorScreenPos(pos);
        if (ImGui.InvisibleButton("minus", new Vector2(btnW, h)))
            delta = -1;
        var minusHover = ImGui.IsItemHovered();
        if (minusHover)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            if (!string.IsNullOrEmpty(minusTooltip))
                ImGui.SetTooltip(minusTooltip);
            draw.AddRectFilled(
                pos + new Vector2(1f, 1f),
                new Vector2(pos.X + btnW, pos.Y + h - 1f),
                PolyTheme.U32(PolyTheme.SurfaceHover),
                rounding,
                ImDrawFlags.RoundCornersLeft);
        }

        var plusPos = new Vector2(pos.X + btnW + centerW, pos.Y);
        ImGui.SetCursorScreenPos(plusPos);
        if (ImGui.InvisibleButton("plus", new Vector2(btnW, h)))
            delta = 1;
        var plusHover = ImGui.IsItemHovered();
        if (plusHover)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            if (!string.IsNullOrEmpty(plusTooltip))
                ImGui.SetTooltip(plusTooltip);
            draw.AddRectFilled(
                new Vector2(plusPos.X, plusPos.Y + 1f),
                new Vector2(plusPos.X + btnW - 1f, plusPos.Y + h - 1f),
                PolyTheme.U32(PolyTheme.SurfaceHover),
                rounding,
                ImDrawFlags.RoundCornersRight);
        }

        ImGui.PopID();

        draw.AddLine(new Vector2(pos.X + btnW, pos.Y + 2f), new Vector2(pos.X + btnW, pos.Y + h - 2f), PolyTheme.U32(PolyTheme.Border));
        draw.AddLine(new Vector2(plusPos.X, pos.Y + 2f), new Vector2(plusPos.X, pos.Y + h - 2f), PolyTheme.U32(PolyTheme.Border));
        draw.AddRect(pos, new Vector2(pos.X + totalW, pos.Y + h), PolyTheme.U32(PolyTheme.BorderStrong), rounding);

        var minusTs = ImGui.CalcTextSize("-");
        draw.AddText(
            new Vector2(pos.X + ((btnW - minusTs.X) * 0.5f), pos.Y + ((h - minusTs.Y) * 0.5f)),
            PolyTheme.U32(minusHover ? PolyTheme.TextStrong : PolyTheme.Text),
            "-");

        draw.AddText(
            new Vector2(pos.X + btnW + ((centerW - textSize.X) * 0.5f), pos.Y + ((h - textSize.Y) * 0.5f)),
            PolyTheme.U32(PolyTheme.TextStrong),
            label);

        var plusTs = ImGui.CalcTextSize("+");
        draw.AddText(
            new Vector2(plusPos.X + ((btnW - plusTs.X) * 0.5f), pos.Y + ((h - plusTs.Y) * 0.5f)),
            PolyTheme.U32(plusHover ? PolyTheme.TextStrong : PolyTheme.Text),
            "+");

        ImGui.SetCursorScreenPos(pos);
        ImGui.Dummy(new Vector2(totalW, h));
        return delta;
    }

    public static bool CompactStepper(
        string id,
        ref int value,
        int min,
        int max,
        Vector4? activeColor = null,
        float width = 0f,
        string? tooltip = null)
    {
        var rawPos = ImGui.GetCursorScreenPos();
        var availW = width > 0f ? width : ImGui.GetContentRegionAvail().X;
        var w = MathF.Max(PolyTheme.Px(54f), MathF.Floor(availW));
        var h = MathF.Floor(ImGui.GetFrameHeight());
        var pos = new Vector2(MathF.Floor(rawPos.X), MathF.Floor(rawPos.Y));
        var btnW = MathF.Floor(MathF.Min(PolyTheme.Px(20f), w * 0.28f));
        var centerW = w - (btnW * 2f);
        var rounding = PolyTheme.Px(PolyTheme.RadiusSm);
        var draw = ImGui.GetWindowDrawList();

        draw.AddRectFilled(pos, new Vector2(pos.X + w, pos.Y + h), PolyTheme.U32(PolyTheme.Input), rounding);

        var changed = false;
        ImGui.PushID(id);

        ImGui.SetCursorScreenPos(pos);
        if (ImGui.InvisibleButton("cminus", new Vector2(btnW, h)) && value > min)
        {
            value = Math.Clamp(value - 1, min, max);
            changed = true;
        }
        var minusHover = ImGui.IsItemHovered();
        if (minusHover)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            if (!string.IsNullOrEmpty(tooltip))
                ImGui.SetTooltip(tooltip);
            draw.AddRectFilled(
                pos + new Vector2(1f, 1f),
                new Vector2(pos.X + btnW, pos.Y + h - 1f),
                PolyTheme.U32(PolyTheme.SurfaceHover),
                rounding,
                ImDrawFlags.RoundCornersLeft);
        }

        ImGui.SetCursorScreenPos(new Vector2(pos.X + btnW, pos.Y));
        ImGui.InvisibleButton("ccenter", new Vector2(centerW, h));
        var centerHover = ImGui.IsItemHovered();
        if (centerHover && !string.IsNullOrEmpty(tooltip))
            ImGui.SetTooltip(tooltip);

        var plusPos = new Vector2(pos.X + w - btnW, pos.Y);
        ImGui.SetCursorScreenPos(plusPos);
        if (ImGui.InvisibleButton("cplus", new Vector2(btnW, h)) && value < max)
        {
            value = Math.Clamp(value + 1, min, max);
            changed = true;
        }
        var plusHover = ImGui.IsItemHovered();
        if (plusHover)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            if (!string.IsNullOrEmpty(tooltip))
                ImGui.SetTooltip(tooltip);
            draw.AddRectFilled(
                new Vector2(plusPos.X, plusPos.Y + 1f),
                new Vector2(pos.X + w - 1f, pos.Y + h - 1f),
                PolyTheme.U32(PolyTheme.SurfaceHover),
                rounding,
                ImDrawFlags.RoundCornersRight);
        }

        if ((minusHover || centerHover || plusHover) && ImGui.IsMouseClicked(ImGuiMouseButton.Right) && value != 0)
        {
            value = Math.Clamp(0, min, max);
            changed = true;
        }

        ImGui.PopID();

        draw.AddLine(new Vector2(pos.X + btnW, pos.Y + 2f), new Vector2(pos.X + btnW, pos.Y + h - 2f), PolyTheme.U32(PolyTheme.Border));
        draw.AddLine(new Vector2(plusPos.X, pos.Y + 2f), new Vector2(plusPos.X, pos.Y + h - 2f), PolyTheme.U32(PolyTheme.Border));
        draw.AddRect(pos, new Vector2(pos.X + w, pos.Y + h), PolyTheme.U32(PolyTheme.BorderStrong), rounding);

        var minusTs = ImGui.CalcTextSize("-");
        draw.AddText(
            new Vector2(pos.X + ((btnW - minusTs.X) * 0.5f), pos.Y + ((h - minusTs.Y) * 0.5f)),
            PolyTheme.U32(value <= min ? PolyTheme.TextFaint : (minusHover ? PolyTheme.TextStrong : PolyTheme.TextMuted)),
            "-");

        var valStr = value > 0
            ? string.Create(CultureInfo.InvariantCulture, $"+{value}")
            : value.ToString(CultureInfo.InvariantCulture);
        var valTs = ImGui.CalcTextSize(valStr);
        var valCol = value != 0 ? (activeColor ?? PolyTheme.AccentHover) : PolyTheme.Text;
        draw.AddText(
            new Vector2(pos.X + btnW + ((centerW - valTs.X) * 0.5f), pos.Y + ((h - valTs.Y) * 0.5f)),
            PolyTheme.U32(valCol),
            valStr);

        var plusTs = ImGui.CalcTextSize("+");
        draw.AddText(
            new Vector2(plusPos.X + ((btnW - plusTs.X) * 0.5f), pos.Y + ((h - plusTs.Y) * 0.5f)),
            PolyTheme.U32(value >= max ? PolyTheme.TextFaint : (plusHover ? PolyTheme.TextStrong : PolyTheme.TextMuted)),
            "+");

        ImGui.SetCursorScreenPos(pos);
        ImGui.Dummy(new Vector2(w, h));
        return changed;
    }
}
