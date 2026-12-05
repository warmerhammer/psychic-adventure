using System.Globalization;
using System.Text.RegularExpressions;
using ImageViewer_AVN.Data.Database;
using ImageViewer_AVN.DataModels.Browser.Catalog;
using ImageViewer_AVN.DataModels.Browser.F95;
using ImageViewer_AVN.DataModels.Browser.Store;
using ImageViewer_AVN.Services.Library;
using Microsoft.Data.Sqlite;
using Newtonsoft.Json;

namespace ImageViewer_AVN.Repos.LocalDB;

/// <summary>What the home page asks <see cref="CatalogRepo.SearchAsync"/> for.</summary>
/// <param name="TagNames">Lowercase tag names; every one must apply (from VNDB, F95zone or Steam tags).</param>
/// <param name="ExcludedTagNames">Lowercase tag names none of which may apply (on any of the title's sites).</param>
/// <param name="Sites">Site ids from <see cref="CatalogSites"/>; any one may match. Empty = everything.</param>
/// <param name="Sort">One of <see cref="CatalogRepo.SortOptions"/>' values.</param>
/// <param name="Page">0-based.</param>
/// <param name="WithinDays">
/// Only titles whose date (F95zone: last update; otherwise the VNDB, then Steam, release date) falls in the last
/// N days.
/// Null = all time.
/// </param>
/// <param name="Nsfw">
/// NSFW = a tag containing the word "sex" or "sexual" on any site ("Sexual Content", "vaginal sex", …; not
/// "No Sexual Content" or orientation tags like "Bisexual Protagonist").
/// True = only NSFW titles, false = only titles that aren't, null = both.
/// </param>
/// <param name="MinScore">
/// Lowest Score (10–100 scale, the mean of the sites' ratings; the cards show it ÷ 10). Unrated titles never pass.
/// Null = no limit.
/// </param>
/// <param name="MinEngagement">Fewest VNDB votes + Steam reviews + F95zone likes. Null = no limit.</param>
public record CatalogQuery(
    string? Text,
    IReadOnlyCollection<string> TagNames,
    IReadOnlyCollection<string> Sites,
    string Sort,
    int Page,
    int PageSize,
    int? WithinDays = null,
    bool? Nsfw = null,
    int? MinScore = null,
    int? MinEngagement = null,
    CatalogIds? Ids = null,
    IReadOnlyCollection<CatalogCardKey>? Cards = null,
    IReadOnlyCollection<string>? ExcludedTagNames = null);

/// <summary>
/// Source ids of one title, for <see cref="CatalogRepo.FindAsync"/>. A card matches when any id is on it, directly or
/// through the VNDB entry an F95zone thread or Steam game is matched to.
/// </summary>
public record CatalogIds(string? VndbId, long? F95ThreadId, long? SteamAppId)
{
    public bool IsEmpty => string.IsNullOrWhiteSpace(VndbId) && F95ThreadId == null && SteamAppId == null;
}

/// <summary>A title's tag: the name shown and the name as stored, which <see cref="CatalogQuery.TagNames"/> takes.</summary>
public record CatalogTag(string Name, string QueryName);

/// <summary>
/// The combined catalog behind the home page: every VNDB entry plus every F95zone game and every Steam visual novel.
/// F95zone threads and Steam games that match a VNDB entry are merged into that entry's card (see
/// <see cref="RematchAsync"/>).
/// </summary>
public partial class CatalogRepo(string connectionString) : CatalogDbBase(connectionString)
{
    /// <summary>Uses the app's database. (DI picks this one: it can't resolve a string.)</summary>
    public CatalogRepo() : this(ConnectionStringFactory.Build())
    {
    }

    /// <summary>
    /// Sort orders. A title's rating is the mean of the ratings from whichever sites have one, each on a 10–100
    /// scale: VNDB's rating, Steam's positive-review percentage (search rows only), and F95zone's 0–5 stars × 20.
    /// <para>
    /// "Best" is the equally weighted average of three 0–1 parts:
    /// </para>
    /// <list type="number">
    /// <item><b>Popularity</b>, ranked within each site, because VNDB votes, Steam reviews and F95zone likes come
    /// from different audiences on different scales: a title's popularity on a site is its percentile there (VNDB
    /// entries by votes, Steam visual novels by review count, F95zone games by likes), so a top-1% title on one site
    /// ranks with another's top 1%. It's the average of the three percentiles, with a site the title isn't on counted
    /// as a neutral 0.5. Apart from the title's best site, each site counts as at least 0.5, so being on another site
    /// never lowers it.</item>
    /// <item><b>Engagement</b>: the title's percentile among all titles by total votes + reviews + likes across the
    /// three sites (the engagement number on its card).</item>
    /// <item><b>Rating</b>: the same mean as "Top Rated", ÷ 100, but counting only sites where the rating has at
    /// least <see cref="MinBestVotes"/> votes / reviews / likes. A neutral 0.5 when none do.</item>
    /// </list>
    /// <para>Percentiles are over the whole catalog, so filters don't change a title's standing.</para>
    /// <para>"Engagement" sorts by the raw engagement total (no percentiles), with "Best" breaking ties.</para>
    /// <para>
    /// "Top Rated" puts perfect scores (10.0 as shown) with under <see cref="MinPerfectScoreEngagement"/> engagement
    /// in the same last tier as unrated titles: a handful of 5-star votes says little.
    /// </para>
    /// </summary>
    public static readonly IReadOnlyList<VnSortOption> SortOptions =
    [
        new("Best", "best"),
        new("Top Rated", "rating"),
        new("Engagement", "engagement"),
        new("Newest", "date")
    ];

    /// <summary>
    /// The date a title is filtered and sorted by: F95zone's last update, else the VNDB release date, else the
    /// Steam release date.
    /// </summary>
    private const string DateKeyExpr = """
                                       COALESCE(CASE WHEN f.UpdatedTs > 0 THEN date(f.UpdatedTs, 'unixepoch', 'localtime') END,
                                                CASE WHEN v.Released GLOB '[0-9][0-9][0-9][0-9]*' THEN v.Released END,
                                                s.Released)
                                       """;

    // ---------- matching F95zone threads and Steam games to VNDB entries ----------

    /// <summary>
    /// Recomputes F95Games.VnId and SteamGames.VnId.
    /// <para>
    /// F95zone: a thread matches a VNDB entry whose title or alt title normalizes to the same key. When several
    /// entries share the key, only one whose developer matches the thread's creator counts; with no such developer
    /// the thread stays unmatched rather than guessing.
    /// </para>
    /// <para>
    /// Steam: a game matches the VN whose VNDB release links to its app id. An app linked from several VNs (a bundle)
    /// matches only the one with the same title key, if any. Games VNDB doesn't link fall back to the title rule
    /// above (search rows have no developer, so only unambiguous titles match), against VNs that have no Steam link
    /// of their own: VNDB already knows those VNs' Steam pages. A title-only match is also dropped when both sites
    /// give a release year and they're more than a year apart (different games sharing a generic title).
    /// </para>
    /// </summary>
    /// <returns>Number of threads and games whose match changed.</returns>
    public async Task<int> RematchAsync(CancellationToken ct = default)
    {
        await using var db = await OpenAsync(ct);

        var candidates = new Dictionary<string, List<(string VnId, string[] Devs)>>();
        await using (var cmd = db.CreateCommand())
        {
            cmd.CommandText = """
                              SELECT k.Key, k.VnId, v.Developers
                              FROM VndbTitleKeys k JOIN VndbVisualNovels v ON v.VnId = k.VnId
                              """;
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var devs = (JsonConvert.DeserializeObject<List<string>>(reader.GetString(2)) ?? [])
                    .Select(CatalogKeys.Normalize).Where(d => d.Length > 0).ToArray();
                if (!candidates.TryGetValue(reader.GetString(0), out var list))
                    candidates[reader.GetString(0)] = list = [];
                list.Add((reader.GetString(1), devs));
            }
        }

