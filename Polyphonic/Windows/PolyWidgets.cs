using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace Polyphonic.Windows;

internal static partial class PolyWidgets
{
    private static readonly Dictionary<uint, float> CardHeights = [];

    public static void InvalidateCardHeights()
        => CardHeights.Clear();

    public static void SectionHeader(string title)
    {
        ImGui.TextColored(PolyTheme.Info, title);
        PolyTheme.GradientDivider();
    }

    public static void CardHeader(FontAwesomeIcon icon, string title, string? subtitle = null)
    {
        ImGui.PushFont(UiBuilder.IconFont);
        ImGui.TextColored(PolyTheme.AccentHover, icon.ToIconString());
        ImGui.PopFont();
        ImGui.SameLine(0f, PolyTheme.Px(8f));
        ImGui.TextColored(PolyTheme.TextStrong, title);

        if (!string.IsNullOrWhiteSpace(subtitle))
        {
            ImGui.PushStyleColor(ImGuiCol.Text, PolyTheme.TextMuted);
            ImGui.TextWrapped(subtitle);
            ImGui.PopStyleColor();
        }

        ImGui.Spacing();
    }

    public static bool PrimaryButton(string label, Vector2? size = null)
    {
        ImGui.PushStyleColor(ImGuiCol.Button, PolyTheme.Accent);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, PolyTheme.AccentHover);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, PolyTheme.AccentActive);
        ImGui.PushStyleColor(ImGuiCol.Text, PolyTheme.ContrastText(PolyTheme.Accent));
        var clicked = ImGui.Button(label, size ?? Vector2.Zero);
        ImGui.PopStyleColor(4);
        return clicked;
    }

    public static bool StatusDotButton(string id, string label, bool active, Vector4 activeColor, float width = 0f, string? tooltip = null)
    {
        var height = ImGui.GetFrameHeight();
        var padX = PolyTheme.Px(10f);
        var dotR = PolyTheme.Px(4f);
        var dotGap = PolyTheme.Px(7f);
        var textSize = ImGui.CalcTextSize(label);
        var desiredW = width > 0f
            ? width
            : (padX * 2f) + (dotR * 2f) + dotGap + textSize.X;

        var pos = ImGui.GetCursorScreenPos();
        var size = new Vector2(desiredW, height);
        var clicked = ImGui.InvisibleButton(id, size);
        var hovered = ImGui.IsItemHovered();
        if (hovered)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            if (!string.IsNullOrEmpty(tooltip))
                ImGui.SetTooltip(tooltip);
        }

        var draw = ImGui.GetWindowDrawList();
        var rounding = height * 0.5f;
        var bg = active
            ? (hovered ? activeColor with { W = 0.28f } : activeColor with { W = 0.20f })
            : (hovered ? PolyTheme.ButtonHover : PolyTheme.ButtonBg);
        var border = active ? activeColor with { W = 0.75f } : PolyTheme.BorderStrong;
        var dotCol = active ? activeColor : PolyTheme.TextFaint;
        var textCol = active ? PolyTheme.TextStrong : PolyTheme.Text;

        draw.AddRectFilled(pos, pos + size, PolyTheme.U32(bg), rounding);
        draw.AddRect(pos, pos + size, PolyTheme.U32(border), rounding);

        var dotCenter = new Vector2(pos.X + padX + dotR, pos.Y + (height * 0.5f));
        if (active)
            draw.AddCircleFilled(dotCenter, dotR + PolyTheme.Px(2f), PolyTheme.U32(activeColor with { W = 0.28f }), 12);
        draw.AddCircleFilled(dotCenter, dotR, PolyTheme.U32(dotCol), 12);

        var textX = dotCenter.X + dotR + dotGap;
        var textY = pos.Y + ((height - textSize.Y) * 0.5f);
        draw.PushClipRect(pos, pos + size - new Vector2(PolyTheme.Px(6f), 0f), true);
        draw.AddText(new Vector2(textX, textY), PolyTheme.U32(textCol), label);
        draw.PopClipRect();

        return clicked;
    }

    public static void PillBadge(string text, Vector4 color)
    {
        var padX = PolyTheme.Px(7f);
        var padY = PolyTheme.Px(2f);
        var textSize = ImGui.CalcTextSize(text);
        var badgeSize = new Vector2(textSize.X + (padX * 2f), textSize.Y + (padY * 2f));
        var pos = ImGui.GetCursorScreenPos();
        pos.Y += MathF.Max(0f, (ImGui.GetFrameHeight() - badgeSize.Y) * 0.5f);

        ImGui.Dummy(new Vector2(badgeSize.X, ImGui.GetFrameHeight()));

        var draw = ImGui.GetWindowDrawList();
        var max = pos + badgeSize;
        var rounding = badgeSize.Y * 0.5f;
        draw.AddRectFilled(pos, max, PolyTheme.U32(color with { W = 0.16f }), rounding);
        draw.AddRect(pos, max, PolyTheme.U32(color with { W = 0.55f }), rounding);
        draw.AddText(new Vector2(pos.X + padX, pos.Y + padY), PolyTheme.U32(color), text);
    }

    public static bool NavItem(
        string id,
        FontAwesomeIcon icon,
        string label,
        bool selected,
        float width,
        bool showActiveDot = false)
    {
        var height = MathF.Max(PolyTheme.Px(34f), ImGui.GetTextLineHeight() + PolyTheme.Px(14f));
        var size = new Vector2(width, height);
        var pos = ImGui.GetCursorScreenPos();

        var clicked = ImGui.InvisibleButton(id, size);
        var hovered = ImGui.IsItemHovered();
        if (hovered)
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);

        var draw = ImGui.GetWindowDrawList();
        var rounding = PolyTheme.Px(PolyTheme.RadiusMd);
        if (selected)
        {
            draw.AddRectFilled(pos, pos + size, PolyTheme.U32(PolyTheme.AccentSoft), rounding);
            var barX = pos.X + PolyTheme.Px(2f);
            draw.AddRectFilled(
                new Vector2(barX, pos.Y + PolyTheme.Px(6f)),
                new Vector2(barX + PolyTheme.Px(3f), pos.Y + height - PolyTheme.Px(6f)),
                PolyTheme.U32(PolyTheme.Accent),
                PolyTheme.Px(2f));
        }
        else if (hovered)
        {
            draw.AddRectFilled(pos, pos + size, PolyTheme.U32(PolyTheme.SurfaceHover), rounding);
        }

        var iconColor = selected ? PolyTheme.AccentHover : (hovered ? PolyTheme.Text : PolyTheme.TextMuted);
        var textColor = selected ? PolyTheme.TextStrong : (hovered ? PolyTheme.Text : PolyTheme.TextMuted);
        var iconStr = icon.ToIconString();

        ImGui.PushFont(UiBuilder.IconFont);
        var iconSize = ImGui.CalcTextSize(iconStr);
        var iconPos = new Vector2(pos.X + PolyTheme.Px(12f), pos.Y + ((height - iconSize.Y) * 0.5f));
        draw.AddText(iconPos, PolyTheme.U32(iconColor), iconStr);
        ImGui.PopFont();

        var textSize = ImGui.CalcTextSize(label);
        var textPos = new Vector2(pos.X + PolyTheme.Px(34f), pos.Y + ((height - textSize.Y) * 0.5f));
        var rightReserve = PolyTheme.Px(showActiveDot ? 18f : 8f);
        draw.PushClipRect(pos, pos + size - new Vector2(rightReserve, 0f), true);
        draw.AddText(textPos, PolyTheme.U32(textColor), label);
        draw.PopClipRect();

        if (showActiveDot)
        {
            var dotCenter = new Vector2(pos.X + width - PolyTheme.Px(10f), pos.Y + (height * 0.5f));
            draw.AddCircleFilled(dotCenter, PolyTheme.Px(4.5f), PolyTheme.U32(PolyTheme.Success with { W = 0.28f }), 12);
            draw.AddCircleFilled(dotCenter, PolyTheme.Px(3f), PolyTheme.U32(PolyTheme.Success), 12);
        }

        return clicked;
    }

    public static CardScope Card(
        string id,
        float padding = 12f,
        Vector4? bgOverride = null,
        Vector4? borderOverride = null)
        => new(id, PolyTheme.Px(padding), bgOverride ?? PolyTheme.Surface, borderOverride ?? PolyTheme.Border);

    internal sealed class CardScope : IDisposable
    {
        private readonly uint key;
        private readonly float pad;
        private readonly bool drawn;
        private readonly Vector4 bg;
        private readonly Vector4 border;
        private readonly Vector2 min;
        private readonly float width;
        private readonly float height;

        public CardScope(string id, float pad, Vector4 bg, Vector4 border)
        {
            this.pad = pad;
            this.bg = bg;
            this.border = border;
            var label = $"###polycard_{id}";
            this.key = ImGui.GetID(label);
            if (!CardHeights.TryGetValue(this.key, out this.height))
                this.height = PolyTheme.Px(96f);

            this.min = ImGui.GetCursorScreenPos();
            this.width = MathF.Max(PolyTheme.Px(60f), ImGui.GetContentRegionAvail().X);

            ImGui.PushStyleColor(ImGuiCol.ChildBg, Vector4.Zero);
            ImGui.PushStyleColor(ImGuiCol.Border, Vector4.Zero);
            ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, PolyTheme.Px(PolyTheme.RadiusMd));
            ImGui.PushStyleVar(ImGuiStyleVar.ChildBorderSize, 0f);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(pad));

            this.drawn = ImGui.BeginChild(
                label,
                new Vector2(0f, this.height),
                true,
                ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.AlwaysUseWindowPadding);

            ImGui.PushStyleColor(ImGuiCol.Border, PolyTheme.BorderStrong);
        }

        public void Dispose()
        {
            var measured = this.height;
            if (this.drawn)
            {
                measured = MathF.Max(
                    (this.pad * 2f) + ImGui.GetFrameHeight(),
                    ImGui.GetCursorPosY() - ImGui.GetStyle().ItemSpacing.Y + this.pad);
                CardHeights[this.key] = measured;
            }

            ImGui.PopStyleColor();
            ImGui.EndChild();
            ImGui.PopStyleVar(3);
            ImGui.PopStyleColor(2);

            var max = this.min + new Vector2(this.width, measured);
            var rounding = PolyTheme.Px(PolyTheme.RadiusMd);
            var draw = ImGui.GetWindowDrawList();

            // Subtle drop shadow + card fill + border + crisp top highlight.
            draw.AddRectFilled(
                this.min + new Vector2(0f, PolyTheme.Px(2f)),
                max + new Vector2(0f, PolyTheme.Px(2f)),
                PolyTheme.U32(new Vector4(0f, 0f, 0f, 0.22f)),
                rounding);
            draw.AddRectFilled(this.min, max, PolyTheme.U32(this.bg), rounding);
            draw.AddRect(this.min, max, PolyTheme.U32(this.border), rounding);
            draw.AddLine(
                new Vector2(this.min.X + rounding, this.min.Y + 0.5f),
                new Vector2(max.X - rounding, this.min.Y + 0.5f),
                PolyTheme.U32(new Vector4(1f, 1f, 1f, 0.055f)));

            var delta = measured - this.height;
            if (Math.Abs(delta) > 0.5f)
            {
                ImGui.SetCursorPosY(ImGui.GetCursorPosY() + delta - ImGui.GetStyle().ItemSpacing.Y);
                ImGui.Dummy(Vector2.Zero);
            }
        }
    }
}
