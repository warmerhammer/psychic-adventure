using ImageViewer_AVN.DataModels.Browser.Catalog;
using Microsoft.Data.Sqlite;

namespace ImageViewer_AVN.Services.Library;

/// <summary>
/// One card of the catalog: a VNDB entry, or an F95zone thread or Steam game VNDB doesn't list. Exactly the cards
/// the home page shows (see CatalogRepo.SearchAsync).
/// </summary>
public sealed record CatalogCardKey(string? VndbId, long? F95ThreadId = null, long? SteamAppId = null)
{
    public static CatalogCardKey Vndb(string id) => new(id);
    public static CatalogCardKey F95(long threadId) => new(null, threadId);
    public static CatalogCardKey Steam(long appId) => new(null, null, appId);

    /// <summary>The id that names the card: the VNDB id when there is one.</summary>
    public string Id => VndbId ?? (F95ThreadId is { } t ? $"f95:{t}" : $"steam:{SteamAppId}");
}

/// <summary>What similarity is judged on: tag names (lowercase), developers (normalized) and engine.</summary>
public sealed record VnProfile(CatalogCardKey Key, IReadOnlySet<string> Tags, IReadOnlySet<string> Developers, string? Engine);

public sealed record SimilarVn(CatalogCardKey Key, double Score);

/// <summary>"Similar visual novels" on the details page. Local for now; a backend can replace it later.</summary>
public interface IRecommendationService
{
    Task<IReadOnlyList<SimilarVn>> SimilarAsync(CatalogCardKey vn, int count = SimilarityScorer.DefaultCount,
        CancellationToken ct = default);
}

/// <summary>
/// Scores how alike two visual novels are: the Jaccard index of their tags (shared tags ÷ all tags), plus a bonus
/// for the same developer and a smaller one for the same engine.
/// </summary>
public static class SimilarityScorer
{
    public const int DefaultCount = 8;
    public const double SameDeveloperBonus = 0.25;
    public const double SameEngineBonus = 0.1;

    public static double Jaccard(IReadOnlySet<string> a, IReadOnlySet<string> b)
    {
        if (a.Count == 0 || b.Count == 0) return 0;
        var shared = a.Count(b.Contains);
        return (double)shared / (a.Count + b.Count - shared);
    }

    public static double Score(VnProfile source, VnProfile candidate)
    {
        var score = Jaccard(source.Tags, candidate.Tags);
        if (source.Developers.Overlaps(candidate.Developers)) score += SameDeveloperBonus;
        if (source.Engine != null && source.Engine == candidate.Engine) score += SameEngineBonus;
        return score;
    }

    /// <summary>The <paramref name="count"/> best candidates (never the source itself, never a score of 0).</summary>
    public static IReadOnlyList<SimilarVn> Rank(VnProfile source, IEnumerable<VnProfile> candidates, int count = DefaultCount) =>
        candidates
            .Where(c => c.Key.Id != source.Key.Id)
            .DistinctBy(c => c.Key.Id)
            .Select(c => new SimilarVn(c.Key, Score(source, c)))
            .Where(s => s.Score > 0)
            .OrderByDescending(s => s.Score)
            .ThenBy(s => s.Key.Id, StringComparer.Ordinal)
            .Take(count)
            .ToList();
}

/// <summary>
/// <see cref="IRecommendationService"/> over the local catalog (VNDB, F95zone and Steam mirrors). Tags come from VNDB
/// when the visual novel is on VNDB (spoiler-free ones), else from F95zone, else from Steam. Candidates are the
/// cards sharing the most tags with it, plus the developer's other visual novels; then <see cref="SimilarityScorer"/>
/// picks the best.
/// </summary>
public sealed class CatalogRecommendationService(string connectionString) : IRecommendationService
{
    private const int CandidatesPerSite = 300;
    private const string EnginePrefix = "engine: ";
    private const string StatusPrefix = "status: ";

    /// <summary>Where a query's IN (…) parameter list goes.</summary>
    private const string InMarker = "@@IN@@";

    // F95zone threads and Steam games with no (existing) VNDB entry: they're cards of their own.
    private const string F95Unmatched =
        "(f.VnId IS NULL OR NOT EXISTS (SELECT 1 FROM VndbVisualNovels v WHERE v.VnId = f.VnId))";

    private const string SteamUnmatched =
        "(s.VnId IS NULL OR NOT EXISTS (SELECT 1 FROM VndbVisualNovels v WHERE v.VnId = s.VnId))";

    public async Task<IReadOnlyList<SimilarVn>> SimilarAsync(CatalogCardKey vn, int count = SimilarityScorer.DefaultCount,
        CancellationToken ct = default)
    {
        await using var db = new SqliteConnection(connectionString);
        await db.OpenAsync(ct);

        var source = (await LoadProfilesAsync(db, [vn], ct)).FirstOrDefault();
        if (source == null || (source.Tags.Count == 0 && source.Developers.Count == 0)) return [];

        var candidates = await FindCandidatesAsync(db, source, ct);
        candidates.RemoveWhere(k => k.Id == vn.Id);
        var profiles = await LoadProfilesAsync(db, candidates, ct);
        return SimilarityScorer.Rank(source, profiles, count);
    }