        var f95Changes = await FindChangesAsync(db, "SELECT ThreadId, NormTitle, NormCreator, VnId FROM F95Games",
            (_, title, creator) => PickMatch(title, creator, candidates), ct);

        var linksByApp = new Dictionary<int, List<string>>();
        await using (var cmd = db.CreateCommand())
        {
            cmd.CommandText = """
                              SELECT l.AppId, l.VnId
                              FROM VndbSteamLinks l JOIN VndbVisualNovels v ON v.VnId = l.VnId
                              """;
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                if (!linksByApp.TryGetValue(reader.GetInt32(0), out var list))
                    linksByApp[reader.GetInt32(0)] = list = [];
                list.Add(reader.GetString(1));
            }
        }

        var linkedVns = linksByApp.Values.SelectMany(v => v).ToHashSet();
        var unlinkedCandidates = candidates
            .Select(kv => (kv.Key, List: kv.Value.Where(c => !linkedVns.Contains(c.VnId)).ToList()))
            .Where(kv => kv.List.Count > 0)
            .ToDictionary(kv => kv.Key, kv => kv.List);

        // Release years, to reject title-only Steam matches between different games that share a generic title
        // ("The Diary" from 2016 on VNDB vs. one from 2025 on Steam).
        var vnYears = await GetYearsAsync<string>(db,
            "SELECT VnId, substr(Released, 1, 4) FROM VndbVisualNovels WHERE Released GLOB '[0-9][0-9][0-9][0-9]*'", ct);
        var appYears = await GetYearsAsync<int>(db,
            "SELECT AppId, substr(Released, 1, 4) FROM SteamGames WHERE Released IS NOT NULL", ct);

        var steamChanges = await FindChangesAsync(db,
            "SELECT AppId, NormTitle, NormDeveloper, VnId FROM SteamGames",
            (appId, title, developer) =>
            {
                var match = PickSteamMatch(appId, title, developer, linksByApp, candidates, unlinkedCandidates);
                if (match == null || linksByApp.ContainsKey(appId)) return match;
                return vnYears.TryGetValue(match, out var vnYear) && appYears.TryGetValue(appId, out var appYear) &&
                       Math.Abs(vnYear - appYear) > 1
                    ? null
                    : match;
            }, ct);

        if (f95Changes.Count + steamChanges.Count == 0) return 0;

        await using var tx = (SqliteTransaction)await db.BeginTransactionAsync(ct);
        await ApplyChangesAsync(db, tx, "UPDATE F95Games SET VnId = @VnId WHERE ThreadId = @Id", f95Changes, ct);
        await ApplyChangesAsync(db, tx, "UPDATE SteamGames SET VnId = @VnId WHERE AppId = @Id", steamChanges, ct);
        await tx.CommitAsync(ct);
        return f95Changes.Count + steamChanges.Count;
    }

    /// <summary>Runs <paramref name="select"/> (id, title key, developer key, current VnId) and lists rows whose match changes.</summary>
    private static async Task<List<(int Id, string? VnId)>> FindChangesAsync(SqliteConnection db, string select,
        Func<int, string, string, string?> pick, CancellationToken ct)
    {
        var changes = new List<(int Id, string? VnId)>();
        await using var cmd = db.CreateCommand();
        cmd.CommandText = select;
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var current = reader.IsDBNull(3) ? null : reader.GetString(3);
            var match = pick(reader.GetInt32(0), reader.GetString(1), reader.GetString(2));
            if (match != current) changes.Add((reader.GetInt32(0), match));
        }

        return changes;
    }

    /// <summary>Runs <paramref name="select"/> (key, 4-digit year text) into a key → year map.</summary>
    private static async Task<Dictionary<TKey, int>> GetYearsAsync<TKey>(SqliteConnection db, string select,
        CancellationToken ct) where TKey : notnull
    {
        var years = new Dictionary<TKey, int>();
        await using var cmd = db.CreateCommand();
        cmd.CommandText = select;
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            if (int.TryParse(reader.GetString(1), out var year))
                years[reader.GetFieldValue<TKey>(0)] = year;
        return years;
    }

    private static async Task ApplyChangesAsync(SqliteConnection db, SqliteTransaction tx, string update,
        IReadOnlyList<(int Id, string? VnId)> changes, CancellationToken ct)
    {
        if (changes.Count == 0) return;
        await using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = update;
        var vnId = cmd.Parameters.Add(new SqliteParameter { ParameterName = "@VnId" });
        var id = cmd.Parameters.Add(new SqliteParameter { ParameterName = "@Id" });
        foreach (var (rowId, match) in changes)
        {
            vnId.Value = Db(match);
            id.Value = rowId;
            await cmd.ExecuteNonQueryAsync(ct);
        }
    }

    internal static string? PickSteamMatch(int appId, string normTitle, string normDeveloper,
        IReadOnlyDictionary<int, List<string>> linksByApp,
        IReadOnlyDictionary<string, List<(string VnId, string[] Devs)>> allCandidates,
        IReadOnlyDictionary<string, List<(string VnId, string[] Devs)>> unlinkedCandidates)
    {
        if (linksByApp.TryGetValue(appId, out var linked))
        {
            if (linked.Count == 1) return linked[0];
            // A bundle (or several VNDB entries on one Steam page): only a VN with the game's own title.
            var sameTitle = allCandidates.TryGetValue(normTitle, out var list)
                ? linked.Where(vn => list.Any(c => c.VnId == vn)).Distinct().ToList()
                : [];
            return sameTitle.Count == 1 ? sameTitle[0] : null;
        }

        return PickMatch(normTitle, normDeveloper, unlinkedCandidates);
    }

    internal static string? PickMatch(string normTitle, string normCreator,
        IReadOnlyDictionary<string, List<(string VnId, string[] Devs)>> candidates)
    {
        // Very short keys ("x", "ai") collide too easily to trust.
        if (normTitle.Length < 3 || !candidates.TryGetValue(normTitle, out var list)) return null;

        var byDeveloper = normCreator.Length == 0
            ? null
            : list.FirstOrDefault(c => c.Devs.Any(d => SameDeveloper(d, normCreator))).VnId;
        if (byDeveloper != null) return byDeveloper;

        return list.Count == 1 ? list[0].VnId : null;
    }

    // "caribdis" vs "caribdisgames": one contains the other (both at least 4 characters).
    private static bool SameDeveloper(string a, string b) =>
        a == b || (a.Length >= 4 && b.Length >= 4 && (a.Contains(b) || b.Contains(a)));

    // ---------- search ----------

    /// <summary>
    /// Fewest votes (VNDB), reviews (Steam) or likes (F95zone) a site's rating needs to count toward "Best".
    /// F95zone doesn't say how many people rated a thread, so its likes stand in.
    /// </summary>
    private const int MinBestVotes = 10;

    /// <summary>
    /// Fewest engagement (votes + reviews + likes) a perfect score needs to rank as rated in "Top Rated".
    /// </summary>
    private const int MinPerfectScoreEngagement = 500;

    /// <summary>Lowest Score (10–100 scale) that the cards show as 10.0. Text, so it's never formatted per culture.</summary>
    private const string PerfectScore = "99.5";

    /// <summary>A card's engagement: VNDB votes + Steam reviews + F95zone likes. Kept in step with ToItem.</summary>
    private const string EngagementExpr =
        "COALESCE(v.VoteCount, 0) + COALESCE(s.ReviewCount, 0) + COALESCE(f.Likes, 0)";

    /// <summary>
    /// A card's Score: the mean of whichever sites rate the title, each on the 10–100 scale (null when none do; see
    /// SortOptions). Kept in step with ToItem.
    /// </summary>
    private static readonly string ScoreExpr = MeanSql(
        "v.Rating",
        "(CASE WHEN s.ReviewCount > 0 THEN s.ReviewPercent * 1.0 END)",
        "(NULLIF(f.Rating, 0) * 20.0)");

    /// <summary>SQL for the mean of the non-null <paramref name="values"/>; null when all are null.</summary>
    private static string MeanSql(params string[] values) =>
        $"(({string.Join(" + ", values.Select(v => $"COALESCE({v}, 0)"))}) * 1.0" +
        $" / NULLIF({string.Join(" + ", values.Select(v => $"({v} IS NOT NULL)"))}, 0))";

    public async Task<VnStorePage> SearchAsync(CatalogQuery q, CancellationToken ct = default)
    {
        await using var db = await OpenAsync(ct);
        await using var cmd = db.CreateCommand();

        var nsfw = q.Nsfw == null ? null : await GetNsfwTagsAsync(db, ct);
        var where = BuildWhere(cmd, q, nsfw);
        var orderBy = q.Sort switch
        {
            // Unrated titles and thinly backed perfect scores last (see SortOptions), then highest rating first.
            "rating" => $"""
                         (Score IS NULL OR (Score >= {PerfectScore}
                                            AND {EngagementExpr} < {MinPerfectScoreEngagement})),
                         Score DESC, Best DESC
                         """,
            // Total votes + reviews + likes, the number on the cards; Best breaks ties.
            "engagement" => $"{EngagementExpr} DESC, Best DESC",
            // Released / updated titles first (newest on top), then planned future releases, then undated.
            "date" => "DateKey IS NULL, DateKey > date('now', 'localtime'), DateKey DESC",
            // "best": popularity, engagement and rating combined (see SortOptions).
            _ => "Best DESC, Score DESC"
        };

        // Per-site popularity percentiles (0 = least, 1 = most), computed over each whole site so filters
        // don't change a title's standing. Only the main query needs them, not the count.
        const string ranks = """
                             , vp AS (SELECT VnId, PERCENT_RANK() OVER (ORDER BY VoteCount) AS P FROM VndbVisualNovels)
                             , fp AS (SELECT ThreadId, PERCENT_RANK() OVER (ORDER BY Likes) AS P FROM F95Games)
                             , sp AS (SELECT AppId, PERCENT_RANK() OVER (ORDER BY ReviewCount) AS P FROM SteamGames)
                             """;
        const string rankJoins = """
                                 LEFT JOIN vp ON vp.VnId = e.VnId
                                 LEFT JOIN fp ON fp.ThreadId = e.ThreadId
                                 LEFT JOIN sp ON sp.AppId = e.AppId
                                 """;

        // cards = one row per card: each VNDB entry (with its best-liked matched F95 thread and most-reviewed matched
        // Steam game, if any), then every F95 thread and every Steam game with no (existing) VNDB match.
        const string entries = """
                               WITH cards AS (
                                   SELECT v.VnId AS VnId,
                                          (SELECT f.ThreadId FROM F95Games f WHERE f.VnId = v.VnId
                                           ORDER BY f.Likes DESC LIMIT 1) AS ThreadId,
                                          (SELECT s.AppId FROM SteamGames s WHERE s.VnId = v.VnId
                                           ORDER BY s.ReviewCount DESC LIMIT 1) AS AppId
                                   FROM VndbVisualNovels v
                                   UNION ALL
                                   SELECT NULL, f.ThreadId, NULL FROM F95Games f
                                   WHERE f.VnId IS NULL
                                      OR NOT EXISTS (SELECT 1 FROM VndbVisualNovels v WHERE v.VnId = f.VnId)
                                   UNION ALL
                                   SELECT NULL, NULL, s.AppId FROM SteamGames s
                                   WHERE s.VnId IS NULL
                                      OR NOT EXISTS (SELECT 1 FROM VndbVisualNovels v WHERE v.VnId = s.VnId)
                               )
                               """;
        const string siteJoins = """
                                 LEFT JOIN VndbVisualNovels v ON v.VnId = e.VnId
                                 LEFT JOIN F95Games f ON f.ThreadId = e.ThreadId
                                 LEFT JOIN SteamGames s ON s.AppId = e.AppId
                                 """;
        const string joins = $"FROM e {siteJoins}";

        // e = cards plus each card's engagement percentile among all cards (before filters, like the per-site
        // percentiles). The count query doesn't need it.
        const string withEngagement = $"""
                                       , e AS (SELECT e.*, PERCENT_RANK() OVER (ORDER BY {EngagementExpr}) AS EP
                                               FROM cards e {siteJoins})
                                       """;
        const string withoutEngagement = ", e AS (SELECT * FROM cards)";

        // The highest percentile among the sites the title is on (-1 = none, which a card never has).
        const string best = "MAX(COALESCE(vp.P, -1), COALESCE(fp.P, -1), COALESCE(sp.P, -1))";

        var score = ScoreExpr;

        // For "Best", only ratings backed by at least MinBestVotes votes / reviews / likes on their site.
        var bestRating = MeanSql(
            $"(CASE WHEN v.VoteCount >= {MinBestVotes} THEN v.Rating END)",
            $"(CASE WHEN s.ReviewCount >= {MinBestVotes} THEN s.ReviewPercent * 1.0 END)",
            $"(CASE WHEN f.Likes >= {MinBestVotes} THEN NULLIF(f.Rating, 0) * 20.0 END)");

        // Average of the three sites' percentiles. The best one counts as is; the other two count as at least 0.5,
        // and a site the title isn't on as 0.5 (so being on another site never hurts). Written as: every site
        // floored at 0.5, with the best one's floor swapped for its real value.
        const string popularity = $"""
                                   (MAX(COALESCE(vp.P, 0.5), 0.5) + MAX(COALESCE(fp.P, 0.5), 0.5)
                                    + MAX(COALESCE(sp.P, 0.5), 0.5) - MAX({best}, 0.5) + MAX({best}, 0)) / 3.0
                                   """;

        cmd.CommandText = $"""
                           {entries}
                           {withEngagement}
                           {ranks}
                           SELECT e.VnId, e.ThreadId,
                                  v.Title, v.Description, v.Developers, v.ImageUrl, v.Rating, v.VoteCount,
                                  v.LengthMinutes, v.Released,
                                  f.Title, f.Creator, f.Version, f.Cover, f.Rating, f.Likes, f.Views, f.UpdatedTs,
                                  e.AppId, s.Title, s.Developer, s.Description, s.Image, s.Released,
                                  s.ReviewPercent, s.ReviewCount, s.ReviewSummary, s.Price,
                                  -- mean of the sites that rate the title (null when none do)
                                  {score} AS Score,
                                  -- popularity, engagement and rating (0..1, no qualifying rating = 0.5), equally weighted
                                  ({popularity} + e.EP + COALESCE({bestRating} / 100.0, 0.5)) / 3.0 AS Best,
                                  {DateKeyExpr} AS DateKey
                           {joins}
                           {rankJoins}
                           {where}
                           ORDER BY {orderBy}
                           LIMIT @Limit OFFSET @Offset
                           """;
        cmd.Parameters.AddWithValue("@Limit", q.PageSize);
        cmd.Parameters.AddWithValue("@Offset", q.Page * q.PageSize);

        var rows = new List<Row>();
        await using (var reader = await cmd.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                rows.Add(new Row(
                    Str(reader, 0), reader.IsDBNull(1) ? null : reader.GetInt32(1),
                    Str(reader, 2), Str(reader, 3), Str(reader, 4), Str(reader, 5),
                    reader.IsDBNull(6) ? null : reader.GetDouble(6),
                    reader.IsDBNull(7) ? 0 : reader.GetInt32(7),
                    reader.IsDBNull(8) ? null : reader.GetInt32(8),
                    Str(reader, 9),
                    Str(reader, 10), Str(reader, 11), Str(reader, 12), Str(reader, 13),
                    reader.IsDBNull(14) ? 0 : reader.GetDouble(14),
                    reader.IsDBNull(15) ? 0 : reader.GetInt32(15),
                    reader.IsDBNull(16) ? 0 : reader.GetInt64(16),
                    reader.IsDBNull(17) ? 0 : reader.GetInt64(17),
                    reader.IsDBNull(18) ? null : reader.GetInt32(18),
                    Str(reader, 19), Str(reader, 20), Str(reader, 21), Str(reader, 22), Str(reader, 23),
                    reader.IsDBNull(24) ? null : reader.GetInt32(24),
                    reader.IsDBNull(25) ? 0 : reader.GetInt32(25),
                    Str(reader, 26), Str(reader, 27)));
            }
        }

        // Total for "N visual novels found" and the page count (same filters, no paging).
        cmd.CommandText = $"{entries} {withoutEngagement} SELECT COUNT(*) {joins} {where}";
        var total = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));

        var vnIds = rows.Where(r => r.VnId != null).Select(r => r.VnId!).ToList();
        var threadIds = rows.Where(r => r.ThreadId != null).Select(r => r.ThreadId!.Value).ToList();
        var vnTags = await GetVnTagsAsync(db, vnIds, ct);
        var appIds = rows.Where(r => r.AppId != null).Select(r => r.AppId!.Value).ToList();
        var f95Tags = await GetF95TagsAsync(db, threadIds, ct);
        var steamTags = await GetSteamTagsAsync(db, appIds, ct);
        var stores = await GetStoresAsync(db, vnIds, ct);
        // Unless the slider is on Safe, every sexual-content tag goes on the card; selected tags always do.
        var pinned = await GetPinnedTagsAsync(db, vnIds, threadIds, appIds, q.TagNames,
            includeSexual: q.Nsfw != false, ct);

        var items = rows.Select(r => ToItem(r,
            vnTags.GetValueOrDefault(r.VnId ?? "") ?? [],
            r.ThreadId is { } tid ? f95Tags.GetValueOrDefault(tid) ?? [] : [],
            r.AppId is { } aid ? steamTags.GetValueOrDefault(aid) ?? [] : [],
            stores.GetValueOrDefault(r.VnId ?? "") ?? [],
            pinned.For(r))).ToList();

        return new VnStorePage(items, total, (q.Page + 1) * q.PageSize < total);
    }

    /// <summary>
    /// Catalog cards that may be the visual novel in a library folder, best first: titles (VNDB, F95zone, Steam) that
    /// the folder's name contains, or that contain it, compared normalized (<see cref="CatalogKeys.Normalize"/>), so
    /// "thefiancee-2.1 gold" finds "The Fiancée" and "True Bond c1p6s" finds "True Bond". Closest length first.
    /// Suggestions only: the user confirms one.
    /// </summary>
    public async Task<List<VnStoreItem>> FindTitleMatchesAsync(string title, int limit = 5,
        CancellationToken ct = default)
    {
        var key = CatalogKeys.Normalize(title);
        if (key.Length < MinMatchKeyLength) return [];

        var hits = new List<CatalogIds>();
        await using (var db = await OpenAsync(ct))
        await using (var cmd = db.CreateCommand())
        {
            cmd.CommandText = $"""
                               SELECT Site, Id, Key FROM (
                                   SELECT 'f95' AS Site, CAST(ThreadId AS TEXT) AS Id, NormTitle AS Key FROM F95Games
                                   UNION ALL
                                   SELECT 'steam', CAST(AppId AS TEXT), NormTitle FROM SteamGames
                                   UNION ALL
                                   SELECT 'vndb', VnId, Key FROM VndbTitleKeys)
                               WHERE (length(Key) >= {MinMatchKeyLength} AND instr(@Key, Key) > 0)
                                  OR instr(Key, @Key) > 0
                               ORDER BY abs(length(Key) - length(@Key)), length(Key) DESC
                               LIMIT @Max
                               """;
            cmd.Parameters.AddWithValue("@Key", key);
            cmd.Parameters.AddWithValue("@Max", limit * 3); // the same title often comes from two or three sites
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var id = reader.GetString(1);
                hits.Add(reader.GetString(0) switch
                {
                    "f95" => new CatalogIds(null, long.Parse(id), null),
                    "steam" => new CatalogIds(null, null, long.Parse(id)),
                    _ => new CatalogIds(id, null, null)
                });
            }
        }

        // One card per title: an F95zone thread or Steam game matched to a VNDB entry is that entry's card.
        var cards = new List<VnStoreItem>();
        foreach (var ids in hits)
        {
            if (cards.Count >= limit) break;
            if (await FindAsync(ids, ct) is not { } card) continue;
            if (cards.Any(c => c.VndbId == card.VndbId && c.F95ThreadId == card.F95ThreadId && c.SteamAppId == card.SteamAppId))
                continue;
            cards.Add(card);
        }

        return cards;
    }

    /// <summary>Shorter titles ("Bond", "Care") match inside too many folder names to be worth suggesting.</summary>
    private const int MinMatchKeyLength = 4;

    /// <summary>The catalog card for one title (see <see cref="CatalogIds"/>); null when the catalog doesn't have it.</summary>
    public async Task<VnStoreItem?> FindAsync(CatalogIds ids, CancellationToken ct = default)
    {
        if (ids.IsEmpty) return null;
        var page = await SearchAsync(new CatalogQuery(null, [], [], "best", 0, 1, Ids: ids), ct);
        return page.Items.FirstOrDefault();
    }

    /// <summary>
    /// Every tag of one title from all three sites, for the gallery: VNDB's non-spoiler tags (highest rated first), then
    /// Steam's (by rank), then F95zone's. The same name from two sites is listed once. A title is found by its own ids
    /// and through its VNDB entry (F95zone threads and Steam games matched to it).
    /// </summary>
    public async Task<List<CatalogTag>> GetAllTagsAsync(string? vndbId, long? f95ThreadId, long? steamAppId,
        CancellationToken ct = default)
    {
        var vn = string.IsNullOrWhiteSpace(vndbId) ? null : vndbId.Trim().ToLowerInvariant();
        if (vn == null && f95ThreadId == null && steamAppId == null) return [];

        await using var db = await OpenAsync(ct);
        await using var cmd = db.CreateCommand();
        cmd.CommandText = """
                          SELECT Name, 0 AS Src, -Rating AS Ord FROM VndbVnTags WHERE VnId = @Vn AND Spoiler = 0
                          UNION ALL
                          SELECT Name, 1, Rank FROM SteamGameTags
                          WHERE AppId = @App OR AppId IN (SELECT AppId FROM SteamGames WHERE VnId = @Vn)
                          UNION ALL
                          SELECT Name, 2, 0 FROM F95GameTags
                          WHERE ThreadId = @Thread OR ThreadId IN (SELECT ThreadId FROM F95Games WHERE VnId = @Vn)
                          ORDER BY Src, Ord, Name
                          """;
        cmd.Parameters.AddWithValue("@Vn", Db(vn));
        cmd.Parameters.AddWithValue("@App", Db(steamAppId));
        cmd.Parameters.AddWithValue("@Thread", Db(f95ThreadId));

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<CatalogTag>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var name = reader.GetString(0);
            var display = reader.GetInt32(1) == 2 ? F95DisplayName(name) : name;
            if (seen.Add(display)) result.Add(new CatalogTag(display, name));
        }

        return result;
    }

    /// <summary>
    /// Titles like this one, for the gallery: the most popular titles that share its strongest tags (first its top two
    /// together, then each of its top three alone), never the title itself.
    /// </summary>
    /// <param name="tags">The title's tags, strongest first (see <see cref="GetAllTagsAsync"/>).</param>
    /// <param name="self">The title's own card, to leave out; null when the catalog doesn't have it.</param>
    public async Task<List<VnStoreItem>> GetRecommendedAsync(IReadOnlyList<CatalogTag> tags, VnStoreItem? self,
        int count = 12, CancellationToken ct = default)
    {
        // Engine and status tags (F95zone) say nothing about what a visual novel is about.
        var names = tags.Select(t => t.QueryName)
            .Where(n => !n.StartsWith("engine:", StringComparison.OrdinalIgnoreCase)
                        && !n.StartsWith("status:", StringComparison.OrdinalIgnoreCase))
            .Take(3).ToList();
        if (names.Count == 0) return [];

        var rounds = new List<string[]>();
        if (names.Count >= 2) rounds.Add([names[0], names[1]]);
        rounds.AddRange(names.Select(n => new[] { n }));

        var result = new List<VnStoreItem>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (self != null) seen.Add(Key(self));
        foreach (var round in rounds)
        {
            if (result.Count >= count) break;
            var page = await SearchAsync(new CatalogQuery(null, round, [], "best", 0, count + 1), ct);
            foreach (var item in page.Items)
            {
                if (result.Count >= count) break;
                if (seen.Add(Key(item))) result.Add(item);
            }
        }

        return result;

        static string Key(VnStoreItem item) =>
            item.VndbId ?? (string.IsNullOrEmpty(item.StoreUrl) ? item.Title : item.StoreUrl);
    }

    /// <summary>
    /// SQL that is true when the tag <paramref name="column"/> contains the whole word "sex" or "sexual"
    /// ("Sexual Content", "vaginal sex", "Double Penetration (Group Sex)"). Not matched: "No Sexual Content",
    /// "Non-sexual Cosplay" and orientation tags like "Bisexual Protagonist" or "Homosexual Hero".
    /// </summary>
    private static string NsfwTagSql(string column)
    {
        // Lowercased and padded with spaces, with parentheses turned into spaces, so a word match is a LIKE.
        var words = $"(' ' || REPLACE(REPLACE(LOWER({column}), '(', ' '), ')', ' ') || ' ')";
        return $"(({words} LIKE '% sex %' OR {words} LIKE '% sexual %') AND LOWER({column}) NOT LIKE 'no %')";
    }

    /// <summary>The tags that mark a title NSFW on each site (see <see cref="NsfwTagSql"/>).</summary>
    private sealed record NsfwTags(List<object> VndbTagIds, List<object> F95Names, List<object> SteamNames);

    // Finding the tags scans every tag row (about a second), so the result is kept for a while; new tags
    // only appear when a sync adds titles.
    private static readonly TimeSpan NsfwTagsLifetime = TimeSpan.FromMinutes(30);
    private static readonly SemaphoreSlim NsfwTagsLock = new(1, 1);
    private static NsfwTags? _nsfwTags;
    private static DateTime _nsfwTagsLoadedUtc;

    private static async Task<NsfwTags> GetNsfwTagsAsync(SqliteConnection db, CancellationToken ct)
    {
        await NsfwTagsLock.WaitAsync(ct);
        try
        {
            if (_nsfwTags != null && DateTime.UtcNow - _nsfwTagsLoadedUtc < NsfwTagsLifetime) return _nsfwTags;

            async Task<List<object>> ReadAsync(string sql)
            {
                await using var cmd = db.CreateCommand();
                cmd.CommandText = sql;
                var values = new List<object>();
                await using var reader = await cmd.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct)) values.Add(reader.GetString(0));
                return values;
            }

            _nsfwTags = new NsfwTags(
                await ReadAsync($"SELECT DISTINCT TagId FROM VndbVnTags WHERE {NsfwTagSql("Name")}"),
                await ReadAsync($"SELECT DISTINCT Name FROM F95GameTags WHERE {NsfwTagSql("Name")}"),
                await ReadAsync($"SELECT DISTINCT Name FROM SteamGameTags WHERE {NsfwTagSql("Name")}"));
            _nsfwTagsLoadedUtc = DateTime.UtcNow;
            return _nsfwTags;
        }
        finally
        {
            NsfwTagsLock.Release();
        }
    }


    private static string BuildWhere(SqliteCommand cmd, CatalogQuery q, NsfwTags? nsfw)
    {
        var where = new List<string>();

        if (q.Cards != null)
        {
            // Only these cards (similar visual novels, the wishlist): a VNDB entry, or a thread / game without one.
            var vn = q.Cards.Where(c => c.VndbId != null).Select(c => (object)c.VndbId!).ToList();
            var threads = q.Cards.Where(c => c.VndbId == null && c.F95ThreadId != null).Select(c => (object)c.F95ThreadId!).ToList();
            var apps = q.Cards.Where(c => c.VndbId == null && c.F95ThreadId == null && c.SteamAppId != null)
                .Select(c => (object)c.SteamAppId!).ToList();
            where.Add($"""
                       (e.VnId IN ({AddInList(cmd, "CardVn", vn)})
                        OR (e.VnId IS NULL AND e.ThreadId IN ({AddInList(cmd, "CardF95", threads)}))
                        OR (e.VnId IS NULL AND e.ThreadId IS NULL AND e.AppId IN ({AddInList(cmd, "CardApp", apps)})))
                       """);
        }

        if (!string.IsNullOrWhiteSpace(q.Text))
        {
            where.Add("""
                      (v.Title LIKE @Text OR v.AltTitle LIKE @Text OR v.Developers LIKE @Text
                       OR f.Title LIKE @Text OR f.Creator LIKE @Text
                       OR s.Title LIKE @Text OR s.Developer LIKE @Text)
                      """);
            cmd.Parameters.AddWithValue("@Text", $"%{q.Text.Trim()}%");
        }

        if (q.Sites.Count > 0)
        {
            var any = new List<string>();
            if (q.Sites.Contains(CatalogSites.F95)) any.Add("e.ThreadId IS NOT NULL");
            // Steam: a game from the Steam mirror, or a VNDB release linking to Steam (below).
            if (q.Sites.Contains(CatalogSites.Steam)) any.Add("e.AppId IS NOT NULL");
            if (q.Sites.Contains(CatalogSites.Vndb)) any.Add("e.VnId IS NOT NULL");
            var stores = q.Sites.Where(s => s is not (CatalogSites.F95 or CatalogSites.Vndb)).ToList();
            if (stores.Count > 0)
                any.Add($"""
                         EXISTS (SELECT 1 FROM VndbVnStores st WHERE st.VnId = e.VnId
                                 AND st.Store IN ({AddInList(cmd, "Store", stores)}))
                         """);
            where.Add($"({string.Join(" OR ", any)})");
        }

        if (q.WithinDays is { } days)
        {
            // Dates are 'YYYY-MM-DD' text, so a string comparison works. Month- or year-only release dates
            // ("2024-05") sort before any day in that month and drop out of short ranges.
            // Capped at today: VNDB lists planned releases with future dates.
            where.Add($"{DateKeyExpr} BETWEEN @Since AND @Today");
            // Local dates, like the cards (F95zone timestamps are converted with 'localtime' above).
            cmd.Parameters.AddWithValue("@Since", DateTime.Today.AddDays(-days).ToString("yyyy-MM-dd"));
            cmd.Parameters.AddWithValue("@Today", DateTime.Today.ToString("yyyy-MM-dd"));
        }

        if (q.Ids is { IsEmpty: false } ids)
        {
            // Absent ids are NULL parameters, and comparisons with NULL are never true.
            where.Add("""
                      (e.VnId = @IdVn OR e.ThreadId = @IdF95 OR e.AppId = @IdSteam
                       OR e.VnId IN (SELECT fi.VnId FROM F95Games fi WHERE fi.ThreadId = @IdF95)
                       OR e.VnId IN (SELECT si.VnId FROM SteamGames si WHERE si.AppId = @IdSteam))
                      """);
            cmd.Parameters.AddWithValue("@IdVn",
                string.IsNullOrWhiteSpace(ids.VndbId) ? DBNull.Value : ids.VndbId.Trim().ToLowerInvariant());
            cmd.Parameters.AddWithValue("@IdF95", (object?)ids.F95ThreadId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@IdSteam", (object?)ids.SteamAppId ?? DBNull.Value);
        }

        if (q.MinScore is { } minScore)
        {
            // Less half a display step: the cards round Score ÷ 10 to one decimal, so a card showing 7.0 (Score
            // 69.5 or more) passes "7+".
            where.Add($"{ScoreExpr} >= @MinScore");
            cmd.Parameters.AddWithValue("@MinScore", minScore - 0.5);
        }

        if (q.MinEngagement is { } minEngagement)
        {
            where.Add($"({EngagementExpr}) >= @MinEngagement");
            cmd.Parameters.AddWithValue("@MinEngagement", minEngagement);
        }

        if (nsfw != null && q.Nsfw is { } onlyNsfw)
        {
            // Spoiler tags count too: whether a title is NSFW shouldn't depend on spoiler settings.
            // The unary + keeps SQLite from probing the primary key once per listed tag; scanning each title's
            // own tags against the list is several times faster.
            var hasNsfwTag = $"""
                              (EXISTS (SELECT 1 FROM VndbVnTags t WHERE t.VnId = e.VnId
                                       AND +t.TagId IN ({AddInList(cmd, "NsfwV", nsfw.VndbTagIds)}))
                               OR EXISTS (SELECT 1 FROM F95GameTags g WHERE g.ThreadId = e.ThreadId
                                          AND +g.Name IN ({AddInList(cmd, "NsfwF", nsfw.F95Names)}))
                               OR EXISTS (SELECT 1 FROM SteamGameTags st WHERE st.AppId = e.AppId
                                          AND +st.Name IN ({AddInList(cmd, "NsfwS", nsfw.SteamNames)})))
                              """;
            where.Add(onlyNsfw ? hasNsfwTag : $"NOT {hasNsfwTag}");
        }

        var i = 0;
        foreach (var tag in q.TagNames)
            where.Add(HasTag(cmd, $"@Tag{i++}", tag));

        // Excluded tags: a title with any of them, on any of its sites, is left out.
        i = 0;
        foreach (var tag in q.ExcludedTagNames ?? [])
            where.Add("NOT " + HasTag(cmd, $"@NotTag{i++}", tag));

        return where.Count == 0 ? "" : "WHERE " + string.Join("\n  AND ", where);
    }

    /// <summary>The title has <paramref name="tag"/> on VNDB (not as a spoiler), F95zone or Steam.</summary>
    private static string HasTag(SqliteCommand cmd, string name, string tag)
    {
        cmd.Parameters.AddWithValue(name, tag);
        return $"""
                (EXISTS (SELECT 1 FROM VndbVnTags t WHERE t.VnId = e.VnId AND t.Spoiler = 0
                         AND t.Name = {name} COLLATE NOCASE)
                 OR EXISTS (SELECT 1 FROM F95GameTags g WHERE g.ThreadId = e.ThreadId AND g.Name = {name})
                 OR EXISTS (SELECT 1 FROM SteamGameTags st WHERE st.AppId = e.AppId
                            AND st.Name = {name} COLLATE NOCASE))
                """;
    }

    /// <summary>
    /// Tag dropdown entries: the most-used non-spoiler VNDB tags plus every F95zone tag, engine and status
    /// present in the mirror. Ids are lowercase names, so the same tag from both sites is one entry.
    /// </summary>
    public async Task<List<VnTagOption>> GetTagOptionsAsync(int vndbLimit = 400, CancellationToken ct = default)
    {
        await using var db = await OpenAsync(ct);
        var byId = new Dictionary<string, string>(StringComparer.Ordinal);

        await using (var cmd = db.CreateCommand())
        {
            cmd.CommandText = """
                              SELECT MAX(Name) FROM VndbVnTags WHERE Spoiler = 0
                              GROUP BY TagId ORDER BY COUNT(*) DESC LIMIT @Limit
                              """;
            cmd.Parameters.AddWithValue("@Limit", vndbLimit);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                byId.TryAdd(reader.GetString(0).ToLowerInvariant(), reader.GetString(0));
        }

        await using (var cmd = db.CreateCommand())
        {
            cmd.CommandText = "SELECT DISTINCT Name FROM F95GameTags";
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                byId.TryAdd(reader.GetString(0), F95DisplayName(reader.GetString(0)));
        }

        // Steam tags on a handful of games or more (the rarest ones are mostly noise).
        await using (var cmd = db.CreateCommand())
        {
            cmd.CommandText = """
                              SELECT MAX(Name) FROM SteamGameTags
                              GROUP BY Name COLLATE NOCASE HAVING COUNT(*) >= 3
                              """;
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                byId.TryAdd(reader.GetString(0).ToLowerInvariant(), reader.GetString(0));
        }

        return byId.Select(kv => new VnTagOption(kv.Key, kv.Value))
            .OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// The cards for <paramref name="cards"/> (similar visual novels, the wishlist), in the order given. Cards the
    /// catalog no longer has are left out.
    /// </summary>
    public async Task<IReadOnlyList<VnStoreItem>> GetCardsAsync(IReadOnlyList<CatalogCardKey> cards,
        CancellationToken ct = default)
    {
        if (cards.Count == 0) return [];
        var page = await SearchAsync(new CatalogQuery(null, [], [], "best", 0, cards.Count, Cards: cards), ct);
        var byId = page.Items.GroupBy(i => i.CardKey.Id).ToDictionary(g => g.Key, g => g.First());
        return cards.Select(c => byId.GetValueOrDefault(c.Id)).OfType<VnStoreItem>().ToList();
    }

    /// <summary>
    /// Every tag of a card, for the details page: VNDB's spoiler-free tags (most applicable first), then F95zone's and
    /// Steam's that VNDB doesn't have.
    /// </summary>
    public async Task<IReadOnlyList<string>> GetAllTagsAsync(CatalogCardKey card, CancellationToken ct = default)
    {
        await using var db = await OpenAsync(ct);
        var tags = new List<string>();
        if (card.VndbId is { } vnId)
        {
            await using var vndb = db.CreateCommand();
            vndb.CommandText = "SELECT Name FROM VndbVnTags WHERE VnId = @Vn AND Spoiler = 0 ORDER BY Rating DESC, Name";
            vndb.Parameters.AddWithValue("@Vn", vnId);
            await using var reader = await vndb.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct)) tags.Add(reader.GetString(0));
        }

        // A VNDB card shows its best-liked matched thread's and most-reviewed matched game's tags too.
        await using var cmd = db.CreateCommand();
        cmd.CommandText = """
                          SELECT COALESCE(@Thread, (SELECT ThreadId FROM F95Games WHERE VnId = @Vn ORDER BY Likes DESC LIMIT 1)),
                                 COALESCE(@App, (SELECT AppId FROM SteamGames WHERE VnId = @Vn ORDER BY ReviewCount DESC LIMIT 1))
                          """;
        cmd.Parameters.AddWithValue("@Vn", Db(card.VndbId));
        cmd.Parameters.AddWithValue("@Thread", Db(card.F95ThreadId));
        cmd.Parameters.AddWithValue("@App", Db(card.SteamAppId));
        int? thread = null, app = null;
        await using (var reader = await cmd.ExecuteReaderAsync(ct))
        {
            if (await reader.ReadAsync(ct))
            {
                thread = reader.IsDBNull(0) ? null : reader.GetInt32(0);
                app = reader.IsDBNull(1) ? null : reader.GetInt32(1);
            }
        }

        if (thread is { } t) tags.AddRange((await GetF95TagsAsync(db, [t], ct)).GetValueOrDefault(t) ?? []);
        if (app is { } a) tags.AddRange((await GetSteamTagsAsync(db, [a], ct)).GetValueOrDefault(a) ?? []);
        return tags.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>How many entries each source holds, for the "building catalog" notice.</summary>
    public async Task<(int Vndb, int F95, int Steam)> CountSourcesAsync(CancellationToken ct = default)
    {
        await using var db = await OpenAsync(ct);
        await using var cmd = db.CreateCommand();
        cmd.CommandText = """
                          SELECT (SELECT COUNT(*) FROM VndbVisualNovels), (SELECT COUNT(*) FROM F95Games),
                                 (SELECT COUNT(*) FROM SteamGames)
                          """;
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        await reader.ReadAsync(ct);
        return (reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2));
    }

    // ---------- per-page lookups ----------

    private static async Task<Dictionary<string, List<string>>> GetVnTagsAsync(
        SqliteConnection db, IReadOnlyList<string> vnIds, CancellationToken ct)
    {
        var result = new Dictionary<string, List<string>>();
        if (vnIds.Count == 0) return result;

        await using var cmd = db.CreateCommand();
        cmd.CommandText = $"""
                           SELECT VnId, Name FROM VndbVnTags
                           WHERE VnId IN ({AddInList(cmd, "Vn", vnIds)}) AND Spoiler = 0
                           ORDER BY Rating DESC
                           """;
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var id = reader.GetString(0);
            if (!result.TryGetValue(id, out var list)) result[id] = list = [];
            if (list.Count < 10) list.Add(reader.GetString(1));
        }

        return result;
    }

    private static async Task<Dictionary<int, List<string>>> GetF95TagsAsync(
        SqliteConnection db, IReadOnlyList<int> threadIds, CancellationToken ct)
    {
        var result = new Dictionary<int, List<string>>();
        if (threadIds.Count == 0) return result;

        await using var cmd = db.CreateCommand();
        // Engine / status first (they're the most useful on F95zone cards), then thread tags.
        cmd.CommandText = $"""
                           SELECT ThreadId, Name FROM F95GameTags
                           WHERE ThreadId IN ({AddInList(cmd, "T", threadIds.Cast<object>())})
                           ORDER BY (Name LIKE 'engine: %' OR Name LIKE 'status: %') DESC, Name
                           """;
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var id = reader.GetInt32(0);
            if (!result.TryGetValue(id, out var list)) result[id] = list = [];
            list.Add(F95DisplayName(reader.GetString(1)));
        }

        return result;
    }

    private static async Task<Dictionary<int, List<string>>> GetSteamTagsAsync(
        SqliteConnection db, IReadOnlyList<int> appIds, CancellationToken ct)
    {
        var result = new Dictionary<int, List<string>>();
        if (appIds.Count == 0) return result;

        await using var cmd = db.CreateCommand();
        cmd.CommandText = $"""
                           SELECT AppId, Name FROM SteamGameTags
                           WHERE AppId IN ({AddInList(cmd, "A", appIds.Cast<object>())})
                           ORDER BY Rank
                           """;
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var id = reader.GetInt32(0);
            if (!result.TryGetValue(id, out var list)) result[id] = list = [];
            if (list.Count < 10) list.Add(reader.GetString(1));
        }

        return result;
    }

    /// <summary>A page's pinned tags (see <see cref="GetPinnedTagsAsync"/>), by site, display names.</summary>
    private sealed class PinnedTags
    {
        public Dictionary<string, List<PinnedTag>> Vndb { get; } = [];
        public Dictionary<int, List<PinnedTag>> F95 { get; } = [];
        public Dictionary<int, List<PinnedTag>> Steam { get; } = [];

        /// <summary>
        /// The card's pinned tags: selected tags first, then sexual-content tags, each in site order (VNDB by
        /// rating, then F95zone, then Steam by rank), without duplicates.
        /// </summary>
        public List<string> For(Row r)
        {
            var all = (r.VnId is { } vn ? Vndb.GetValueOrDefault(vn) ?? [] : [])
                .Concat(r.ThreadId is { } tid ? F95.GetValueOrDefault(tid) ?? [] : [])
                .Concat(r.AppId is { } aid ? Steam.GetValueOrDefault(aid) ?? [] : [])
                .ToList();
            return all.Where(t => t.IsSelected).Concat(all.Where(t => !t.IsSelected))
                .Select(t => t.Name)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }

    private sealed record PinnedTag(string Name, bool IsSelected);

    /// <summary>
    /// Tags that go on a card ahead of its usual top tags, with no limit: the tags the user filters by
    /// (<paramref name="selected"/>, lowercase names) and, when <paramref name="includeSexual"/>, every
    /// sexual-content tag (<see cref="NsfwTagSql"/>; spoiler tags included, as in the filter).
    /// </summary>
    private static async Task<PinnedTags> GetPinnedTagsAsync(SqliteConnection db, IReadOnlyList<string> vnIds,
        IReadOnlyList<int> threadIds, IReadOnlyList<int> appIds, IReadOnlyCollection<string> selected,
        bool includeSexual, CancellationToken ct)
    {
        var result = new PinnedTags();
        if (!includeSexual && selected.Count == 0) return result;

        // "(<selected>) AS IsSelected ... WHERE <selected> OR <sexual>" for one site's tag table.
        string Filter(string selectedSql) =>
            includeSexual ? $"(({selectedSql}) OR {NsfwTagSql("Name")})" : $"({selectedSql})";

        async Task ReadAsync<TKey>(SqliteCommand cmd, Dictionary<TKey, List<PinnedTag>> into,
            Func<SqliteDataReader, TKey> key, Func<string, string> display) where TKey : notnull
        {
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var id = key(reader);
                if (!into.TryGetValue(id, out var list)) into[id] = list = [];
                list.Add(new PinnedTag(display(reader.GetString(1)), reader.GetInt64(2) != 0));
            }
        }

        if (vnIds.Count > 0)
        {
            await using var cmd = db.CreateCommand();
            // Selected VNDB tags match non-spoiler tags only, like the tag filter.
            var sel = $"Spoiler = 0 AND LOWER(Name) IN ({AddInList(cmd, "PinSel", selected)})";
            cmd.CommandText = $"""
                               SELECT VnId, Name, COALESCE(({sel}), 0) FROM VndbVnTags
                               WHERE VnId IN ({AddInList(cmd, "PinVn", vnIds)}) AND {Filter(sel)}
                               ORDER BY Rating DESC
                               """;
            await ReadAsync(cmd, result.Vndb, r => r.GetString(0), n => n);
        }

        if (threadIds.Count > 0)
        {
            await using var cmd = db.CreateCommand();
            // F95zone tag names are stored lowercase.
            var sel = $"Name IN ({AddInList(cmd, "PinSel", selected)})";
            cmd.CommandText = $"""
                               SELECT ThreadId, Name, COALESCE(({sel}), 0) FROM F95GameTags
                               WHERE ThreadId IN ({AddInList(cmd, "PinT", threadIds.Cast<object>())})
                                 AND {Filter(sel)}
                               ORDER BY Name
                               """;
            await ReadAsync(cmd, result.F95, r => r.GetInt32(0), F95DisplayName);
        }

        if (appIds.Count > 0)
        {
            await using var cmd = db.CreateCommand();
            var sel = $"LOWER(Name) IN ({AddInList(cmd, "PinSel", selected)})";
            cmd.CommandText = $"""
                               SELECT AppId, Name, COALESCE(({sel}), 0) FROM SteamGameTags
                               WHERE AppId IN ({AddInList(cmd, "PinA", appIds.Cast<object>())}) AND {Filter(sel)}
                               ORDER BY Rank
                               """;
            await ReadAsync(cmd, result.Steam, r => r.GetInt32(0), n => n);
        }

        return result;
    }

    private static async Task<Dictionary<string, HashSet<string>>> GetStoresAsync(
        SqliteConnection db, IReadOnlyList<string> vnIds, CancellationToken ct)
    {
        var result = new Dictionary<string, HashSet<string>>();
        if (vnIds.Count == 0) return result;

        await using var cmd = db.CreateCommand();
        cmd.CommandText = $"SELECT VnId, Store FROM VndbVnStores WHERE VnId IN ({AddInList(cmd, "Vn", vnIds)})";
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var id = reader.GetString(0);
            if (!result.TryGetValue(id, out var set)) result[id] = set = [];
            set.Add(reader.GetString(1));
        }

        return result;
    }

    // ---------- mapping ----------

    private sealed record Row(
        string? VnId, int? ThreadId,
        string? VTitle, string? VDescription, string? VDevelopers, string? VImage, double? VRating, int VVotes,
        int? VLength, string? VReleased,
        string? FTitle, string? FCreator, string? FVersion, string? FCover, double FRating, int FLikes, long FViews,
        long FUpdatedTs,
        int? AppId, string? STitle, string? SDeveloper, string? SDescription, string? SImage, string? SReleased,
        int? SReviewPercent, int SReviewCount, string? SReviewSummary, string? SPrice);

    /// <param name="pinnedTags">Shown first and never cut (selected and sexual-content tags); see
    /// <see cref="GetPinnedTagsAsync"/>.</param>
    private static VnStoreItem ToItem(Row r, List<string> vnTags, List<string> f95Tags, List<string> steamTags,
        HashSet<string> stores, List<string> pinnedTags)
    {
        var hasF95 = r.ThreadId != null;
        var hasSteam = r.AppId != null;
        var steamUrl = hasSteam ? SteamStoreRepo.AppUrl(r.AppId!.Value) : null;
        var developers = JsonConvert.DeserializeObject<List<string>>(r.VDevelopers ?? "[]") ?? [];
        var steamPercent = r.SReviewCount > 0 ? r.SReviewPercent : null;
        // Same as Score in SearchAsync: the mean of whichever sites rate the title.
        var ratings = new[] { r.VRating, steamPercent, r.FRating > 0 ? r.FRating * 20 : null }
            .OfType<double>().ToList();
        double? score = ratings.Count > 0 ? ratings.Average() : null;

        var reviews = new List<string>();
        if (r.VRating is { } vr) reviews.Add($"VNDB {vr / 10:0.00} ({r.VVotes:N0} votes)");
        if (hasSteam && r.SReviewCount > 0)
            reviews.Add(steamPercent is { } pct
                ? $"Steam {r.SReviewSummary ?? "rated"} ({pct}% of {r.SReviewCount:N0} reviews)"
                : $"Steam {r.SReviewCount:N0} reviews");
        if (hasF95) reviews.Add((r.FRating > 0 ? $"F95zone ★{r.FRating:0.0} · " : "F95zone ") + $"{r.FLikes:N0} likes");

        // F95zone, Steam, itch.io, Patreon, SubscribeStar and VNDB. F95zone, Steam (mirrored games) and VNDB URLs and
        // main images are known up front; the other pages (and a Steam page known only from VNDB) are looked up from
        // VNDB's release links on hover or click.
        var hasVndb = r.VnId != null;
        var sites = CatalogSites.All
            .Where(s => s.Id switch
            {
                CatalogSites.F95 => hasF95,
                CatalogSites.Steam => hasSteam || stores.Contains(s.Id),
                CatalogSites.Vndb => hasVndb,
                _ => stores.Contains(s.Id)
            })
            .Select((s, i) => new SourceLink(s.Id, s.Name, s.Id switch
            {
                CatalogSites.F95 => F95ZoneRepo.ThreadUrl(r.ThreadId!.Value),
                CatalogSites.Steam => steamUrl,
                CatalogSites.Vndb => $"https://vndb.org/{r.VnId}",
                _ => null
            }, i == 0, s.Id switch
            {
                CatalogSites.F95 => r.FCover,
                CatalogSites.Steam when hasSteam => r.SImage,
                CatalogSites.Vndb => r.VImage,
                _ => null
            }))
            .ToList();

        // The title's top tags (VNDB, topped up from F95zone and Steam to 10), after the pinned ones.
        var top = new List<string>(vnTags);
        foreach (var t in f95Tags.Concat(steamTags))
            if (top.Count < 10 && !top.Contains(t, StringComparer.OrdinalIgnoreCase))
                top.Add(t);
        var tags = new List<string>(pinnedTags);
        foreach (var t in top)
            if (!tags.Contains(t, StringComparer.OrdinalIgnoreCase))
                tags.Add(t);

        var description = StripFormatting(r.VDescription);
        if (description.Length == 0) description = r.SDescription ?? "";
        if (description.Length == 0 && !string.IsNullOrEmpty(r.FVersion)) description = $"Version {r.FVersion}";

        var f95Date = hasF95 && r.FUpdatedTs > 0
            ? DateTimeOffset.FromUnixTimeSeconds(r.FUpdatedTs).LocalDateTime.Date
            : (DateTime?)null;
        var vndbDate = ParseReleased(r.VReleased);

        return new VnStoreItem
        {
            Title = r.VTitle ?? r.FTitle ?? r.STitle ?? "",
            Developer = developers.Count > 0 ? string.Join(", ", developers)
                : !string.IsNullOrEmpty(r.FCreator) ? r.FCreator
                : r.SDeveloper ?? "",
            Thumbnail = r.VImage ?? r.FCover ?? r.SImage ?? "",
            // F95zone covers and Steam capsules are landscape, which suits the 16:9 grid cards better.
            WideThumbnail = r.FCover ?? r.SImage ?? "",
            Price = r.SPrice ?? "",
            Version = r.FVersion ?? "",
            ScoreText = score is { } s ? (s / 10).ToString("0.0", CultureInfo.CurrentCulture) : "",
            ScoreLabel = ratings.Count > 1 ? $"avg of {ratings.Count} sites"
                : r.VRating != null ? $"{r.VVotes:N0} votes"
                : hasSteam && r.SReviewCount > 0 ? $"{r.SReviewCount:N0} reviews"
                : hasF95 ? $"{r.FLikes:N0} likes"
                : "",
            ReviewSummary = string.Join(" · ", reviews),
            // Same as EngagementExpr.
            Engagement = (long)r.VVotes + r.SReviewCount + r.FLikes,
            EngagementTooltip = string.Join(" · ", new[]
            {
                r.VnId != null ? $"{r.VVotes:N0} VNDB votes" : null,
                hasSteam ? $"{r.SReviewCount:N0} Steam reviews" : null,
                hasF95 ? $"{r.FLikes:N0} F95zone likes" : null
            }.OfType<string>()),
            Playtime = r.VLength is { } minutes ? TimeSpan.FromMinutes(minutes) : TimeSpan.Zero,
            Tags = tags,
            Description = description,
            Date = f95Date ?? vndbDate ?? ParseReleased(r.SReleased),
            DateLabel = f95Date != null ? "Last updated on F95zone"
                : vndbDate == null && hasSteam && r.SReleased != null ? "Released on Steam"
                : "Released",
            Sources = sites,
            VndbId = r.VnId,
            F95ThreadId = r.ThreadId,
            SteamAppId = r.AppId,
            StoreSiteIds = stores.ToList(),
            StoreUrl = hasF95 ? F95ZoneRepo.ThreadUrl(r.ThreadId!.Value)
                : r.VnId != null ? $"https://vndb.org/{r.VnId}"
                : steamUrl ?? ""
        };
    }

    private static string? Str(SqliteDataReader reader, int i) => reader.IsDBNull(i) ? null : reader.GetString(i);

    /// <summary>"engine: ren'py" → "Engine: Ren'Py"; "male protagonist" → "Male protagonist".</summary>
    internal static string F95DisplayName(string lowerName)
    {
        foreach (var engine in F95Tags.EngineNamesById.Values)
            if (lowerName == F95CatalogRepo.EngineTag(engine)) return $"Engine: {engine}";
        foreach (var status in F95Tags.StatusNamesById.Values)
            if (lowerName == F95CatalogRepo.StatusTag(status)) return $"Status: {status}";
        return lowerName.Length == 0 ? lowerName : char.ToUpperInvariant(lowerName[0]) + lowerName[1..];
    }

    /// <summary>Parses "YYYY-MM-DD", "YYYY-MM" or "YYYY"; null for "TBA" or missing.</summary>
    private static DateTime? ParseReleased(string? released)
    {
        if (string.IsNullOrEmpty(released)) return null;
        string[] formats = ["yyyy-MM-dd", "yyyy-MM", "yyyy"];
        return DateTime.TryParseExact(released, formats, CultureInfo.InvariantCulture, DateTimeStyles.None,
            out var d)
            ? d
            : null;
    }

    /// <summary>VNDB descriptions use BBCode-like markup: [url=...]text[/url], [spoiler]...[/spoiler], [b] etc.</summary>
    private static string StripFormatting(string? description)
    {
        if (string.IsNullOrEmpty(description)) return "";
        var text = SpoilerRegex().Replace(description, "");
        text = BbCodeRegex().Replace(text, "");
        return text.Trim();
    }

    [GeneratedRegex(@"\[spoiler\].*?\[/spoiler\]", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex SpoilerRegex();

    [GeneratedRegex(@"\[/?[a-z]+(=[^\]]*)?\]", RegexOptions.IgnoreCase)]
    private static partial Regex BbCodeRegex();
}
