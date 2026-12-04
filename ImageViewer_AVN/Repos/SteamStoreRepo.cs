using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using HtmlAgilityPack;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ImageViewer_AVN.Repos;

/// <summary>
/// Reads Steam's store for the catalog sync. Steam has no official API for browsing the store, so this uses the
/// same unofficial endpoints as the store's own pages (no key needed). Like F95zone's, they can change without notice.
/// <list type="bullet">
/// <item><c>/search/results/?infinite=1</c>, the endpoint behind the store search's infinite scroll. It's paged
/// through for every game with the "Visual Novel" tag. Each row has the title, release date, review summary, price
/// and tags, but no developer or description.</item>
/// <item><c>/api/appdetails</c>, for one app. Used for Steam pages that VNDB links to but the anonymous search
/// hides (Steam leaves adult-only games out of search results unless you're logged in). It has the developer and
/// total review count, but no positive-review percentage.</item>
/// <item><c>/tagdata/populartags/english</c>: tag ids → names, for the ids on search rows.</item>
/// </list>
/// Requests are spaced out (Steam throttles the store to roughly 200 requests per 5 minutes) and back off on
/// 429 / 403, which is how Steam signals throttling.
/// </summary>
public partial class SteamStoreRepo(ILogger<SteamStoreRepo> logger)
{
    private const string StoreBase = "https://store.steampowered.com";

    /// <summary>Steam's id for the "Visual Novel" user tag.</summary>
    public const int VisualNovelTagId = 3799;

    /// <summary>Most rows Steam returns per search page.</summary>
    public const int SearchPageSize = 100;

    private static readonly TimeSpan RequestSpacing = TimeSpan.FromSeconds(1.5);
    private const int MaxAttempts = 5;

    private static readonly HttpClient Http = CreateClient();

    private readonly SemaphoreSlim _gate = new(1, 1);
    private DateTime _lastRequestUtc = DateTime.MinValue;

