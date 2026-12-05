using System.Windows;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using ImageViewer_AVN.DataModels.Browser.Catalog;
using ImageViewer_AVN.DataModels.Browser.Store;
using ImageViewer_AVN.Repos.LocalDB;
using ImageViewer_AVN.Services.Catalog;
using ImageViewer_AVN.Services.Vndb;
using ImageViewer_AVN.View;
using Microsoft.Extensions.DependencyInjection;

namespace ImageViewer_AVN.ViewModels.Workspaces.Browser;

/// <summary>
/// The home page (every new tab): one browser over every visual novel from VNDB, F95zone and Steam, from the local
/// mirrors kept by <see cref="VndbSyncService"/>, <see cref="F95SyncService"/> and <see cref="SteamSyncService"/>.
/// Site chips limit results to titles on F95zone or Steam, or with a release on itch.io, DLsite, … (from VNDB's
/// store links).
/// Rendered by VnStoreBrowser.xaml.
/// </summary>
public class HomePageViewModel : VnStoreBrowserViewModel
{
    /// <summary>Rows per database query (a multiple of the 9 cards per grid page).</summary>
    private const int PageSize = 45;

    private static readonly TimeSpan EmptyReloadThrottle = TimeSpan.FromSeconds(5);

    private readonly CatalogRepo? _catalog;
    private readonly VndbSyncService? _vndbSync;
    private readonly F95SyncService? _f95Sync;
    private readonly SteamSyncService? _steamSync;
    private readonly StoreLinkResolver? _storeLinks;
    private readonly SavedSearchRepo? _savedSearches;
    private readonly ISearchSharingService? _sharing;
    private bool _isSavePopupOpen;
    private string _saveSearchName = "";
    private string _saveStatusText = "";
    private bool _tagsLoaded;
    private DateTime _lastEmptyReloadUtc = DateTime.MinValue;

    public override string StoreTitle => "Visual Novels";
    protected override string StoreMarkKey => "CatalogMark";
    protected override string StoreAccentKey => "Ink800ColorBrush";
    protected override bool SearchesOnServer => true;
    public override bool SupportsDateRange => true;

    public override string TagHint => MatchingTagCount == 1
        ? "1 tag matches your search"
        : $"{MatchingTagCount:N0} tags match your search";

    protected override string EmptyResultsText => (HasSelectedSites, DateRangeDays) switch
    {
        (true, null) => "No visual novels on the selected sites match.",
        (true, _) => $"No visual novels on the selected sites were updated or released in the {DateRangeText.ToLowerInvariant()}.",
        (false, null) => "No visual novels found.",
        (false, _) => $"No visual novels were updated or released in the {DateRangeText.ToLowerInvariant()}."
    };

    public HomePageViewModel()
        : base(CatalogRepo.SortOptions, [])
    {
        DisplayName = "New Tab";
        SearchString = "";

        var services = App.ServiceProvider;
        _catalog = services?.GetService<CatalogRepo>();
        _vndbSync = services?.GetService<VndbSyncService>();
        _f95Sync = services?.GetService<F95SyncService>();
        _steamSync = services?.GetService<SteamSyncService>();
        _storeLinks = services?.GetService<StoreLinkResolver>();
        _savedSearches = services?.GetService<SavedSearchRepo>();
        _sharing = services?.GetService<ISearchSharingService>();

        OpenSearchesCommand = new RelayCommand(() => RequestNavigate(new SavedSearchesViewModel()));
        OpenSavePopupCommand = new RelayCommand(OpenSavePopup);
        ConfirmSaveCommand = new AsyncRelayCommand(SaveCurrentSearchAsync);

        AddSiteOptions(CatalogSites.All.Select(s => new VnTagOption(s.Id, s.Name)));

        WeakReferenceMessenger.Default.Register<HomePageViewModel, CatalogUpdatedMessage>(this,
            (vm, m) => vm.OnUi(() => vm.OnCatalogUpdated(m)));
        WeakReferenceMessenger.Default.Register<HomePageViewModel, F95AccessChangedMessage>(this,
            (vm, _) => vm.OnUi(() => vm.UpdateNoticeAsync()));

        _ = UpdateNoticeAsync();
    }

    /// <summary>A home page set to a saved / history / trending configuration (opened from the Searches page).</summary>
    /// <param name="title">Tab title, e.g. the saved search's name.</param>
    public HomePageViewModel(SearchConfig config, string? title = null) : this()
    {
        ApplyConfig(config);
        if (!string.IsNullOrWhiteSpace(title)) DisplayName = title;
    }

