using ImageViewer_AVN.Data.Database;
using ImageViewer_AVN.DataModels.Library;
using ImageViewer_AVN.Services.Library;
using ImageViewer_AVN.Services.Steam;
using Microsoft.Data.Sqlite;

namespace ImageViewer_AVN.Tests;

// Phase 4: the Steam library reader, Steam links and ownership. WPF-free, so these also run on Linux
// (ImageViewer_AVN.Core.Tests links this file).

/// <summary>A fake Steam install on disk: steamapps with app manifests, plus extra library folders.</summary>
public sealed class FakeSteam : IDisposable
{
    public FakeSteam()
    {
        Root = Directory.CreateTempSubdirectory("steam-").FullName;
        SteamPath = Path.Combine(Root, "Steam");
        Directory.CreateDirectory(Path.Combine(SteamPath, "steamapps", "common"));
    }

    public string Root { get; }
    public string SteamPath { get; }

    /// <summary>Writes appmanifest_&lt;appid&gt;.acf (and the install folder, when installed).</summary>
    public string Install(long appId, string name, int stateFlags = 4, string? library = null, string? installDir = null,
        bool withExe = true)
    {
        library ??= SteamPath;
        installDir ??= name.Replace(":", "");
        var steamapps = Path.Combine(library, "steamapps");
        Directory.CreateDirectory(steamapps);
        var folder = Path.Combine(steamapps, "common", installDir);
        if ((stateFlags & 4) != 0)
        {
            Directory.CreateDirectory(folder);
            if (withExe) File.WriteAllText(Path.Combine(folder, installDir + ".exe"), "MZ");
        }

        var manifest = Path.Combine(steamapps, $"appmanifest_{appId}.acf");
        File.WriteAllText(manifest, $$"""
            "AppState"
            {
            	"appid"		"{{appId}}"
            	"Universe"		"1"
            	"name"		"{{name}}"
            	"StateFlags"		"{{stateFlags}}"
            	"installdir"		"{{installDir}}"
            	"SizeOnDisk"		"1234"
            }
            """);
        return manifest;
    }

    public void Uninstall(long appId, string? library = null) =>
        File.Delete(Path.Combine(library ?? SteamPath, "steamapps", $"appmanifest_{appId}.acf"));

    /// <summary>A second library folder, listed in libraryfolders.vdf (new format).</summary>
    public string AddLibrary(string name)
    {
        var library = Path.Combine(Root, name);
        Directory.CreateDirectory(Path.Combine(library, "steamapps"));
        var entries = Directory.GetDirectories(Root).Where(d => d != SteamPath).ToList();
        var body = string.Join("\n", entries.Select((d, i) =>
            $"\t\"{i + 1}\"\n\t{{\n\t\t\"path\"\t\t\"{d.Replace("\\", "\\\\")}\"\n\t\t\"label\"\t\t\"\"\n\t}}"));
        File.WriteAllText(Path.Combine(SteamPath, "steamapps", "libraryfolders.vdf"),
            $"\"libraryfolders\"\n{{\n\t\"0\"\n\t{{\n\t\t\"path\"\t\t\"{SteamPath.Replace("\\", "\\\\")}\"\n\t}}\n{body}\n}}\n");
        return library;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}

public sealed class FakeSteamSettings : ISteamSettings
{
    private bool _autoAdd;

    public Task Ready => Task.CompletedTask;
    public bool SteamLibraryEnabled { get; set; } = true;
    public string? SteamPathOverride { get; set; }

    public bool AutoAddNewSteamVns
    {
        get => _autoAdd;
        set
        {
            _autoAdd = value;
            AutoAddEnabledAt = value ? DateTimeOffset.UtcNow : null;
        }
    }

    public DateTimeOffset? AutoAddEnabledAt { get; private set; }
}

/// <summary>In-memory store and catalog.</summary>
public sealed class FakeSteamStore : ISteamLibraryStore, ISteamVnCatalog
{
    public Dictionary<long, bool> Overrides { get; } = [];
    public Dictionary<long, DateTimeOffset> Seen { get; } = [];
    public HashSet<long> CatalogVnApps { get; } = [];
    public Dictionary<long, IReadOnlyList<string>> VndbBySteam { get; } = [];
    public Dictionary<long, string> VndbByF95 { get; } = [];

