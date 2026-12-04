using System.Diagnostics;
using System.Text;
using ImageViewer_AVN.Data.Enums;
using ImageViewer_AVN.DataModels.Library;
using ImageViewer_AVN.Services.Library;

namespace ImageViewer_AVN.Tests;

public sealed class TestSettings(string syncDirectory) : ILibrarySettings
{
    public Task Ready => Task.CompletedTask;
    public IReadOnlyList<string> WatchFolders { get; set; } = [];
    public string VnSyncDirectory { get; set; } = syncDirectory;
    public Guid? DefaultDestinationCollectionId { get; set; }
    public ImportMode ImportMode { get; set; }
    public bool KeepArchiveAfterExtract { get; set; }
    public IReadOnlyDictionary<string, DateTimeOffset> WatchFoldersAddedAt { get; set; } = new Dictionary<string, DateTimeOffset>();
    public long MaxExtractBytes { get; set; } = 50L * 1024 * 1024 * 1024;
}

/// <summary>Records what would go to the Recycle Bin and deletes it, so tests never touch the real one.</summary>
public sealed class FakeRecycleBin : IRecycleBin
{
    public List<string> Recycled { get; } = [];

    public void Recycle(string path)
    {
        Recycled.Add(path);
        if (File.Exists(path)) File.Delete(path);
        else if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
    }
}

internal sealed class InlineDispatcher : IUiDispatcher
{
    public Task InvokeAsync(Action action)
    {
        lock (this) action();
        return Task.CompletedTask;
    }
}

public class LibraryServiceTests : IDisposable
{
    private const string SteamShortcut =
        "[{000214A0-0000-0000-C000-000000000046}]\r\nProp3=19,0\r\n[InternetShortcut]\r\nIDList=\r\nIconIndex=0\r\n" +
        "URL=steam://rungameid/{0}\r\nIconFile=C:\\Steam\\steam\\games\\x.ico\r\n";

    private readonly string _sync;
    private readonly TestSettings _settings;
    private readonly LibraryService _library;
    private readonly FakeRecycleBin _recycleBin = new();

    public LibraryServiceTests()
    {
        _sync = Path.Combine(Directory.CreateTempSubdirectory("vnlib-").FullName, "Sync");
        _settings = new TestSettings(_sync);
        _library = new LibraryService(_settings, new InlineDispatcher(), _recycleBin);
    }

