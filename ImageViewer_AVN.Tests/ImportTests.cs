using System.IO.Compression;
using System.Text;
using ImageViewer_AVN.Data.Enums;
using ImageViewer_AVN.DataModels.Library;
using ImageViewer_AVN.Interfaces.Library;
using ImageViewer_AVN.Services.Import;
using ImageViewer_AVN.Services.Library;
using ImageViewer_AVN.ViewModels.Workspaces.ImportManager;
using CommunityToolkit.Mvvm.Input;

namespace ImageViewer_AVN.Tests;

internal static class Archives
{
    /// <summary>A zip with these entries (name → text). Names are written as given, so "../x" makes a zip-slip entry.</summary>
    public static string Zip(string path, params (string Name, string Text)[] entries)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var stream = File.Create(path);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create);
        foreach (var (name, text) in entries)
        {
            var entry = zip.CreateEntry(name);
            if (name.EndsWith('/')) continue;
            using var writer = new StreamWriter(entry.Open());
            writer.Write(text);
        }

        return path;
    }

    /// <summary>A Ren'Py game as archives usually hold it: one top-level folder.</summary>
    public static string RenPyZip(string path, string folder = "SomeGame-1.0-pc", string name = "SomeGame") =>
        Zip(path,
            ($"{folder}/{name}.exe", "MZ"),
            ($"{folder}/{name}.py", "# launcher"),
            ($"{folder}/{name}-32.exe", "MZ"),
            ($"{folder}/game/script.rpy", "label start:"),
            ($"{folder}/renpy/__init__.py", ""),
            ($"{folder}/lib/py3-windows-x86_64/zsync.exe", "MZ"));

    /// <summary>Sets the "encrypted" flag on every entry (local and central headers), as a password-protected zip has.</summary>
    public static void MarkEncrypted(string zipPath)
    {
        var bytes = File.ReadAllBytes(zipPath);
        for (var i = 0; i + 4 < bytes.Length; i++)
        {
            if (bytes[i] != 0x50 || bytes[i + 1] != 0x4B) continue;
            if (bytes[i + 2] == 0x03 && bytes[i + 3] == 0x04) bytes[i + 6] |= 1; // local file header flags
            else if (bytes[i + 2] == 0x01 && bytes[i + 3] == 0x02) bytes[i + 8] |= 1; // central directory flags
        }

        File.WriteAllBytes(zipPath, bytes);
    }
}

public class ArchiveImporterTests : LibraryFixture
{
    private readonly TestSettings _settings;
    private readonly string _downloads;

    public ArchiveImporterTests()
    {
        _downloads = Path.Combine(Path.GetDirectoryName(Sync)!, "Downloads");
        Directory.CreateDirectory(_downloads);
        _settings = Settings;
    }

    private ArchiveImporter Importer(Func<string, long>? freeSpace = null) =>
        new(Library, _settings, RecycleBin) { FreeSpace = freeSpace ?? (_ => long.MaxValue / 2) };

    private Guid ReadLater => Library.ReadLater!.Id;
    private string StagingDir => Path.Combine(Sync, LibraryService.StagingFolderName);

    private void AssertStagingEmpty() =>
        Assert.True(!Directory.Exists(StagingDir) || Directory.GetFileSystemEntries(StagingDir).Length == 0);

    [Fact]
    public async Task Imports_a_renpy_zip_as_a_playable_folder_without_double_nesting()
    {
        await Library.StartAsync();
        var zip = Archives.RenPyZip(Path.Combine(_downloads, "SomeGame-1.0-pc.zip"));

        var result = await Importer().ImportAsync(zip, ReadLater);

        var folder = Path.Combine(Sync, "Read Later", "SomeGame");
        Assert.Equal(folder, result.Entry.Path);
        Assert.True(File.Exists(Path.Combine(folder, "SomeGame.exe"))); // not SomeGame/SomeGame-1.0-pc/SomeGame.exe
        Assert.Equal(VNEngine.RenPy, result.Detection.Engine);
        Assert.Equal("SomeGame.exe", result.Detection.ExecutableRelativePath);

        var sidecar = LibraryJson.TryRead<VnSidecar>(Path.Combine(folder, VnSidecar.FileName))!;
        Assert.Equal("RenPy", sidecar.Engine);
        Assert.Equal("SomeGame.exe", sidecar.ExecutableRelativePath);
        Assert.Equal(result.Entry.Id, sidecar.Id);

        Assert.Same(result.Entry, Library.FindEntry(result.Entry.Id)); // in the library as soon as it returns
        Assert.Equal([zip], RecycleBin.Recycled);
        AssertStagingEmpty();
    }

