using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using ImageViewer_AVN.DataModels;
using ImageViewer_AVN.DataModels.Browser.Store;
using ImageViewer_AVN.DataModels.Library;
using ImageViewer_AVN.Interfaces.Library;
using ImageViewer_AVN.Repos;
using ImageViewer_AVN.Repos.LocalDB;
using ImageViewer_AVN.Services.GameProcess;
using ImageViewer_AVN.Services.Library;
using PlaytimeText_ = ImageViewer_AVN.DataModels.Library.PlaytimeText;
using Microsoft.Extensions.Logging;

namespace ImageViewer_AVN.ViewModels.Workspaces.Library;

/// <summary>One screenshot on the gallery page: a thumbnail for the grid and the full-size image for the preview.</summary>
public sealed record GalleryShot(string Thumbnail, string Url);

/// <summary>One saved scene on the gallery page (a save the player made in the game, captured by the app).</summary>
public sealed record GalleryScene(FavoriteScene Scene, string? Thumbnail, string Caption, string SavedText);

/// <summary>
/// Services a gallery page uses for play time, saved scenes and launching them, and the library to save a confirmed
/// catalog match in (optional in tests).
/// </summary>
public sealed record GallerySessionServices(
    VnTableRepo? AvnRepo = null,
    ISavedSceneRepo? SavedScenes = null,
    VnProcessService? Sessions = null,
    LibraryAvnSync? AvnSync = null,
    LibraryService? Library = null);

/// <summary>Makes gallery pages for library entries (the Library's "Open", a browser tab or a new window).</summary>
public sealed class GalleryFactory(
    LibraryService library,
    CatalogRepo catalog,
    VndbApiClient vndb,
    IVnLauncher launcher,
    ILogger<GalleryViewModel> logger,
    VnTableRepo? avnRepo = null,
    ISavedSceneRepo? savedScenes = null,
    VnProcessService? sessions = null,
    LibraryAvnSync? avnSync = null)
{
    /// <summary>A gallery for the entry, already loading; null when the entry is no longer in the library.</summary>
    public GalleryViewModel? Create(Guid entryId)
    {
        if (library.FindEntry(entryId) is not { } entry) return null;
        var gallery = new GalleryViewModel(entry, catalog, vndb, launcher, logger,
            new GallerySessionServices(avnRepo, savedScenes, sessions, avnSync, library));
        _ = gallery.LoadAsync();
        return gallery;
    }
}

/// <summary>
/// The gallery page of one visual novel in the library. Top to bottom:
/// <list type="bullet">
/// <item>Header: the cover at its own size, title, developer and engine, pills (play time, version, release, score),
/// the actions (Play, Show in Explorer, store page, AI), every tag, the description and the VNDB screenshots.</item>
/// <item>Saved scenes: saves the player made in the game (Ren'Py, captured when started from the app).</item>
/// <item>Recommended: popular titles from the catalog that share this one's strongest tags.</item>
/// </list>
/// Details come from the local catalog mirror (matched by the entry's VNDB, F95zone or Steam id); play time from the
/// entry's AVN row; screenshots from VNDB. A local visual novel with no ids yet (nothing records where a download came
/// from) shows likely catalog matches instead: the user confirms one, and its ids are saved in the sidecar.
/// </summary>
public sealed class GalleryViewModel : WorkspaceViewModel
{
    private const int RecommendedCount = 12;

    private readonly CatalogRepo _catalog;
    private readonly VndbApiClient _vndb;
    private readonly IVnLauncher _launcher;
    private readonly ILogger _logger;
    private readonly GallerySessionServices _services;
    private string _playtimeText = "";
    private string? _lastPlayedText;
    private string _savedScenesStatus = "";
    private string _recommendedStatus = "";

    private bool _isLoading = true;
    private string? _coverUrl;
    private string _developerString = "";
    private string _versionString = "";
    private string _releasedString = "";
    private string _scoreString = "";
    private string _sourcesString = "";
    private string _description = "";
    private string? _storeUrl;
    private string _screenshotsStatus = "";
    private string? _statusMessage;
    private GalleryShot? _previewShot;
    private bool _needsMatch;
    private string _matchSearchText = "";
    private string _matchStatus = "";
    private bool _isSavingMatch;

