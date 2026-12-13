using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.ImGuiFileDialog;
using Dalamud.Interface.Windowing;
using Polyphonic.Core;
using Polyphonic.Windows.ConfigTabs;

namespace Polyphonic.Windows;

/// <summary>
/// Thin configuration window host that coordinates the file dialog manager and tab views.
/// </summary>
internal sealed class ConfigWindow : Window, IDisposable
{
    private readonly FileDialogManager fileDialogManager = new();
    private readonly GeneralAudioTab generalAudioTab;
    private readonly KeybindsTab keybindsTab;
    private readonly PresetsFretEditorTab presetsFretEditorTab;
    private readonly MidiPlayerTab midiPlayerTab;
    private readonly DiagnosticsTab diagnosticsTab;

    private bool selectMidiTabNextDraw;

    public ConfigWindow(Configuration configuration, IDispatchController controller)
        : base("Polyphonic Configuration###PolyphonicConfig", ImGuiWindowFlags.None)
    {
        this.generalAudioTab = new GeneralAudioTab(configuration, controller);
        this.keybindsTab = new KeybindsTab(configuration);
        this.presetsFretEditorTab = new PresetsFretEditorTab(configuration, controller, this.fileDialogManager);
        this.midiPlayerTab = new MidiPlayerTab(configuration, controller, this.fileDialogManager);
        this.diagnosticsTab = new DiagnosticsTab(controller);

        this.Size = new Vector2(760f, 660f);
        this.SizeCondition = ImGuiCond.FirstUseEver;
        this.SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(560f, 440f),
            MaximumSize = new Vector2(1600f, 1300f),
        };
    }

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
        this.selectMidiTabNextDraw = true;
    }

    public override void Draw()
    {
        if (ImGui.BeginTabBar("PolyphonicConfigTabs", ImGuiTabBarFlags.None))
        {
            if (ImGui.BeginTabItem("General & Audio"))
            {
                this.generalAudioTab.Draw();
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem("Keybinds"))
            {
                this.keybindsTab.Draw();
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem("Presets & Fret Editor"))
            {
                this.presetsFretEditorTab.Draw();
                ImGui.EndTabItem();
            }

            var midiTabFlags = this.selectMidiTabNextDraw ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;
            if (ImGui.BeginTabItem("MIDI & Multi-Instrument", midiTabFlags))
            {
                this.selectMidiTabNextDraw = false;
                this.midiPlayerTab.Draw();
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem("Diagnostics"))
            {
                this.diagnosticsTab.Draw();
                ImGui.EndTabItem();
            }

            ImGui.EndTabBar();
        }

        this.fileDialogManager.Draw();
    }
}