    [Fact]
    public async Task Loose_files_become_a_folder_named_after_the_archive()
    {
        await Library.StartAsync();
        var zip = Archives.Zip(Path.Combine(_downloads, "Loose_Game-0.3-pc.zip"),
            ("Game.exe", "MZ"), ("Game.pck", "GDPC"), ("readme.txt", "hi"), ("__MACOSX/._Game.exe", ""));

        var result = await Importer().ImportAsync(zip, ReadLater);

        Assert.Equal("Loose Game", result.Entry.Title);
        Assert.Equal(VNEngine.Godot, result.Detection.Engine);
        Assert.True(File.Exists(Path.Combine(result.Entry.Path, "Game.exe")));
    }

    [Fact]
    public async Task A_name_collision_gets_a_number()
    {
        await Library.StartAsync();
        var first = await Importer().ImportAsync(Archives.RenPyZip(Path.Combine(_downloads, "a.zip")), ReadLater);
        var second = await Importer().ImportAsync(Archives.RenPyZip(Path.Combine(_downloads, "b.zip")), ReadLater);

        Assert.Equal("SomeGame", Path.GetFileName(first.Entry.Path));
        Assert.Equal("SomeGame (2)", Path.GetFileName(second.Entry.Path));
        Assert.NotEqual(first.Entry.Id, second.Entry.Id);
    }

    [Theory]
    [InlineData("../evil.txt")]
    [InlineData("..\\evil.txt")]
    [InlineData("SomeGame/../../evil.txt")]
    [InlineData("C:/evil.txt")]
    [InlineData("/evil.txt")]
    [InlineData("SomeGame/file.txt:hidden")]
    [InlineData("SomeGame/CON.txt")]
    public async Task A_zip_slip_archive_is_rejected_and_nothing_is_written(string badName)
    {
        await Library.StartAsync();
        var before = AllFiles(Path.GetDirectoryName(Sync)!);
        var zip = Archives.Zip(Path.Combine(_downloads, "evil.zip"), ("SomeGame/Game.exe", "MZ"), (badName, "pwned"));
        before.Add(zip);

        var problem = await Assert.ThrowsAsync<ImportProblemException>(() => Importer().ImportAsync(zip, ReadLater));

        Assert.Contains("isn't safe", problem.Message);
        Assert.Equal(before.Order(), AllFiles(Path.GetDirectoryName(Sync)!).Order()); // not a single new file anywhere
        Assert.False(File.Exists(@"C:\evil.txt") && File.ReadAllText(@"C:\evil.txt") == "pwned");
        Assert.True(File.Exists(zip)); // left for the user to look at
        AssertStagingEmpty();
    }

