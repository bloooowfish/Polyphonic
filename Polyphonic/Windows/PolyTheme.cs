using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Polyphonic.Core;

namespace Polyphonic.Windows;

public static class PolyTheme
{
    public const float RadiusSm = 5f;
    public const float RadiusMd = 7f;
    public const float RadiusLg = 10f;
    public const float RadiusPill = 999f;

    public static readonly Vector4 Bg = Hex(0x141519);
    public static readonly Vector4 Sidebar = Hex(0x0E0F13);
    public static readonly Vector4 Surface = Hex(0x1C1E25);
    public static readonly Vector4 SurfaceHover = Hex(0x242731);
    public static readonly Vector4 SurfaceActive = Hex(0x2C303D);

    public static readonly Vector4 Border = Hex(0x2A2D38);
    public static readonly Vector4 BorderStrong = Hex(0x3E4352);

    public static readonly Vector4 Input = Hex(0x0F1015);
    public static readonly Vector4 InputHover = Hex(0x171921);
    public static readonly Vector4 InputActive = Hex(0x1F222C);

    public static readonly Vector4 ButtonBg = Hex(0x292C36);
    public static readonly Vector4 ButtonHover = Hex(0x353947);
    public static readonly Vector4 ButtonActive = Hex(0x414656);

    public static readonly Vector4 Text = Hex(0xECEEF2);
    public static readonly Vector4 TextMuted = Hex(0x9BA3B0);
    public static readonly Vector4 TextFaint = Hex(0x646B7A);
    public static readonly Vector4 TextStrong = Hex(0xFFFFFF);
    public static readonly Vector4 Ink = Hex(0x111318);

    public static readonly Vector4 Success = Hex(0x3DD68C);
    public static readonly Vector4 Warning = Hex(0xF5C542);
    public static readonly Vector4 Danger = Hex(0xE5484D);
    public static readonly Vector4 Info = Hex(0x5EA8FF);
    public static readonly Vector4 RowAlt = new(1f, 1f, 1f, 0.028f);

    private readonly record struct AccentPalette(
        Vector4 Accent,
        Vector4 Hover,
        Vector4 Active,
        Vector4 Soft,
        Vector4 From,
        Vector4 To);

    private static readonly AccentPalette RosePalette = new(
        Hex(0xE8458B), Hex(0xF361A0), Hex(0xC73474), Hex(0xE8458B, 0.18f), Hex(0xE8458B), Hex(0x6B7BFF));

    private static readonly AccentPalette BluePalette = new(
        Hex(0x4C9AFF), Hex(0x6EB0FF), Hex(0x337CE0), Hex(0x4C9AFF, 0.18f), Hex(0x4C9AFF), Hex(0x22D3EE));

    private static readonly AccentPalette MintPalette = new(
        Hex(0x2FD48F), Hex(0x4FE3A4), Hex(0x1FB074), Hex(0x2FD48F, 0.18f), Hex(0x2FD48F), Hex(0x38BDF8));

    private static readonly AccentPalette VioletPalette = new(
        Hex(0x9B6BFF), Hex(0xB28CFF), Hex(0x7D4CE0), Hex(0x9B6BFF, 0.18f), Hex(0x9B6BFF), Hex(0xEC4899));

    private static readonly AccentPalette AmberPalette = new(
        Hex(0xF5A623), Hex(0xFFBD4A), Hex(0xD48812), Hex(0xF5A623, 0.18f), Hex(0xF5A623), Hex(0xF43F5E));

    private static readonly Stack<Scope> WindowScopes = new();
    private static Vector2 titleFramePadding;
    private static UiAccentPreset activePreset = UiAccentPreset.Rose;

    public static UiAccentPreset ActiveAccent => activePreset;

    public static Vector4 Accent => CurrentPalette.Accent;
    public static Vector4 AccentHover => CurrentPalette.Hover;
    public static Vector4 AccentActive => CurrentPalette.Active;
    public static Vector4 AccentSoft => CurrentPalette.Soft;
    public static Vector4 AccentFrom => CurrentPalette.From;
    public static Vector4 AccentTo => CurrentPalette.To;

    private static AccentPalette CurrentPalette => GetPalette(activePreset);

    public static void SetAccent(UiAccentPreset preset)
        => activePreset = Enum.IsDefined(preset) ? preset : UiAccentPreset.Rose;