    public GalleryViewModel(LibraryEntry entry, CatalogRepo catalog, VndbApiClient vndb, IVnLauncher launcher,
        ILogger logger, GallerySessionServices? services = null)
    {
        Entry = entry;
        _catalog = catalog;
        _vndb = vndb;
        _launcher = launcher;
        _logger = logger;
        _services = services ?? new GallerySessionServices();
        DisplayName = entry.Title;

        // Refresh play time and saved scenes when a session ends. Weak: the service outlives this page.
        if (_services.Sessions is { } sessions)
            System.Windows.WeakEventManager<VnProcessService, EventArgs>.AddHandler(sessions,
                nameof(VnProcessService.VnExited), OnVnExited);

        AiCommand = new RelayCommand(() => { }); // placeholder: AI features aren't built yet
        LoadSceneCommand = new AsyncRelayCommand<GalleryScene?>(LoadSceneAsync);
        ViewSceneCommand = new RelayCommand<GalleryScene?>(scene =>
        {
            if (scene?.Thumbnail != null) PreviewShot = new GalleryShot(scene.Thumbnail, scene.Thumbnail);
        });
        OpenRecommendedCommand = new RelayCommand<VnStoreItem?>(item =>
        {
            if (!string.IsNullOrEmpty(item?.StoreUrl))
                RequestOpen(OpenRequest.ForUrl(item.StoreUrl, OpenTarget.NewTabForeground));
        });

        SearchMatchesCommand = new AsyncRelayCommand(SearchMatchesAsync);
        ConfirmMatchCommand = new AsyncRelayCommand<VnStoreItem?>(ConfirmMatchAsync, _ => !_isSavingMatch);

        PlayCommand = new AsyncRelayCommand(PlayAsync);
        ShowInExplorerCommand = new RelayCommand(() => LibraryShellViewModel.ShowInExplorer(Entry.Path),
            () => IsLocal);
        OpenStorePageCommand = new RelayCommand(OpenStorePage, () => StoreUrl != null);
        BackToLibraryCommand = new RelayCommand(() => RequestOpen(OpenRequest.ForEntry(Entry.Id, OpenTarget.Library)));
        ViewPageCommand = new RelayCommand<GalleryShot?>(shot => PreviewShot = shot);
        ClosePreviewCommand = new RelayCommand(() => PreviewShot = null);
    }

    public LibraryEntry Entry { get; }

    /// <summary>A local visual novel (Steam links have no folder to show).</summary>
    public bool IsLocal => Entry.Kind == LibraryEntryKind.LocalVn;

    public bool IsLoading
    {
        get => _isLoading;
        private set => Set(ref _isLoading, value);
    }

    public string TitleString => Entry.Title;

    public string? CoverUrl
    {
        get => _coverUrl;
        private set
        {
            if (Set(ref _coverUrl, value)) OnPropertyChanged(nameof(HasCover));
        }
    }

    public bool HasCover => !string.IsNullOrEmpty(CoverUrl);

    public string DeveloperString
    {
        get => _developerString;
        private set
        {
            if (Set(ref _developerString, value)) OnPropertyChanged(nameof(HasDeveloperAndEngine));
        }
    }

    public string EngineString =>
        Entry.Sidecar?.Engine is { Length: > 0 } engine && engine != "Unknown" ? VnDetector.DisplayName(engine) : "";

    public bool HasDeveloperAndEngine => DeveloperString.Length > 0 && EngineString.Length > 0;

    public string KindString => IsLocal ? "In your library" : "Steam link";

    public string VersionString
    {
        get => _versionString;
        private set => Set(ref _versionString, value);
    }

    public string ReleasedString
    {
        get => _releasedString;
        private set => Set(ref _releasedString, value);
    }

    public string ScoreString
    {
        get => _scoreString;
        private set => Set(ref _scoreString, value);
    }

    /// <summary>Every tag of the title from VNDB, Steam and F95zone (see <see cref="CatalogRepo.GetAllTagsAsync"/>).</summary>
    public ObservableCollection<string> Tags { get; } = [];

