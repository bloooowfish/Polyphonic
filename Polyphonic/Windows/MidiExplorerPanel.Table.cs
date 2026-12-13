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
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, PolyTheme.Px(6f, 6f));
        if (ImGui.BeginChild("MidiExplorerContent", Vector2.Zero, true, ImGuiWindowFlags.AlwaysUseWindowPadding))
        {
            if (this.viewMode == ExplorerViewMode.Folder && !this.browser.HasValidDirectory)
            {
                ImGui.AlignTextToFramePadding();
                ImGui.TextColored(UiPalette.Warn, Loc.T("explorer.empty.invalid_dir"));
                ImGui.SameLine();
                if (ImGui.Button($"{Loc.T("explorer.empty.choose_home")}##MidiPickEmpty"))
                    this.OpenSelectDefaultMidiFolderDialog();
                ImGui.EndChild();
                ImGui.PopStyleVar();
                return;
            }

            var entries = this.GetSortedFilteredEntries();
            if (entries.Count == 0)
            {
                var emptyText = this.viewMode switch
                {
                    ExplorerViewMode.Favorites => string.IsNullOrWhiteSpace(this.searchQuery)
                        ? Loc.T("explorer.empty.favorites")
                        : Loc.T("explorer.empty.favorites_search"),
                    ExplorerViewMode.Recent => string.IsNullOrWhiteSpace(this.searchQuery)
                        ? Loc.T("explorer.empty.recent")
                        : Loc.T("explorer.empty.recent_search"),
                    _ => Loc.T("explorer.empty.folder"),
                };
                ImGui.TextColored(UiPalette.Muted, emptyText);
                ImGui.EndChild();
                ImGui.PopStyleVar();
                return;
            }

            this.DrawEntriesTable(entries, loadedSong);
        }
        ImGui.EndChild();
        ImGui.PopStyleVar();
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
        var favColWidth = iconBtnSize.X + PolyTheme.Px(12f);
        var actionColWidth = (iconBtnSize.X * 2f) + PolyTheme.Px(14f);

        var nameHeader = $"{Loc.T("explorer.col.name")}###MExpName";
        var modHeader = $"{Loc.T("explorer.col.modified")}###MExpMod";
        var sizeHeader = $"{Loc.T("explorer.col.size")}###MExpSize";
        var actionHeader = $"{Loc.T("explorer.col.action")}###MExpAct";

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("###MExpFav", ImGuiTableColumnFlags.WidthFixed | ImGuiTableColumnFlags.NoSort | ImGuiTableColumnFlags.NoResize, favColWidth);
        ImGui.TableSetupColumn(nameHeader, ImGuiTableColumnFlags.WidthStretch | ImGuiTableColumnFlags.DefaultSort, 0f, (uint)MidiSortColumn.Name);
        ImGui.TableSetupColumn(modHeader, ImGuiTableColumnFlags.WidthFixed, PolyTheme.Px(114f), (uint)MidiSortColumn.Modified);
        ImGui.TableSetupColumn(sizeHeader, ImGuiTableColumnFlags.WidthFixed, PolyTheme.Px(68f), (uint)MidiSortColumn.Size);
        ImGui.TableSetupColumn(actionHeader, ImGuiTableColumnFlags.WidthFixed | ImGuiTableColumnFlags.NoSort | ImGuiTableColumnFlags.NoResize, actionColWidth);

        ImGui.TableNextRow(ImGuiTableRowFlags.Headers);
        ImGui.TableSetColumnIndex(0);
        ImGui.TableHeader("##MExpFavHdr");
        var hdrMin = ImGui.GetItemRectMin();
        var hdrMax = ImGui.GetItemRectMax();
        var starStr = FontAwesomeIcon.Star.ToIconString();
        ImGui.PushFont(UiBuilder.IconFont);
        var starSize = ImGui.CalcTextSize(starStr);
        ImGui.GetWindowDrawList().AddText(
            new Vector2((hdrMin.X + hdrMax.X - starSize.X) * 0.5f, (hdrMin.Y + hdrMax.Y - starSize.Y) * 0.5f),
            PolyTheme.U32(UiPalette.FavoriteStar with { W = 0.85f }),
            starStr);
        ImGui.PopFont();
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(Loc.T("explorer.col.fav"));

        ImGui.TableSetColumnIndex(1);
        ImGui.TableHeader(nameHeader);
        ImGui.TableSetColumnIndex(2);
        ImGui.TableHeader(modHeader);
        ImGui.TableSetColumnIndex(3);
        ImGui.TableHeader(sizeHeader);
        ImGui.TableSetColumnIndex(4);
        ImGui.TableHeader(actionHeader);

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
            var pinStr = FontAwesomeIcon.Thumbtack.ToIconString();
            ImGui.PushFont(UiBuilder.IconFont);
            var pinSize = ImGui.CalcTextSize(pinStr);
            ImGui.PopFont();
            var colW = ImGui.GetContentRegionAvail().X;
            if (colW > pinSize.X)
                ImGui.SetCursorPosX(ImGui.GetCursorPosX() + ((colW - pinSize.X) * 0.5f));
            ImGui.AlignTextToFramePadding();
            this.DrawIconLabel(FontAwesomeIcon.Thumbtack, UiPalette.PinnedActive);
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(Loc.T("explorer.tip.pinned_folder"));
        }

        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        this.DrawIconLabel(FontAwesomeIcon.Folder, UiPalette.FolderIcon);
        ImGui.SameLine(0f, 6f);
        ImGui.AlignTextToFramePadding();
        if (ImGui.Selectable($"{entry.DisplayName}##RowSel", false, ImGuiSelectableFlags.AllowDoubleClick))
        {
            if (ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
                actions.NavigateDir = entry.FullPath;
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(entry.FullPath);

        DrawDirectoryContextMenu(entry.FullPath, dirPinned, ref actions);

        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(UiPalette.Muted, MidiLibraryBrowser.FormatModifiedTime(entry.LastWriteTimeUtc));

        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(UiPalette.Muted, "-");

        ImGui.TableNextColumn();
        CenterNextItemHorizontally(iconBtnSize.X);
        if (ImGuiComponents.IconButton("OpenDirBtn", FontAwesomeIcon.FolderOpen, iconBtnSize))
            actions.NavigateDir = entry.FullPath;
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(Loc.T("explorer.tip.open_folder"));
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
        CenterNextItemHorizontally(iconBtnSize.X);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, 0f);
        ImGui.PushStyleColor(ImGuiCol.Button, Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(1f, 1f, 1f, 0.12f));
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(1f, 1f, 1f, 0.22f));
        ImGui.PushStyleColor(ImGuiCol.Text, isFavorite ? UiPalette.FavoriteStar : UiPalette.Muted);
        if (ImGuiComponents.IconButton("FavStarBtn", FontAwesomeIcon.Star, iconBtnSize))
            actions.ToggleFavorite = entry.FullPath;
        ImGui.PopStyleColor(4);
        ImGui.PopStyleVar();
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(isFavorite ? Loc.T("explorer.tip.fav_remove") : Loc.T("explorer.tip.fav_add"));

        ImGui.TableNextColumn();
        var fileIcon = isLoaded && playingNow
            ? FontAwesomeIcon.Play
            : (isLoaded ? FontAwesomeIcon.Music : FontAwesomeIcon.FileAudio);
        var fileIconColor = isMissing
            ? UiPalette.Error
            : (isLoaded ? UiPalette.Ok : UiPalette.MidiFileIcon);

        ImGui.AlignTextToFramePadding();
        this.DrawIconLabel(fileIcon, fileIconColor);
        ImGui.SameLine(0f, 6f);

        if (isLoaded)
            ImGui.PushStyleColor(ImGuiCol.Text, UiPalette.Ok);
        else if (isMissing)
            ImGui.PushStyleColor(ImGuiCol.Text, UiPalette.Error);

        var rowLabel = string.IsNullOrEmpty(entry.RelativeFolder)
            ? $"{entry.DisplayName}##RowSel"
            : $"{entry.DisplayName}  [{entry.RelativeFolder}]##RowSel";

        ImGui.AlignTextToFramePadding();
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
            ImGui.SetTooltip(isMissing ? Loc.Tf("explorer.tip.file_missing", entry.FullPath) : entry.FullPath);

        this.DrawFileContextMenu(entry.FullPath, isMissing, isFavorite, ref actions);

        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(UiPalette.Muted, MidiLibraryBrowser.FormatModifiedTime(entry.LastWriteTimeUtc));

        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(isMissing ? UiPalette.Error : UiPalette.Muted, MidiLibraryBrowser.FormatFileSize(entry.FileSizeBytes));

        ImGui.TableNextColumn();
        CenterNextItemHorizontally((iconBtnSize.X * 2f) + 3f);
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
            ImGui.SetTooltip(showPauseIcon ? Loc.T("explorer.tip.pause_now") : Loc.T("explorer.tip.play_now"));

        ImGui.SameLine(0f, 3f);
        if (ImGuiComponents.IconButton("LoadRowBtn", FontAwesomeIcon.SlidersH, iconBtnSize))
        {
            actions.LoadFile = entry.FullPath;
            actions.AutoPlay = false;
        }
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(Loc.T("explorer.tip.load_mixer"));
        ImGui.EndDisabled();
    }

    private static void CenterNextItemHorizontally(float itemWidth)
    {
        var avail = ImGui.GetContentRegionAvail().X;
        if (avail > itemWidth)
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + ((avail - itemWidth) * 0.5f));
    }

    private static void DrawDirectoryContextMenu(string dirPath, bool dirPinned, ref PendingRowActions actions)
    {
        if (!ImGui.BeginPopupContextItem("RowCtx"))
            return;

        if (ImGui.MenuItem(Loc.T("explorer.ctx.open_folder")))
            actions.NavigateDir = dirPath;
        if (ImGui.MenuItem(dirPinned ? Loc.T("explorer.ctx.unpin_folder") : Loc.T("explorer.ctx.pin_folder")))
            actions.PinFolder = dirPath;
        if (ImGui.MenuItem(Loc.T("explorer.ctx.set_home")))
            actions.SetHomeFolder = dirPath;
        if (ImGui.MenuItem(Loc.T("explorer.ctx.open_ext")))
            actions.OpenFolderExt = dirPath;

        ImGui.EndPopup();
    }

    private void DrawFileContextMenu(string filePath, bool isMissing, bool isFavorite, ref PendingRowActions actions)
    {
        if (!ImGui.BeginPopupContextItem("RowCtx"))
            return;

        if (ImGui.MenuItem(Loc.T("explorer.ctx.play_now"), string.Empty, false, !isMissing))
        {
            actions.LoadFile = filePath;
            actions.AutoPlay = true;
        }
        if (ImGui.MenuItem(Loc.T("explorer.ctx.load_mixer"), string.Empty, false, !isMissing))
        {
            actions.LoadFile = filePath;
            actions.AutoPlay = false;
        }
        ImGui.Separator();
        if (ImGui.MenuItem(isFavorite ? Loc.T("explorer.tip.fav_remove") : Loc.T("explorer.tip.fav_add")))
            actions.ToggleFavorite = filePath;
        if (this.viewMode == ExplorerViewMode.Recent && ImGui.MenuItem(Loc.T("explorer.ctx.remove_recent")))
            actions.RemoveRecent = filePath;

        var parentDir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(parentDir) && Directory.Exists(parentDir))
        {
            ImGui.Separator();
            if (ImGui.MenuItem(Loc.T("explorer.ctx.open_containing")))
                actions.NavigateDir = parentDir;
            if (!isMissing && ImGui.MenuItem(Loc.T("explorer.ctx.reveal_ext")))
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
            this.setStatusCallback(Loc.Tf("explorer.status.home_saved", actions.SetHomeFolder), false);
        }

        if (actions.RevealFile != null)
            RevealFileInWindowsExplorer(actions.RevealFile);

        if (actions.OpenFolderExt != null)
            OpenFolderInWindowsExplorer(actions.OpenFolderExt);
    }
}
