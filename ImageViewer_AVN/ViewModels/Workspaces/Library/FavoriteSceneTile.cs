using System;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ImageViewer_AVN.DataModels.Library;

namespace ImageViewer_AVN.ViewModels.Workspaces.Library;

/// <summary>Display wrapper for one tile in the Gallery's Favorite Scenes section.</summary>
public sealed class FavoriteSceneTile
{
    public FavoriteSceneTile(FavoriteScene scene)
    {
        Scene = scene;
        DisplayTitle = scene.Title ?? PrettyLabel(scene.Label) ?? "Saved scene";
        SlotLabel = scene.Slot.StartsWith("quick", StringComparison.OrdinalIgnoreCase)
            ? "Quick save"
            : $"Slot {scene.Slot}";

        // SQLite text dates can come back as Unspecified; they were written as UTC.
        var local = DateTime.SpecifyKind(scene.SavedAtUtc, DateTimeKind.Utc).ToLocalTime();
        Subtitle = local.ToString("MMM d, yyyy · h:mm tt");

        Thumbnail = LoadThumbnail(scene.ThumbnailPath);
    }

    public FavoriteScene Scene { get; }
    public string DisplayTitle { get; }
    public string SlotLabel { get; }
    public string Subtitle { get; }
    public ImageSource? Thumbnail { get; }

    /// <summary>"chapter_2_beach" -> "Chapter 2 beach"</summary>
    private static string? PrettyLabel(string? label)
    {
        if (string.IsNullOrWhiteSpace(label)) return null;
        var text = label.Replace('_', ' ').Trim();
        return char.ToUpperInvariant(text[0]) + text[1..];
    }

    /// <summary>
    /// Load fully into memory (OnLoad) so the file isn't locked and can be deleted later,
    /// and decode small since tiles are only 240px wide.
    /// </summary>
    private static ImageSource? LoadThumbnail(string? path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.UriSource = new Uri(path);
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = 480;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch
        {
            return null; // corrupt screenshot: the tile shows its placeholder
        }
    }
}