    // ---------------------------------------------------------------- candidates

    private static async Task<HashSet<CatalogCardKey>> FindCandidatesAsync(SqliteConnection db, VnProfile source,
        CancellationToken ct)
    {
        var found = new HashSet<CatalogCardKey>();
        if (source.Tags.Count > 0)
        {
            var tags = source.Tags.ToList();
            // A VNDB entry's own tag ids use the index; other sources match VNDB tags by name.
            var vndbTags = source.Key.VndbId != null
                ? "t.TagId IN (SELECT TagId FROM VndbVnTags WHERE VnId = $source AND Spoiler = 0)"
                : "lower(t.Name) IN (@@IN@@)";
            await AddAsync(db, found, $"""
                SELECT t.VnId, NULL, NULL FROM VndbVnTags t WHERE t.Spoiler = 0 AND {vndbTags}
                GROUP BY t.VnId ORDER BY COUNT(*) DESC LIMIT {CandidatesPerSite}
                """, tags, ct, source.Key.VndbId);
            await AddAsync(db, found, $"""
                SELECT NULL, t.ThreadId, NULL FROM F95GameTags t JOIN F95Games f ON f.ThreadId = t.ThreadId
                WHERE t.Name IN (@@IN@@) AND {F95Unmatched}
                GROUP BY t.ThreadId ORDER BY COUNT(*) DESC LIMIT {CandidatesPerSite}
                """, tags, ct);
            await AddAsync(db, found, $"""
                SELECT NULL, NULL, t.AppId FROM SteamGameTags t JOIN SteamGames s ON s.AppId = t.AppId
                WHERE t.Name COLLATE NOCASE IN (@@IN@@) AND {SteamUnmatched}
                GROUP BY t.AppId ORDER BY COUNT(*) DESC LIMIT {CandidatesPerSite}
                """, tags, ct);
        }

        if (source.Developers.Count > 0)
        {
            var developers = source.Developers.ToList();
            await AddVndbByDeveloperAsync(db, found, source.Developers, ct);
            await AddAsync(db, found, $"""
                SELECT NULL, f.ThreadId, NULL FROM F95Games f WHERE f.NormCreator IN (@@IN@@) AND {F95Unmatched} LIMIT 50
                """, developers, ct);
            await AddAsync(db, found, $"""
                SELECT NULL, NULL, s.AppId FROM SteamGames s WHERE s.NormDeveloper IN (@@IN@@) AND {SteamUnmatched} LIMIT 50
                """, developers, ct);
        }

        return found;
    }

