using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Polyphonic.Core;

namespace Polyphonic.Windows;

internal sealed partial class MidiExplorerPanel
{
    private void DrawSidebar()
    {
        var sidebarW = this.configuration.MidiSidebarWidth;
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, PolyTheme.Px(10f, 10f));
        ImGui.PushStyleColor(ImGuiCol.ChildBg, PolyTheme.Sidebar);
        if (ImGui.BeginChild("MidiExplorerSidebar", new Vector2(sidebarW, 0f), true, ImGuiWindowFlags.AlwaysUseWindowPadding))
        {
            ImGui.TextColored(UiPalette.Muted, Loc.T("explorer.sidebar.library"));
            this.DrawSidebarModeItem(ExplorerViewMode.Folder, FontAwesomeIcon.FolderOpen, Loc.T("explorer.sidebar.folder"));
            this.DrawSidebarModeItem(ExplorerViewMode.Favorites, FontAwesomeIcon.Star, Loc.Tf("explorer.sidebar.favorites", this.configuration.FavoriteMidiFiles.Count));
            this.DrawSidebarModeItem(ExplorerViewMode.Recent, FontAwesomeIcon.Clock, Loc.Tf("explorer.sidebar.recent", this.configuration.RecentMidiFiles.Count));

            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();

            ImGui.TextColored(UiPalette.Muted, Loc.T("explorer.sidebar.quick_places"));
            var defaultDir = this.configuration.DefaultMidiDirectory;
            var hasHome = !string.IsNullOrWhiteSpace(defaultDir) && Directory.Exists(defaultDir);
            var homeLabel = hasHome ? GetFolderLabel(defaultDir) : Loc.T("explorer.sidebar.set_home_placeholder");
            ImGui.BeginDisabled(!hasHome);
            this.DrawIconLabel(FontAwesomeIcon.Home, hasHome ? UiPalette.PinnedActive : UiPalette.Muted);
            ImGui.SameLine(0f, 6f);
            if (ImGui.Selectable($"{homeLabel}##MidiSideHome", false))
            {
                this.viewMode = ExplorerViewMode.Folder;
                this.browser.NavigateTo(defaultDir);
            }
            ImGui.EndDisabled();
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip(hasHome
                    ? Loc.Tf("explorer.sidebar.home_tip", defaultDir)
                    : Loc.T("explorer.sidebar.home_unset_tip"));

            ImGui.Spacing();
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(UiPalette.Muted, Loc.T("explorer.sidebar.pinned"));
            ImGui.SameLine();
            var canPin = this.browser.HasValidDirectory && !this.configuration.IsPinnedMidiFolder(this.browser.CurrentDirectory);
            ImGui.BeginDisabled(!canPin);
            if (ImGui.SmallButton("+##MidiSidePinAdd"))
            {
                this.configuration.TogglePinnedMidiFolder(this.browser.CurrentDirectory);
                this.configuration.Save();
            }
            ImGui.EndDisabled();
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip(canPin ? Loc.T("explorer.sidebar.pin_add_tip") : Loc.T("explorer.sidebar.pin_disabled_tip"));

            string? pendingPinNav = null;
            string? pendingPinRemove = null;
            string? pendingPinHome = null;

            var pinned = this.configuration.PinnedMidiFolders;
            for (var i = 0; i < pinned.Count; i++)
            {
                var pinPath = pinned[i];
                var exists = Directory.Exists(pinPath);
                var isCur = this.viewMode == ExplorerViewMode.Folder &&
                            string.Equals(pinPath, this.browser.CurrentDirectory, StringComparison.OrdinalIgnoreCase);

                ImGui.PushID(i);
                this.DrawIconLabel(FontAwesomeIcon.Folder, exists ? UiPalette.FolderIcon : UiPalette.Error);
                ImGui.SameLine(0f, 6f);
                if (ImGui.Selectable($"{GetFolderLabel(pinPath)}##MidiPinItem", isCur))
                    pendingPinNav = pinPath;

                if (ImGui.IsItemHovered())
                    ImGui.SetTooltip(exists ? pinPath : Loc.Tf("explorer.sidebar.not_found_item", pinPath));

                if (ImGui.BeginPopupContextItem("MidiPinnedCtx"))
                {
                    if (ImGui.MenuItem(Loc.T("explorer.ctx.open_folder"), string.Empty, false, exists))
                        pendingPinNav = pinPath;
                    if (ImGui.MenuItem(Loc.T("explorer.ctx.set_home"), string.Empty, false, exists))
                        pendingPinHome = pinPath;
                    if (ImGui.MenuItem(Loc.T("explorer.ctx.open_ext"), string.Empty, false, exists))
                        OpenFolderInWindowsExplorer(pinPath);
                    ImGui.Separator();
                    if (ImGui.MenuItem(Loc.T("explorer.ctx.unpin_folder")))
                        pendingPinRemove = pinPath;
                    ImGui.EndPopup();
                }

                ImGui.PopID();
            }

            if (pendingPinNav != null)
            {
                this.viewMode = ExplorerViewMode.Folder;
                if (!this.browser.NavigateTo(pendingPinNav))
                    this.setStatusCallback(Loc.Tf("explorer.sidebar.pin_not_found", pendingPinNav), true);
            }
            if (pendingPinHome != null)
            {
                this.SetDefaultMidiDirectory(pendingPinHome, navigateToIt: false);
                this.setStatusCallback(Loc.Tf("explorer.status.home_saved", pendingPinHome), false);
            }
            if (pendingPinRemove != null)
            {
                this.configuration.TogglePinnedMidiFolder(pendingPinRemove);
                this.configuration.Save();
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();
        ImGui.PopStyleVar();
    }

    private void DrawSidebarModeItem(ExplorerViewMode mode, FontAwesomeIcon icon, string label)
    {
        var isActive = this.viewMode == mode;
        var iconColor = mode == ExplorerViewMode.Favorites
            ? UiPalette.FavoriteStar
            : (isActive ? UiPalette.PinnedActive : UiPalette.Muted);

        this.DrawIconLabel(icon, iconColor);
        ImGui.SameLine(0f, 6f);
        if (ImGui.Selectable($"{label}##MidiSideMode_{(int)mode}", isActive))
            this.viewMode = mode;
    }
}
