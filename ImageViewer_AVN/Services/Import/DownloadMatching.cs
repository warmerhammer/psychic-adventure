using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ImageViewer_AVN.DataModels.Browser.Catalog;
using ImageViewer_AVN.DataModels.Library;
using ImageViewer_AVN.Services.Library;
using Microsoft.Data.Sqlite;

namespace ImageViewer_AVN.Services.Import;

/// <summary>Turns a downloaded file's name into the words of its title ("Being_A_DIK-0.9.1-pc.zip" → "being a dik").</summary>
public static partial class DownloadNames
{
    // Platform and build words that say nothing about the title.
    private static readonly HashSet<string> BuildWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "pc", "win", "win32", "win64", "windows", "linux", "mac", "macos", "osx", "android", "apk", "market",
        "final", "public", "x64", "x86", "32bit", "64bit"
    };

    private static readonly string[] ArchiveExtensions = [".zip", ".7z", ".rar", ".tar", ".gz", ".bz2", ".xz", ".tgz"];

    /// <summary>The title words of a file name, lowercase and without accents. Empty when nothing is left.</summary>
    public static IReadOnlyList<string> Tokens(string fileName) => TitleTokens(Clean(fileName));

    /// <summary>
    /// The file name without its extension, bracketed parts, versions ("v0.12.3", "1.0b", "Ch.2"-style numbers stay),
    /// platform and build words, and with underscores, dashes, dots and camel case turned into spaces.
    /// </summary>
    public static string Clean(string fileName)
    {
        var name = System.IO.Path.GetFileName(fileName.Trim());
        // Strip archive extensions, including doubled ones ("game.tar.gz").
        for (var stripped = true; stripped;)
        {
            stripped = false;
            foreach (var ext in ArchiveExtensions)
                if (name.EndsWith(ext, StringComparison.OrdinalIgnoreCase) && name.Length > ext.Length)
                {
                    name = name[..^ext.Length];
                    stripped = true;
                }
        }

        name = Brackets().Replace(name, " ");
        name = Version().Replace(name, " ");
        name = CamelCase().Replace(name, "$1 $2");
        name = Separators().Replace(name, " ");
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => !BuildWords.Contains(w));
        return string.Join(' ', words).Trim();
    }

    /// <summary>A title's words: lowercase letters and digits, accents removed, "&amp;" read as "and".</summary>
    public static IReadOnlyList<string> TitleTokens(string? title)
    {
        if (string.IsNullOrWhiteSpace(title)) return [];
        var decomposed = title.Replace("&", " and ").Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            if (ch is '\'' or '’') continue; // "Mia's" → "mias"
            sb.Append(char.IsLetterOrDigit(ch) ? char.ToLowerInvariant(ch) : ' ');
        }

        return sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    [GeneratedRegex(@"\[[^\]]*\]|\([^)]*\)|\{[^}]*\}")]
    private static partial Regex Brackets();

    // "v0.12.3", "v2", "0.9.1", "1.0b", "1.0.2a-fix" (the version part); keeps plain numbers such as "2" in "Season 2".
    [GeneratedRegex(@"(?<![A-Za-z0-9])(?:v\.?\s?\d+(?:[._]\d+)*[a-z]?|\d+(?:[._]\d+)+[a-z]?)(?![A-Za-z0-9])",
        RegexOptions.IgnoreCase)]
    private static partial Regex Version();

    [GeneratedRegex(@"(\p{Ll})(\p{Lu})")]
    private static partial Regex CamelCase();

    [GeneratedRegex(@"[\s_\-.+~]+")]
    private static partial Regex Separators();
}

/// <summary>How close a file name's words are to a title, from 0 (nothing in common) to 1 (the same).</summary>
public static class TitleSimilarity
{
    /// <summary>Scores at or above this are suggested; below it the row offers "Link to a title…".</summary>
    public const double Threshold = 0.75;

    private const double TitleCoverageFloor = Threshold;

    public static double Score(IReadOnlyList<string> fileTokens, string? title) =>
        Score(fileTokens, DownloadNames.TitleTokens(title));

