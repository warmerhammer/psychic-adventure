using System.Collections.Concurrent;
using ImageViewer_AVN.DataModels.Browser.Vndb;
using ImageViewer_AVN.Repos;

namespace ImageViewer_AVN.Services.Catalog;

/// <summary>
/// Finds a visual novel's page on a store (Steam, itch.io, DLsite, …) from VNDB's release links, for the source
/// links on home page cards. The store pass only records <em>whether</em> a VN is on a store, so the URL is looked
/// up the first time it's clicked (one VNDB request per VN) and remembered for the app session.
/// </summary>
public class StoreLinkResolver(VndbApiClient api)
{
    /// <summary>VNDB link types that count as the same store as a site id (Patreon posts link to Patreon).</summary>
    private static readonly Dictionary<string, string[]> Aliases = new()
    {
        ["patreon"] = ["patreon", "patreonp"]
    };

    private readonly ConcurrentDictionary<string, Task<List<VndbExtLink>>> _linksByVn = new();

    /// <summary>The store page of <paramref name="vndbId"/> on <paramref name="siteId"/>, or null if VNDB has none.</summary>
    public async Task<string?> ResolveAsync(string vndbId, string siteId, CancellationToken ct = default)
    {
        var task = _linksByVn.GetOrAdd(vndbId, id => api.GetReleaseLinksAsync(id, CancellationToken.None));
        List<VndbExtLink> links;
        try
        {
            links = await task.WaitAsync(ct);
        }
        catch when (!ct.IsCancellationRequested)
        {
            _linksByVn.TryRemove(vndbId, out _); // don't cache a failure
            throw;
        }

        var names = Aliases.GetValueOrDefault(siteId) ?? [siteId];
        // Prefer the exact site name (a store page over, say, a Patreon post), in the order VNDB lists them.
        return names.Select(n => links.FirstOrDefault(l => l.Name == n)?.Url)
            .FirstOrDefault(u => !string.IsNullOrEmpty(u));
    }
}
