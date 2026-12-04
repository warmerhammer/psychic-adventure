using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using ImageViewer_AVN.DataModels.Library;
using ImageViewer_AVN.Services.Library;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ImageViewer_AVN.Services.Steam;

/// <summary>One installed Steam app (Steam's own tools are left out), as the Steam section shows it.</summary>
public sealed class SteamApp(long appId) : ObservableObject
{
    private string _name = "";
    private string _installFolder = "";
    private bool _isCatalogMatch;
    private bool? _override;
    private bool _isLinked;

    public long AppId { get; } = appId;

    /// <summary>The name from Steam's manifest.</summary>
    public string Name
    {
        get => _name;
        set => SetProperty(ref _name, value);
    }

    /// <summary>&lt;library&gt;/steamapps/common/&lt;installdir&gt;. Never written to.</summary>
    public string InstallFolder
    {
        get => _installFolder;
        set => SetProperty(ref _installFolder, value);
    }

    /// <summary>The catalog lists it (Steam's "Visual Novel" tag, or a VNDB release links to it).</summary>
    public bool IsCatalogMatch
    {
        get => _isCatalogMatch;
        set
        {
            if (SetProperty(ref _isCatalogMatch, value)) OnPropertyChanged(nameof(IsVn));
        }
    }

    /// <summary>The user's choice: true "This is a visual novel", false unmarked, null none (the catalog decides).</summary>
    public bool? Override
    {
        get => _override;
        set
        {
            if (SetProperty(ref _override, value)) OnPropertyChanged(nameof(IsVn));
        }
    }

    /// <summary>A Steam link to it is in a collection.</summary>
    public bool IsLinked
    {
        get => _isLinked;
        set
        {
            if (SetProperty(ref _isLinked, value)) OnPropertyChanged(nameof(IsVn));
        }
    }

    /// <summary>Listed as a visual novel: linked into a collection, else the user's choice, else the catalog.</summary>
    public bool IsVn => IsLinked || (Override ?? IsCatalogMatch);
}

/// <summary>
/// The visual novels installed through Steam: reads Steam's library folders and app manifests (never writing to
/// them), decides which apps are visual novels (catalog match, the user's choice, or a link in a collection), and
/// watches each library's steamapps folder so installs and uninstalls show up live. See docs/ARCHITECTURE.md.
/// </summary>
/// <remarks>
/// Only installed games are in scope: owned-but-not-installed games would need the Steam Web API. With the Steam
/// library turned off, or Steam not found, <see cref="IsAvailable"/> is false and <see cref="Apps"/> is empty; Steam
/// links in collections still show (the library reads them on its own).
/// </remarks>
public sealed class SteamLibraryService : IDisposable
{
    private readonly ISteamSettings _settings;
    private readonly ISteamLibraryStore _store;
    private readonly ISteamVnCatalog _catalog;
    private readonly LibraryService _library;
    private readonly IUiDispatcher _ui;
    private readonly Func<string?> _findSteamPath;
    private readonly ILogger _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Timer _debounce;
    private readonly List<FileSystemWatcher> _watchers = [];

    private IReadOnlyDictionary<long, bool>? _overrides;
    private IReadOnlyDictionary<long, DateTimeOffset>? _seen;
    private bool _disposed;
    private bool _libraryHooked;

    public SteamLibraryService(ISteamSettings settings, ISteamLibraryStore store, ISteamVnCatalog catalog,
        LibraryService library, IUiDispatcher ui, Func<string?> findSteamPath, ILogger<SteamLibraryService>? logger = null)
    {
        _settings = settings;
        _store = store;
        _catalog = catalog;
        _library = library;
        _ui = ui;
        _findSteamPath = findSteamPath;
        _logger = (ILogger?)logger ?? NullLogger.Instance;
        _debounce = new Timer(_ => _ = RefreshQuietlyAsync(), null, Timeout.Infinite, Timeout.Infinite);
    }

