using System.Text.RegularExpressions;

namespace ImageViewer_AVN.DataModels.Library;

/// <summary>
/// The key metadata (notes, ratings, wishlist, ...) is stored under. The VNDB id is preferred ("v17"); without one a
/// source-specific key is used: "steam:&lt;appid&gt;", "itch:&lt;url&gt;", "f95:&lt;threadId&gt;". A local visual
/// novel with no known source falls back to its library id: "local:&lt;guid&gt;". See docs/ARCHITECTURE.md.
/// </summary>
public readonly partial record struct VnKey
{
    public string Value { get; }

    private VnKey(string value) => Value = value;

    public static VnKey Vndb(string vndbId)
    {
        var id = vndbId.Trim().ToLowerInvariant();
        if (!VndbIdPattern().IsMatch(id)) throw new ArgumentException($"Not a VNDB id: {vndbId}", nameof(vndbId));
        return new VnKey(id);
    }

    public static VnKey Steam(long appId) => new($"steam:{appId}");
    public static VnKey Itch(string url) => new($"itch:{url.Trim().TrimEnd('/').ToLowerInvariant()}");
    public static VnKey F95(long threadId) => new($"f95:{threadId}");
    public static VnKey Local(Guid libraryId) => new($"local:{libraryId:D}");

    /// <summary>The best key for a set of source ids, VNDB first; null when none is set.</summary>
    public static VnKey? FromSources(VnSourceIds? ids)
    {
        if (ids == null) return null;
        if (!string.IsNullOrWhiteSpace(ids.Vndb) && VndbIdPattern().IsMatch(ids.Vndb.Trim().ToLowerInvariant()))
            return Vndb(ids.Vndb);
        if (ids.Steam is { } steam) return Steam(steam);
        if (!string.IsNullOrWhiteSpace(ids.Itch)) return Itch(ids.Itch);
        if (ids.F95 is { } f95) return F95(f95);
        return null;
    }

    /// <summary>A key read back from storage (its <see cref="Value"/> as written).</summary>
    public static VnKey FromStored(string value) => new(value);

    public override string ToString() => Value;

    [GeneratedRegex(@"^v[1-9][0-9]*$")]
    private static partial Regex VndbIdPattern();
}