    private static HashSet<string> AllFiles(string root) =>
        Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).ToHashSet(StringComparer.OrdinalIgnoreCase);

    [Fact]
    public async Task More_than_the_size_cap_is_refused_before_extracting()
    {
        await Library.StartAsync();
        _settings.MaxExtractBytes = 1000;
        var zip = Archives.Zip(Path.Combine(_downloads, "big.zip"), ("Game/data.bin", new string('x', 5000)));

        var problem = await Assert.ThrowsAsync<ImportProblemException>(() => Importer().ImportAsync(zip, ReadLater));
        Assert.Contains("limit", problem.Message);
        AssertStagingEmpty();
    }

    [Fact]
    public async Task Not_enough_free_space_is_refused()
    {
        await Library.StartAsync();
        var zip = Archives.RenPyZip(Path.Combine(_downloads, "g.zip"));

        var problem = await Assert.ThrowsAsync<ImportProblemException>(() => Importer(_ => 10).ImportAsync(zip, ReadLater));
        Assert.Contains("free space", problem.Message);
    }

    [Fact]
    public async Task A_password_protected_archive_needs_attention()
    {
        await Library.StartAsync();
        var zip = Archives.RenPyZip(Path.Combine(_downloads, "locked.zip"));
        Archives.MarkEncrypted(zip);

        var problem = await Assert.ThrowsAsync<ImportProblemException>(() => Importer().ImportAsync(zip, ReadLater));
        Assert.Contains("password", problem.Message);
        AssertStagingEmpty();
    }

    [Theory]
    [InlineData("Game.part1.rar", null)]
    [InlineData("Game.part02.rar", null)]
    [InlineData("Game.7z.001", null)]
    [InlineData("Game.zip", "Game.z01")]
    [InlineData("Game.rar", "Game.r00")]
    public async Task A_multi_part_archive_needs_attention(string name, string? sibling)
    {
        await Library.StartAsync();
        var path = Path.Combine(_downloads, name);
        if (name.EndsWith(".zip")) Archives.RenPyZip(path);
        else File.WriteAllText(path, "Rar!");
        if (sibling != null) File.WriteAllText(Path.Combine(_downloads, sibling), "part");

        if (ImportFiles.KindOf(path) != ImportFileKind.Archive) return; // .7z.001 isn't listed at all
        var problem = await Assert.ThrowsAsync<ImportProblemException>(() => Importer().ImportAsync(path, ReadLater));
        Assert.Contains("multi-part", problem.Message);
    }

    [Fact]
    public async Task A_damaged_archive_needs_attention()
    {
        await Library.StartAsync();
        var path = Path.Combine(_downloads, "broken.zip");
        File.WriteAllBytes(path, [0x50, 0x4B, 0x03, 0x04, 1, 2, 3, 4, 5, 6, 7, 8]);

        var problem = await Assert.ThrowsAsync<ImportProblemException>(() => Importer().ImportAsync(path, ReadLater));
        Assert.Contains("damaged", problem.Message);
        AssertStagingEmpty();
    }

    [Fact]
    public async Task Programs_inherit_the_archives_mark_of_the_web()
    {
        await Library.StartAsync();
        var zip = Archives.RenPyZip(Path.Combine(_downloads, "web.zip"));
        var mark = "[ZoneTransfer]\r\nZoneId=3\r\nHostUrl=https://example.com/web.zip\r\n"u8.ToArray();
        ZoneIdentifier.Write(zip, mark);

        var result = await Importer().ImportAsync(zip, ReadLater);

        Assert.Equal(mark, ZoneIdentifier.Read(Path.Combine(result.Entry.Path, "SomeGame.exe")));
        Assert.Null(ZoneIdentifier.Read(Path.Combine(result.Entry.Path, "game", "script.rpy")));
    }

    [Theory]
    [InlineData(ImportMode.Move, true, ArchiveDisposition.Kept)]
    [InlineData(ImportMode.Copy, false, ArchiveDisposition.LeftInPlace)]
    public async Task The_archive_is_kept_when_the_settings_say_so(ImportMode mode, bool keep, ArchiveDisposition expected)
    {
        await Library.StartAsync();
        _settings.ImportMode = mode;
        _settings.KeepArchiveAfterExtract = keep;
        var zip = Archives.RenPyZip(Path.Combine(_downloads, "keep.zip"));

        var result = await Importer().ImportAsync(zip, ReadLater);

        Assert.Equal(expected, result.Archive);
        Assert.True(File.Exists(zip));
        Assert.Empty(RecycleBin.Recycled);
    }

    [Fact]
    public async Task Cancelling_removes_the_staging_folder()
    {
        await Library.StartAsync();
        var zip = Archives.RenPyZip(Path.Combine(_downloads, "c.zip"));
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Importer().ImportAsync(zip, ReadLater, ct: cts.Token));

        AssertStagingEmpty();
        Assert.Empty(Library.ReadLater!.Entries);
        Assert.True(File.Exists(zip));
    }

    [Fact]
    public async Task The_library_never_lists_the_staging_folder()
    {
        await Library.StartAsync();
        Directory.CreateDirectory(Path.Combine(Library.EnsureStagingDirectory(), "abc", "Game"));
        File.WriteAllText(Path.Combine(StagingDir, "abc", "Game", "Game.exe"), "MZ");
        await Library.RescanAsync();

        Assert.DoesNotContain(Library.Collections, c => c.Name.StartsWith('.'));
        Assert.Empty(Library.UnsortedFolders);
        Assert.True((File.GetAttributes(StagingDir) & FileAttributes.Hidden) != 0);
    }
}

