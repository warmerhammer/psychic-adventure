using System.IO;
using ImageViewer.Data.Enums;
using ImageViewer.Repos.DataLayer;
using ImageViewer.Repos.ScrapingEngine;

namespace ImageViewer.Services.ScrapingEngine;

public class ScrapingEngine(ComicsTableRepo comicsTableRepo)
{
    private readonly GlobalContext _global = new();
    private readonly Queue<string> _queue = new();

    public async Task Run(string startUrl, string? username = null, string? password = null)
    {
        try
        {
            // 1. Build context objects
            var http = new ScrapingHttpClient();
            var module = new ModuleContext();

            // Determine the active domain from the URL
            var host = new Uri(startUrl).Host;
            module.SetActiveDomain(host);

            var site = SiteModulesResolver.Resolve(host);
            var scraperModule =
                site switch
                {
                    SiteModules.NHentai => new NhentaiScraperModule(
                        module, http,
                        _global, username ?? "", password ?? "", startUrl
                    ),
                    SiteModules.Unknown => throw new NotSupportedException("Scraper Module Not Found."),
                    _ => throw new NotSupportedException("Scraper Module Not Found.")
                };

            scraperModule.Register();

            // 3. Login if credentials were provided
            if (!string.IsNullOrEmpty(username) && !string.IsNullOrEmpty(password))
            {
                Console.WriteLine("Logging in...");
                scraperModule.Login();
            }

            // 4. Seed the queue
            _queue.Enqueue(startUrl);

            // 5. Process queue
            while (_queue.Count > 0)
            {
                var currentUrl = _queue.Dequeue();
                Console.WriteLine($"\nProcessing: {currentUrl}");

                await ProcessUrl(currentUrl, scraperModule, http);
            }
        }
        catch (Exception e)
        {
            await Console.Error.WriteLineAsync("ScrapingEngine.cs > Run() EXCEPTION: " + e.Message);
        }
    }

    private async Task ProcessUrl(string currentUrl, ScraperModuleBase module, ScrapingHttpClient http)
    {
        var html = http.Get(currentUrl);
        var dom = Dom.New(html);
        module.Dom = dom;

        // GetInfo populates metadata and/or enqueues child galleries
        var book = module.GetBook();
        if (book == null) return;

        if (book.Ignore)
        {
            // This was a listing page — queued galleries will be processed next
            Console.WriteLine($"  Listing page detected, galleries enqueued.");
            return;
        }

        Console.WriteLine($"  Title:  {book.Title}");
        Console.WriteLine($"  Artist: {book.Artist}");
        Console.WriteLine($"  Tags:   {string.Join(", ", book.Tags)}");

        // GetPages populates the page list

        var pageUrls = module.GetPages().ToList();
        Console.WriteLine($"  Pages:  {pageUrls.Count}");

        // Download everything
        var downloadsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Downloads"
        );
        var safeTitle = SanitizeFileName(book.Title?.Pretty ?? "");
        var outDir = Path.Combine(downloadsPath, safeTitle);

        var downloader = new PageDownloader(http, outDir);
        downloader.DownloadAll(pageUrls); // throws exception if fails
        book.FilePath = outDir;
        await comicsTableRepo.SaveNewComic(book);

        Console.WriteLine($"  Saved to: {outDir}");
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return string.Concat(name.Select(c => invalid.Contains(c) ? '_' : c)).Trim('_');
    }
}