using System.IO;
using ImageViewer_AVN.Data.Enums;
using ImageViewer_AVN.DataModels.Browser;
using ImageViewer_AVN.Repos;
using ImageViewer_AVN.Repos.DataLayer;
using ImageViewer_AVN.Repos.ScrapingEngine;

namespace ImageViewer_AVN.Services.ScrapingEngine;

public class ScrapingEngine(ComicsTableRepo comicsTableRepo, ImportRepo importRepo, GlobalContext global)
{
    private readonly Queue<string> _queue = new();
    public event EventHandler<EventArgs>? ImportStatusUpdated;

    public async Task Run(Guid importIntentGuid, string? username = null, string? password = null)
    {
        try
        {
            if (!importRepo.ByIntentId.TryGetValue(importIntentGuid, out var intent)) return;
            if (intent.SourceUrl is null) return;

            // 1. Build context objects
            var http = new ScrapingHttpClient();
            var module = new ModuleContext();
            var startUrl = intent.SourceUrl;


            // Determine the active domain from the URL
            var host = new Uri(startUrl).Host;
            module.SetActiveDomain(host);
            var site = SiteModulesResolver.Resolve(startUrl);

            var scraperModule =
                site switch
                {
                    SiteModules.NHentai => new NhentaiScraperModule(
                        module, http,
                        global, username ?? "", password ?? "", startUrl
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

                await ProcessUrl(intent, currentUrl, scraperModule, http);
            }
        }
        catch (Exception e)
        {
            await Console.Error.WriteLineAsync("ScrapingEngine.cs > Run() EXCEPTION: " + e.Message);
            if (!importRepo.ByIntentId.TryGetValue(importIntentGuid, out var intent)) return;
            intent.FailureReason = e.Message;
            intent.Status = ImportStatus.Failed;
            await importRepo.UpdateImportIntent(intent);
        }
    }

    private async Task ProcessUrl(ImportIntent intent, string currentUrl, ScraperModuleBase module,
        ScrapingHttpClient http)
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
        intent.TotalPages = pageUrls.Count;
        await importRepo.UpdateImportIntent(intent);
        ImportStatusUpdated?.Invoke(this, EventArgs.Empty);

        // Download everything
        var safeTitle = SanitizeFileName(book.Title?.Pretty ?? "");
        var outDir = Path.Combine(global.GetSetting("DefaultDownloadDirectory"), safeTitle);

        var downloader = new PageDownloader(http, outDir);
        downloader.UpdateImportProgress += (_, args) =>
        {
            var fileSize = args.FileSize;
            intent.PagesReceived++;
            intent.TotalBytesReceived += fileSize;
        };
        await downloader.DownloadAll(pageUrls, intent.PagesReceived); // throws exception if fails
        book.FilePath = outDir;
        await comicsTableRepo.SaveNewComic(book);

        Console.WriteLine($"  Saved to: {outDir}");
        intent.Status = ImportStatus.Imported;
        await importRepo.UpdateImportIntent(intent);
        ImportStatusUpdated?.Invoke(this, EventArgs.Empty);
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return string.Concat(name.Select(c => invalid.Contains(c) ? '_' : c)).Trim('_');
    }
}