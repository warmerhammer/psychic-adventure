using ImageViewer_AVN.DataModels.Browser.Catalog;

namespace ImageViewer_AVN.DataModels.Browser.Store;

/// <summary>
/// Plain-language names and chips for a <see cref="SearchConfig"/> (Searches page rows, the default saved name).
/// The stop labels follow the sliders in VnStoreBrowserViewModel; keep them in step.
/// </summary>
public static class SearchDescriber
{
    private static readonly string[] DateLabels = ["Last 7 days", "Last 30 days", "Last 90 days", "Last 180 days", "Last year", "All time"];
    private static readonly string[] ContentLabels = ["Safe", "Both", "NSFW"];
    private static readonly string[] RatingLabels = ["Any", "5.0+", "6.0+", "7.0+", "8.0+", "9.0+"];
    private static readonly string[] EngagementLabels = ["Any", "10+", "50+", "100+", "500+", "1,000+"];

    private static string At(string[] labels, int index) => labels[Math.Clamp(index, 0, labels.Length - 1)];

    /// <summary>Every non-default setting as a chip: "“text”", "Tag: Romance", "Site: steam", "NSFW", …</summary>
    public static List<string> Chips(SearchConfig c, IReadOnlyList<VnSortOption>? sorts = null)
    {
        var chips = new List<string>();
        if (c.Text.Length > 0) chips.Add($"“{c.Text}”");
        chips.AddRange(c.Tags.Select(t => t.Name));
        chips.AddRange(c.ExcludedTags.Select(t => $"Not: {t.Name}"));
        chips.AddRange(c.Sites.Select(s => $"Site: {CatalogSites.NameOf(s)}"));
        chips.Add(At(ContentLabels, c.ContentIndex));
        if (c.RatingIndex > 0) chips.Add($"Rating {At(RatingLabels, c.RatingIndex)}");
        if (c.EngagementIndex > 0) chips.Add($"Engagement {At(EngagementLabels, c.EngagementIndex)}");
        if (c.DateRangeIndex < DateLabels.Length - 1) chips.Add($"Updated: {At(DateLabels, c.DateRangeIndex)}");
        var sort = sorts?.FirstOrDefault(s => s.Value == c.Sort);
        chips.Add($"Sort: {sort?.Label ?? c.Sort}");
        return chips;
    }

    /// <summary>A short name: the search text and tags, else the main filters ("Romance + Drama · NSFW").</summary>
    public static string Describe(SearchConfig c, IReadOnlyList<VnSortOption>? sorts = null)
    {
        var parts = new List<string>();
        if (c.Text.Length > 0) parts.Add($"“{c.Text}”");
        if (c.Tags.Count > 0) parts.Add(string.Join(" + ", c.Tags.Take(3).Select(t => t.Name)) +
                                        (c.Tags.Count > 3 ? $" +{c.Tags.Count - 3}" : ""));
        if (c.ExcludedTags.Count > 0) parts.Add("without " + string.Join(", ", c.ExcludedTags.Take(2).Select(t => t.Name)) +
                                                (c.ExcludedTags.Count > 2 ? $" +{c.ExcludedTags.Count - 2}" : ""));
        if (c.ContentIndex != 0) parts.Add(At(ContentLabels, c.ContentIndex));
        if (c.RatingIndex > 0) parts.Add($"Rating {At(RatingLabels, c.RatingIndex)}");
        if (c.EngagementIndex > 0) parts.Add($"Engagement {At(EngagementLabels, c.EngagementIndex)}");
        if (parts.Count == 0 && c.Sites.Count > 0) parts.Add(string.Join(", ", c.Sites.Select(CatalogSites.NameOf)));
        if (parts.Count == 0 && c.DateRangeIndex < DateLabels.Length - 1) parts.Add(At(DateLabels, c.DateRangeIndex));
        if (parts.Count == 0) parts.Add(sorts?.FirstOrDefault(s => s.Value == c.Sort)?.Label ?? "All visual novels");
        return string.Join(" · ", parts);
    }

    /// <summary>"just now", "5 min ago", "3 h ago", "yesterday", "4 days ago", or the date.</summary>
    public static string Ago(DateTime utc)
    {
        var span = DateTime.UtcNow - utc;
        if (span < TimeSpan.FromMinutes(1)) return "just now";
        if (span < TimeSpan.FromHours(1)) return $"{(int)span.TotalMinutes} min ago";
        if (span < TimeSpan.FromDays(1)) return $"{(int)span.TotalHours} h ago";
        if (span < TimeSpan.FromDays(2)) return "yesterday";
        if (span < TimeSpan.FromDays(7)) return $"{(int)span.TotalDays} days ago";
        return utc.ToLocalTime().ToString("MMM d, yyyy");
    }
}
