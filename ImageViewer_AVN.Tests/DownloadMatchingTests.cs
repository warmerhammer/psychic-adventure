using ImageViewer_AVN.DataModels.Library;
using ImageViewer_AVN.Interfaces.Library;
using ImageViewer_AVN.Services.Import;
using ImageViewer_AVN.Services.Library;
using Microsoft.Data.Sqlite;

namespace ImageViewer_AVN.Tests;

// Phase 6: suggesting which visual novel a download is (wishlist first, then the catalog).

public class DownloadNamesTests
{
    [Theory]
    [InlineData("Being_A_DIK-0.9.1-pc.zip", "Being A DIK")]
    [InlineData("Eternum-0.5-pc.zip", "Eternum")]
    [InlineData("SummertimeSaga-21.0.0-win.7z", "Summertime Saga")]
    [InlineData("[Studio] My Game (Uncensored) v0.12.3 Final.rar", "My Game")]
    [InlineData("Some.Game.1.0b.Linux.tar.gz", "Some Game")]
    [InlineData("Season2_v2_public-market.zip", "Season2")]
    [InlineData("Game-1.0.2a-mac.zip", "Game")]
    public void Clean_strips_versions_build_words_brackets_and_separators(string file, string expected) =>
        Assert.Equal(expected, DownloadNames.Clean(file));

    [Fact]
    public void Title_tokens_drop_accents_and_punctuation() =>
        Assert.Equal(["cafe", "and", "mias", "story"], DownloadNames.TitleTokens("Café & Mia's: Story!"));

    [Fact]
    public void A_name_that_is_only_a_version_has_no_tokens() =>
        Assert.Empty(DownloadNames.Tokens("v1.2.3-pc.zip"));
}

public class TitleSimilarityTests
{
    private static double Score(string file, string title) => TitleSimilarity.Score(DownloadNames.Tokens(file), title);

    [Theory]
    [InlineData("BeingADik-0.9.1-pc.zip", "Being a DIK")]
    [InlineData("Being_A_DIK-0.9.1-pc.zip", "Being a DIK")]
    [InlineData("Eternum-0.5-Chapter-pc.zip", "Eternum")]
    [InlineData("Summertme_Saga-21.zip", "Summertime Saga")] // one letter missing
    [InlineData("Treasure of Nadia v1.0117.zip", "Treasure of Nadia")]
    public void Close_names_reach_the_threshold(string file, string title) =>
        Assert.True(Score(file, title) >= TitleSimilarity.Threshold, $"{Score(file, title)}");

    [Theory]
    [InlineData("Eternum-0.5-pc.zip", "Being a DIK")]
    [InlineData("Love-Season-pc.zip", "Lust Academy")]
    [InlineData("My-Game-pc.zip", "My Other Game Collection Deluxe")]
    public void Different_names_stay_below_it(string file, string title) =>
        Assert.True(Score(file, title) < TitleSimilarity.Threshold, $"{Score(file, title)}");

    [Fact]
    public void The_same_words_score_one() => Assert.Equal(1, Score("Being-A-Dik.zip", "Being a DIK"));

    [Fact]
    public void Fewer_extra_words_score_higher() =>
        Assert.True(Score("Eternum-Chapter.zip", "Eternum") > Score("Eternum-Chapter-Three-Extra.zip", "Eternum"));
}

