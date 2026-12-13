using System.Globalization;

namespace Polyphonic.Core;

public enum MidiSortColumn
{
    Name = 0,
    Modified = 1,
    Size = 2,
}

public readonly record struct BreadcrumbSegment(string Label, string FullPath);

public sealed record MidiBrowserEntry(
    string DisplayName,
    string FullPath,
    bool IsDirectory,
    long FileSizeBytes,
    DateTime LastWriteTimeUtc = default,
    string RelativeFolder = "");

/// <summary>
/// Pure C# directory and MIDI library scanner supporting non-recursive folder browsing,
/// navigation history (Back/Forward), async cancellable recursive subfolder listing,
/// multi-token filtering, column sorting, and breadcrumb path splitting.
/// </summary>
public sealed class MidiLibraryBrowser : IDisposable
{
    public const int MaxRecursiveEntries = 4000;
    public const int MaxRecursiveVisitedFiles = 50000;
    public const int MaxRecursiveDepth = 8;
    public const int MaxHistoryEntries = 64;

    private readonly object scanLock = new();
    private readonly List<string> history = [];
    private int historyIndex = -1;
    private volatile IReadOnlyList<MidiBrowserEntry> entries = [];
    private int snapshotVersion;
    private CancellationTokenSource? scanCts;
    private Task? activeScanTask;
    private bool disposed;

    public string CurrentDirectory { get; private set; } = string.Empty;
    public bool IncludeSubfolders { get; private set; }
    public int SnapshotVersion => Volatile.Read(ref this.snapshotVersion);

    public bool HasValidDirectory =>
        !string.IsNullOrWhiteSpace(this.CurrentDirectory) &&
        Directory.Exists(this.CurrentDirectory);

    public bool CanNavigateUp =>
        this.HasValidDirectory &&
        Directory.GetParent(this.CurrentDirectory) != null;

    public bool CanGoBack => this.historyIndex > 0;
    public bool CanGoForward => this.historyIndex >= 0 && this.historyIndex < this.history.Count - 1;

    public int DirectoryCount { get; private set; }
    public int MidiFileCount { get; private set; }
    public bool IsScanning { get; private set; }
    public bool WasTruncated { get; private set; }
    public string? LastError { get; private set; }
    public IReadOnlyList<MidiBrowserEntry> Entries => this.entries;

    public bool NavigateTo(string? directoryPath, bool? includeSubfolders = null)
        => this.NavigateInternal(directoryPath, includeSubfolders, recordHistory: true);

    public bool GoBack()
    {
        if (this.disposed || !this.CanGoBack)
            return false;

        this.historyIndex--;
        this.IncludeSubfolders = false;
        return this.NavigateInternal(this.history[this.historyIndex], includeSubfolders: null, recordHistory: false);
    }

    public bool GoForward()
    {
        if (this.disposed || !this.CanGoForward)
            return false;

        this.historyIndex++;
        this.IncludeSubfolders = false;
        return this.NavigateInternal(this.history[this.historyIndex], includeSubfolders: null, recordHistory: false);
    }

    public bool NavigateUp()
    {
        if (!this.HasValidDirectory)
            return false;

        var parent = Directory.GetParent(this.CurrentDirectory);
        if (parent == null)
            return false;

        // Avoid accidentally launching a full-drive recursive scan when climbing toward the root.
        this.IncludeSubfolders = false;
        return this.NavigateTo(parent.FullName);
    }

    public void SetIncludeSubfolders(bool include)
    {
        if (this.IncludeSubfolders == include)
            return;

        this.IncludeSubfolders = include;
        this.Refresh();
    }

    public void Refresh()
    {
        if (this.disposed)
            return;

        this.CancelActiveScan();
        this.WasTruncated = false;
        this.LastError = null;

        if (!this.HasValidDirectory)
        {
            this.SetEntriesSnapshot([]);
            this.DirectoryCount = 0;
            this.MidiFileCount = 0;
            return;
        }

        if (!this.IncludeSubfolders)
        {
            this.RunTopLevelScan(this.CurrentDirectory);
            return;
        }

        var targetDir = this.CurrentDirectory;
        CancellationTokenSource cts;
        lock (this.scanLock)
        {
            cts = new CancellationTokenSource();
            this.scanCts = cts;
            this.IsScanning = true;
            this.DirectoryCount = 0;
            this.activeScanTask = Task.Run(() => this.RunRecursiveScan(targetDir, cts), cts.Token);
        }
    }

    public bool WaitForScan(int timeoutMs = 5000)
    {
        Task? task;
        lock (this.scanLock)
            task = this.activeScanTask;

        if (task == null)
            return true;

        try
        {
            return task.Wait(timeoutMs);
        }
        catch (AggregateException)
        {
            return true;
        }
    }

