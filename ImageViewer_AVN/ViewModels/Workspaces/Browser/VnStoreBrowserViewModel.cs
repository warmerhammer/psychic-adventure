using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using ImageViewer_AVN.DataModels;
using ImageViewer_AVN.Services.Catalog;
using ImageViewer_AVN.DataModels.Browser.Store;
using ImageViewer_AVN.Data.Enums;
using ImageViewer_AVN.Services.ScrapingEngine;
using ImageViewer_AVN.View;
using Microsoft.Extensions.DependencyInjection;
using RelayCommand = ImageViewer_AVN.Commands.RelayCommand;

namespace ImageViewer_AVN.ViewModels.Workspaces.Browser;

/// <summary>
/// Grid/list browser for visual novels (used by the home page catalog, <see cref="HomePageViewModel"/>).
/// Subclasses supply the tag list, sort orders and the paged query; everything else
/// (tag chaining, site chips, previous/next paging, search, the cards' Get and wishlist buttons) lives here.
/// Rendered by VnStoreBrowser.xaml, with a <c>VnCard</c> per title; a card click opens its <see cref="VnDetailsViewModel"/>.
/// </summary>
/// <remarks>
/// Stores return large pages (36-60 titles), but the view shows <see cref="ItemsPerPage"/> at a time
/// (three rows of three cards). Store pages are buffered in <see cref="_allItems"/> and the next one is
/// fetched only when the user pages past what is already buffered.
/// </remarks>
public abstract class VnStoreBrowserViewModel : WorkspaceViewModel, IVnCardHost
{
    /// <summary>Cards per page: three rows of three.</summary>
    public const int ItemsPerPage = 9;

    // Store pages fetched per click at most, so a local filter that matches nothing can't page through the whole store.
    private const int MaxFetchesPerPageTurn = 5;

    private readonly VnCardActions _cardActions = new();

    /// <summary>Every title fetched from the store so far for the current tags/sort/free filter.</summary>
    private readonly List<VnStoreItem> _allItems = [];

    private readonly HashSet<string> _seenUrls = [];
    private List<VnStoreItem> _matches = [];
    private CancellationTokenSource? _cts;
    private bool _hasLoaded;
    private int _storePagesLoaded;
    private bool _storeHasMore = true;
    private int _pageIndex;

    private string _viewMode = "Grid";
    private string _filterText = "";
    private bool _isLoading;
    private int? _totalCount;
    private string _statusText = "";
    private string _tagSearchText = "";
    private bool _isTagDropdownOpen;
    private bool _isExcludeDropdownOpen;
    private string _excludeSearchText = "";
    private bool _suppressTagReload;
    private VnSortOption _selectedSort = null!;
    private bool _isSortDropdownOpen;
    private VnStoreItem? _detailsItem;
    private bool _isDetailsOpen;
    private VnStoreItem? _featuredItem;
    private CancellationTokenSource? _searchDebounce;
    private string _noticeText = "";
    private string _noticeActionText = "";
    private ICommand? _noticeActionCommand;

    /// <summary>Header text, e.g. "Visual Novels".</summary>
    public abstract string StoreTitle { get; }

    /// <summary>Key of the store's mark (an ImageSource in Icons.xaml) shown in the header badge.</summary>
    protected abstract string StoreMarkKey { get; }

    /// <summary>Key of the store's brand brush in Colors.xaml, used as the header badge background.</summary>
    protected abstract string StoreAccentKey { get; }

    public System.Windows.Media.ImageSource? StoreMark =>
        System.Windows.Application.Current?.TryFindResource(StoreMarkKey) as System.Windows.Media.ImageSource;

    public System.Windows.Media.Brush? StoreAccent =>
        System.Windows.Application.Current?.TryFindResource(StoreAccentKey) as System.Windows.Media.Brush;

    /// <summary>Help text under the tag dropdown.</summary>
    public virtual string TagHint => "Pick as many tags as you like. Results must match all of them.";

    /// <summary>Tags in the dropdown that match <see cref="TagSearchText"/> (all of them when it's empty).</summary>
    public int MatchingTagCount => TagOptionsView.Cast<object>().Count();

    /// <summary>Server-side sort orders (results are paged, so sorting must happen on the store's side).</summary>
    public IReadOnlyList<VnSortOption> SortOptions { get; }

    public VnSortOption SelectedSort
    {
        get => _selectedSort;
        set
        {
            if (_selectedSort == value) return;
            _selectedSort = value;
            OnPropertyChanged(nameof(SelectedSort));
            _ = ReloadAsync();
        }
    }

    public bool IsSortDropdownOpen
    {
        get => _isSortDropdownOpen;
        set
        {
            if (_isSortDropdownOpen == value) return;
            _isSortDropdownOpen = value;
            OnPropertyChanged(nameof(IsSortDropdownOpen));
        }
    }

    /// <summary>Hero title above the results: the #1 result of the current sort.</summary>
    public VnStoreItem? FeaturedItem
    {
        get => _featuredItem;
        private set
        {
            if (_featuredItem == value) return;
            _featuredItem = value;
            OnPropertyChanged(nameof(FeaturedItem));
        }
    }

    /// <summary>Badge on the hero ("TOP PICK", …), for the sort <see cref="FeaturedItem"/> came from.</summary>
    public string FeaturedBadgeText
    {
        get => _featuredBadgeText;
        private set
        {
            if (_featuredBadgeText == value) return;
            _featuredBadgeText = value;
            OnPropertyChanged(nameof(FeaturedBadgeText));
        }
    }

    public FluentIcons.Common.Icon FeaturedBadgeIcon
    {
        get => _featuredBadgeIcon;
        private set
        {
            if (_featuredBadgeIcon == value) return;
            _featuredBadgeIcon = value;
            OnPropertyChanged(nameof(FeaturedBadgeIcon));
        }
    }