public class VnDetectorTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("vndetect-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Make(string name, params string[] files)
    {
        var folder = Path.Combine(_root, name);
        foreach (var file in files)
        {
            var path = Path.Combine(folder, file);
            if (file.EndsWith('/')) Directory.CreateDirectory(path);
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, "x");
            }
        }

        return folder;
    }

    [Theory]
    [InlineData(VNEngine.RenPy, "Game.exe", "Game.exe", "Game.py", "game/script.rpyc", "renpy/", "lib/x/zsync.exe")]
    [InlineData(VNEngine.RenPy, "Game.exe", "Game.exe", "game/archive.rpa")]
    [InlineData(VNEngine.Godot, "Game.exe", "Game.exe", "Game.pck", "notification_helper.exe")]
    [InlineData(VNEngine.RpgMakerMV, "Game.exe", "Game.exe", "www/js/rpg_core.js", "dxwebsetup.exe")]
    [InlineData(VNEngine.RpgMakerMZ, "Game.exe", "Game.exe", "js/rmmz_core.js")]
    [InlineData(VNEngine.RpgMakerVXAce, "Game.exe", "Game.exe", "Game.rgss3a")]
    [InlineData(VNEngine.Unity, "Novel.exe", "Novel.exe", "Novel_Data/", "UnityPlayer.dll", "UnityCrashHandler64.exe")]
    [InlineData(VNEngine.TyranoBuilder, "Game.exe", "Game.exe", "tyrano/libs.js")]
    [InlineData(VNEngine.TyranoBuilder, "Game.exe", "Game.exe", "resources/app/tyrano/libs.js")]
    [InlineData(VNEngine.KiriKiri, "krkr.exe", "krkr.exe", "data.xp3")]
    [InlineData(VNEngine.Html, "index.html", "index.html", "img/bg.png")]
    [InlineData(VNEngine.Unknown, "Mystery.exe", "Mystery.exe", "stuff.dat")]
    public void Detects_engine_and_program(VNEngine engine, string exe, params string[] files)
    {
        var detection = VnDetector.Detect(Make(Guid.NewGuid().ToString("N"), files));
        Assert.Equal(engine, detection.Engine);
        Assert.Equal(exe, detection.ExecutableRelativePath);
    }

    [Fact]
    public void Prefers_the_program_named_like_the_folder()
    {
        var folder = Make("Cool_Story-0.5", "Config.exe", "CoolStory.exe", "Updater.exe");
        Assert.Equal("CoolStory.exe", VnDetector.Detect(folder).ExecutableRelativePath);
    }

    [Fact]
    public void Finds_the_program_one_level_down()
    {
        var folder = Make("Outer", "Inner/Game.exe", "Inner/Game.py", "Inner/renpy/");
        Assert.Equal(VnDetector.Detect(folder), new VnDetection(VNEngine.RenPy, Path.Combine("Inner", "Game.exe")));
    }

    [Fact]
    public void Detects_a_godot_pack_embedded_in_the_program()
    {
        var folder = Make("Embedded");
        var exe = Path.Combine(folder, "Game.exe");
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(exe, [.. "MZ"u8, .. new byte[64], .. BitConverter.GetBytes(64L), .. "GDPC"u8]);
        Assert.Equal(VNEngine.Godot, VnDetector.Detect(folder).Engine);
    }
}

public class ImportFilesTests
{
    [Theory]
    [InlineData("a.zip", ImportFileKind.Archive)]
    [InlineData("a.7z", ImportFileKind.Archive)]
    [InlineData("A.RAR", ImportFileKind.Archive)]
    [InlineData("setup.exe", ImportFileKind.Installer)]
    [InlineData("tool.msi", ImportFileKind.Installer)]
    [InlineData("a.zip.crdownload", null)]
    [InlineData("a.zip.part", null)]
    [InlineData("a.tmp", null)]
    [InlineData("a.zip.opdownload", null)]
    [InlineData("~$a.zip", null)]
    [InlineData("a.txt", null)]
    [InlineData("a.torrent", null)]
    public void Lists_only_archives_and_installers(string name, ImportFileKind? kind) =>
        Assert.Equal(kind, ImportFiles.KindOf(Path.Combine(Path.GetTempPath(), name)));

    [Theory]
    [InlineData("Game-1.0-pc.zip", true)]
    [InlineData("Game.7z", true)]
    [InlineData("GAME.RAR", true)]
    [InlineData("Game.7z.001", true)]
    [InlineData("Game.part2.rar", true)]
    [InlineData("Game.z01", true)]
    [InlineData("Game.r00", true)]
    [InlineData("setup.exe", false)]
    [InlineData("tool.msi", false)]
    [InlineData("Game.torrent", false)]
    [InlineData("comic.cbz", false)]
    [InlineData("manual.pdf", false)]
    [InlineData("", false)]
    public void Browser_downloads_only_visual_novel_archives(string name, bool allowed) =>
        Assert.Equal(allowed, ImportFiles.IsAllowedDownload(name));
}

