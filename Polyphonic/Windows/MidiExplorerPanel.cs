using System.Diagnostics;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiFileDialog;
using Polyphonic.Core;

namespace Polyphonic.Windows;

internal sealed partial class MidiExplorerPanel : IDisposable
{
    private enum ExplorerViewMode
    {
        Folder = 0,
        Favorites = 1,
        Recent = 2,
    }

    private readonly Configuration configuration;
    private readonly FileDialogManager fileDialogManager;
    private readonly Action<string, bool> loadMidiCallback;
    private readonly Action<string, bool> setStatusCallback;
    private readonly Func<string?> getLoadedFilePath;
    private readonly Func<bool> isSequencerPlaying;
    private readonly Action pauseSequencerCallback;
    private readonly MidiLibraryBrowser browser = new();

    private ExplorerViewMode viewMode = ExplorerViewMode.Folder;
    private string searchQuery = string.Empty;
    private MidiSortColumn sortColumn = MidiSortColumn.Name;
    private bool sortDescending;
    private string? selectedFilePath;

    private bool initialized;
    private IReadOnlyList<string> availableDrives = [];

    private bool isEditingPath;
    private string pathEditBuffer = string.Empty;
    private bool focusPathInputNextFrame;

    private IReadOnlyList<MidiBrowserEntry> cachedEntries = [];
    private int cachedBrowserVersion = -1;
    private int virtualListVersion;
    private int cachedVirtualVersion = -1;
    private ExplorerViewMode cachedViewMode = (ExplorerViewMode)(-1);
    private string cachedSearchQuery = string.Empty;
    private MidiSortColumn cachedSortColumn = (MidiSortColumn)(-1);
    private bool cachedSortDescending;

    public MidiExplorerPanel(
        Configuration configuration,
        FileDialogManager fileDialogManager,
        Action<string, bool> loadMidiCallback,
        Action<string, bool> setStatusCallback,
        Func<string?> getLoadedFilePath,
        Func<bool> isSequencerPlaying,
        Action pauseSequencerCallback)
    {
        this.configuration = configuration;
        this.fileDialogManager = fileDialogManager;
        this.loadMidiCallback = loadMidiCallback;
        this.setStatusCallback = setStatusCallback;
        this.getLoadedFilePath = getLoadedFilePath;
        this.isSequencerPlaying = isSequencerPlaying;
        this.pauseSequencerCallback = pauseSequencerCallback;
    }

    public string CurrentDirectory => this.browser.CurrentDirectory;
    public bool HasValidDirectory => this.browser.HasValidDirectory;

    public void Dispose()
        => this.browser.Dispose();