    private string _featuredBadgeText = "";
    private FluentIcons.Common.Icon _featuredBadgeIcon = FluentIcons.Common.Icon.Trophy;

    /// <summary>The hero badge for a sort order. Stores override this to name their own sorts.</summary>
    protected virtual (string Text, FluentIcons.Common.Icon Icon) GetFeaturedBadge(VnSortOption sort) =>
        ("TOP PICK", FluentIcons.Common.Icon.Trophy);

    /// <summary>The cards on the current page (at most <see cref="ItemsPerPage"/>).</summary>
    public ObservableCollection<VnStoreItem> FilteredItems { get; } = [];

    /// <summary>Every pickable tag, sorted by name.</summary>
    public ObservableCollection<VnTagOption> TagOptions { get; }

    /// <summary>Dropdown view over <see cref="TagOptions"/>, filtered by <see cref="TagSearchText"/>.</summary>
    public ICollectionView TagOptionsView { get; }

    /// <summary>Tags chained together, in the order picked. All must match.</summary>
    public ObservableCollection<VnTagOption> SelectedTags { get; } = [];

    public bool HasSelectedTags => SelectedTags.Count > 0;

    /// <summary>Tags results must not have (the "Exclude tags" dropdown), in the order picked.</summary>
    public ObservableCollection<VnTagOption> ExcludedTags { get; } = [];

    public bool HasExcludedTags => ExcludedTags.Count > 0;

    /// <summary>Any tag picked or excluded: shows the Clear button.</summary>
    public bool HasTagFilters => HasSelectedTags || HasExcludedTags;

    /// <summary>The "Exclude tags" dropdown's own view over <see cref="TagOptions"/>, filtered by <see cref="ExcludeSearchText"/>.</summary>
    public ICollectionView ExcludeOptionsView { get; }

    public string ExcludeSearchText
    {
        get => _excludeSearchText;
        set
        {
            if (_excludeSearchText == value) return;
            _excludeSearchText = value;
            OnPropertyChanged(nameof(ExcludeSearchText));
            ExcludeOptionsView.Refresh();
        }
    }

    public bool IsExcludeDropdownOpen
    {
        get => _isExcludeDropdownOpen;
        set
        {
            if (_isExcludeDropdownOpen == value) return;
            _isExcludeDropdownOpen = value;
            OnPropertyChanged(nameof(IsExcludeDropdownOpen));
            if (!value) ExcludeSearchText = "";
        }
    }

    /// <summary>The ids of <see cref="ExcludedTags"/>, for the query.</summary>
    protected IReadOnlyList<string> ExcludedTagIds => ExcludedTags.Select(t => t.Id).ToList();

    public string TagSearchText
    {
        get => _tagSearchText;
        set
        {
            if (_tagSearchText == value) return;
            _tagSearchText = value;
            OnPropertyChanged(nameof(TagSearchText));
            TagOptionsView.Refresh();
            OnPropertyChanged(nameof(MatchingTagCount));
            OnPropertyChanged(nameof(TagHint));
        }
    }

    public bool IsTagDropdownOpen
    {
        get => _isTagDropdownOpen;
        set
        {
            if (_isTagDropdownOpen == value) return;
            _isTagDropdownOpen = value;
            OnPropertyChanged(nameof(IsTagDropdownOpen));
            if (!value) TagSearchText = "";
        }
    }

    /// <summary>Without the app's settings (tests): shared by every store browser for this run.</summary>
    private static bool _filtersOpenFallback;

    private static GlobalContext? Settings => App.ServiceProvider?.GetService<GlobalContext>();

    /// <summary>
    /// The filters toggle: the filter row stays open until the user turns it off, on every store page (going back,
    /// a new tab) and after a restart. Saved as <see cref="SettingsKeys.StoreFiltersOpen"/>.
    /// </summary>
    public bool AreFiltersOpen
    {
        get => Settings is { } settings
            ? settings.GetSetting(SettingsKeys.StoreFiltersOpen) == "true"
            : _filtersOpenFallback;
        set
        {
            if (AreFiltersOpen == value) return;
            if (Settings is { } settings) settings.SetSetting(SettingsKeys.StoreFiltersOpen, value ? "true" : "false");
            else _filtersOpenFallback = value;
            OnPropertyChanged(nameof(AreFiltersOpen));
        }
    }