    public Task<IReadOnlyDictionary<long, bool>> LoadOverridesAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyDictionary<long, bool>>(new Dictionary<long, bool>(Overrides));

    public Task SetOverrideAsync(long appId, bool? isVn, CancellationToken ct = default)
    {
        if (isVn is { } value) Overrides[appId] = value;
        else Overrides.Remove(appId);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyDictionary<long, DateTimeOffset>> LoadSeenAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyDictionary<long, DateTimeOffset>>(new Dictionary<long, DateTimeOffset>(Seen));

    public Task MarkSeenAsync(IReadOnlyCollection<long> appIds, DateTimeOffset at, CancellationToken ct = default)
    {
        foreach (var id in appIds) Seen.TryAdd(id, at);
        return Task.CompletedTask;
    }

    public Task<SteamCatalogSnapshot> LoadAsync(CancellationToken ct = default) =>
        Task.FromResult(new SteamCatalogSnapshot(new HashSet<long>(CatalogVnApps),
            new Dictionary<long, IReadOnlyList<string>>(VndbBySteam), new Dictionary<long, string>(VndbByF95)));
}

public class SteamFilesTests : IDisposable
{
    private readonly FakeSteam _steam = new();

    public void Dispose() => _steam.Dispose();

    [Fact]
    public void Library_folders_include_steam_itself_and_every_listed_library()
    {
        var second = _steam.AddLibrary("Games2");
        var folders = SteamFiles.GetLibraryFolders(_steam.SteamPath);
        Assert.Equal([Path.GetFullPath(_steam.SteamPath), Path.GetFullPath(second)], folders);
    }

    [Fact]
    public void Library_folders_read_the_old_format_and_skip_missing_folders()
    {
        var other = Path.Combine(_steam.Root, "Old");
        Directory.CreateDirectory(other);
        File.WriteAllText(Path.Combine(_steam.SteamPath, "steamapps", "libraryfolders.vdf"),
            $"\"LibraryFolders\"\n{{\n\t\"TimeNextStatsReport\"\t\"123\"\n\t\"1\"\t\"{other.Replace("\\", "\\\\")}\"\n" +
            $"\t\"2\"\t\"{Path.Combine(_steam.Root, "Gone").Replace("\\", "\\\\")}\"\n}}\n");

        var folders = SteamFiles.GetLibraryFolders(_steam.SteamPath);
        Assert.Equal([Path.GetFullPath(_steam.SteamPath), Path.GetFullPath(other)], folders);
    }

    [Fact]
    public void Manifests_give_app_id_name_install_path_and_installed_state()
    {
        _steam.Install(100, "Installed Novel");
        _steam.Install(200, "Updating Novel", stateFlags: 4 | 2 | 1024);
        _steam.Install(300, "Downloading", stateFlags: 2 | 1048576);
        _steam.Install(400, "Uninstalling", stateFlags: 2048);

        var manifests = SteamFiles.ReadManifests(_steam.SteamPath).ToDictionary(m => m.AppId);

        Assert.Equal(4, manifests.Count);
        Assert.Equal("Installed Novel", manifests[100].Name);
        Assert.Equal(Path.Combine(_steam.SteamPath, "steamapps", "common", "Installed Novel"), manifests[100].InstallFolder);
        Assert.Equal(_steam.SteamPath, manifests[100].LibraryFolder);
        Assert.True(manifests[100].IsInstalled);
        Assert.True(manifests[200].IsInstalled); // FullyInstalled is set; an update doesn't remove the game
        Assert.False(manifests[300].IsInstalled);
        Assert.False(manifests[400].IsInstalled);
    }

    [Fact]
    public void Half_written_manifests_are_skipped_and_the_app_id_can_come_from_the_file_name()
    {
        var steamapps = Path.Combine(_steam.SteamPath, "steamapps");
        File.WriteAllText(Path.Combine(steamapps, "appmanifest_500.acf"), "\"AppState\"\n{\n\t\"name\"\t\"Half");
        File.WriteAllText(Path.Combine(steamapps, "appmanifest_600.acf"),
            "\"AppState\"\n{\n\t\"name\"\t\"No Id\"\n\t\"StateFlags\"\t\"4\"\n\t\"installdir\"\t\"NoId\"\n}\n");

        var manifests = SteamFiles.ReadManifests(_steam.SteamPath);

        var only = Assert.Single(manifests);
        Assert.Equal(600, only.AppId);
    }

