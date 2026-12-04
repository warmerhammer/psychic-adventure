using System.Globalization;
using System.Text;

namespace ImageViewer_AVN.DataModels.Browser.Catalog;

/// <summary>A site the home page can filter by.</summary>
/// <param name="Id">"f95" for F95zone; otherwise VNDB's external-link site name (e.g. "steam").</param>
public record CatalogSite(string Id, string Name);

public static class CatalogSites
{
    public const string F95 = "f95";

    /// <summary>Also a VNDB link type; the Steam mirror (SteamSyncService) adds games VNDB doesn't list.</summary>
    public const string Steam = "steam";

    /// <summary>
    /// Sites shown as filter chips, in display order. Apart from F95zone these are VNDB release link
    /// types (see the "extlinks" list in https://api.vndb.org/kana/schema); VndbSyncService records which
    /// VNs have a release on each of them.
    /// </summary>
    public static readonly IReadOnlyList<CatalogSite> All =
    [
        new(F95, "F95zone"),
        new(Steam, "Steam"),
        new("itch", "itch.io"),
        new("dlsite", "DLsite"),
        new("patreon", "Patreon"),
        new("substar", "SubscribeStar"),
        new("gog", "GOG"),
        new("dmm", "DMM / FANZA"),
        new("johren", "Johren"),
        new("mg", "MangaGamer"),
        new("jastusa", "JAST"),
        new("denpa", "Denpasoft"),
        new("kagura", "Kagura Games"),
        new("nutaku", "Nutaku"),
        new("fakku", "Fakku"),
        new("gamejolt", "Game Jolt")
    ];

    /// <summary>The VNDB link types from <see cref="All"/> (everything but F95zone).</summary>
    public static IEnumerable<CatalogSite> VndbStores => All.Where(s => s.Id != F95);

    public static string NameOf(string id) => All.FirstOrDefault(s => s.Id == id)?.Name ?? id;
}

/// <summary>Normalization used to match the same game across F95zone and VNDB.</summary>
public static class CatalogKeys
{
    /// <summary>
    /// Lowercase letters and digits only, accents removed, "&amp;" read as "and":
    /// "Being a DIK" and "Being a Dik!" both become "beingadik". Empty for titles with no letters or digits.
    /// </summary>
    public static string Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var decomposed = text.Replace("&", " and ").Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(ch)) sb.Append(char.ToLowerInvariant(ch));
        }

        return sb.ToString();
    }
}
