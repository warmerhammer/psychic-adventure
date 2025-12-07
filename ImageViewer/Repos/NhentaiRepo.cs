using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Reflection;
using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using System.Threading.Tasks.Dataflow;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using ImageViewer.DataModels;
using ImageViewer.Interfaces;
using ImageViewer.Services;
using NHentaiAPI;
using NHentaiAPI.Models.Books;
using NHentaiAPI.Models.Searches;

namespace ImageViewer.Repos;

public class NhentaiRepo : INhentaiRepo
{
    // private readonly string _ehentaiUrl = "https://e-hentai.org/api.php";
    private readonly NHentaiClient _client;
    private readonly HttpClient _httpClient;
    private readonly HashSet<int> _seenIds = [];
    private readonly Dictionary<int, ImageViewer_Book> _currentNhentaiBooks = new();
    private readonly Dictionary<int, BitmapImage> _thumbnails = new();

    private readonly Dictionary<int, List<string>> _successes = new();
    private readonly Dictionary<int, List<string>> _errors = new();
    private readonly ImagingService _imagingService = new();
    private readonly CancellationToken _ct;
    private readonly Random _rand = new();
    private SearchResults _nhentaiSearchResults = new();
    private readonly Stopwatch _stopWatch = new();
    private readonly Stopwatch _stopWatch2 = new();

    public NhentaiRepo()
    {
        var cookies = new Dictionary<string, string>
        {
            {
                "csrf_token", "ESbeuSBRemrOYpAxpfGseul7gOFfVd2R"
            }
        };

        _client =
            new NHentaiClient(
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/139.0.0.0 Safari/537.36",
                cookies);

        _httpClient = ConstructClient();
        // NHentaiHelper.SetClient(_client, "_client", _httpClient);

        CancellationTokenSource cts = new();
        _ct = cts.Token;
    }

