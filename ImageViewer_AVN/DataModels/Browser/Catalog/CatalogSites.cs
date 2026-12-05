using System.Globalization;
using System.Text;

namespace ImageViewer_AVN.DataModels.Browser.Catalog;

/// <summary>A site the home page can filter by.</summary>
/// <param name="Id">"f95" for F95zone, "vndb" for VNDB; otherwise VNDB's external-link site name ("steam", "itch").</param>
public record CatalogSite(string Id, string Name);

public static class CatalogSites
{
    public const string F95 = "f95";

    /// <summary>Also a VNDB link type; the Steam mirror (SteamSyncService) adds games VNDB doesn't list.</summary>
    public const string Steam = "steam";

    /// <summary>A VNDB link type: VndbSyncService records which VNs have a release on itch.io.</summary>
    public const string Itch = "itch";

    /// <summary>VNDB link type for the developer's Patreon page (StoreLinkResolver also accepts Patreon posts).</summary>
    public const string Patreon = "patreon";

    /// <summary>VNDB link type for the developer's SubscribeStar page.</summary>
    public const string SubscribeStar = "substar";

    /// <summary>The title's own VNDB entry (a card has one when it came from, or matched, the VNDB mirror).</summary>
    public const string Vndb = "vndb";

    /// <summary>
    /// Sites shown as filter chips and as source links on the cards, in display order: F95zone, Steam, itch.io,
    /// Patreon, SubscribeStar and VNDB.
    /// </summary>
    public static readonly IReadOnlyList<CatalogSite> All =
    [
        new(F95, "F95zone"),
        new(Steam, "Steam"),
        new(Itch, "itch.io"),
        new(Patreon, "Patreon"),
        new(SubscribeStar, "SubscribeStar"),
        new(Vndb, "VNDB")
    ];

    /// <summary>
    /// The sites from <see cref="All"/> that are VNDB release link types (see the "extlinks" list in
    /// https://api.vndb.org/kana/schema): VndbSyncService records which VNs have a release on each.
    /// </summary>
    public static IEnumerable<CatalogSite> VndbStores =>
        All.Where(s => s.Id is Steam or Itch or Patreon or SubscribeStar);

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
