using ImageViewer_AVN.DataModels.Browser.Store;
using ImageViewer_AVN.DataModels.Library;
using ImageViewer_AVN.Services.Library;
using ImageViewer_AVN.ViewModels.Workspaces.Browser;

namespace ImageViewer_AVN.Tests;

// Phase 5: the card actions (Get, wishlist toggle) and the details page's view model, without the app's container.
// Windows only (the view models live in the WPF project).

public class VnCardActionsTests : DatabaseFixture
{
    private static VnStoreItem Card(string? vndb = "v17", long? f95 = 42, long? steam = null) =>
        new() { Title = "Sample VN", Thumbnail = "https://img.example/c.jpg", VndbId = vndb, F95ThreadId = f95, SteamAppId = steam };

    [Fact]
    public async Task Toggling_adds_and_removes_the_card_and_marks_it()
    {
        var wishlist = new SqliteWishlistService(NewFactory());
        var actions = new VnCardActions(new VnLinks(null), wishlist);
        var card = Card();

        await actions.ToggleWishlistAsync(card);
        Assert.True(card.IsOnWishlist);
        var entry = Assert.Single(await wishlist.ListAsync());
        Assert.Equal("v17", entry.Vn.Value);
        Assert.Equal(42, entry.SourceIds.F95);
        Assert.Equal("https://img.example/c.jpg", entry.CoverUrl);

        await actions.ToggleWishlistAsync(card);
        Assert.False(card.IsOnWishlist);
        Assert.Empty(await wishlist.ListAsync());
    }

    [Fact]
    public async Task Fetched_cards_are_marked_from_the_stored_wishlist()
    {
        var wishlist = new SqliteWishlistService(NewFactory());
        await wishlist.AddAsync(new WishlistEntry(VnKey.F95(99), "Saved", null, new VnSourceIds { F95 = 99 },
            DateTimeOffset.UtcNow));
        var saved = Card(vndb: null, f95: 99);
        var other = Card(vndb: "v5", f95: null);

        await new VnCardActions(new VnLinks(null), wishlist).MarkWishlistedAsync([saved, other]);

        Assert.True(saved.IsOnWishlist);
        Assert.False(other.IsOnWishlist);
    }

    [Fact]
    public async Task A_card_without_any_id_is_never_added()
    {
        var wishlist = new SqliteWishlistService(NewFactory());
        var card = Card(vndb: null, f95: null);

        await new VnCardActions(new VnLinks(null), wishlist).ToggleWishlistAsync(card);

        Assert.False(card.IsOnWishlist);
        Assert.Empty(await wishlist.ListAsync());
    }
}

public class VnDetailsViewModelTests
{
    [Theory]
    [InlineData("https://store.steampowered.com/app/1/", LinkKind.Steam, "Steam", true)]
    [InlineData("https://dev.itch.io/game", LinkKind.Itch, "itch.io", true)]
    [InlineData("https://www.patreon.com/dev", LinkKind.Patreon, "Patreon", true)]
    [InlineData("https://www.dlsite.com/work/1", LinkKind.Store, "dlsite.com", false)]
    [InlineData("https://f95zone.to/threads/42/", LinkKind.F95Thread, "F95zone thread", false)]
    [InlineData("https://vndb.org/v17", LinkKind.Reference, "VNDB", false)]
    public void Source_rows_are_labelled_by_kind(string url, LinkKind kind, string label, bool official)
    {
        var row = VnDetailsViewModel.ToRow(new Uri(url), kind);
        Assert.Equal(label, row.Label);
        Assert.Equal(official, row.IsOfficial);
        Assert.DoesNotContain("www.", row.Host);
    }

    [Fact]
    public async Task Without_store_links_the_sources_are_the_thread_then_VNDB()
    {
        // No app container in tests: the page falls back to the links it can build itself.
        var vm = new VnDetailsViewModel(new VnStoreItem { Title = "T", VndbId = "v17", F95ThreadId = 42 });
        await vm.AttachAsync();

        Assert.False(vm.IsLoadingSources);
        Assert.Equal(["F95zone thread", "VNDB"], vm.Sources.Select(s => s.Label));
        Assert.Equal("https://f95zone.to/threads/42/", vm.Sources[0].Url.AbsoluteUri);
        await vm.DetachAsync();
    }