    // ---- Saved searches ----

    /// <summary>Shows the Searches page (trending, popular, saved, history) in this tab.</summary>
    public ICommand OpenSearchesCommand { get; }

    /// <summary>Opens the "Save search" popup, where the user titles the search (a title is required).</summary>
    public ICommand OpenSavePopupCommand { get; }

    /// <summary>Saves the current configuration under <see cref="SaveSearchName"/> and publishes it (saved searches are public).</summary>
    public ICommand ConfirmSaveCommand { get; }

    public bool IsSavePopupOpen
    {
        get => _isSavePopupOpen;
        set
        {
            if (_isSavePopupOpen == value) return;
            _isSavePopupOpen = value;
            OnPropertyChanged(nameof(IsSavePopupOpen));
        }
    }

    public string SaveSearchName
    {
        get => _saveSearchName;
        set
        {
            if (_saveSearchName == value) return;
            _saveSearchName = value;
            OnPropertyChanged(nameof(SaveSearchName));
            OnPropertyChanged(nameof(CanSaveSearch));
        }
    }

    /// <summary>The popup's Save button is enabled once a title is typed.</summary>
    public bool CanSaveSearch => !string.IsNullOrWhiteSpace(_saveSearchName);

    /// <summary>Line under the title box: saved searches are public.</summary>
    public string SaveSearchHint => _sharing?.IsAvailable == true
        ? "Saved searches are public: other users see the title and filters, never who saved them."
        : "Saved searches are public: once sharing is online, other users will see the title and filters, never who saved them.";

    /// <summary>The filters being saved, as chips (shown in the popup).</summary>
    public IReadOnlyList<string> SaveSearchChips => SearchDescriber.Chips(CurrentConfig(), SortOptions);

    /// <summary>"Saved" briefly after saving; an error message if it failed.</summary>
    public string SaveStatusText
    {
        get => _saveStatusText;
        private set
        {
            if (_saveStatusText == value) return;
            _saveStatusText = value;
            OnPropertyChanged(nameof(SaveStatusText));
        }
    }

    private void OpenSavePopup()
    {
        SaveSearchName = "";
        SaveStatusText = "";
        OnPropertyChanged(nameof(SaveSearchChips));
        IsSavePopupOpen = true;
    }

    private async Task SaveCurrentSearchAsync()
    {
        if (_savedSearches == null) return;
        var name = SaveSearchName.Trim();
        if (name.Length == 0) return; // a title is required (the Save button stays disabled until there is one)
        var config = CurrentConfig();
        try
        {
            await _savedSearches.SaveAsync(name, config);
            IsSavePopupOpen = false;
            if (_sharing != null) await _sharing.PublishAsync(name, config);
            SaveStatusText = "Saved";
            await Task.Delay(2500);
            SaveStatusText = "";
        }
        catch (Exception ex)
        {
            SaveStatusText = "Couldn't save the search.";
            await Console.Error.WriteLineAsync($"HomePageViewModel > SaveCurrentSearchAsync() :: {ex.Message}");
        }
    }

    // Each new search (first page) goes into the history; the repo merges searches made moments apart.
    private void RecordSearch(SearchConfig config)
    {
        if (_savedSearches == null || config.IsDefault) return;
        _ = Task.Run(async () =>
        {
            try
            {
                await _savedSearches.RecordSearchAsync(config);
            }
            catch (Exception ex)
            {
                await Console.Error.WriteLineAsync($"HomePageViewModel > RecordSearch() :: {ex.Message}");
            }
        });
    }

    protected override async Task<VnStorePage> QueryAsync(
        int pageIndex, IReadOnlyList<VnTagOption> tags, VnSortOption sort, CancellationToken ct)
    {
        if (_catalog == null) return new VnStorePage([], 0, false);

        if (!_tagsLoaded)
        {
            _tagsLoaded = true;
            ReplaceTagOptions(await _catalog.GetTagOptionsAsync(ct: ct));
        }

        var query = new CatalogQuery(FilterText, tags.Select(t => t.Id).ToList(), SelectedSiteIds, sort.Value,
            pageIndex, PageSize, DateRangeDays, Nsfw: SexualContentFilter,
            MinScore: MinScore, MinEngagement: MinEngagement,
            ExcludedTagNames: ExcludedTagIds);
        if (pageIndex == 0) RecordSearch(CurrentConfig());
        // Off the UI thread: the combined query sorts the whole catalog.
        return await Task.Run(() => _catalog.SearchAsync(query, ct), ct);
    }