    /// <summary>"Grid" (paged, <see cref="ItemsPerPage"/> cards per page) or "List" (infinite scroll).</summary>
    public string ViewMode
    {
        get => _viewMode;
        set
        {
            if (_viewMode == value) return;
            _viewMode = value;
            OnPropertyChanged(nameof(ViewMode));
            // List shows everything fetched so far; grid goes back to its page (clamped to what exists).
            _pageIndex = Math.Min(_pageIndex, Math.Max(0, PagesFor(_matches.Count) - 1));
            ShowCurrentPage();
            ScrollToTopRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    private bool IsListMode => ViewMode == "List";

    /// <summary>Grid mode pages with arrows; list mode scrolls (hides the page badge and arrows).</summary>
    public bool IsGridMode => !IsListMode;

    /// <summary>Raised when the results should be scrolled back to the top (new grid page, reload, mode switch).</summary>
    public event EventHandler? ScrollToTopRequested;

    /// <summary>Raised just before a card opens its details page, so the view can save <see cref="SavedScrollOffset"/>.</summary>
    public event EventHandler? LeavingPage;

    /// <summary>Where the results were scrolled to when a details page was opened; restored on the way back.</summary>
    public double SavedScrollOffset { get; set; }

    private int _wishlistCount;

    /// <summary>How many visual novels are on the wishlist (the header button's badge).</summary>
    public int WishlistCount
    {
        get => _wishlistCount;
        private set
        {
            if (_wishlistCount == value) return;
            _wishlistCount = value;
            OnPropertyChanged(nameof(WishlistCount));
            OnPropertyChanged(nameof(HasWishlist));
        }
    }

    public bool HasWishlist => WishlistCount > 0;

    /// <summary>Opens the Wishlist page in this tab.</summary>
    public ICommand OpenWishlistCommand { get; }

    /// <summary>Filters the titles that are already fetched (title, developer, tags). Resets to page 1.</summary>
    public string FilterText
    {
        get => _filterText;
        set
        {
            if (_filterText == value) return;
            _filterText = value;
            OnPropertyChanged(nameof(FilterText));
            _pageIndex = 0;
            if (SearchesOnServer) _ = ReloadAfterTypingAsync();
            else ApplyFilter();
        }
    }

    /// <summary>
    /// True when <see cref="QueryAsync"/> applies <see cref="FilterText"/> itself (e.g. a local database), so typing
    /// reloads results instead of only filtering the titles fetched so far.
    /// </summary>
    protected virtual bool SearchesOnServer => false;

    // Waits for a pause in typing before querying again.
    private async Task ReloadAfterTypingAsync()
    {
        _searchDebounce?.Cancel();
        var cts = _searchDebounce = new CancellationTokenSource();
        try
        {
            await Task.Delay(300, cts.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        await ReloadAsync();
    }

    // ---- Site filter (chips under the header; only shown when a subclass adds sites) ----

    /// <summary>Sites the results can be limited to. Any selected site may match; none selected = all.</summary>
    public ObservableCollection<VnTagOption> SiteOptions { get; } = [];

    public bool HasSiteOptions => SiteOptions.Count > 0;

    /// <summary>Ids of the selected sites.</summary>
    protected IReadOnlyList<string> SelectedSiteIds => SiteOptions.Where(s => s.IsSelected).Select(s => s.Id).ToList();

    public bool HasSelectedSites => SiteOptions.Any(s => s.IsSelected);

    public ICommand ClearSitesCommand { get; }

    /// <summary>Adds site chips; toggling one reloads the results.</summary>
    protected void AddSiteOptions(IEnumerable<VnTagOption> sites)
    {
        foreach (var site in sites)
        {
            site.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != nameof(VnTagOption.IsSelected)) return;
                OnPropertyChanged(nameof(HasSelectedSites));
                if (!_suppressTagReload) _ = ReloadAsync();
            };
            SiteOptions.Add(site);
        }

        OnPropertyChanged(nameof(HasSiteOptions));
    }

    private void ClearSites()
    {
        if (!HasSelectedSites) return;
        _suppressTagReload = true;
        try
        {
            foreach (var site in SiteOptions) site.IsSelected = false;
        }
        finally
        {
            _suppressTagReload = false;
        }

        _ = ReloadAsync();
    }

    // ---- Date range (slider in the filter row; only shown when a subclass supports it) ----

    /// <summary>Whether the filter row shows the date-range slider.</summary>
    public virtual bool SupportsDateRange => false;

    /// <summary>Slider stops, left to right. The last one (all time) is the default.</summary>
    public IReadOnlyList<DateRangeOption> DateRangeOptions { get; } =
    [
        new(0, "7d", 7), new(1, "30d", 30), new(2, "90d", 90),
        new(3, "180d", 180), new(4, "1y", 365), new(5, "All", null)
    ];

    private int _dateRangeIndex = 5;

    /// <summary>Slider position (0 = last 7 days … 5 = all time). Changing it reloads the results.</summary>
    public int DateRangeIndex
    {
        get => _dateRangeIndex;
        set
        {
            value = Math.Clamp(value, 0, DateRangeOptions.Count - 1);
            if (_dateRangeIndex == value) return;
            _dateRangeIndex = value;
            foreach (var option in DateRangeOptions) option.IsSelected = option.Index == value;
            OnPropertyChanged(nameof(DateRangeIndex));
            OnPropertyChanged(nameof(DateRangeText));
            _pageIndex = 0;
            _ = ReloadAfterTypingAsync(); // debounced, so dragging across stops queries once
        }
    }

    /// <summary>Days covered by the slider's position; null = all time.</summary>
    protected int? DateRangeDays => DateRangeOptions[_dateRangeIndex].Days;

    /// <summary>"Last 30 days", "Last year" or "All time".</summary>
    public string DateRangeText => DateRangeDays switch
    {
        null => "All time",
        365 => "Last year",
        { } d => $"Last {d} days"
    };

    public ICommand SetDateRangeCommand { get; }

    // ---- Sexual-content slider (filter row): Safe / Both / NSFW ----

    public const int ContentSafe = 0;
    public const int ContentNeutral = 1;
    public const int ContentSexual = 2;

    private int _contentFilterIndex = ContentSafe;

    /// <summary>
    /// 0 = Safe (only titles without sexual content, the default), 1 = Both, 2 = NSFW (only
    /// titles with it). Changing it reloads the results.
    /// </summary>
    public int ContentFilterIndex
    {
        get => _contentFilterIndex;
        set
        {
            value = Math.Clamp(value, ContentSafe, ContentSexual);
            if (_contentFilterIndex == value) return;
            _contentFilterIndex = value;
            OnPropertyChanged(nameof(ContentFilterIndex));
            OnPropertyChanged(nameof(ContentFilterText));
            _ = ReloadAsync();
        }
    }

    /// <summary>"Safe", "Both" or "NSFW": the slider's position, shown beside its title.</summary>
    public string ContentFilterText => _contentFilterIndex switch
    {
        ContentSafe => "Safe",
        ContentSexual => "NSFW",
        _ => "Both"
    };

    /// <summary>The slider as a query filter: true = only sexual content, false = only safe, null = both.</summary>
    protected bool? SexualContentFilter => _contentFilterIndex switch
    {
        ContentSafe => false,
        ContentSexual => true,
        _ => null
    };

    /// <summary>Moves the content slider to the stop given as the parameter (0, 1 or 2; the labels under it).</summary>
    public ICommand SetContentFilterCommand { get; }

    // ---- Rating and engagement sliders (filter row, under Updated / Sexual Content) ----

    /// <summary>
    /// Minimum rating, on the cards' 0–10 scale (the query's Score is 10–100, so a stop's minimum is × 10).
    /// Unrated titles drop out at any stop but "Any".
    /// </summary>
    public FilterStopSlider RatingFilter { get; }

    /// <summary>Minimum engagement: VNDB votes + Steam reviews + F95zone likes, the number on the cards.</summary>
    public FilterStopSlider EngagementFilter { get; }

    /// <summary>Minimum Score (10–100 scale); null = no rating filter.</summary>
    protected int? MinScore => RatingFilter.Minimum;

    /// <summary>Minimum votes + reviews + likes; null = no engagement filter.</summary>
    protected int? MinEngagement => EngagementFilter.Minimum;

    private void OnStopFilterChanged()
    {
        _pageIndex = 0;
        _ = ReloadAfterTypingAsync(); // debounced, so dragging across stops queries once
    }

    // ---- Notice bar (e.g. "Building the catalog…", "F95zone needs a security check") ----

    /// <summary>Message shown in a bar above the results; hidden when empty.</summary>
    public string NoticeText
    {
        get => _noticeText;
        protected set
        {
            if (_noticeText == value) return;
            _noticeText = value;
            OnPropertyChanged(nameof(NoticeText));
        }
    }

    /// <summary>Label of the notice bar's button; the button is hidden when empty.</summary>
    public string NoticeActionText
    {
        get => _noticeActionText;
        protected set
        {
            if (_noticeActionText == value) return;
            _noticeActionText = value;
            OnPropertyChanged(nameof(NoticeActionText));
        }
    }

    public ICommand? NoticeActionCommand
    {
        get => _noticeActionCommand;
        protected set
        {
            if (_noticeActionCommand == value) return;
            _noticeActionCommand = value;
            OnPropertyChanged(nameof(NoticeActionCommand));
        }
    }

    public bool IsLoading
    {
        get => _isLoading;
        private set
        {
            if (_isLoading == value) return;
            _isLoading = value;
            OnPropertyChanged(nameof(IsLoading));
            OnPropertyChanged(nameof(HasPreviousPage));
            OnPropertyChanged(nameof(HasNextPage));
            OnPropertyChanged(nameof(CanLoadMore));
            OnPropertyChanged(nameof(IsLoadingMore));
        }
    }

    /// <summary>Total matches reported by the store, or null if it doesn't report one.</summary>
    public int? TotalCount
    {
        get => _totalCount;
        private set
        {
            if (_totalCount == value) return;
            _totalCount = value;
            OnPropertyChanged(nameof(TotalCount));
            RaisePagingChanged();
        }
    }

    private bool IsFiltering => !string.IsNullOrWhiteSpace(FilterText);

    /// <summary>
    /// Number shown in "N visual novels found": the store's total when known and no local filter is
    /// applied, otherwise the matches fetched so far ("+" when the store has more).
    /// </summary>
    public string FoundCountText => !IsFiltering && TotalCount is { } total
        ? total.ToString("N0")
        : $"{_matches.Count:N0}{(_storeHasMore ? "+" : "")}";

    public string StatusText
    {
        get => _statusText;
        private set
        {
            if (_statusText == value) return;
            _statusText = value;
            OnPropertyChanged(nameof(StatusText));
        }
    }

    /// <summary>1-based number of the page currently shown.</summary>
    public int CurrentPage => _pageIndex + 1;

    /// <summary>Number of pages, or null while it can't be known yet.</summary>
    public int? TotalPages
    {
        get
        {
            if (!_storeHasMore) return Math.Max(1, PagesFor(_matches.Count));
            if (!IsFiltering && TotalCount is { } total) return Math.Max(1, PagesFor(total));
            return null;
        }
    }

    /// <summary>"Page 2 of 72", or "Page 2" when the page count is unknown.</summary>
    public string PageText => TotalPages is { } pages
        ? $"Page {CurrentPage:N0} of {pages:N0}"
        : $"Page {CurrentPage:N0}";

    public bool HasPreviousPage => IsGridMode && !IsLoading && _pageIndex > 0;

    public bool HasNextPage =>
        IsGridMode && !IsLoading && (_matches.Count > (_pageIndex + 1) * ItemsPerPage || _storeHasMore);

    /// <summary>List mode: whether scrolling near the bottom should fetch more titles.</summary>
    public bool CanLoadMore => IsListMode && !IsLoading && _storeHasMore;

    /// <summary>List mode: "Loading more..." row under the results while the next batch arrives.</summary>
    public bool IsLoadingMore => IsListMode && IsLoading && FilteredItems.Count > 0;

    // ---- Details popup (every tag of one title; the description has its own hover popup in the view) ----

    /// <summary>Title whose tags are shown in the details popup.</summary>
    public VnStoreItem? DetailsItem
    {
        get => _detailsItem;
        private set
        {
            if (_detailsItem == value) return;
            _detailsItem = value;
            OnPropertyChanged(nameof(DetailsItem));
        }
    }

    public bool IsDetailsOpen
    {
        get => _isDetailsOpen;
        set
        {
            if (_isDetailsOpen == value) return;
            _isDetailsOpen = value;
            OnPropertyChanged(nameof(IsDetailsOpen));
        }
    }

    public ICommand SetViewModeCommand { get; }
    public ICommand OpenStorePageCommand { get; }
    public ICommand OpenDetailsCommand { get; }
    public ICommand GetCommand { get; }
    public ICommand ToggleWishlistCommand { get; }

    /// <summary>Middle-click or right-click on a card: its own page (F95zone thread, VNDB, Steam) in a background tab.</summary>
    public ICommand OpenInNewTabCommand { get; }

    /// <summary>Right-click on a card: its own page in a new main window.</summary>
    public ICommand OpenInNewWindowCommand { get; }
    public ICommand ShowTagsCommand { get; }

    /// <summary>Opens one of a card's source links (a <see cref="SourceLink"/>; the card item is found by the view).</summary>
    public ICommand OpenSourceCommand { get; }

    public ICommand CloseDetailsCommand { get; }
    public ICommand NextPageCommand { get; }
    public ICommand PreviousPageCommand { get; }
    public ICommand LoadMoreCommand { get; }
    public ICommand RemoveTagCommand { get; }

    /// <summary>The (x) on an excluded tag's pill.</summary>
    public ICommand RemoveExcludedTagCommand { get; }
    public ICommand ClearTagsCommand { get; }
    public ICommand SetSortCommand { get; }
    public ICommand ClearSearchCommand { get; }

    /// <param name="sortOptions">Sort orders; the first is the default.</param>
    /// <param name="tagOptions">Every tag the user can pick.</param>
    protected VnStoreBrowserViewModel(IReadOnlyList<VnSortOption> sortOptions, IEnumerable<VnTagOption> tagOptions)
    {
        SortOptions = sortOptions;
        _selectedSort = sortOptions[0];

        SetSortCommand = new RelayCommand(p =>
        {
            IsSortDropdownOpen = false;
            if (p is VnSortOption option) SelectedSort = option;
        });
        SetViewModeCommand = new RelayCommand(p =>
        {
            if (p is string mode) ViewMode = mode;
        });
        OpenStorePageCommand = new RelayCommand(OnOpenStorePage);
        OpenInNewTabCommand = new RelayCommand(p => OpenStorePageIn(p, OpenTarget.NewTab));
        OpenInNewWindowCommand = new RelayCommand(p => OpenStorePageIn(p, OpenTarget.NewWindow));
        OpenDetailsCommand = new RelayCommand(OnOpenDetails);
        OpenWishlistCommand = new RelayCommand(_ =>
        {
            LeavingPage?.Invoke(this, EventArgs.Empty);
            RequestNavigate(new WishlistViewModel());
        });
        _ = RefreshWishlistCountAsync();
        GetCommand = new AsyncRelayCommand<VnStoreItem?>(item => item == null ? Task.CompletedTask : _cardActions.GetAsync(item));
        ToggleWishlistCommand = new AsyncRelayCommand<VnStoreItem?>(item =>
            item == null ? Task.CompletedTask : _cardActions.ToggleWishlistAsync(item));
        _cardActions.Failed += (_, message) =>
        {
            if (string.IsNullOrEmpty(NoticeText)) NoticeText = message;
        };
        // The wishlist can change elsewhere (the details page, another tab): keep the fetched cards' marks current.
        if (_cardActions.Wishlist != null) _cardActions.Wishlist.Changed += OnWishlistChanged;
        ShowTagsCommand = new RelayCommand(ShowTags);
        OpenSourceCommand = new AsyncRelayCommand<SourceLinkRequest?>(OnOpenSourceAsync);
        CloseDetailsCommand = new RelayCommand(_ => IsDetailsOpen = false);
        NextPageCommand = new AsyncRelayCommand(() => GoToPageAsync(_pageIndex + 1));
        PreviousPageCommand = new AsyncRelayCommand(() => GoToPageAsync(_pageIndex - 1));
        LoadMoreCommand = new AsyncRelayCommand(LoadMoreAsync);
        RemoveTagCommand = new RelayCommand(p =>
        {
            if (p is VnTagOption tag) tag.IsSelected = false;
        });
        RemoveExcludedTagCommand = new RelayCommand(p =>
        {
            if (p is VnTagOption tag) tag.IsExcluded = false;
        });
        ClearTagsCommand = new RelayCommand(_ => ClearTags());
        ClearSearchCommand = new RelayCommand(_ => FilterText = "");
        ClearSitesCommand = new RelayCommand(_ => ClearSites());
        SetDateRangeCommand = new RelayCommand(p =>
        {
            if (p is DateRangeOption option) DateRangeIndex = option.Index;
        });
        DateRangeOptions[_dateRangeIndex].IsSelected = true;
        SetContentFilterCommand = new RelayCommand(p =>
        {
            if (int.TryParse(p?.ToString(), out var index)) ContentFilterIndex = index;
        });
        RatingFilter = new FilterStopSlider("RATING", "Lowest rating shown on the card (0–10). Unrated titles are hidden unless Any.",
        [
            new(0, "Any", "Any", null), new(1, "5+", "5.0+", 50), new(2, "6+", "6.0+", 60),
            new(3, "7+", "7.0+", 70), new(4, "8+", "8.0+", 80), new(5, "9+", "9.0+", 90)
        ], OnStopFilterChanged);
        EngagementFilter = new FilterStopSlider("ENGAGEMENT", "Fewest VNDB votes + Steam reviews + F95zone likes.",
        [
            new(0, "Any", "Any", null), new(1, "10+", "10+", 10), new(2, "50+", "50+", 50),
            new(3, "100+", "100+", 100), new(4, "500+", "500+", 500), new(5, "1K+", "1,000+", 1000)
        ], OnStopFilterChanged);

        TagOptions = new ObservableCollection<VnTagOption>(tagOptions
            .OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase));
        foreach (var option in TagOptions)
            option.PropertyChanged += OnTagOptionChanged;

        TagOptionsView = CollectionViewSource.GetDefaultView(TagOptions);
        TagOptionsView.Filter = o =>
            o is VnTagOption t &&
            (string.IsNullOrWhiteSpace(TagSearchText) ||
             t.Name.Contains(TagSearchText.Trim(), StringComparison.OrdinalIgnoreCase));

        ExcludeOptionsView = new ListCollectionView(TagOptions)
        {
            Filter = o =>
                o is VnTagOption t &&
                (string.IsNullOrWhiteSpace(ExcludeSearchText) ||
                 t.Name.Contains(ExcludeSearchText.Trim(), StringComparison.OrdinalIgnoreCase))
        };
    }

    // ---- Saved searches: the whole search / filter state as one SearchConfig ----

    /// <summary>The current search, tags, sites, sort and sliders.</summary>
    public SearchConfig CurrentConfig() => new()
    {
        Text = FilterText.Trim(),
        Tags = SelectedTags.Select(t => new SearchConfigTag(t.Id, t.Name)).ToList(),
        ExcludedTags = ExcludedTags.Select(t => new SearchConfigTag(t.Id, t.Name)).ToList(),
        Sites = SelectedSiteIds.ToList(),
        Sort = SelectedSort.Value,
        DateRangeIndex = _dateRangeIndex,
        ContentIndex = _contentFilterIndex,
        RatingIndex = RatingFilter.Index,
        EngagementIndex = EngagementFilter.Index
    };

    /// <summary>
    /// Sets the search and filters from <paramref name="config"/> without querying. Meant for a new page before
    /// it first loads (its first load then uses them). Tags the tag list doesn't have yet are added to it.
    /// </summary>
    protected void ApplyConfig(SearchConfig config)
    {
        _suppressTagReload = true;
        try
        {
            _filterText = config.Text;
            _selectedSort = SortOptions.FirstOrDefault(s => s.Value == config.Sort) ?? SortOptions[0];

            foreach (var site in SiteOptions) site.IsSelected = config.Sites.Contains(site.Id);

            foreach (var tag in config.Tags) TagOption(tag).IsSelected = true;
            foreach (var tag in config.ExcludedTags) TagOption(tag).IsExcluded = true;

            _dateRangeIndex = Math.Clamp(config.DateRangeIndex, 0, DateRangeOptions.Count - 1);
            foreach (var option in DateRangeOptions) option.IsSelected = option.Index == _dateRangeIndex;
            _contentFilterIndex = Math.Clamp(config.ContentIndex, ContentSafe, ContentSexual);
            RatingFilter.SetIndexQuietly(config.RatingIndex);
            EngagementFilter.SetIndexQuietly(config.EngagementIndex);
        }
        finally
        {
            _suppressTagReload = false;
        }

        foreach (var name in new[]
                 {
                     nameof(FilterText), nameof(SelectedSort), nameof(HasSelectedSites), nameof(HasSelectedTags),
                     nameof(HasExcludedTags), nameof(HasTagFilters),
                     nameof(DateRangeIndex), nameof(DateRangeText), nameof(ContentFilterIndex),
                     nameof(ContentFilterText)
                 })
            OnPropertyChanged(name);
    }

    /// <summary>The option for a saved tag, added to the list when the list doesn't have it (yet).</summary>
    private VnTagOption TagOption(SearchConfigTag tag)
    {
        var option = TagOptions.FirstOrDefault(t => t.Id == tag.Id);
        if (option != null) return option;
        option = new VnTagOption(tag.Id, tag.Name);
        option.PropertyChanged += OnTagOptionChanged;
        TagOptions.Add(option);
        return option;
    }

    /// <summary>Fetches one page of store results. <paramref name="pageIndex"/> is the store's own 0-based page.</summary>
    protected abstract Task<VnStorePage> QueryAsync(
        int pageIndex, IReadOnlyList<VnTagOption> tags, VnSortOption sort, CancellationToken ct);

    /// <summary>Status text when a query returns nothing and no tags are selected.</summary>
    protected virtual string EmptyResultsText => "No visual novels found.";

    /// <summary>
    /// Replaces the pickable tags (e.g. once a local catalog has loaded). Selected tags with the same id stay selected.
    /// Doesn't reload.
    /// </summary>
    protected void ReplaceTagOptions(IEnumerable<VnTagOption> tagOptions)
    {
        var selectedIds = SelectedTags.Select(t => t.Id).ToHashSet();
        var excludedIds = ExcludedTags.Select(t => t.Id).ToHashSet();
        foreach (var option in TagOptions) option.PropertyChanged -= OnTagOptionChanged;

        _suppressTagReload = true;
        try
        {
            TagOptions.Clear();
            foreach (var option in tagOptions.OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase))
            {
                var existing = SelectedTags.Concat(ExcludedTags).FirstOrDefault(t => t.Id == option.Id);
                var item = existing ?? option;
                if (existing == null && selectedIds.Contains(option.Id)) item.IsSelected = true;
                if (existing == null && excludedIds.Contains(option.Id)) item.IsExcluded = true;
                item.PropertyChanged += OnTagOptionChanged;
                TagOptions.Add(item);
            }

            // Keep picked and excluded tags the new list lacks, so they can still be removed.
            foreach (var tag in SelectedTags.Concat(ExcludedTags).Where(t => !TagOptions.Contains(t)).ToList())
            {
                tag.PropertyChanged += OnTagOptionChanged;
                TagOptions.Add(tag);
            }

            OnPropertyChanged(nameof(MatchingTagCount));
            OnPropertyChanged(nameof(TagHint));
        }
        finally
        {
            _suppressTagReload = false;
        }
    }