    /// <summary>Total play time from the AVN table; Steam links show that Steam keeps it.</summary>
    public string PlaytimeText
    {
        get => _playtimeText;
        private set => Set(ref _playtimeText, value);
    }

    /// <summary>"Last played today"; null when never played.</summary>
    public string? LastPlayedText
    {
        get => _lastPlayedText;
        private set => Set(ref _lastPlayedText, value);
    }

    public ObservableCollection<GalleryScene> SavedScenes { get; } = [];

    /// <summary>Shown in place of the saved scenes while there are none.</summary>
    public string SavedScenesStatus
    {
        get => _savedScenesStatus;
        private set => Set(ref _savedScenesStatus, value);
    }

    public ObservableCollection<VnStoreItem> Recommended { get; } = [];

    /// <summary>Shown in place of the recommendations while there are none.</summary>
    public string RecommendedStatus
    {
        get => _recommendedStatus;
        private set => Set(ref _recommendedStatus, value);
    }

    public string SourcesString
    {
        get => _sourcesString;
        private set => Set(ref _sourcesString, value);
    }

    public string Description
    {
        get => _description;
        private set
        {
            if (Set(ref _description, value)) OnPropertyChanged(nameof(HasDescription));
        }
    }

    public bool HasDescription => !string.IsNullOrWhiteSpace(Description);

    public bool HasTags => Tags.Count > 0;

    public string? StoreUrl
    {
        get => _storeUrl;
        private set
        {
            if (Set(ref _storeUrl, value)) ((RelayCommand)OpenStorePageCommand).NotifyCanExecuteChanged();
        }
    }

    public ObservableCollection<GalleryShot> GalleryThumbs { get; } = [];

    /// <summary>Shown in place of the screenshot grid while it is empty ("Loading…", "No screenshots…").</summary>
    public string ScreenshotsStatus
    {
        get => _screenshotsStatus;
        private set => Set(ref _screenshotsStatus, value);
    }

    /// <summary>Result of the last action (Play), shown under the buttons.</summary>
    public string? StatusMessage
    {
        get => _statusMessage;
        private set => Set(ref _statusMessage, value);
    }

    /// <summary>The screenshot shown full size over the page; null = no preview.</summary>
    public GalleryShot? PreviewShot
    {
        get => _previewShot;
        private set
        {
            if (Set(ref _previewShot, value)) OnPropertyChanged(nameof(IsPreviewOpen));
        }
    }

    public bool IsPreviewOpen => PreviewShot != null;

    public ICommand PlayCommand { get; }
    public ICommand ShowInExplorerCommand { get; }
    public ICommand OpenStorePageCommand { get; }
    public ICommand BackToLibraryCommand { get; }
    public ICommand ViewPageCommand { get; }
    public ICommand ClosePreviewCommand { get; }

    /// <summary>The AI button in the header. Does nothing yet.</summary>
    public ICommand AiCommand { get; }

    // ---------------------------------------------------------------- which catalog title this is

    /// <summary>
    /// A local visual novel with no source ids, so nothing to look up its cover, details and screenshots by: the page
    /// shows <see cref="MatchCandidates"/> for the user to confirm.
    /// </summary>
    public bool NeedsMatch
    {
        get => _needsMatch;
        private set => Set(ref _needsMatch, value);
    }

    /// <summary>Catalog titles this may be: likely ones from its name, or the results of a search.</summary>
    public ObservableCollection<VnStoreItem> MatchCandidates { get; } = [];

    public string MatchSearchText
    {
        get => _matchSearchText;
        set => Set(ref _matchSearchText, value);
    }

    /// <summary>"Searching…", "No matches", or why saving failed. Empty when there's nothing to say.</summary>
    public string MatchStatus
    {
        get => _matchStatus;
        private set => Set(ref _matchStatus, value);
    }

    /// <summary>Searches the catalog for <see cref="MatchSearchText"/>.</summary>
    public IAsyncRelayCommand SearchMatchesCommand { get; }

    /// <summary>"This is it" on a candidate: saves its ids in the sidecar and shows its details.</summary>
    public IAsyncRelayCommand<VnStoreItem?> ConfirmMatchCommand { get; }

