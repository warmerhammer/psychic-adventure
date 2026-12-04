using ImageViewer_AVN.Data.Database;
using ImageViewer_AVN.DataModels.Browser.Catalog;
using Microsoft.Data.Sqlite;

namespace ImageViewer_AVN.Repos.LocalDB;

/// <summary>The local Steam mirror (SteamGames, SteamGameTags, SteamAppMisses in schema.sql), filled by SteamSyncService.</summary>
public class SteamCatalogRepo(string connectionString) : CatalogDbBase(connectionString)
{
    /// <summary>Uses the app's database. (DI picks this one: it can't resolve a string.)</summary>
    public SteamCatalogRepo() : this(ConnectionStringFactory.Build())
    {
    }

    public async Task<int> CountAsync(CancellationToken ct = default)
    {
        await using var db = await OpenAsync(ct);
        await using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM SteamGames";
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
    }

    /// <summary>
    /// Upserts one page of search rows and replaces their tags. Keeps the developer and description from an earlier
    /// app details read, and any existing VNDB match.
    /// </summary>
    public async Task UpsertSearchAsync(IReadOnlyList<SteamSearchApp> apps, IReadOnlyDictionary<int, string> tagNames,
        DateTime syncedAtUtc, CancellationToken ct = default)
    {
        if (apps.Count == 0) return;

        await using var db = await OpenAsync(ct);
        await using var tx = (SqliteTransaction)await db.BeginTransactionAsync(ct);

        await using var upsert = db.CreateCommand();
        upsert.Transaction = tx;
        upsert.CommandText = """
                             INSERT INTO SteamGames (AppId, Title, NormTitle, Image, Released, ReviewPercent,
                                                     ReviewCount, ReviewSummary, Price, FromSearch, SyncedAtUtc)
                             VALUES (@AppId, @Title, @NormTitle, @Image, @Released, @ReviewPercent,
                                     @ReviewCount, @ReviewSummary, @Price, 1, @SyncedAtUtc)
                             ON CONFLICT(AppId) DO UPDATE SET
                                 Title = excluded.Title, NormTitle = excluded.NormTitle, Image = excluded.Image,
                                 Released = excluded.Released, ReviewPercent = excluded.ReviewPercent,
                                 ReviewCount = excluded.ReviewCount, ReviewSummary = excluded.ReviewSummary,
                                 Price = excluded.Price, FromSearch = 1, SyncedAtUtc = excluded.SyncedAtUtc,
                                 -- a renamed game has to be matched again
                                 VnId = CASE WHEN SteamGames.NormTitle = excluded.NormTitle THEN SteamGames.VnId END
                             """;
        var p = upsert.Parameters;
        foreach (var name in new[]
                 {
                     "@AppId", "@Title", "@NormTitle", "@Image", "@Released", "@ReviewPercent", "@ReviewCount",
                     "@ReviewSummary", "@Price", "@SyncedAtUtc"
                 })
            p.Add(new SqliteParameter { ParameterName = name });

        await using var clearTags = db.CreateCommand();
        clearTags.Transaction = tx;
        clearTags.CommandText = "DELETE FROM SteamGameTags WHERE AppId = @AppId";
        var clearId = clearTags.Parameters.Add(new SqliteParameter { ParameterName = "@AppId" });

        await using var insertTag = db.CreateCommand();
        insertTag.Transaction = tx;
        insertTag.CommandText = "INSERT OR IGNORE INTO SteamGameTags (AppId, Name, Rank) VALUES (@AppId, @Name, @Rank)";
        var tagApp = insertTag.Parameters.Add(new SqliteParameter { ParameterName = "@AppId" });
        var tagName = insertTag.Parameters.Add(new SqliteParameter { ParameterName = "@Name" });
        var tagRank = insertTag.Parameters.Add(new SqliteParameter { ParameterName = "@Rank" });

        var synced = syncedAtUtc.ToString("o");
        foreach (var app in apps)
        {
            p["@AppId"].Value = app.AppId;
            p["@Title"].Value = app.Title;
            p["@NormTitle"].Value = CatalogKeys.Normalize(app.Title);
            p["@Image"].Value = Db(app.Capsule);
            p["@Released"].Value = Db(app.Released);
            p["@ReviewPercent"].Value = Db(app.ReviewPercent);
            p["@ReviewCount"].Value = app.ReviewCount;
            p["@ReviewSummary"].Value = Db(app.ReviewSummary);
            p["@Price"].Value = Db(app.Price);
            p["@SyncedAtUtc"].Value = synced;
            await upsert.ExecuteNonQueryAsync(ct);

            clearId.Value = app.AppId;
            await clearTags.ExecuteNonQueryAsync(ct);

            // Unknown ids (tags too rare for the popular list) are skipped.
            var rank = 0;
            foreach (var id in app.TagIds)
            {
                if (!tagNames.TryGetValue(id, out var name)) continue;
                tagApp.Value = app.AppId;
                tagName.Value = name;
                tagRank.Value = rank++;
                await insertTag.ExecuteNonQueryAsync(ct);
            }
        }

        await tx.CommitAsync(ct);
    }

