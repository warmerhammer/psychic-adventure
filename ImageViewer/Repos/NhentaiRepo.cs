using System.Collections.Concurrent;
using System.Diagnostics;
using System.Windows.Media.Imaging;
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
    private readonly Dictionary<int, Book> _currentNhentaiBooks = new();
    private readonly Dictionary<int, BitmapImage> _thumbnails = new();
    private readonly ImagingService _imagingService = new();
    private readonly CancellationToken _ct;
    private HashSet<int> _seenIds = [];
    private SearchResults _nhentaiSearchResults = new();
    private Stopwatch _stopWatch = new();

    public NhentaiRepo()
    {
        var cookies = new Dictionary<string, string>
        {
            { "csrf_token", "FywdwCkOJKpoeT0r2w60KIlX81rwpdBL" }
        };
        _client =
            new NHentaiClient(
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/139.0.0.0 Safari/537.36",
                cookies);

        CancellationTokenSource cts = new();
        _ct = cts.Token;
    }

    private async Task<SearchResults> GetSearchResults(string keywords, int pageNum)
    {
        var searchResults = await _client.GetSearchPageListAsync(keywords, pageNum);
        return searchResults;
    }

    public async Task SearchNhentai(string keywords)
    {
        const int desiredCount = 25;
        const int maxConcurrency = 12;
        var currentPage = 1;

        _stopWatch.Start();

        while (_currentNhentaiBooks.Count < desiredCount)
        {
            _ct.ThrowIfCancellationRequested();

            // 1) Fetch a batch
            var batch = await GetSearchResults(keywords, currentPage);
            currentPage++;

            // No more data? bail out with what we have
            if (batch.Result.Count == 0) break;

            var maxPages = batch.NumPages;

            // 2) Validate/pull thumbnails concurrently with throttling
            var semaphore = new SemaphoreSlim(maxConcurrency);
            var bag = new ConcurrentBag<(int id, BitmapImage img, Book b)>();

            var tasks = batch.Result
                .Where(b => !_seenIds.Contains(b.Id)) // avoid re-checking
                .Select(async b =>
                {
                    await semaphore.WaitAsync(_ct);
                    try
                    {
                        var img = await TryLoadThumbnailAsync(b);
                        if (img is not null)
                            bag.Add((b.Id, img, b));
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

        _stopWatch.Stop();
        var secs = _stopWatch.ElapsedMilliseconds / 1000.0;
        Console.WriteLine($"Load Time: {secs} seconds");
    }

    private async Task<BitmapImage?> TryLoadThumbnailAsync(Book book)
    {
        try
        {
            var byteArray = await _client.GetBookThumbPictureAsync(book);
            var img = _imagingService.ConvertByteArrayToBitmapImage(byteArray);
            return img;
        }
        catch (Exception e)
        {
            await Console.Error.WriteLineAsync(
                $"NhentaiRepo > SearchNhentai Book ID:{book.Id} failed :: {e.Message} GalleryId: {book.MediaId}");
        }

        return null;
    }

    public List<BitmapImage> GetCoverThumbs()
    {
        return _thumbnails.Values.ToList();
    }
}


// public async Task SearchNhentai(string keywords)
// {
//     // retrieve first 25 successful results
//     var currentPage = 1;
//     _nhentaiSearchResults = await _client.GetSearchPageListAsync(keywords, currentPage);
//
//     while (_currentNhentaiBooks.Values.Count < 25 && currentPage < _nhentaiSearchResults.NumPages)
//     {
//         foreach (var currentBook in _nhentaiSearchResults.Result)
//         {
//             try
//             {
//                 var thumb = await _client.GetBookThumbPictureAsync(currentBook);
//                 _currentNhentaiBooks.Add(currentBook.Id, currentBook);
//                 _thumbnails.Add(currentBook.Id, thumb);
//             }
//             catch (Exception e)
//             {
//                 await Console.Error.WriteLineAsync(
//                     $"NhentaiRepo > SearchNhentai Book ID:{currentBook.Id} failed :: {e.Message} GalleryId: {currentBook.MediaId}");
//             }
//         }
//
//         currentPage++;
//         _nhentaiSearchResults = await _client.GetSearchPageListAsync(keywords, currentPage);
//     }
// }