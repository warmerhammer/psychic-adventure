using ImageViewer_AVN.DataModels.Browser.Store;
using ImageViewer_AVN.Repos.LocalDB;

namespace ImageViewer_AVN.Services.Catalog;

/// <summary>
/// The public pool of saved searches behind the Searches page's Trending and Popular lists. Every saved search is
/// public (published when saved, withdrawn when deleted); history is never shared. Only the configuration and its
/// title are published, never anything that identifies the user.
/// </summary>
public interface ISearchSharingService
{
    /// <summary>
    /// True when the pool is shared with other users (a sharing server). False: the pool is this machine's own
    /// saved searches.
    /// </summary>
    bool IsAvailable { get; }

    Task PublishAsync(string name, SearchConfig config, CancellationToken ct = default);

    Task UnpublishAsync(SearchConfig config, CancellationToken ct = default);

    /// <summary>
    /// Public searches by how often they were searched: since <paramref name="sinceUtc"/> (Trending: only those
    /// searched in that time) or ever (null, Popular: all of them, unsearched ones last).
    /// </summary>
    Task<IReadOnlyList<SearchUsage>> GetSharedUsageAsync(DateTime? sinceUtc, int limit, CancellationToken ct = default);
}

/// <summary>
/// The pool until there is a sharing server: the searches saved on this machine, ranked by this machine's search
/// history. Publishing has nothing to send (saving already put the search in the pool). A server-backed
/// implementation should publish every existing saved search when it first comes online (they were saved as public).
/// </summary>
public class LocalSearchSharingService(SavedSearchRepo repo) : ISearchSharingService
{
    public bool IsAvailable => false;

    public Task PublishAsync(string name, SearchConfig config, CancellationToken ct = default) => Task.CompletedTask;

    public Task UnpublishAsync(SearchConfig config, CancellationToken ct = default) => Task.CompletedTask;

    public async Task<IReadOnlyList<SearchUsage>> GetSharedUsageAsync(DateTime? sinceUtc, int limit,
        CancellationToken ct = default)
    {
        var saved = await repo.GetSavedAsync(ct);
        var counts = await repo.GetSearchCountsAsync(sinceUtc, ct);

        return saved
            .Select(s => counts.TryGetValue(s.Config.Key, out var c)
                ? new SearchUsage(s.Config, c.Count, c.LastUtc, s.Name)
                : new SearchUsage(s.Config, 0, s.LastOpenedUtc ?? s.CreatedUtc, s.Name))
            .Where(u => sinceUtc == null || u.Count > 0)
            .OrderByDescending(u => u.Count).ThenByDescending(u => u.LastUtc)
            .Take(limit)
            .ToList();
    }
}
