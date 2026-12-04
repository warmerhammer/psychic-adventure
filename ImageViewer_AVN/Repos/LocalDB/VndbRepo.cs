using ImageViewer_AVN.Data.Database;
using ImageViewer_AVN.DataModels.Browser.Catalog;
using ImageViewer_AVN.DataModels.Browser.Vndb;
using Microsoft.Data.Sqlite;
using Newtonsoft.Json;

namespace ImageViewer_AVN.Repos.LocalDB;

/// <summary>
/// The local VNDB mirror: VndbVisualNovels, VndbVnTags, VndbTitleKeys, VndbVnStores and the sync progress in
/// VndbSyncState (all in schema.sql). Reads for the home page live in <see cref="CatalogRepo"/>.
/// </summary>
public class VndbRepo(string connectionString) : CatalogDbBase(connectionString)
{
    /// <summary>Uses the app's database. (DI picks this one: it can't resolve a string.)</summary>
    public VndbRepo() : this(ConnectionStringFactory.Build())
    {
    }

    // ---------- sync state (also used by F95SyncService, with "F95:" keys) ----------

    public async Task<string?> GetStateAsync(string key, CancellationToken ct = default)
    {
        await using var db = await OpenAsync(ct);
        await using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT Value FROM VndbSyncState WHERE Key = @Key";
        cmd.Parameters.AddWithValue("@Key", key);
        return await cmd.ExecuteScalarAsync(ct) as string;
    }