public class FileStabilityTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("stable-").FullName;
    private readonly FileStability _stability = new(TimeSpan.FromMilliseconds(150));

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public async Task A_finished_file_is_complete()
    {
        var path = Path.Combine(_dir, "done.zip");
        File.WriteAllText(path, "data");
        Assert.True(await _stability.IsCompleteAsync(path));
    }

    [Fact]
    public async Task A_growing_file_is_not()
    {
        var path = Path.Combine(_dir, "growing.zip");
        await using var writer = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
        writer.Write(new byte[10]);
        writer.Flush();
        var check = _stability.IsCompleteAsync(path);
        await Task.Delay(50);
        writer.Write(new byte[10]);
        writer.Flush();
        Assert.False(await check);
    }

    [Fact]
    public async Task A_file_still_open_for_writing_is_not()
    {
        var path = Path.Combine(_dir, "open.zip");
        await using var writer = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
        writer.Write(new byte[10]);
        writer.Flush();
        Assert.False(await _stability.IsCompleteAsync(path));
    }

    [Fact]
    public async Task An_empty_placeholder_next_to_a_partial_download_is_not()
    {
        var path = Path.Combine(_dir, "game.zip");
        File.WriteAllText(path, "");
        File.WriteAllText(path + ".part", "partial");
        Assert.False(await _stability.IsCompleteAsync(path));
        File.WriteAllText(path, "now complete");
        Assert.False(await _stability.IsCompleteAsync(path)); // .part still there
        File.Delete(path + ".part");
        Assert.True(await _stability.IsCompleteAsync(path));
    }
}

/// <summary>An <see cref="IImportStore"/> in memory; share one between queues to simulate a restart.</summary>
public sealed class MemoryImportStore : IImportStore
{
    public HashSet<ImportFingerprint> Seen { get; } = [];
    public List<ImportHistoryRecord> Records { get; } = [];

    public Task<IReadOnlySet<ImportFingerprint>> LoadSeenAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlySet<ImportFingerprint>>(Seen.ToHashSet());

    public Task MarkSeenAsync(ImportFingerprint file, ImportSeenReason reason, CancellationToken ct = default)
    {
        Seen.Add(file);
        return Task.CompletedTask;
    }

