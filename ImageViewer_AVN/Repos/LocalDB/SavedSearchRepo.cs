using System.Globalization;
using ImageViewer_AVN.Data.Database;
using ImageViewer_AVN.DataModels.Browser.Store;
using Microsoft.Data.Sqlite;

namespace ImageViewer_AVN.Repos.LocalDB;

/// <summary>
/// Saved searches and search history for the Searches page (SavedSearches and SearchHistory in schema.sql).
/// Saved searches are public (published through <see cref="Services.Catalog.ISearchSharingService"/> by the
/// callers); history stays on this machine.
/// </summary>
public class SavedSearchRepo(string connectionString) : CatalogDbBase(connectionString)
{
    /// <summary>
    /// Searches this close together count as one (the later replaces the earlier), so typing a title or dragging
    /// a slider leaves one history entry rather than one per keystroke or stop.
    /// </summary>
    private static readonly TimeSpan HistoryMergeWindow = TimeSpan.FromSeconds(20);

    /// <summary>Most history entries kept; older ones are dropped.</summary>
    private const int MaxHistory = 1000;

    /// <summary>Uses the app's database. (DI picks this one: it can't resolve a string.)</summary>
    public SavedSearchRepo() : this(ConnectionStringFactory.Build())
    {
    }

    private static string Now() => DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);

    // Stored with "o" from UtcNow ("…Z"), so RoundtripKind reads it back as UTC. (RoundtripKind can't be combined
    // with AdjustToUniversal; ToUniversalTime covers any value written without the Z.)
    private static DateTime ParseUtc(string s) =>
        DateTime.Parse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).ToUniversalTime();

    // ---------- history ----------

    /// <summary>Adds a search to the history (or replaces the latest entry if it was moments ago).</summary>
    public async Task RecordSearchAsync(SearchConfig config, CancellationToken ct = default)
    {
        if (config.IsDefault) return;

        await using var db = await OpenAsync(ct);
        await using var tx = (SqliteTransaction)await db.BeginTransactionAsync(ct);

        long? latestId = null;
        await using (var cmd = db.CreateCommand())
        {
            cmd.CommandText = "SELECT Id, SearchedUtc FROM SearchHistory ORDER BY Id DESC LIMIT 1";
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct) && DateTime.UtcNow - ParseUtc(reader.GetString(1)) < HistoryMergeWindow)
                latestId = reader.GetInt64(0);
        }

        await using (var cmd = db.CreateCommand())
        {
            cmd.CommandText = latestId == null
                ? "INSERT INTO SearchHistory (ConfigKey, Config, SearchedUtc) VALUES (@Key, @Config, @Now)"
                : "UPDATE SearchHistory SET ConfigKey = @Key, Config = @Config, SearchedUtc = @Now WHERE Id = @Id";
            cmd.Parameters.AddWithValue("@Key", config.Key);
            cmd.Parameters.AddWithValue("@Config", config.ToJson());
            cmd.Parameters.AddWithValue("@Now", Now());
            cmd.Parameters.AddWithValue("@Id", latestId ?? 0);
            await cmd.ExecuteNonQueryAsync(ct);
        }

        await using (var cmd = db.CreateCommand())
        {
            cmd.CommandText = """
                              DELETE FROM SearchHistory
                              WHERE Id NOT IN (SELECT Id FROM SearchHistory ORDER BY Id DESC LIMIT @Max)
                              """;
            cmd.Parameters.AddWithValue("@Max", MaxHistory);
            await cmd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
    }

    /// <summary>History, newest first.</summary>
    public async Task<List<SearchHistoryEntry>> GetHistoryAsync(int limit = 200, CancellationToken ct = default)
    {
        await using var db = await OpenAsync(ct);
        await using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT Id, Config, SearchedUtc FROM SearchHistory ORDER BY Id DESC LIMIT @Limit";
        cmd.Parameters.AddWithValue("@Limit", limit);

        var result = new List<SearchHistoryEntry>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            result.Add(new SearchHistoryEntry(reader.GetInt64(0), SearchConfig.FromJson(reader.GetString(1)),
                ParseUtc(reader.GetString(2))));
        return result;
    }

    public async Task DeleteHistoryEntryAsync(long id, CancellationToken ct = default)
    {
        await using var db = await OpenAsync(ct);
        await using var cmd = db.CreateCommand();
        cmd.CommandText = "DELETE FROM SearchHistory WHERE Id = @Id";
        cmd.Parameters.AddWithValue("@Id", id);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task ClearHistoryAsync(CancellationToken ct = default)
    {
        await using var db = await OpenAsync(ct);
        await using var cmd = db.CreateCommand();
        cmd.CommandText = "DELETE FROM SearchHistory";
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>
    /// How often each configuration (by <see cref="SearchConfig.Key"/>) was searched since
    /// <paramref name="sinceUtc"/> (null = ever), and when last.
    /// </summary>
    public async Task<Dictionary<string, (int Count, DateTime LastUtc)>> GetSearchCountsAsync(DateTime? sinceUtc,
        CancellationToken ct = default)
    {
        await using var db = await OpenAsync(ct);
        await using var cmd = db.CreateCommand();
        cmd.CommandText = """
                          SELECT ConfigKey, COUNT(*), MAX(SearchedUtc) FROM SearchHistory
                          WHERE @Since IS NULL OR SearchedUtc >= @Since
                          GROUP BY ConfigKey
                          """;
        cmd.Parameters.AddWithValue("@Since",
            sinceUtc is { } since ? since.ToString("o", CultureInfo.InvariantCulture) : DBNull.Value);

        var result = new Dictionary<string, (int, DateTime)>(StringComparer.Ordinal);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            result[reader.GetString(0)] = (reader.GetInt32(1), ParseUtc(reader.GetString(2)));
        return result;
    }

    // ---------- saved searches ----------

    /// <summary>
    /// Saves a configuration under <paramref name="name"/> (required). Saving one that's already saved renames it
    /// instead. Returns the row id.
    /// </summary>
    public async Task<long> SaveAsync(string name, SearchConfig config, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A saved search needs a title.", nameof(name));

        await using var db = await OpenAsync(ct);
        await using var cmd = db.CreateCommand();
        cmd.CommandText = """
                          INSERT INTO SavedSearches (Name, ConfigKey, Config, CreatedUtc)
                          VALUES (@Name, @Key, @Config, @Now)
                          ON CONFLICT (ConfigKey) DO UPDATE SET Name = excluded.Name, Config = excluded.Config
                          RETURNING Id
                          """;
        cmd.Parameters.AddWithValue("@Name", name);
        cmd.Parameters.AddWithValue("@Key", config.Key);
        cmd.Parameters.AddWithValue("@Config", config.ToJson());
        cmd.Parameters.AddWithValue("@Now", Now());
        return Convert.ToInt64(await cmd.ExecuteScalarAsync(ct));
    }

    /// <summary>Saved searches, most recently opened (or saved) first.</summary>
    public async Task<List<SavedSearch>> GetSavedAsync(CancellationToken ct = default)
    {
        await using var db = await OpenAsync(ct);
        await using var cmd = db.CreateCommand();
        cmd.CommandText = """
                          SELECT Id, Name, Config, CreatedUtc, LastOpenedUtc, OpenCount FROM SavedSearches
                          ORDER BY COALESCE(LastOpenedUtc, CreatedUtc) DESC
                          """;
        var result = new List<SavedSearch>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            result.Add(new SavedSearch(reader.GetInt64(0), reader.GetString(1),
                SearchConfig.FromJson(reader.GetString(2)), ParseUtc(reader.GetString(3)),
                reader.IsDBNull(4) ? null : ParseUtc(reader.GetString(4)), reader.GetInt32(5)));
        return result;
    }

    /// <summary>Keys of every saved configuration (to mark history / trending rows that are already saved).</summary>
    public async Task<HashSet<string>> GetSavedKeysAsync(CancellationToken ct = default)
    {
        await using var db = await OpenAsync(ct);
        await using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT ConfigKey FROM SavedSearches";
        var result = new HashSet<string>(StringComparer.Ordinal);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct)) result.Add(reader.GetString(0));
        return result;
    }

    /// <summary>Counts an opening of a saved configuration (no-op if it isn't saved).</summary>
    public async Task MarkOpenedAsync(SearchConfig config, CancellationToken ct = default)
    {
        await using var db = await OpenAsync(ct);
        await using var cmd = db.CreateCommand();
        cmd.CommandText = """
                          UPDATE SavedSearches SET OpenCount = OpenCount + 1, LastOpenedUtc = @Now
                          WHERE ConfigKey = @Key
                          """;
        cmd.Parameters.AddWithValue("@Now", Now());
        cmd.Parameters.AddWithValue("@Key", config.Key);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task DeleteSavedAsync(long id, CancellationToken ct = default)
    {
        await using var db = await OpenAsync(ct);
        await using var cmd = db.CreateCommand();
        cmd.CommandText = "DELETE FROM SavedSearches WHERE Id = @Id";
        cmd.Parameters.AddWithValue("@Id", id);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