    public async Task SetStateAsync(string key, string? value, CancellationToken ct = default)
    {
        await using var db = await OpenAsync(ct);
        await using var cmd = db.CreateCommand();
        if (value is null)
        {
            cmd.CommandText = "DELETE FROM VndbSyncState WHERE Key = @Key";
        }
        else
        {
            cmd.CommandText = """
                              INSERT INTO VndbSyncState (Key, Value) VALUES (@Key, @Value)
                              ON CONFLICT(Key) DO UPDATE SET Value = excluded.Value
                              """;
            cmd.Parameters.AddWithValue("@Value", value);
        }

        cmd.Parameters.AddWithValue("@Key", key);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<int> GetMaxNumericIdAsync(CancellationToken ct = default)
    {
        await using var db = await OpenAsync(ct);
        await using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT COALESCE(MAX(NumericId), 0) FROM VndbVisualNovels";
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
    }

    public async Task<int> CountAsync(CancellationToken ct = default)
    {
        await using var db = await OpenAsync(ct);
        await using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM VndbVisualNovels";
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
    }

    // ---------- writes ----------

    /// <summary>
    /// Inserts or updates one page of VNs and replaces their tags and title keys, in a single transaction.
    /// </summary>
    public async Task UpsertAsync(IReadOnlyList<VndbVn> vns, DateTime syncedAtUtc, CancellationToken ct = default)
    {
        if (vns.Count == 0) return;

        await using var db = await OpenAsync(ct);
        await using var tx = (SqliteTransaction)await db.BeginTransactionAsync(ct);

        await using var upsert = db.CreateCommand();
        upsert.Transaction = tx;
        upsert.CommandText = """
                             INSERT INTO VndbVisualNovels (
                                 VnId, NumericId, Title, AltTitle, Description, Released, DevStatus, OriginalLanguage,
                                 Languages, Platforms, Developers, ImageUrl, ImageThumbnailUrl, ImageSexual, ImageViolence,
                                 Rating, VoteCount, LengthMinutes, SyncedAtUtc
                             ) VALUES (
                                 @VnId, @NumericId, @Title, @AltTitle, @Description, @Released, @DevStatus, @OriginalLanguage,
                                 @Languages, @Platforms, @Developers, @ImageUrl, @ImageThumbnailUrl, @ImageSexual, @ImageViolence,
                                 @Rating, @VoteCount, @LengthMinutes, @SyncedAtUtc
                             )
                             ON CONFLICT(VnId) DO UPDATE SET
                                 Title = excluded.Title, AltTitle = excluded.AltTitle, Description = excluded.Description,
                                 Released = excluded.Released, DevStatus = excluded.DevStatus,
                                 OriginalLanguage = excluded.OriginalLanguage, Languages = excluded.Languages,
                                 Platforms = excluded.Platforms, Developers = excluded.Developers,
                                 ImageUrl = excluded.ImageUrl, ImageThumbnailUrl = excluded.ImageThumbnailUrl,
                                 ImageSexual = excluded.ImageSexual, ImageViolence = excluded.ImageViolence,
                                 Rating = excluded.Rating, VoteCount = excluded.VoteCount,
                                 LengthMinutes = excluded.LengthMinutes, SyncedAtUtc = excluded.SyncedAtUtc
                             """;
        var p = upsert.Parameters;
        foreach (var name in new[]
                 {
                     "@VnId", "@NumericId", "@Title", "@AltTitle", "@Description", "@Released", "@DevStatus",
                     "@OriginalLanguage", "@Languages", "@Platforms", "@Developers", "@ImageUrl",
                     "@ImageThumbnailUrl", "@ImageSexual", "@ImageViolence", "@Rating", "@VoteCount",
                     "@LengthMinutes", "@SyncedAtUtc"
                 })
            p.Add(new SqliteParameter { ParameterName = name });

        await using var clearChildren = db.CreateCommand();
        clearChildren.Transaction = tx;
        clearChildren.CommandText = """
                                    DELETE FROM VndbVnTags WHERE VnId = @VnId;
                                    DELETE FROM VndbTitleKeys WHERE VnId = @VnId;
                                    """;
        var clearVnId = clearChildren.Parameters.Add(new SqliteParameter { ParameterName = "@VnId" });

        await using var insertTag = db.CreateCommand();
        insertTag.Transaction = tx;
        insertTag.CommandText = """
                                INSERT OR REPLACE INTO VndbVnTags (VnId, TagId, Name, Rating, Spoiler)
                                VALUES (@VnId, @TagId, @Name, @Rating, @Spoiler)
                                """;
        var tVnId = insertTag.Parameters.Add(new SqliteParameter { ParameterName = "@VnId" });
        var tTagId = insertTag.Parameters.Add(new SqliteParameter { ParameterName = "@TagId" });
        var tName = insertTag.Parameters.Add(new SqliteParameter { ParameterName = "@Name" });
        var tRating = insertTag.Parameters.Add(new SqliteParameter { ParameterName = "@Rating" });
        var tSpoiler = insertTag.Parameters.Add(new SqliteParameter { ParameterName = "@Spoiler" });

        await using var insertKey = db.CreateCommand();
        insertKey.Transaction = tx;
        insertKey.CommandText = "INSERT OR IGNORE INTO VndbTitleKeys (Key, VnId) VALUES (@Key, @VnId)";
        var kKey = insertKey.Parameters.Add(new SqliteParameter { ParameterName = "@Key" });
        var kVnId = insertKey.Parameters.Add(new SqliteParameter { ParameterName = "@VnId" });

        var synced = syncedAtUtc.ToString("o");
        foreach (var vn in vns)
        {
            p["@VnId"].Value = vn.Id;
            p["@NumericId"].Value = vn.NumericId;
            p["@Title"].Value = vn.Title;
            p["@AltTitle"].Value = Db(vn.AltTitle);
            p["@Description"].Value = Db(vn.Description);
            p["@Released"].Value = Db(vn.Released);
            p["@DevStatus"].Value = vn.DevStatus;
            p["@OriginalLanguage"].Value = Db(vn.OriginalLanguage);
            p["@Languages"].Value = JsonConvert.SerializeObject(vn.Languages ?? []);
            p["@Platforms"].Value = JsonConvert.SerializeObject(vn.Platforms ?? []);
            p["@Developers"].Value =
                JsonConvert.SerializeObject((vn.Developers ?? []).Select(d => d.Name).Distinct().ToList());
            p["@ImageUrl"].Value = Db(vn.Image?.Url);
            p["@ImageThumbnailUrl"].Value = Db(vn.Image?.Thumbnail);
            p["@ImageSexual"].Value = Db(vn.Image?.Sexual);
            p["@ImageViolence"].Value = Db(vn.Image?.Violence);
            p["@Rating"].Value = Db(vn.Rating);
            p["@VoteCount"].Value = vn.VoteCount;
            p["@LengthMinutes"].Value = Db(vn.LengthMinutes);
            p["@SyncedAtUtc"].Value = synced;
            await upsert.ExecuteNonQueryAsync(ct);

            clearVnId.Value = vn.Id;
            await clearChildren.ExecuteNonQueryAsync(ct);

            // Skip tags voters flagged as lies.
            foreach (var tag in (vn.Tags ?? []).Where(t => !t.Lie && t.Rating > 0))
            {
                tVnId.Value = vn.Id;
                tTagId.Value = tag.Id;
                tName.Value = tag.Name;
                tRating.Value = tag.Rating;
                tSpoiler.Value = tag.Spoiler;
                await insertTag.ExecuteNonQueryAsync(ct);
            }

            foreach (var key in TitleKeys(vn.Title, vn.AltTitle))
            {
                kKey.Value = key;
                kVnId.Value = vn.Id;
                await insertKey.ExecuteNonQueryAsync(ct);
            }
        }

        await tx.CommitAsync(ct);
    }

    private static IEnumerable<string> TitleKeys(string title, string? altTitle) =>
        new[] { title, altTitle }.Select(CatalogKeys.Normalize).Where(k => k.Length > 0).Distinct();

    /// <summary>
    /// Fills VndbTitleKeys for VNs that have none (rows saved before the table existed). Cheap no-op otherwise.
    /// </summary>
    public async Task BackfillTitleKeysAsync(CancellationToken ct = default)
    {
        await using var db = await OpenAsync(ct);
        var rows = new List<(string VnId, string Title, string? Alt)>();
        await using (var select = db.CreateCommand())
        {
            select.CommandText = """
                                 SELECT v.VnId, v.Title, v.AltTitle FROM VndbVisualNovels v
                                 WHERE NOT EXISTS (SELECT 1 FROM VndbTitleKeys k WHERE k.VnId = v.VnId)
                                 """;
            await using var reader = await select.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                rows.Add((reader.GetString(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2)));
        }

        if (rows.Count == 0) return;

        await using var tx = (SqliteTransaction)await db.BeginTransactionAsync(ct);
        await using var insert = db.CreateCommand();
        insert.Transaction = tx;
        insert.CommandText = "INSERT OR IGNORE INTO VndbTitleKeys (Key, VnId) VALUES (@Key, @VnId)";
        var key = insert.Parameters.Add(new SqliteParameter { ParameterName = "@Key" });
        var vnId = insert.Parameters.Add(new SqliteParameter { ParameterName = "@VnId" });
        foreach (var row in rows)
        {
            foreach (var k in TitleKeys(row.Title, row.Alt))
            {
                key.Value = k;
                vnId.Value = row.VnId;
                await insert.ExecuteNonQueryAsync(ct);
            }
        }

        await tx.CommitAsync(ct);
    }

    /// <summary>
    /// Records that these VNs have a release on <paramref name="store"/>. With <paramref name="replaceAll"/>, first
    /// removes every existing row for the store (used after a complete pass over it). VNs not in the local
    /// mirror yet are skipped; the next store pass picks them up.
    /// </summary>
    public async Task SetStoreMembershipAsync(string store, IReadOnlyCollection<string> vnIds, bool replaceAll,
        CancellationToken ct = default)
    {
        await using var db = await OpenAsync(ct);
        await using var tx = (SqliteTransaction)await db.BeginTransactionAsync(ct);

        if (replaceAll)
        {
            await using var clear = db.CreateCommand();
            clear.Transaction = tx;
            clear.CommandText = "DELETE FROM VndbVnStores WHERE Store = @Store";
            clear.Parameters.AddWithValue("@Store", store);
            await clear.ExecuteNonQueryAsync(ct);
        }

        await using var insert = db.CreateCommand();
        insert.Transaction = tx;
        insert.CommandText = """
                             INSERT OR IGNORE INTO VndbVnStores (VnId, Store)
                             SELECT @VnId, @Store WHERE EXISTS (SELECT 1 FROM VndbVisualNovels WHERE VnId = @VnId)
                             """;
        var vnId = insert.Parameters.Add(new SqliteParameter { ParameterName = "@VnId" });
        insert.Parameters.AddWithValue("@Store", store);
        foreach (var id in vnIds)
        {
            vnId.Value = id;
            await insert.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
    }

    /// <summary>
    /// Records Steam app ids from VNDB release links. With <paramref name="replaceAll"/>, first removes every
    /// existing link (used after a complete pass). Links to VNs not in the local mirror are skipped.
    /// </summary>
    public async Task SetSteamLinksAsync(IReadOnlyCollection<(string VnId, int AppId)> links, bool replaceAll,
        CancellationToken ct = default)
    {
        await using var db = await OpenAsync(ct);
        await using var tx = (SqliteTransaction)await db.BeginTransactionAsync(ct);

        if (replaceAll)
        {
            await using var clear = db.CreateCommand();
            clear.Transaction = tx;
            clear.CommandText = "DELETE FROM VndbSteamLinks";
            await clear.ExecuteNonQueryAsync(ct);
        }

        await using var insert = db.CreateCommand();
        insert.Transaction = tx;
        insert.CommandText = """
                             INSERT OR IGNORE INTO VndbSteamLinks (VnId, AppId)
                             SELECT @VnId, @AppId WHERE EXISTS (SELECT 1 FROM VndbVisualNovels WHERE VnId = @VnId)
                             """;
        var vnId = insert.Parameters.Add(new SqliteParameter { ParameterName = "@VnId" });
        var appId = insert.Parameters.Add(new SqliteParameter { ParameterName = "@AppId" });
        foreach (var (vn, app) in links)
        {
            vnId.Value = vn;
            appId.Value = app;
            await insert.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
    }

    /// <summary>
    /// Removes VNs not seen since <paramref name="cutoffUtc"/>. Called after a complete full refresh,
    /// so anything left over was deleted or merged on VNDB. Tags, keys and store rows cascade.
    /// </summary>
    public async Task<int> DeleteNotSyncedSinceAsync(DateTime cutoffUtc, CancellationToken ct = default)
    {
        await using var db = await OpenAsync(ct);
        await using var cmd = db.CreateCommand();
        cmd.CommandText = "DELETE FROM VndbVisualNovels WHERE SyncedAtUtc < @Cutoff";
        cmd.Parameters.AddWithValue("@Cutoff", cutoffUtc.ToString("o"));
        return await cmd.ExecuteNonQueryAsync(ct);
    }
}
