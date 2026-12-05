using ImageViewer_AVN.Data.Database;
using ImageViewer_AVN.DataModels.Library;
using ImageViewer_AVN.Services.Library;
using Microsoft.Data.Sqlite;

namespace ImageViewer_AVN.Tests;

// Phase 5: the services behind the visual novel details page (wishlist, ratings, notes, reviews, links and similar
// visual novels). WPF-free, so these also run on Linux (ImageViewer_AVN.Core.Tests links this file).

/// <summary>A fresh SQLite database file with the app's schema.</summary>
public abstract class DatabaseFixture : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("vndb5-").FullName;

    protected string ConnectionString => $"Data Source={Path.Combine(_folder, "test.db")};Pooling=False";

    /// <summary>A new connection factory over the same file, like the app after a restart.</summary>
    protected SqliteConnectionFactory NewFactory() => new(ConnectionString);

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
}

public class WishlistServiceTests : DatabaseFixture
{
    private static WishlistEntry Entry(string vndb, string title, DateTimeOffset? at = null) =>
        new(VnKey.Vndb(vndb), title, "https://img.example/" + vndb + ".jpg",
            new VnSourceIds { Vndb = vndb, F95 = 42, Steam = 7 }, at ?? DateTimeOffset.UtcNow);

    [Fact]
    public async Task Adds_lists_and_removes_and_survives_a_restart()
    {
        var wishlist = new SqliteWishlistService(NewFactory());
        var changed = new List<VnKey>();
        wishlist.Changed += (_, key) => changed.Add(key);

        await wishlist.AddAsync(Entry("v1", "First", DateTimeOffset.UtcNow.AddDays(-1)));
        await wishlist.AddAsync(Entry("v2", "Second"));
        Assert.True(await wishlist.ContainsAsync(VnKey.Vndb("v1")));
        Assert.False(await wishlist.ContainsAsync(VnKey.Vndb("v3")));

        var restarted = new SqliteWishlistService(NewFactory());
        var list = await restarted.ListAsync();
        Assert.Equal(["Second", "First"], list.Select(e => e.Title)); // newest first
        Assert.Equal(42, list[0].SourceIds.F95);
        Assert.Equal(7, list[0].SourceIds.Steam);
        Assert.Equal("https://img.example/v2.jpg", list[0].CoverUrl);

        await restarted.RemoveAsync(VnKey.Vndb("v1"));
        Assert.Equal(["Second"], (await restarted.ListAsync()).Select(e => e.Title));
        Assert.Equal([VnKey.Vndb("v1"), VnKey.Vndb("v2")], changed);
    }

    [Fact]
    public async Task Adding_again_updates_the_details_but_keeps_when_it_was_added()
    {
        var wishlist = new SqliteWishlistService(NewFactory());
        var first = DateTimeOffset.UtcNow.AddDays(-10);
        await wishlist.AddAsync(Entry("v1", "Old title", first));
        await wishlist.AddAsync(Entry("v1", "New title"));

        var entry = Assert.Single(await wishlist.ListAsync());
        Assert.Equal("New title", entry.Title);
        Assert.Equal(first.ToUnixTimeSeconds(), entry.AddedAt.ToUnixTimeSeconds());
    }
}

public class ReviewServiceTests : DatabaseFixture
{
    private static readonly VnKey Vn = VnKey.Vndb("v17");

    [Fact]
    public async Task Rating_and_notes_are_saved_and_survive_a_restart()
    {
        var reviews = new LocalReviewService(NewFactory());
        Assert.Null((await reviews.GetPersonalAsync(Vn)).Rating);

        await reviews.SetRatingAsync(Vn, 4);
        await reviews.SetNotesAsync(Vn, "Finished the true route.");

        var restarted = new LocalReviewService(NewFactory());
        var mine = await restarted.GetPersonalAsync(Vn);
        Assert.Equal(4, mine.Rating);
        Assert.Equal("Finished the true route.", mine.Notes);

        await restarted.SetRatingAsync(Vn, null);
        Assert.Null((await restarted.GetPersonalAsync(Vn)).Rating);
        Assert.Equal("Finished the true route.", (await restarted.GetPersonalAsync(Vn)).Notes);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    [InlineData(10)]
    public async Task Ratings_are_one_to_five_stars(int rating)
    {
        var reviews = new LocalReviewService(NewFactory());
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => reviews.SetRatingAsync(Vn, rating));
    }