    /// <summary>Message shown when a query throws (override for store-specific hints).</summary>
    protected virtual string GetErrorMessage(Exception ex) => $"Couldn't reach {StoreTitle}. Please try again later.";

    private static int PagesFor(int count) => (count + ItemsPerPage - 1) / ItemsPerPage;

    private void OnTagOptionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not VnTagOption tag) return;
        switch (e.PropertyName)
        {
            case nameof(VnTagOption.IsSelected):
                // Picking a tag takes it off the excluded list, and excluding it takes it off the picked one.
                if (tag is { IsSelected: true, IsExcluded: true }) WithoutReload(() => tag.IsExcluded = false);
                Sync(SelectedTags, tag, tag.IsSelected);
                break;
            case nameof(VnTagOption.IsExcluded):
                if (tag is { IsExcluded: true, IsSelected: true }) WithoutReload(() => tag.IsSelected = false);
                Sync(ExcludedTags, tag, tag.IsExcluded);
                break;
            default:
                return;
        }

        OnPropertyChanged(nameof(HasSelectedTags));
        OnPropertyChanged(nameof(HasExcludedTags));
        OnPropertyChanged(nameof(HasTagFilters));
        if (!_suppressTagReload) _ = ReloadAsync();

        static void Sync(ObservableCollection<VnTagOption> list, VnTagOption tag, bool isIn)
        {
            if (isIn && !list.Contains(tag)) list.Add(tag);
            else if (!isIn) list.Remove(tag);
        }
    }

    private void WithoutReload(Action change)
    {
        var suppressed = _suppressTagReload;
        _suppressTagReload = true;
        try
        {
            change();
        }
        finally
        {
            _suppressTagReload = suppressed;
        }
    }

    /// <summary>The Clear button: every picked and excluded tag.</summary>
    private void ClearTags()
    {
        if (!HasTagFilters) return;
        _suppressTagReload = true;
        try
        {
            foreach (var tag in SelectedTags.ToList())
                tag.IsSelected = false;
            foreach (var tag in ExcludedTags.ToList())
                tag.IsExcluded = false;
        }
        finally
        {
            _suppressTagReload = false;
        }

        _ = ReloadAsync();
    }

    /// <summary>Called by the view on Loaded. Only fetches the first time.</summary>
    public async Task EnsureLoadedAsync()
    {
        if (_hasLoaded) return;
        _hasLoaded = true;
        await ShowPageAsync(0);
    }

    // Tags, sites, sort or search changed: drop everything fetched and start over from page 1.
    protected async Task ReloadAsync()
    {
        _cts?.Cancel();
        IsLoading = false; // let the new request start; the cancelled one won't touch state
        _allItems.Clear();
        _seenUrls.Clear();
        _matches = [];
        _storePagesLoaded = 0;
        _storeHasMore = true;
        _pageIndex = 0;
        _hasLoaded = true;
        FilteredItems.Clear();
        TotalCount = null;
        FeaturedItem = null;
        RaisePagingChanged();
        await ShowPageAsync(0);
    }

    private async Task GoToPageAsync(int pageIndex)
    {
        if (IsLoading || pageIndex < 0 || pageIndex == _pageIndex) return;
        await ShowPageAsync(pageIndex);
    }

    // Fetches store pages until the requested grid page has cards (or the store runs out), then shows it.
    private async Task ShowPageAsync(int pageIndex)
    {
        if (!await FetchUntilAsync((pageIndex + 1) * ItemsPerPage, showStatus: true)) return;

        // Stay put if the requested page turned out to be empty (e.g. the store ran out).
        if (pageIndex > 0 && _matches.Count <= pageIndex * ItemsPerPage)
            pageIndex = Math.Max(0, PagesFor(_matches.Count) - 1);

        _pageIndex = pageIndex;
        ShowCurrentPage();
        ScrollToTopRequested?.Invoke(this, EventArgs.Empty);
    }

    // List mode infinite scroll: fetch at least one more match and append it.
    private async Task LoadMoreAsync()
    {
        if (!CanLoadMore) return;
        if (await FetchUntilAsync(_matches.Count + 1, showStatus: false))
            ShowCurrentPage();
    }

    /// <summary>
    /// Fetches store pages until <paramref name="needed"/> matches are buffered or the store runs out
    /// (at most <see cref="MaxFetchesPerPageTurn"/> requests). False when cancelled or failed.
    /// </summary>
    private async Task<bool> FetchUntilAsync(int needed, bool showStatus)
    {
        if (_matches.Count >= needed || !_storeHasMore) return true;

        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        IsLoading = true;
        if (showStatus) StatusText = $"Loading visual novels from {StoreTitle}...";

        try
        {
            for (var i = 0; i < MaxFetchesPerPageTurn && _matches.Count < needed && _storeHasMore; i++)
            {
                var page = await QueryAsync(_storePagesLoaded, SelectedTags.ToList(), SelectedSort, ct);
                if (ct.IsCancellationRequested) return false;

                _storePagesLoaded++;
                if (_storePagesLoaded == 1)
                {
                    // The badge first, so the hero never shows the new title under the old sort's label.
                    (FeaturedBadgeText, FeaturedBadgeIcon) = GetFeaturedBadge(SelectedSort);
                    FeaturedItem = page.Items.FirstOrDefault();
                }

                // Popularity-sorted feeds can shift between requests; skip titles already fetched.
                var added = page.Items.Where(i => string.IsNullOrEmpty(i.StoreUrl) || _seenUrls.Add(i.StoreUrl)).ToList();
                await _cardActions.MarkWishlistedAsync(added);
                _allItems.AddRange(added);

                _storeHasMore = page.HasMore && page.Items.Count > 0;
                TotalCount = page.Total;
                _matches = FilterItems();
            }

            return true;
        }
        catch (OperationCanceledException)
        {
            return false; // superseded by a newer request (e.g. a filter changed)
        }
        catch (Exception ex)
        {
            StatusText = GetErrorMessage(ex);
            await Console.Error.WriteLineAsync($"{GetType().Name} > FetchUntilAsync() :: {ex.Message}");
            return false;
        }
        finally
        {
            if (!ct.IsCancellationRequested) IsLoading = false;
        }
    }

    private List<VnStoreItem> FilterItems()
    {
        var q = FilterText.Trim();
        return string.IsNullOrEmpty(q) || SearchesOnServer
            ? [.. _allItems]
            : _allItems.Where(i =>
                i.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                i.Developer.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                i.Tags.Any(t => t.Contains(q, StringComparison.OrdinalIgnoreCase))).ToList();
    }

    private void ApplyFilter()
    {
        _matches = FilterItems();
        ShowCurrentPage();
    }

    // Grid: the current page of ItemsPerPage cards. List: every match fetched so far.
    private void ShowCurrentPage()
    {
        var target = IsListMode
            ? _matches
            : _matches.Skip(_pageIndex * ItemsPerPage).Take(ItemsPerPage).ToList();

        // When the shown items are a prefix of the target (list mode loading more), just append,
        // so existing rows (and their loaded images) aren't rebuilt.
        var isPrefix = FilteredItems.Count <= target.Count &&
                       FilteredItems.Select((item, i) => ReferenceEquals(item, target[i])).All(same => same);
        if (!isPrefix) FilteredItems.Clear();
        foreach (var item in target.Skip(FilteredItems.Count))
            FilteredItems.Add(item);

        StatusText = FilteredItems.Count == 0 && !IsLoading
            ? (_allItems.Count == 0
                ? (HasSelectedTags ? "No visual novels match all of the selected tags." : EmptyResultsText)
                : "No loaded titles match your filter.")
            : "";
        RaisePagingChanged();
    }

    private void RaisePagingChanged()
    {
        OnPropertyChanged(nameof(CurrentPage));
        OnPropertyChanged(nameof(TotalPages));
        OnPropertyChanged(nameof(PageText));
        OnPropertyChanged(nameof(FoundCountText));
        OnPropertyChanged(nameof(HasPreviousPage));
        OnPropertyChanged(nameof(HasNextPage));
        OnPropertyChanged(nameof(CanLoadMore));
        OnPropertyChanged(nameof(IsLoadingMore));
        OnPropertyChanged(nameof(IsGridMode));
    }

    // Opens the card's details page in this tab; Back returns here with the search, filters and scroll position.
    private void OnOpenDetails(object? parameter)
    {
        if (parameter is not VnStoreItem item) return;
        LeavingPage?.Invoke(this, EventArgs.Empty);
        RequestNavigate(new VnDetailsViewModel(item));
    }

    private async Task RefreshWishlistCountAsync()
    {
        if (_cardActions.Wishlist == null) return;
        try
        {
            WishlistCount = (await _cardActions.Wishlist.ListAsync()).Count;
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync($"{GetType().Name} > RefreshWishlistCountAsync() :: {ex.Message}");
        }
    }

    private async void OnWishlistChanged(object? sender, DataModels.Library.VnKey key)
    {
        try
        {
            var matching = _allItems.Where(i => i.Key == key).ToList();
            if (matching.Count > 0) await _cardActions.MarkWishlistedAsync(matching);
            await RefreshWishlistCountAsync();
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync($"{GetType().Name} > OnWishlistChanged() :: {ex.Message}");
        }
    }

    private void ShowTags(object? parameter)
    {
        if (parameter is not VnStoreItem item) return;
        DetailsItem = item;
        IsDetailsOpen = true;
    }

    // Opens the store page inside the app's browser (WebView tab) via the shell's search pipeline.
    private void OnOpenStorePage(object? parameter)
    {
        if (parameter is not VnStoreItem item || string.IsNullOrEmpty(item.StoreUrl)) return;
        OpenUrl(item.StoreUrl);
    }

    private void OpenStorePageIn(object? parameter, OpenTarget target)
    {
        if (parameter is not VnStoreItem item || string.IsNullOrEmpty(item.StoreUrl)) return;
        RequestOpen(OpenRequest.ForUrl(item.StoreUrl, target));
    }

    private void OpenUrl(string url)
    {
        SearchQuery = url;
        BrowserSearchCommand.Execute(url);
    }

    private async Task OnOpenSourceAsync(SourceLinkRequest? request)
    {
        if (request is not { Link: var link, Item: var item }) return;
        string? url = null;
        try
        {
            url = link.Url ?? await ResolveSourceUrlAsync(item, link);
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync($"{GetType().Name} > OnOpenSourceAsync() :: {ex.Message}");
        }

        // No page found, the lookup failed, or the page isn't one the link policy allows (a file host): open the
        // card's own page (F95zone thread or VNDB page) instead.
        if (!string.IsNullOrEmpty(url) && Services.Library.LinkPolicy.IsAllowed(url)) OpenUrl(url);
        else OnOpenStorePage(item);
    }

    /// <summary>
    /// Looks up the main image shown when hovering one of <paramref name="item"/>'s source links, the first time it's
    /// hovered, when the catalog doesn't have one (itch.io, Steam pages known only from VNDB).
    /// </summary>
    public Task LoadSourceImageAsync(VnStoreItem item, SourceLink link) =>
        VnCardActions.LoadSourceImageAsync(link, () => ResolveSourceUrlAsync(item, link));

    /// <summary>The page of <paramref name="item"/> on a source whose URL isn't known up front. Null = not found.</summary>
    protected virtual Task<string?> ResolveSourceUrlAsync(VnStoreItem item, SourceLink link) =>
        Task.FromResult<string?>(null);
}