    public IReadOnlyList<MidiBrowserEntry> GetFilteredEntries(string? searchQuery)
    {
        var snapshot = this.entries;
        var tokens = SplitSearchTokens(searchQuery);
        if (tokens.Length == 0)
            return snapshot;

        var result = new List<MidiBrowserEntry>();
        for (var i = 0; i < snapshot.Count; i++)
        {
            var entry = snapshot[i];
            if (MatchesAllTokens(entry, tokens))
                result.Add(entry);
        }

        return result;
    }

    public static IReadOnlyList<MidiBrowserEntry> FilterAndSort(
        IReadOnlyList<MidiBrowserEntry> source,
        string? searchQuery,
        MidiSortColumn sortColumn,
        bool descending)
    {
        var tokens = SplitSearchTokens(searchQuery);
        var dirs = new List<MidiBrowserEntry>();
        var files = new List<MidiBrowserEntry>();

        for (var i = 0; i < source.Count; i++)
        {
            var entry = source[i];
            if (tokens.Length > 0 && !MatchesAllTokens(entry, tokens))
                continue;

            if (entry.IsDirectory)
                dirs.Add(entry);
            else
                files.Add(entry);
        }

        var dirComparer = new EntryComparer(sortColumn, descending);
        var fileComparer = new EntryComparer(sortColumn, descending);
        dirs.Sort(dirComparer);
        files.Sort(fileComparer);

        if (dirs.Count == 0)
            return files;

        if (files.Count == 0)
            return dirs;

        var combined = new List<MidiBrowserEntry>(dirs.Count + files.Count);
        combined.AddRange(dirs);
        combined.AddRange(files);
        return combined;
    }

