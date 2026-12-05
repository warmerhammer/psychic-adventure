using System.IO;
using ImageViewer_AVN.DataModels.Browser.Store;
using ImageViewer_AVN.DataModels.Library;
using ImageViewer_AVN.Services.Import;
using ImageViewer_AVN.Services.Library;
using ImageViewer_AVN.ViewModels.Workspaces.Browser;
using ImageViewer_AVN.ViewModels.Workspaces.ImportManager;

namespace ImageViewer_AVN.Tests;

// Phase 6: linking a local visual novel to a title (an accepted import match or "Link to a title…"), the Import
// Manager's match chips, and the title picker. Windows only (library fixture, WPF view models).

public class LinkToTitleTests : LibraryFixture
{
    [Fact]
    public async Task Writes_the_title_and_ids_into_the_sidecar_and_keeps_the_folder()
    {
        var folder = MakeVn(MakeCollection("Read Later"), "BeingADik-0.9.1-pc");
        await Library.StartAsync();
        var entry = Entry("BeingADik"); // the title guessed from the folder name (LibraryNames.GuessTitle)

        await Library.LinkToTitleAsync(entry.Id, "Being a DIK", new VnSourceIds { Vndb = "v10", F95 = 301 });

        Assert.True(Directory.Exists(folder)); // the folder isn't renamed
        var sidecar = LibraryJson.TryRead<VnSidecar>(Path.Combine(folder, VnSidecar.FileName));
        Assert.NotNull(sidecar);
        Assert.Equal(entry.Id, sidecar.Id);
        Assert.Equal("Being a DIK", sidecar.Title);
        Assert.Equal("v10", sidecar.SourceIds.Vndb);
        Assert.Equal(301, sidecar.SourceIds.F95);
        Assert.Equal("Being a DIK", Library.FindEntry(entry.Id)?.Title);
    }

    [Fact]
    public async Task Relinking_replaces_the_old_ids()
    {
        MakeVn(MakeCollection("Read Later"), "Game");
        await Library.StartAsync();
        var id = Entry("Game").Id;

        await Library.LinkToTitleAsync(id, "Wrong", new VnSourceIds { Vndb = "v1", Steam = 5 });
        await Library.LinkToTitleAsync(id, "Right", new VnSourceIds { F95 = 9 });

        var sidecar = Library.FindEntry(id)?.Sidecar;
        Assert.NotNull(sidecar);
        Assert.Null(sidecar.SourceIds.Vndb);
        Assert.Null(sidecar.SourceIds.Steam);
        Assert.Equal(9, sidecar.SourceIds.F95);
    }

    [Fact]
    public async Task A_steam_link_cant_be_linked()
    {
        MakeSteamLink(MakeCollection("Read Later"), "Steam VN", 5);
        await Library.StartAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Library.LinkToTitleAsync(Entry("Steam VN").Id, "X", new VnSourceIds()));
    }
}

internal sealed class MemoryWishlist : IWishlistService
{
    public List<WishlistEntry> Entries { get; } = [];

    public Task<IReadOnlyList<WishlistEntry>> ListAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<WishlistEntry>>(Entries.ToList());

    public Task<bool> ContainsAsync(VnKey vn, CancellationToken ct = default) => Task.FromResult(Entries.Any(e => e.Vn == vn));

    public Task AddAsync(WishlistEntry entry, CancellationToken ct = default)
    {
        Entries.Add(entry);
        Changed?.Invoke(this, entry.Vn);
        return Task.CompletedTask;
    }

    public Task RemoveAsync(VnKey vn, CancellationToken ct = default)
    {
        Entries.RemoveAll(e => e.Vn == vn);
        Changed?.Invoke(this, vn);
        return Task.CompletedTask;
    }

    public event EventHandler<VnKey>? Changed;
}

internal sealed class FakeTitlePicker : IVnTitlePicker
{
    public TitleMatch? Answer { get; set; }
    public (string Heading, string Query)? Asked { get; private set; }

    public TitleMatch? Pick(string heading, string initialQuery)
    {
        Asked = (heading, initialQuery);
        return Answer;
    }
}

// The Import Manager's New tab: suggestions, Accept / Change / Clear, and what an import with a confirmed match writes.
public class ImportMatchingQueueTests : LibraryFixture
{
    private static readonly WishlistEntry Dik = new(VnKey.Vndb("v10"), "Being a DIK", null,
        new VnSourceIds { Vndb = "v10", F95 = 301 }, DateTimeOffset.UtcNow.AddDays(-2));

    private readonly string _downloads;
    private readonly MemoryWishlist _wishlist = new();
    private readonly MemoryImportStore _store = new();
    private readonly FakeImportDialogs _dialogs = new();
    private readonly FakeTitlePicker _picker = new();
    private ImportQueue? _queue;

    public ImportMatchingQueueTests()
    {
        _downloads = Path.Combine(Path.GetDirectoryName(Sync)!, "Downloads");
        Directory.CreateDirectory(_downloads);
        Settings.WatchFolders = [_downloads];
        _wishlist.Entries.Add(Dik);
    }

    public override void Dispose()
    {
        _queue?.Dispose();
        base.Dispose();
    }

    private async Task<(ImportManagerViewModel Vm, ImportItem Item)> ListAsync(string fileName)
    {
        await Library.StartAsync();
        _queue = new ImportQueue(Library, Settings, new ArchiveImporter(Library, Settings, RecycleBin) { FreeSpace = _ => long.MaxValue / 2 },
            _store, new InlineDispatcher(), new ImportWatcher(new FileStability(TimeSpan.FromMilliseconds(100))),
            matcher: new DownloadMatcher(_wishlist, null));
        var vm = new ImportManagerViewModel(_queue, Library, Settings, _dialogs, titlePicker: _picker);
        await vm.InitializeAsync();

        Archives.RenPyZip(Path.Combine(_downloads, fileName), "BeingADik-0.9.1-pc", "BeingADik");
        for (var i = 0; i < 200 && (vm.Items.Count == 0 || vm.Items[0].IsMatching); i++) await Task.Delay(50);
        return (vm, Assert.Single(vm.Items));
    }

