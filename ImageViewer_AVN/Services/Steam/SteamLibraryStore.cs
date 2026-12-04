using System.Globalization;
using ImageViewer_AVN.Data.Database;
using Microsoft.Data.Sqlite;

namespace ImageViewer_AVN.Services.Steam;

/// <summary>What the user decided about Steam apps, and which installs the app has already seen.</summary>
public interface ISteamLibraryStore
{
    /// <summary>App id → true ("This is a visual novel") or false (unmarked although the catalog matched it).</summary>
    Task<IReadOnlyDictionary<long, bool>> LoadOverridesAsync(CancellationToken ct = default);

    /// <summary>Saves the user's choice; null removes it (the catalog decides again).</summary>
    Task SetOverrideAsync(long appId, bool? isVn, CancellationToken ct = default);

    /// <summary>App ids seen installed at least once, with when they were first seen.</summary>
    Task<IReadOnlyDictionary<long, DateTimeOffset>> LoadSeenAsync(CancellationToken ct = default);

    /// <summary>Records app ids seen installed for the first time (ids already recorded keep their first time).</summary>
    Task MarkSeenAsync(IReadOnlyCollection<long> appIds, DateTimeOffset at, CancellationToken ct = default);
}

/// <summary>What the local catalog knows about Steam apps (read-only).</summary>
public interface ISteamVnCatalog
{
    Task<SteamCatalogSnapshot> LoadAsync(CancellationToken ct = default);
}

/// <summary>
/// The catalog's view of Steam: which apps are visual novels, and how Steam apps and F95zone threads map to VNDB
/// entries (used to match one visual novel across its ids).
/// </summary>
public sealed record SteamCatalogSnapshot(
    IReadOnlySet<long> VnAppIds,
    IReadOnlyDictionary<long, IReadOnlyList<string>> VndbBySteamApp,
    IReadOnlyDictionary<long, string> VndbByF95Thread)
{
    public static SteamCatalogSnapshot Empty { get; } = new(
        new HashSet<long>(), new Dictionary<long, IReadOnlyList<string>>(), new Dictionary<long, string>());
}

/// <summary>Both stores over the app's SQLite database (tables in schema.sql).</summary>
public sealed class SqliteSteamLibraryStore(IDbConnectionFactory factory) : ISteamLibraryStore, ISteamVnCatalog
{
    // The app shares one connection; commands from this store don't overlap each other.
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<IReadOnlyDictionary<long, bool>> LoadOverridesAsync(CancellationToken ct = default)
    {
        var result = new Dictionary<long, bool>();
        await RunAsync(async cmd =>
        {
            cmd.CommandText = "SELECT AppId, IsVn FROM SteamVnOverrides";
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct)) result[reader.GetInt64(0)] = reader.GetInt64(1) != 0;
        }, ct);
        return result;
    }

    public Task SetOverrideAsync(long appId, bool? isVn, CancellationToken ct = default) =>
        RunAsync(async cmd =>
        {
            if (isVn is { } value)
            {
                cmd.CommandText = """
                    INSERT INTO SteamVnOverrides (AppId, IsVn, UpdatedUtc) VALUES ($app, $isVn, $at)
                    ON CONFLICT (AppId) DO UPDATE SET IsVn = excluded.IsVn, UpdatedUtc = excluded.UpdatedUtc
                    """;
                cmd.Parameters.AddWithValue("$isVn", value ? 1 : 0);
                cmd.Parameters.AddWithValue("$at", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
            }
            else
            {
                cmd.CommandText = "DELETE FROM SteamVnOverrides WHERE AppId = $app";
            }

            cmd.Parameters.AddWithValue("$app", appId);
            await cmd.ExecuteNonQueryAsync(ct);
        }, ct);

    public async Task<IReadOnlyDictionary<long, DateTimeOffset>> LoadSeenAsync(CancellationToken ct = default)
    {
        var result = new Dictionary<long, DateTimeOffset>();
        await RunAsync(async cmd =>
        {
            cmd.CommandText = "SELECT AppId, FirstSeenUtc FROM SteamSeenApps";
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                if (DateTimeOffset.TryParse(reader.GetString(1), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at))
                    result[reader.GetInt64(0)] = at;
        }, ct);
        return result;
    }

    public async Task MarkSeenAsync(IReadOnlyCollection<long> appIds, DateTimeOffset at, CancellationToken ct = default)
    {
        if (appIds.Count == 0) return;
        await _gate.WaitAsync(ct);
        try
        {
            var db = await factory.CreateOpenConnectionAsync();
            await using var tx = (SqliteTransaction)await db.BeginTransactionAsync(ct);
            await using var cmd = db.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "INSERT OR IGNORE INTO SteamSeenApps (AppId, FirstSeenUtc) VALUES ($app, $at)";
            var app = cmd.Parameters.Add("$app", SqliteType.Integer);
            cmd.Parameters.AddWithValue("$at", at.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
            foreach (var id in appIds)
            {
                app.Value = id;
                await cmd.ExecuteNonQueryAsync(ct);
            }

            await tx.CommitAsync(ct);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<SteamCatalogSnapshot> LoadAsync(CancellationToken ct = default)
    {
        var vnApps = new HashSet<long>();
        var vndbBySteam = new Dictionary<long, List<string>>();
        var vndbByF95 = new Dictionary<long, string>();

        await RunAsync(async cmd =>
        {
            // Every Steam catalog row is a visual novel (tagged "Visual Novel" on Steam, or a Steam page VNDB links
            // to), and so is every app a VNDB release links to.
            cmd.CommandText = """
                SELECT AppId, VnId FROM SteamGames
                UNION ALL
                SELECT AppId, VnId FROM VndbSteamLinks
                """;
            await using (var reader = await cmd.ExecuteReaderAsync(ct))
            {
                while (await reader.ReadAsync(ct))
                {
                    var appId = reader.GetInt64(0);
                    vnApps.Add(appId);
                    if (reader.IsDBNull(1)) continue;
                    var vnId = reader.GetString(1).Trim().ToLowerInvariant();
                    if (vnId.Length == 0) continue;
                    if (!vndbBySteam.TryGetValue(appId, out var list)) vndbBySteam[appId] = list = [];
                    if (!list.Contains(vnId)) list.Add(vnId);
                }
            }

            cmd.CommandText = "SELECT ThreadId, VnId FROM F95Games WHERE VnId IS NOT NULL AND VnId <> ''";
            await using (var reader = await cmd.ExecuteReaderAsync(ct))
            {
                while (await reader.ReadAsync(ct))
                    vndbByF95[reader.GetInt64(0)] = reader.GetString(1).Trim().ToLowerInvariant();
            }
        }, ct);

        return new SteamCatalogSnapshot(
            vnApps,
            vndbBySteam.ToDictionary(p => p.Key, p => (IReadOnlyList<string>)p.Value),
            vndbByF95);
    }

    private async Task RunAsync(Func<SqliteCommand, Task> action, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var db = await factory.CreateOpenConnectionAsync();
            await using var cmd = db.CreateCommand();
            await action(cmd);
        }
        finally
        {
            _gate.Release();
        }
    }
}