    /// <summary>
    /// The highest of: 1 when the words run together are the same ("BeingADik" = "Being a DIK"); a near-1 score when
    /// one run-together form contains the other and is almost as long; and the Dice overlap of the two word sets, where
    /// words also count as equal when one starts with the other (4+ letters) or they differ by one letter (5+ letters);
    /// and, when the file name holds every word of the title plus others, a score from the threshold up.
    /// <paramref name="a"/> is the file name's words, <paramref name="b"/> the title's.
    /// </summary>
    public static double Score(IReadOnlyList<string> a, IReadOnlyList<string> b)
    {
        if (a.Count == 0 || b.Count == 0) return 0;
        var joinedA = string.Concat(a);
        var joinedB = string.Concat(b);
        if (joinedA == joinedB) return 1;

        double best = 0;
        var (shorter, longer) = joinedA.Length <= joinedB.Length ? (joinedA, joinedB) : (joinedB, joinedA);
        if (shorter.Length >= 5 && longer.Contains(shorter, StringComparison.Ordinal))
            best = 0.9 * shorter.Length / longer.Length + 0.05;

        var left = a.Distinct().ToList();
        var right = b.Distinct().ToList();
        var used = new bool[right.Count];
        var common = 0;
        foreach (var word in left)
        {
            for (var i = 0; i < right.Count; i++)
            {
                if (used[i] || !Same(word, right[i])) continue;
                used[i] = true;
                common++;
                break;
            }
        }

        var dice = 2.0 * common / (left.Count + right.Count);

        // Every word of the title is in the file name, which has a few more ("Eternum Chapter" for "Eternum"): at
        // least the threshold, higher the fewer extra words. A one-word title must be a real word (4+ letters).
        var covered = common == right.Count && (right.Count > 1 || right[0].Length >= 4)
            ? TitleCoverageFloor + (1 - TitleCoverageFloor) * common / left.Count
            : 0;
        return Math.Max(best, Math.Max(dice, covered));
    }

    private static bool Same(string x, string y)
    {
        if (x == y) return true;
        var (s, l) = x.Length <= y.Length ? (x, y) : (y, x);
        if (s.Length >= 4 && l.StartsWith(s, StringComparison.Ordinal)) return true;
        return s.Length >= 5 && l.Length - s.Length <= 1 && EditDistanceAtMostOne(s, l);
    }

    private static bool EditDistanceAtMostOne(string s, string l)
    {
        int i = 0, j = 0, edits = 0;
        while (i < s.Length && j < l.Length)
        {
            if (s[i] == l[j])
            {
                i++;
                j++;
                continue;
            }

            if (++edits > 1) return false;
            if (s.Length == l.Length) i++; // substitution
            j++; // insertion in the longer one
        }

        return edits + (l.Length - j) + (s.Length - i) <= 1;
    }
}

/// <summary>Where a match came from: the user's wishlist (preferred) or the wider catalog.</summary>
public enum MatchSource
{
    Wishlist,
    Catalog
}

/// <summary>A title a download can be linked to.</summary>
/// <param name="Key">The key its wishlist entry, rating and notes are stored under.</param>
/// <param name="SourceIds">What is written into the visual novel's .vnlib.json on import.</param>
public sealed record TitleMatch(VnKey Key, string Title, VnSourceIds SourceIds, MatchSource Source, double Score = 1)
{
    /// <summary>The row's chip: "Wishlist: Eternum" or "Catalog: Eternum".</summary>
    public string ChipText => $"{(Source == MatchSource.Wishlist ? "Wishlist" : "Catalog")}: {Title}";
}

/// <summary>A catalog title that may match, with the names to compare against.</summary>
public sealed record CatalogTitle(VnSourceIds SourceIds, string Title, IReadOnlyList<string> OtherTitles);

/// <summary>Catalog titles sharing a word with a file name (the candidates <see cref="DownloadMatcher"/> scores).</summary>
public interface ICatalogTitleSearch
{
    Task<IReadOnlyList<CatalogTitle>> FindAsync(IReadOnlyList<string> tokens, CancellationToken ct = default);
}

