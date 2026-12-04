using System.Globalization;
using CommunityToolkit.Mvvm.Messaging;
using ImageViewer_AVN.DataModels.Browser.Catalog;
using ImageViewer_AVN.Repos;
using ImageViewer_AVN.Repos.LocalDB;
using Microsoft.Extensions.Logging;

namespace ImageViewer_AVN.Services.Catalog;

/// <summary>
/// Keeps the local Steam mirror (see <see cref="SteamCatalogRepo"/>) up to date through <see cref="SteamStoreRepo"/>.
/// <list type="bullet">
/// <item><b>Search pass</b>: every page of games tagged Visual Novel, sorted by name. Daily, since review counts move
/// (about 130 pages, a few minutes). The offset is saved as it goes, so a restart resumes. Games not seen in a complete
/// pass are removed, unless VNDB links to them.</item>
/// <item><b>Details pass</b>: Steam pages VNDB links to that the search doesn't show (mostly adult-only games),
/// one /api/appdetails request each, at most <see cref="DetailsPerRun"/> per hourly check, each re-read weekly.</item>
/// </list>
/// The VNDB links themselves are read by VndbSyncService, which calls <see cref="CatalogRepo.RematchAsync"/> after.
/// </summary>
public class SteamSyncService(SteamStoreRepo steam, SteamCatalogRepo repo, VndbRepo state, CatalogRepo catalog,
    ILogger<SteamSyncService> logger) : IDisposable
{
    public const string SourceName = "Steam";

    public static readonly TimeSpan SearchInterval = TimeSpan.FromDays(1);
    public static readonly TimeSpan DetailsInterval = TimeSpan.FromDays(7);

    /// <summary>How long to wait before asking again about an app Steam had no details for.</summary>
    public static readonly TimeSpan MissRetryInterval = TimeSpan.FromDays(30);

    private static readonly TimeSpan CheckInterval = TimeSpan.FromHours(1);

    /// <summary>App details requests per check: about 10 minutes at Steam's request spacing.</summary>
    private const int DetailsPerRun = 400;

    private const string KeyLastSearch = "Steam:LastSearchUtc";
    private const string KeyLastSearchStarted = "Steam:LastSearchStartedUtc"; // start of the last complete pass
    private const string KeySearchStarted = "Steam:SearchStartedUtc";
    private const string KeySearchStart = "Steam:SearchNextStart";

    private readonly SemaphoreSlim _runLock = new(1, 1);
    private CancellationTokenSource? _cts;
    private Task? _loop;

    public bool IsRunning => _runLock.CurrentCount == 0;

    /// <summary>Whether a complete search pass has ever finished (false while the catalog is first being built).</summary>
    public async Task<bool> HasCompletedFirstSyncAsync(CancellationToken ct = default) =>
        await GetTimeAsync(KeyLastSearch, ct) is not null;

    public void Start(TimeSpan? initialDelay = null)
    {
        if (_loop is not null) return;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _loop = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(initialDelay ?? TimeSpan.FromSeconds(25), ct);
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

    /// <summary>Runs the search pass if it's due (or unfinished), then a batch of app details if any are due.</summary>
    public async Task RunIfDueAsync(CancellationToken ct = default)
    {
        if (!await _runLock.WaitAsync(0, ct)) return;
        try
        {
            var inProgress = await state.GetStateAsync(KeySearchStart, ct) is not null;
            var last = await GetTimeAsync(KeyLastSearch, ct);
            if (inProgress || last is null || DateTime.UtcNow - last >= SearchInterval)
                await RunSearchPassAsync(ct);

            await RunDetailsPassAsync(ct);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception e)
        {
            // Leave the offset in place; the next check resumes from it.
            logger.LogError(e, "Steam sync failed");
        }
        finally
        {
            _runLock.Release();
        }
    }

    private async Task RunSearchPassAsync(CancellationToken ct)
    {
        var startedText = await state.GetStateAsync(KeySearchStarted, ct);
        var started = ParseTime(startedText) ?? DateTime.UtcNow;
        if (startedText is null) await state.SetStateAsync(KeySearchStarted, started.ToString("o"), ct);

        var start = int.TryParse(await state.GetStateAsync(KeySearchStart, ct), out var s) ? s : 0;
        await state.SetStateAsync(KeySearchStart, start.ToString(CultureInfo.InvariantCulture), ct);
        logger.LogInformation("Steam search pass from result {Start}", start);

        var tagNames = await steam.GetTagNamesAsync(ct);
        var processed = 0;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var (apps, rows, total) = await steam.SearchVisualNovelsAsync(start, ct);
            if (rows == 0) break;

            await repo.UpsertSearchAsync(apps, tagNames, DateTime.UtcNow, ct);
            processed += apps.Count;
            Report(processed, false);

            start += rows;
            if (start >= total) break;
            await state.SetStateAsync(KeySearchStart, start.ToString(CultureInfo.InvariantCulture), ct);
        }

        var removed = await repo.DeleteStaleAsync(started, ct);
        await catalog.RematchAsync(ct);

        await state.SetStateAsync(KeyLastSearch, DateTime.UtcNow.ToString("o"), ct);
        await state.SetStateAsync(KeyLastSearchStarted, started.ToString("o"), ct);
        await state.SetStateAsync(KeySearchStart, null, ct);
        await state.SetStateAsync(KeySearchStarted, null, ct);

        logger.LogInformation("Steam search pass done: {Processed} games, {Removed} removed", processed, removed);
        Report(processed, true);
    }

    private async Task RunDetailsPassAsync(CancellationToken ct)
    {
        // Until a search pass has finished, every linked app would look missing from it.
        if (await GetTimeAsync(KeyLastSearchStarted, ct) is not { } searchStarted) return;

        var now = DateTime.UtcNow;
        var ids = await repo.GetLinkedAppsNeedingDetailsAsync(searchStarted, now - DetailsInterval,
            now - MissRetryInterval, DetailsPerRun, ct);
        if (ids.Count == 0) return;

        logger.LogInformation("Steam details pass: {Count} VNDB-linked apps", ids.Count);
        var processed = 0;
        foreach (var id in ids)
        {
            ct.ThrowIfCancellationRequested();
            if (await steam.GetAppDetailsAsync(id, ct) is { } details)
            {
                await repo.UpsertDetailsAsync(details, DateTime.UtcNow, ct);
                processed++;
                if (processed % 50 == 0) Report(processed, false);
            }
            else
            {
                await repo.RecordMissAsync(id, DateTime.UtcNow, ct);
            }
        }

        await catalog.RematchAsync(ct);
        logger.LogInformation("Steam details pass done: {Processed} of {Count} apps found", processed, ids.Count);
        Report(processed, true);
    }

    private static void Report(int processed, bool completed) =>
        WeakReferenceMessenger.Default.Send(new CatalogUpdatedMessage(SourceName, processed, completed));

    private async Task<DateTime?> GetTimeAsync(string key, CancellationToken ct) =>
        ParseTime(await state.GetStateAsync(key, ct));

    private static DateTime? ParseTime(string? s) =>
        DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var d) ? d : null;

    public void Dispose()
    {
        Stop();
        _cts?.Dispose();
    }
}