    [Fact]
    public void Vdf_parser_handles_escapes_comments_and_nesting()
    {
        var root = VdfParser.Parse("// comment\n\"a\" { \"path\" \"C:\\\\Games\\\\x\" \"q\" \"say \\\"hi\\\"\" \"b\" { \"c\" \"1\" } }");
        var a = Assert.IsType<VdfObject>(root.Get("A")); // keys ignore case
        Assert.Equal(@"C:\Games\x", a.GetString("path"));
        Assert.Equal("say \"hi\"", a.GetString("q"));
        Assert.Equal(1, Assert.IsType<VdfObject>(a.Get("b")).GetLong("c"));
    }

    [Theory]
    [InlineData(228980, "Steamworks Common Redistributables", true)]
    [InlineData(1493710, "Proton Experimental", true)]
    [InlineData(2805730, "Proton 9.0", true)]
    [InlineData(1628350, "Steam Linux Runtime 3.0 (sniper)", true)]
    [InlineData(250820, "SteamVR", true)]
    [InlineData(999999, "Steam Linux Runtime - Soldier", true)]
    [InlineData(1100, "Protonic Love Story", false)] // only "Proton " with a space, or exactly "Proton"
    [InlineData(1200, "Doki Doki Literature Club", false)]
    public void Steam_tools_are_recognized(long appId, string name, bool isTool) =>
        Assert.Equal(isTool, SteamAppFilter.IsTool(appId, name));

    [Theory]
    [InlineData("appmanifest_123.acf", true)]
    [InlineData("libraryfolders.vdf", true)]
    [InlineData("appmanifest_123.acf.tmp", false)]
    [InlineData("downloading", false)]
    public void Only_manifests_and_the_library_list_trigger_a_refresh(string name, bool relevant) =>
        Assert.Equal(relevant, SteamLibraryService.IsRelevant(name));
}

public class SteamLibraryServiceTests : IDisposable
{
    private readonly FakeSteam _steam = new();
    private readonly FakeSteamStore _store = new();
    private readonly FakeSteamSettings _steamSettings = new();
    private readonly string _sync;
    private readonly LibraryService _library;
    private string? _registryPath;
    private readonly SteamLibraryService _service;

    public SteamLibraryServiceTests()
    {
        _sync = Path.Combine(Directory.CreateTempSubdirectory("vnlib-").FullName, "Sync");
        _library = new LibraryService(new TestSettings(_sync), new InlineDispatcher(), new FakeRecycleBin());
        _registryPath = _steam.SteamPath;
        _service = new SteamLibraryService(_steamSettings, _store, _store, _library, new InlineDispatcher(),
            () => _registryPath) { DebounceDelay = TimeSpan.FromMilliseconds(100) };
    }