    /// <summary>Runs a query whose @@IN@@ is an IN list of <paramref name="values"/>; each row is (VnId, ThreadId, AppId).</summary>
    private static async Task AddAsync(SqliteConnection db, HashSet<CatalogCardKey> found, string sql,
        IReadOnlyList<string> values, CancellationToken ct, string? sourceVndbId = null)
    {
        await using var cmd = db.CreateCommand();
        cmd.CommandText = sql.Contains(InMarker, StringComparison.Ordinal) ? sql.Replace(InMarker, InList(cmd, "p", values)) : sql;
        if (sourceVndbId != null) cmd.Parameters.AddWithValue("$source", sourceVndbId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct)) found.Add(ReadKey(reader, 0));
    }

    /// <summary>VNDB stores developer names as written, so they're compared in their normalized form here.</summary>
    private static async Task AddVndbByDeveloperAsync(SqliteConnection db, HashSet<CatalogCardKey> found,
        IReadOnlySet<string> developers, CancellationToken ct)
    {
        await using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT v.VnId, d.value FROM VndbVisualNovels v, json_each(v.Developers) d";
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var added = 0;
        while (added < 50 && await reader.ReadAsync(ct))
        {
            if (reader.IsDBNull(1) || !developers.Contains(CatalogKeys.Normalize(reader.GetString(1)))) continue;
            if (found.Add(CatalogCardKey.Vndb(reader.GetString(0)))) added++;
        }
    }

    // ---------------------------------------------------------------- profiles

    private static async Task<List<VnProfile>> LoadProfilesAsync(SqliteConnection db, IReadOnlyCollection<CatalogCardKey> keys,
        CancellationToken ct)
    {
        var vndb = keys.Where(k => k.VndbId != null).Select(k => k.VndbId!).Distinct().ToList();
        var threads = keys.Where(k => k.VndbId == null && k.F95ThreadId != null).Select(k => k.F95ThreadId!.Value).Distinct().ToList();
        var apps = keys.Where(k => k.VndbId == null && k.F95ThreadId == null && k.SteamAppId != null)
            .Select(k => k.SteamAppId!.Value).Distinct().ToList();

        var tags = new Dictionary<string, HashSet<string>>();
        var developers = new Dictionary<string, HashSet<string>>();
        var engines = new Dictionary<string, string>();
        var exists = new HashSet<string>();

        if (vndb.Count > 0)
        {
            await ReadAsync(db, "SELECT VnId, Developers FROM VndbVisualNovels WHERE VnId IN (@@IN@@)", vndb, r =>
            {
                var id = r.GetString(0);
                exists.Add(id);
                Set(developers, id).UnionWith(ParseNames(r.IsDBNull(1) ? null : r.GetString(1)).Select(CatalogKeys.Normalize)
                    .Where(n => n.Length > 0));
            }, ct);
            await ReadAsync(db, "SELECT VnId, Name FROM VndbVnTags WHERE Spoiler = 0 AND VnId IN (@@IN@@)", vndb,
                r => Set(tags, r.GetString(0)).Add(r.GetString(1).ToLowerInvariant()), ct);
            // The engine is only known from F95zone: the VN's matched thread.
            await ReadAsync(db, $"""
                SELECT f.VnId, t.Name FROM F95Games f JOIN F95GameTags t ON t.ThreadId = f.ThreadId
                WHERE t.Name LIKE '{EnginePrefix}%' AND f.VnId IN (@@IN@@)
                """, vndb, r => engines.TryAdd(r.GetString(0), r.GetString(1)[EnginePrefix.Length..]), ct);
        }

        if (threads.Count > 0)
        {
            var ids = threads.Select(t => t.ToString()).ToList();
            await ReadAsync(db, "SELECT ThreadId, NormCreator FROM F95Games WHERE ThreadId IN (@@IN@@)", ids, r =>
            {
                var id = CatalogCardKey.F95(r.GetInt64(0)).Id;
                exists.Add(id);
                if (r.GetString(1) is { Length: > 0 } creator) Set(developers, id).Add(creator);
            }, ct);
            await ReadAsync(db, "SELECT ThreadId, Name FROM F95GameTags WHERE ThreadId IN (@@IN@@)", ids, r =>
            {
                var id = CatalogCardKey.F95(r.GetInt64(0)).Id;
                var name = r.GetString(1);
                if (name.StartsWith(EnginePrefix, StringComparison.Ordinal)) engines.TryAdd(id, name[EnginePrefix.Length..]);
                else if (!name.StartsWith(StatusPrefix, StringComparison.Ordinal)) Set(tags, id).Add(name);
            }, ct);
        }

        if (apps.Count > 0)
        {
            var ids = apps.Select(a => a.ToString()).ToList();
            await ReadAsync(db, "SELECT AppId, NormDeveloper FROM SteamGames WHERE AppId IN (@@IN@@)", ids, r =>
            {
                var id = CatalogCardKey.Steam(r.GetInt64(0)).Id;
                exists.Add(id);
                if (r.GetString(1) is { Length: > 0 } developer) Set(developers, id).Add(developer);
            }, ct);
            await ReadAsync(db, "SELECT AppId, Name FROM SteamGameTags WHERE AppId IN (@@IN@@)", ids,
                r => Set(tags, CatalogCardKey.Steam(r.GetInt64(0)).Id).Add(r.GetString(1).ToLowerInvariant()), ct);
        }

        return keys
            .Where(k => exists.Contains(k.Id))
            .DistinctBy(k => k.Id)
            .Select(k => new VnProfile(k,
                tags.GetValueOrDefault(k.Id) ?? [],
                developers.GetValueOrDefault(k.Id) ?? [],
                engines.GetValueOrDefault(k.Id)))
            .ToList();
    }

    private static HashSet<string> Set(Dictionary<string, HashSet<string>> map, string id)
    {
        if (!map.TryGetValue(id, out var set)) map[id] = set = new HashSet<string>(StringComparer.Ordinal);
        return set;
    }

    private static IEnumerable<string> ParseNames(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            return System.Text.Json.JsonSerializer.Deserialize<List<string>>(json) ?? [];
        }
        catch (System.Text.Json.JsonException)
        {
            return [];
        }
    }

    private static async Task ReadAsync(SqliteConnection db, string sql, IReadOnlyList<string> values,
        Action<SqliteDataReader> row, CancellationToken ct)
    {
        await using var cmd = db.CreateCommand();
        cmd.CommandText = sql.Replace(InMarker, InList(cmd, "p", values));
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct)) row(reader);
    }

    private static CatalogCardKey ReadKey(SqliteDataReader r, int at) => new(
        r.IsDBNull(at) ? null : r.GetString(at),
        r.IsDBNull(at + 1) ? null : r.GetInt64(at + 1),
        r.IsDBNull(at + 2) ? null : r.GetInt64(at + 2));

    private static string InList(SqliteCommand cmd, string prefix, IReadOnlyList<string> values)
    {
        if (values.Count == 0) return "NULL";
        var names = new List<string>(values.Count);
        for (var i = 0; i < values.Count; i++)
        {
            var name = $"${prefix}{i}";
            cmd.Parameters.AddWithValue(name, values[i]);
            names.Add(name);
        }

        return string.Join(",", names);
    }
}
