namespace ImageViewer_AVN.Services.Library;

/// <summary>What the catalog knows about where a visual novel can be found.</summary>
/// <param name="VndbId">"v17", or null.</param>
/// <param name="F95ThreadId">Its F95zone thread, or null.</param>
/// <param name="SteamAppId">Its Steam app, or null.</param>
/// <param name="Stores">VNDB store site ids it has a release on ("steam", "itch", "patreon", "substar", "dlsite", …).
/// Their URLs aren't stored, so they're looked up when needed.</param>
/// <param name="DeveloperSite">The developer's own site, when known.</param>
public sealed record VnLinkSource(
    string? VndbId,
    long? F95ThreadId,
    long? SteamAppId,
    IReadOnlyCollection<string> Stores,
    string? DeveloperSite = null);

/// <summary>
/// Looks up a store page from VNDB's release links: (vndbId, siteId) → URL, or null when VNDB has none.
/// In the app this is <c>StoreLinkResolver.ResolveAsync</c>.
/// </summary>
public delegate Task<string?> StoreLinkLookup(string vndbId, string siteId, CancellationToken ct);

/// <summary>
/// A visual novel's links, through <see cref="LinkPolicy"/>. "Get ↗" opens <see cref="BestAsync"/>: the developer's
/// official link (Steam, itch.io, Patreon / SubscribeStar, the developer's site), else the F95zone thread, else the
/// VNDB page. The details page lists <see cref="AllAsync"/>. File hosts never appear.
/// </summary>
public sealed class VnLinks(StoreLinkLookup? lookup)
{
    /// <summary>Official store sites, in the order "Get" prefers them.</summary>
    public static readonly IReadOnlyList<string> OfficialSites = ["steam", "itch", "patreon", "substar"];

    public static string SteamUrl(long appId) => $"https://store.steampowered.com/app/{appId}/";
    public static string F95Url(long threadId) => $"https://f95zone.to/threads/{threadId}/";
    public static string VndbUrl(string vndbId) => $"https://vndb.org/{vndbId}";

    /// <summary>The link "Get ↗" opens, or null when nothing is known. Looks up only as many store pages as it needs.</summary>
    public async Task<Uri?> BestAsync(VnLinkSource vn, CancellationToken ct = default)
    {
        foreach (var site in OfficialSites)
        {
            var url = site == "steam" && vn.SteamAppId is { } app
                ? SteamUrl(app)
                : vn.Stores.Contains(site) ? await LookUpAsync(vn, site, ct) : null;
            if (LinkPolicy.Best([url]) is { } official) return official;
        }

        return LinkPolicy.Best(Fallbacks(vn), vn.DeveloperSite);
    }

    /// <summary>Every allowed link, best first (official, other stores, F95zone thread, VNDB), without duplicates.</summary>
    public async Task<IReadOnlyList<LinkCheck>> AllAsync(VnLinkSource vn, CancellationToken ct = default)
    {
        var urls = new List<string?>();
        if (vn.SteamAppId is { } app) urls.Add(SteamUrl(app));
        foreach (var site in vn.Stores.Where(s => s != "steam" || vn.SteamAppId == null))
            urls.Add(await LookUpAsync(vn, site, ct));
        urls.Add(vn.DeveloperSite);
        urls.AddRange(Fallbacks(vn));
        return LinkPolicy.Rank(urls, vn.DeveloperSite);
    }

    private static IEnumerable<string?> Fallbacks(VnLinkSource vn)
    {
        if (vn.DeveloperSite != null) yield return vn.DeveloperSite;
        if (vn.F95ThreadId is { } thread) yield return F95Url(thread);
        if (vn.VndbId != null) yield return VndbUrl(vn.VndbId);
    }

    private async Task<string?> LookUpAsync(VnLinkSource vn, string site, CancellationToken ct)
    {
        if (lookup == null || vn.VndbId == null) return null;
        try
        {
            return await lookup(vn.VndbId, site, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return null; // offline or VNDB unavailable: fall back to the links we know
        }
    }
}