    public static Vector4 GetPresetPreviewColor(UiAccentPreset preset)
        => GetPalette(preset).Accent;

    public static Vector4 ContrastText(Vector4 bg)
    {
        var lum = (0.2126f * bg.X) + (0.7152f * bg.Y) + (0.0722f * bg.Z);
        return lum > 0.45f ? Ink : TextStrong;
    }

    public static float Px(float v) => v * ImGuiHelpers.GlobalScale;
    public static Vector2 Px(float x, float y) => new(x * ImGuiHelpers.GlobalScale, y * ImGuiHelpers.GlobalScale);
    public static uint U32(Vector4 c) => ImGui.GetColorU32(c);

    private static Vector2 ContentFramePadding => Px(8f, 5f);

    public static void PushForWindow()
    {
        titleFramePadding = ImGui.GetStyle().FramePadding;
        var s = new Scope();

        s.Color(ImGuiCol.WindowBg, Bg);
        s.Color(ImGuiCol.ChildBg, Vector4.Zero);
        s.Color(ImGuiCol.PopupBg, Surface);
        s.Color(ImGuiCol.Border, BorderStrong);
        s.Color(ImGuiCol.BorderShadow, Vector4.Zero);
        s.Color(ImGuiCol.Text, Text);
        s.Color(ImGuiCol.TextDisabled, TextFaint);
        s.Color(ImGuiCol.TextSelectedBg, AccentSoft);
        s.Color(ImGuiCol.TitleBg, Sidebar);
        s.Color(ImGuiCol.TitleBgActive, Sidebar);
        s.Color(ImGuiCol.TitleBgCollapsed, Sidebar);
        s.Color(ImGuiCol.MenuBarBg, Sidebar);

        s.Color(ImGuiCol.FrameBg, Input);
        s.Color(ImGuiCol.FrameBgHovered, InputHover);
        s.Color(ImGuiCol.FrameBgActive, InputActive);
        s.Color(ImGuiCol.CheckMark, Accent);
        s.Color(ImGuiCol.SliderGrab, Accent);
        s.Color(ImGuiCol.SliderGrabActive, AccentHover);

        s.Color(ImGuiCol.Button, ButtonBg);
        s.Color(ImGuiCol.ButtonHovered, ButtonHover);
        s.Color(ImGuiCol.ButtonActive, ButtonActive);
        s.Color(ImGuiCol.Header, AccentSoft);
        s.Color(ImGuiCol.HeaderHovered, SurfaceHover);
        s.Color(ImGuiCol.HeaderActive, SurfaceActive);
        s.Color(ImGuiCol.Separator, Border);
        s.Color(ImGuiCol.SeparatorHovered, BorderStrong);
        s.Color(ImGuiCol.SeparatorActive, Accent);
        s.Color(ImGuiCol.ResizeGrip, Border);
        s.Color(ImGuiCol.ResizeGripHovered, BorderStrong);
        s.Color(ImGuiCol.ResizeGripActive, Accent);

        s.Color(ImGuiCol.Tab, Vector4.Zero);
        s.Color(ImGuiCol.TabHovered, SurfaceHover);
        s.Color(ImGuiCol.TabActive, AccentSoft);
        s.Color(ImGuiCol.TabUnfocused, Vector4.Zero);
        s.Color(ImGuiCol.TabUnfocusedActive, AccentSoft);

        s.Color(ImGuiCol.TableHeaderBg, Surface);
        s.Color(ImGuiCol.TableBorderStrong, BorderStrong);
        s.Color(ImGuiCol.TableBorderLight, Border);
        s.Color(ImGuiCol.TableRowBg, Vector4.Zero);
        s.Color(ImGuiCol.TableRowBgAlt, RowAlt);

        s.Color(ImGuiCol.ScrollbarBg, Vector4.Zero);
        s.Color(ImGuiCol.ScrollbarGrab, BorderStrong);
        s.Color(ImGuiCol.ScrollbarGrabHovered, TextFaint);
        s.Color(ImGuiCol.ScrollbarGrabActive, TextMuted);
        s.Color(ImGuiCol.NavHighlight, Accent);

        s.Var(ImGuiStyleVar.WindowRounding, Px(8f));
        s.Var(ImGuiStyleVar.FrameRounding, Px(RadiusSm));
        s.Var(ImGuiStyleVar.GrabRounding, Px(RadiusSm));
        s.Var(ImGuiStyleVar.ChildRounding, Px(RadiusMd));
        s.Var(ImGuiStyleVar.PopupRounding, Px(RadiusMd));
        s.Var(ImGuiStyleVar.ScrollbarRounding, Px(RadiusPill));
        s.Var(ImGuiStyleVar.TabRounding, Px(RadiusSm));
        s.Var(ImGuiStyleVar.ItemSpacing, Px(8f, 7f));
        s.Var(ImGuiStyleVar.WindowPadding, Px(14f, 12f));
        s.Var(ImGuiStyleVar.ScrollbarSize, Px(10f));
        s.Var(ImGuiStyleVar.FrameBorderSize, 1f);
        s.Var(ImGuiStyleVar.ChildBorderSize, 1f);

        WindowScopes.Push(s);
    }