    [Fact]
    public async Task Sample_reviews_are_marked_and_stay_the_same_across_restarts()
    {
        var first = await new LocalReviewService(NewFactory()).ListReviewsAsync(Vn);
        Assert.Equal(3, first.Count);
        Assert.All(first, r =>
        {
            Assert.True(r.IsSample);
            Assert.StartsWith("Sample", r.Author);
            Assert.StartsWith("Sample review", r.Text);
            Assert.InRange(r.Rating, 1, 5);
        });

        var again = await new LocalReviewService(NewFactory()).ListReviewsAsync(Vn);
        Assert.Equal(first.Select(r => r.Id), again.Select(r => r.Id));
        Assert.Equal(first.Select(r => r.Text), again.Select(r => r.Text));

        var other = await new LocalReviewService(NewFactory()).ListReviewsAsync(VnKey.Vndb("v18"));
        Assert.DoesNotContain(other, r => first.Any(f => f.Id == r.Id));
    }
}

public class VnLinksTests
{
    private readonly Dictionary<(string, string), string?> _vndbLinks = [];
    private readonly List<string> _lookups = [];

    private VnLinks Links(bool fail = false) => new((vn, site, _) =>
    {
        _lookups.Add(site);
        if (fail) throw new System.Net.Http.HttpRequestException("offline");
        return Task.FromResult(_vndbLinks.GetValueOrDefault((vn, site)));
    });

    [Fact]
    public async Task Get_prefers_the_steam_page_when_the_app_is_known()
    {
        var best = await Links().BestAsync(new VnLinkSource("v1", 99, 1234, ["itch"]));
        Assert.Equal("https://store.steampowered.com/app/1234/", best!.AbsoluteUri);
        Assert.Empty(_lookups); // no network needed
    }

    [Fact]
    public async Task Get_prefers_an_official_store_over_the_F95zone_thread_and_VNDB()
    {
        _vndbLinks[("v1", "itch")] = "https://dev.itch.io/game";
        var best = await Links().BestAsync(new VnLinkSource("v1", 99, null, ["dlsite", "itch"]));
        Assert.Equal("https://dev.itch.io/game", best!.AbsoluteUri);
    }

    [Fact]
    public async Task Get_falls_back_to_the_F95zone_thread_then_VNDB()
    {
        Assert.Equal("https://f95zone.to/threads/99/",
            (await Links().BestAsync(new VnLinkSource("v1", 99, null, [])))!.AbsoluteUri);
        Assert.Equal("https://vndb.org/v1", (await Links().BestAsync(new VnLinkSource("v1", null, null, [])))!.AbsoluteUri);
        Assert.Null(await Links().BestAsync(new VnLinkSource(null, null, null, [])));
    }

    [Fact]
    public async Task Never_returns_a_file_host_even_if_a_store_link_points_to_one()
    {
        _vndbLinks[("v1", "patreon")] = "https://mega.nz/file/abc";
        var best = await Links().BestAsync(new VnLinkSource("v1", 99, null, ["patreon"]));
        Assert.Equal("https://f95zone.to/threads/99/", best!.AbsoluteUri);

        var all = await Links().AllAsync(new VnLinkSource("v1", 99, null, ["patreon"]));
        Assert.DoesNotContain(all, l => l.Normalized!.Host.Contains("mega"));
    }

    [Fact]
    public async Task Offline_lookups_fall_back_to_the_known_links()
    {
        var best = await Links(fail: true).BestAsync(new VnLinkSource("v1", 99, null, ["itch"]));
        Assert.Equal("https://f95zone.to/threads/99/", best!.AbsoluteUri);
    }

    [Fact]
    public async Task Lists_every_link_official_first_and_F95zone_before_VNDB()
    {
        _vndbLinks[("v1", "dlsite")] = "https://www.dlsite.com/maniax/work/=/product_id/RJ1.html";
        _vndbLinks[("v1", "patreon")] = "https://www.patreon.com/dev";
        var all = await Links().AllAsync(new VnLinkSource("v1", 99, 1234, ["dlsite", "patreon", "steam"]));
        Assert.Equal(
            [LinkKind.Steam, LinkKind.Patreon, LinkKind.Store, LinkKind.F95Thread, LinkKind.Reference],
            all.Select(l => l.Kind!.Value));
        Assert.DoesNotContain("steam", _lookups); // the app id is known
    }
}

public class SimilarityScorerTests
{
    private static VnProfile P(string id, string[] tags, string[]? devs = null, string? engine = null) =>
        new(CatalogCardKey.Vndb(id), tags.ToHashSet(), (devs ?? []).ToHashSet(), engine);

