using System.Globalization;
using CommunityToolkit.Mvvm.Messaging;
using ImageViewer_AVN.DataModels.Browser.Catalog;
using ImageViewer_AVN.Repos;
using ImageViewer_AVN.Repos.LocalDB;
using Microsoft.Extensions.Logging;

namespace ImageViewer_AVN.Services.Vndb;

/// <summary>Progress of a sync run, raised from a background thread.</summary>
public record VndbSyncProgress(VndbSyncKind Kind, int Processed, int LastNumericId, bool Completed, string? Error = null);

public enum VndbSyncKind
{
    Full,
    Incremental,
    Stores,
    SteamLinks
}

/// <summary>
/// Keeps the local VNDB mirror (see <see cref="VndbRepo"/>) up to date.
/// <list type="bullet">
/// <item><b>Full refresh</b>: pages through every VN by id (keyset: <c>id &gt;= last + 1</c>). Runs the first time and
/// then monthly, to pick up changed ratings, tags and covers, and to drop VNs deleted on VNDB. The cursor is
/// saved after every page, so closing the app mid-run resumes where it stopped.</item>
/// <item><b>Store pass</b>: after a full refresh, lists the VNs with a release on each site in
/// <see cref="CatalogSites.VndbStores"/> (ids only, so the pages are small). Resumes per store.</item>
/// <item><b>Steam link pass</b>: after a full refresh, the Steam app id of every release with a Steam link, so
/// <see cref="CatalogRepo.RematchAsync"/> can match Steam games to VNs exactly.</item>
/// <item><b>Incremental</b>: daily, fetches only VNs with an id above the highest one stored (new entries), and
/// their store links. The API has no "last modified" field, so edits wait for the next full refresh.</item>
/// </list>
/// A full refresh is roughly 550–700 pages of 100 (VNDB ids reached ~v70800 in Nov 2026). At the fastest spacing
/// (2 s) that is about 20–25 minutes, but VNDB's 1-second-per-minute execution budget may force the client to
/// slow down (see VndbApiClient), so expect anything up to a few hours. It runs in the background.
/// </summary>
public class VndbSyncService(VndbApiClient api, VndbRepo repo, CatalogRepo catalog, ILogger<VndbSyncService> logger)
    : IDisposable
{
    public const string SourceName = "VNDB";

    public static readonly TimeSpan FullRefreshInterval = TimeSpan.FromDays(30);
    public static readonly TimeSpan IncrementalInterval = TimeSpan.FromDays(1);

    /// <summary>How often the background loop checks whether a sync is due.</summary>
    private static readonly TimeSpan CheckInterval = TimeSpan.FromHours(1);

    private const string KeyLastFull = "LastFullRefreshUtc";
    private const string KeyLastIncremental = "LastIncrementalUtc";
    private const string KeyFullStarted = "FullRefreshStartedUtc";
    private const string KeyFullCursor = "FullRefreshCursor";
    private const string KeyLastStorePass = "LastStorePassUtc";
    private const string KeyStorePassDone = "StorePassDoneStores"; // comma-separated, while a pass is running
    private const string KeyLastSteamLinks = "LastSteamLinkPassUtc";

    private readonly SemaphoreSlim _runLock = new(1, 1);
    private CancellationTokenSource? _cts;
    private Task? _loop;

    /// <summary>Raised on a background thread; marshal to the dispatcher before touching UI.</summary>
    public event EventHandler<VndbSyncProgress>? ProgressChanged;

    public bool IsRunning => _runLock.CurrentCount == 0;

    /// <summary>
    /// Whether a store pass (which VNs are on Steam, itch.io, …) is still due or running, and how many of the
    /// stores in <see cref="CatalogSites.VndbStores"/> it has finished.
    /// </summary>
    public async Task<(bool Pending, int Done, int Total)> GetStorePassStatusAsync(CancellationToken ct = default)
    {
        var total = CatalogSites.VndbStores.Count();
        var doneList = await repo.GetStateAsync(KeyStorePassDone, ct);
        var lastStores = await GetTimeAsync(KeyLastStorePass, ct);
        var lastFull = await GetTimeAsync(KeyLastFull, ct);

        var pending = doneList != null || lastStores is null || (lastFull is { } f && lastStores < f);
        var done = doneList?.Split(',', StringSplitOptions.RemoveEmptyEntries).Length ?? 0;
        return (pending, pending ? done : total, total);
    }

    /// <summary>Whether a complete full pass has ever finished (false while the catalog is first being built).</summary>
    public async Task<bool> HasCompletedFirstSyncAsync(CancellationToken ct = default) =>
        await GetTimeAsync(KeyLastFull, ct) is not null;

    /// <summary>Starts the background loop: first check after <paramref name="initialDelay"/>, then hourly.</summary>
    public void Start(TimeSpan? initialDelay = null)
    {
        if (_loop is not null) return;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _loop = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(initialDelay ?? TimeSpan.FromSeconds(15), ct);
                while (!ct.IsCancellationRequested)
                {
                    await RunIfDueAsync(ct);
                    await Task.Delay(CheckInterval, ct);
                }
            }
            catch (OperationCanceledException)
            {
                // app closing
            }
        }, ct);
    }

    public void Stop()
    {
        _cts?.Cancel();
        _loop = null;
    }

    /// <summary>Runs whichever sync is due, if any. Safe to call from a "Sync now" button.</summary>
    public async Task RunIfDueAsync(CancellationToken ct = default, bool force = false)
    {
        if (!await _runLock.WaitAsync(0, ct)) return; // already running
        try
        {
            await repo.BackfillTitleKeysAsync(ct);

            var now = DateTime.UtcNow;
            var fullInProgress = await repo.GetStateAsync(KeyFullCursor, ct) is not null;
            var lastFull = await GetTimeAsync(KeyLastFull, ct);
            var lastIncremental = await GetTimeAsync(KeyLastIncremental, ct);

            if (fullInProgress || lastFull is null || now - lastFull >= FullRefreshInterval ||
                await repo.CountAsync(ct) == 0)
                await RunFullRefreshAsync(ct);
            else if (force || lastIncremental is null || now - lastIncremental >= IncrementalInterval)
                await RunIncrementalAsync(ct);

            // After a full refresh, or when an earlier pass was interrupted (or never ran).
            lastFull = await GetTimeAsync(KeyLastFull, ct);
            if (await GetTimeAsync(KeyLastStorePass, ct) is not { } lastStores ||
                lastFull is null || lastStores < lastFull ||
                await repo.GetStateAsync(KeyStorePassDone, ct) is not null)
                await RunStorePassAsync(ct);

            // Also runs once for catalogs built before Steam links were recorded.
            if (await GetTimeAsync(KeyLastSteamLinks, ct) is not { } lastLinks || lastFull is null ||
                lastLinks < lastFull)
                await RunSteamLinkPassAsync(ct);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception e)
        {
            // Leave the cursors in place; the next check resumes from them.
            logger.LogError(e, "VNDB sync failed");
            ProgressChanged?.Invoke(this, new VndbSyncProgress(VndbSyncKind.Full, 0, 0, false, e.Message));
        }
        finally
        {
            _runLock.Release();
        }
    }

    private async Task RunFullRefreshAsync(CancellationToken ct)
    {
        var startedText = await repo.GetStateAsync(KeyFullStarted, ct);
        var started = ParseTime(startedText) ?? DateTime.UtcNow;
        if (startedText is null) await repo.SetStateAsync(KeyFullStarted, started.ToString("o"), ct);

        var cursor = int.TryParse(await repo.GetStateAsync(KeyFullCursor, ct), out var c) ? c : 0;
        if (cursor == 0) await repo.SetStateAsync(KeyFullCursor, "0", ct);

        logger.LogInformation("VNDB full refresh from v{Cursor}", cursor);
        var processed = 0;

        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var page = await api.GetVnsAfterAsync(cursor, ct);
            if (page.Results.Count == 0) break;

            await repo.UpsertAsync(page.Results, DateTime.UtcNow, ct);
            cursor = page.Results.Max(v => v.NumericId);
            processed += page.Results.Count;
            await repo.SetStateAsync(KeyFullCursor, cursor.ToString(CultureInfo.InvariantCulture), ct);
            Report(VndbSyncKind.Full, processed, cursor, false);

            if (!page.More) break;
        }

        // Everything still on VNDB was touched after `started`; the rest was deleted or merged there.
        var removed = await repo.DeleteNotSyncedSinceAsync(started, ct);
        await catalog.RematchAsync(ct);

        var done = DateTime.UtcNow.ToString("o");
        await repo.SetStateAsync(KeyLastFull, done, ct);
        await repo.SetStateAsync(KeyLastIncremental, done, ct);
        await repo.SetStateAsync(KeyFullCursor, null, ct);
        await repo.SetStateAsync(KeyFullStarted, null, ct);

        logger.LogInformation("VNDB full refresh done: {Processed} VNs, {Removed} removed", processed, removed);
        Report(VndbSyncKind.Full, processed, cursor, true);
    }

    private async Task RunIncrementalAsync(CancellationToken ct)
    {
        var start = await repo.GetMaxNumericIdAsync(ct);
        var cursor = start;
        logger.LogInformation("VNDB incremental sync after v{Cursor}", cursor);
        var processed = 0;

        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var page = await api.GetVnsAfterAsync(cursor, ct);
            if (page.Results.Count == 0) break;

            await repo.UpsertAsync(page.Results, DateTime.UtcNow, ct);
            cursor = page.Results.Max(v => v.NumericId);
            processed += page.Results.Count;
            Report(VndbSyncKind.Incremental, processed, cursor, false);

            if (!page.More) break;
        }

        if (processed > 0)
        {
            // Store links for just the new VNs: one small request per store.
            foreach (var store in CatalogSites.VndbStores)
                await repo.SetStoreMembershipAsync(store.Id, await GetStoreIdsAsync(store.Id, start, ct),
                    replaceAll: false, ct);
            await repo.SetSteamLinksAsync(await GetSteamLinksAsync(start + 1, ct), replaceAll: false, ct);
            await catalog.RematchAsync(ct);
        }

        await repo.SetStateAsync(KeyLastIncremental, DateTime.UtcNow.ToString("o"), ct);
        logger.LogInformation("VNDB incremental sync done: {Processed} new VNs", processed);
        Report(VndbSyncKind.Incremental, processed, cursor, true);
    }

    /// <summary>Re-lists the VNs on every store. Stores finished in an interrupted pass are skipped.</summary>
    private async Task RunStorePassAsync(CancellationToken ct)
    {
        var done = (await repo.GetStateAsync(KeyStorePassDone, ct) ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        await repo.SetStateAsync(KeyStorePassDone, string.Join(",", done), ct);

        var processed = 0;
        foreach (var store in CatalogSites.VndbStores.Where(s => !done.Contains(s.Id)))
        {
            var ids = await GetStoreIdsAsync(store.Id, 0, ct);
            await repo.SetStoreMembershipAsync(store.Id, ids, replaceAll: true, ct);
            processed += ids.Count;
            done.Add(store.Id);
            await repo.SetStateAsync(KeyStorePassDone, string.Join(",", done), ct);
            logger.LogInformation("VNDB store pass: {Store} has {Count} VNs", store.Id, ids.Count);
            Report(VndbSyncKind.Stores, processed, 0, false);
        }

        await repo.SetStateAsync(KeyLastStorePass, DateTime.UtcNow.ToString("o"), ct);
        await repo.SetStateAsync(KeyStorePassDone, null, ct);
        Report(VndbSyncKind.Stores, processed, 0, true);
    }

    /// <summary>Re-reads every Steam link on VNDB (a few dozen pages), then rematches Steam games.</summary>
    private async Task RunSteamLinkPassAsync(CancellationToken ct)
    {
        var links = await GetSteamLinksAsync(0, ct);
        await repo.SetSteamLinksAsync(links, replaceAll: true, ct);
        await catalog.RematchAsync(ct);
        await repo.SetStateAsync(KeyLastSteamLinks, DateTime.UtcNow.ToString("o"), ct);
        logger.LogInformation("VNDB Steam link pass: {Count} links", links.Count);
        Report(VndbSyncKind.SteamLinks, links.Count, 0, true);
    }

    /// <summary>(VN, Steam app) pairs from VNDB release links; only VNs from <paramref name="minVnNumericId"/> up when &gt; 0.</summary>
    private async Task<List<(string VnId, int AppId)>> GetSteamLinksAsync(int minVnNumericId, CancellationToken ct)
    {
        var links = new List<(string VnId, int AppId)>();
        var cursor = 0;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var (page, last, more) = await api.GetSteamLinksAsync(cursor, minVnNumericId, ct);
            links.AddRange(page);
            cursor = last;
            if (!more) break;
        }

        return links;
    }

    private async Task<List<string>> GetStoreIdsAsync(string store, int afterNumericId, CancellationToken ct)
    {
        var ids = new List<string>();
        var cursor = afterNumericId;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var page = await api.GetVnIdsOnStoreAsync(store, cursor, ct);
            if (page.Results.Count == 0) break;
            ids.AddRange(page.Results.Select(r => r.Id));
            cursor = page.Results.Max(r => r.NumericId);
            if (!page.More) break;
        }

        return ids;
    }

    private void Report(VndbSyncKind kind, int processed, int cursor, bool completed)
    {
        ProgressChanged?.Invoke(this, new VndbSyncProgress(kind, processed, cursor, completed));
        WeakReferenceMessenger.Default.Send(new CatalogUpdatedMessage(SourceName, processed, completed));
    }

    private async Task<DateTime?> GetTimeAsync(string key, CancellationToken ct) =>
        ParseTime(await repo.GetStateAsync(key, ct));

    private static DateTime? ParseTime(string? s) =>
        DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var d) ? d : null;

    public void Dispose()
    {
        Stop();
        _cts?.Dispose();
    }
}