    public void Dispose()
    {
        _library.Dispose();
        try
        {
            Directory.Delete(Path.GetDirectoryName(_sync)!, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private LibraryCollection Collection(string name) => _library.Collections.Single(c => c.Name == name);

    private static string WriteSteamLink(string directory, string title, long appId)
    {
        var path = Path.Combine(directory, title + ".url");
        File.WriteAllText(path, SteamShortcut.Replace("{0}", appId.ToString()), Encoding.Latin1);
        return path;
    }

    private string MakeCollection(string name)
    {
        var path = Path.Combine(_sync, name);
        Directory.CreateDirectory(path);
        return path;
    }

    private IEnumerable<LibraryEntry> AllEntries => _library.Collections.SelectMany(c => c.Entries);

    // ---------------------------------------------------------------- Read Later

    [Fact]
    public async Task First_start_with_an_empty_sync_directory_creates_read_later()
    {
        await _library.StartAsync();

        var readLater = Assert.Single(_library.Collections);
        Assert.Equal("Read Later", readLater.Name);
        Assert.True(readLater.IsSystem);

        var markerPath = Path.Combine(_sync, "Read Later", CollectionMarker.FileName);
        var marker = LibraryJson.TryRead<CollectionMarker>(markerPath)!;
        Assert.True(marker.IsSystem);
        Assert.Equal(readLater.Id, marker.Id);
        Assert.True(File.GetAttributes(markerPath).HasFlag(FileAttributes.Hidden));
        Assert.Same(readLater, _library.DefaultDestination);
    }

    [Fact]
    public async Task Read_later_renamed_outside_the_app_keeps_its_id_and_stays_the_default()
    {
        await _library.StartAsync();
        var id = _library.ReadLater!.Id;

        Directory.Move(Path.Combine(_sync, "Read Later"), Path.Combine(_sync, "Later"));
        await _library.RescanAsync();

        var collection = Assert.Single(_library.Collections);
        Assert.Equal("Later", collection.Name);
        Assert.Equal(id, collection.Id);
        Assert.True(collection.IsSystem);
        Assert.Equal(id, _library.DefaultDestination!.Id);
    }

    [Fact]
    public async Task Read_later_cannot_be_deleted_from_the_app()
    {
        await _library.StartAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => _library.DeleteCollectionAsync(_library.ReadLater!.Id));
        Assert.True(Directory.Exists(Path.Combine(_sync, "Read Later")));
    }

    [Fact]
    public async Task Read_later_can_be_renamed_from_the_app()
    {
        await _library.StartAsync();
        var id = _library.ReadLater!.Id;
        await _library.RenameCollectionAsync(id, "Backlog");
        Assert.Equal("Backlog", _library.ReadLater!.Name);
        Assert.Equal(id, _library.ReadLater.Id);
    }

    [Fact]
    public async Task Read_later_deleted_outside_the_app_comes_back_with_the_same_id()
    {
        await _library.StartAsync();
        var id = _library.ReadLater!.Id;

        Directory.Delete(Path.Combine(_sync, "Read Later"), recursive: true);
        await _library.RescanAsync();

        Assert.Equal(id, _library.ReadLater!.Id);
        Assert.True(Directory.Exists(Path.Combine(_sync, "Read Later")));
    }

    [Fact]
    public async Task A_copied_read_later_folder_does_not_make_a_second_system_collection()
    {
        await _library.StartAsync();
        var id = _library.ReadLater!.Id;
        CopyDirectory(Path.Combine(_sync, "Read Later"), Path.Combine(_sync, "Read Later - Copy"));

        await _library.RescanAsync();

        Assert.Single(_library.Collections, c => c.IsSystem);
        Assert.Equal(id, _library.ReadLater!.Id);
        Assert.Equal(2, _library.Collections.Select(c => c.Id).Distinct().Count());
    }

    [Fact]
    public async Task The_chosen_default_destination_wins_over_read_later()
    {
        await _library.StartAsync();
        var other = await _library.CreateCollectionAsync("Favorites");
        _settings.DefaultDestinationCollectionId = other.Id;
        Assert.Same(other, _library.DefaultDestination);
    }

    // ---------------------------------------------------------------- scanning

    [Fact]
    public async Task Scans_local_visual_novels_and_creates_sidecars()
    {
        var vn = Path.Combine(MakeCollection("Romance"), "Some_Game-0.5.2-pc");
        Directory.CreateDirectory(vn);

        await _library.StartAsync();

        var entry = Assert.Single(Collection("Romance").Entries);
        Assert.Equal(LibraryEntryKind.LocalVn, entry.Kind);
        Assert.Equal("Some Game", entry.Title);
        Assert.Equal(vn, entry.Path);

        var sidecarPath = Path.Combine(vn, VnSidecar.FileName);
        Assert.True(File.GetAttributes(sidecarPath).HasFlag(FileAttributes.Hidden));
        var sidecar = LibraryJson.TryRead<VnSidecar>(sidecarPath)!;
        Assert.Equal(entry.Id, sidecar.Id);
        Assert.Equal("Some Game", sidecar.Title);
        Assert.True(File.Exists(Path.Combine(_sync, "Romance", CollectionMarker.FileName)));
    }

    [Fact]
    public async Task Uses_existing_sidecars()
    {
        var vn = Path.Combine(MakeCollection("Romance"), "folder");
        Directory.CreateDirectory(vn);
        var id = Guid.NewGuid();
        LibraryJson.Write(Path.Combine(vn, VnSidecar.FileName),
            new VnSidecar { Id = id, Title = "Real Title", SourceIds = new VnSourceIds { Vndb = "v42" } });

        await _library.StartAsync();

        var entry = Assert.Single(Collection("Romance").Entries);
        Assert.Equal(id, entry.Id);
        Assert.Equal("Real Title", entry.Title);
        Assert.Equal("v42", entry.VnKey.Value);
    }

    [Fact]
    public async Task Scans_steam_links_and_adds_the_library_id_without_touching_the_shortcut()
    {
        var path = WriteSteamLink(MakeCollection("Steam Stuff"), "My Steam VN", 1234560);
        var original = File.ReadAllBytes(path);

        await _library.StartAsync();

        var entry = Assert.Single(Collection("Steam Stuff").Entries);
        Assert.Equal(LibraryEntryKind.SteamLink, entry.Kind);
        Assert.Equal("My Steam VN", entry.Title);
        Assert.Equal(1234560, entry.SteamAppId);
        Assert.Equal("steam:1234560", entry.VnKey.Value);

        var updated = File.ReadAllBytes(path);
        Assert.Equal(original, updated.Take(original.Length).ToArray());
        Assert.Equal(entry.Id, InternetShortcut.Parse(updated).LibraryId);
        Assert.False(File.GetAttributes(path).HasFlag(FileAttributes.Hidden));
    }

    [Fact]
    public async Task Ignores_other_shortcuts_and_loose_files()
    {
        var collection = MakeCollection("Misc");
        File.WriteAllText(Path.Combine(collection, "Website.url"), "[InternetShortcut]\r\nURL=https://example.com/\r\n");
        File.WriteAllText(Path.Combine(collection, "notes.txt"), "hi");
        File.WriteAllText(Path.Combine(_sync, "root-file.txt"), "hi");

        await _library.StartAsync();

        Assert.Empty(Collection("Misc").Entries);
        Assert.Equal("[InternetShortcut]\r\nURL=https://example.com/\r\n", File.ReadAllText(Path.Combine(collection, "Website.url")));
    }

    [Fact]
    public async Task A_visual_novel_at_the_top_level_is_unsorted_not_a_collection()
    {
        var loose = Path.Combine(_sync, "LooseGame-1.0-pc");
        Directory.CreateDirectory(Path.Combine(loose, "game"));
        File.WriteAllText(Path.Combine(loose, "LooseGame.exe"), "");

        await _library.StartAsync();

        Assert.DoesNotContain(_library.Collections, c => c.Name == "LooseGame-1.0-pc");
        Assert.Contains(loose, _library.UnsortedFolders);
        Assert.False(File.Exists(Path.Combine(loose, CollectionMarker.FileName)));
        Assert.False(File.Exists(Path.Combine(loose, "game", VnSidecar.FileName)));
    }

    [Fact]
    public async Task Moving_entries_between_collections_outside_the_app_keeps_their_ids()
    {
        var a = MakeCollection("A");
        var b = MakeCollection("B");
        Directory.CreateDirectory(Path.Combine(a, "Local VN"));
        WriteSteamLink(a, "Steam VN", 77);
        await _library.StartAsync();
        var local = Collection("A").Entries.Single(e => e.Kind == LibraryEntryKind.LocalVn);
        var steam = Collection("A").Entries.Single(e => e.Kind == LibraryEntryKind.SteamLink);

        Directory.Move(Path.Combine(a, "Local VN"), Path.Combine(b, "Renamed VN"));
        File.Move(Path.Combine(a, "Steam VN.url"), Path.Combine(b, "Steam VN renamed.url"));
        await _library.RescanAsync();

        Assert.Empty(Collection("A").Entries);
        Assert.Equal(2, Collection("B").Entries.Count);
        Assert.Same(local, _library.FindEntry(local.Id));
        Assert.Same(steam, _library.FindEntry(steam.Id));
        Assert.Equal(Collection("B").Id, local.CollectionId);
        Assert.Equal("Steam VN renamed", steam.Title);
        Assert.Equal(2, AllEntries.Count());
    }

    [Fact]
    public async Task A_copied_visual_novel_gets_a_new_id_and_the_original_keeps_its_own()
    {
        var a = MakeCollection("A");
        Directory.CreateDirectory(Path.Combine(a, "Original"));
        await _library.StartAsync();
        var original = Assert.Single(Collection("A").Entries);

        CopyDirectory(Path.Combine(a, "Original"), Path.Combine(a, "A Copy"));
        await _library.RescanAsync();

        Assert.Equal(2, Collection("A").Entries.Count);
        Assert.Equal(original.Id, LibraryJson.TryRead<VnSidecar>(Path.Combine(a, "Original", VnSidecar.FileName))!.Id);
        var copyId = LibraryJson.TryRead<VnSidecar>(Path.Combine(a, "A Copy", VnSidecar.FileName))!.Id;
        Assert.NotEqual(original.Id, copyId);
    }

    [Fact]
    public async Task A_steam_app_is_listed_in_one_collection_only()
    {
        WriteSteamLink(MakeCollection("A"), "Game", 5);
        WriteSteamLink(MakeCollection("B"), "Game", 5);

        await _library.StartAsync();

        Assert.Single(AllEntries, e => e.SteamAppId == 5);
    }

    [Fact]
    public async Task Rescanning_an_unchanged_library_changes_nothing()
    {
        Directory.CreateDirectory(Path.Combine(MakeCollection("A"), "VN"));
        await _library.StartAsync();
        var before = AllEntries.ToList();
        var changes = 0;
        _library.Collections.CollectionChanged += (_, _) => changes++;
        foreach (var c in _library.Collections) c.Entries.CollectionChanged += (_, _) => changes++;

        await _library.RescanAsync();

        Assert.Equal(0, changes);
        Assert.Equal(before, AllEntries.ToList());
    }

    // ---------------------------------------------------------------- operations

    [Fact]
    public async Task Create_collection_handles_collisions_and_invalid_characters()
    {
        await _library.StartAsync();
        var first = await _library.CreateCollectionAsync("Sci/Fi?");
        var second = await _library.CreateCollectionAsync("Sci/Fi");
        var third = await _library.CreateCollectionAsync("read later");

        Assert.Equal("Sci - Fi", first.Name);
        Assert.Equal("Sci - Fi (2)", second.Name);
        // Windows file names ignore case, so "read later" collides with "Read Later". Linux file names don't.
        if (OperatingSystem.IsWindows())
            Assert.Equal("read later (2)", third.Name);
        Assert.False(third.IsSystem);
        Assert.Equal(4, _library.Collections.Count);
    }

    [Fact]
    public async Task Rename_collection_avoids_collisions_and_allows_case_changes()
    {
        await _library.StartAsync();
        var a = await _library.CreateCollectionAsync("Alpha");
        await _library.CreateCollectionAsync("Beta");

        await _library.RenameCollectionAsync(a.Id, "Beta");
        Assert.Equal("Beta (2)", a.Name);

        await _library.RenameCollectionAsync(a.Id, "beta (2)");
        Assert.Equal("beta (2)", a.Name);
        Assert.True(Directory.Exists(Path.Combine(_sync, "beta (2)")));
    }

    [Fact]
    public async Task Move_entry_keeps_the_id_and_avoids_collisions()
    {
        var a = MakeCollection("A");
        var b = MakeCollection("B");
        Directory.CreateDirectory(Path.Combine(a, "VN"));
        Directory.CreateDirectory(Path.Combine(b, "VN"));
        WriteSteamLink(a, "Link", 9);
        WriteSteamLink(b, "Link", 10);
        await _library.StartAsync();
        var vn = Collection("A").Entries.Single(e => e.Kind == LibraryEntryKind.LocalVn);
        var link = Collection("A").Entries.Single(e => e.Kind == LibraryEntryKind.SteamLink);

        await _library.MoveEntryAsync(vn.Id, Collection("B").Id);
        await _library.MoveEntryAsync(link.Id, Collection("B").Id);

        Assert.Empty(Collection("A").Entries);
        Assert.Equal(Path.Combine(b, "VN (2)"), vn.Path);
        Assert.Equal(Path.Combine(b, "Link (2).url"), link.Path);
        Assert.Same(vn, _library.FindEntry(vn.Id));
        Assert.Equal(4, AllEntries.Count());
    }

    [Fact]
    public async Task Rename_entry_renames_folders_and_links()
    {
        var a = MakeCollection("A");
        Directory.CreateDirectory(Path.Combine(a, "old_folder-1.0"));
        Directory.CreateDirectory(Path.Combine(a, "Taken"));
        WriteSteamLink(a, "Old Link", 3);
        await _library.StartAsync();
        var vn = Collection("A").Entries.Single(e => e.Path.EndsWith("old_folder-1.0"));
        var link = Collection("A").Entries.Single(e => e.Kind == LibraryEntryKind.SteamLink);

        await _library.RenameEntryAsync(vn.Id, "Taken");
        await _library.RenameEntryAsync(link.Id, "New: Link");

        Assert.Equal("Taken", vn.Title);
        Assert.Equal(Path.Combine(a, "Taken (2)"), vn.Path);
        Assert.Equal("Taken", LibraryJson.TryRead<VnSidecar>(Path.Combine(a, "Taken (2)", VnSidecar.FileName))!.Title);
        Assert.Equal("New - Link", link.Title);
        Assert.True(File.Exists(Path.Combine(a, "New - Link.url")));
        Assert.Equal(3, InternetShortcut.TryRead(link.Path)!.SteamAppId);
    }

    [Fact]
    public async Task Placing_a_steam_app_writes_one_link_and_removing_it_deletes_only_the_link()
    {
        await _library.StartAsync();
        var favorites = await _library.CreateCollectionAsync("Favorites");

        var entry = await _library.PlaceSteamAppAsync(42, "Some: Steam VN", _library.ReadLater!.Id);
        Assert.Equal(Path.Combine(_sync, "Read Later", "Some - Steam VN.url"), entry.Path);
        Assert.Equal(42, InternetShortcut.TryRead(entry.Path)!.SteamAppId);

        // Placing it again moves the link: an app lives in one collection.
        var again = await _library.PlaceSteamAppAsync(42, "Some: Steam VN", favorites.Id);
        Assert.Same(entry, again);
        Assert.Equal(favorites.Id, entry.CollectionId);
        Assert.Single(AllEntries);

        await _library.RemoveSteamLinkAsync(entry.Id);
        Assert.Empty(AllEntries);
        Assert.Equal([Path.Combine(_sync, "Favorites", "Some - Steam VN.url")], _recycleBin.Recycled);
    }

    [Fact]
    public async Task Delete_collection_refuses_non_empty_collections()
    {
        await _library.StartAsync();
        var c = await _library.CreateCollectionAsync("Temp");
        Directory.CreateDirectory(Path.Combine(c.Path, "VN"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _library.DeleteCollectionAsync(c.Id));

        Directory.Delete(Path.Combine(c.Path, "VN"));
        await _library.DeleteCollectionAsync(c.Id);
        Assert.DoesNotContain(_library.Collections, x => x.Name == "Temp");
    }

    // ---------------------------------------------------------------- watching

    [Fact]
    public async Task Changes_made_in_explorer_show_up_within_about_a_second_without_duplicates()
    {
        await _library.StartAsync();
        var readLater = _library.ReadLater!;

        // New collection with a visual novel and a Steam link.
        var stopwatch = Stopwatch.StartNew();
        var drama = MakeCollection("Drama");
        Directory.CreateDirectory(Path.Combine(drama, "New VN"));
        WriteSteamLink(drama, "Steam One", 11);
        await WaitUntil(() => _library.Collections.Any(c => c.Name == "Drama" && c.Entries.Count == 2));
        var elapsed = stopwatch.Elapsed;
        Assert.True(elapsed < TimeSpan.FromSeconds(2), $"took {elapsed}");

        var vn = Collection("Drama").Entries.Single(e => e.Kind == LibraryEntryKind.LocalVn);
        var link = Collection("Drama").Entries.Single(e => e.Kind == LibraryEntryKind.SteamLink);

        // Move both to Read Later, then rename the collection, all from "Explorer".
        Directory.Move(vn.Path, Path.Combine(readLater.Path, "New VN"));
        File.Move(link.Path, Path.Combine(readLater.Path, "Steam One.url"));
        Directory.Move(drama, Path.Combine(_sync, "Drama 2"));
        await WaitUntil(() => readLater.Entries.Count == 2 && _library.Collections.Any(c => c.Name == "Drama 2"));

        Assert.Equal(2, _library.Collections.Count);
        Assert.Equal(2, AllEntries.Count());
        Assert.Contains(vn, readLater.Entries);
        Assert.Contains(link, readLater.Entries);
    }

    [Fact]
    public async Task The_library_ignores_files_written_deep_inside_a_visual_novel()
    {
        var vn = Path.Combine(MakeCollection("A"), "VN");
        Directory.CreateDirectory(Path.Combine(vn, "game", "saves"));
        await _library.StartAsync();
        var scans = 0;
        _library.Changed += (_, _) => Interlocked.Increment(ref scans);

        for (var i = 0; i < 5; i++) File.WriteAllText(Path.Combine(vn, "game", "saves", $"{i}.save"), "x");
        await Task.Delay(1200);

        Assert.Equal(0, scans);
    }

    [Fact]
    public async Task The_library_ignores_its_own_operations()
    {
        await _library.StartAsync();
        var scans = 0;
        _library.Changed += (_, _) => Interlocked.Increment(ref scans);

        await _library.CreateCollectionAsync("Mine"); // one scan, from the operation itself
        await Task.Delay(1200);

        Assert.Equal(1, scans);
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            if (condition()) return;
            await Task.Delay(25);
        }

        Assert.Fail("Timed out waiting for the library to update.");
    }

    private static void CopyDirectory(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.GetFiles(from))
        {
            var target = Path.Combine(to, Path.GetFileName(file));
            File.Copy(file, target);
            File.SetAttributes(target, File.GetAttributes(file));
        }

        foreach (var dir in Directory.GetDirectories(from)) CopyDirectory(dir, Path.Combine(to, Path.GetFileName(dir)));
    }
}
