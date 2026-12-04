using ImageViewer_AVN.Services.Steam;
using ImageViewer_AVN.ViewModels.Workspaces.Library;

namespace ImageViewer_AVN.Tests;

// Phase 4: the Steam section of the Library page (read-only rows below the collections) and Steam links in collections.

public class SteamLibraryShellTests : LibraryFixture
{
    private readonly FakeSteam _steam = new();
    private readonly FakeSteamStore _store = new();
    private readonly FakeSteamSettings _steamSettings = new();
    private readonly FakeLauncher _launcher = new();
    private readonly SteamLibraryService _service;
    private string? _registryPath;
    private LibraryShellViewModel? _shell;

    public SteamLibraryShellTests()
    {
        _registryPath = _steam.SteamPath;
        _service = new SteamLibraryService(_steamSettings, _store, _store, Library, new InlineDispatcher(),
            () => _registryPath) { DebounceDelay = TimeSpan.FromMilliseconds(100) };
    }

    public override void Dispose()
    {
        _service.Dispose();
        base.Dispose();
        _steam.Dispose();
    }

    private async Task<LibraryShellViewModel> StartAsync()
    {
        await Library.StartAsync();
        await _service.StartAsync();
        return _shell = new LibraryShellViewModel(Library, _launcher, steam: _service);
    }

    private SteamAppRowViewModel AppRow(long appId) =>
        _shell!.SteamSection.Apps.Concat(_shell.OtherSteam.Apps).Single(a => a.AppId == appId);

    private CollectionRowViewModel Row(string name) => _shell!.Collections.Single(c => c.Name == name);

    private static async Task WaitUntil(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++) await Task.Delay(10);
        Assert.True(condition());
    }

    [Fact]
    public async Task Lists_installed_visual_novels_below_the_collections_and_other_games_collapsed()
    {
        _steam.Install(100, "Clannad");
        _steam.Install(200, "Some Shooter");
        _steam.Install(228980, "Steamworks Common Redistributables");
        _store.CatalogVnApps.Add(100);
        var shell = await StartAsync();

        Assert.True(shell.IsSteamAvailable);
        Assert.Equal([100L], shell.SteamSection.Apps.Select(a => a.AppId));
        Assert.Equal([200L], shell.OtherSteam.Apps.Select(a => a.AppId));

        var rows = shell.Rows.ToList();
        var section = rows.IndexOf(shell.SteamSection);
        Assert.True(section > rows.FindLastIndex(r => r is CollectionRowViewModel or EntryRowViewModel));
        Assert.Contains(AppRow(100), rows);
        Assert.Contains(shell.OtherSteam, rows);
        Assert.DoesNotContain(AppRow(200), rows); // "Other Steam games" starts collapsed

        shell.OtherSteam.IsExpanded = true;
        Assert.Contains(AppRow(200), shell.Rows);
    }

    [Fact]
    public async Task Hides_the_section_when_Steam_is_not_found()
    {
        _registryPath = null;
        var shell = await StartAsync();

        Assert.False(shell.IsSteamAvailable);
        Assert.DoesNotContain(shell.Rows, r => r is SteamSectionRowViewModel or OtherSteamRowViewModel or SteamAppRowViewModel);
    }

    [Fact]
    public async Task Adding_to_a_collection_writes_one_link_and_the_row_says_where()
    {
        _steam.Install(100, "Clannad");
        _store.CatalogVnApps.Add(100);
        MakeCollection("Favorites");
        var shell = await StartAsync();
        var app = AppRow(100);
        Assert.Equal("Add to collection", app.AddToCollectionHeader);

        await shell.AddSteamAppsAsync([100], Row("Read Later"));
        await WaitUntil(() => AppRow(100).IsLinked);
        Assert.Equal("in Read Later", AppRow(100).LinkedText);
        Assert.Equal("Move to", AppRow(100).AddToCollectionHeader);
        Assert.False(shell.CanDropSteamOn(Row("Read Later"), [100]));
        Assert.True(shell.CanDropSteamOn(Row("Favorites"), [100]));

        await shell.AddSteamAppsAsync([100], Row("Favorites"));
        await WaitUntil(() => AppRow(100).LinkedText == "in Favorites");
        Assert.Single(Directory.GetFiles(Sync, "*.url", SearchOption.AllDirectories));
        Assert.True(Directory.Exists(Path.Combine(_steam.SteamPath, "steamapps", "common", "Clannad"))); // Steam untouched
    }

    [Fact]
    public async Task A_link_to_a_game_that_is_not_installed_is_marked_and_offers_install()
    {
        var readLater = MakeCollection("Read Later");
        MakeSteamLink(readLater, "Gone Game", 300);
        _steam.Install(100, "Clannad");
        var shell = await StartAsync();

        var link = shell.Collections.SelectMany(c => c.Entries).Single(e => e.SteamAppId == 300);
        Assert.True(link.IsNotInstalled);
        Assert.False(link.CanShowInExplorer);
        Assert.Contains("not installed", link.KindLabel);
    }

    [Fact]
    public async Task Marking_a_game_as_a_visual_novel_moves_it_into_the_section()
    {
        _steam.Install(200, "Untagged Story");
        var shell = await StartAsync();
        var row = AppRow(200);
        Assert.True(row.CanMarkAsVn);

        row.MarkAsVnCommand.Execute(null);
        await WaitUntil(() => shell.SteamSection.Apps.Any(a => a.AppId == 200));
        Assert.Empty(shell.OtherSteam.Apps);
        Assert.True(_store.Overrides[200]);
        Assert.True(AppRow(200).CanUnmarkAsVn);
    }

    [Fact]
    public async Task Play_asks_Steam_to_start_the_game()
    {
        _steam.Install(100, "Clannad");
        _store.CatalogVnApps.Add(100);
        await StartAsync();

        AppRow(100).PlayCommand.Execute(null);
        await WaitUntil(() => _launcher.LaunchedSteamApps.Contains(100));
    }
}
