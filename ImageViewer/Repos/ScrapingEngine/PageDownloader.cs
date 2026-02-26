using System.IO;
using System.Net.Http;
using ImageViewer.Interfaces.ScrapingEngine;

namespace ImageViewer.Repos.ScrapingEngine;

// ═══════════════════════════════════════════════════════════════════════════════
//  DOWNLOADER  — fetches and saves pages to disk
// ═══════════════════════════════════════════════════════════════════════════════

public class PageDownloader
{
    private readonly IHttp _http;
    private readonly string _outputDirectory;

    public PageDownloader(IHttp http, string outputDirectory)
    {
        _http = http;
        _outputDirectory = outputDirectory;
        Directory.CreateDirectory(outputDirectory);
    }

    public void DownloadAll(List<string> pageUrls)
    {
        for (var i = 0; i < pageUrls.Count; i++)
        {
            var url = pageUrls[i];

            // // If the URL is deferred (lazy), resolve it first
            // if (currentPage.Data.ContainsKey("lazy"))
            // {
            //     var html = _http.Get(currentPage.Url);
            //     var pageDom = Dom.New(html);
            //     // BeforeDownloadPage equivalent: read data-src from fimg element
            //     currentPage.Url = pageDom.SelectValue("//img[contains(@id,'fimg')]/@data-src");
            // }

            if (string.IsNullOrEmpty(url))
            {
                Console.WriteLine($"  [!] Could not resolve URL for page {i + 1}, skipping.");
                continue;
            }

            var ext = Path.GetExtension(new Uri(url).AbsolutePath);
            var fileName = Path.Combine(_outputDirectory, $"{i + 1:D4}{ext}");
            Console.WriteLine($"  Downloading page {i + 1}/{pageUrls.Count}: {url}");
            DownloadFile(url, fileName);
        }
    }

    private async void DownloadFile(string url, string destination)
    {
        try
        {
            var bytes = await ((ImageViewer.Services.ScrapingEngine.ScrapingHttpClient)_http)
                .DownloadBytes(url).ConfigureAwait(false);

            if (bytes == null) return;
            await File.WriteAllBytesAsync(destination, bytes);
        }
        catch (Exception e)
        {
            await Console.Error.WriteLineAsync("PageDownloader.cs > DownloadFile() EXCEPTION: " + e.Message);
            throw; // sends exception back to ScrapingEngine
        }
    }
}