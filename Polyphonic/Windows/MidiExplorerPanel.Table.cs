using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Polyphonic.Core;

namespace Polyphonic.Windows;

internal sealed partial class MidiExplorerPanel
{
    private struct PendingRowActions
    {
        public string? SelectFile;
        public string? NavigateDir;
        public string? LoadFile;
        public bool AutoPlay;
        public bool TogglePause;
        public string? ToggleFavorite;
        public string? RemoveRecent;
        public string? PinFolder;
        public string? SetHomeFolder;
        public string? RevealFile;
        public string? OpenFolderExt;
    }

    private void DrawContentPane(MidiSong? loadedSong)
    {
        if (ImGui.BeginChild("MidiExplorerContent", Vector2.Zero, true))
        {
            if (this.viewMode == ExplorerViewMode.Folder && !this.browser.HasValidDirectory)
            {
                ImGui.TextColored(UiPalette.Warn, "Set or browse to a valid MIDI folder above.");
                ImGui.SameLine();
                if (ImGui.SmallButton("Choose Default MIDI Folder...##MidiPickEmpty"))
                    this.OpenSelectDefaultMidiFolderDialog();
                ImGui.EndChild();
                return;
            }

            var entries = this.GetSortedFilteredEntries();
            if (entries.Count == 0)
            {
                var emptyText = this.viewMode switch
                {
                    ExplorerViewMode.Favorites => string.IsNullOrWhiteSpace(this.searchQuery)
                        ? "No favorite MIDI files yet. Click the star next to any MIDI file to save it here."
                        : "No favorites match your search.",
                    ExplorerViewMode.Recent => string.IsNullOrWhiteSpace(this.searchQuery)
                        ? "No recently played MIDI files yet."
                        : "No recent MIDI files match your search.",
                    _ => "No folders or .mid / .midi files match here.",
                };
                ImGui.TextColored(UiPalette.Muted, emptyText);
                ImGui.EndChild();
                return;
            }

            this.DrawEntriesTable(entries, loadedSong);
        }
        ImGui.EndChild();
    }

