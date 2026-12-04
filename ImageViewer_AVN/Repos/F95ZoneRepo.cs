using System.Net;
using ImageViewer_AVN.DataModels.Browser.F95;
using ImageViewer_AVN.Services;
using Newtonsoft.Json;

namespace ImageViewer_AVN.Repos;

/// <summary>
/// Reads F95zone's game list for the catalog sync, via <c>sam/latest_alpha/latest_data.php</c>, the JSON endpoint
/// behind the site's "Latest Updates" page. It's unofficial (F95zone has no public API) and can change without
/// notice. Requests go through <see cref="F95WebSession"/> (a WebView2) because Cloudflare blocks plain HTTP
/// clients. Tags and prefixes come back as numeric ids (see <see cref="F95Tags"/>).
/// </summary>
public class F95ZoneRepo
{
    private const string Endpoint = "https://f95zone.to/sam/latest_alpha/latest_data.php";
    private const string ThreadBase = "https://f95zone.to/threads/";

    /// <summary>
    /// One page of raw thread rows, for the catalog sync. <paramref name="interactive"/> = false never shows the
    /// verification window (see <see cref="F95WebSession.FetchJsonAsync"/>).
    /// </summary>
    /// <returns>The threads and the number of the last page.</returns>
    public async Task<(List<F95Thread> Threads, int LastPage)> ListThreadsAsync(
        int page, int rows, string sort, bool interactive, CancellationToken ct = default)
    {
        var url = $"{Endpoint}?cmd=list&cat=games&page={page}&rows={rows}&sort={Uri.EscapeDataString(sort)}";
        var json = await F95WebSession.Instance.FetchJsonAsync(url, ct, interactive);
        var response = JsonConvert.DeserializeObject<F95ListResponse>(json);
        if (response?.Status != "ok" || response.Msg == null)
            throw new InvalidOperationException($"F95zone returned an error: {json[..Math.Min(json.Length, 200)]}");

        var threads = (response.Msg.Data ?? []).Where(t => !string.IsNullOrWhiteSpace(t.Title)).ToList();
        return (threads, response.Msg.Pagination?.Total ?? page);
    }

    public static string ThreadUrl(int threadId) => $"{ThreadBase}{threadId}/";

    private class F95ListResponse
    {
        [JsonProperty("status")] public string? Status { get; set; }
        [JsonProperty("msg")] public F95ListMsg? Msg { get; set; }
    }

    private class F95ListMsg
    {
        [JsonProperty("data")] public List<F95Thread>? Data { get; set; }
        [JsonProperty("pagination")] public F95Pagination? Pagination { get; set; }
        [JsonProperty("count")] public int Count { get; set; }
    }

    private class F95Pagination
    {
        [JsonProperty("page")] public int Page { get; set; }
        [JsonProperty("total")] public int Total { get; set; }
    }

    /// <summary>One row of latest_data.php. Title / creator are HTML-encoded.</summary>
    public class F95Thread
    {
        [JsonProperty("thread_id")] public int ThreadId { get; set; }
        [JsonProperty("title")] public string? Title { get; set; }
        [JsonProperty("creator")] public string? Creator { get; set; }
        [JsonProperty("version")] public string? Version { get; set; }
        [JsonProperty("views")] public long Views { get; set; }
        [JsonProperty("likes")] public int Likes { get; set; }
        [JsonProperty("prefixes")] public List<int>? Prefixes { get; set; }
        [JsonProperty("tags")] public List<int>? Tags { get; set; }
        [JsonProperty("rating")] public double Rating { get; set; }
        [JsonProperty("cover")] public string? Cover { get; set; }
        [JsonProperty("screens")] public List<string>? Screens { get; set; }
        [JsonProperty("ts")] public long Ts { get; set; }
    }
}