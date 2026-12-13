using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;

namespace Polyphonic.Windows.ConfigTabs;

/// <summary>
/// Renders the Keybinds configuration tab and manages interactive key capture.
/// </summary>
internal sealed class KeybindsTab
{
    private readonly Configuration configuration;
    private readonly HashSet<VirtualKey> prevCaptureKeys = [];

    private string? capturingBindId;
    private Action<VirtualKey>? capturingSetter;

    public KeybindsTab(Configuration configuration)
    {
        this.configuration = configuration;
    }

    public void CancelCapture()
    {
        this.capturingBindId = null;
        this.capturingSetter = null;
    }

    public void Draw()
    {
        if (this.capturingBindId is not null)
            this.PollKeyCapture();

        ImGui.TextWrapped("Click any Rebind button, then press a key (Esc to cancel). Clear removes optional bindings.");
        if (ImGui.Button("Reset Defaults##KeybindsReset"))
        {
            this.configuration.Keybinds.ResetDefaults();
            this.configuration.Save();
            this.CancelCapture();
        }

        if (this.capturingBindId is not null)
        {
            ImGui.SameLine();
            ImGui.TextColored(UiPalette.Warn, $"Listening for key ({this.capturingBindId})... Press Esc to cancel.");
        }

        ImGui.Spacing();

        if (!ImGui.BeginTable("PolyKeybindsTable", 3, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingStretchProp))
            return;

        ImGui.TableSetupColumn("Action", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("Binding", ImGuiTableColumnFlags.WidthFixed, 130f);
        ImGui.TableSetupColumn("Controls", ImGuiTableColumnFlags.WidthFixed, 170f);
        ImGui.TableHeadersRow();

        var kb = this.configuration.Keybinds;
        DrawSectionHeader("Chord Slots & Bank");
        this.DrawRow("Chord Slot I", "Slot1", kb.ChordSlot1, k => kb.ChordSlot1 = k);
        this.DrawRow("Chord Slot II", "Slot2", kb.ChordSlot2, k => kb.ChordSlot2 = k);
        this.DrawRow("Chord Slot III", "Slot3", kb.ChordSlot3, k => kb.ChordSlot3 = k);
        this.DrawRow("Chord Slot IV", "Slot4", kb.ChordSlot4, k => kb.ChordSlot4 = k);
        this.DrawRow("Chord Slot V", "Slot5", kb.ChordSlot5, k => kb.ChordSlot5 = k);
        this.DrawRow("Chord Slot VI", "Slot6", kb.ChordSlot6, k => kb.ChordSlot6 = k);
        this.DrawRow("Page Previous", "PagePrev", kb.PagePrev, k => kb.PagePrev = k);
        this.DrawRow("Page Next", "PageNext", kb.PageNext, k => kb.PageNext = k);

        DrawSectionHeader("Modifiers & Capo");
        this.DrawRow("Modifier: Minor (m)", "ModMinor", kb.ModMinor, k => kb.ModMinor = k);
        this.DrawRow("Modifier: Dom7 (7)", "ModDom7", kb.ModDom7, k => kb.ModDom7 = k);
        this.DrawRow("Modifier: Maj7", "ModMaj7", kb.ModMaj7, k => kb.ModMaj7 = k);
        this.DrawRow("Modifier: Sus4", "ModSus4", kb.ModSus4, k => kb.ModSus4 = k);
        this.DrawRow("Modifier: Add9", "ModAdd9", kb.ModAdd9, k => kb.ModAdd9 = k);
        this.DrawRow("Modifier: Power5 (5)", "ModPower5", kb.ModPower5, k => kb.ModPower5 = k);
        this.DrawRow("Capo -1", "CapoDown", kb.CapoDown, k => kb.CapoDown = k);
        this.DrawRow("Capo +1", "CapoUp", kb.CapoUp, k => kb.CapoUp = k);

        DrawSectionHeader("Strings, Strum & Articulations");
        this.DrawRow("String 6 (Low E)", "S6", kb.String6, k => kb.String6 = k);
        this.DrawRow("String 5 (A)", "S5", kb.String5, k => kb.String5 = k);
        this.DrawRow("String 4 (D)", "S4", kb.String4, k => kb.String4 = k);
        this.DrawRow("String 3 (G)", "S3", kb.String3, k => kb.String3 = k);
        this.DrawRow("String 2 (B)", "S2", kb.String2, k => kb.String2 = k);
        this.DrawRow("String 1 (High E)", "S1", kb.String1, k => kb.String1 = k);
        this.DrawRow("Down Strum (6->1)", "DownStrum", kb.DownStrum, k => kb.DownStrum = k);
        this.DrawRow("Up Strum (1->6)", "UpStrum", kb.UpStrum, k => kb.UpStrum = k);
        this.DrawRow("Hammer-On +1", "Hammer1", kb.HammerOn1, k => kb.HammerOn1 = k);
        this.DrawRow("Hammer-On +2", "Hammer2", kb.HammerOn2, k => kb.HammerOn2 = k);
        this.DrawRow("Palm Mute / Damp", "PalmMute", kb.PalmMute, k => kb.PalmMute = k);
        this.DrawRow("Toggle Fret / Keyboard Mode", "ModeToggle", kb.ModeToggle, k => kb.ModeToggle = k);
        this.DrawRow("Arm / Disarm Toggle", "ArmToggle", kb.ArmToggle, k => kb.ArmToggle = k, allowClear: false);

        ImGui.EndTable();
    }

    private static void DrawSectionHeader(string title)
    {
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        ImGui.TextColored(UiPalette.Section, title);
        ImGui.TableNextColumn();
        ImGui.TableNextColumn();
    }

    private void DrawRow(
        string actionName,
        string bindId,
        VirtualKey currentKey,
        Action<VirtualKey> setter,
        bool allowClear = true)
    {
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(actionName);

        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        var isCapturing = string.Equals(this.capturingBindId, bindId, StringComparison.Ordinal);
        ImGui.TextColored(
            isCapturing ? UiPalette.Warn : (currentKey == VirtualKey.NO_KEY ? UiPalette.Muted : UiPalette.Ok),
            isCapturing ? "<Press Key...>" : currentKey.ToString());

        ImGui.TableNextColumn();
        if (ImGui.SmallButton(isCapturing ? $"Cancel##Kb_{bindId}" : $"Rebind##Kb_{bindId}"))
        {
            if (isCapturing)
            {
                this.CancelCapture();
            }
            else
            {
                this.capturingBindId = bindId;
                this.capturingSetter = setter;
                this.SnapshotPressedKeys();
            }
        }

        if (allowClear)
        {
            ImGui.SameLine();
            ImGui.BeginDisabled(currentKey == VirtualKey.NO_KEY);
            if (ImGui.SmallButton($"Clear##KbClear_{bindId}"))
            {
                setter(VirtualKey.NO_KEY);
                this.configuration.Save();
            }
            ImGui.EndDisabled();
        }
    }

    private void SnapshotPressedKeys()
    {
        this.prevCaptureKeys.Clear();
        if (PluginServices.KeyState is null)
            return;

        foreach (var k in PluginServices.KeyState.GetValidVirtualKeys())
        {
            if (PluginServices.KeyState[k])
                this.prevCaptureKeys.Add(k);
        }
    }

    private void PollKeyCapture()
    {
        ImGui.SetNextFrameWantCaptureKeyboard(true);
        if (PluginServices.KeyState is null || this.capturingSetter is null)
            return;

        foreach (var k in PluginServices.KeyState.GetValidVirtualKeys())
        {
            if (!PluginServices.KeyState[k])
                continue;

            if (this.prevCaptureKeys.Contains(k))
                continue;

            if (k == VirtualKey.ESCAPE)
            {
                this.CancelCapture();
                return;
            }

            this.capturingSetter(k);
            this.configuration.Save();
            this.CancelCapture();
            return;
        }

        this.SnapshotPressedKeys();
    }
}
