using Polyphonic.Core;
using Xunit;

namespace Polyphonic.Tests;

public sealed class MidiLibraryBrowserTests
{
    [Fact]
    public void MidiLibraryBrowser_ListsFoldersAndMidiFilesOnly_AndNavigatesUp()
    {
        var root = CreateTempRoot();
        try
        {
            var subB = Directory.CreateDirectory(Path.Combine(root, "SubB")).FullName;
            var subA = Directory.CreateDirectory(Path.Combine(root, "SubA")).FullName;
            File.WriteAllBytes(Path.Combine(root, "beta.MIDI"), [1, 2, 3]);
            File.WriteAllBytes(Path.Combine(root, "alpha.mid"), [1, 2, 3, 4]);
            File.WriteAllText(Path.Combine(root, "readme.txt"), "ignore");
            File.WriteAllBytes(Path.Combine(root, "sample.wav"), [0, 0]);
            File.WriteAllBytes(Path.Combine(subA, "nested.mid"), [1, 2]);

            var browser = new MidiLibraryBrowser();
            Assert.True(browser.NavigateTo(root));
            Assert.True(browser.HasValidDirectory);
            Assert.Equal(2, browser.DirectoryCount);
            Assert.Equal(2, browser.MidiFileCount);

            Assert.Collection(
                browser.Entries,
                e =>
                {
                    Assert.True(e.IsDirectory);
                    Assert.Equal("SubA", e.DisplayName);
                },
                e =>
                {
                    Assert.True(e.IsDirectory);
                    Assert.Equal("SubB", e.DisplayName);
                },
                e =>
                {
                    Assert.False(e.IsDirectory);
                    Assert.Equal("alpha.mid", e.DisplayName);
                    Assert.Equal(4, e.FileSizeBytes);
                },
                e =>
                {
                    Assert.False(e.IsDirectory);
                    Assert.Equal("beta.MIDI", e.DisplayName);
                    Assert.Equal(3, e.FileSizeBytes);
                });

            Assert.True(browser.NavigateTo(subA));
            Assert.Equal(0, browser.DirectoryCount);
            Assert.Equal(1, browser.MidiFileCount);
            Assert.Equal("nested.mid", browser.Entries[0].DisplayName);

            Assert.True(browser.NavigateUp());
            Assert.Equal(Path.GetFullPath(root), browser.CurrentDirectory);
            Assert.Equal(2, browser.MidiFileCount);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void MidiLibraryBrowser_IncludeSubfoldersAndSearchFilter_FindsNestedMidiFiles()
    {
        var root = CreateTempRoot();
        try
        {
            var animeDir = Directory.CreateDirectory(Path.Combine(root, "Anime")).FullName;
            var ffxivDir = Directory.CreateDirectory(Path.Combine(root, "FFXIV")).FullName;
            File.WriteAllBytes(Path.Combine(root, "root_song.mid"), [1, 2]);
            File.WriteAllBytes(Path.Combine(animeDir, "God_Knows.mid"), [1, 2, 3]);
            File.WriteAllBytes(Path.Combine(ffxivDir, "Dragonsong.midi"), [1, 2, 3, 4]);
            File.WriteAllText(Path.Combine(ffxivDir, "notes.txt"), "skip");

            var browser = new MidiLibraryBrowser();
            Assert.True(browser.NavigateTo(root));
            browser.SetIncludeSubfolders(true);
            Assert.True(browser.WaitForScan(3000));

            Assert.Equal(0, browser.DirectoryCount);
            Assert.Equal(3, browser.MidiFileCount);

            var filtered = browser.GetFilteredEntries("knows");
            Assert.Single(filtered);
            Assert.Contains("God_Knows.mid", filtered[0].DisplayName, StringComparison.OrdinalIgnoreCase);

            var all = browser.GetFilteredEntries("   ");
            Assert.Equal(3, all.Count);

            // Navigating up must reset IncludeSubfolders so climbing toward drive roots stays instant.
            Assert.True(browser.NavigateTo(animeDir, includeSubfolders: true));
            Assert.True(browser.WaitForScan(3000));
            Assert.True(browser.IncludeSubfolders);
            Assert.True(browser.NavigateUp());
            Assert.False(browser.IncludeSubfolders);
            Assert.Equal(2, browser.DirectoryCount);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void MidiLibraryBrowser_MissingDirectory_HandlesGracefullyWithoutThrowing()
    {
        var missing = Path.Combine(Path.GetTempPath(), $"Polyphonic_Missing_{Guid.NewGuid():N}");
        var browser = new MidiLibraryBrowser();

        Assert.False(browser.NavigateTo(missing));
        Assert.False(browser.HasValidDirectory);
        Assert.Empty(browser.Entries);
        Assert.False(string.IsNullOrWhiteSpace(browser.LastError));

        Assert.False(browser.NavigateUp());
    }

    [Fact]
    public void Configuration_Sanitize_TrimsDefaultMidiDirectory()
    {
        var cfg = new Configuration
        {
            DefaultMidiDirectory = "  D:\\Music\\MIDI  ",
        };
        cfg.Sanitize();
        Assert.Equal("D:\\Music\\MIDI", cfg.DefaultMidiDirectory);

        cfg.DefaultMidiDirectory = null!;
        cfg.Sanitize();
        Assert.Equal(string.Empty, cfg.DefaultMidiDirectory);
    }

    [Fact]
    public void MidiLibraryBrowser_HistoryBackAndForward_TracksAndTruncatesOnBranch()
    {
        var root = CreateTempRoot();
        try
        {
            var dirA = Directory.CreateDirectory(Path.Combine(root, "A")).FullName;
            var dirB = Directory.CreateDirectory(Path.Combine(root, "B")).FullName;
            var dirC = Directory.CreateDirectory(Path.Combine(root, "C")).FullName;

            var browser = new MidiLibraryBrowser();
            Assert.False(browser.CanGoBack);
            Assert.False(browser.CanGoForward);

            Assert.True(browser.NavigateTo(root));
            Assert.False(browser.CanGoBack);
            Assert.False(browser.CanGoForward);

            Assert.True(browser.NavigateTo(dirA));
            Assert.True(browser.NavigateTo(dirB));
            Assert.True(browser.CanGoBack);
            Assert.False(browser.CanGoForward);

            Assert.True(browser.GoBack());
            Assert.Equal(Path.GetFullPath(dirA), browser.CurrentDirectory);
            Assert.True(browser.CanGoBack);
            Assert.True(browser.CanGoForward);

            Assert.True(browser.GoForward());
            Assert.Equal(Path.GetFullPath(dirB), browser.CurrentDirectory);

            Assert.True(browser.GoBack());
            Assert.True(browser.NavigateTo(dirC));
            Assert.False(browser.CanGoForward);
            Assert.True(browser.GoBack());
            Assert.Equal(Path.GetFullPath(dirA), browser.CurrentDirectory);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void MidiLibraryBrowser_BuildBreadcrumbs_HandlesStandardAndRootPaths()
    {
        var rootSegs = MidiLibraryBrowser.BuildBreadcrumbs("C:\\");
        Assert.Single(rootSegs);
        Assert.Equal("C:", rootSegs[0].Label);
        Assert.Equal("C:\\", rootSegs[0].FullPath);

        var nestedSegs = MidiLibraryBrowser.BuildBreadcrumbs("D:\\Music\\FFXIV\\Rock");
        Assert.Equal(4, nestedSegs.Count);
        Assert.Equal("D:", nestedSegs[0].Label);
        Assert.Equal("D:\\", nestedSegs[0].FullPath);
        Assert.Equal("Music", nestedSegs[1].Label);
        Assert.Equal("D:\\Music", nestedSegs[1].FullPath);
        Assert.Equal("FFXIV", nestedSegs[2].Label);
        Assert.Equal("D:\\Music\\FFXIV", nestedSegs[2].FullPath);
        Assert.Equal("Rock", nestedSegs[3].Label);
        Assert.Equal("D:\\Music\\FFXIV\\Rock", nestedSegs[3].FullPath);

        Assert.Empty(MidiLibraryBrowser.BuildBreadcrumbs("   "));
    }

    [Fact]
    public void MidiLibraryBrowser_FilterAndSort_MultiTokenAndColumns_KeepsFoldersFirst()
    {
        var t1 = new DateTime(2025, 1, 10, 0, 0, 0, DateTimeKind.Utc);
        var t2 = new DateTime(2026, 2, 20, 0, 0, 0, DateTimeKind.Utc);
        var t3 = new DateTime(2024, 5, 5, 0, 0, 0, DateTimeKind.Utc);

        IReadOnlyList<MidiBrowserEntry> entries =
        [
            new("zeta.mid", "D:\\Midi\\Anime\\zeta.mid", false, 500, t1, "Anime"),
            new("alpha.mid", "D:\\Midi\\FFXIV\\alpha.mid", false, 2000, t2, "FFXIV"),
            new("beta_rock.mid", "D:\\Midi\\Anime\\beta_rock.mid", false, 1000, t3, "Anime"),
            new("DirZ", "D:\\Midi\\DirZ", true, 0, t1, string.Empty),
            new("DirA", "D:\\Midi\\DirA", true, 0, t2, string.Empty),
        ];

        // Size descending still keeps directories before files.
        var bySizeDesc = MidiLibraryBrowser.FilterAndSort(entries, null, MidiSortColumn.Size, descending: true);
        Assert.Equal(5, bySizeDesc.Count);
        Assert.True(bySizeDesc[0].IsDirectory);
        Assert.True(bySizeDesc[1].IsDirectory);
        Assert.Equal("alpha.mid", bySizeDesc[2].DisplayName);
        Assert.Equal("beta_rock.mid", bySizeDesc[3].DisplayName);
        Assert.Equal("zeta.mid", bySizeDesc[4].DisplayName);

        // Modified ascending orders directories and files independently.
        var byModAsc = MidiLibraryBrowser.FilterAndSort(entries, null, MidiSortColumn.Modified, descending: false);
        Assert.Equal("DirZ", byModAsc[0].DisplayName);
        Assert.Equal("DirA", byModAsc[1].DisplayName);
        Assert.Equal("beta_rock.mid", byModAsc[2].DisplayName);
        Assert.Equal("zeta.mid", byModAsc[3].DisplayName);
        Assert.Equal("alpha.mid", byModAsc[4].DisplayName);

        // Multi-token search matches across RelativeFolder + DisplayName.
        var multi = MidiLibraryBrowser.FilterAndSort(entries, "anime rock", MidiSortColumn.Name, descending: false);
        Assert.Single(multi);
        Assert.Equal("beta_rock.mid", multi[0].DisplayName);
    }

    [Fact]
    public void MidiLibraryBrowser_BuildVirtualFileEntries_HandlesExistingAndMissingFiles()
    {
        var root = CreateTempRoot();
        try
        {
            var realFile = Path.Combine(root, "real_song.mid");
            File.WriteAllBytes(realFile, [1, 2, 3, 4, 5]);
            var missingFile = Path.Combine(root, "deleted_song.mid");

            var list = MidiLibraryBrowser.BuildVirtualFileEntries([realFile, missingFile, "  "]);
            Assert.Equal(2, list.Count);

            Assert.Equal("real_song.mid", list[0].DisplayName);
            Assert.Equal(5, list[0].FileSizeBytes);
            Assert.NotEqual(default, list[0].LastWriteTimeUtc);
            Assert.Equal(root, list[0].RelativeFolder);

            Assert.Equal("deleted_song.mid", list[1].DisplayName);
            Assert.Equal(-1, list[1].FileSizeBytes);
            Assert.Equal("Missing", MidiLibraryBrowser.FormatFileSize(list[1].FileSizeBytes));
            Assert.Equal("-", MidiLibraryBrowser.FormatModifiedTime(list[1].LastWriteTimeUtc));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Configuration_FavoritesRecentAndPinnedFolders_ToggleRecordAndSanitize()
    {
        var cfg = new Configuration();

        Assert.True(cfg.ToggleFavoriteMidi("D:\\Music\\SongA.mid"));
        Assert.True(cfg.IsFavoriteMidi("d:\\music\\songa.mid"));
        Assert.False(cfg.ToggleFavoriteMidi("d:\\music\\songa.mid"));
        Assert.False(cfg.IsFavoriteMidi("D:\\Music\\SongA.mid"));

        cfg.RecordRecentMidi("D:\\Music\\One.mid");
        cfg.RecordRecentMidi("D:\\Music\\Two.mid");
        cfg.RecordRecentMidi("d:\\music\\one.mid");
        Assert.Equal(2, cfg.RecentMidiFiles.Count);
        Assert.Equal("d:\\music\\one.mid", cfg.RecentMidiFiles[0]);
        Assert.Equal("D:\\Music\\Two.mid", cfg.RecentMidiFiles[1]);

        for (var i = 0; i < Configuration.MaxRecentMidiFiles + 10; i++)
            cfg.RecordRecentMidi($"D:\\Music\\Track_{i}.mid");
        Assert.Equal(Configuration.MaxRecentMidiFiles, cfg.RecentMidiFiles.Count);

        Assert.True(cfg.TogglePinnedMidiFolder("D:\\Music\\Anime\\"));
        Assert.True(cfg.IsPinnedMidiFolder("d:\\music\\anime"));
        Assert.False(cfg.TogglePinnedMidiFolder("d:\\music\\anime"));

        cfg.FavoriteMidiFiles = ["  ", "D:\\A.mid", "d:\\a.mid"];
        cfg.PinnedMidiFolders = ["C:\\", "c:\\", "D:\\MIDI\\"];
        cfg.MidiExplorerHeight = 9999f;
        cfg.MidiSidebarWidth = 10f;
        cfg.Sanitize();

        Assert.Single(cfg.FavoriteMidiFiles);
        Assert.Equal(2, cfg.PinnedMidiFolders.Count);
        Assert.Equal(620f, cfg.MidiExplorerHeight);
        Assert.Equal(130f, cfg.MidiSidebarWidth);
    }

    private static string CreateTempRoot()
    {
        var path = Path.Combine(Path.GetTempPath(), $"Polyphonic_BrowserTest_{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }
}