    public static IDisposable WindowContent()
        => ImRaii.PushStyle(ImGuiStyleVar.FramePadding, ContentFramePadding, WindowScopes.Count > 0);

    public static void PopForWindow()
    {
        if (WindowScopes.Count > 0)
            WindowScopes.Pop().Dispose();
    }

    public static void TitleBarAccent()
    {
        var winPos = ImGui.GetWindowPos();
        var winSize = ImGui.GetWindowSize();
        var draw = ImGui.GetWindowDrawList();
        draw.PushClipRect(winPos, winPos + winSize, false);
        var padY = WindowScopes.Count > 0 ? titleFramePadding.Y : ImGui.GetStyle().FramePadding.Y;
        var y = winPos.Y + ImGui.GetFontSize() + (padY * 2f);
        draw.AddRectFilledMultiColor(
            new Vector2(winPos.X, y),
            new Vector2(winPos.X + winSize.X, y + Px(2f)),
            U32(AccentFrom),
            U32(AccentTo),
            U32(AccentTo),
            U32(AccentFrom));
        draw.PopClipRect();
    }

    public static void GradientDivider()
    {
        var p = ImGui.GetCursorScreenPos();
        var w = MathF.Max(20f, ImGui.GetContentRegionAvail().X);
        var h = Px(1.5f);
        var dl = ImGui.GetWindowDrawList();
        var from = U32(AccentFrom);
        var to = U32(AccentTo with { W = 0f });
        dl.AddRectFilledMultiColor(p, p + new Vector2(w, h), from, to, to, from);
        ImGui.Dummy(new Vector2(w, h + Px(4f)));
    }

    public static void SubtleDivider()
    {
        ImGui.Dummy(new Vector2(0f, Px(2f)));
        var p = ImGui.GetCursorScreenPos();
        var w = MathF.Max(20f, ImGui.GetContentRegionAvail().X);
        ImGui.GetWindowDrawList().AddLine(p, new Vector2(p.X + w, p.Y), U32(Border), 1f);
        ImGui.Dummy(new Vector2(w, Px(3f)));
    }

    private static AccentPalette GetPalette(UiAccentPreset preset) => preset switch
    {
        UiAccentPreset.Blue => BluePalette,
        UiAccentPreset.Mint => MintPalette,
        UiAccentPreset.Violet => VioletPalette,
        UiAccentPreset.Amber => AmberPalette,
        _ => RosePalette,
    };

    private static Vector4 Hex(uint rgb, float a = 1f) => new(
        ((rgb >> 16) & 0xFF) / 255f,
        ((rgb >> 8) & 0xFF) / 255f,
        (rgb & 0xFF) / 255f,
        a);

    private sealed class Scope : IDisposable
    {
        private int colors;
        private int vars;

        public void Color(ImGuiCol col, Vector4 value)
        {
            ImGui.PushStyleColor(col, value);
            this.colors++;
        }

        public void Var(ImGuiStyleVar var, float value)
        {
            ImGui.PushStyleVar(var, value);
            this.vars++;
        }

        public void Var(ImGuiStyleVar var, Vector2 value)
        {
            ImGui.PushStyleVar(var, value);
            this.vars++;
        }

        public void Dispose()
        {
            if (this.colors > 0)
                ImGui.PopStyleColor(this.colors);
            if (this.vars > 0)
                ImGui.PopStyleVar(this.vars);
        }
    }
}
