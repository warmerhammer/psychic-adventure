using System.Net;
using ImageViewer_AVN.Data.Database;
using ImageViewer_AVN.DataModels.Browser.Catalog;
using ImageViewer_AVN.DataModels.Browser.F95;
using Microsoft.Data.Sqlite;

namespace ImageViewer_AVN.Repos.LocalDB;

/// <summary>The local F95zone mirror (F95Games, F95GameTags in schema.sql), filled by F95SyncService.</summary>
public class F95CatalogRepo(string connectionString) : CatalogDbBase(connectionString)
{
    /// <summary>Uses the app's database. (DI picks this one: it can't resolve a string.)</summary>
    public F95CatalogRepo() : this(ConnectionStringFactory.Build())
    {
    }

    /// <summary>Lowercase tag names as stored in F95GameTags, e.g. "engine: ren'py".</summary>
    public static string EngineTag(string engine) => $"engine: {engine}".ToLowerInvariant();

    public static string StatusTag(string status) => $"status: {status}".ToLowerInvariant();

    public async Task<int> CountAsync(CancellationToken ct = default)
    {
        await using var db = await OpenAsync(ct);
        await using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM F95Games";
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
    }

    /// <summary>Upserts one page of threads and replaces their tags. Keeps any existing VNDB match.</summary>
    public async Task UpsertAsync(IReadOnlyList<F95ZoneRepo.F95Thread> threads, DateTime syncedAtUtc,
        CancellationToken ct = default)
    {
        if (threads.Count == 0) return;

        await using var db = await OpenAsync(ct);
        await using var tx = (SqliteTransaction)await db.BeginTransactionAsync(ct);

        await using var upsert = db.CreateCommand();
        upsert.Transaction = tx;
        upsert.CommandText = """
                             INSERT INTO F95Games (ThreadId, Title, NormTitle, Creator, NormCreator, Version, Cover,
                                                   Rating, Likes, Views, UpdatedTs, SyncedAtUtc)
                             VALUES (@ThreadId, @Title, @NormTitle, @Creator, @NormCreator, @Version, @Cover,
                                     @Rating, @Likes, @Views, @UpdatedTs, @SyncedAtUtc)
                             ON CONFLICT(ThreadId) DO UPDATE SET
                                 Title = excluded.Title, NormTitle = excluded.NormTitle, Creator = excluded.Creator,
                                 NormCreator = excluded.NormCreator, Version = excluded.Version, Cover = excluded.Cover,
                                 Rating = excluded.Rating, Likes = excluded.Likes, Views = excluded.Views,
                                 UpdatedTs = excluded.UpdatedTs, SyncedAtUtc = excluded.SyncedAtUtc,
                                 -- a renamed thread has to be matched again
                                 VnId = CASE WHEN F95Games.NormTitle = excluded.NormTitle THEN F95Games.VnId END
                             """;
        var p = upsert.Parameters;
        foreach (var name in new[]
                 {
                     "@ThreadId", "@Title", "@NormTitle", "@Creator", "@NormCreator", "@Version", "@Cover",
                     "@Rating", "@Likes", "@Views", "@UpdatedTs", "@SyncedAtUtc"
                 })
            p.Add(new SqliteParameter { ParameterName = name });

        await using var clearTags = db.CreateCommand();
        clearTags.Transaction = tx;
        clearTags.CommandText = "DELETE FROM F95GameTags WHERE ThreadId = @ThreadId";
        var clearId = clearTags.Parameters.Add(new SqliteParameter { ParameterName = "@ThreadId" });

        await using var insertTag = db.CreateCommand();
        insertTag.Transaction = tx;
        insertTag.CommandText = "INSERT OR IGNORE INTO F95GameTags (ThreadId, Name) VALUES (@ThreadId, @Name)";
        var tagThread = insertTag.Parameters.Add(new SqliteParameter { ParameterName = "@ThreadId" });
        var tagName = insertTag.Parameters.Add(new SqliteParameter { ParameterName = "@Name" });

        var synced = syncedAtUtc.ToString("o");
        foreach (var t in threads)
        {
            var title = WebUtility.HtmlDecode(t.Title ?? "").Trim();
            var creator = WebUtility.HtmlDecode(t.Creator ?? "").Trim();
            p["@ThreadId"].Value = t.ThreadId;
            p["@Title"].Value = title;
            p["@NormTitle"].Value = CatalogKeys.Normalize(title);
            p["@Creator"].Value = creator;
            p["@NormCreator"].Value = CatalogKeys.Normalize(creator);
            p["@Version"].Value = t.Version ?? "";
            p["@Cover"].Value = Db(!string.IsNullOrEmpty(t.Cover) ? t.Cover : t.Screens?.FirstOrDefault());
            p["@Rating"].Value = t.Rating;
            p["@Likes"].Value = t.Likes;
            p["@Views"].Value = t.Views;
            p["@UpdatedTs"].Value = t.Ts;
            p["@SyncedAtUtc"].Value = synced;
            await upsert.ExecuteNonQueryAsync(ct);

            clearId.Value = t.ThreadId;
            await clearTags.ExecuteNonQueryAsync(ct);

            foreach (var name in TagNames(t))
            {
                tagThread.Value = t.ThreadId;
                tagName.Value = name;
                await insertTag.ExecuteNonQueryAsync(ct);
            }
        }

        await tx.CommitAsync(ct);
    }

    private static IEnumerable<string> TagNames(F95ZoneRepo.F95Thread t)
    {
        foreach (var id in t.Tags ?? [])
            if (F95Tags.TagNamesById.TryGetValue(id, out var name))
                yield return name.ToLowerInvariant();

        foreach (var id in t.Prefixes ?? [])
        {
            if (F95Tags.EngineNamesById.TryGetValue(id, out var engine)) yield return EngineTag(engine);
            else if (F95Tags.StatusNamesById.TryGetValue(id, out var status)) yield return StatusTag(status);
        }
    }

    /// <summary>Removes threads not seen since <paramref name="cutoffUtc"/> (after a complete full pass).</summary>
    public async Task<int> DeleteNotSyncedSinceAsync(DateTime cutoffUtc, CancellationToken ct = default)
    {
        await using var db = await OpenAsync(ct);
        await using var cmd = db.CreateCommand();
        cmd.CommandText = "DELETE FROM F95Games WHERE SyncedAtUtc < @Cutoff";
        cmd.Parameters.AddWithValue("@Cutoff", cutoffUtc.ToString("o"));
        return await cmd.ExecuteNonQueryAsync(ct);
    }
}
