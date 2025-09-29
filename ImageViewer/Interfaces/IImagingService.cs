using System.Drawing;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ImageViewer.Services;

namespace ImageViewer.Interfaces;

public abstract class IImagingService
{
    public abstract Task<Thumbnail> GetThumbnailAsync(string path, Size size);
    public abstract ImageSource LoadFromUrl(string url);

    public abstract BitmapImage ConvertByteArrayToBitmapImage(byte[]? imageData);
}