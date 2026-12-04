using System.Collections.Concurrent;
using System.Net.Http;
using System.Text.RegularExpressions;
using HtmlAgilityPack;

namespace ImageViewer_AVN.Services.Catalog;

/// <summary>
/// The main image of a visual novel's page on a site, for the hover popup on a card's source links when the catalog
/// doesn't have one: a Steam page's header capsule (from its app id), otherwise the page's Open Graph preview image
/// (itch.io sets one for every game page). Results are remembered for the app session.
/// </summary>
public static partial class SourcePageImage
{
    private const int MaxPageBytes = 512 * 1024; // og:image sits in <head>; no need to read whole pages

    private static readonly HttpClient Http = CreateClient();
    private static readonly ConcurrentDictionary<string, Task<string?>> Cache = new(StringComparer.OrdinalIgnoreCase);

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("vn-catalog-sync/1.0");
        return client;
    }

    /// <summary>The image URL for <paramref name="pageUrl"/>, or null when it has none (or can't be read).</summary>
    public static Task<string?> FindAsync(string pageUrl) =>
        SteamHeader(pageUrl) is { } header
            ? Task.FromResult<string?>(header)
            : Cache.GetOrAdd(pageUrl, OpenGraphImageAsync);

    /// <summary>A Steam store page's header capsule, built from the app id in its URL.</summary>
    public static string? SteamHeader(string pageUrl) =>
        SteamAppUrl().Match(pageUrl) is { Success: true } m
            ? $"https://cdn.akamai.steamstatic.com/steam/apps/{m.Groups[1].Value}/header.jpg"
            : null;

    private static async Task<string?> OpenGraphImageAsync(string pageUrl)
    {
        try
        {
            using var response = await Http.GetAsync(pageUrl, HttpCompletionOption.ResponseHeadersRead);
            if (!response.IsSuccessStatusCode) return null;

            await using var stream = await response.Content.ReadAsStreamAsync();
            var buffer = new byte[MaxPageBytes];
            var read = 0;
            int n;
            while (read < buffer.Length && (n = await stream.ReadAsync(buffer.AsMemory(read))) > 0) read += n;

            var html = new HtmlDocument();
            html.LoadHtml(System.Text.Encoding.UTF8.GetString(buffer, 0, read));
            var content = html.DocumentNode
                .SelectSingleNode("//meta[@property='og:image' or @name='og:image' or @name='twitter:image']")
                ?.GetAttributeValue("content", null);
            if (string.IsNullOrWhiteSpace(content)) return null;

            // Relative URLs are resolved against the page.
            return Uri.TryCreate(new Uri(pageUrl), HtmlEntity.DeEntitize(content.Trim()), out var image)
                ? image.ToString()
                : null;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or UriFormatException)
        {
            Cache.TryRemove(pageUrl, out _); // try again on a later hover
            return null;
        }
    }

    [GeneratedRegex(@"store\.steampowered\.com/app/(\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex SteamAppUrl();
}