    public static IReadOnlyList<BreadcrumbSegment> BuildBreadcrumbs(string? directoryPath)
    {
        var trimmed = (directoryPath ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed))
            return [];

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(trimmed);
        }
        catch (Exception)
        {
            return [new BreadcrumbSegment(trimmed, trimmed)];
        }

        var root = Path.GetPathRoot(fullPath);
        if (string.IsNullOrEmpty(root))
            return [new BreadcrumbSegment(fullPath, fullPath)];

        var segments = new List<BreadcrumbSegment>();
        var rootLabel = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (string.IsNullOrEmpty(rootLabel))
            rootLabel = root;

        segments.Add(new BreadcrumbSegment(rootLabel, root));

        var remainder = fullPath.Length > root.Length
            ? fullPath[root.Length..]
            : string.Empty;

        if (string.IsNullOrEmpty(remainder))
            return segments;

        var parts = remainder.Split(
            [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
            StringSplitOptions.RemoveEmptyEntries);

        var accum = root;
        for (var i = 0; i < parts.Length; i++)
        {
            accum = Path.Combine(accum, parts[i]);
            segments.Add(new BreadcrumbSegment(parts[i], accum));
        }

        return segments;
    }

    public static IReadOnlyList<MidiBrowserEntry> BuildVirtualFileEntries(IEnumerable<string> fullPaths)
    {
        var result = new List<MidiBrowserEntry>();
        foreach (var rawPath in fullPaths)
        {
            var path = (rawPath ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(path))
                continue;

            var parentDir = Path.GetDirectoryName(path) ?? string.Empty;
            try
            {
                var info = new FileInfo(path);
                if (info.Exists)
                {
                    result.Add(new MidiBrowserEntry(
                        info.Name,
                        info.FullName,
                        IsDirectory: false,
                        info.Length,
                        info.LastWriteTimeUtc,
                        parentDir));
                    continue;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                // Fall through to missing entry representation.
            }

            var fileName = Path.GetFileName(path);
            result.Add(new MidiBrowserEntry(
                string.IsNullOrEmpty(fileName) ? path : fileName,
                path,
                IsDirectory: false,
                FileSizeBytes: -1,
                LastWriteTimeUtc: default,
                RelativeFolder: parentDir));
        }

        return result;
    }

    public static IReadOnlyList<string> GetAvailableDrives()
    {
        var drives = new List<string>();
        try
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                try
                {
                    if (drive.IsReady)
                        drives.Add(drive.Name);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Skip unavailable drives.
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Ignore drive enumeration failures.
        }

        return drives;
    }

    public static string FormatFileSize(long bytes)
    {
        if (bytes < 0)
            return "Missing";

        if (bytes < 1024)
            return $"{bytes} B";

        if (bytes < 1024 * 1024)
            return $"{bytes / 1024.0:F1} KB";

        return $"{bytes / (1024.0 * 1024.0):F2} MB";
    }

    public static string FormatModifiedTime(DateTime utcTime)
    {
        if (utcTime == default)
            return "-";

        return utcTime.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
    }

    public void Dispose()
    {
        if (this.disposed)
            return;

        this.disposed = true;
        this.CancelActiveScan();
    }

    private bool NavigateInternal(string? directoryPath, bool? includeSubfolders, bool recordHistory)
    {
        if (this.disposed)
            return false;

        if (includeSubfolders.HasValue)
            this.IncludeSubfolders = includeSubfolders.Value;

        var trimmed = (directoryPath ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed) || !Directory.Exists(trimmed))
        {
            this.CancelActiveScan();
            this.CurrentDirectory = trimmed;
            this.SetEntriesSnapshot([]);
            this.DirectoryCount = 0;
            this.MidiFileCount = 0;
            this.WasTruncated = false;
            this.LastError = string.IsNullOrEmpty(trimmed) ? null : "Folder does not exist.";
            return false;
        }

        var fullPath = Path.GetFullPath(trimmed);
        this.CurrentDirectory = fullPath;

        if (recordHistory)
            this.PushHistory(fullPath);

        this.Refresh();
        return true;
    }

    private void PushHistory(string fullPath)
    {
        if (this.historyIndex >= 0 &&
            this.historyIndex < this.history.Count &&
            string.Equals(this.history[this.historyIndex], fullPath, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (this.historyIndex < this.history.Count - 1)
            this.history.RemoveRange(this.historyIndex + 1, this.history.Count - this.historyIndex - 1);

        this.history.Add(fullPath);
        if (this.history.Count > MaxHistoryEntries)
        {
            var overflow = this.history.Count - MaxHistoryEntries;
            this.history.RemoveRange(0, overflow);
        }

        this.historyIndex = this.history.Count - 1;
    }

    private void SetEntriesSnapshot(IReadOnlyList<MidiBrowserEntry> nextEntries)
    {
        this.entries = nextEntries;
        Interlocked.Increment(ref this.snapshotVersion);
    }

    private void RunTopLevelScan(string targetDir)
    {
        try
        {
            var rootInfo = new DirectoryInfo(targetDir);
            var topOpts = new EnumerationOptions
            {
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.System | FileAttributes.ReparsePoint,
                RecurseSubdirectories = false,
            };

            var dirs = new List<MidiBrowserEntry>();
            foreach (var dir in rootInfo.EnumerateDirectories("*", topOpts))
            {
                dirs.Add(new MidiBrowserEntry(
                    dir.Name,
                    dir.FullName,
                    IsDirectory: true,
                    FileSizeBytes: 0,
                    LastWriteTimeUtc: dir.LastWriteTimeUtc,
                    RelativeFolder: string.Empty));
            }

            dirs.Sort(static (a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.DisplayName, b.DisplayName));

            var files = new List<MidiBrowserEntry>();
            foreach (var file in rootInfo.EnumerateFiles("*", topOpts))
            {
                if (!IsMidiExtension(file.Extension))
                    continue;

                files.Add(new MidiBrowserEntry(
                    file.Name,
                    file.FullName,
                    IsDirectory: false,
                    file.Length,
                    file.LastWriteTimeUtc,
                    RelativeFolder: string.Empty));
            }

            files.Sort(static (a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.DisplayName, b.DisplayName));

            var combined = new List<MidiBrowserEntry>(dirs.Count + files.Count);
            combined.AddRange(dirs);
            combined.AddRange(files);

            this.SetEntriesSnapshot(combined);
            this.DirectoryCount = dirs.Count;
            this.MidiFileCount = files.Count;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            this.SetEntriesSnapshot([]);
            this.DirectoryCount = 0;
            this.MidiFileCount = 0;
            this.LastError = ex.Message;
        }
    }

    private void RunRecursiveScan(string targetDir, CancellationTokenSource cts)
    {
        var token = cts.Token;
        var files = new List<MidiBrowserEntry>();
        var truncated = false;
        string? scanError = null;

        try
        {
            var stack = new Stack<(DirectoryInfo Dir, int Depth)>();
            stack.Push((new DirectoryInfo(targetDir), 0));

            var opts = new EnumerationOptions
            {
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.System | FileAttributes.ReparsePoint,
                RecurseSubdirectories = false,
            };

            var visitedFiles = 0;
            while (stack.Count > 0 && !token.IsCancellationRequested)
            {
                var (dirInfo, depth) = stack.Pop();

                try
                {
                    foreach (var file in dirInfo.EnumerateFiles("*", opts))
                    {
                        if (token.IsCancellationRequested)
                            break;

                        visitedFiles++;
                        if (visitedFiles > MaxRecursiveVisitedFiles)
                        {
                            truncated = true;
                            break;
                        }

                        if (!IsMidiExtension(file.Extension))
                            continue;

                        var relPath = Path.GetRelativePath(targetDir, file.FullName);
                        var relDir = Path.GetDirectoryName(relPath) ?? string.Empty;
                        if (string.Equals(relDir, ".", StringComparison.Ordinal))
                            relDir = string.Empty;

                        files.Add(new MidiBrowserEntry(
                            file.Name,
                            file.FullName,
                            IsDirectory: false,
                            file.Length,
                            file.LastWriteTimeUtc,
                            relDir));

                        if (files.Count >= MaxRecursiveEntries)
                        {
                            truncated = true;
                            break;
                        }
                    }

                    if (truncated || token.IsCancellationRequested || depth >= MaxRecursiveDepth)
                        continue;

                    foreach (var sub in dirInfo.EnumerateDirectories("*", opts))
                    {
                        if (token.IsCancellationRequested)
                            break;

                        stack.Push((sub, depth + 1));
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    scanError ??= ex.Message;
                }

                if (truncated)
                    break;
            }

            if (!token.IsCancellationRequested)
            {
                files.Sort(static (a, b) =>
                {
                    var nameCmp = StringComparer.OrdinalIgnoreCase.Compare(a.DisplayName, b.DisplayName);
                    return nameCmp != 0 ? nameCmp : StringComparer.OrdinalIgnoreCase.Compare(a.RelativeFolder, b.RelativeFolder);
                });
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            scanError = ex.Message;
        }

        lock (this.scanLock)
        {
            if (ReferenceEquals(this.scanCts, cts) && !token.IsCancellationRequested)
            {
                this.SetEntriesSnapshot(files);
                this.DirectoryCount = 0;
                this.MidiFileCount = files.Count;
                this.WasTruncated = truncated;
                this.LastError = scanError;
                this.IsScanning = false;
                this.scanCts = null;
                this.activeScanTask = null;
            }
        }

        cts.Dispose();
    }

    private void CancelActiveScan()
    {
        CancellationTokenSource? prev;
        lock (this.scanLock)
        {
            prev = this.scanCts;
            this.scanCts = null;
            this.IsScanning = false;
        }

        if (prev != null)
        {
            try
            {
                prev.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // Ignore if background completion already disposed the CTS.
            }
        }
    }

    private static string[] SplitSearchTokens(string? searchQuery)
    {
        if (string.IsNullOrWhiteSpace(searchQuery))
            return [];

        return searchQuery.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
    }

    private static bool MatchesAllTokens(MidiBrowserEntry entry, string[] tokens)
    {
        for (var i = 0; i < tokens.Length; i++)
        {
            var token = tokens[i];
            var inName = entry.DisplayName.Contains(token, StringComparison.OrdinalIgnoreCase);
            var inFolder = !string.IsNullOrEmpty(entry.RelativeFolder) &&
                           entry.RelativeFolder.Contains(token, StringComparison.OrdinalIgnoreCase);
            if (!inName && !inFolder)
                return false;
        }

        return true;
    }

    private static bool IsMidiExtension(string ext)
        => string.Equals(ext, ".mid", StringComparison.OrdinalIgnoreCase) ||
           string.Equals(ext, ".midi", StringComparison.OrdinalIgnoreCase);

    private sealed class EntryComparer(MidiSortColumn column, bool descending) : IComparer<MidiBrowserEntry>
    {
        public int Compare(MidiBrowserEntry? x, MidiBrowserEntry? y)
        {
            if (ReferenceEquals(x, y))
                return 0;
            if (x is null)
                return -1;
            if (y is null)
                return 1;

            var cmp = column switch
            {
                MidiSortColumn.Modified => x.LastWriteTimeUtc.CompareTo(y.LastWriteTimeUtc),
                MidiSortColumn.Size => x.FileSizeBytes.CompareTo(y.FileSizeBytes),
                _ => StringComparer.OrdinalIgnoreCase.Compare(x.DisplayName, y.DisplayName),
            };

            if (cmp != 0)
                return descending ? -cmp : cmp;

            var nameTie = StringComparer.OrdinalIgnoreCase.Compare(x.DisplayName, y.DisplayName);
            if (nameTie != 0)
                return nameTie;

            return StringComparer.OrdinalIgnoreCase.Compare(x.RelativeFolder, y.RelativeFolder);
        }
    }
}
