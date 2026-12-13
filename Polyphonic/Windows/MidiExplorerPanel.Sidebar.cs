using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace Polyphonic.Windows;

internal sealed partial class MidiExplorerPanel
{
    private void DrawSidebar()
    {
        var sidebarW = this.configuration.MidiSidebarWidth;
        if (ImGui.BeginChild("MidiExplorerSidebar", new Vector2(sidebarW, 0f), true))
        {
            ImGui.TextColored(UiPalette.Muted, "Library");
            this.DrawSidebarModeItem(ExplorerViewMode.Folder, FontAwesomeIcon.FolderOpen, "Folder");
            this.DrawSidebarModeItem(ExplorerViewMode.Favorites, FontAwesomeIcon.Star, $"Favorites ({this.configuration.FavoriteMidiFiles.Count})");
            this.DrawSidebarModeItem(ExplorerViewMode.Recent, FontAwesomeIcon.Clock, $"Recent ({this.configuration.RecentMidiFiles.Count})");

            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();

            ImGui.TextColored(UiPalette.Muted, "Quick Places");
            var defaultDir = this.configuration.DefaultMidiDirectory;
            var hasHome = !string.IsNullOrWhiteSpace(defaultDir) && Directory.Exists(defaultDir);
            var homeLabel = hasHome ? GetFolderLabel(defaultDir) : "(Set Home)";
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
                ImGui.SetTooltip(hasHome ? $"Home: {defaultDir}" : "Use the Bookmark or Browse button above to set a Default MIDI Folder.");

            ImGui.Spacing();
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(UiPalette.Muted, "Pinned");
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
                ImGui.SetTooltip(canPin ? "Pin current folder" : "Current folder is already pinned or invalid");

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
                    ImGui.SetTooltip(exists ? pinPath : $"{pinPath} (not found)");

                if (ImGui.BeginPopupContextItem("MidiPinnedCtx"))
                {
                    if (ImGui.MenuItem("Open Folder", string.Empty, false, exists))
                        pendingPinNav = pinPath;
                    if (ImGui.MenuItem("Set as Home (Default)", string.Empty, false, exists))
                        pendingPinHome = pinPath;
                    if (ImGui.MenuItem("Open in Windows Explorer", string.Empty, false, exists))
                        OpenFolderInWindowsExplorer(pinPath);
                    ImGui.Separator();
                    if (ImGui.MenuItem("Unpin"))
                        pendingPinRemove = pinPath;
                    ImGui.EndPopup();
                }

                ImGui.PopID();
            }

            if (pendingPinNav != null)
            {
                this.viewMode = ExplorerViewMode.Folder;
                if (!this.browser.NavigateTo(pendingPinNav))
                    this.setStatusCallback($"Pinned folder not found: {pendingPinNav}", true);
            }
            if (pendingPinHome != null)
            {
                this.SetDefaultMidiDirectory(pendingPinHome, navigateToIt: false);
                this.setStatusCallback($"Default MIDI folder saved: {pendingPinHome}", false);
            }
            if (pendingPinRemove != null)
            {
                this.configuration.TogglePinnedMidiFolder(pendingPinRemove);
                this.configuration.Save();
            }
        }
        ImGui.EndChild();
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
