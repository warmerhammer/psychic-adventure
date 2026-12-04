using System.Net;
using System.Net.Http;
using System.Text;
using ImageViewer_AVN.DataModels.Browser.Vndb;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;

namespace ImageViewer_AVN.Repos;

/// <summary>
/// Minimal client for the VNDB Kana API (https://api.vndb.org/kana). No key is needed for reading.
/// <para>
/// Limits (from the API docs): 200 requests per 5 minutes, 1 second of server execution time per minute,
/// requests over 3 seconds are aborted, 100 results per page max, and throttled requests get HTTP 429.
/// This client spaces requests out, backs off on 429/5xx, and shrinks the page size when the server
/// rejects a page as too large.
/// </para>
/// <para>The API terms say it is free for non-commercial use; check with VNDB before shipping commercially.</para>
/// </summary>
public class VndbApiClient(ILogger<VndbApiClient> logger)
{
    private const string VnEndpoint = "https://api.vndb.org/kana/vn";
    private const string ReleaseEndpoint = "https://api.vndb.org/kana/release";

    /// <summary>200 requests / 5 min = one per 1.5 s; 2 s leaves some headroom.</summary>
    private static readonly TimeSpan MinRequestInterval = TimeSpan.FromSeconds(2);

    private static readonly TimeSpan MaxRequestInterval = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Current spacing between requests. The execution-time budget (1 s of server time per minute) can't be
    /// measured from the client, so the spacing adapts: it doubles on every 429 and eases back down by
    /// 0.25 s after each successful request.
    /// </summary>
    private TimeSpan _interval = MinRequestInterval;

    private const int MaxAttempts = 6;

    private const string VnFields =
        "title, alttitle, description, released, devstatus, olang, languages, platforms, " +
        "image{url,thumbnail,sexual,violence}, rating, votecount, length_minutes, " +
        "tags{id,name,rating,spoiler,lie}, developers{id,name}";

    private static readonly HttpClient Http = CreateClient();

    private readonly SemaphoreSlim _gate = new(1, 1);
    private DateTime _lastRequestUtc = DateTime.MinValue;