/// <summary>
/// Suggests which visual novel a downloaded archive is: the wishlist first, then the catalog. A suggestion is only
/// shown on the Import Manager row; nothing is linked until the user accepts it.
/// </summary>
public sealed class DownloadMatcher(IWishlistService? wishlist, ICatalogTitleSearch? catalog)
{
    /// <summary>The best match at or above <see cref="TitleSimilarity.Threshold"/>, or null.</summary>
    public async Task<TitleMatch?> SuggestAsync(string fileName, CancellationToken ct = default)
    {
        var tokens = DownloadNames.Tokens(fileName);
        if (tokens.Count == 0) return null;

        if (wishlist != null)
        {
            var best = (await wishlist.ListAsync(ct))
                .Select(e => new TitleMatch(e.Vn, e.Title, e.SourceIds, MatchSource.Wishlist, TitleSimilarity.Score(tokens, e.Title)))
                .Where(m => m.Score >= TitleSimilarity.Threshold)
                .OrderByDescending(m => m.Score).ThenBy(m => m.Title, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
            if (best != null) return best;
        }

        if (catalog == null) return null;
        TitleMatch? bestCatalog = null;
        foreach (var title in await catalog.FindAsync(tokens, ct))
        {
            if (VnKey.FromSources(title.SourceIds) is not { } key) continue;
            var score = title.OtherTitles.Prepend(title.Title).Max(t => TitleSimilarity.Score(tokens, t));
            if (score < TitleSimilarity.Threshold || score <= (bestCatalog?.Score ?? 0)) continue;
            bestCatalog = new TitleMatch(key, title.Title, title.SourceIds, MatchSource.Catalog, score);
        }

        return bestCatalog;
    }
}

/// <summary>
/// <see cref="ICatalogTitleSearch"/> over the catalog database: VNDB entries (title and original title), and F95zone
/// threads and Steam games that no VNDB entry has. Candidates contain one of the file name's longer words.
/// </summary>
public sealed class SqliteCatalogTitleSearch(string connectionString) : ICatalogTitleSearch
{
    private const int PerWordLimit = 100;

    public async Task<IReadOnlyList<CatalogTitle>> FindAsync(IReadOnlyList<string> tokens, CancellationToken ct = default)
    {
        // The longest words narrow the search best; short ones ("a", "of") match everything.
        var words = tokens.Where(t => t.Length >= 3).Distinct().OrderByDescending(t => t.Length).Take(3).ToList();
        var joined = CatalogKeys.Normalize(string.Concat(tokens));
        var found = new Dictionary<string, CatalogTitle>();

        await using var db = new SqliteConnection(connectionString);
        await db.OpenAsync(ct);

        async Task ReadAsync(string sql, string value, Func<SqliteDataReader, (string Id, CatalogTitle Title)> map)
        {
            await using var cmd = db.CreateCommand();
            cmd.CommandText = sql;
            cmd.Parameters.AddWithValue("$v", value);
            cmd.Parameters.AddWithValue("$limit", PerWordLimit);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var (id, title) = map(reader);
                found.TryAdd(id, title);
            }
        }

        static (string, CatalogTitle) Vndb(SqliteDataReader r) =>
            (r.GetString(0), new CatalogTitle(new VnSourceIds { Vndb = r.GetString(0) }, r.GetString(1),
                r.IsDBNull(2) ? [] : [r.GetString(2)]));
        static (string, CatalogTitle) F95(SqliteDataReader r) =>
            ("f95:" + r.GetInt64(0), new CatalogTitle(new VnSourceIds { F95 = r.GetInt64(0) }, r.GetString(1), []));
        static (string, CatalogTitle) Steam(SqliteDataReader r) =>
            ("steam:" + r.GetInt64(0), new CatalogTitle(new VnSourceIds { Steam = r.GetInt64(0) }, r.GetString(1), []));

        if (joined.Length > 0)
        {
            await ReadAsync("""
                            SELECT v.VnId, v.Title, v.AltTitle FROM VndbTitleKeys k
                            JOIN VndbVisualNovels v ON v.VnId = k.VnId WHERE k.Key = $v LIMIT $limit
                            """, joined, Vndb);
            await ReadAsync("SELECT ThreadId, Title FROM F95Games WHERE VnId IS NULL AND NormTitle = $v LIMIT $limit",
                joined, F95);
            await ReadAsync("SELECT AppId, Title FROM SteamGames WHERE VnId IS NULL AND NormTitle = $v LIMIT $limit",
                joined, Steam);
        }

        foreach (var word in words)
        {
            var like = $"%{word}%"; // words are letters and digits only, so nothing needs escaping
            await ReadAsync("""
                            SELECT VnId, Title, AltTitle FROM VndbVisualNovels
                            WHERE Title LIKE $v OR AltTitle LIKE $v ORDER BY VoteCount DESC LIMIT $limit
                            """, like, Vndb);
            await ReadAsync("""
                            SELECT ThreadId, Title FROM F95Games WHERE VnId IS NULL AND NormTitle LIKE $v
                            ORDER BY Likes DESC LIMIT $limit
                            """, like, F95);
            await ReadAsync("""
                            SELECT AppId, Title FROM SteamGames WHERE VnId IS NULL AND NormTitle LIKE $v
                            ORDER BY ReviewCount DESC LIMIT $limit
                            """, like, Steam);
        }

        return found.Values.ToList();
    }
}