    public Task AddAsync(ImportHistoryRecord record, CancellationToken ct = default)
    {
        Records.Add(record);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<ImportHistoryRecord>> ListAsync(VnKey? vn = null, int limit = 100, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<ImportHistoryRecord>>(Records.OrderByDescending(r => r.At).Take(limit).ToList());
}

public class ImportQueueTests : LibraryFixture
{
    private readonly string _downloads;
    private readonly TestSettings _settings;
    private readonly MemoryImportStore _store = new();
    private readonly List<ImportQueue> _queues = [];

    public ImportQueueTests()
    {
        _downloads = Path.Combine(Path.GetDirectoryName(Sync)!, "Downloads");
        Directory.CreateDirectory(_downloads);
        _settings = Settings;
        _settings.WatchFolders = [_downloads];
    }

    public override void Dispose()
    {
        foreach (var queue in _queues) queue.Dispose();
        base.Dispose();
    }

    private async Task<ImportQueue> StartQueueAsync()
    {
        await Library.StartAsync();
        var queue = new ImportQueue(Library, _settings, new ArchiveImporter(Library, _settings, RecycleBin) { FreeSpace = _ => long.MaxValue / 2 },
            _store, new InlineDispatcher(), new ImportWatcher(new FileStability(TimeSpan.FromMilliseconds(150))));
        _queues.Add(queue);
        await queue.StartAsync();
        return queue;
    }

    private static string Old(string path)
    {
        var then = DateTime.UtcNow.AddDays(-3);
        File.SetCreationTimeUtc(path, then);
        File.SetLastWriteTimeUtc(path, then);
        return path;
    }

    private static async Task WaitUntil(Func<bool> condition, int seconds = 10)
    {
        for (var i = 0; i < seconds * 20 && !condition(); i++) await Task.Delay(50);
        Assert.True(condition());
    }

    [Fact]
    public async Task Old_downloads_are_listed_only_when_the_folder_is_scanned()
    {
        Old(Archives.RenPyZip(Path.Combine(_downloads, "old.zip")));
        var queue = await StartQueueAsync();
        Assert.Empty(queue.Items);
        Assert.NotEmpty(_settings.WatchFoldersAddedAt); // the folder got its "added" time

        Assert.Equal(1, await queue.ScanFolderAsync(_downloads));
        Assert.Equal("old.zip", Assert.Single(queue.Items).FileName);
    }

    [Fact]
    public async Task A_finished_download_appears_and_a_partial_one_never_does()
    {
        var queue = await StartQueueAsync();

        var partial = Path.Combine(_downloads, "SomeGame.zip.crdownload");
        Archives.RenPyZip(partial);
        await Task.Delay(800);
        Assert.Empty(queue.Items);

        File.Move(partial, Path.Combine(_downloads, "SomeGame.zip")); // the browser finishes
        await WaitUntil(() => queue.Items.Count == 1);
        var item = queue.Items.Single();
        Assert.Equal(ImportItemStatus.Ready, item.Status);
        Assert.Equal("ZIP", item.Badge);
        Assert.Equal(Library.ReadLater!.Id, item.DestinationId);
    }

    [Fact]
    public async Task Installers_are_listed_but_never_imported()
    {
        var queue = await StartQueueAsync();
        File.WriteAllText(Path.Combine(_downloads, "GameSetup.exe"), "MZ");
        await WaitUntil(() => queue.Items.Count == 1);
        var item = queue.Items.Single();
        Assert.Equal(ImportItemStatus.Installer, item.Status);
        Assert.False(item.CanImport);

        await queue.ImportAsync([item]);
        Assert.Equal(ImportItemStatus.Installer, item.Status);
        Assert.Empty(Library.ReadLater!.Entries);
    }

    [Fact]
    public async Task Dismissed_files_stay_dismissed_after_a_restart()
    {
        var first = await StartQueueAsync();
        Archives.RenPyZip(Path.Combine(_downloads, "skip.zip"));
        await WaitUntil(() => first.Items.Count == 1);
        await first.DismissAsync(first.Items.ToList());
        Assert.Empty(first.Items);
        first.Dispose();

        var second = await StartQueueAsync();
        Assert.Equal(0, await second.ScanFolderAsync(_downloads)); // not even a full scan brings it back
        Assert.Empty(second.Items);

        await second.AddFileAsync(Path.Combine(_downloads, "skip.zip")); // unless the user adds it on purpose
        Assert.Single(second.Items);
    }

    [Fact]
    public async Task Bulk_set_destination_and_import_selected()
    {
        var queue = await StartQueueAsync();
        var romance = await Library.CreateCollectionAsync("Romance");
        Archives.RenPyZip(Path.Combine(_downloads, "One-1.0-pc.zip"), "One-1.0-pc", "One");
        Archives.RenPyZip(Path.Combine(_downloads, "Two-2.0-pc.zip"), "Two-2.0-pc", "Two");
        Archives.Zip(Path.Combine(_downloads, "Evil.zip"), ("../evil.txt", "x"));
        await WaitUntil(() => queue.Items.Count == 3);

        queue.SetDestination(queue.Items, romance.Id);
        Assert.All(queue.Items, i => Assert.Equal(romance.Id, i.DestinationId));

        await queue.ImportAsync(queue.Items.ToList());

        Assert.Equal(["One", "Two"], Library.Collections.Single(c => c.Id == romance.Id).Entries.Select(e => e.Title).Order());
        var evil = Assert.Single(queue.Items);
        Assert.Equal(ImportItemStatus.NeedsAttention, evil.Status);
        Assert.Contains("isn't safe", evil.Reason);
        Assert.Equal(2, queue.History.Count);
        Assert.All(queue.History, r => Assert.Equal("RenPy", r.Engine));
        Assert.Equal(2, _store.Records.Count);
    }

    [Fact]
    public async Task An_imported_archive_that_was_kept_is_not_listed_again()
    {
        _settings.KeepArchiveAfterExtract = true;
        var queue = await StartQueueAsync();
        Archives.RenPyZip(Path.Combine(_downloads, "Keep.zip"));
        await WaitUntil(() => queue.Items.Count == 1);
        await queue.ImportAsync(queue.Items.ToList());
        Assert.Empty(queue.Items);

        Assert.True(File.Exists(Path.Combine(_downloads, "Keep.zip")));
        Assert.Equal(0, await queue.ScanFolderAsync(_downloads));
        Assert.Empty(queue.Items);
    }

    [Fact]
    public async Task Removing_a_watch_folder_stops_listing_its_files()
    {
        var queue = await StartQueueAsync();
        await queue.RemoveWatchFolderAsync(_downloads);
        Archives.RenPyZip(Path.Combine(_downloads, "late.zip"));
        await Task.Delay(800);
        Assert.Empty(queue.Items);
    }
}

/// <summary>Real .7z (and AES zip) archives made with 7-Zip, when it's installed.</summary>
public class SevenZipArchiveTests : LibraryFixture
{
    private static readonly string SevenZip = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "7-Zip", "7z.exe");
    private readonly string _downloads;

    public SevenZipArchiveTests()
    {
        _downloads = Path.Combine(Path.GetDirectoryName(Sync)!, "Downloads");
        Directory.CreateDirectory(_downloads);
    }

    private string Make(string archiveName, params string[] switches)
    {
        Skip.IfNot(File.Exists(SevenZip), "7-Zip isn't installed");
        var source = Path.Combine(Path.GetDirectoryName(Sync)!, "src-" + Guid.NewGuid().ToString("N"));
        var game = Path.Combine(source, "Seven-1.0-pc");
        Directory.CreateDirectory(Path.Combine(game, "game"));
        Directory.CreateDirectory(Path.Combine(game, "renpy"));
        File.WriteAllText(Path.Combine(game, "Seven.exe"), "MZ");
        File.WriteAllText(Path.Combine(game, "Seven.py"), "");
        File.WriteAllText(Path.Combine(game, "game", "script.rpy"), new string('x', 20_000));

        var archive = Path.Combine(_downloads, archiveName);
        var start = new System.Diagnostics.ProcessStartInfo(SevenZip)
        {
            WorkingDirectory = source,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true
        };
        foreach (var arg in new[] { "a", archive, "Seven-1.0-pc" }.Concat(switches)) start.ArgumentList.Add(arg);
        using var process = System.Diagnostics.Process.Start(start)!;
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
        return archive;
    }

    private ArchiveImporter Importer => new(Library, Settings, RecycleBin) { FreeSpace = _ => long.MaxValue / 2 };

    [SkippableFact]
    public async Task Imports_a_solid_7z()
    {
        var archive = Make("Seven.7z", "-ms=on");
        await Library.StartAsync();

        var result = await Importer.ImportAsync(archive, Library.ReadLater!.Id);

        Assert.Equal("Seven", Path.GetFileName(result.Entry.Path));
        Assert.Equal(VNEngine.RenPy, result.Detection.Engine);
        Assert.Equal(20_000, new FileInfo(Path.Combine(result.Entry.Path, "game", "script.rpy")).Length);
    }

    [SkippableTheory]
    [InlineData("Locked.7z", new[] { "-psecret" })]
    [InlineData("LockedHeaders.7z", new[] { "-psecret", "-mhe=on" })]
    [InlineData("LockedAes.zip", new[] { "-tzip", "-psecret", "-mem=AES256" })]
    [InlineData("LockedClassic.zip", new[] { "-tzip", "-psecret", "-mem=ZipCrypto" })]
    public async Task A_password_protected_archive_needs_attention(string name, string[] switches)
    {
        var archive = Make(name, switches);
        await Library.StartAsync();

        var problem = await Assert.ThrowsAsync<ImportProblemException>(() => Importer.ImportAsync(archive, Library.ReadLater!.Id));
        Assert.Contains("password", problem.Message);
        Assert.Empty(Library.ReadLater!.Entries);
    }
}

internal sealed class FakeImportDialogs : IImportDialogs
{
    public string? Folder { get; set; }
    public string? Archive { get; set; }
    public string? PickFolder(string title, string? initialFolder) => Folder;
    public string? PickArchive(string? initialFolder) => Archive;
}

public class ImportManagerViewModelTests : LibraryFixture
{
    private readonly string _downloads;
    private readonly FakeImportDialogs _dialogs = new();
    private ImportQueue? _queue;