    [Fact]
    public void Jaccard_is_shared_tags_over_all_tags()
    {
        Assert.Equal(0.5, SimilarityScorer.Jaccard(new HashSet<string> { "a", "b", "c" }, new HashSet<string> { "b", "c", "d" }));
        Assert.Equal(0, SimilarityScorer.Jaccard(new HashSet<string>(), new HashSet<string> { "a" }));
    }

    [Fact]
    public void Same_developer_and_engine_add_a_bonus()
    {
        var source = P("v1", ["a", "b"], ["dev"], "ren'py");
        Assert.Equal(1.0 + SimilarityScorer.SameDeveloperBonus + SimilarityScorer.SameEngineBonus,
            SimilarityScorer.Score(source, P("v2", ["a", "b"], ["dev"], "ren'py")), 6);
        Assert.Equal(SimilarityScorer.SameDeveloperBonus, SimilarityScorer.Score(source, P("v3", ["z"], ["dev"])), 6);
    }

    [Fact]
    public void Ranks_the_best_without_the_source_or_unrelated_titles()
    {
        var source = P("v1", ["a", "b", "c"]);
        var ranked = SimilarityScorer.Rank(source,
        [
            P("v1", ["a", "b", "c"]),
            P("v2", ["a"]),
            P("v3", ["a", "b", "c", "d"]),
            P("v4", ["x"]),
            P("v5", ["a", "b"])
        ], count: 2);
        Assert.Equal(["v3", "v5"], ranked.Select(r => r.Key.Id));
    }
}

public class CatalogRecommendationServiceTests : DatabaseFixture
{
    private async Task SeedAsync()
    {
        await NewFactory().CreateOpenConnectionAsync(); // creates the schema
        await using var db = new SqliteConnection(ConnectionString);
        await db.OpenAsync();
        await using var cmd = db.CreateCommand();
        cmd.CommandText = """
            INSERT INTO VndbVisualNovels (VnId, NumericId, Title, Developers, SyncedAtUtc) VALUES
              ('v1', 1, 'Source', '["Key Studio"]', 'x'),
              ('v2', 2, 'Close match', '["Other"]', 'x'),
              ('v3', 3, 'Same studio', '["KEY studio"]', 'x'),
              ('v4', 4, 'Unrelated', '["Nobody"]', 'x'),
              ('v5', 5, 'Spoiler only', '["Nobody"]', 'x');
            INSERT INTO VndbVnTags (VnId, TagId, Name, Rating, Spoiler) VALUES
              ('v1', 'g1', 'Romance', 2, 0), ('v1', 'g2', 'School', 2, 0), ('v1', 'g3', 'Drama', 2, 0),
              ('v2', 'g1', 'Romance', 2, 0), ('v2', 'g2', 'School', 2, 0), ('v2', 'g3', 'Drama', 2, 0),
              ('v3', 'g9', 'Mecha', 2, 0),
              ('v4', 'g8', 'Horror', 2, 0),
              ('v5', 'g1', 'Romance', 2, 2);
            INSERT INTO F95Games (ThreadId, Title, NormTitle, Creator, NormCreator, VnId, SyncedAtUtc) VALUES
              (100, 'Source on F95', 'sourceonf95', 'Key Studio', 'keystudio', 'v1', 'x'),
              (200, 'F95 only', 'f95only', 'Someone', 'someone', NULL, 'x');
            INSERT INTO F95GameTags (ThreadId, Name) VALUES
              (100, 'engine: ren''py'), (200, 'romance'), (200, 'school'), (200, 'engine: ren''py');
            """;
        await cmd.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task Finds_titles_with_shared_tags_and_the_same_developer()
    {
        await SeedAsync();
        var similar = await new CatalogRecommendationService(ConnectionString).SimilarAsync(CatalogCardKey.Vndb("v1"));

        var ids = similar.Select(s => s.Key.Id).ToList();
        Assert.Equal("v2", ids[0]); // all three tags
        Assert.Contains("v3", ids); // same developer, no shared tags
        Assert.Contains("f95:200", ids); // an F95zone-only card sharing tags and the engine
        Assert.DoesNotContain("v1", ids);
        Assert.DoesNotContain("v4", ids);
        Assert.DoesNotContain("v5", ids); // spoiler tags don't count
    }

    [Fact]
    public async Task Returns_nothing_for_an_unknown_title()
    {
        await SeedAsync();
        Assert.Empty(await new CatalogRecommendationService(ConnectionString).SimilarAsync(CatalogCardKey.Vndb("v404")));
    }
}