    public void Dispose()
    {
        _service.Dispose();
        _library.Dispose();
        _steam.Dispose();
        try
        {
            Directory.Delete(Path.GetDirectoryName(_sync)!, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private async Task StartAsync()
    {
        await _library.StartAsync();
        await _service.StartAsync();
    }

    private SteamApp App(long appId) => _service.Apps.Single(a => a.AppId == appId);

    private LibraryCollection ReadLater => _library.ReadLater!;

    [Fact]
    public async Task Without_steam_nothing_is_listed_and_the_section_is_unavailable()
    {
        _registryPath = null;
        await StartAsync();
        Assert.False(_service.IsAvailable);
        Assert.Empty(_service.Apps);
    }

    [Fact]
    public async Task Turning_the_steam_library_off_hides_everything_but_keeps_links()
    {
        _steam.Install(100, "A Novel");
        _store.CatalogVnApps.Add(100);
        await StartAsync();
        await _service.AddToCollectionAsync(100, ReadLater.Id);

        _steamSettings.SteamLibraryEnabled = false;
        await _service.ApplySettingsAsync();

        Assert.False(_service.IsAvailable);
        Assert.Empty(_service.Apps);
        Assert.Single(ReadLater.Entries, e => e.Kind == LibraryEntryKind.SteamLink && e.SteamAppId == 100);
    }

    [Fact]
    public async Task The_path_override_wins_over_the_registry()
    {
        _registryPath = Path.Combine(_steam.Root, "Nowhere");
        _steamSettings.SteamPathOverride = _steam.SteamPath;
        _steam.Install(100, "A Novel");
        await StartAsync();
        Assert.True(_service.IsAvailable);
        Assert.Equal(Path.GetFullPath(_steam.SteamPath), _service.SteamPath);
        Assert.Single(_service.Apps);
    }

    [Fact]
    public async Task Lists_installed_apps_from_every_library_without_tools_or_unfinished_installs()
    {
        var second = _steam.AddLibrary("Games2");
        _steam.Install(100, "Novel One");
        _steam.Install(200, "Novel Two", library: second);
        _steam.Install(228980, "Steamworks Common Redistributables");
        _steam.Install(300, "Still Downloading", stateFlags: 1048576);
        await StartAsync();

        Assert.True(_service.IsAvailable);
        Assert.Equal([100L, 200L], _service.Apps.Select(a => a.AppId).OrderBy(id => id));
        Assert.Equal(Path.Combine(second, "steamapps", "common", "Novel Two"), App(200).InstallFolder);
    }

    [Fact]
    public async Task Catalog_matches_are_visual_novels_and_the_user_can_mark_and_unmark()
    {
        _steam.Install(100, "Catalog Novel");
        _steam.Install(200, "Shooter");
        _store.CatalogVnApps.Add(100);
        await StartAsync();

        Assert.True(App(100).IsVn);
        Assert.False(App(200).IsVn);

        await _service.SetIsVnAsync(200, true);
        await _service.SetIsVnAsync(100, false);
        Assert.True(App(200).IsVn);
        Assert.False(App(100).IsVn);
        Assert.Equal(new Dictionary<long, bool> { [200] = true, [100] = false }, _store.Overrides);

        await _service.SetIsVnAsync(100, null); // back to the catalog's answer
        Assert.True(App(100).IsVn);
    }

    [Fact]
    public async Task Overrides_persist_across_restarts()
    {
        _steam.Install(200, "Unmatched Novel");
        _store.Overrides[200] = true;
        await StartAsync();
        Assert.True(App(200).IsVn);
    }

    [Fact]
    public async Task Linking_an_app_makes_it_a_visual_novel_and_writes_a_steam_link_with_icon()
    {
        _steam.Install(200, "Unmatched Novel");
        await StartAsync();
        Assert.False(App(200).IsVn);

        var entry = await _service.AddToCollectionAsync(200, ReadLater.Id);

        Assert.True(App(200).IsVn);
        Assert.True(App(200).IsLinked);
        Assert.Equal(LibraryEntryKind.SteamLink, entry.Kind);
        Assert.Equal(Path.Combine(ReadLater.Path, "Unmatched Novel.url"), entry.Path);

        var shortcut = InternetShortcut.TryRead(entry.Path)!;
        Assert.Equal("steam://rungameid/200", shortcut.Url);
        Assert.Equal(entry.Id, shortcut.LibraryId);
        Assert.Equal(Path.Combine(App(200).InstallFolder, "Unmatched Novel.exe"),
            shortcut.GetValue(InternetShortcut.ShortcutSection, "IconFile"));
    }

    [Fact]
    public async Task An_app_is_linked_in_one_collection_only_and_adding_again_moves_the_link()
    {
        _steam.Install(100, "A Novel");
        await StartAsync();
        var favorites = await _library.CreateCollectionAsync("Favorites");

        var first = await _service.AddToCollectionAsync(100, ReadLater.Id);
        var moved = await _service.AddToCollectionAsync(100, favorites.Id);

        Assert.Equal(first.Id, moved.Id);
        Assert.DoesNotContain(ReadLater.Entries, e => e.SteamAppId == 100);
        Assert.Single(favorites.Entries, e => e.SteamAppId == 100);
        Assert.Single(Directory.GetFiles(_sync, "*.url", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Link_file_names_are_sanitized()
    {
        _steam.Install(100, "Fate/stay night: Remastered?", installDir: "Fate");
        await StartAsync();
        var entry = await _service.AddToCollectionAsync(100, ReadLater.Id);
        Assert.Equal("Fate - stay night - Remastered.url", Path.GetFileName(entry.Path));
    }

    [Fact]
    public async Task Linking_and_removing_never_touch_the_steam_install()
    {
        _steam.Install(100, "A Novel");
        await StartAsync();
        var before = Snapshot(_steam.Root);

        var entry = await _service.AddToCollectionAsync(100, ReadLater.Id);
        await _library.MoveEntryAsync(entry.Id, (await _library.CreateCollectionAsync("Favorites")).Id);
        await _library.RemoveSteamLinkAsync(entry.Id);

        Assert.Equal(before, Snapshot(_steam.Root));
    }

    private static List<(string, long, DateTime)> Snapshot(string root) =>
        Directory.GetFiles(root, "*", SearchOption.AllDirectories)
            .Select(f => (f, new FileInfo(f).Length, File.GetLastWriteTimeUtc(f)))
            .OrderBy(t => t.f, StringComparer.Ordinal)
            .ToList();

    [Fact]
    public async Task Installs_and_uninstalls_show_up_without_a_restart()
    {
        _steam.Install(100, "A Novel");
        await StartAsync();

        _steam.Install(200, "Another Novel");
        await WaitUntil(() => _service.Apps.Any(a => a.AppId == 200));

        _steam.Uninstall(100);
        await WaitUntil(() => _service.Apps.All(a => a.AppId != 100));
    }

    [Fact]
    public async Task Refresh_reads_steam_again()
    {
        await StartAsync();
        _service.Dispose(); // no watcher: only a manual refresh can see the new install
        _steam.Install(100, "A Novel");
        Assert.Empty(_service.Apps);

        using var fresh = new SteamLibraryService(_steamSettings, _store, _store, _library, new InlineDispatcher(), () => _registryPath);
        await fresh.StartAsync();
        _steam.Install(200, "Another Novel");
        await fresh.RefreshAsync();
        Assert.Equal([100L, 200L], fresh.Apps.Select(a => a.AppId).OrderBy(id => id));
    }

    [Fact]
    public async Task Auto_add_puts_only_installs_first_seen_after_it_was_turned_on_in_the_default_collection()
    {
        _steam.Install(100, "Installed Before");
        _store.CatalogVnApps.UnionWith([100, 200, 300]);
        await StartAsync();

        _steamSettings.AutoAddNewSteamVns = true;
        await _service.RefreshAsync();
        Assert.Empty(ReadLater.Entries); // already installed when auto-add was turned on

        _steam.Install(200, "New Novel");
        _steam.Install(400, "New Shooter"); // not a visual novel: never added
        await _service.RefreshAsync();
        var added = Assert.Single(ReadLater.Entries);
        Assert.Equal(200, added.SteamAppId);

        // Removing the link is respected: the app isn't added again.
        await _library.RemoveSteamLinkAsync(added.Id);
        await _service.RefreshAsync();
        Assert.Empty(ReadLater.Entries);
    }

    [Fact]
    public async Task Auto_add_is_off_by_default()
    {
        _store.CatalogVnApps.UnionWith([100, 200]);
        _steam.Install(100, "Installed Before");
        await StartAsync();
        _steam.Install(200, "New Novel");
        await _service.RefreshAsync();
        Assert.Empty(ReadLater.Entries);
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        var until = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (!condition())
        {
            if (DateTime.UtcNow > until) Assert.Fail("Timed out waiting for the Steam library to update.");
            await Task.Delay(50);
        }
    }
}

public class VnOwnershipTests : IDisposable
{
    private readonly FakeSteam _steam = new();
    private readonly FakeSteamStore _store = new();
    private readonly string _sync;
    private readonly LibraryService _library;
    private readonly SteamLibraryService _steamLibrary;
    private readonly VnOwnershipService _ownership;

    public VnOwnershipTests()
    {
        _sync = Path.Combine(Directory.CreateTempSubdirectory("vnlib-").FullName, "Sync");
        _library = new LibraryService(new TestSettings(_sync), new InlineDispatcher(), new FakeRecycleBin());
        _steamLibrary = new SteamLibraryService(new FakeSteamSettings(), _store, _store, _library, new InlineDispatcher(),
            () => _steam.SteamPath);
        _ownership = new VnOwnershipService(_library, _steamLibrary);
    }

    public void Dispose()
    {
        _steamLibrary.Dispose();
        _library.Dispose();
        _steam.Dispose();
        try
        {
            Directory.Delete(Path.GetDirectoryName(_sync)!, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private async Task StartAsync()
    {
        await _library.StartAsync();
        await _steamLibrary.StartAsync();
    }

    private void AddLocalVn(string collectionPath, string title, VnSourceIds? ids)
    {
        var folder = Path.Combine(collectionPath, title);
        Directory.CreateDirectory(folder);
        LibraryJson.Write(Path.Combine(folder, VnSidecar.FileName),
            new VnSidecar { Id = Guid.NewGuid(), Title = title, SourceIds = ids ?? new VnSourceIds() });
    }

    [Fact]
    public async Task A_local_visual_novel_is_owned_by_any_of_its_source_ids()
    {
        await StartAsync();
        AddLocalVn(_library.ReadLater!.Path, "Some Novel", new VnSourceIds { Vndb = "v17", F95 = 555 });
        await _library.RescanAsync();

        var byVndb = _ownership.GetOwnership(new VnSourceIds { Vndb = "V17" });
        Assert.True(byVndb.IsOwned);
        Assert.True(byVndb.HasLocalCopy);
        Assert.Equal(["Read Later"], byVndb.Locations);
        Assert.Equal("In library: Read Later", byVndb.Description);

        Assert.True(_ownership.GetOwnership(VnKey.F95(555)).IsOwned);
        Assert.False(_ownership.GetOwnership(new VnSourceIds { Vndb = "v18" }).IsOwned);
        Assert.Equal("", _ownership.GetOwnership(new VnSourceIds { Vndb = "v18" }).Description);
    }

    [Fact]
    public async Task An_installed_steam_app_is_owned_with_or_without_a_link()
    {
        _steam.Install(100, "Steam Novel");
        await StartAsync();

        var installed = _ownership.GetOwnership(VnKey.Steam(100));
        Assert.True(installed.IsOwned);
        Assert.Equal(["Steam"], installed.Locations);
        Assert.Equal("Installed on Steam", installed.Description);

        var favorites = await _library.CreateCollectionAsync("Favorites");
        await _steamLibrary.AddToCollectionAsync(100, favorites.Id);

        var linked = _ownership.GetOwnership(new VnSourceIds { Steam = 100 });
        Assert.Equal(["Favorites", "Steam"], linked.Locations);
        Assert.Equal("Installed on Steam, in: Favorites", linked.Description);
    }

    [Fact]
    public async Task A_link_to_an_app_that_isnt_installed_is_not_owned()
    {
        _steam.Install(100, "Steam Novel");
        await StartAsync();
        await _steamLibrary.AddToCollectionAsync(100, _library.ReadLater!.Id);

        _steam.Uninstall(100);
        await _steamLibrary.RefreshAsync();

        Assert.Single(_library.ReadLater.Entries); // the link stays
        Assert.False(_ownership.GetOwnership(VnKey.Steam(100)).IsOwned);
    }

    [Fact]
    public async Task Catalog_links_match_one_visual_novel_across_its_ids()
    {
        _store.VndbBySteam[100] = ["v17"];
        _store.VndbByF95[555] = "v17";
        _store.VndbByF95[777] = "v42";
        _steam.Install(100, "Steam Novel");
        await StartAsync();
        AddLocalVn(_library.ReadLater!.Path, "Local Novel", new VnSourceIds { Vndb = "v42" });
        await _library.RescanAsync();

        // A store card that only knows the VNDB id, or the F95zone thread, still sees the Steam install.
        Assert.True(_ownership.GetOwnership(new VnSourceIds { Vndb = "v17" }).IsInstalledOnSteam);
        Assert.True(_ownership.GetOwnership(VnKey.F95(555)).IsInstalledOnSteam);
        // And a local copy known by its VNDB id is found from its F95zone thread.
        Assert.True(_ownership.GetOwnership(VnKey.F95(777)).HasLocalCopy);
        Assert.False(_ownership.GetOwnership(VnKey.F95(778)).IsOwned);
    }

    [Fact]
    public async Task Owning_both_ways_lists_every_location()
    {
        _steam.Install(100, "Steam Novel");
        await StartAsync();
        AddLocalVn(_library.ReadLater!.Path, "Local Copy", new VnSourceIds { Steam = 100 });
        await _library.RescanAsync();

        var ownership = _ownership.GetOwnership(VnKey.Steam(100));
        Assert.True(ownership.HasLocalCopy);
        Assert.True(ownership.IsInstalledOnSteam);
        Assert.Equal("In library: Read Later. Also installed on Steam", ownership.Description);
    }

    [Fact]
    public async Task Changes_are_announced()
    {
        await StartAsync();
        var raised = 0;
        _ownership.Changed += (_, _) => raised++;

        _steam.Install(100, "Steam Novel");
        await _steamLibrary.RefreshAsync();

        Assert.True(raised > 0);
        Assert.True(_ownership.GetOwnership(VnKey.Steam(100)).IsOwned);
    }
}

public class SqliteSteamLibraryStoreTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("steamdb-").FullName;
    private readonly SqliteConnectionFactory _factory;
    private readonly SqliteSteamLibraryStore _store;

    public SqliteSteamLibraryStoreTests()
    {
        _factory = new SqliteConnectionFactory($"Data Source={Path.Combine(_folder, "test.db")};Pooling=False");
        _store = new SqliteSteamLibraryStore(_factory);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public async Task Overrides_are_saved_changed_and_removed()
    {
        await _store.SetOverrideAsync(100, true);
        await _store.SetOverrideAsync(200, false);
        await _store.SetOverrideAsync(100, false);
        await _store.SetOverrideAsync(300, true);
        await _store.SetOverrideAsync(300, null);

        Assert.Equal(new Dictionary<long, bool> { [100] = false, [200] = false }, await _store.LoadOverridesAsync());
    }

    [Fact]
    public async Task Seen_apps_keep_their_first_time()
    {
        var first = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        await _store.MarkSeenAsync([100, 200], first);
        await _store.MarkSeenAsync([200, 300], first.AddDays(1));

        var seen = await _store.LoadSeenAsync();
        Assert.Equal(first, seen[100]);
        Assert.Equal(first, seen[200]);
        Assert.Equal(first.AddDays(1), seen[300]);
    }

    [Fact]
    public async Task The_catalog_snapshot_reads_steam_and_vndb_links()
    {
        var db = await _factory.CreateOpenConnectionAsync();
        await using (var cmd = db.CreateCommand())
        {
            cmd.CommandText = """
                INSERT INTO VndbVisualNovels (VnId, NumericId, Title, SyncedAtUtc) VALUES ('v17', 17, 'X', 'now'), ('v42', 42, 'Y', 'now');
                INSERT INTO SteamGames (AppId, Title, NormTitle, VnId, SyncedAtUtc) VALUES (100, 'A', 'a', 'v17', 'now'), (101, 'B', 'b', NULL, 'now');
                INSERT INTO VndbSteamLinks (VnId, AppId) VALUES ('v42', 200), ('v17', 100);
                INSERT INTO F95Games (ThreadId, Title, NormTitle, VnId, SyncedAtUtc) VALUES (555, 'A', 'a', 'v17', 'now'), (556, 'C', 'c', NULL, 'now');
                """;
            await cmd.ExecuteNonQueryAsync();
        }

        var snapshot = await _store.LoadAsync();

        Assert.Equal([100L, 101L, 200L], snapshot.VnAppIds.OrderBy(id => id));
        Assert.Equal(["v17"], snapshot.VndbBySteamApp[100]); // listed once although both tables say so
        Assert.Equal(["v42"], snapshot.VndbBySteamApp[200]);
        Assert.False(snapshot.VndbBySteamApp.ContainsKey(101));
        Assert.Equal("v17", snapshot.VndbByF95Thread[555]);
        Assert.False(snapshot.VndbByF95Thread.ContainsKey(556));
    }
}