    public ImportManagerViewModelTests()
    {
        _downloads = Path.Combine(Path.GetDirectoryName(Sync)!, "Downloads");
        Directory.CreateDirectory(_downloads);
        Settings.WatchFolders = [_downloads];
    }

    public override void Dispose()
    {
        _queue?.Dispose();
        base.Dispose();
    }

    private async Task<ImportManagerViewModel> StartAsync()
    {
        await Library.StartAsync();
        _queue = new ImportQueue(Library, Settings, new ArchiveImporter(Library, Settings, RecycleBin) { FreeSpace = _ => long.MaxValue / 2 },
            new MemoryImportStore(), new InlineDispatcher(), new ImportWatcher(new FileStability(TimeSpan.FromMilliseconds(100))));
        var vm = new ImportManagerViewModel(_queue, Library, Settings, _dialogs);
        await vm.InitializeAsync();
        return vm;
    }

    private async Task<List<ImportItem>> ListAsync(ImportManagerViewModel vm, params string[] names)
    {
        foreach (var name in names)
            Archives.RenPyZip(Path.Combine(_downloads, name + ".zip"), name + "-1.0-pc", name);
        for (var i = 0; i < 200 && vm.Items.Count < names.Length; i++) await Task.Delay(50);
        Assert.Equal(names.Length, vm.Items.Count);
        return vm.Items.ToList();
    }