    protected override string GetErrorMessage(Exception ex) => "Couldn't read the local catalog.";

    // The hero is the #1 result, so its badge names the sort that put it there (values from CatalogRepo.SortOptions).
    protected override (string Text, FluentIcons.Common.Icon Icon) GetFeaturedBadge(VnSortOption sort) =>
        sort.Value switch
        {
            "rating" => ("TOP RATED", FluentIcons.Common.Icon.Trophy),
            "engagement" => ("MOST ENGAGED", FluentIcons.Common.Icon.ArrowTrending),
            "date" => ("NEW", FluentIcons.Common.Icon.Sparkle),
            _ => ("TOP PICK", FluentIcons.Common.Icon.Trophy)
        };

    // Store links (itch.io, …, and Steam for VNs not matched to a Steam game) come from VNDB's release links,
    // looked up on first click.
    protected override async Task<string?> ResolveSourceUrlAsync(VnStoreItem item, SourceLink link)
    {
        if (_storeLinks == null || item.VndbId == null) return null;
        return await _storeLinks.ResolveAsync(item.VndbId, link.SiteId);
    }

    private void OnCatalogUpdated(CatalogUpdatedMessage m)
    {
        _ = UpdateNoticeAsync();

        // While the catalog is first filling, show results as soon as there are some.
        if (FilteredItems.Count == 0 && !IsLoading && DateTime.UtcNow - _lastEmptyReloadUtc > EmptyReloadThrottle)
        {
            _lastEmptyReloadUtc = DateTime.UtcNow;
            _ = ReloadAsync();
        }

        // New tags (F95zone's in particular) appear once a pass has finished.
        if (m.Completed && _catalog != null)
            _ = RefreshTagOptionsAsync();
    }

    private async Task RefreshTagOptionsAsync()
    {
        try
        {
            ReplaceTagOptions(await _catalog!.GetTagOptionsAsync());
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync($"HomePageViewModel > RefreshTagOptionsAsync() :: {ex.Message}");
        }
    }

    private async Task UpdateNoticeAsync()
    {
        if (_catalog == null) return;
        try
        {
            if (_f95Sync is { NeedsVerification: true })
            {
                NoticeText = "F95zone needs you to finish its security check (or log in) before its visual novels can be added.";
                NoticeActionText = "Connect F95zone";
                NoticeActionCommand ??= new AsyncRelayCommand(ConnectF95Async);
                return;
            }

            NoticeActionText = "";
            var vndbDone = _vndbSync == null || await _vndbSync.HasCompletedFirstSyncAsync();
            var f95Done = _f95Sync == null || await _f95Sync.HasCompletedFirstSyncAsync();
            var steamDone = _steamSync == null || await _steamSync.HasCompletedFirstSyncAsync();
            if (vndbDone && f95Done && steamDone)
            {
                // Store links are looked up after the VNDB sync; until then cards and site chips only know F95zone.
                var stores = _vndbSync == null ? default : await _vndbSync.GetStorePassStatusAsync();
                NoticeText = stores.Pending
                    ? $"Looking up which stores carry each visual novel ({stores.Done} of {stores.Total} stores done). " +
                      "Store names on cards and the site filters fill in as it goes."
                    : "";
                return;
            }

            var (vndb, f95, steam) = await _catalog.CountSourcesAsync();
            NoticeText = $"Building the catalog in the background: {vndb:N0} VNDB entries, {f95:N0} F95zone " +
                         $"visual novels and {steam:N0} Steam visual novels so far. The first sync can take a while; results fill " +
                         "in as it goes.";
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync($"HomePageViewModel > UpdateNoticeAsync() :: {ex.Message}");
        }
    }

    private async Task ConnectF95Async()
    {
        if (_f95Sync == null) return;
        NoticeText = "Connecting to F95zone… finish the check in the window that opens.";
        NoticeActionText = "";
        await _f95Sync.RunIfDueAsync(interactive: true);
        await UpdateNoticeAsync();
        await ReloadAsync();
    }

    private void OnUi(Action action)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher == null || dispatcher.HasShutdownStarted) return;
        dispatcher.InvokeAsync(action);
    }
}
