using ImageViewer_AVN.Data.Database;
using ImageViewer_AVN.Repos.LocalDB;
using Microsoft.Data.Sqlite;

namespace ImageViewer_AVN.Tests;

/// <summary>Likely catalog titles for a library folder's name (the gallery's "Which visual novel is this?").</summary>
public class CatalogTitleMatchTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("catalogmatch-").FullName;
    private readonly string _connectionString;

    public CatalogTitleMatchTests()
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
        // The factory creates the schema.
        var db = await new SqliteConnectionFactory(_connectionString).CreateOpenConnectionAsync();
        await using (var cmd = db.CreateCommand())
        {
            cmd.CommandText = """
                INSERT INTO VndbVisualNovels (VnId, NumericId, Title, SyncedAtUtc) VALUES ('v17', 17, 'True Bond', 'now');
                INSERT INTO VndbTitleKeys (Key, VnId) VALUES ('truebond', 'v17');
                INSERT INTO F95Games (ThreadId, Title, NormTitle, VnId, SyncedAtUtc) VALUES
                    (78538, 'True Bond', 'truebond', 'v17', 'now'),
                    (900, 'Bond', 'bond', NULL, 'now'),
                    (275336, 'The Fiancée', 'thefiancee', NULL, 'now'),
                    (901, 'Fi', 'fi', NULL, 'now');
                """;
            await cmd.ExecuteNonQueryAsync();
        }

        return new CatalogRepo(_connectionString);
    }

    [Fact]
    public async Task A_folder_name_with_a_version_finds_its_title_first()
    {
        var catalog = await SeedAsync();

        var matches = await catalog.FindTitleMatchesAsync("True Bond c1p6s");

        // The F95zone thread matched to the VNDB entry is the same card, listed once, with both ids.
        var first = matches[0];
        Assert.Equal("v17", first.VndbId);
        Assert.Equal(78538, first.F95ThreadId);
        Assert.Single(matches, m => m.VndbId == "v17");
        Assert.Contains(matches, m => m.F95ThreadId == 900); // "Bond": a weaker suggestion, after it
    }

    [Fact]
    public async Task Punctuation_versions_and_accents_are_ignored()
    {
        var catalog = await SeedAsync();

        var matches = await catalog.FindTitleMatchesAsync("thefiancee-2.1 gold");

        Assert.Equal(275336, matches[0].F95ThreadId);
        Assert.DoesNotContain(matches, m => m.F95ThreadId == 901); // too short to suggest
    }

    [Fact]
    public async Task Nothing_is_suggested_for_a_name_with_no_match()
    {
        var catalog = await SeedAsync();

        Assert.Empty(await catalog.FindTitleMatchesAsync("Completely Unknown"));
        Assert.Empty(await catalog.FindTitleMatchesAsync("ab"));
    }
}
