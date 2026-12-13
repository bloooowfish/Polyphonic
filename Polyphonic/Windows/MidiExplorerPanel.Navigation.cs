using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Polyphonic.Core;

namespace Polyphonic.Windows;

internal sealed partial class MidiExplorerPanel
{
    private void DrawNavigationBar()
    {
        var btnSize = new Vector2(ImGui.GetFrameHeight());

        ImGui.BeginDisabled(!this.browser.CanGoBack);
        if (ImGuiComponents.IconButton("MidiNavBack", FontAwesomeIcon.ArrowLeft, btnSize))
        {
            this.viewMode = ExplorerViewMode.Folder;
            this.isEditingPath = false;
            this.browser.GoBack();
        }
        ImGui.EndDisabled();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(Loc.T("explorer.nav.back"));

        ImGui.SameLine(0f, 3f);
        ImGui.BeginDisabled(!this.browser.CanGoForward);
        if (ImGuiComponents.IconButton("MidiNavFwd", FontAwesomeIcon.ArrowRight, btnSize))
        {
            this.viewMode = ExplorerViewMode.Folder;
            this.isEditingPath = false;
            this.browser.GoForward();
        }
        ImGui.EndDisabled();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(Loc.T("explorer.nav.forward"));

        ImGui.SameLine(0f, 3f);
        ImGui.BeginDisabled(!this.browser.CanNavigateUp);
        if (ImGuiComponents.IconButton("MidiNavUp", FontAwesomeIcon.ArrowUp, btnSize))
        {
            this.viewMode = ExplorerViewMode.Folder;
            this.isEditingPath = false;
            this.browser.NavigateUp();
        }
        ImGui.EndDisabled();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(Loc.T("explorer.nav.up"));

        var hasDefaultDir = !string.IsNullOrWhiteSpace(this.configuration.DefaultMidiDirectory) &&
                            Directory.Exists(this.configuration.DefaultMidiDirectory);
        ImGui.SameLine(0f, 3f);
        ImGui.BeginDisabled(!hasDefaultDir);
        if (ImGuiComponents.IconButton("MidiNavHome", FontAwesomeIcon.Home, btnSize))
        {
            this.viewMode = ExplorerViewMode.Folder;
            this.isEditingPath = false;
            this.browser.NavigateTo(this.configuration.DefaultMidiDirectory);
        }
        ImGui.EndDisabled();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(hasDefaultDir
                ? Loc.Tf("explorer.nav.home_set", this.configuration.DefaultMidiDirectory)
                : Loc.T("explorer.nav.home_unset"));

        ImGui.SameLine(0f, 3f);
        if (ImGuiComponents.IconButton("MidiNavRefresh", FontAwesomeIcon.Sync, btnSize))
        {
            this.availableDrives = MidiLibraryBrowser.GetAvailableDrives();
            if (this.viewMode == ExplorerViewMode.Folder)
                this.browser.Refresh();
            else
                this.virtualListVersion++;
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(Loc.T("explorer.nav.refresh"));

        if (this.availableDrives.Count > 0)
        {
            ImGui.SameLine(0f, 6f);
            var currentRoot = this.browser.HasValidDirectory
                ? (Path.GetPathRoot(this.browser.CurrentDirectory) ?? string.Empty)
                : string.Empty;
            var driveLabel = string.IsNullOrEmpty(currentRoot) ? Loc.T("explorer.nav.drive") : currentRoot.TrimEnd('\\');
            ImGui.SetNextItemWidth(PolyTheme.Px(54f));
            if (ImGui.BeginCombo("##MidiDriveCombo", driveLabel, ImGuiComboFlags.NoArrowButton))
            {
                for (var d = 0; d < this.availableDrives.Count; d++)
                {
                    var drive = this.availableDrives[d];
                    var isCur = string.Equals(drive, currentRoot, StringComparison.OrdinalIgnoreCase);
                    if (ImGui.Selectable(drive, isCur))
                    {
                        this.viewMode = ExplorerViewMode.Folder;
                        this.isEditingPath = false;
                        this.browser.NavigateTo(drive, includeSubfolders: false);
                    }
                }
                ImGui.EndCombo();
            }
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(Loc.T("explorer.nav.switch_drive"));
        }

        // Right-side folder actions: 4 square buttons + spacing.
        var rightReserve = (btnSize.X * 4f) + 18f;
        ImGui.SameLine(0f, 6f);
        var pathAreaWidth = MathF.Max(PolyTheme.Px(120f), ImGui.GetContentRegionAvail().X - rightReserve);
        this.DrawBreadcrumbOrPathEditor(pathAreaWidth, btnSize);

        ImGui.SameLine(0f, 6f);
        if (ImGuiComponents.IconButton("MidiBrowseFolder", FontAwesomeIcon.FolderOpen, btnSize))
            this.OpenSelectDefaultMidiFolderDialog();
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(Loc.T("explorer.nav.browse_home"));

        var isPinned = this.browser.HasValidDirectory && this.configuration.IsPinnedMidiFolder(this.browser.CurrentDirectory);
        ImGui.SameLine(0f, 3f);
        ImGui.BeginDisabled(!this.browser.HasValidDirectory);
        if (isPinned)
            ImGui.PushStyleColor(ImGuiCol.Text, UiPalette.PinnedActive);
        if (ImGuiComponents.IconButton("MidiPinFolder", FontAwesomeIcon.Thumbtack, btnSize))
        {
            var pinnedNow = this.configuration.TogglePinnedMidiFolder(this.browser.CurrentDirectory);
            this.configuration.Save();
            this.setStatusCallback(
                pinnedNow
                    ? Loc.Tf("explorer.status.pinned", this.browser.CurrentDirectory)
                    : Loc.Tf("explorer.status.unpinned", this.browser.CurrentDirectory),
                false);
        }
        if (isPinned)
            ImGui.PopStyleColor();
        ImGui.EndDisabled();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(isPinned ? Loc.T("explorer.nav.unpin") : Loc.T("explorer.nav.pin"));

        var isAlreadyHome = this.browser.HasValidDirectory &&
                            string.Equals(this.browser.CurrentDirectory, this.configuration.DefaultMidiDirectory, StringComparison.OrdinalIgnoreCase);
        ImGui.SameLine(0f, 3f);
        ImGui.BeginDisabled(!this.browser.HasValidDirectory || isAlreadyHome);
        if (ImGuiComponents.IconButton("MidiSetHome", FontAwesomeIcon.Bookmark, btnSize))
        {
            this.SetDefaultMidiDirectory(this.browser.CurrentDirectory, navigateToIt: false);
            this.setStatusCallback(Loc.Tf("explorer.status.home_saved", this.browser.CurrentDirectory), false);
        }
        ImGui.EndDisabled();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(isAlreadyHome ? Loc.T("explorer.nav.already_home") : Loc.T("explorer.nav.set_home"));

        ImGui.SameLine(0f, 3f);
        ImGui.BeginDisabled(!this.browser.HasValidDirectory);
        if (ImGuiComponents.IconButton("MidiOpenExt", FontAwesomeIcon.ExternalLinkAlt, btnSize))
            OpenFolderInWindowsExplorer(this.browser.CurrentDirectory);
        ImGui.EndDisabled();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(Loc.T("explorer.nav.open_ext"));
    }

    private void DrawBreadcrumbOrPathEditor(float width, Vector2 btnSize)
    {
        if (this.isEditingPath)
        {
            var inputW = MathF.Max(80f, width - (btnSize.X * 2f) - 8f);
            ImGui.SetNextItemWidth(inputW);
            if (this.focusPathInputNextFrame)
            {
                ImGui.SetKeyboardFocusHere();
                this.focusPathInputNextFrame = false;
            }

            var commit = ImGui.InputTextWithHint(
                "##MidiPathDirectInput",
                Loc.T("explorer.nav.path_hint"),
                ref this.pathEditBuffer,
                320,
                ImGuiInputTextFlags.EnterReturnsTrue | ImGuiInputTextFlags.AutoSelectAll);

            var cancelled = ImGui.IsItemActive() && ImGui.IsKeyPressed(ImGuiKey.Escape);

            ImGui.SameLine(0f, 3f);
            if (ImGuiComponents.IconButton("MidiPathCommit", FontAwesomeIcon.Check, btnSize) || commit)
                this.CommitPathEditor();

            ImGui.SameLine(0f, 3f);
            if (ImGuiComponents.IconButton("MidiPathCancel", FontAwesomeIcon.Times, btnSize) || cancelled)
                this.isEditingPath = false;

            return;
        }

        var editBtnReserve = btnSize.X + 4f;
        var barW = MathF.Max(90f, width - editBtnReserve);
        var padY = MathF.Max(1f, (btnSize.X - ImGui.GetTextLineHeight()) * 0.5f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(6f, padY));
        ImGui.PushStyleColor(ImGuiCol.ChildBg, PolyTheme.Surface);
        if (ImGui.BeginChild(
                "MidiBreadcrumbStrip",
                new Vector2(barW, btnSize.X),
                true,
                ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.AlwaysUseWindowPadding))
        {
            var segments = MidiLibraryBrowser.BuildBreadcrumbs(this.browser.CurrentDirectory);
            if (segments.Count == 0)
            {
                ImGui.TextColored(UiPalette.Muted, Loc.T("explorer.nav.no_folder"));
            }
            else
            {
                var collapseMiddle = segments.Count > 5;
                var startTail = collapseMiddle ? segments.Count - 3 : 1;

                this.DrawBreadcrumbButton(segments[0], 0);

                if (collapseMiddle)
                {
                    this.DrawBreadcrumbChevron();
                    ImGui.SmallButton("...##MidiBcDots");
                    if (ImGui.IsItemHovered())
                        ImGui.SetTooltip(this.browser.CurrentDirectory);
                }

                for (var i = startTail; i < segments.Count; i++)
                {
                    this.DrawBreadcrumbChevron();
                    this.DrawBreadcrumbButton(segments[i], i);
                }
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();
        ImGui.PopStyleVar();
        if (ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
            this.EnterPathEditMode();

        ImGui.SameLine(0f, 3f);
        if (ImGuiComponents.IconButton("MidiPathEdit", FontAwesomeIcon.Edit, btnSize))
            this.EnterPathEditMode();
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(Loc.T("explorer.nav.path_edit_tip"));
    }

    private void DrawBreadcrumbButton(BreadcrumbSegment segment, int index)
    {
        var isCurrent = string.Equals(segment.FullPath, this.browser.CurrentDirectory, StringComparison.OrdinalIgnoreCase);

        if (isCurrent)
            ImGui.PushStyleColor(ImGuiCol.Text, UiPalette.PinnedActive);

        if (ImGui.SmallButton($"{segment.Label}##MidiBc_{index}"))
        {
            this.viewMode = ExplorerViewMode.Folder;
            this.browser.NavigateTo(segment.FullPath);
        }

        if (isCurrent)
            ImGui.PopStyleColor();

        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(segment.FullPath);
    }

    private void DrawBreadcrumbChevron()
    {
        ImGui.SameLine(0f, 3f);
        ImGui.PushFont(UiBuilder.IconFont);
        ImGui.TextColored(UiPalette.Muted, FontAwesomeIcon.ChevronRight.ToIconString());
        ImGui.PopFont();
        ImGui.SameLine(0f, 3f);
    }

    private void EnterPathEditMode()
    {
        this.isEditingPath = true;
        this.pathEditBuffer = this.browser.CurrentDirectory;
        this.focusPathInputNextFrame = true;
    }

    private void CommitPathEditor()
    {
        var target = (this.pathEditBuffer ?? string.Empty).Trim();
        this.isEditingPath = false;
        if (string.IsNullOrEmpty(target))
            return;

        this.viewMode = ExplorerViewMode.Folder;
        if (!this.browser.NavigateTo(target))
            this.setStatusCallback(Loc.Tf("explorer.status.folder_not_found", target), true);
        else
            this.setStatusCallback(string.Empty, false);
    }

    private void DrawSearchAndStatusBar()
    {
        ImGui.AlignTextToFramePadding();
        ImGui.PushFont(UiBuilder.IconFont);
        ImGui.TextColored(UiPalette.Muted, FontAwesomeIcon.Search.ToIconString());
        ImGui.PopFont();

        ImGui.SameLine(0f, 5f);
        var availW = ImGui.GetContentRegionAvail().X;
        var searchW = MathF.Min(PolyTheme.Px(220f), MathF.Max(PolyTheme.Px(120f), availW * 0.42f));
        ImGui.SetNextItemWidth(searchW);
        ImGui.InputTextWithHint("##MidiExplorerSearch", Loc.T("explorer.search.hint"), ref this.searchQuery, 128);

        if (!string.IsNullOrEmpty(this.searchQuery))
        {
            ImGui.SameLine(0f, 3f);
            if (ImGui.SmallButton("X##MidiSearchClear"))
                this.searchQuery = string.Empty;
        }

        ImGui.SameLine(0f, 10f);
        ImGui.BeginDisabled(this.viewMode != ExplorerViewMode.Folder);
        var includeSub = this.browser.IncludeSubfolders;
        if (ImGui.Checkbox($"{Loc.T("explorer.subfolders")}##MidiSubfolders", ref includeSub))
            this.browser.SetIncludeSubfolders(includeSub);
        ImGui.EndDisabled();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(Loc.T("explorer.subfolders_tip"));

        var entries = this.GetSortedFilteredEntries();
        ImGui.SameLine(0f, 12f);
        if (this.viewMode == ExplorerViewMode.Folder && this.browser.IsScanning)
        {
            ImGui.TextColored(UiPalette.Warn, Loc.T("explorer.scanning"));
        }
        else
        {
            string statusText;
            if (this.viewMode == ExplorerViewMode.Folder)
            {
                var baseCount = Loc.Tf("explorer.count.folder", this.browser.DirectoryCount, this.browser.MidiFileCount);
                var filterNote = !string.IsNullOrWhiteSpace(this.searchQuery)
                    ? Loc.Tf("explorer.count.matched", entries.Count)
                    : string.Empty;
                var truncNote = this.browser.WasTruncated ? Loc.T("explorer.count.limit") : string.Empty;
                statusText = baseCount + filterNote + truncNote;
            }
            else if (this.viewMode == ExplorerViewMode.Favorites)
            {
                statusText = Loc.Tf("explorer.count.favorites", entries.Count);
            }
            else
            {
                statusText = Loc.Tf("explorer.count.recent", entries.Count);
            }

            ImGui.TextColored(UiPalette.Muted, statusText);
        }

        if (this.viewMode == ExplorerViewMode.Folder && !string.IsNullOrWhiteSpace(this.browser.LastError))
            ImGui.TextColored(UiPalette.Error, this.browser.LastError);
    }

    private void DrawHeightSplitter()
    {
        var cursor = ImGui.GetCursorScreenPos();
        var availW = ImGui.GetContentRegionAvail().X;
        ImGui.InvisibleButton("##MidiExplorerHeightSplitter", new Vector2(MathF.Max(40f, availW), 7f));

        var hovered = ImGui.IsItemHovered();
        var active = ImGui.IsItemActive();
        if (hovered || active)
            ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeNs);

        if (active)
        {
            var deltaY = ImGui.GetIO().MouseDelta.Y;
            if (MathF.Abs(deltaY) > 0.01f)
                this.configuration.MidiExplorerHeight = Math.Clamp(this.configuration.MidiExplorerHeight + deltaY, 130f, 620f);
        }

        if (ImGui.IsItemDeactivated())
            this.configuration.Save();

        var drawList = ImGui.GetWindowDrawList();
        var lineY = cursor.Y + 3f;
        var lineColor = active
            ? ImGui.GetColorU32(UiPalette.PinnedActive)
            : (hovered ? ImGui.GetColorU32(UiPalette.Muted) : ImGui.GetColorU32(new Vector4(0.35f, 0.38f, 0.45f, 0.55f)));
        drawList.AddLine(new Vector2(cursor.X, lineY), new Vector2(cursor.X + MathF.Max(40f, availW), lineY), lineColor, hovered || active ? 2f : 1f);
    }
}
