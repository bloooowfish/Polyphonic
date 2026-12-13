using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Interface;
using Polyphonic.Core;

namespace Polyphonic.Windows.ConfigTabs;

/// <summary>
/// Renders the localized Keybinds configuration tab and manages interactive key capture.
/// </summary>
internal sealed class KeybindsTab
{
    private readonly Configuration configuration;
    private readonly HashSet<VirtualKey> prevCaptureKeys = [];

    private string? capturingBindId;
    private string? capturingLabel;
    private Action<VirtualKey>? capturingSetter;

    public KeybindsTab(Configuration configuration)
    {
        this.configuration = configuration;
    }

    public void CancelCapture()
    {
        this.capturingBindId = null;
        this.capturingLabel = null;
        this.capturingSetter = null;
    }

    public void Draw()
    {
        using (var headerCard = PolyWidgets.Card("KeybindsHeaderCard"))
        {
            PolyWidgets.CardHeader(
                FontAwesomeIcon.Keyboard,
                Loc.T("keybinds.title"),
                Loc.T("keybinds.desc"));

            if (this.capturingBindId is not null)
                this.PollKeyCapture();

            if (ImGui.Button($"{Loc.T("common.reset_defaults")}##KeybindsReset"))
            {
                this.configuration.Keybinds.ResetDefaults();
                this.configuration.Save();
                this.CancelCapture();
            }

            if (this.capturingBindId is not null)
            {
                ImGui.SameLine(0f, PolyTheme.Px(10f));
                PolyWidgets.PillBadge(
                    Loc.Tf("keybinds.listening", this.capturingLabel ?? this.capturingBindId),
                    PolyTheme.Warning);
            }
        }

        ImGui.Spacing();

        if (!ImGui.BeginTable("PolyKeybindsTable", 3, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingStretchProp))
            return;

        ImGui.TableSetupColumn($"{Loc.T("keybinds.col.action")}###KbColAct", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn($"{Loc.T("keybinds.col.binding")}###KbColKey", ImGuiTableColumnFlags.WidthFixed, PolyTheme.Px(120f));
        ImGui.TableSetupColumn($"{Loc.T("keybinds.col.controls")}###KbColCtrl", ImGuiTableColumnFlags.WidthFixed, PolyTheme.Px(176f));
        ImGui.TableHeadersRow();

        var kb = this.configuration.Keybinds;
        DrawSectionHeader(Loc.T("keybinds.sec.chords"));
        this.DrawRow(Loc.Tf("keybinds.act.slot", "I"), "Slot1", kb.ChordSlot1, k => kb.ChordSlot1 = k);
        this.DrawRow(Loc.Tf("keybinds.act.slot", "II"), "Slot2", kb.ChordSlot2, k => kb.ChordSlot2 = k);
        this.DrawRow(Loc.Tf("keybinds.act.slot", "III"), "Slot3", kb.ChordSlot3, k => kb.ChordSlot3 = k);
        this.DrawRow(Loc.Tf("keybinds.act.slot", "IV"), "Slot4", kb.ChordSlot4, k => kb.ChordSlot4 = k);
        this.DrawRow(Loc.Tf("keybinds.act.slot", "V"), "Slot5", kb.ChordSlot5, k => kb.ChordSlot5 = k);
        this.DrawRow(Loc.Tf("keybinds.act.slot", "VI"), "Slot6", kb.ChordSlot6, k => kb.ChordSlot6 = k);
        this.DrawRow(Loc.T("keybinds.act.page_prev"), "PagePrev", kb.PagePrev, k => kb.PagePrev = k);
        this.DrawRow(Loc.T("keybinds.act.page_next"), "PageNext", kb.PageNext, k => kb.PageNext = k);

        DrawSectionHeader(Loc.T("keybinds.sec.modifiers"));
        this.DrawRow(Loc.T("keybinds.act.mod_minor"), "ModMinor", kb.ModMinor, k => kb.ModMinor = k);
        this.DrawRow(Loc.T("keybinds.act.mod_dom7"), "ModDom7", kb.ModDom7, k => kb.ModDom7 = k);
        this.DrawRow(Loc.T("keybinds.act.mod_maj7"), "ModMaj7", kb.ModMaj7, k => kb.ModMaj7 = k);
        this.DrawRow(Loc.T("keybinds.act.mod_sus4"), "ModSus4", kb.ModSus4, k => kb.ModSus4 = k);
        this.DrawRow(Loc.T("keybinds.act.mod_add9"), "ModAdd9", kb.ModAdd9, k => kb.ModAdd9 = k);
        this.DrawRow(Loc.T("keybinds.act.mod_power5"), "ModPower5", kb.ModPower5, k => kb.ModPower5 = k);
        this.DrawRow(Loc.T("keybinds.act.capo_down"), "CapoDown", kb.CapoDown, k => kb.CapoDown = k);
        this.DrawRow(Loc.T("keybinds.act.capo_up"), "CapoUp", kb.CapoUp, k => kb.CapoUp = k);

        DrawSectionHeader(Loc.T("keybinds.sec.strings"));
        this.DrawRow(Loc.T("keybinds.act.s6"), "S6", kb.String6, k => kb.String6 = k);
        this.DrawRow(Loc.T("keybinds.act.s5"), "S5", kb.String5, k => kb.String5 = k);
        this.DrawRow(Loc.T("keybinds.act.s4"), "S4", kb.String4, k => kb.String4 = k);
        this.DrawRow(Loc.T("keybinds.act.s3"), "S3", kb.String3, k => kb.String3 = k);
        this.DrawRow(Loc.T("keybinds.act.s2"), "S2", kb.String2, k => kb.String2 = k);
        this.DrawRow(Loc.T("keybinds.act.s1"), "S1", kb.String1, k => kb.String1 = k);
        this.DrawRow(Loc.T("keybinds.act.down_strum"), "DownStrum", kb.DownStrum, k => kb.DownStrum = k);
        this.DrawRow(Loc.T("keybinds.act.up_strum"), "UpStrum", kb.UpStrum, k => kb.UpStrum = k);
        this.DrawRow(Loc.T("keybinds.act.ho1"), "Hammer1", kb.HammerOn1, k => kb.HammerOn1 = k);
        this.DrawRow(Loc.T("keybinds.act.ho2"), "Hammer2", kb.HammerOn2, k => kb.HammerOn2 = k);
        this.DrawRow(Loc.T("keybinds.act.palm_mute"), "PalmMute", kb.PalmMute, k => kb.PalmMute = k);
        this.DrawRow(Loc.T("keybinds.act.mode_toggle"), "ModeToggle", kb.ModeToggle, k => kb.ModeToggle = k);
        this.DrawRow(Loc.T("keybinds.act.arm_toggle"), "ArmToggle", kb.ArmToggle, k => kb.ArmToggle = k, allowClear: false);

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
        var isCapturing = string.Equals(this.capturingBindId, bindId, StringComparison.Ordinal);
        if (isCapturing)
        {
            PolyWidgets.KeycapCentered(Loc.T("keybinds.press_key"), PolyTheme.Warning, minWidth: 86f);
        }
        else
        {
            var shortName = HudWindow.FormatVirtualKeyShort(currentKey);
            System.Numerics.Vector4? borderCol = currentKey == VirtualKey.NO_KEY
                ? null
                : PolyTheme.Accent with { W = 0.72f };
            PolyWidgets.KeycapCentered(shortName, borderCol, minWidth: 38f);
            if (currentKey != VirtualKey.NO_KEY && ImGui.IsItemHovered())
                ImGui.SetTooltip(currentKey.ToString());
        }

        ImGui.TableNextColumn();
        var rebindBtnLabel = isCapturing
            ? $"{Loc.T("keybinds.btn.cancel")}##Kb_{bindId}"
            : $"{Loc.T("keybinds.btn.rebind")}##Kb_{bindId}";
        var cellAvailW = ImGui.GetContentRegionAvail().X;
        var btnGap = PolyTheme.Px(6f);
        var btnW = allowClear
            ? MathF.Max(PolyTheme.Px(52f), (cellAvailW - btnGap) * 0.5f)
            : MathF.Max(PolyTheme.Px(80f), cellAvailW);

        if (ImGui.Button(rebindBtnLabel, new System.Numerics.Vector2(btnW, 0f)))
        {
            if (isCapturing)
            {
                this.CancelCapture();
            }
            else
            {
                this.capturingBindId = bindId;
                this.capturingLabel = actionName;
                this.capturingSetter = setter;
                this.SnapshotPressedKeys();
            }
        }

        if (allowClear)
        {
            ImGui.SameLine(0f, btnGap);
            ImGui.BeginDisabled(currentKey == VirtualKey.NO_KEY);
            if (ImGui.Button($"{Loc.T("keybinds.btn.clear")}##KbClear_{bindId}", new System.Numerics.Vector2(btnW, 0f)))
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