    private VnSidecar? SidecarOf(LibraryEntry entry) => LibraryJson.TryRead<VnSidecar>(Path.Combine(entry.Path, VnSidecar.FileName));

    [Fact]
    public async Task A_wishlisted_download_is_suggested_but_not_linked_until_accepted()
    {
        var (_, item) = await ListAsync("BeingADik-0.9.1-pc.zip");

        Assert.Equal("Wishlist: Being a DIK", item.MatchText);
        Assert.True(item.HasSuggestion);
        Assert.Null(item.Match);

        await _queue!.ImportAsync([item]); // not accepted: imported as-is
        var entry = Assert.Single(Library.ReadLater!.Entries);
        Assert.Null(SidecarOf(entry)?.SourceIds.Vndb);
        Assert.Null(Assert.Single(_store.Records).Note);
        Assert.Single(_wishlist.Entries);
    }

    [Fact]
    public async Task An_accepted_match_is_written_on_import_and_the_wishlist_keeps_the_entry()
    {
        var (vm, item) = await ListAsync("BeingADik-0.9.1-pc.zip");

        vm.AcceptMatchCommand.Execute(item);
        Assert.True(item.HasMatch);
        await _queue!.ImportAsync([item]);

        var entry = Assert.Single(Library.ReadLater!.Entries);
        var sidecar = SidecarOf(entry);
        Assert.Equal("Being a DIK", sidecar?.Title);
        Assert.Equal("v10", sidecar?.SourceIds.Vndb);
        Assert.Equal(301, sidecar?.SourceIds.F95);
        var record = Assert.Single(_store.Records);
        Assert.Equal("Matched wishlist entry: Being a DIK", record.Note);
        Assert.Equal(Dik, Assert.Single(_wishlist.Entries)); // never removed or changed
        Assert.Equal("Matched wishlist entry: Being a DIK", Assert.Single(vm.History).Note);
    }

    [Fact]
    public async Task Change_uses_the_picked_title_and_clear_drops_it()
    {
        var (vm, item) = await ListAsync("BeingADik-0.9.1-pc.zip");
        _picker.Answer = new TitleMatch(VnKey.F95(77), "Another Story", new VnSourceIds { F95 = 77 }, MatchSource.Catalog);

        vm.ChangeMatchCommand.Execute(item);
        Assert.Equal(("BeingADik-0.9.1-pc.zip", "Being a DIK"), _picker.Asked);
        Assert.Equal("Catalog: Another Story", item.MatchText);
        Assert.True(item.HasMatch);

        vm.ClearMatchCommand.Execute(item);
        Assert.Null(item.MatchText);
        Assert.True(item.CanLink);
    }

    [Fact]
    public async Task Cancelling_the_picker_changes_nothing()
    {
        var (vm, item) = await ListAsync("BeingADik-0.9.1-pc.zip");
        _picker.Answer = null;

        vm.ChangeMatchCommand.Execute(item);

        Assert.True(item.HasSuggestion);
        Assert.Null(item.Match);
    }
}

// The title picker's wishlist filter and what a picked card links to.
public class VnTitlePickerViewModelTests
{
    private static WishlistEntry Entry(string title, long f95) =>
        new(VnKey.F95(f95), title, null, new VnSourceIds { F95 = f95 }, DateTimeOffset.UtcNow);

    [Fact]
    public void The_wishlist_is_filtered_by_the_search_best_first()
    {
        var entries = new[] { Entry("Eternum", 1), Entry("Being a DIK", 2), Entry("Away From Home", 3) };

        Assert.Equal(3, VnTitlePickerViewModel.FilterWishlist(entries, "").Count());
        Assert.Equal(["Being a DIK"], VnTitlePickerViewModel.FilterWishlist(entries, "Being A Dik").Select(e => e.Title));
        Assert.Equal(["Away From Home"], VnTitlePickerViewModel.FilterWishlist(entries, "away").Select(e => e.Title));
        Assert.Empty(VnTitlePickerViewModel.FilterWishlist(entries, "Lust Academy"));
    }

    [Fact]
    public void A_wishlist_card_links_to_the_entry_with_the_cards_extra_ids()
    {
        var card = new VnStoreItem { Title = "Being a DIK (catalog)", VndbId = "v10", F95ThreadId = 2, SteamAppId = 9 };
        var match = VnTitlePickerViewModel.MatchFor(card, Entry("Being a DIK", 2));

        Assert.NotNull(match);
        Assert.Equal(MatchSource.Wishlist, match.Source);
        Assert.Equal("Being a DIK", match.Title);
        Assert.Equal(VnKey.F95(2), match.Key);
        Assert.Equal("v10", match.SourceIds.Vndb);
        Assert.Equal(9, match.SourceIds.Steam);
    }

    [Fact]
    public void A_catalog_card_links_to_itself_and_one_without_ids_to_nothing()
    {
        var match = VnTitlePickerViewModel.MatchFor(new VnStoreItem { Title = "Eternum", VndbId = "v11" }, null);
        Assert.Equal("Catalog: Eternum", match?.ChipText);
        Assert.Equal("v11", match?.SourceIds.Vndb);

        Assert.Null(VnTitlePickerViewModel.MatchFor(new VnStoreItem { Title = "Nothing" }, null));
    }
}
