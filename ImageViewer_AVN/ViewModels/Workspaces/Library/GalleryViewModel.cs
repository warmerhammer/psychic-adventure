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
using ImageViewer_AVN.Services.Library;
using Microsoft.Extensions.Logging;

namespace ImageViewer_AVN.ViewModels.Workspaces.Library;

/// <summary>One screenshot on the gallery page: a thumbnail for the grid and the full-size image for the preview.</summary>
public sealed record GalleryShot(string Thumbnail, string Url);

/// <summary>Makes gallery pages for library entries (the Library's "Open", a browser tab or a new window).</summary>
public sealed class GalleryFactory(
    LibraryService library,
    CatalogRepo catalog,
    VndbApiClient vndb,
    IVnLauncher launcher,
    ILogger<GalleryViewModel> logger)
{
    /// <summary>A gallery for the entry, already loading; null when the entry is no longer in the library.</summary>
    public GalleryViewModel? Create(Guid entryId)
    {
        if (library.FindEntry(entryId) is not { } entry) return null;
        var gallery = new GalleryViewModel(entry, catalog, vndb, launcher, logger);
        _ = gallery.LoadAsync();
        return gallery;
    }
}

/// <summary>
/// The gallery page of one visual novel in the library: cover, title, developer and engine, version / release / score
/// pills, tags, sources, the actions (Play, Show in Explorer, store page) and a grid of screenshots. Details come from
/// the local catalog mirror (matched by the entry's VNDB, F95zone or Steam id); screenshots from VNDB.
/// </summary>
public sealed class GalleryViewModel : WorkspaceViewModel
{
    private const int MaxTags = 24;

    private readonly CatalogRepo _catalog;
    private readonly VndbApiClient _vndb;
    private readonly IVnLauncher _launcher;
    private readonly ILogger _logger;

    private bool _isLoading = true;
    private string? _coverUrl;
    private string _developerString = "";
    private string _versionString = "";
    private string _releasedString = "";
    private string _scoreString = "";
    private string _tagString = "";
    private string _sourcesString = "";
    private string _description = "";
    private string? _storeUrl;
    private string _screenshotsStatus = "";
    private string? _statusMessage;
    private GalleryShot? _previewShot;

    public GalleryViewModel(LibraryEntry entry, CatalogRepo catalog, VndbApiClient vndb, IVnLauncher launcher,
        ILogger logger)
    {
        Entry = entry;
        _catalog = catalog;
        _vndb = vndb;
        _launcher = launcher;
        _logger = logger;
        DisplayName = entry.Title;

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
        private set => Set(ref _coverUrl, value);
    }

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

    public string TagString
    {
        get => _tagString;
        private set => Set(ref _tagString, value);
    }

    public string SourcesString
    {
        get => _sourcesString;
        private set => Set(ref _sourcesString, value);
    }

    public string Description
    {
        get => _description;
        private set => Set(ref _description, value);
    }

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
        IsLoading = false;

        var vndbId = item?.VndbId ?? ids?.Vndb;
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

    private void Apply(VnStoreItem item)
    {
        CoverUrl = string.IsNullOrEmpty(item.Thumbnail) ? null : item.Thumbnail;
        DeveloperString = item.Developer;
        VersionString = item.Version;
        ReleasedString = item.DateText.Length > 0 ? $"{item.DateLabel} {item.DateText}" : "";
        ScoreString = string.IsNullOrEmpty(item.ScoreText) ? "" : $"{item.ScoreText} / 10";
        TagString = string.Join(", ", item.Tags.Take(MaxTags));
        SourcesString = string.Join(" · ", item.Sources.Select(s => s.Name));
        Description = item.Description;
        if (!string.IsNullOrEmpty(item.StoreUrl)) StoreUrl = item.StoreUrl;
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
