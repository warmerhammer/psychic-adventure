using ImageViewer_AVN.Data.Database;
using ImageViewer_AVN.DataModels.Browser.Store;
using ImageViewer_AVN.Repos.LocalDB;
using Microsoft.Data.Sqlite;

namespace ImageViewer_AVN.Tests;

/// <summary>The home page's tag filters: tags results must have, and excluded tags they must not.</summary>
public class CatalogTagFilterTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("catalogtags-").FullName;
    private readonly string _connectionString;

    public CatalogTagFilterTests()
    {
        _connectionString = $"Data Source={Path.Combine(_folder, "test.db")};Pooling=False";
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

    private async Task<CatalogRepo> SeedAsync()
    {
        var db = await new SqliteConnectionFactory(_connectionString).CreateOpenConnectionAsync();
        await using (var cmd = db.CreateCommand())
        {
            // A: romance + drama (VNDB). B: romance + horror (F95zone). C: romance + horror only as a VNDB spoiler.
            cmd.CommandText = """
                INSERT INTO VndbVisualNovels (VnId, NumericId, Title, SyncedAtUtc) VALUES
                    ('v1', 1, 'Alpha', 'now'), ('v3', 3, 'Gamma', 'now');
                INSERT INTO VndbVnTags (VnId, TagId, Name, Rating, Spoiler) VALUES
                    ('v1', 'g1', 'Romance', 2.5, 0), ('v1', 'g2', 'Drama', 2.0, 0),
                    ('v3', 'g1', 'Romance', 2.5, 0), ('v3', 'g3', 'Horror', 1.0, 2);
                INSERT INTO F95Games (ThreadId, Title, NormTitle, SyncedAtUtc) VALUES (200, 'Beta', 'beta', 'now');
                INSERT INTO F95GameTags (ThreadId, Name) VALUES (200, 'romance'), (200, 'horror');
                """;
            await cmd.ExecuteNonQueryAsync();
        }

        return new CatalogRepo(_connectionString);
    }

    private static CatalogQuery Query(string[] tags, string[]? excluded = null) =>
        new(null, tags, [], "best", 0, 20, ExcludedTagNames: excluded);

    private static List<string> Titles(VnStorePage page) => page.Items.Select(i => i.Title).Order().ToList();

    [Fact]
    public async Task Excluded_tags_leave_out_titles_that_have_them_on_any_site()
    {
        var catalog = await SeedAsync();

        Assert.Equal(["Alpha", "Beta", "Gamma"], Titles(await catalog.SearchAsync(Query(["romance"]))));

        // Beta is tagged horror on F95zone; Gamma only as a VNDB spoiler, which isn't counted.
        Assert.Equal(["Alpha", "Gamma"], Titles(await catalog.SearchAsync(Query(["romance"], ["horror"]))));
        Assert.Equal(["Gamma"], Titles(await catalog.SearchAsync(Query(["romance"], ["horror", "drama"]))));
    }

    [Fact]
    public async Task Excluded_tags_work_without_picked_tags()
    {
        var catalog = await SeedAsync();

        Assert.Equal(["Beta", "Gamma"], Titles(await catalog.SearchAsync(Query([], ["drama"]))));
    }

    [Fact]
    public void A_saved_search_keeps_its_key_until_it_excludes_tags()
    {
        var plain = new SearchConfig { Tags = [new SearchConfigTag("romance", "Romance")] };
        var excluding = plain with { ExcludedTags = [new SearchConfigTag("horror", "Horror")] };

        Assert.DoesNotContain("|-", plain.Key);
        Assert.NotEqual(plain.Key, excluding.Key);
        Assert.Contains("Not: Horror", SearchDescriber.Chips(excluding));
        Assert.Contains("without Horror", SearchDescriber.Describe(excluding));
    }
}
