using System.Text.RegularExpressions;

namespace ImageViewer_AVN.Services.Library;

/// <summary>What kind of page a link points to, in order of preference (lowest first).</summary>
public enum LinkKind
{
    Steam,
    Itch,
    Patreon,
    SubscribeStar,

    /// <summary>The developer's own website (only when the caller says so; see <see cref="LinkPolicy.Check"/>).</summary>
    DeveloperSite,

    /// <summary>Another store that sells the visual novel (DLsite, Fanza, GOG, ...).</summary>
    Store,

    /// <summary>A page that isn't a known store or reference site.</summary>
    Other,

    /// <summary>An F95zone thread page: f95zone.to/threads/... (never a file or masked link).</summary>
    F95Thread,

    /// <summary>A database page about the visual novel (VNDB): the last resort.</summary>
    Reference
}

/// <summary>The verdict on one URL: allowed with its kind and normalized form, or rejected with a reason.</summary>
public sealed record LinkCheck(string Original, bool IsAllowed, LinkKind? Kind, Uri? Normalized, string? RejectionReason)
{
    public static LinkCheck Reject(string url, string reason) => new(url, false, null, null, reason);
}

/// <summary>
/// The one place external links are checked. Every link the app stores or shows goes through here:
/// <list type="bullet">
/// <item>The developer's official link is preferred: Steam, itch.io, Patreon / SubscribeStar, the developer's site.</item>
/// <item>F95zone links must be thread pages (f95zone.to/threads/...). Anything else on F95zone is rejected.</item>
/// <item>Direct links to file hosts (mega, pixeldrain, gofile, mediafire, workupload, ...) are never stored or shown.</item>
/// <item>Only http and https links are allowed.</item>
/// </list>
/// See docs/ARCHITECTURE.md.
/// </summary>
public static partial class LinkPolicy
{
    /// <summary>File hosts and link shorteners/lockers that front them. Subdomains match too.</summary>
    private static readonly string[] FileHosts =
    [
        "mega.nz", "mega.co.nz", "mega.io",
        "pixeldrain.com", "pixeldrain.net",
        "gofile.io",
        "mediafire.com",
        "workupload.com",
        "anonfiles.com", "bayfiles.com",
        "zippyshare.com",
        "uploadhaven.com",
        "mixdrop.co", "mixdrop.to",
        "krakenfiles.com",
        "racaty.io", "racaty.net",
        "nopy.to",
        "catbox.moe", "litterbox.catbox.moe",
        "files.fm",
        "1fichier.com",
        "uptobox.com",
        "uploaded.net", "ul.to",
        "rapidgator.net", "rg.to",
        "nitroflare.com",
        "turbobit.net",
        "katfile.com",
        "ddownload.com",
        "filefactory.com",
        "sendspace.com",
        "send.cm",
        "buzzheavier.com",
        "datanodes.to",
        "qiwi.gg",
        "transfer.sh",
        "wetransfer.com",
        "dropbox.com", "dropboxusercontent.com",
        "drive.google.com", "docs.google.com",
        "onedrive.live.com", "1drv.ms",
        "terabox.com",
        "trashbox.ru",
        "filen.io",
        "dropapk.to",
        "letsupload.io",
        "hexupload.net"
    ];

    private static readonly (string Domain, LinkKind Kind)[] KnownSites =
    [
        ("store.steampowered.com", LinkKind.Steam),
        ("steamcommunity.com", LinkKind.Steam),
        ("itch.io", LinkKind.Itch),
        ("patreon.com", LinkKind.Patreon),
        ("subscribestar.com", LinkKind.SubscribeStar),
        ("subscribestar.adult", LinkKind.SubscribeStar),
        ("dlsite.com", LinkKind.Store),
        ("dmm.co.jp", LinkKind.Store),
        ("fanza.com", LinkKind.Store),
        ("gog.com", LinkKind.Store),
        ("mangagamer.com", LinkKind.Store),
        ("jastusa.com", LinkKind.Store),
        ("johren.games", LinkKind.Store),
        ("nutaku.net", LinkKind.Store),
        ("fakku.net", LinkKind.Store),
        ("kagura-games.com", LinkKind.Store),
        ("denpasoft.com", LinkKind.Store),
        ("gamejolt.com", LinkKind.Store),
        ("vndb.org", LinkKind.Reference)
    ];