    /// <summary>
    /// Upserts one app read from /api/appdetails: a VNDB-linked page the last search pass didn't show (see
    /// <see cref="GetLinkedAppsNeedingDetailsAsync"/>). Its old search data (review percentage, summary) is
    /// cleared since it can't be refreshed; tags are kept.
    /// </summary>
    public async Task UpsertDetailsAsync(SteamAppDetails app, DateTime syncedAtUtc, CancellationToken ct = default)
    {
        await using var db = await OpenAsync(ct);
        await using var cmd = db.CreateCommand();
        cmd.CommandText = """
                          INSERT INTO SteamGames (AppId, Title, NormTitle, Developer, NormDeveloper, Description, Image,
                                                  Released, ReviewCount, Price, FromSearch, SyncedAtUtc)
                          VALUES (@AppId, @Title, @NormTitle, @Developer, @NormDeveloper, @Description, @Image,
                                  @Released, @ReviewCount, @Price, 0, @SyncedAtUtc)
                          ON CONFLICT(AppId) DO UPDATE SET
                              Title = excluded.Title, NormTitle = excluded.NormTitle,
                              Developer = excluded.Developer, NormDeveloper = excluded.NormDeveloper,
                              Description = excluded.Description, Image = excluded.Image,
                              Released = excluded.Released, ReviewCount = excluded.ReviewCount,
                              ReviewPercent = NULL, ReviewSummary = NULL, Price = excluded.Price,
                              FromSearch = 0, SyncedAtUtc = excluded.SyncedAtUtc,
                              VnId = CASE WHEN SteamGames.NormTitle = excluded.NormTitle THEN SteamGames.VnId END
                          """;
        cmd.Parameters.AddWithValue("@AppId", app.AppId);
        cmd.Parameters.AddWithValue("@Title", app.Title);
        cmd.Parameters.AddWithValue("@NormTitle", CatalogKeys.Normalize(app.Title));
        cmd.Parameters.AddWithValue("@Developer", app.Developer);
        cmd.Parameters.AddWithValue("@NormDeveloper", CatalogKeys.Normalize(app.Developer));
        cmd.Parameters.AddWithValue("@Description", Db(app.Description.Length > 0 ? app.Description : null));
        cmd.Parameters.AddWithValue("@Image", Db(app.HeaderImage));
        cmd.Parameters.AddWithValue("@Released", Db(app.Released));
        cmd.Parameters.AddWithValue("@ReviewCount", app.ReviewCount);
        cmd.Parameters.AddWithValue("@Price", Db(app.Price));
        cmd.Parameters.AddWithValue("@SyncedAtUtc", syncedAtUtc.ToString("o"));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>
    /// VNDB-linked app ids that need an app details read: no row yet (or a row the search no longer shows) and
    /// not read since <paramref name="staleBeforeUtc"/>, skipping apps Steam had nothing for since
    /// <paramref name="missRetryBeforeUtc"/>.
    /// </summary>
    public async Task<List<int>> GetLinkedAppsNeedingDetailsAsync(DateTime searchPassStartedUtc,
        DateTime staleBeforeUtc, DateTime missRetryBeforeUtc, int limit, CancellationToken ct = default)
    {
        await using var db = await OpenAsync(ct);
        await using var cmd = db.CreateCommand();
        cmd.CommandText = """
                          SELECT DISTINCT l.AppId FROM VndbSteamLinks l
                          LEFT JOIN SteamGames s ON s.AppId = l.AppId
                          LEFT JOIN SteamAppMisses m ON m.AppId = l.AppId
                          WHERE (s.AppId IS NULL
                                 OR (s.FromSearch = 1 AND s.SyncedAtUtc < @SearchStarted)
                                 OR (s.FromSearch = 0 AND s.SyncedAtUtc < @Stale))
                            AND (m.AppId IS NULL OR m.CheckedAtUtc < @MissRetry)
                          ORDER BY l.AppId
                          LIMIT @Limit
                          """;
        cmd.Parameters.AddWithValue("@SearchStarted", searchPassStartedUtc.ToString("o"));
        cmd.Parameters.AddWithValue("@Stale", staleBeforeUtc.ToString("o"));
        cmd.Parameters.AddWithValue("@MissRetry", missRetryBeforeUtc.ToString("o"));
        cmd.Parameters.AddWithValue("@Limit", limit);

        var ids = new List<int>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct)) ids.Add(reader.GetInt32(0));
        return ids;
    }

    /// <summary>Remembers that Steam had no details for <paramref name="appId"/>, and drops any row for it.</summary>
    public async Task RecordMissAsync(int appId, DateTime checkedAtUtc, CancellationToken ct = default)
    {
        await using var db = await OpenAsync(ct);
        await using var cmd = db.CreateCommand();
        cmd.CommandText = """
                          INSERT INTO SteamAppMisses (AppId, CheckedAtUtc) VALUES (@AppId, @Checked)
                          ON CONFLICT(AppId) DO UPDATE SET CheckedAtUtc = excluded.CheckedAtUtc;
                          DELETE FROM SteamGames WHERE AppId = @AppId;
                          """;
        cmd.Parameters.AddWithValue("@AppId", appId);
        cmd.Parameters.AddWithValue("@Checked", checkedAtUtc.ToString("o"));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>
    /// After a complete search pass: removes search rows not seen since <paramref name="cutoffUtc"/>, unless VNDB
    /// links to them (the details pass reads those instead), and app details rows VNDB no longer links to.
    /// </summary>
    public async Task<int> DeleteStaleAsync(DateTime cutoffUtc, CancellationToken ct = default)
    {
        await using var db = await OpenAsync(ct);
        await using var cmd = db.CreateCommand();
        cmd.CommandText = """
                          DELETE FROM SteamGames
                          WHERE NOT EXISTS (SELECT 1 FROM VndbSteamLinks l WHERE l.AppId = SteamGames.AppId)
                            AND (FromSearch = 0 OR SyncedAtUtc < @Cutoff)
                          """;
        cmd.Parameters.AddWithValue("@Cutoff", cutoffUtc.ToString("o"));
        return await cmd.ExecuteNonQueryAsync(ct);
    }
}