    [Fact]
    public void Five_empty_stars_until_rated()
    {
        var vm = new VnDetailsViewModel(new VnStoreItem { Title = "T", VndbId = "v17" });
        Assert.Equal([1, 2, 3, 4, 5], vm.RatingStars.Select(s => s.Value));
        Assert.All(vm.RatingStars, s => Assert.False(s.IsFilled));
        Assert.Equal("Not rated yet", vm.RatingText);
    }

    [Fact]
    public void Review_rows_show_stars_out_of_five()
    {
        var row = new VnReviewRow("SampleReader_01", 3, "Sample review: fine.", true, DateTimeOffset.UtcNow);
        Assert.Equal("★★★☆☆", row.Stars);
    }
}

// Phase 6: the Wishlist page's search, "Hide VNs I already have" and sort.
public class WishlistViewModelTests
{
    private static WishlistRow Row(string title, int daysAgo, bool owned = false, string developer = "")
    {
        var entry = new WishlistEntry(VnKey.F95(title.Length * 100 + daysAgo), title, null,
            new VnSourceIds { F95 = title.Length * 100 + daysAgo }, DateTimeOffset.UtcNow.AddDays(-daysAgo));
        return new WishlistRow(entry, new VnStoreItem { Title = title, Developer = developer }) { IsOwned = owned };
    }

    private static readonly WishlistRow[] Rows =
    [
        Row("Eternum", 3, owned: true),
        Row("Being a DIK", 1, developer: "DrPinkCake"),
        Row("Away From Home", 2)
    ];

    private static IEnumerable<string> Titles(string search = "", bool hideOwned = false, string sort = "added") =>
        WishlistViewModel.Arrange(Rows, search, hideOwned, sort).Select(r => r.Entry.Title);

    [Fact]
    public void Newest_first_by_default() =>
        Assert.Equal(["Being a DIK", "Away From Home", "Eternum"], Titles());

    [Fact]
    public void Sorts_by_title_and_owned_first()
    {
        Assert.Equal(["Away From Home", "Being a DIK", "Eternum"], Titles(sort: "title"));
        Assert.Equal(["Eternum", "Being a DIK", "Away From Home"], Titles(sort: "owned"));
    }

    [Fact]
    public void Hides_owned_only_when_asked()
    {
        Assert.Contains("Eternum", Titles());
        Assert.DoesNotContain("Eternum", Titles(hideOwned: true));
    }

    [Fact]
    public void Searches_titles_and_developers()
    {
        Assert.Equal(["Away From Home"], Titles("away"));
        Assert.Equal(["Being a DIK"], Titles("pinkcake"));
    }

    [Fact]
    public void An_entry_maps_to_its_catalog_card_VNDB_first()
    {
        Assert.Equal("v17", WishlistViewModel.CardKeyOf(new VnSourceIds { Vndb = "V17", F95 = 5 })?.Id);
        Assert.Equal("f95:5", WishlistViewModel.CardKeyOf(new VnSourceIds { F95 = 5, Steam = 9 })?.Id);
        Assert.Equal("steam:9", WishlistViewModel.CardKeyOf(new VnSourceIds { Steam = 9 })?.Id);
        Assert.Null(WishlistViewModel.CardKeyOf(new VnSourceIds { Itch = "https://x.itch.io/y" }));
    }

    [Fact]
    public void A_title_the_catalog_lacks_still_gets_a_card()
    {
        var card = WishlistViewModel.CardFor(new WishlistEntry(VnKey.Steam(9), "Steam Only", "https://img/c.jpg",
            new VnSourceIds { Steam = 9 }, DateTimeOffset.UtcNow));
        Assert.Equal("Steam Only", card.Title);
        Assert.Equal("https://img/c.jpg", card.Thumbnail);
        Assert.Equal(9, card.SteamAppId);
        Assert.True(card.IsOnWishlist);
    }
}