    public void Draw(MidiSong? loadedSong)
    {
        this.EnsureInitialized();

        if (!ImGui.CollapsingHeader($"{Loc.T("explorer.header")}###MidiExplorerHeader", ImGuiTreeNodeFlags.DefaultOpen))
            return;

        this.DrawNavigationBar();
        this.DrawSearchAndStatusBar();

        var explorerHeight = this.configuration.MidiExplorerHeight;
        if (ImGui.BeginChild("MidiExplorerSplitHost", new Vector2(0f, explorerHeight), false, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
        {
            this.DrawSidebar();
            ImGui.SameLine(0f, 4f);
            this.DrawContentPane(loadedSong);
        }
        ImGui.EndChild();

        this.DrawHeightSplitter();
    }

    public void OpenSelectDefaultMidiFolderDialog()
    {
        var startPath = this.browser.HasValidDirectory
            ? this.browser.CurrentDirectory
            : (!string.IsNullOrWhiteSpace(this.configuration.DefaultMidiDirectory) && Directory.Exists(this.configuration.DefaultMidiDirectory)
                ? this.configuration.DefaultMidiDirectory
                : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));

        this.fileDialogManager.OpenFolderDialog(
            Loc.T("explorer.dialog.pick_home"),
            (ok, path) =>
            {
                if (!ok || string.IsNullOrWhiteSpace(path))
                    return;

                this.SetDefaultMidiDirectory(path, navigateToIt: true);
                this.viewMode = ExplorerViewMode.Folder;
                this.setStatusCallback(Loc.Tf("explorer.status.home_saved", path), false);
            },
            startPath,
            isModal: true);
    }

    private void EnsureInitialized()
    {
        if (this.initialized)
            return;

        this.initialized = true;
        this.availableDrives = MidiLibraryBrowser.GetAvailableDrives();

        var initialDir = this.configuration.DefaultMidiDirectory;
        if (string.IsNullOrWhiteSpace(initialDir) || !Directory.Exists(initialDir))
        {
            var lastDir = !string.IsNullOrWhiteSpace(this.configuration.LastMidiFilePath)
                ? Path.GetDirectoryName(this.configuration.LastMidiFilePath)
                : null;
            initialDir = !string.IsNullOrWhiteSpace(lastDir) && Directory.Exists(lastDir)
                ? lastDir
                : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        }

        this.browser.NavigateTo(initialDir);
        this.selectedFilePath = this.configuration.LastMidiFilePath;
    }

    private IReadOnlyList<MidiBrowserEntry> GetSortedFilteredEntries()
    {
        var browserVer = this.browser.SnapshotVersion;
        if (this.cachedBrowserVersion == browserVer &&
            this.cachedVirtualVersion == this.virtualListVersion &&
            this.cachedViewMode == this.viewMode &&
            string.Equals(this.cachedSearchQuery, this.searchQuery, StringComparison.Ordinal) &&
            this.cachedSortColumn == this.sortColumn &&
            this.cachedSortDescending == this.sortDescending)
        {
            return this.cachedEntries;
        }

        IReadOnlyList<MidiBrowserEntry> source = this.viewMode switch
        {
            ExplorerViewMode.Favorites => MidiLibraryBrowser.BuildVirtualFileEntries(this.configuration.FavoriteMidiFiles),
            ExplorerViewMode.Recent => MidiLibraryBrowser.BuildVirtualFileEntries(this.configuration.RecentMidiFiles),
            _ => this.browser.Entries,
        };

        this.cachedEntries = MidiLibraryBrowser.FilterAndSort(source, this.searchQuery, this.sortColumn, this.sortDescending);
        this.cachedBrowserVersion = browserVer;
        this.cachedVirtualVersion = this.virtualListVersion;
        this.cachedViewMode = this.viewMode;
        this.cachedSearchQuery = this.searchQuery;
        this.cachedSortColumn = this.sortColumn;
        this.cachedSortDescending = this.sortDescending;
        return this.cachedEntries;
    }

    private void SetDefaultMidiDirectory(string path, bool navigateToIt)
    {
        var trimmed = (path ?? string.Empty).Trim();
        this.configuration.DefaultMidiDirectory = trimmed;
        this.configuration.Save();

        if (navigateToIt && !string.IsNullOrEmpty(trimmed) && Directory.Exists(trimmed))
            this.browser.NavigateTo(trimmed);
    }

    private void DrawIconLabel(FontAwesomeIcon icon, Vector4 color)
    {
        ImGui.PushFont(UiBuilder.IconFont);
        ImGui.TextColored(color, icon.ToIconString());
        ImGui.PopFont();
    }

    private static string GetFolderLabel(string path)
    {
        var trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var name = Path.GetFileName(trimmed);
        return string.IsNullOrEmpty(name) ? path : name;
    }

    private static void OpenFolderInWindowsExplorer(string folderPath)
    {
        try
        {
            if (Directory.Exists(folderPath))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = folderPath,
                    UseShellExecute = true,
                });
            }
        }
        catch (Exception ex)
        {
            PluginServices.Log?.Warning(ex, "Failed opening folder {Folder}", folderPath);
        }
    }

    private static void RevealFileInWindowsExplorer(string filePath)
    {
        try
        {
            if (File.Exists(filePath))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"/select,\"{filePath}\"",
                    UseShellExecute = true,
                });
            }
        }
        catch (Exception ex)
        {
            PluginServices.Log?.Warning(ex, "Failed revealing file {File}", filePath);
        }
    }
}
