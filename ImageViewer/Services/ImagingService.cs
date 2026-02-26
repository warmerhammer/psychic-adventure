using System.Windows.Controls;
using System.Windows.Data;
using ImageViewer.Interfaces;

namespace ImageViewer.Services;

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

public sealed class ImagingService : IImagingService
{
    // Adjust if you want sharper thumbnails (higher = more CPU)
    private const BitmapCreateOptions DefaultCreateOptions =
        BitmapCreateOptions.IgnoreColorProfile | BitmapCreateOptions.DelayCreation;

    private const BitmapCacheOption DefaultCacheOption =
        BitmapCacheOption.OnLoad; // important: close file handle after load

    public override BitmapImage ConvertByteArrayToBitmapImage(byte[]? imageData)
    {
        if (imageData == null || imageData.Length == 0)
            return new BitmapImage();

        var image = new BitmapImage();
        using (var mem = new MemoryStream(imageData))
        {
            mem.Position = 0; // Ensure the stream is at the beginning
            image.BeginInit();
            image.CreateOptions = BitmapCreateOptions.PreservePixelFormat; // Preserve original pixel format
            image.CacheOption = BitmapCacheOption.OnLoad; // Load the entire image into memory and close the stream
            image.StreamSource = mem;
            image.EndInit();
        }

        image.Freeze(); // Make the BitmapImage immutable for better performance in some scenarios
        return image;
    }

    public override async Task<Thumbnail> GetThumbnailAsync(string path, System.Drawing.Size size)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentNullException(nameof(path));
        if (size.Width <= 0 || size.Height <= 0) throw new ArgumentOutOfRangeException(nameof(size));

        // Decode off the UI thread
        return await Task.Run(() =>
        {
            using var fs = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            // Using BitmapDecoder directly gives us access to metadata before allocating the full frame
            var decoder = BitmapDecoder.Create(
                fs,
                DefaultCreateOptions,
                DefaultCacheOption);

            var frame = decoder.Frames[0];
            var orientation = ReadExifOrientation(frame); // 1..8

            // Compute target decode size (scale-down at decode step)
            var (decodeW, decodeH) =
                ComputeDecodeSize(frame.PixelWidth, frame.PixelHeight, (int)size.Width, (int)size.Height);

            // Re-decode at target size to avoid loading original full-resolution pixels.
            // (Re-open stream because the previous decoder consumed it.)
            fs.Position = 0;
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CreateOptions = DefaultCreateOptions;
            bitmap.CacheOption = DefaultCacheOption;
            bitmap.StreamSource = fs;

            // Respect orientation: swap decode hint if rotated 90/270
            bool swapAxis = orientation is 6 or 8; // 6=Rotate90, 8=Rotate270
            if (swapAxis)
            {
                bitmap.DecodePixelWidth = decodeH;
            }
            else
            {
                bitmap.DecodePixelWidth = decodeW; // Set one dimension; WPF keeps aspect ratio
            }

            bitmap.EndInit();
            bitmap.Freeze(); // freeze ASAP

            // Apply the EXIF orientation using a TransformedBitmap if needed
            BitmapSource oriented = ApplyOrientation(bitmap, orientation);
            oriented.Freeze();

            // (Optional) convert to premultiplied BGRA32 for consistent rendering paths
            var formatted = new FormatConvertedBitmap(oriented, PixelFormats.Pbgra32, null, 0);
            formatted.Freeze();

            return new Thumbnail
            {
                Path = path,
                Width = formatted.PixelWidth,
                Height = formatted.PixelHeight,
                Image = formatted
            };
        });
    }

    public override ImageSource LoadFromUrl(string url)
    {
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.UriSource = new Uri(url);
        bitmap.CacheOption = BitmapCacheOption.OnLoad; // closes network stream once loaded
        bitmap.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
        bitmap.EndInit();
        // bitmap.Freeze(); // make cross-thread safe
        return bitmap;
    }

    public async Task<DecodedImage> DecodeAsync(string path, DecodeOptions opts, CancellationToken ct)
    {
        // Full-image decode omitted for brevity; follow a similar pattern
        throw new NotImplementedException();
    }

    // ————— helpers —————

    private static (int w, int h) ComputeDecodeSize(int srcW, int srcH, int maxW, int maxH)
    {
        if (srcW <= 0 || srcH <= 0) return (maxW, maxH);
        double scale = Math.Min(maxW / (double)srcW, maxH / (double)srcH);
        scale = Math.Min(1.0, scale); // never upscale at decode
        int w = Math.Max(1, (int)Math.Round(srcW * scale));
        int h = Math.Max(1, (int)Math.Round(srcH * scale));
        return (w, h);
    }

    private static int ReadExifOrientation(BitmapFrame frame)
    {
        try
        {
            // EXIF Orientation is usually at /app1/ifd/exif:Orientation or /ifd/…
            var meta = frame.Metadata as BitmapMetadata;
            if (meta == null) return 1;

            // Common paths
            var candidates = new[]
            {
                "System.Photo.Orientation", // Windows shell-projected
                "/app1/ifd/{ushort=274}", // 274 = Orientation
                "Orientation"
            };

            foreach (var key in candidates)
            {
                if (meta.ContainsQuery(key))
                {
                    var val = meta.GetQuery(key);
                    if (val is ushort u) return u;
                    if (val is int i) return i;
                }
            }
        }
        catch
        {
            /* ignore metadata issues */
        }

        return 1; // default = no rotation
    }

    private static BitmapSource ApplyOrientation(BitmapSource src, int orientation)
    {
        // Map EXIF orientation to WPF transforms
        Transform transform = orientation switch
        {
            2 => new ScaleTransform(-1, 1), // Mirror horizontal
            3 => new RotateTransform(180),
            4 => new ScaleTransform(1, -1), // Mirror vertical
            5 => new TransformGroup // Mirror horizontal + rotate 90
            {
                Children = new TransformCollection
                {
                    new RotateTransform(90),
                    new ScaleTransform(-1, 1)
                }
            },
            6 => new RotateTransform(90),
            7 => new TransformGroup // Mirror horizontal + rotate 270
            {
                Children = new TransformCollection
                {
                    new RotateTransform(270),
                    new ScaleTransform(-1, 1)
                }
            },
            8 => new RotateTransform(270),
            _ => Transform.Identity
        };

        if (transform == Transform.Identity) return src;

        var tb = new TransformedBitmap(src, transform);
        tb.Freeze();
        return tb;
    }
}

// ————— sample DTOs matching the earlier interface —————

public class Thumbnail
{
    public string Path { get; set; } = "";
    public int Width { get; set; }
    public int Height { get; set; }
    public ImageSource Image { get; set; } = default!;
}

public class DecodeOptions
{
    public int? TargetWidth { get; set; }
    public int? TargetHeight { get; set; }
    public bool HighQuality { get; set; }
}

public class DecodedImage
{
    public string Path { get; set; } = "";
    public BitmapSource Bitmap { get; set; } = default!;
}