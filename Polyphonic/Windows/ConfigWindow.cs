using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiFileDialog;
using Dalamud.Interface.Windowing;
using Polyphonic.Core;
using Polyphonic.Windows.ConfigTabs;

namespace Polyphonic.Windows;

/// <summary>
/// Studio configuration window with sidebar navigation, live footer status, and localized cards.
/// </summary>
internal sealed class ConfigWindow : Window, IDisposable
{
    private enum ConfigSection
    {
        MidiStudio = 0,
        PlayAudio = 1,
        PresetsFret = 2,
        Keybinds = 3,
        AdvancedDiagnostics = 4,
    }

    private readonly Configuration configuration;
    private readonly IDispatchController controller;
    private readonly FileDialogManager fileDialogManager = new();
    private readonly MidiPlayerTab midiPlayerTab;
    private readonly GeneralAudioTab generalAudioTab;
    private readonly PresetsFretEditorTab presetsFretEditorTab;
    private readonly KeybindsTab keybindsTab;
    private readonly DiagnosticsTab diagnosticsTab;

    private ConfigSection activeSection = ConfigSection.MidiStudio;

    public ConfigWindow(Configuration configuration, IDispatchController controller)
        : base("Polyphonic Studio###PolyphonicConfig", ImGuiWindowFlags.None)
    {
        this.configuration = configuration;
        this.controller = controller;
        this.midiPlayerTab = new MidiPlayerTab(configuration, controller, this.fileDialogManager);
        this.generalAudioTab = new GeneralAudioTab(configuration, controller);
        this.presetsFretEditorTab = new PresetsFretEditorTab(configuration, controller, this.fileDialogManager);
        this.keybindsTab = new KeybindsTab(configuration);
        this.diagnosticsTab = new DiagnosticsTab(configuration, controller);

        this.Size = new Vector2(940f, 700f);
        this.SizeCondition = ImGuiCond.FirstUseEver;
        this.SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(720f, 480f),
            MaximumSize = new Vector2(1800f, 1300f),
        };
    }

    public override void PreDraw()
    {
        this.WindowName = $"{Loc.T("win.config")}###PolyphonicConfig";
        PolyTheme.PushForWindow();
    }

    public override void PostDraw() => PolyTheme.PopForWindow();

    public void Dispose()
    {
        this.keybindsTab.CancelCapture();
        this.midiPlayerTab.Dispose();
    }

    public override void OnClose()
        => this.keybindsTab.CancelCapture();

    public void OpenToMidiTab()
    {
        this.IsOpen = true;
        this.activeSection = ConfigSection.MidiStudio;
    }

    public override void Draw()
    {
        PolyTheme.TitleBarAccent();
        using var content = PolyTheme.WindowContent();

        var sidebarWidth = PolyTheme.Px(196f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, PolyTheme.Px(12f, 12f));
        const ImGuiWindowFlags sidebarFlags =
            ImGuiWindowFlags.NoScrollbar |
            ImGuiWindowFlags.NoScrollWithMouse |
            ImGuiWindowFlags.AlwaysUseWindowPadding;

        if (ImGui.BeginChild("PolyConfigSidebar", new Vector2(sidebarWidth, 0f), false, sidebarFlags))
        {
            DrawSidebarBackground();

            ImGui.PushFont(UiBuilder.IconFont);
            ImGui.TextColored(PolyTheme.AccentHover, FontAwesomeIcon.Music.ToIconString());
            ImGui.PopFont();
            ImGui.SameLine(0f, PolyTheme.Px(8f));
            ImGui.TextColored(PolyTheme.TextStrong, "Polyphonic");
            ImGui.TextColored(PolyTheme.TextMuted, Loc.T("nav.subtitle"));

            ImGui.Spacing();
            PolyTheme.GradientDivider();
            ImGui.Spacing();

            var navWidth = MathF.Max(60f, ImGui.GetContentRegionAvail().X);
            var isMidiPlaying = this.controller.MidiSequencer.IsPlaying;
            this.DrawNavEntry(ConfigSection.MidiStudio, FontAwesomeIcon.CompactDisc, Loc.T("nav.midi_studio"), navWidth, showDot: isMidiPlaying);
            this.DrawNavEntry(ConfigSection.PlayAudio, FontAwesomeIcon.SlidersH, Loc.T("nav.play_audio"), navWidth);
            this.DrawNavEntry(ConfigSection.PresetsFret, FontAwesomeIcon.Guitar, Loc.T("nav.presets_fret"), navWidth);
            this.DrawNavEntry(ConfigSection.Keybinds, FontAwesomeIcon.Keyboard, Loc.T("nav.keybinds"), navWidth);
            this.DrawNavEntry(ConfigSection.AdvancedDiagnostics, FontAwesomeIcon.Wrench, Loc.T("nav.advanced_diag"), navWidth);

            this.DrawSidebarFooter(navWidth);
        }
        ImGui.EndChild();
        ImGui.PopStyleVar();

        ImGui.SameLine(0f, PolyTheme.Px(12f));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, PolyTheme.Px(4f, 2f));
        if (ImGui.BeginChild("PolyConfigContent", Vector2.Zero, false, ImGuiWindowFlags.AlwaysUseWindowPadding))
        {
            switch (this.activeSection)
            {
                case ConfigSection.MidiStudio:
                    this.midiPlayerTab.Draw();
                    break;
                case ConfigSection.PlayAudio:
                    this.generalAudioTab.Draw();
                    break;
                case ConfigSection.PresetsFret:
                    this.presetsFretEditorTab.Draw();
                    break;
                case ConfigSection.Keybinds:
                    this.keybindsTab.Draw();
                    break;
                case ConfigSection.AdvancedDiagnostics:
                    this.diagnosticsTab.Draw();
                    break;
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleVar();

        this.fileDialogManager.Draw();
    }

    private void DrawNavEntry(ConfigSection section, FontAwesomeIcon icon, string label, float width, bool showDot = false)
    {
        if (PolyWidgets.NavItem($"##PolyNav_{(int)section}", icon, label, this.activeSection == section, width, showActiveDot: showDot))
            this.activeSection = section;
    }

    private void DrawSidebarFooter(float width)
    {
        var style = ImGui.GetStyle();
        var bottomPad = style.WindowPadding.Y;
        var btnH = ImGui.GetFrameHeight();
        var dividerGap = PolyTheme.Px(10f);
        var targetBtnY = ImGui.GetWindowHeight() - bottomPad - btnH;

        if (ImGui.GetCursorPosY() + dividerGap + PolyTheme.Px(4f) > targetBtnY)
            return;

        var winPos = ImGui.GetWindowPos();
        var divY = winPos.Y + targetBtnY - dividerGap;
        var leftX = winPos.X + style.WindowPadding.X;
        ImGui.GetWindowDrawList().AddLine(
            new Vector2(leftX, divY),
            new Vector2(leftX + width, divY),
            PolyTheme.U32(PolyTheme.Border),
            1f);

        ImGui.SetCursorPosY(targetBtnY);

        var state = this.controller.RuntimeState;
        var armKey = HudWindow.FormatVirtualKeyShort(this.configuration.Keybinds.ArmToggle);
        var armText = state.IsArmed
            ? Loc.Tf("common.input_on_short", armKey)
            : Loc.Tf("common.input_off_short", armKey);
        var perfText = state.IsPerforming ? Loc.T("common.perf_active") : Loc.T("common.perf_inactive");
        if (PolyWidgets.StatusDotButton(
                "##SideInputArm",
                armText,
                state.IsArmed,
                PolyTheme.Success,
                width,
                Loc.Tf("common.input_tip", perfText)))
        {
            this.controller.ToggleArmed();
        }
    }

    private static void DrawSidebarBackground()
    {
        var min = ImGui.GetWindowPos();
        var max = min + ImGui.GetWindowSize();
        var rounding = PolyTheme.Px(PolyTheme.RadiusLg);
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(min, max, PolyTheme.U32(PolyTheme.Sidebar), rounding);

        // Start ambient accent wash at alpha 0 inside the top edge so nothing bleeds past rounded corners.
        var inset = new Vector2(1f, 1f);
        var washStart = min + inset;
        var peakY = MathF.Min(max.Y - 1f, min.Y + PolyTheme.Px(34f));
        var endY = MathF.Min(max.Y - 1f, min.Y + MathF.Min(PolyTheme.Px(140f), (max.Y - min.Y) * 0.45f));
        var zeroWash = PolyTheme.U32(PolyTheme.AccentSoft with { W = 0f });
        var peakWash = PolyTheme.U32(PolyTheme.AccentSoft with { W = 0.09f });

        if (peakY > washStart.Y + 1f && endY > peakY + 1f)
        {
            draw.AddRectFilledMultiColor(
                washStart,
                new Vector2(max.X - 1f, peakY),
                zeroWash,
                zeroWash,
                peakWash,
                peakWash);
            draw.AddRectFilledMultiColor(
                new Vector2(washStart.X, peakY),
                new Vector2(max.X - 1f, endY),
                peakWash,
                peakWash,
                zeroWash,
                zeroWash);
        }

        draw.AddRect(min, max, PolyTheme.U32(PolyTheme.Border), rounding);
    }
}