public class DownloadMatcherTests : DatabaseFixture
{
    private async Task<string> SeedCatalogAsync()
    {
        await NewFactory().CreateOpenConnectionAsync(); // creates the schema
        await using var db = new SqliteConnection(ConnectionString);
        await db.OpenAsync();
        await using var cmd = db.CreateCommand();
        cmd.CommandText = """
            INSERT INTO VndbVisualNovels (VnId, NumericId, Title, AltTitle, VoteCount, SyncedAtUtc) VALUES
              ('v10', 10, 'Being a DIK', NULL, 500, 'x'),
              ('v11', 11, 'Eternum', NULL, 300, 'x'),
              ('v12', 12, 'Kimi no Uta', '君の歌', 10, 'x');
            INSERT INTO VndbTitleKeys (Key, VnId) VALUES ('beingadik', 'v10'), ('eternum', 'v11');
            INSERT INTO F95Games (ThreadId, Title, NormTitle, VnId, SyncedAtUtc) VALUES
              (300, 'Lust Academy', 'lustacademy', NULL, 'x'),
              (301, 'Being a DIK', 'beingadik', 'v10', 'x');
            INSERT INTO SteamGames (AppId, Title, NormTitle, VnId, SyncedAtUtc) VALUES
              (900, 'Steam Only Story', 'steamonlystory', NULL, 'x');
            """;
        await cmd.ExecuteNonQueryAsync();
        return ConnectionString;
    }

    [Fact]
    public async Task The_wishlist_wins_over_the_catalog()
    {
        var wishlist = new SqliteWishlistService(NewFactory());
        await wishlist.AddAsync(new WishlistEntry(VnKey.F95(77), "Being a DIK", null, new VnSourceIds { F95 = 77 },
            DateTimeOffset.UtcNow));
        var matcher = new DownloadMatcher(wishlist, new SqliteCatalogTitleSearch(await SeedCatalogAsync()));

        var match = await matcher.SuggestAsync("BeingADik-0.9.1-pc.zip");

        Assert.NotNull(match);
        Assert.Equal(MatchSource.Wishlist, match.Source);
        Assert.Equal("f95:77", match.Key.Value);
        Assert.Equal("Wishlist: Being a DIK", match.ChipText);
    }

    [Theory]
    [InlineData("Being_A_DIK-0.9.1-pc.zip", "v10")] // VNDB, through its title key
    [InlineData("Eternum-0.5-Chapter-pc.zip", "v11")] // VNDB, by word
    [InlineData("LustAcademy-S2-1.3-pc.zip", "f95:300")] // an F95zone thread VNDB doesn't have
    [InlineData("Steam_Only_Story_v1.zip", "steam:900")] // a Steam game VNDB doesn't have
    public async Task Falls_back_to_the_catalog(string file, string expectedKey)
    {
        var matcher = new DownloadMatcher(new SqliteWishlistService(NewFactory()),
            new SqliteCatalogTitleSearch(await SeedCatalogAsync()));

        var match = await matcher.SuggestAsync(file);

        Assert.NotNull(match);
        Assert.Equal(MatchSource.Catalog, match.Source);
        Assert.Equal(expectedKey, match.Key.Value);
        Assert.StartsWith("Catalog: ", match.ChipText);
    }

    [Fact]
    public async Task Suggests_nothing_below_the_threshold()
    {
        var matcher = new DownloadMatcher(new SqliteWishlistService(NewFactory()),
            new SqliteCatalogTitleSearch(await SeedCatalogAsync()));
        Assert.Null(await matcher.SuggestAsync("Totally-Different-Thing-pc.zip"));
        Assert.Null(await matcher.SuggestAsync("v1.0-pc.zip"));
    }
}

public class ImportHistoryNoteTests : DatabaseFixture
{
    [Fact]
    public async Task A_note_is_stored_with_the_record()
    {
        var store = new SqliteImportStore(NewFactory());
        var withNote = new ImportHistoryRecord(Guid.NewGuid(), VnKey.Vndb("v10"), Guid.NewGuid(), "a.zip", "dest",
            ImportOutcome.Imported, null, DateTimeOffset.Now, "Being a DIK", null, "Matched wishlist entry: Being a DIK");
        var without = withNote with { Id = Guid.NewGuid(), Note = null, At = DateTimeOffset.Now.AddMinutes(-1) };

        await store.AddAsync(withNote);
        await store.AddAsync(without);
        var records = await new SqliteImportStore(NewFactory()).ListAsync();

        Assert.Equal("Matched wishlist entry: Being a DIK", records.Single(r => r.Id == withNote.Id).Note);
        Assert.Null(records.Single(r => r.Id == without.Id).Note);
    }
}
