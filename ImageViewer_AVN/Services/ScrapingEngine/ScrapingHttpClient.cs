using System.Net;
using System.Net.Http;
using ImageViewer_AVN.Interfaces.ScrapingEngine;

namespace ImageViewer_AVN.Services.ScrapingEngine;

// ═══════════════════════════════════════════════════════════════════════════════
//  HTTP CLIENT  — manages cookies, headers, GET/POST
// ═══════════════════════════════════════════════════════════════════════════════

public class ScrapingHttpClient : IHttp
{
    private readonly HttpClient _client;
    private readonly CookieContainer _cookieContainer = new();

    public Dictionary<string, string> Headers { get; } = new();
    public IPostData PostData { get; } = new PostDataCollection();

    public string Cookies
    {
        get
        {
            var cookies = _cookieContainer.GetAllCookies();
            return cookies.Count == 0
                ? string.Empty
                : string.Join("; ", cookies.Cast<Cookie>().Select(c => $"{c.Name}={c.Value}"));
        }
        set
        {
            // Allows pre-seeding cookies (e.g. from a saved session)
            if (string.IsNullOrEmpty(value)) return;
            foreach (var part in value.Split(';'))
            {
                var kv = part.Trim().Split('=', 2);
                if (kv.Length == 2)
                    _cookieContainer.Add(new Cookie(kv[0].Trim(), kv[1].Trim(), "/", ".nhentai.net"));
            }
        }
    }

    public ScrapingHttpClient()
    {
        var handler = new HttpClientHandler
        {
            CookieContainer = _cookieContainer,
            AllowAutoRedirect = true,
            AutomaticDecompression = DecompressionMethods.All
        };

        _client = new HttpClient(handler);
        _client.DefaultRequestHeaders.Add("User-Agent",
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 " +
            "(KHTML, like Gecko) Chrome/123.0 Safari/537.36");
    }

    public string Get(string url)
    {
        ApplyHeaders();
        var response = _client.GetAsync(url).GetAwaiter().GetResult();
        response.EnsureSuccessStatusCode();
        return response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
    }

    public async Task<byte[]?> DownloadBytes(string url)
    {
        ApplyHeaders();
        try
        {
            var response = await _client.GetAsync(url);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsByteArrayAsync();
        }
        catch (Exception e)
        {
            await Console.Error.WriteLineAsync("ScrapingHttpClient.cs > DownloadBytes EXCEPTION ::: " + e.Message);
            return null;
        }
    }

    public IHttpResponse PostResponse(string url)
    {
        ApplyHeaders();

        var formData = ((PostDataCollection)PostData).ToFormContent();
        var response = _client.PostAsync(url, formData).GetAwaiter().GetResult();
        response.EnsureSuccessStatusCode();

        var body = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
        var cookies = new CookieCollectionWrapper(_cookieContainer.GetAllCookies());

        PostData.Clear();
        return new HttpResponseWrapper(body, cookies);
    }

    private void ApplyHeaders()
    {
        foreach (var (key, value) in Headers)
        {
            _client.DefaultRequestHeaders.Remove(key);
            _client.DefaultRequestHeaders.TryAddWithoutValidation(key, value);
        }
    }
}