    private HttpClient ConstructClient()
    {
        var cookies = new Dictionary<string, string>
        {
            { "csrf_token", "ESbeuSBRemrOYpAxpfGseul7gOFfVd2R" },
        };

        const string userAgent =
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/139.0.0.0 Safari/537.36";
        var cookieContainer = new CookieContainer();
        var handler = new SocketsHttpHandler()
        {
            CookieContainer = cookieContainer,
            AutomaticDecompression =
                DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli,
            UseProxy = false, // turn off WPAD/proxy auto-detect if you don’t need it
            PooledConnectionLifetime = TimeSpan.FromMinutes(10), // rotate occasionally
            PooledConnectionIdleTimeout = TimeSpan.FromMinutes(2),
            MaxConnectionsPerServer = int.MaxValue
        };
        var newClient = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(30),
            DefaultRequestVersion = HttpVersion.Version20,
            DefaultVersionPolicy = HttpVersionPolicy.RequestVersionOrHigher
        };
        var uri = new Uri("https://nhentai.net");
        foreach (KeyValuePair<string, string> cookie in cookies)
            cookieContainer.Add(uri, new Cookie(cookie.Key, cookie.Value));
        // newClient.Timeout = TimeSpan.FromSeconds(1);
        newClient.DefaultRequestHeaders.UserAgent.ParseAdd(userAgent);
        newClient.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        newClient.DefaultRequestHeaders.AcceptEncoding.ParseAdd("gzip, deflate, br, zstd");
        return newClient;
    }

    private async Task<ImageViewer_SearchResults?> GetSearchResults(string keywords, int pageNum)
    {
        try
        {
            _stopWatch.Start();
            // var searchResults = await _client.GetSearchPageListAsync(keywords, pageNum);
            var res = await _httpClient.GetAsync(
                "https://nhentai.net/api/galleries/search?query=english+-yaoi+netorare", _ct);
            _stopWatch.Stop();
            // var secs = _stopWatch.ElapsedMilliseconds / 1000.0;
            Console.WriteLine($"GetSearchResults Load Time: {_stopWatch.ElapsedMilliseconds} ms");
            _stopWatch.Reset();

            var json = await res.Content.ReadAsStringAsync(_ct);
            var searchResults2 = JsonSerializer.Deserialize<ImageViewer_SearchResults>(json);

            return searchResults2!;
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync(
                $"NhentaiRepo > GetSearchResults failed :: " +
                $" {ex.Message}");
            return null;
        }
    }

    public async Task SearchNhentai(string keywords)
    {
        const int desiredCount = 25;
        const int maxConcurrency = 8;
        var currentPage = 1;

        while (_currentNhentaiBooks.Count < desiredCount)
        {
            try
            {
                _ct.ThrowIfCancellationRequested();

                // 1) Fetch a batch
                var batch = await GetSearchResults(keywords, currentPage);
                if (batch == null) continue;
                _stopWatch2.Start();
                currentPage++;

                // No more data? bail out with what we have
                if (batch.Result.Count == 0) break;

                var maxPages = batch.NumPages;

                // 2) Validate/pull thumbnails concurrently with throttling
                var semaphore = new SemaphoreSlim(maxConcurrency);
                var bag = new ConcurrentBag<(int id, BitmapImage img, ImageViewer_Book b)>();

                var tasks = batch.Result
                    .Where(ib => !_seenIds.Contains(ib.Id)) // avoid re-checking
                    .Select(async ib =>
                    {
                        await semaphore.WaitAsync(_ct);
                        try
                        {
                            var img = await TryLoadThumbnailAsync(ib);
                            if (img is not null)
                                bag.Add((ib.Id, img, ib));
                        }
                        finally
                        {
                            semaphore.Release();
                        }
                    })
                    .ToArray();

                await Task.WhenAll(tasks);

                // 3) Add to dictionary until we hit desiredCount
                foreach (var (id, img, book) in bag)
                {
                    if (!_seenIds.Add(id)) continue;
                    _currentNhentaiBooks.TryAdd(id, book);
                    _thumbnails.TryAdd(id, img);

                    if (_currentNhentaiBooks.Count >= desiredCount)
                        break;
                }

                // If we still need more and there's no next page, loop will exit next time
                if (currentPage >= maxPages && _currentNhentaiBooks.Count < desiredCount)
                    break;
            }
            catch (Exception ex)
            {
                await Console.Error.WriteLineAsync(
                    $"NhentaiRepo > SearchNhentai failed :: " +
                    $" {ex.Message}");
            }
        }

        _stopWatch2.Stop();
        // var secs = _stopWatch2.ElapsedMilliseconds / 1000.0;
        Console.WriteLine($"Load Time: {_stopWatch2.ElapsedMilliseconds} ms");
    }

    private async Task<BitmapImage?> TryLoadThumbnailAsync(ImageViewer_Book book)
    {
        try
        {
            List<string> requestStrings =
            [
                $"https://t{_rand.Next(1, 4)}.nhentai.net/galleries/{book.MediaId}/thumb.webp",
                $"https://t{_rand.Next(1, 4)}.nhentai.net/galleries/{book.MediaId}/thumb.jpg.webp",
                $"https://t{_rand.Next(1, 4)}.nhentai.net/galleries/{book.MediaId}/thumb.jpg",
                $"https://t{_rand.Next(1, 4)}.nhentai.net/galleries/{book.MediaId}/thumb.png.webp"
            ];


            foreach (var requestString in requestStrings)
            {
                var resp = await TryCatch(book.Id, requestString, _httpClient.GetByteArrayAsync(requestString, _ct));
                if (resp == null || resp.Length == 0) continue;

                return _imagingService.ConvertByteArrayToBitmapImage(resp);
            }
        }
        catch (Exception e)
        {
            await Console.Error.WriteLineAsync(
                $"NhentaiRepo > SearchNhentai Book ID:{book.Id} failed :: {e.Message} GalleryId: {book.MediaId}");
        }

        return null;
    }

    private async Task<byte[]?> TryCatch(int bookId, string name, Task<byte[]> task)
    {
        try
        {
            var result = await task;
            if (_successes.TryGetValue(bookId, out var stringLIst))
                stringLIst.Add(name);
            else _successes[bookId] = [name];
            return result;
        }
        catch (Exception ex)
        {
            if (_errors.TryGetValue(bookId, out var stringLIst))
                stringLIst.Add(name);
            else _errors[bookId] = [name];
            return null;
        }
    }

    public List<CoverThumb> GetCoverThumbs()
    {
        var coverThumbList = new List<CoverThumb>();
        foreach (var (id, img) in _thumbnails)
        {
            var numPages = _currentNhentaiBooks[id].NumPages;
            var book = _currentNhentaiBooks[id];

            coverThumbList.Add(
                new CoverThumb
                {
                    BookId = book.Id,
                    Title = book.Title.Pretty,
                    Thumbnail = img,
                    Description = book.Title.English,
                    Pages = numPages,
                    Tags = book.Tags.Select(tag => tag.Name).ToList(),
                    NumFavorites = book.NumFavorites,
                    UploadDate = book.UploadDate
                }
            );
        }

        return coverThumbList;
    }
}

public static class NHentaiHelper
{
    public static void SetClient<T>(
        object target, string fieldName, T newValue)
    {
        var field = target.GetType().GetField("_client",
            BindingFlags.Instance | BindingFlags.NonPublic);

        if (field == null)
            throw new ArgumentException($"Field '{fieldName}' not found.");

        // Remove readonly restriction
        field.SetValue(target, newValue);
    }

    public static string ConvertType(ImageType type)
    {
        return type switch
        {
            ImageType.Jpg => "jpg",
            ImageType.Png => "png",
            ImageType.Gif => "gif",
            _ => ""
        };
    }
}