    public ICommand LoadSceneCommand { get; }
    public ICommand ViewSceneCommand { get; }
    public ICommand OpenRecommendedCommand { get; }

    internal async Task LoadAsync()
    {
        var ids = Entry.Sidecar?.SourceIds;
        var catalogIds = new CatalogIds(ids?.Vndb, ids?.F95, ids?.Steam ?? Entry.SteamAppId);
        StoreUrl = FallbackStoreUrl(catalogIds, ids?.Itch);
        ScreenshotsStatus = "Loading screenshots…";

        VnStoreItem? item = null;
        try
        {
            item = await _catalog.FindAsync(catalogIds);
        }
        catch (Exception e)
        {
            _logger.LogWarning(e, "Gallery: catalog lookup failed for {Title}", Entry.Title);
        }

        if (item != null) Apply(item);
        NeedsMatch = item == null && catalogIds.IsEmpty && IsLocal && _services.Library != null;
        IsLoading = false;

        if (NeedsMatch)
        {
            MatchSearchText = Entry.Title;
            ScreenshotsStatus = "";
            RecommendedStatus = "Pick which visual novel this is (above) to see titles like it.";
            await Task.WhenAll(LoadPlayStatsAsync(), LoadSavedScenesAsync(), FindLikelyMatchesAsync());
            return;
        }

        var vndbId = item?.VndbId ?? ids?.Vndb;
        await Task.WhenAll(
            LoadPlayStatsAsync(),
            LoadSavedScenesAsync(),
            LoadTagsAndRecommendedAsync(item, vndbId, catalogIds),
            LoadScreenshotsAsync(vndbId));
    }

    private async Task LoadScreenshotsAsync(string? vndbId)
    {
        if (string.IsNullOrWhiteSpace(vndbId))
        {
            ScreenshotsStatus = "No screenshots: this title has no VNDB entry.";
            return;
        }

        try
        {
            var shots = await _vndb.GetScreenshotsAsync(vndbId.Trim().ToLowerInvariant(), CancellationToken.None);
            foreach (var shot in shots.Where(s => !string.IsNullOrEmpty(s.Url)))
                GalleryThumbs.Add(new GalleryShot(shot.Thumbnail ?? shot.Url!, shot.Url!));
            ScreenshotsStatus = GalleryThumbs.Count == 0 ? "VNDB has no screenshots of this title." : "";
        }
        catch (Exception e)
        {
            _logger.LogWarning(e, "Gallery: VNDB screenshots failed for {VnId}", vndbId);
            ScreenshotsStatus = $"Couldn't load screenshots from VNDB: {e.Message}";
        }
    }

    /// <summary>Candidates from the entry's title (its folder name), best first.</summary>
    private async Task FindLikelyMatchesAsync()
    {
        MatchStatus = "Looking for it in the catalog…";
        try
        {
            ShowCandidates(await _catalog.FindTitleMatchesAsync(Entry.Title),
                "No likely matches in the catalog. Search for its title:");
        }
        catch (Exception e)
        {
            _logger.LogWarning(e, "Gallery: finding catalog matches for {Title} failed", Entry.Title);
            MatchStatus = $"Couldn't search the catalog: {e.Message}";
        }
    }

    private async Task SearchMatchesAsync()
    {
        var text = MatchSearchText.Trim();
        if (text.Length == 0) return;
        MatchStatus = "Searching…";
        try
        {
            var byName = await _catalog.FindTitleMatchesAsync(text);
            var page = await _catalog.SearchAsync(new CatalogQuery(text, [], [], "best", 0, 8));
            ShowCandidates(byName.Concat(page.Items)
                .DistinctBy(c => (c.VndbId, c.F95ThreadId, c.SteamAppId)).Take(8).ToList(),
                $"Nothing in the catalog matches \u201c{text}\u201d.");
        }
        catch (Exception e)
        {
            _logger.LogWarning(e, "Gallery: catalog search for {Text} failed", text);
            MatchStatus = $"Couldn't search the catalog: {e.Message}";
        }
    }

