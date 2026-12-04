using System.Globalization;

namespace ImageViewer_AVN.DataModels.Library;

/// <summary>A library entry's row in the AVN table: same id as the entry, its title and folder (.url for a Steam link).</summary>
public sealed record LibraryAvn(Guid Id, string Title, string Folder);

/// <summary>Total play time of a visual novel and when its last session ended (UTC); from the AVN table.</summary>
public sealed record VnPlayStats(TimeSpan Playtime, DateTime? LastPlayedUtc);

/// <summary>How play time reads on the Library page and the gallery.</summary>
public static class PlaytimeText
{
    /// <summary>"Not played yet", "Under a minute", "45 m", "12 h 34 m".</summary>
    public static string Format(TimeSpan? playtime)
    {
        if (playtime is not { } t || t <= TimeSpan.Zero) return "Not played yet";
        if (t < TimeSpan.FromMinutes(1)) return "Under a minute";
        var hours = (long)t.TotalHours;
        return hours == 0 ? $"{t.Minutes} m" : $"{hours.ToString("N0", CultureInfo.CurrentCulture)} h {t.Minutes} m";
    }

    /// <summary>"Today", "Yesterday", "3 days ago", or the date; null when it's never been played.</summary>
    public static string? FormatLastPlayed(DateTime? lastPlayedUtc, DateTime? nowUtc = null)
    {
        if (lastPlayedUtc is not { } last) return null;
        var today = (nowUtc ?? DateTime.UtcNow).ToLocalTime().Date;
        var day = last.ToLocalTime().Date;
        var days = (today - day).Days;
        return days switch
        {
            <= 0 => "Today",
            1 => "Yesterday",
            < 7 => $"{days} days ago",
            _ => day.ToString("MMM d, yyyy", CultureInfo.CurrentCulture)
        };
    }
}