    /// <summary>Page size; lowered automatically if the server says a page selects too much data.</summary>
    private int _pageSize = 100;

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        // Identifies the client in VNDB's logs; change it to your app's name if you like.
        client.DefaultRequestHeaders.UserAgent.ParseAdd("vn-catalog-sync/1.0");
        return client;
    }

    /// <summary>
    /// Returns VNs with an id greater than <paramref name="afterNumericId"/>, in id order.
    /// This is keyset pagination, which the API docs recommend over large page numbers.
    /// </summary>
    public async Task<VndbQueryResponse<VndbVn>> GetVnsAfterAsync(int afterNumericId, CancellationToken ct)
    {
        while (true)
        {
            var body = new
            {
                // ">= v(n+1)" rather than "> v(n)": VNDB rejects "v0" as an invalid id.
                filters = new object[] { "id", ">=", $"v{afterNumericId + 1}" },
                fields = VnFields,
                sort = "id",
                results = _pageSize
            };

            var (status, text) = await PostWithRetryAsync(VnEndpoint, JsonConvert.SerializeObject(body), ct);

            if (status == HttpStatusCode.OK)
                return JsonConvert.DeserializeObject<VndbQueryResponse<VndbVn>>(text)
                       ?? throw new InvalidOperationException("VNDB returned an empty response.");

            // "Too much data selected" (or a query aborted for running too long): ask for fewer rows.
            if (status == HttpStatusCode.BadRequest && _pageSize > 10 &&
                text.Contains("too much", StringComparison.OrdinalIgnoreCase))
            {
                _pageSize = Math.Max(10, _pageSize / 2);
                logger.LogWarning("VNDB page too large, retrying with {PageSize} results", _pageSize);
                continue;
            }

            throw new HttpRequestException($"VNDB returned {(int)status}: {Truncate(text)}", null, status);
        }
    }

    /// <summary>
    /// External links (site name + URL) of every release of <paramref name="vndbId"/>, e.g. its Steam and itch.io
    /// store pages. One small request (a VN rarely has more than a few dozen releases).
    /// </summary>
    public async Task<List<VndbExtLink>> GetReleaseLinksAsync(string vndbId, CancellationToken ct)
    {
        var body = new
        {
            filters = new object[] { "vn", "=", new object[] { "id", "=", vndbId } },
            fields = "extlinks{name,url}",
            results = 100
        };

        var (status, text) = await PostWithRetryAsync(ReleaseEndpoint, JsonConvert.SerializeObject(body), ct);
        if (status != HttpStatusCode.OK)
            throw new HttpRequestException($"VNDB returned {(int)status}: {Truncate(text)}", null, status);

        var page = JsonConvert.DeserializeObject<VndbQueryResponse<VndbRelease>>(text);
        return (page?.Results ?? []).SelectMany(r => r.ExtLinks ?? []).ToList();
    }

    /// <summary>The screenshots of <paramref name="vndbId"/> ("v17"), in VNDB's order. One small request.</summary>
    public async Task<List<VndbImage>> GetScreenshotsAsync(string vndbId, CancellationToken ct)
    {
        var body = new
        {
            filters = new object[] { "id", "=", vndbId },
            fields = "screenshots{url,thumbnail,sexual,violence}",
            results = 1
        };

        var (status, text) = await PostWithRetryAsync(VnEndpoint, JsonConvert.SerializeObject(body), ct);
        if (status != HttpStatusCode.OK)
            throw new HttpRequestException($"VNDB returned {(int)status}: {Truncate(text)}", null, status);

        var page = JsonConvert.DeserializeObject<VndbQueryResponse<VndbVnScreenshots>>(text);
        return page?.Results.FirstOrDefault()?.Screenshots ?? [];
    }

    /// <summary>
    /// Ids of VNs that have a release linking to <paramref name="store"/> (a VNDB external-link site name such
    /// as "steam" or "itch"), with an id greater than <paramref name="afterNumericId"/>, in id order.
    /// Only ids are selected, so these pages are small and cheap.
    /// </summary>
    public async Task<VndbQueryResponse<VndbVnId>> GetVnIdsOnStoreAsync(
        string store, int afterNumericId, CancellationToken ct)
    {
        var body = new
        {
            filters = new object[]
            {
                "and",
                new object[] { "id", ">=", $"v{afterNumericId + 1}" },
                new object[] { "release", "=", new object[] { "extlink", "=", store } }
            },
            fields = "id",
            sort = "id",
            results = 100
        };

        var (status, text) = await PostWithRetryAsync(VnEndpoint, JsonConvert.SerializeObject(body), ct);
        if (status != HttpStatusCode.OK)
            throw new HttpRequestException($"VNDB returned {(int)status}: {Truncate(text)}", null, status);

        return JsonConvert.DeserializeObject<VndbQueryResponse<VndbVnId>>(text)
               ?? throw new InvalidOperationException("VNDB returned an empty response.");
    }

    /// <summary>
    /// One page of releases with a Steam link, in release id order after <paramref name="afterReleaseNumericId"/>.
    /// With <paramref name="minVnNumericId"/> &gt; 0, only releases of VNs from that id up (new VNs).
    /// </summary>
    /// <returns>(VN id, Steam app id) pairs on the page, the last release id, and whether more follow.</returns>
    public async Task<(List<(string VnId, int AppId)> Links, int LastReleaseId, bool More)> GetSteamLinksAsync(
        int afterReleaseNumericId, int minVnNumericId, CancellationToken ct)
    {
        var filters = new List<object>
        {
            "and",
            new object[] { "extlink", "=", "steam" },
            new object[] { "id", ">=", $"r{afterReleaseNumericId + 1}" }
        };
        if (minVnNumericId > 0)
            filters.Add(new object[] { "vn", "=", new object[] { "id", ">=", $"v{minVnNumericId}" } });

        var body = new
        {
            filters,
            fields = "id, vns{id}, extlinks{name,id}",
            sort = "id",
            results = 100
        };

        var (status, text) = await PostWithRetryAsync(ReleaseEndpoint, JsonConvert.SerializeObject(body), ct);
        if (status != HttpStatusCode.OK)
            throw new HttpRequestException($"VNDB returned {(int)status}: {Truncate(text)}", null, status);

        var page = JsonConvert.DeserializeObject<VndbQueryResponse<VndbRelease>>(text)
                   ?? throw new InvalidOperationException("VNDB returned an empty response.");

        var links = new List<(string VnId, int AppId)>();
        foreach (var release in page.Results)
        foreach (var link in release.ExtLinks ?? [])
        {
            // For Steam the link id is the app id ("302950").
            if (link.Name != "steam" || !int.TryParse(link.RemoteId, out var appId)) continue;
            foreach (var vn in release.Vns ?? []) links.Add((vn.Id, appId));
        }

        var last = page.Results.Count > 0 ? page.Results.Max(r => r.NumericId) : afterReleaseNumericId;
        return (links, last, page.More && page.Results.Count > 0);
    }

    private async Task<(HttpStatusCode Status, string Body)> PostWithRetryAsync(
        string url, string json, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            HttpStatusCode status;
            string text;

            await _gate.WaitAsync(ct);
            try
            {
                var wait = _lastRequestUtc + _interval - DateTime.UtcNow;
                if (wait > TimeSpan.Zero) await Task.Delay(wait, ct);

                using var content = new StringContent(json, Encoding.UTF8, "application/json");
                try
                {
                    using var response = await Http.PostAsync(url, content, ct);
                    status = response.StatusCode;
                    text = await response.Content.ReadAsStringAsync(ct);
                }
                catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
                {
                    // Network error or client timeout: treat like a temporary server error.
                    status = HttpStatusCode.ServiceUnavailable;
                    text = e.Message;
                }
                finally
                {
                    _lastRequestUtc = DateTime.UtcNow;
                }

                if (status == HttpStatusCode.TooManyRequests)
                    _interval = TimeSpan.FromTicks(Math.Min(MaxRequestInterval.Ticks, _interval.Ticks * 2));
                else if (status == HttpStatusCode.OK && _interval > MinRequestInterval)
                    _interval = TimeSpan.FromTicks(Math.Max(MinRequestInterval.Ticks,
                        (_interval - TimeSpan.FromSeconds(0.25)).Ticks));
            }
            finally
            {
                _gate.Release();
            }

            var retryable = status == HttpStatusCode.TooManyRequests || (int)status >= 500;
            if (!retryable || attempt >= MaxAttempts)
                return (status, text);

            // 429: the limits are per 5-minute / 1-minute windows, so wait most of a minute.
            // 5xx / network: exponential backoff starting at 5 s.
            var delay = status == HttpStatusCode.TooManyRequests
                ? TimeSpan.FromSeconds(60)
                : TimeSpan.FromSeconds(5 * Math.Pow(2, attempt - 1));
            logger.LogWarning("VNDB returned {Status}; retry {Attempt}/{Max} in {Delay}s (spacing now {Interval}s)",
                (int)status, attempt, MaxAttempts - 1, delay.TotalSeconds, _interval.TotalSeconds);
            await Task.Delay(delay, ct);
        }
    }

    private static string Truncate(string s) => s.Length <= 300 ? s : s[..300];
}