    private void ShowCandidates(IReadOnlyList<VnStoreItem> candidates, string noneText)
    {
        MatchCandidates.Clear();
        foreach (var c in candidates) MatchCandidates.Add(c);
        MatchStatus = candidates.Count == 0 ? noneText : "";
    }

    private async Task ConfirmMatchAsync(VnStoreItem? item)
    {
        if (item == null || _services.Library is not { } library) return;
        _isSavingMatch = true;
        ConfirmMatchCommand.NotifyCanExecuteChanged();
        try
        {
            await library.SetSourceIdsAsync(Entry.Id, item.VndbId, item.F95ThreadId, item.SteamAppId);
        }
        catch (Exception e)
        {
            _logger.LogWarning(e, "Gallery: saving the catalog match of {Title} failed", Entry.Title);
            MatchStatus = $"Couldn't save it: {e.Message}";
            return;
        }
        finally
        {
            _isSavingMatch = false;
            ConfirmMatchCommand.NotifyCanExecuteChanged();
        }

        // Saved in the sidecar: show the title's details as if they'd been there from the start.
        NeedsMatch = false;
        MatchCandidates.Clear();
        MatchStatus = "";
        Apply(item);
        var ids = new CatalogIds(item.VndbId, item.F95ThreadId, item.SteamAppId);
        GalleryThumbs.Clear();
        await Task.WhenAll(
            LoadTagsAndRecommendedAsync(item, item.VndbId, ids),
            LoadScreenshotsAsync(item.VndbId));
    }

    private void Apply(VnStoreItem item)
    {
        CoverUrl = string.IsNullOrEmpty(item.Thumbnail) ? null : item.Thumbnail;
        DeveloperString = item.Developer;
        VersionString = item.Version;
        ReleasedString = item.DateText.Length > 0 ? $"{item.DateLabel} {item.DateText}" : "";
        ScoreString = string.IsNullOrEmpty(item.ScoreText) ? "" : $"{item.ScoreText} / 10";
        SourcesString = string.Join(" · ", item.Sources.Select(s => s.Name));
        Description = item.Description;
        if (!string.IsNullOrEmpty(item.StoreUrl)) StoreUrl = item.StoreUrl;
    }

    // ---------------------------------------------------------------- play time (AVN table)

    private async Task LoadPlayStatsAsync()
    {
        if (!IsLocal)
        {
            PlaytimeText = "Tracked in Steam";
            return;
        }

        try
        {
            var stats = _services.AvnRepo == null ? null : await _services.AvnRepo.GetPlayStatsAsync(Entry.Id);
            PlaytimeText = PlaytimeText_.Format(stats?.Playtime);
            LastPlayedText = PlaytimeText_.FormatLastPlayed(stats?.LastPlayedUtc) is { } last
                ? $"Last played {last.ToLowerInvariant()}"
                : null;
        }
        catch (Exception e)
        {
            _logger.LogWarning(e, "Gallery: reading the play time of {Title} failed", Entry.Title);
            PlaytimeText = PlaytimeText_.Format(null);
        }
    }

    private void OnVnExited(object? sender, EventArgs e)
    {
        // Raised on a thread-pool thread while the session's play time is being saved.
        System.Windows.Application.Current?.Dispatcher.BeginInvoke(async () =>
        {
            await Task.Delay(500); // let the UPDATE and the last scene copy land
            await LoadPlayStatsAsync();
            await LoadSavedScenesAsync();
        });
    }

    // ---------------------------------------------------------------- saved scenes

    private async Task LoadSavedScenesAsync()
    {
        if (_services.SavedScenes == null || !IsLocal)
        {
            SavedScenes.Clear();
            SavedScenesStatus = IsLocal ? "" : "Saved scenes work with local visual novels.";
            return;
        }

        try
        {
            var scenes = await _services.SavedScenes.GetForGameAsync(Entry.Id);
            SavedScenes.Clear();
            foreach (var scene in scenes.OrderByDescending(s => s.SavedAtUtc))
            {
                var thumb = !string.IsNullOrEmpty(scene.ThumbnailPath) && System.IO.File.Exists(scene.ThumbnailPath)
                    ? scene.ThumbnailPath
                    : null;
                var caption = !string.IsNullOrWhiteSpace(scene.Title) ? scene.Title!
                    : !string.IsNullOrWhiteSpace(scene.Label) ? scene.Label!
                    : $"Slot {scene.Slot}";
                SavedScenes.Add(new GalleryScene(scene, thumb, caption,
                    scene.SavedAtUtc.ToLocalTime().ToString("MMM d, yyyy  h:mm tt")));
            }

            SavedScenesStatus = SavedScenes.Count == 0
                ? "No saved scenes yet. Press Play and save in the game: Ren'Py saves are kept here."
                : "";
        }
        catch (Exception e)
        {
            _logger.LogWarning(e, "Gallery: reading the saved scenes of {Title} failed", Entry.Title);
            SavedScenesStatus = $"Couldn't read saved scenes: {e.Message}";
        }
    }

