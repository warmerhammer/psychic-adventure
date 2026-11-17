using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ImageViewer_AVN.DataModels.Browser;
using Microsoft.Extensions.Logging;

namespace ImageViewer_AVN.Services.VNEngineServices;

public abstract class VnEngineService(ILogger<VnEngineService> logger)
{
    public virtual async Task ExtractFilesAsync(ImportIntent ii,
        string gameFolder,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        // this method is inherited
        await Task.Delay(100, ct); // some base work
        Console.WriteLine("Base extraction complete.");
    }

    public virtual async Task ExtractGameAsync(ImportIntent ii,
        CancellationToken ct = default)
    {
        await Task.Delay(100, ct); // some base work
        Console.WriteLine("Base extraction complete.");
    }

    public virtual int CountDialogueLines(string gameFolder)
    {
        return 0;
    }

    public bool IsImageFile(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ext is ".png" or ".jpg" or ".jpeg" or ".webp" or ".gif" or ".bmp";
    }

    // Cover ranking — keep in sync with PythonScripts/extract_rpa_cover.py
    private static readonly string[] CoverPriority =
        ["gui/main_menu", "images/main_menu", "images/bg/main_menu", "gui/title", "gui/game_menu"];

    private const int MenuFolderTier = -1;

    private static readonly string[] CoverKeywords = ["main_menu", "cover", "splash", "title", "menu"];

    // Small UI pieces that make poor covers
    private static readonly string[] CoverUiParts =
    [
        "gui/overlay/", "gui/button/", "gui/bar/", "gui/scrollbar/",
        "gui/slider/", "gui/phone/", "gui/window_icon"
    ];

    // Pads every run of digits so "2" sorts before "10" ("menu2" → "menu0000000002")
    private static string NaturalSortKey(string name) =>
        Regex.Replace(name, @"\d+", m => m.Value.PadLeft(10, '0'));

    protected const int NamedCoverTier = 200;

    /// <summary>
    /// Best cover image found on disk under any of the given folders, or null if they hold no images.
    /// </summary>
    public string? FindCoverImage(params string[] roots) => FindCoverImage(roots, namedOnly: false);

    /// <param name="namedOnly">Only accept well-known / well-named cover images (main_menu, title, cover...).</param>
    public string? FindCoverImage(string[] roots, bool namedOnly)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };

        var candidates = roots
            .Where(Directory.Exists)
            .SelectMany(root => Directory.EnumerateFiles(root, "*", options)
                .Where(IsImageFile)
                .Select(f => (FilePath: f, Tier: CoverTier(Path.GetRelativePath(root, f)))))
            .Where(c => !namedOnly || c.Tier < NamedCoverTier)
            .OrderBy(c => c.Tier)
            .ThenBy(c => NaturalSortKey(Path.GetFileNameWithoutExtension(c.FilePath)), StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (candidates.Count == 0) return null;

        // Within the best tier, prefer the largest file (more likely a full-screen image)
        var bestTier = candidates.Min(c => c.Tier);
        return candidates
            .Where(c => c.Tier == bestTier)
            .MaxBy(c => new FileInfo(c.FilePath).Length)
            .FilePath;
    }

    private static int CoverTier(string relativePath)
    {
        var p = relativePath.Replace('\\', '/').ToLowerInvariant();
        var stem = Path.ChangeExtension(p, null);

        // Images directly inside .../images/menu/ beat everything else
        var dir = Path.GetDirectoryName(p)?.Replace('\\', '/') ?? "";
        if (dir == "images/menu" || dir.EndsWith("/images/menu")) return MenuFolderTier;

        var priority = Array.IndexOf(CoverPriority, stem);
        if (priority >= 0) return priority;
        if (CoverUiParts.Any(p.Contains)) return 300;
        if (CoverKeywords.Any(Path.GetFileName(stem).Contains)) return 100;
        return NamedCoverTier;
    }

    /// <summary>
    /// Renders a simple title card PNG so a game always has a thumbnail, even with no usable images.
    /// </summary>
    protected static string CreatePlaceholderCover(string title, string? cover, string outputFolder)
    {
        var hasCover = !string.IsNullOrEmpty(cover);
        var path = Path.Combine(outputFolder, hasCover ? "cover.png" : "cover_placeholder.png");
        Exception? error = null;

        // WPF rendering needs an STA thread
        var thread = new Thread(() =>
        {
            try
            {
                BitmapSource bitmap;

                if (hasCover)
                {
                    // Load the extracted cover; OnLoad reads it fully so the source file isn't left locked
                    var image = new BitmapImage();
                    image.BeginInit();
                    image.CacheOption = BitmapCacheOption.OnLoad;
                    image.UriSource = new Uri(Path.GetFullPath(cover), UriKind.Absolute);
                    image.EndInit();
                    image.Freeze();
                    bitmap = image;
                }
                else
                {
                    const int width = 600, height = 800;
                    var visual = new DrawingVisual();
                    using (var dc = visual.RenderOpen())
                    {
                        dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x2B, 0x2D, 0x42)), null,
                            new Rect(0, 0, width, height));

                        var text = new FormattedText(title, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                            new Typeface("Segoe UI"), 48, Brushes.White, 1.0)
                        {
                            MaxTextWidth = width - 80,
                            MaxTextHeight = height - 80,
                            TextAlignment = TextAlignment.Center
                        };
                        dc.DrawText(text, new Point(40, (height - text.Height) / 2));
                    }

                    var rendered = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                    rendered.Render(visual);
                    bitmap = rendered;
                }

                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                Directory.CreateDirectory(outputFolder);
                using var fs = File.Create(path);
                encoder.Save(fs);
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (error is not null)
            throw new InvalidOperationException(
                hasCover ? "Failed to save cover." : "Failed to create placeholder cover.", error);

        return path;
    }

    public long GetTotalSize(string gameFolder)
    {
        try
        {
            return Directory.EnumerateFiles(gameFolder, "*", SearchOption.AllDirectories)
                .Sum(f => new FileInfo(f).Length);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "VnEngineService.cs > GetTotalSize() ::");
            return 0L;
        }
    }
}