    private static HttpClient CreateClient()
    {
        var handler = new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            // Steam answers a bad request (or a throttled one) with a redirect to its home page. Don't follow it,
            // so it reads as a failure rather than a page of HTML.
            AllowAutoRedirect = false
        };
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("vn-catalog-sync/1.0");
        return client;
    }

    public static string AppUrl(int appId) => $"{StoreBase}/app/{appId}/";

    // ---------- search ----------

    /// <summary>
    /// One page of games tagged Visual Novel, sorted by name (stable while a pass runs). English text and US prices.
    /// </summary>
    /// <returns>The apps on the page (bundles and packages are skipped), and how many results the search has.</returns>
    public async Task<(List<SteamSearchApp> Apps, int RowCount, int Total)> SearchVisualNovelsAsync(
        int start, CancellationToken ct = default)
    {
        var url = $"{StoreBase}/search/results/?query=&start={start}&count={SearchPageSize}&sort_by=Name_ASC" +
                  $"&tags={VisualNovelTagId}&category1=998&infinite=1&l=english&cc=US";
        var json = await GetAsync(url, ct);
        var response = JsonConvert.DeserializeObject<SearchResponse>(json);
        if (response is not { Success: 1 })
            throw new InvalidOperationException($"Steam search returned an error: {Truncate(json)}");

        var (apps, rows) = ParseSearchRows(response.ResultsHtml ?? "");
        return (apps, rows, response.TotalCount);
    }

    /// <summary>Parses the search result HTML. Returns the apps and the number of rows (apps or not).</summary>
    internal static (List<SteamSearchApp> Apps, int RowCount) ParseSearchRows(string html)
    {
        var doc = new HtmlDocument();
        doc.LoadHtml(html);
        var rows = doc.DocumentNode.SelectNodes("//a[contains(@class,'search_result_row')]");
        if (rows == null) return ([], 0);

        var apps = new List<SteamSearchApp>();
        foreach (var row in rows)
        {
            // Packages and bundles list several app ids ("1,2,3") or none.
            if (!int.TryParse(row.GetAttributeValue("data-ds-appid", ""), out var appId)) continue;

            var title = Text(row.SelectSingleNode(".//span[@class='title']"));
            if (title.Length == 0) continue;

            var tooltip = WebUtility.HtmlDecode(row.SelectSingleNode(".//span[contains(@class,'search_review_summary')]")
                ?.GetAttributeValue("data-tooltip-html", "") ?? "");
            var review = ReviewTooltipRegex().Match(tooltip);

            apps.Add(new SteamSearchApp(
                appId,
                title,
                ParseReleased(Text(row.SelectSingleNode(".//div[contains(@class,'search_released')]"))),
                review.Success ? int.Parse(review.Groups["pct"].Value, CultureInfo.InvariantCulture) : null,
                review.Success
                    ? int.Parse(review.Groups["count"].Value, NumberStyles.AllowThousands, CultureInfo.InvariantCulture)
                    : 0,
                review.Success ? review.Groups["summary"].Value.Trim() : null,
                Text(row.SelectSingleNode(".//div[contains(@class,'discount_final_price')]")) is { Length: > 0 } price
                    ? price
                    : null,
                row.SelectSingleNode(".//div[@class='search_capsule']/img")?.GetAttributeValue("src", "") is
                    { Length: > 0 } capsule
                    ? capsule
                    : null,
                ParseIds(row.GetAttributeValue("data-ds-tagids", ""))));
        }

        return (apps, rows.Count);
    }

    private static string Text(HtmlNode? node) =>
        node == null ? "" : WebUtility.HtmlDecode(node.InnerText).Trim();

    private static List<int> ParseIds(string json)
    {
        try
        {
            return JsonConvert.DeserializeObject<List<int>>(WebUtility.HtmlDecode(json)) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>
    /// "Apr 29, 2026" → "2026-04-29", "Apr 2026" → "2026-04", "2026" → "2026" (VNDB's format). Null for
    /// "Coming soon", "To be announced", "Q3 2026" and the like.
    /// </summary>
    internal static string? ParseReleased(string text)
    {
        if (text.Length == 0) return null;
        var culture = CultureInfo.InvariantCulture;
        if (DateTime.TryParseExact(text, ["MMM d, yyyy", "d MMM, yyyy", "MMMM d, yyyy", "d MMMM, yyyy"], culture,
                DateTimeStyles.AllowWhiteSpaces, out var day))
            return day.ToString("yyyy-MM-dd", culture);
        if (DateTime.TryParseExact(text, ["MMM yyyy", "MMMM yyyy"], culture, DateTimeStyles.AllowWhiteSpaces,
                out var month))
            return month.ToString("yyyy-MM", culture);
        return YearRegex().IsMatch(text) ? text : null;
    }

    // ---------- tags ----------

    /// <summary>Steam's user tags, id → English name ("Visual Novel", "Sexual Content", …).</summary>
    public async Task<Dictionary<int, string>> GetTagNamesAsync(CancellationToken ct = default)
    {
        var json = await GetAsync($"{StoreBase}/tagdata/populartags/english", ct);
        var tags = JsonConvert.DeserializeObject<List<TagData>>(json) ?? [];
        return tags.Where(t => !string.IsNullOrWhiteSpace(t.Name))
            .GroupBy(t => t.TagId).ToDictionary(g => g.Key, g => g.First().Name!.Trim());
    }

    // ---------- app details ----------

    /// <summary>
    /// One app's store data, or null when Steam has none for it (removed, unreleased in the US, or not a game).
    /// </summary>
    public async Task<SteamAppDetails?> GetAppDetailsAsync(int appId, CancellationToken ct = default)
    {
        var json = await GetAsync($"{StoreBase}/api/appdetails?appids={appId}&l=english&cc=US", ct);
        // {"<appid>": {"success": true, "data": {...}}}; null when the id isn't an app at all.
        var root = JToken.Parse(json);
        if (root is not JObject obj || obj[appId.ToString(CultureInfo.InvariantCulture)] is not JObject entry ||
            entry.Value<bool?>("success") != true || entry["data"] is not JObject data)
            return null;

        var details = data.ToObject<AppData>();
        if (details == null || string.IsNullOrWhiteSpace(details.Name) || details.Type != "game") return null;

        return new SteamAppDetails(
            appId,
            WebUtility.HtmlDecode(details.Name).Trim(),
            details.Developers?.FirstOrDefault(d => !string.IsNullOrWhiteSpace(d))?.Trim() ?? "",
            details.ReleaseDate?.Date is { } date ? ParseReleased(date.Trim()) : null,
            details.Recommendations?.Total ?? 0,
            details.HeaderImage,
            WebUtility.HtmlDecode(details.ShortDescription ?? "").Trim(),
            details.IsFree ? "Free" : details.PriceOverview?.FinalFormatted);
    }

    // ---------- http ----------

    private async Task<string> GetAsync(string url, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            HttpStatusCode status;
            string text;

            await _gate.WaitAsync(ct);
            try
            {
                var wait = _lastRequestUtc + RequestSpacing - DateTime.UtcNow;
                if (wait > TimeSpan.Zero) await Task.Delay(wait, ct);

                try
                {
                    using var response = await Http.GetAsync(url, ct);
                    status = response.StatusCode;
                    text = await response.Content.ReadAsStringAsync(ct);
                }
                catch (Exception e) when (e is HttpRequestException or TaskCanceledException &&
                                          !ct.IsCancellationRequested)
                {
                    status = HttpStatusCode.ServiceUnavailable;
                    text = e.Message;
                }
                finally
                {
                    _lastRequestUtc = DateTime.UtcNow;
                }
            }
            finally
            {
                _gate.Release();
            }

            if (status == HttpStatusCode.OK) return text;

            var throttled = status is HttpStatusCode.TooManyRequests or HttpStatusCode.Forbidden;
            var retryable = throttled || (int)status >= 500;
            if (!retryable || attempt >= MaxAttempts)
                throw new HttpRequestException($"Steam returned {(int)status} for {url}: {Truncate(text)}", null,
                    status);

            // Throttling lasts minutes; other failures get exponential backoff from 5 s.
            var delay = throttled ? TimeSpan.FromMinutes(attempt) : TimeSpan.FromSeconds(5 * Math.Pow(2, attempt - 1));
            logger.LogWarning("Steam returned {Status}; retry {Attempt}/{Max} in {Delay}s",
                (int)status, attempt, MaxAttempts - 1, delay.TotalSeconds);
            await Task.Delay(delay, ct);
        }
    }

    private static string Truncate(string s) => s.Length <= 200 ? s : s[..200];

    /// <summary>"Very Positive&lt;br&gt;94% of the 1,234 user reviews for this game are positive."</summary>
    [GeneratedRegex(@"^(?<summary>[^<]*)<br>\s*(?<pct>\d+)% of the (?<count>[\d,]+) user reviews",
        RegexOptions.IgnoreCase)]
    private static partial Regex ReviewTooltipRegex();

    [GeneratedRegex(@"^\d{4}$")]
    private static partial Regex YearRegex();

    // ---------- response shapes ----------

    private class SearchResponse
    {
        [JsonProperty("success")] public int Success { get; set; }
        [JsonProperty("results_html")] public string? ResultsHtml { get; set; }
        [JsonProperty("total_count")] public int TotalCount { get; set; }
    }

    private class TagData
    {
        [JsonProperty("tagid")] public int TagId { get; set; }
        [JsonProperty("name")] public string? Name { get; set; }
    }

    private class AppData
    {
        [JsonProperty("type")] public string? Type { get; set; }
        [JsonProperty("name")] public string? Name { get; set; }
        [JsonProperty("is_free")] public bool IsFree { get; set; }
        [JsonProperty("short_description")] public string? ShortDescription { get; set; }
        [JsonProperty("header_image")] public string? HeaderImage { get; set; }
        [JsonProperty("developers")] public List<string>? Developers { get; set; }
        [JsonProperty("release_date")] public ReleaseDateData? ReleaseDate { get; set; }
        [JsonProperty("recommendations")] public RecommendationsData? Recommendations { get; set; }
        [JsonProperty("price_overview")] public PriceData? PriceOverview { get; set; }
    }

    private class ReleaseDateData
    {
        [JsonProperty("date")] public string? Date { get; set; }
    }

    private class RecommendationsData
    {
        [JsonProperty("total")] public int Total { get; set; }
    }

    private class PriceData
    {
        [JsonProperty("final_formatted")] public string? FinalFormatted { get; set; }
    }
}

/// <summary>One row of the store search.</summary>
/// <param name="Released">"YYYY-MM-DD", "YYYY-MM" or "YYYY"; null when Steam shows no date.</param>
/// <param name="ReviewPercent">Share of positive reviews, 0–100; null with too few reviews for a summary.</param>
/// <param name="ReviewSummary">"Very Positive", "Mixed", …</param>
/// <param name="TagIds">Steam tag ids, most-voted first.</param>
public record SteamSearchApp(
    int AppId, string Title, string? Released, int? ReviewPercent, int ReviewCount, string? ReviewSummary,
    string? Price, string? Capsule, List<int> TagIds);

/// <summary>An app from /api/appdetails. <paramref name="ReviewCount"/> is Steam's total review count.</summary>
public record SteamAppDetails(
    int AppId, string Title, string Developer, string? Released, int ReviewCount, string? HeaderImage,
    string Description, string? Price);
