using System.IO;
using System.Windows.Media.Imaging;
using ImageViewer_AVN.DataModels.Library;

namespace ImageViewer_AVN.Repos.DataLayer;

public class GalleryRepo
{
    public Dictionary<int, BitmapImage> GalleryThumbs { get; } = [];

    public async Task PopulateGallery(string directoryPath)
    {
        GalleryThumbs.Clear();

        if (string.IsNullOrEmpty(directoryPath) || !Directory.Exists(directoryPath))
            return;

        var imageFiles = await Task.Run(() =>
            Directory.GetFiles(directoryPath, "*.*")
                .Where(f => f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
                            || f.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase)
                            || f.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                            || f.EndsWith(".webp", StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => f)
                .ToList()
        );

        // Load bitmaps in parallel off the UI thread
        var images = await Task.Run(() =>
            imageFiles.AsParallel().AsOrdered().Select(ConvertToBitmap).ToList()
        );

        // Add to collection in batches to keep UI responsive
        foreach (var batch in images.Chunk(10))
        {
            foreach (var img in batch)
            {
                var pageNumber = GalleryThumbs.Count + 1;
                GalleryThumbs.TryAdd(pageNumber, img);
            }

            await Task.Delay(1); // yield to UI thread between batches
        }
    }

    private static BitmapImage ConvertToBitmap(string imagePath)
    {
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.UriSource = new Uri(imagePath, UriKind.Absolute);
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.EndInit();
        bitmap.Freeze();

        return bitmap;
    }
}