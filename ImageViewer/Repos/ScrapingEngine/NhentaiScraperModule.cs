using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Media;
using ImageViewer.DataModels;
using ImageViewer.Errors;
using ImageViewer.Interfaces.ScrapingEngine;
using ImageViewer.Services.ScrapingEngine;

namespace ImageViewer.Repos.ScrapingEngine;

/// <summary>
/// C# translation of the nhentai Lua scraper module.
/// </summary>
public class NhentaiScraperModule(
    IModule module,
    IHttp http,
    IGlobal global,
    string username,
    string password,
    string url) : ScraperModuleBase
{
    private static readonly string[] CdnHosts = ["i1", "i2", "i3", "i4"];

    // ─── Register ─────────────────────────────────────────────────────────────
    public override void Register()
    {
        module.Name = "nhentai";
        module.Adult = true;

        module.Domains.Add("nhentai.net");

        module.Domains.Add("3hentai.net", "3hentai");
        module.Domains.Add("es.3hentai.net", "3hentai");
        module.Domains.Add("fra.3hentai.net", "3hentai");
        module.Domains.Add("hitomila.to", "Hitomila");
        module.Domains.Add("it.3hentai.net", "3hentai");
        module.Domains.Add("nhentai.to");
        module.Domains.Add("nhentai.uk");
        module.Domains.Add("nhentai.xxx");
        module.Domains.Add("pt.3hentai.net", "3hentai");
        module.Domains.Add("ru.3hentai.net", "3hentai");
        module.Domains.Add("simplyhentai.org", "Simply Hentai");

        module.Settings.AddCheck("Use pretty titles", false)
            .WithToolTip("Use shorter titles with the artist, series, and language information removed.");
    }

    // ─── Private helpers ──────────────────────────────────────────────────────

    private bool IsGalleryUrl()
    {
        return url.Contains("/g/") || url.Contains("/d/"); // 3hentai.net uses "/d/"
    }

    private void EnqueueAllGalleries(IDom pageDom)
    {
        var galleryUrls = pageDom.SelectValues(
            "//div[contains(@class,'container')][last()]//div[contains(@class,'gallery')]/a/@href");

        foreach (var galleryUrl in galleryUrls ?? new List<string>())
            Enqueue(galleryUrl);
    }

    private JsonElement? ExtractJson()
    {
        var html = http.Get(url);

        // Matches: window._gallery = JSON.parse("...");
        var match = Regex.Match(html,
            @"window\._gallery\s*=\s*JSON\.parse\(""(.*?)""\);",
            RegexOptions.Singleline);

        if (!match.Success)
        {
            Console.Error.WriteLine(
                "NhentaiScraperModule.cs > ExtractGalleryJson() ERROR :: [NhentaiModule] Could not find window._gallery in page.");
            return null;
        }

        try
        {
            // The JSON string is double-encoded — unescape \uXXXX and \"
            var raw = match.Groups[1].Value;
            var unescapedJson = Regex.Unescape(raw).Replace(@"\u0022", "\"");
            return JsonSerializer.Deserialize<JsonElement>(unescapedJson);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"NhentaiScraperModule.cs > ExtractGalleryJson() EXCEPTION :: {ex.Message}");
            return null;
        }
    }

    private static IEnumerable<string> ParsePageUrls(JsonElement gallery)
    {
        var mediaId = gallery.GetProperty("media_id").GetString();
        var pages = gallery.GetProperty("images").GetProperty("pages");

        var urls = new List<string>();
        var pageNum = 1;

        foreach (var page in pages.EnumerateArray())
        {
            var ext = ResolveExtension(page.GetProperty("t").GetString());
            var cdn = CdnHosts[pageNum % CdnHosts.Length]; // distribute across CDNs
            urls.Add($"https://{cdn}.nhentai.net/galleries/{mediaId}/{pageNum}.{ext}");
            pageNum++;
        }

        return urls;
    }

    private static string GetCoverThumb(JsonElement gallery)
    {
        var mediaId = gallery.GetProperty("media_id").GetString();
        var thumbnail = gallery.GetProperty("images").GetProperty("thumbnail");

        var ext = ResolveExtension(thumbnail.GetProperty("t").GetString());
        var cdn = Random.Shared.Next(1, 4); // distribute across CDNs
        return $"https://t{cdn}.nhentai.net/galleries/{mediaId}/thumb.{ext}";
    }

    private static string ResolveExtension(string? typeCode) => typeCode switch
    {
        "w" => "webp",
        "j" => "jpg",
        "p" => "png",
        _ => "jpg"
    };

    // ─── Public entry points ──────────────────────────────────────────────────

    public override ImageViewerBook? GetBook()
    {
        if (IsGalleryUrl())
        {
            var jsonElement = ExtractJson();
            if (jsonElement == null) return null;

            var gallery = jsonElement.Value;

            try
            {
                var book = gallery.Deserialize<ImageViewerBook>();
                if (book is null) return null;
                book.SourceUrl = url;
                book.CoverThumb = GetCoverThumb(gallery);
                return book;
            }

            catch (Exception ex)
            {
                Console.Error.WriteLine($"NhentaiScraperModule.cs > GetInfo() EXCEPTION :: {ex.Message}");
            }
        }
        else
        {
            var maxDepthStr = global.GetSetting("Downloads.MaxScrapingDepth");
            var maxDepth = string.IsNullOrEmpty(maxDepthStr) ? 1 : int.Parse(maxDepthStr);
            var depth = 0;

            foreach (var pageDom in Paginator.New(http, Dom ?? Dom.New(url),
                         "//section[contains(@class,'pagination')]/a[contains(@class,'next')]/@href"))
            {
                EnqueueAllGalleries(pageDom);
                depth++;
                if (depth >= maxDepth)
                    break;
            }
        }

        return null;
    }

    public override IEnumerable<string> GetPages()
    {
        var deferImageUrl = module.Domain == "nhentai.xxx";

        // if (deferImageUrl)
        // {
        //     // Resolve full URL later (nhentai.xxx — extension varies)
        //     foreach (var pageUrl in GetGalleryReaderUrls())
        //     {
        //         var pageInfo = PageInfo.New(pageUrl);
        //         pageInfo.Data["lazy"] = true;
        //         pages.Add(pageInfo);
        //     }
        // }

        var jsonElement = ExtractJson();
        if (jsonElement == null) return [];

        try
        {
            return ParsePageUrls(jsonElement.Value);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"NhentaiScraperModule.cs > GetPages() EXCEPTION :: {ex.Message}");
            return [];
        }
    }

    public override void Login()
    {
        if (!string.IsNullOrEmpty(http.Cookies)) return;
        var domain = module.Domain;
        var loginUrl = $"https://{domain}/login/";

        http.Headers["Origin"] = $"https://{domain}";
        http.Headers["Referer"] = $"https://{domain}/login/?next=/";

        var loginDom = Dom.New(http.Get(loginUrl));

        http.PostData.Add("username_or_email", username);
        http.PostData.Add("password", password);
        http.PostData.Add("csrfmiddlewaretoken",
            loginDom.SelectValue("//input[@name='csrfmiddlewaretoken']/@value"));
        http.PostData.Add("next", "/");

        var response = http.PostResponse(loginUrl);

        if (!response.Cookies.Contains("sessionid"))
            Fail(ImageViewerError.LoginFailed);

        global.SetCookies(response.Cookies);
    }

    // ─── Utility ──────────────────────────────────────────────────────────────

    private static string ToTitleCase(string input)
    {
        if (string.IsNullOrEmpty(input)) return input;
        return System.Globalization.CultureInfo.CurrentCulture.TextInfo.ToTitleCase(input.ToLower());
    }

    // Stub — replace with your host's actual enqueue mechanism
    private void Enqueue(string galleryUrl) => throw new NotImplementedException();
    private void Fail(object error) => throw new NotImplementedException();
}