    /// <summary>Starts the visual novel if needed and jumps to the scene. Only from a click.</summary>
    private async Task LoadSceneAsync(GalleryScene? scene)
    {
        if (scene == null || _services.Sessions is not { } sessions) return;
        try
        {
            if (!sessions.IsRunning && _services.AvnSync is { } sync) await sync.EnsureAsync(Entry);
            await sessions.LoadSceneAsync(scene.Scene, VnLauncher.ResolveExecutable(Entry));
            StatusMessage = $"Loaded “{scene.Caption}”.";
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Gallery: loading scene {Slot} of {Title} failed", scene.Scene.Slot, Entry.Title);
            StatusMessage = $"Couldn't load the scene: {e.Message}";
        }
    }

    // ---------------------------------------------------------------- tags and recommendations

    private async Task LoadTagsAndRecommendedAsync(VnStoreItem? item, string? vndbId, CatalogIds ids)
    {
        RecommendedStatus = "Finding visual novels like this one…";
        try
        {
            var tags = await _catalog.GetAllTagsAsync(vndbId, ids.F95ThreadId, ids.SteamAppId);
            if (tags.Count == 0 && item != null) tags = item.Tags.Select(t => new CatalogTag(t, t)).ToList();
            Tags.Clear();
            foreach (var tag in tags) Tags.Add(tag.Name);
            OnPropertyChanged(nameof(HasTags));

            var recommended = await _catalog.GetRecommendedAsync(tags, item, RecommendedCount);
            Recommended.Clear();
            foreach (var vn in recommended) Recommended.Add(vn);
            RecommendedStatus = Recommended.Count > 0 ? ""
                : tags.Count == 0 ? "No recommendations: this title has no tags in the catalog."
                : "No similar visual novels in the catalog yet.";
        }
        catch (Exception e)
        {
            _logger.LogWarning(e, "Gallery: tags or recommendations failed for {Title}", Entry.Title);
            RecommendedStatus = $"Couldn't load recommendations: {e.Message}";
        }
    }

    /// <summary>The entry's own page when the catalog doesn't know it: VNDB, then F95zone, Steam and itch.io.</summary>
    private static string? FallbackStoreUrl(CatalogIds ids, string? itch)
    {
        if (!string.IsNullOrWhiteSpace(ids.VndbId)) return $"https://vndb.org/{ids.VndbId.Trim().ToLowerInvariant()}";
        if (ids.F95ThreadId is { } thread) return $"https://f95zone.to/threads/{thread}/";
        if (ids.SteamAppId is { } app) return $"https://store.steampowered.com/app/{app}/";
        return Uri.TryCreate(itch, UriKind.Absolute, out var uri) ? uri.ToString() : null;
    }

    private void OpenStorePage()
    {
        if (StoreUrl != null) RequestOpen(OpenRequest.ForUrl(StoreUrl, OpenTarget.NewTabForeground));
    }

    /// <summary>Only from a click on Play: never launches on its own.</summary>
    private async Task PlayAsync()
    {
        try
        {
            StatusMessage = await _launcher.LaunchAsync(Entry) ? $"Started “{Entry.Title}”." : null;
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Gallery: starting {Title} failed", Entry.Title);
            StatusMessage = $"Couldn't start “{Entry.Title}”: {e.Message}";
        }
    }

    private bool Set<T>(ref T field, T value, [CallerMemberName] string name = "")
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(name);
        return true;
    }
}