    /// <summary>Quiet period after the last manifest change before reading Steam again.</summary>
    public TimeSpan DebounceDelay { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>Installed apps (tools left out), by name. Includes non-visual-novels (see <see cref="SteamApp.IsVn"/>). UI thread only.</summary>
    public ObservableCollection<SteamApp> Apps { get; } = [];

    /// <summary>The Steam library is turned on and Steam was found.</summary>
    public bool IsAvailable { get; private set; }

    /// <summary>The Steam folder in use (the override, else the registry's), or null.</summary>
    public string? SteamPath { get; private set; }

    /// <summary>Steam's folder from the registry, whatever the override says (for the settings UI).</summary>
    public string? DetectedSteamPath => _findSteamPath();

    public IReadOnlyList<string> LibraryFolders { get; private set; } = [];

    /// <summary>The catalog's Steam data from the last read (also used by the ownership service).</summary>
    public SteamCatalogSnapshot Catalog { get; private set; } = SteamCatalogSnapshot.Empty;

    /// <summary>Raised on the UI thread after <see cref="Apps"/> or <see cref="IsAvailable"/> changed.</summary>
    public event EventHandler? Changed;

    public SteamApp? Find(long appId) => Apps.FirstOrDefault(a => a.AppId == appId);

    /// <summary>Installed through Steam right now (tools aside).</summary>
    public bool IsInstalled(long appId) => IsAvailable && Find(appId) != null;

    // ================================================================ start / refresh

    private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Completes after the first read of Steam (whether or not Steam was found).</summary>
    public Task WhenStarted => _started.Task;

    /// <summary>Reads Steam and starts watching it. Call after the library's first scan.</summary>
    public async Task StartAsync()
    {
        if (!_libraryHooked)
        {
            _libraryHooked = true;
            _library.Changed += (_, _) => UpdateLinks(); // a link added or removed in a collection
        }

        try
        {
            await RefreshAsync(reloadCatalog: true);
        }
        finally
        {
            _started.TrySetResult();
        }
    }

    /// <summary>"Refresh Steam library": reads Steam's folders again (and the catalog when asked).</summary>
    public async Task RefreshAsync(bool reloadCatalog = false)
    {
        await _gate.WaitAsync();
        try
        {
            if (_disposed) return;
            await ScanAndApplyAsync(reloadCatalog);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>After the Steam settings changed: finds Steam again and rewatches.</summary>
    public Task ApplySettingsAsync() => RefreshAsync(reloadCatalog: false);

    private async Task RefreshQuietlyAsync()
    {
        try
        {
            await RefreshAsync();
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Steam library refresh failed");
        }
    }

    private async Task ScanAndApplyAsync(bool reloadCatalog)
    {
        await _settings.Ready;

        var steamPath = _settings.SteamLibraryEnabled ? ResolveSteamPath() : null;
        if (steamPath == null)
        {
            StopWatchers();
            LibraryFolders = [];
            await ApplyAsync(available: false, steamPath: null, []);
            return;
        }

        if (reloadCatalog || ReferenceEquals(Catalog, SteamCatalogSnapshot.Empty)) await LoadCatalogAsync();
        _overrides ??= await _store.LoadOverridesAsync();

        var folders = SteamFiles.GetLibraryFolders(steamPath);
        var installed = folders
            .SelectMany(SteamFiles.ReadManifests)
            .Where(m => m.IsInstalled && !SteamAppFilter.IsTool(m.AppId, m.Name))
            .GroupBy(m => (long)m.AppId)
            .Select(g => g.First())
            .ToList();

        if (!folders.SequenceEqual(LibraryFolders, StringComparer.OrdinalIgnoreCase) || _watchers.Count == 0)
            StartWatchers(steamPath, folders);
        LibraryFolders = folders;

        var firstSeen = await RecordSeenAsync(installed.Select(m => (long)m.AppId));
        await ApplyAsync(available: true, steamPath, installed);
        await AutoAddAsync(firstSeen);
    }

    private string? ResolveSteamPath()
    {
        var path = _settings.SteamPathOverride ?? _findSteamPath();
        if (string.IsNullOrWhiteSpace(path)) return null;
        try
        {
            path = Path.GetFullPath(path);
            return Directory.Exists(Path.Combine(path, "steamapps")) ? path : null;
        }
        catch (Exception e) when (e is ArgumentException or IOException or NotSupportedException)
        {
            return null;
        }
    }

    private async Task LoadCatalogAsync()
    {
        try
        {
            Catalog = await _catalog.LoadAsync();
        }
        catch (Exception e)
        {
            // Without the catalog only the user's choices and linked apps count; the next refresh tries again.
            _logger.LogWarning(e, "Couldn't read the Steam catalog");
        }
    }

    /// <summary>The catalog changed (a sync finished): which apps are visual novels may have changed.</summary>
    public async Task ReloadCatalogAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (_disposed || !IsAvailable) return;
            await LoadCatalogAsync();
            await _ui.InvokeAsync(() =>
            {
                foreach (var app in Apps) app.IsCatalogMatch = Catalog.VnAppIds.Contains(app.AppId);
                Changed?.Invoke(this, EventArgs.Empty);
            });
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Records installed apps that weren't seen before; returns them with whether they count for auto-add (seen for the
    /// first time, and not on the very first read, when everything already installed is new to the table).
    /// </summary>
    private async Task<IReadOnlyList<long>> RecordSeenAsync(IEnumerable<long> installedIds)
    {
        try
        {
            _seen ??= await _store.LoadSeenAsync();
            var isFirstRead = _seen.Count == 0;
            var fresh = installedIds.Where(id => !_seen.ContainsKey(id)).ToList();
            if (fresh.Count == 0) return [];

            var now = DateTimeOffset.UtcNow;
            await _store.MarkSeenAsync(fresh, now);
            var seen = new Dictionary<long, DateTimeOffset>(_seen);
            foreach (var id in fresh) seen[id] = now;
            _seen = seen;
            return isFirstRead ? [] : fresh;
        }
        catch (Exception e)
        {
            _logger.LogWarning(e, "Couldn't record seen Steam apps");
            return [];
        }
    }

    private Task ApplyAsync(bool available, string? steamPath, IReadOnlyList<SteamAppManifest> installed) =>
        _ui.InvokeAsync(() =>
        {
            IsAvailable = available;
            SteamPath = steamPath;

            var byId = installed.ToDictionary(m => (long)m.AppId);
            for (var i = Apps.Count - 1; i >= 0; i--)
                if (!byId.ContainsKey(Apps[i].AppId)) Apps.RemoveAt(i);

            var linked = LinkedAppIds();
            foreach (var manifest in installed)
            {
                var app = Find(manifest.AppId);
                if (app == null)
                {
                    app = new SteamApp(manifest.AppId);
                    Apps.Add(app);
                }

                app.Name = string.IsNullOrWhiteSpace(manifest.Name) ? $"Steam app {manifest.AppId}" : manifest.Name.Trim();
                app.InstallFolder = manifest.InstallFolder;
                app.IsCatalogMatch = Catalog.VnAppIds.Contains(manifest.AppId);
                app.Override = _overrides != null && _overrides.TryGetValue(manifest.AppId, out var o) ? o : null;
                app.IsLinked = linked.Contains(manifest.AppId);
            }

            SortApps();
            Changed?.Invoke(this, EventArgs.Empty);
        });

    private void SortApps()
    {
        var sorted = Apps.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(a => a.AppId).ToList();
        for (var i = 0; i < sorted.Count; i++)
        {
            var at = Apps.IndexOf(sorted[i]);
            if (at != i) Apps.Move(at, i);
        }
    }

    private HashSet<long> LinkedAppIds() =>
        _library.Collections.SelectMany(c => c.Entries)
            .Where(e => e.Kind == LibraryEntryKind.SteamLink && e.SteamAppId != null)
            .Select(e => e.SteamAppId!.Value)
            .ToHashSet();

    /// <summary>On the UI thread after the library changed: a link added or removed changes what counts as a visual novel.</summary>
    private void UpdateLinks()
    {
        if (Apps.Count == 0) return;
        var linked = LinkedAppIds();
        var changed = false;
        foreach (var app in Apps)
        {
            var isLinked = linked.Contains(app.AppId);
            if (app.IsLinked == isLinked) continue;
            app.IsLinked = isLinked;
            changed = true;
        }

        if (changed) Changed?.Invoke(this, EventArgs.Empty);
    }

    // ================================================================ user actions

    /// <summary>"This is a visual novel" (true), "Not a visual novel" (false), or back to the catalog's answer (null).</summary>
    public async Task SetIsVnAsync(long appId, bool? isVn)
    {
        await _store.SetOverrideAsync(appId, isVn);
        await _gate.WaitAsync();
        try
        {
            var overrides = new Dictionary<long, bool>(_overrides ?? new Dictionary<long, bool>());
            if (isVn is { } value) overrides[appId] = value;
            else overrides.Remove(appId);
            _overrides = overrides;
        }
        finally
        {
            _gate.Release();
        }

        await _ui.InvokeAsync(() =>
        {
            if (Find(appId) is not { } app) return;
            app.Override = isVn;
            Changed?.Invoke(this, EventArgs.Empty);
        });
    }

    /// <summary>
    /// Puts an installed Steam app in a collection as a link file (or moves its existing link there: an app is linked
    /// in at most one collection). The link's icon is the game's program when one is found. Steam's folders are
    /// never touched.
    /// </summary>
    public Task<LibraryEntry> AddToCollectionAsync(long appId, Guid collectionId)
    {
        var app = Find(appId);
        var title = app?.Name ?? $"Steam app {appId}";
        var icon = app == null ? null : FindIcon(app.InstallFolder);
        return _library.PlaceSteamAppAsync(appId, title, collectionId, icon);
    }

    /// <summary>The game's program, for the link's icon: the detector's best guess, or null.</summary>
    public static string? FindIcon(string installFolder)
    {
        try
        {
            return VnDetector.SuggestExecutable(installFolder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private async Task AutoAddAsync(IReadOnlyList<long> firstSeen)
    {
        if (firstSeen.Count == 0 || !_settings.AutoAddNewSteamVns || _settings.AutoAddEnabledAt == null) return;

        var targets = new List<(long AppId, Guid CollectionId)>();
        await _ui.InvokeAsync(() =>
        {
            if (_library.DefaultDestination is not { } destination) return;
            foreach (var id in firstSeen)
                if (Find(id) is { IsVn: true, IsLinked: false })
                    targets.Add((id, destination.Id));
        });

        foreach (var (appId, collectionId) in targets)
        {
            try
            {
                await AddToCollectionAsync(appId, collectionId);
                _logger.LogInformation("Added newly installed Steam app {AppId} to the default collection", appId);
            }
            catch (Exception e)
            {
                _logger.LogWarning(e, "Couldn't add Steam app {AppId} to the default collection", appId);
            }
        }
    }

    // ================================================================ watching

    private void StartWatchers(string steamPath, IReadOnlyList<string> folders)
    {
        StopWatchers();
        foreach (var folder in folders)
        {
            var steamapps = Path.Combine(folder, "steamapps");
            if (!Directory.Exists(steamapps)) continue;
            try
            {
                var watcher = new FileSystemWatcher(steamapps)
                {
                    IncludeSubdirectories = false,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite
                };
                watcher.Created += OnFileEvent;
                watcher.Deleted += OnFileEvent;
                watcher.Changed += OnFileEvent;
                watcher.Renamed += OnFileEvent;
                watcher.Error += (_, e) =>
                {
                    _logger.LogWarning(e.GetException(), "Steam watcher error; reading Steam again");
                    _debounce.Change(DebounceDelay, Timeout.InfiniteTimeSpan);
                };
                watcher.EnableRaisingEvents = true;
                _watchers.Add(watcher);
            }
            catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException)
            {
                _logger.LogWarning(e, "Couldn't watch {Folder}", steamapps);
            }
        }

        _logger.LogDebug("Watching {Count} Steam library folders under {SteamPath}", _watchers.Count, steamPath);
    }

    private void StopWatchers()
    {
        foreach (var watcher in _watchers) watcher.Dispose();
        _watchers.Clear();
    }

    private void OnFileEvent(object sender, FileSystemEventArgs e)
    {
        if (!IsRelevant(e.Name) && !IsRelevant((e as RenamedEventArgs)?.OldName)) return;
        _debounce.Change(DebounceDelay, Timeout.InfiniteTimeSpan);
    }

    /// <summary>App manifests and the library folder list; Steam writes other files here too.</summary>
    public static bool IsRelevant(string? fileName)
    {
        if (string.IsNullOrEmpty(fileName)) return false;
        var name = Path.GetFileName(fileName);
        return name.Equals("libraryfolders.vdf", StringComparison.OrdinalIgnoreCase) ||
               (name.StartsWith("appmanifest_", StringComparison.OrdinalIgnoreCase) &&
                name.EndsWith(".acf", StringComparison.OrdinalIgnoreCase));
    }

    public void Dispose()
    {
        _disposed = true;
        StopWatchers();
        _debounce.Dispose();
    }
}
