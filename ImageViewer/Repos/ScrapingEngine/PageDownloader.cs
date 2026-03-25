using System.IO;
using ImageViewer.Interfaces.ScrapingEngine;
using ImageViewer.Services.ScrapingEngine;

namespace ImageViewer.Repos.ScrapingEngine;

// ═══════════════════════════════════════════════════════════════════════════════
//  DOWNLOADER  — fetches and saves pages to disk
// ═══════════════════════════════════════════════════════════════════════════════

public class PageDownloader
{
    private readonly IHttp _http;
    private readonly string _outputDirectory;
    public EventHandler<(long FileSize, string fileName)>? UpdateImportProgress;

    public PageDownloader(IHttp http, string outDir)
    {
        _http = http;
        _outputDirectory = outDir;
        Directory.CreateDirectory(_outputDirectory);
    }

    public async Task DownloadAll(List<string> pageUrls, long startingPage)
    {
        for (var i = (int)startingPage; i < pageUrls.Count; i++)
        {
            var url = pageUrls[i];

            if (string.IsNullOrEmpty(url))
            {
                Console.WriteLine($"  [!] Could not resolve URL for page {i + 1}, skipping.");
                continue;
            }

            var ext = Path.GetExtension(new Uri(url).AbsolutePath);
            var fileName = Path.Combine(_outputDirectory, $"{i + 1:D4}{ext}");
            Console.WriteLine($"  Downloading page {i + 1}/{pageUrls.Count}: {url}");
            var fileSize = await DownloadFile(url, fileName);
            UpdateImportProgress?.Invoke(this, (fileSize, fileName));
        }
    }

    private async Task<long> DownloadFile(string url, string destination)
    {
        try
        {
            var bytes = await ((ImageViewer.Services.ScrapingEngine.ScrapingHttpClient)_http)
                .DownloadBytes(url).ConfigureAwait(false);

            if (bytes == null) return 0L;
            await File.WriteAllBytesAsync(destination, bytes);
            return new FileInfo(destination).Length;
        }
        catch (Exception e)
        {
            await Console.Error.WriteLineAsync("PageDownloader.cs > DownloadFile() EXCEPTION: " + e.Message);
            throw; // sends exception back to ScrapingEngine
        }
    }
}