    private void DrawEntriesTable(IReadOnlyList<MidiBrowserEntry> entries, MidiSong? loadedSong)
    {
        const ImGuiTableFlags tableFlags =
            ImGuiTableFlags.BordersInnerH |
            ImGuiTableFlags.RowBg |
            ImGuiTableFlags.Resizable |
            ImGuiTableFlags.Sortable |
            ImGuiTableFlags.ScrollY |
            ImGuiTableFlags.SizingStretchProp;

        if (!ImGui.BeginTable("MidiExplorerTable", 5, tableFlags))
            return;

        var iconBtnSize = new Vector2(ImGui.GetFrameHeight());
        var favColWidth = iconBtnSize.X + 8f;
        var actionColWidth = (iconBtnSize.X * 2f) + 12f;

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("Fav", ImGuiTableColumnFlags.WidthFixed | ImGuiTableColumnFlags.NoSort | ImGuiTableColumnFlags.NoResize, favColWidth);
        ImGui.TableSetupColumn("Name", ImGuiTableColumnFlags.WidthStretch | ImGuiTableColumnFlags.DefaultSort, 0f, (uint)MidiSortColumn.Name);
        ImGui.TableSetupColumn("Modified", ImGuiTableColumnFlags.WidthFixed, 114f, (uint)MidiSortColumn.Modified);
        ImGui.TableSetupColumn("Size", ImGuiTableColumnFlags.WidthFixed, 68f, (uint)MidiSortColumn.Size);
        ImGui.TableSetupColumn("Action", ImGuiTableColumnFlags.WidthFixed | ImGuiTableColumnFlags.NoSort | ImGuiTableColumnFlags.NoResize, actionColWidth);
        ImGui.TableHeadersRow();

        entries = this.ApplyTableSortSpecs(entries);

        var loadedPath = loadedSong != null ? this.getLoadedFilePath() : null;
        var playingNow = loadedSong != null && this.isSequencerPlaying();
        var actions = new PendingRowActions();

        ImGuiListClipper clipper = new();
        clipper.Begin(entries.Count);
        try
        {
            while (clipper.Step())
            {
                for (var i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
                {
                    var entry = entries[i];
                    ImGui.TableNextRow();
                    ImGui.PushID(i);

                    if (entry.IsDirectory)
                        this.DrawDirectoryRow(entry, iconBtnSize, ref actions);
                    else
                        this.DrawMidiFileRow(entry, loadedPath, playingNow, iconBtnSize, ref actions);

                    ImGui.PopID();
                }
            }
        }
        finally
        {
            clipper.End();
        }

        ImGui.EndTable();

        this.ApplyPendingRowActions(in actions);
    }

    private unsafe IReadOnlyList<MidiBrowserEntry> ApplyTableSortSpecs(IReadOnlyList<MidiBrowserEntry> entries)
    {
        var sortSpecs = ImGui.TableGetSortSpecs();
        if (!sortSpecs.IsNull && sortSpecs.SpecsDirty && sortSpecs.SpecsCount > 0)
        {
            var spec = sortSpecs.Specs;
            var nextCol = (MidiSortColumn)spec.ColumnUserID;
            var nextDesc = spec.SortDirection == ImGuiSortDirection.Descending;
            if (this.sortColumn != nextCol || this.sortDescending != nextDesc)
            {
                this.sortColumn = nextCol;
                this.sortDescending = nextDesc;
                entries = this.GetSortedFilteredEntries();
            }

            sortSpecs.SpecsDirty = false;
        }

        return entries;
    }

    private void DrawDirectoryRow(MidiBrowserEntry entry, Vector2 iconBtnSize, ref PendingRowActions actions)
    {
        ImGui.TableNextColumn();
        var dirPinned = this.configuration.IsPinnedMidiFolder(entry.FullPath);
        if (dirPinned)
        {
            this.DrawIconLabel(FontAwesomeIcon.Thumbtack, UiPalette.PinnedActive);
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("Pinned folder");
        }

        ImGui.TableNextColumn();
        this.DrawIconLabel(FontAwesomeIcon.Folder, UiPalette.FolderIcon);
        ImGui.SameLine(0f, 6f);
        if (ImGui.Selectable($"{entry.DisplayName}##RowSel", false, ImGuiSelectableFlags.AllowDoubleClick))
        {
            if (ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
                actions.NavigateDir = entry.FullPath;
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(entry.FullPath);

        DrawDirectoryContextMenu(entry.FullPath, dirPinned, ref actions);

        ImGui.TableNextColumn();
        ImGui.TextColored(UiPalette.Muted, MidiLibraryBrowser.FormatModifiedTime(entry.LastWriteTimeUtc));

        ImGui.TableNextColumn();
        ImGui.TextColored(UiPalette.Muted, "-");

        ImGui.TableNextColumn();
        if (ImGuiComponents.IconButton("OpenDirBtn", FontAwesomeIcon.FolderOpen, iconBtnSize))
            actions.NavigateDir = entry.FullPath;
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Open folder");
    }

    private void DrawMidiFileRow(
        MidiBrowserEntry entry,
        string? loadedPath,
        bool playingNow,
        Vector2 iconBtnSize,
        ref PendingRowActions actions)
    {
        var isMissing = entry.FileSizeBytes < 0;
        var isFavorite = this.configuration.IsFavoriteMidi(entry.FullPath);
        var isLoaded = !string.IsNullOrEmpty(loadedPath) &&
                       string.Equals(entry.FullPath, loadedPath, StringComparison.OrdinalIgnoreCase);
        var isSelected = string.Equals(entry.FullPath, this.selectedFilePath, StringComparison.OrdinalIgnoreCase);

        ImGui.TableNextColumn();
        ImGui.PushStyleColor(ImGuiCol.Button, Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(1f, 1f, 1f, 0.12f));
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(1f, 1f, 1f, 0.22f));
        ImGui.PushStyleColor(ImGuiCol.Text, isFavorite ? UiPalette.FavoriteStar : UiPalette.Muted);
        if (ImGuiComponents.IconButton("FavStarBtn", FontAwesomeIcon.Star, iconBtnSize))
            actions.ToggleFavorite = entry.FullPath;
        ImGui.PopStyleColor(4);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(isFavorite ? "Remove from Favorites" : "Add to Favorites");

        ImGui.TableNextColumn();
        var fileIcon = isLoaded && playingNow
            ? FontAwesomeIcon.Play
            : (isLoaded ? FontAwesomeIcon.Music : FontAwesomeIcon.FileAudio);
        var fileIconColor = isMissing
            ? UiPalette.Error
            : (isLoaded ? UiPalette.Ok : UiPalette.MidiFileIcon);

        this.DrawIconLabel(fileIcon, fileIconColor);
        ImGui.SameLine(0f, 6f);

        if (isLoaded)
            ImGui.PushStyleColor(ImGuiCol.Text, UiPalette.Ok);
        else if (isMissing)
            ImGui.PushStyleColor(ImGuiCol.Text, UiPalette.Error);

        var rowLabel = string.IsNullOrEmpty(entry.RelativeFolder)
            ? $"{entry.DisplayName}##RowSel"
            : $"{entry.DisplayName}  [{entry.RelativeFolder}]##RowSel";

        if (ImGui.Selectable(rowLabel, isSelected || isLoaded, ImGuiSelectableFlags.AllowDoubleClick))
        {
            actions.SelectFile = entry.FullPath;
            if (!isMissing && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
            {
                actions.LoadFile = entry.FullPath;
                actions.AutoPlay = true;
            }
        }

        if (isLoaded || isMissing)
            ImGui.PopStyleColor();

        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(isMissing ? $"{entry.FullPath}\n(File not found)" : entry.FullPath);

        this.DrawFileContextMenu(entry.FullPath, isMissing, isFavorite, ref actions);

        ImGui.TableNextColumn();
        ImGui.TextColored(UiPalette.Muted, MidiLibraryBrowser.FormatModifiedTime(entry.LastWriteTimeUtc));

        ImGui.TableNextColumn();
        ImGui.TextColored(isMissing ? UiPalette.Error : UiPalette.Muted, MidiLibraryBrowser.FormatFileSize(entry.FileSizeBytes));

        ImGui.TableNextColumn();
        ImGui.BeginDisabled(isMissing);
        var showPauseIcon = isLoaded && playingNow;
        if (ImGuiComponents.IconButton("PlayRowBtn", showPauseIcon ? FontAwesomeIcon.Pause : FontAwesomeIcon.Play, iconBtnSize))
        {
            if (showPauseIcon)
            {
                actions.TogglePause = true;
            }
            else
            {
                actions.LoadFile = entry.FullPath;
                actions.AutoPlay = true;
            }
        }
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(showPauseIcon ? "Pause" : "Load & Play");

        ImGui.SameLine(0f, 3f);
        if (ImGuiComponents.IconButton("LoadRowBtn", FontAwesomeIcon.SlidersH, iconBtnSize))
        {
            actions.LoadFile = entry.FullPath;
            actions.AutoPlay = false;
        }
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip("Load into Mixer (without playing)");
        ImGui.EndDisabled();
    }

    private static void DrawDirectoryContextMenu(string dirPath, bool dirPinned, ref PendingRowActions actions)
    {
        if (!ImGui.BeginPopupContextItem("RowCtx"))
            return;

        if (ImGui.MenuItem("Open Folder"))
            actions.NavigateDir = dirPath;
        if (ImGui.MenuItem(dirPinned ? "Unpin Folder" : "Pin Folder"))
            actions.PinFolder = dirPath;
        if (ImGui.MenuItem("Set as Home (Default Folder)"))
            actions.SetHomeFolder = dirPath;
        if (ImGui.MenuItem("Open in Windows Explorer"))
            actions.OpenFolderExt = dirPath;

        ImGui.EndPopup();
    }

    private void DrawFileContextMenu(string filePath, bool isMissing, bool isFavorite, ref PendingRowActions actions)
    {
        if (!ImGui.BeginPopupContextItem("RowCtx"))
            return;

        if (ImGui.MenuItem("Play Now", string.Empty, false, !isMissing))
        {
            actions.LoadFile = filePath;
            actions.AutoPlay = true;
        }
        if (ImGui.MenuItem("Load into Mixer", string.Empty, false, !isMissing))
        {
            actions.LoadFile = filePath;
            actions.AutoPlay = false;
        }
        ImGui.Separator();
        if (ImGui.MenuItem(isFavorite ? "Remove from Favorites" : "Add to Favorites"))
            actions.ToggleFavorite = filePath;
        if (this.viewMode == ExplorerViewMode.Recent && ImGui.MenuItem("Remove from Recent"))
            actions.RemoveRecent = filePath;

        var parentDir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(parentDir) && Directory.Exists(parentDir))
        {
            ImGui.Separator();
            if (ImGui.MenuItem("Open Containing Folder"))
                actions.NavigateDir = parentDir;
            if (!isMissing && ImGui.MenuItem("Reveal in Windows Explorer"))
                actions.RevealFile = filePath;
        }

        ImGui.EndPopup();
    }

    private void ApplyPendingRowActions(in PendingRowActions actions)
    {
        if (actions.SelectFile != null)
            this.selectedFilePath = actions.SelectFile;

        if (actions.TogglePause)
            this.pauseSequencerCallback();

        if (actions.LoadFile != null)
        {
            this.selectedFilePath = actions.LoadFile;
            this.loadMidiCallback(actions.LoadFile, actions.AutoPlay);
            this.virtualListVersion++;
        }

        if (actions.NavigateDir != null)
        {
            this.viewMode = ExplorerViewMode.Folder;
            this.isEditingPath = false;
            this.browser.NavigateTo(actions.NavigateDir, includeSubfolders: false);
        }

        if (actions.ToggleFavorite != null)
        {
            this.configuration.ToggleFavoriteMidi(actions.ToggleFavorite);
            this.configuration.Save();
            this.virtualListVersion++;
        }

        if (actions.RemoveRecent != null)
        {
            this.configuration.RemoveRecentMidi(actions.RemoveRecent);
            this.configuration.Save();
            this.virtualListVersion++;
        }

        if (actions.PinFolder != null)
        {
            this.configuration.TogglePinnedMidiFolder(actions.PinFolder);
            this.configuration.Save();
        }

        if (actions.SetHomeFolder != null)
        {
            this.SetDefaultMidiDirectory(actions.SetHomeFolder, navigateToIt: false);
            this.setStatusCallback($"Default MIDI folder saved: {actions.SetHomeFolder}", false);
        }

        if (actions.RevealFile != null)
            RevealFileInWindowsExplorer(actions.RevealFile);

        if (actions.OpenFolderExt != null)
            OpenFolderInWindowsExplorer(actions.OpenFolderExt);
    }
}
