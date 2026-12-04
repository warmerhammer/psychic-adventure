using System.Globalization;
using CommunityToolkit.Mvvm.Messaging;
using ImageViewer_AVN.DataModels.Browser.Catalog;
using ImageViewer_AVN.Repos;
using ImageViewer_AVN.Repos.LocalDB;
using Microsoft.Extensions.Logging;

namespace ImageViewer_AVN.Services.Catalog;

/// <summary>
/// Keeps the local F95zone mirror (see <see cref="F95CatalogRepo"/>) up to date, through the same
/// latest_data.php endpoint and hidden WebView2 session as <see cref="F95ZoneRepo"/>.
/// <list type="bullet">
/// <item><b>Full pass</b>: every page of games sorted by title (stable while it runs). First run, then monthly.
/// The page number is saved as it goes, so a restart resumes. Threads not seen in a complete pass are removed.</item>
/// <item><b>Incremental</b>: every 6 hours, the newest-updated pages until it reaches updates it already has.</item>
/// </list>
/// Background runs never show F95zone's verification window. If Cloudflare (or a login) needs the user, the run
/// stops, <see cref="NeedsVerification"/> turns true and the home page offers a button that runs the sync
/// interactively.
/// </summary>
public class F95SyncService(F95ZoneRepo f95, F95CatalogRepo repo, VndbRepo state, CatalogRepo catalog,
    ILogger<F95SyncService> logger) : IDisposable
{
    public const string SourceName = "F95zone";

    public static readonly TimeSpan FullInterval = TimeSpan.FromDays(30);
    public static readonly TimeSpan IncrementalInterval = TimeSpan.FromHours(6);
    private static readonly TimeSpan CheckInterval = TimeSpan.FromHours(1);

    /// <summary>Pause between page requests, to stay gentle on F95zone.</summary>
    private static readonly TimeSpan RequestSpacing = TimeSpan.FromSeconds(3);

    private const int Rows = 90;
    private const int MaxIncrementalPages = 30;

    private const string KeyLastFull = "F95:LastFullUtc";
    private const string KeyLastIncremental = "F95:LastIncrementalUtc";
    private const string KeyFullStarted = "F95:FullStartedUtc";
    private const string KeyFullPage = "F95:FullNextPage";
    private const string KeyMaxTs = "F95:MaxUpdatedTs";

    private readonly SemaphoreSlim _runLock = new(1, 1);
    private CancellationTokenSource? _cts;
    private Task? _loop;
    private bool _needsVerification;

    public bool IsRunning => _runLock.CurrentCount == 0;

    /// <summary>Whether a complete full pass has ever finished (false while the catalog is first being built).</summary>
    public async Task<bool> HasCompletedFirstSyncAsync(CancellationToken ct = default) =>
        await GetTimeAsync(KeyLastFull, ct) is not null;

    /// <summary>True after a background run stopped because F95zone wants the user to finish its check.</summary>
    public bool NeedsVerification
    {
        get => _needsVerification;
        private set
        {
            if (_needsVerification == value) return;
            _needsVerification = value;
            WeakReferenceMessenger.Default.Send(new F95AccessChangedMessage(value));
        }
    }

    public void Start(TimeSpan? initialDelay = null)
    {
        if (_loop is not null) return;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _loop = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(initialDelay ?? TimeSpan.FromSeconds(20), ct);
                while (!ct.IsCancellationRequested)
                {
                    // Once the user has been asked, wait for them to press the button rather than retrying.
                    if (!NeedsVerification) await RunIfDueAsync(interactive: false, ct: ct);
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

    /// <summary>
    /// Runs whichever pass is due. <paramref name="interactive"/> = true (from a button) lets F95zone's
    /// verification window appear if it's needed, and runs the incremental pass even if it isn't due.
    /// </summary>
    public async Task RunIfDueAsync(bool interactive, CancellationToken ct = default)
    {
        if (!await _runLock.WaitAsync(0, ct)) return;
        try
        {
            var now = DateTime.UtcNow;
            var fullInProgress = await state.GetStateAsync(KeyFullPage, ct) is not null;
            var lastFull = await GetTimeAsync(KeyLastFull, ct);
            var lastIncremental = await GetTimeAsync(KeyLastIncremental, ct);

            if (fullInProgress || lastFull is null || now - lastFull >= FullInterval)
                await RunFullAsync(interactive, ct);
            else if (interactive || lastIncremental is null || now - lastIncremental >= IncrementalInterval)
                await RunIncrementalAsync(interactive, ct);

            NeedsVerification = false;
        }
        catch (F95AccessException e)
        {
            logger.LogWarning("F95zone sync paused: {Message}", e.Message);
            NeedsVerification = true;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception e)
        {
            logger.LogError(e, "F95zone sync failed");
        }
        finally
        {
            _runLock.Release();
        }
    }

    private async Task RunFullAsync(bool interactive, CancellationToken ct)
    {
        var startedText = await state.GetStateAsync(KeyFullStarted, ct);
        var started = ParseTime(startedText) ?? DateTime.UtcNow;
        if (startedText is null) await state.SetStateAsync(KeyFullStarted, started.ToString("o"), ct);

        var page = int.TryParse(await state.GetStateAsync(KeyFullPage, ct), out var p) ? p : 1;
        await state.SetStateAsync(KeyFullPage, page.ToString(CultureInfo.InvariantCulture), ct);
        logger.LogInformation("F95zone full pass from page {Page}", page);

        var processed = 0;
        long maxTs = 0;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var (threads, lastPage) = await f95.ListThreadsAsync(page, Rows, "title", interactive, ct);
            NeedsVerification = false;
            if (threads.Count == 0) break;

            await repo.UpsertAsync(threads, DateTime.UtcNow, ct);
            processed += threads.Count;
            maxTs = Math.Max(maxTs, threads.Max(t => t.Ts));
            Report(processed, false);

            if (page >= lastPage) break;
            page++;
            await state.SetStateAsync(KeyFullPage, page.ToString(CultureInfo.InvariantCulture), ct);
            await Task.Delay(RequestSpacing, ct);
        }

        var removed = await repo.DeleteNotSyncedSinceAsync(started, ct);
        await catalog.RematchAsync(ct);

        var done = DateTime.UtcNow.ToString("o");
        await state.SetStateAsync(KeyLastFull, done, ct);
        await state.SetStateAsync(KeyLastIncremental, done, ct);
        await state.SetStateAsync(KeyFullPage, null, ct);
        await state.SetStateAsync(KeyFullStarted, null, ct);
        await RaiseMaxTsAsync(maxTs, ct);

        logger.LogInformation("F95zone full pass done: {Processed} games, {Removed} removed", processed, removed);
        Report(processed, true);
    }

    private async Task RunIncrementalAsync(bool interactive, CancellationToken ct)
    {
        var known = long.TryParse(await state.GetStateAsync(KeyMaxTs, ct), out var k) ? k : 0;
        // An hour of overlap, in case updates landed out of order.
        var stopBelow = known - 3600;

        var processed = 0;
        long maxTs = 0;
        for (var page = 1; page <= MaxIncrementalPages; page++)
        {
            ct.ThrowIfCancellationRequested();
            var (threads, lastPage) = await f95.ListThreadsAsync(page, Rows, "date", interactive, ct);
            NeedsVerification = false;
            if (threads.Count == 0) break;

            await repo.UpsertAsync(threads, DateTime.UtcNow, ct);
            processed += threads.Count;
            maxTs = Math.Max(maxTs, threads.Max(t => t.Ts));
            Report(processed, false);

            if (threads.Min(t => t.Ts) < stopBelow || page >= lastPage) break;
            await Task.Delay(RequestSpacing, ct);
        }

        if (processed > 0) await catalog.RematchAsync(ct);
        await RaiseMaxTsAsync(maxTs, ct);
        await state.SetStateAsync(KeyLastIncremental, DateTime.UtcNow.ToString("o"), ct);
        logger.LogInformation("F95zone incremental sync done: {Processed} games refreshed", processed);
        Report(processed, true);
    }

    private async Task RaiseMaxTsAsync(long maxTs, CancellationToken ct)
    {
        var known = long.TryParse(await state.GetStateAsync(KeyMaxTs, ct), out var k) ? k : 0;
        if (maxTs > known)
            await state.SetStateAsync(KeyMaxTs, maxTs.ToString(CultureInfo.InvariantCulture), ct);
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