    [Fact]
    public async Task Destinations_list_collections_then_new_collection()
    {
        var vm = await StartAsync();
        await Library.CreateCollectionAsync("Alpha");

        Assert.Equal(["Read Later", "Alpha", "+ New collection…"], vm.Destinations.Select(d => d.Name));
        Assert.Equal(Library.ReadLater!.Id, vm.DefaultDestinationId);
    }

    [Fact]
    public async Task Default_destination_is_saved_and_read_later_means_empty()
    {
        var vm = await StartAsync();
        var romance = await Library.CreateCollectionAsync("Romance");

        vm.DefaultDestinationId = romance.Id;
        Assert.Equal(romance.Id, Settings.DefaultDestinationCollectionId);

        vm.DefaultDestinationId = Library.ReadLater!.Id;
        Assert.Null(Settings.DefaultDestinationCollectionId);
    }

    [Fact]
    public async Task Choosing_new_collection_in_a_row_creates_it_and_selects_it()
    {
        var vm = await StartAsync();
        var item = (await ListAsync(vm, "One")).Single();
        var before = item.DestinationId;

        item.DestinationId = DestinationOption.NewCollectionId;
        Assert.Equal(before, item.DestinationId); // back to the old choice while the name is typed
        Assert.True(vm.IsCreatingCollection);

        vm.NewCollectionName = "Read Later";
        Assert.NotNull(vm.NewCollectionError);
        vm.NewCollectionName = "Mystery";
        await vm.CommitNewCollectionCommand.ExecuteAsync(null);

        Assert.False(vm.IsCreatingCollection);
        var mystery = Library.Collections.Single(c => c.Name == "Mystery");
        Assert.Equal(mystery.Id, item.DestinationId);
        Assert.Contains(vm.Destinations, d => d.Id == mystery.Id);
    }

    [Fact]
    public async Task Bulk_set_destination_then_import_selected()
    {
        var vm = await StartAsync();
        var drama = await Library.CreateCollectionAsync("Drama");
        var items = await ListAsync(vm, "One", "Two", "Three");
        items[0].IsSelected = true;
        items[2].IsSelected = true;
        Assert.Equal(2, vm.SelectedCount);

        vm.BulkDestination = vm.Destinations.Single(d => d.Id == drama.Id);
        Assert.Equal(drama.Id, items[0].DestinationId);
        Assert.Equal(drama.Id, items[2].DestinationId);
        Assert.Equal(Library.ReadLater!.Id, items[1].DestinationId);
        Assert.Null(vm.BulkDestination);

        await ((IAsyncRelayCommand)vm.ImportSelectedCommand).ExecuteAsync(null);

        Assert.Equal(2, Library.Collections.Single(c => c.Id == drama.Id).Entries.Count);
        Assert.Equal(items[1].FileName, Assert.Single(vm.Items).FileName);
        Assert.Equal(2, vm.History.Count);
        Assert.Contains("Imported", vm.Message);
        Assert.All(vm.History, row => Assert.Equal("Drama", row.DestinationName));
        Assert.All(vm.History, row => Assert.Equal("Ren'Py", row.Engine));
    }

    [Fact]
    public async Task Bulk_dismiss()
    {
        var vm = await StartAsync();
        var items = await ListAsync(vm, "One", "Two");
        foreach (var item in items) item.IsSelected = true;

        await ((IAsyncRelayCommand)vm.DismissSelectedCommand).ExecuteAsync(null);

        Assert.Empty(vm.Items);
        Assert.Equal(0, vm.SelectedCount);
        Assert.True(File.Exists(Path.Combine(_downloads, "One.zip"))); // dismissing never touches the file
    }

    [Fact]
    public async Task A_watch_folder_inside_the_library_is_refused()
    {
        var vm = await StartAsync();
        _dialogs.Folder = Path.Combine(Sync, "Read Later");

        await ((IAsyncRelayCommand)vm.AddWatchFolderCommand).ExecuteAsync(null);

        Assert.True(vm.MessageIsError);
        Assert.DoesNotContain(Settings.WatchFolders, f => f.StartsWith(Sync, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Adding_a_watch_folder_records_when()
    {
        var vm = await StartAsync();
        var other = Path.Combine(Path.GetDirectoryName(Sync)!, "Other");
        Directory.CreateDirectory(other);
        _dialogs.Folder = other;

        await ((IAsyncRelayCommand)vm.AddWatchFolderCommand).ExecuteAsync(null);

        Assert.Contains(other, vm.WatchFolders);
        Assert.True(Settings.WatchFoldersAddedAt.ContainsKey(other));
        Assert.Contains("+ 1 more", vm.WatchFoldersSummary);
    }
}