    /// <summary>Checks one URL. Pass <paramref name="isDeveloperSite"/> when the caller knows it is the developer's site.</summary>
    public static LinkCheck Check(string? url, bool isDeveloperSite = false)
    {
        var original = url ?? "";
        var text = original.Trim();
        if (text.Length == 0) return LinkCheck.Reject(original, "Empty link.");
        if (!text.Contains("://", StringComparison.Ordinal)) text = "https://" + text;

        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || string.IsNullOrEmpty(uri.Host))
            return LinkCheck.Reject(original, "Not a valid web address.");
        if (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
            return LinkCheck.Reject(original, "Only web links (http, https) are allowed.");
        if (!string.IsNullOrEmpty(uri.UserInfo))
            return LinkCheck.Reject(original, "Links with a user name or password aren't allowed.");

        var host = uri.IdnHost.TrimEnd('.').ToLowerInvariant();

        if (FileHosts.Any(h => HostMatches(host, h)))
            return LinkCheck.Reject(original, "Direct links to file hosts aren't stored or shown.");

        if (HostMatches(host, "f95zone.to") || HostMatches(host, "f95zone.com"))
        {
            var thread = F95ThreadPath().Match(uri.AbsolutePath);
            if (!thread.Success)
                return LinkCheck.Reject(original, "F95zone links must point to a thread page (f95zone.to/threads/...).");
            // Normalize to the thread itself: drop the page number, post anchor and query.
            var threadUri = new Uri($"https://f95zone.to/threads/{thread.Groups["slug"].Value}/");
            return new LinkCheck(original, true, LinkKind.F95Thread, threadUri, null);
        }

        var kind = isDeveloperSite
            ? LinkKind.DeveloperSite
            : KnownSites.FirstOrDefault(s => HostMatches(host, s.Domain)) is { Domain: not null } site
                ? site.Kind
                : LinkKind.Other;

        var normalized = new UriBuilder(uri) { Host = host, Port = uri.IsDefaultPort ? -1 : uri.Port }.Uri;
        return new LinkCheck(original, true, kind, normalized, null);
    }

    public static bool IsAllowed(string? url) => Check(url).IsAllowed;

    /// <summary>
    /// The allowed links, best first (official links before stores, other sites, F95zone threads and VNDB), without
    /// duplicates. Rejected links are dropped. <paramref name="developerSite"/> marks the developer's own site.
    /// </summary>
    public static IReadOnlyList<LinkCheck> Rank(IEnumerable<string?> urls, string? developerSite = null)
    {
        var developer = developerSite == null ? null : Check(developerSite).Normalized;
        return urls
            .Select(u => Check(u))
            .Where(c => c.IsAllowed)
            .Select(c => developer != null && SameSite(c.Normalized!, developer) && c.Kind is LinkKind.Other
                ? c with { Kind = LinkKind.DeveloperSite }
                : c)
            .DistinctBy(c => c.Normalized!.AbsoluteUri.TrimEnd('/').ToLowerInvariant())
            .Select((c, index) => (c, index))
            .OrderBy(x => x.c.Kind)
            .ThenBy(x => x.index) // stable: the caller's order within a kind
            .Select(x => x.c)
            .ToList();
    }

    /// <summary>The best allowed link, or null when none is allowed.</summary>
    public static Uri? Best(IEnumerable<string?> urls, string? developerSite = null) =>
        Rank(urls, developerSite).FirstOrDefault()?.Normalized;

    private static bool SameSite(Uri a, Uri b) =>
        string.Equals(a.Host, b.Host, StringComparison.OrdinalIgnoreCase);

    private static bool HostMatches(string host, string domain) =>
        host == domain || host.EndsWith("." + domain, StringComparison.Ordinal);

    // /threads/some-game.12345/, /threads/12345/, optionally followed by page-N, a post anchor or unread.
    [GeneratedRegex(@"^/threads/(?<slug>(?:[^/]+\.)?\d+)(?:/(?:page-\d+/?|unread/?|latest/?|post-\d+/?)?)?$", RegexOptions.IgnoreCase)]
    private static partial Regex F95ThreadPath();
}
