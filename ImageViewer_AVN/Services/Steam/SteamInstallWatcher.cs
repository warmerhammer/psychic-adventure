using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Threading;
using ImageViewer_AVN.Data.Enums;
using ImageViewer_AVN.DataModels.Browser;
using ImageViewer_AVN.DataModels.DownloadManager;
using ImageViewer_AVN.Repos.LocalDB;
using Microsoft.Extensions.Logging;

namespace ImageViewer_AVN.Services.Steam;

/// <summary>One Steam install the app is following: its row in the download panel and in the Import Manager.</summary>
public sealed class SteamInstall
{
    public required int AppId { get; init; }
    public required string Title { get; init; }

    /// <summary>Shown in the browser's download panel (<c>DownloadPanelViewModel</c>).</summary>
    public required DownloadIntent Download { get; init; }

    /// <summary>Shown in the Import Manager and saved to the ImportIntents table.</summary>
    public required ImportIntent Import { get; init; }

    internal DateTime StartedUtc { get; } = DateTime.UtcNow;
    internal bool SeenManifest { get; set; }
}

/// <summary>
/// Follows installs the Steam client does for the app. Steam downloads never pass through the app: Install hands
/// <c>steam://install/&lt;appid&gt;</c> to Steam, and this watches the <c>appmanifest_&lt;appid&gt;.acf</c> file Steam
/// keeps for each game, which carries the download progress and, once done, the install folder.
/// </summary>
/// <remarks>
/// Polls every <see cref="PollInterval"/> while anything is tracked (Steam only rewrites a manifest every few
/// seconds anyway, and polling also picks up library folders added mid-download). Events are raised on the UI
/// thread. Installs still running when the app closes stay in the database as <see cref="ImportStatus.Downloading"/>
/// and are picked up again through <see cref="Resume"/>.
/// </remarks>
public sealed class SteamInstallWatcher
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);

    /// <summary>How long to wait for Steam to create the manifest (the user may cancel Steam's install dialog).</summary>
    private static readonly TimeSpan StartTimeout = TimeSpan.FromMinutes(15);

    private static readonly Regex AppIdInUrl = new(@"store\.steampowered\.com/app/(\d+)", RegexOptions.IgnoreCase);

    private readonly ImportRepo _importRepo;
    private readonly ILogger<SteamInstallWatcher> _logger;
    private readonly Dictionary<int, SteamInstall> _byAppId = new();
    private readonly DispatcherTimer _timer;

    /// <summary>A new install is being followed (also raised for installs resumed after a restart).</summary>
    public event EventHandler<SteamInstall>? InstallStarted;

    /// <summary>Steam finished: <see cref="SteamInstall.Import"/> now has its GameFolder and is ready to import.</summary>
    public event EventHandler<SteamInstall>? InstallCompleted;

    /// <summary>The install was cancelled in Steam, never started, or tracking was stopped. Reason is in Download.ErrorMessage.</summary>
    public event EventHandler<SteamInstall>? InstallFailed;

    public SteamInstallWatcher(ImportRepo importRepo, ILogger<SteamInstallWatcher> logger)
    {
        _importRepo = importRepo;
        _logger = logger;
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = PollInterval };
        _timer.Tick += (_, _) => Poll();
    }

    public bool IsSteamInstalled => SteamLibrary.FindSteamPath() != null;

    public static string StoreUrlFor(int appId) => $"https://store.steampowered.com/app/{appId}/";

    /// <summary>The Steam app id behind an import created by this watcher, or null for other imports.</summary>
    public static int? AppIdFrom(ImportIntent intent)
    {
        var match = AppIdInUrl.Match(intent.SourceUrl ?? "");
        return match.Success ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : null;
    }

    /// <summary>
    /// Asks Steam to install the game and starts following it. Returns false when the Steam client isn't
    /// installed or couldn't be launched. Clicking Install again for a game already being followed just
    /// brings Steam forward.
    /// </summary>
    public bool BeginInstall(int appId, string title)
    {
        if (!IsSteamInstalled) return false;

        if (!_byAppId.ContainsKey(appId))
        {
            var import = new ImportIntent
            {
                IntentId = Guid.NewGuid(),
                AvnId = Guid.NewGuid(),
                SourceUrl = StoreUrlFor(appId),
                FileName = title,
                FileType = FileTypes.Directory,
                Status = ImportStatus.Downloading,
                CreatedAtUtc = DateTime.UtcNow,
                UpdatedAtUtc = DateTime.UtcNow,
                DownloadedFilePath = null
            };
            _importRepo.AddImportIntent(import);
            Track(import, appId, title);
        }

        try
        {
            Process.Start(new ProcessStartInfo($"steam://install/{appId}") { UseShellExecute = true });
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Couldn't launch steam://install/{AppId}", appId);
            if (_byAppId.TryGetValue(appId, out var install))
                Fail(install, "Couldn't launch the Steam client.");
            return false;
        }
    }

    /// <summary>Follows a Steam install saved as Downloading before the app last closed.</summary>
    public void Resume(ImportIntent import)
    {
        if (import.Status != ImportStatus.Downloading || AppIdFrom(import) is not { } appId) return;
        if (_byAppId.ContainsKey(appId)) return;
        Track(import, appId, import.FileName ?? $"Steam app {appId}");
    }

    /// <summary>Restarts a failed Steam install: asks Steam again and follows the same Import Manager row.</summary>
    public bool Retry(ImportIntent import)
    {
        if (AppIdFrom(import) is not { } appId || !IsSteamInstalled) return false;

        import.Status = ImportStatus.Downloading;
        import.FailureReason = "";
        import.ExtractProgressValue = 0;
        _ = _importRepo.UpdateImportIntent(import);
        Resume(import);

        try
        {
            Process.Start(new ProcessStartInfo($"steam://install/{appId}") { UseShellExecute = true });
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Couldn't launch steam://install/{AppId}", appId);
            if (_byAppId.TryGetValue(appId, out var install))
                Fail(install, "Couldn't launch the Steam client.");
            return false;
        }
    }

    /// <summary>Stops following an install (the user removed or cancelled it in the app). Steam keeps installing.</summary>
    public void StopTracking(Guid intentId, bool markFailed)
    {
        var install = _byAppId.Values.FirstOrDefault(i => i.Import.IntentId == intentId);
        if (install == null) return;

        if (markFailed)
            Fail(install, "Stopped tracking. Steam may still be installing it; add the visual novel's folder from the Import Manager when it's done.");
        else
            Untrack(install);
    }

    private void Track(ImportIntent import, int appId, string title)
    {
        var install = new SteamInstall
        {
            AppId = appId,
            Title = title,
            Import = import,
            Download = new DownloadIntent
            {
                IntentId = import.IntentId,
                FileName = title,
                SourceUrl = StoreUrlFor(appId),
                FileType = FileTypes.Directory,
                IsExternal = true,
                DownloadStatus = DownloadStatus.DownloadActive
            }
        };

        // Registered so the Import Manager's database read doesn't load a second copy of this row.
        _importRepo.ByIntentId[import.IntentId] = import;
        _byAppId[appId] = install;
        InstallStarted?.Invoke(this, install);

        // First check on the next tick rather than now, so the new row's INSERT (fire-and-forget in
        // ImportRepo.AddImportIntent) lands before an already-installed game's completion UPDATE.
        if (!_timer.IsEnabled) _timer.Start();
    }

    private void Poll()
    {
        if (_byAppId.Count == 0)
        {
            _timer.Stop();
            return;
        }

        var steamPath = SteamLibrary.FindSteamPath();
        if (steamPath == null) return;
        var libraries = SteamLibrary.GetLibraryFolders(steamPath);

        foreach (var install in _byAppId.Values.ToList())
        {
            try
            {
                Update(install, SteamLibrary.FindManifest(libraries, install.AppId));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Polling Steam manifest for {AppId} failed", install.AppId);
            }
        }
    }

    private void Update(SteamInstall install, SteamAppManifest? manifest)
    {
        if (manifest == null)
        {
            if (install.SeenManifest)
                Fail(install, "The install was cancelled or uninstalled in Steam.");
            else if (DateTime.UtcNow - install.StartedUtc > StartTimeout)
                Fail(install, "Steam didn't start the install. Click Install again to retry.");
            return;
        }

        install.SeenManifest = true;

        if (manifest.IsFullyInstalled)
        {
            Complete(install, manifest);
            return;
        }

        // Queued / preallocating: no byte counts yet, so the bar stays indeterminate.
        var download = install.Download;
        download.TotalBytesToReceive = manifest.BytesToDownload;
        download.BytesReceived = manifest.BytesDownloaded;
        download.FileSize = DownloadIntent.ToMiBString(manifest.BytesToDownload);
        download.ErrorMessage = manifest.IsPaused ? "Paused in Steam" : "";

        var import = install.Import;
        import.TotalBytes = manifest.BytesToDownload;
        import.TotalBytesReceived = manifest.BytesDownloaded;
        import.ExtractProgressValue = manifest.BytesToDownload > 0
            ? 100d * manifest.BytesDownloaded / manifest.BytesToDownload
            : 0;
    }

    private void Complete(SteamInstall install, SteamAppManifest manifest)
    {
        Untrack(install);

        var size = manifest.SizeOnDisk > 0 ? manifest.SizeOnDisk : FolderSize(manifest.InstallFolder);
        var download = install.Download;
        download.TotalBytesToReceive = size;
        download.BytesReceived = size;
        download.FileSize = DownloadIntent.ToMiBString(size);
        download.ErrorMessage = "";
        download.DownloadStatus = DownloadStatus.DownloadCompleted;
        download.CompletedAt = DateTime.UtcNow;

        var import = install.Import;
        import.GameFolder = manifest.InstallFolder;
        import.TotalBytes = size;
        import.TotalBytesReceived = size;
        import.ExtractProgressValue = 0; // the bar now tracks the import itself
        import.Status = ImportStatus.PendingImport;
        _ = _importRepo.UpdateImportIntent(import);

        InstallCompleted?.Invoke(this, install);
    }

    private void Fail(SteamInstall install, string reason)
    {
        Untrack(install);

        install.Download.DownloadStatus = DownloadStatus.Failed;
        install.Download.ErrorMessage = reason;
        install.Download.CompletedAt = DateTime.UtcNow;

        install.Import.Status = ImportStatus.Failed;
        install.Import.FailureReason = reason;
        _ = _importRepo.UpdateImportIntent(install.Import);

        InstallFailed?.Invoke(this, install);
    }

    private void Untrack(SteamInstall install)
    {
        _byAppId.Remove(install.AppId);
        if (_byAppId.Count == 0) _timer.Stop();
    }

    private static long FolderSize(string folder)
    {
        try
        {
            return Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);
        }
        catch
        {
            return 0;
        }
    }
}
