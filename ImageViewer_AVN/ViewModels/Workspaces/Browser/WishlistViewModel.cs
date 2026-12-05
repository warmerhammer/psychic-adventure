using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ImageViewer_AVN.DataModels.Browser.Store;
using ImageViewer_AVN.DataModels.Library;
using ImageViewer_AVN.Repos.LocalDB;
using ImageViewer_AVN.Services.Library;
using ImageViewer_AVN.View;
using Microsoft.Extensions.DependencyInjection;
using RelayCommand = ImageViewer_AVN.Commands.RelayCommand;

namespace ImageViewer_AVN.ViewModels.Workspaces.Browser;

/// <summary>One visual novel on the Wishlist page: its stored entry and the card shown for it.</summary>
public sealed class WishlistRow(WishlistEntry entry, VnStoreItem card) : ObservableObject
{
    private bool _isSelected;
    private bool _isOwned;

    public WishlistEntry Entry { get; } = entry;
    public VnStoreItem Card { get; } = card;

    /// <summary>Ticked for "Remove selected".</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    /// <summary>In the library (a local copy or installed on Steam).</summary>
    public bool IsOwned
    {
        get => _isOwned;
        set => SetProperty(ref _isOwned, value);
    }

    public string AddedText => $"Added {Entry.AddedAt.LocalDateTime:MMM d, yyyy}";
}

/// <summary>One order for the Wishlist page.</summary>
public sealed record WishlistSort(string Label, string Value);

/// <summary>
/// The Wishlist page: the visual novels the user saved, as shared cards (<c>VnCard</c>) with the date added, Get,
/// Remove, multi-select "Remove selected", search, sort and "Hide VNs I already have". Entries change only through
/// the user's own clicks here or on a card / details page; importing or installing a visual novel never removes one.
/// Rendered by WishlistPage.xaml.
/// </summary>
public sealed class WishlistViewModel : WorkspaceViewModel, IVnCardHost
{
    public static readonly IReadOnlyList<WishlistSort> SortOptions =
    [
        new("Date added", "added"),
        new("Title", "title"),
        new("Owned first", "owned")
    ];

    private readonly VnCardActions _cardActions = new();
    private readonly CatalogRepo? _catalog;
    private readonly IVnOwnershipService? _ownership;
    private readonly IWishlistPageSettings? _settings;
    private readonly List<WishlistRow> _rows = [];
    private bool _attached;
    private bool _isLoading = true;
    private string _searchText = "";
    private WishlistSort _sort = SortOptions[0];
    private bool _hideOwned;
    private string _statusText = "";
    private int _reloads;

    public WishlistViewModel()
    {
        DisplayName = "Wishlist";
        var services = App.ServiceProvider;
        _catalog = services?.GetService<CatalogRepo>();
        _ownership = services?.GetService<IVnOwnershipService>();
        _settings = services?.GetService<IWishlistPageSettings>();
        _hideOwned = _settings?.HideOwnedOnWishlist ?? false;

        SetSortCommand = new RelayCommand(p =>
        {
            if (p is WishlistSort sort) Sort = sort;
        });
        RemoveCommand = new AsyncRelayCommand<WishlistRow?>(row => row == null ? Task.CompletedTask : RemoveAsync([row]));
        RemoveSelectedCommand = new AsyncRelayCommand(() => RemoveAsync(_rows.Where(r => r.IsSelected).ToList()),
            () => SelectedCount > 0);
        ClearSelectionCommand = new RelayCommand(_ =>
        {
            foreach (var row in _rows) row.IsSelected = false;
        });
        ClearSearchCommand = new RelayCommand(_ => SearchText = "");
        BrowseStoreCommand = new RelayCommand(_ => RequestNavigate(new HomePageViewModel()));

        OpenDetailsCommand = new RelayCommand(p =>
        {
            if (p is VnStoreItem card) RequestNavigate(new VnDetailsViewModel(card));
        });
        GetCommand = new AsyncRelayCommand<VnStoreItem?>(card => card == null ? Task.CompletedTask : _cardActions.GetAsync(card));
        // The star on a wishlist card removes it.
        ToggleWishlistCommand = new AsyncRelayCommand<VnStoreItem?>(card =>
            _rows.FirstOrDefault(r => ReferenceEquals(r.Card, card)) is { } row ? RemoveAsync([row]) : Task.CompletedTask);
        ShowTagsCommand = OpenDetailsCommand;
        OpenSourceCommand = new AsyncRelayCommand<SourceLinkRequest?>(OpenSourceAsync);
        OpenInNewTabCommand = new RelayCommand(p => OpenCardPageIn(p, DataModels.OpenTarget.NewTab));
        OpenInNewWindowCommand = new RelayCommand(p => OpenCardPageIn(p, DataModels.OpenTarget.NewWindow));
        _cardActions.Failed += (_, message) => StatusText = message;
    }

    /// <summary>The cards shown: filtered by the search box and "Hide VNs I already have", in the chosen order.</summary>
    public ObservableCollection<WishlistRow> Rows { get; } = [];

    public IReadOnlyList<WishlistSort> Sorts => SortOptions;

    public bool IsLoading
    {
        get => _isLoading;
        private set
        {
            if (_isLoading == value) return;
            _isLoading = value;
            OnPropertyChanged(nameof(IsLoading));
            RaiseStateChanged();
        }
    }

    /// <summary>Filters by title and developer.</summary>
    public string SearchText
    {
        get => _searchText;
        set
        {
            value ??= "";
            if (_searchText == value) return;
            _searchText = value;
            OnPropertyChanged(nameof(SearchText));
            ApplyView();
        }
    }

    public WishlistSort Sort
    {
        get => _sort;
        set
        {
            if (_sort == value) return;
            _sort = value;
            OnPropertyChanged(nameof(Sort));
            ApplyView();
        }
    }

    /// <summary>"Hide VNs I already have": off by default, remembered.</summary>
    public bool HideOwned
    {
        get => _hideOwned;
        set
        {
            if (_hideOwned == value) return;
            _hideOwned = value;
            if (_settings != null) _settings.HideOwnedOnWishlist = value;
            OnPropertyChanged(nameof(HideOwned));
            ApplyView();
        }
    }

    public int TotalCount => _rows.Count;
    public int OwnedCount => _rows.Count(r => r.IsOwned);
    public int SelectedCount => _rows.Count(r => r.IsSelected);

    /// <summary>"12 visual novels · 3 in your library".</summary>
    public string CountText
    {
        get
        {
            var text = TotalCount == 1 ? "1 visual novel" : $"{TotalCount} visual novels";
            return OwnedCount > 0 ? $"{text} · {OwnedCount} in your library" : text;
        }
    }

    public string RemoveSelectedText => SelectedCount > 0 ? $"Remove selected ({SelectedCount})" : "Remove selected";
    public bool HasSelection => SelectedCount > 0;

    /// <summary>Nothing on the wishlist at all: the page points to the store browser.</summary>
    public bool IsEmpty => !IsLoading && _rows.Count == 0;

    /// <summary>Entries exist, but the search or "Hide VNs I already have" leaves none.</summary>
    public bool HasNoMatches => !IsLoading && _rows.Count > 0 && Rows.Count == 0;

    public string NoMatchesText => HideOwned && string.IsNullOrWhiteSpace(SearchText)
        ? "Everything on your wishlist is already in your library."
        : "No visual novels on your wishlist match your search.";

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

    public ICommand SetSortCommand { get; }
    public ICommand RemoveCommand { get; }
    public IAsyncRelayCommand RemoveSelectedCommand { get; }
    public ICommand ClearSelectionCommand { get; }
    public ICommand ClearSearchCommand { get; }
    public ICommand BrowseStoreCommand { get; }

    // IVnCardHost
    public ICommand OpenDetailsCommand { get; }
    public ICommand GetCommand { get; }
    public ICommand ToggleWishlistCommand { get; }
    public ICommand ShowTagsCommand { get; }
    public ICommand OpenSourceCommand { get; }
    public ICommand OpenInNewTabCommand { get; }
    public ICommand OpenInNewWindowCommand { get; }

    public Task LoadSourceImageAsync(VnStoreItem item, SourceLink link) =>
        VnCardActions.LoadSourceImageAsync(link, async () =>
            item.VndbId != null && App.ServiceProvider?.GetService<Services.Catalog.StoreLinkResolver>() is { } resolver
                ? await resolver.ResolveAsync(item.VndbId, link.SiteId)
                : null);

    private void OpenCardPageIn(object? parameter, DataModels.OpenTarget target)
    {
        if (parameter is VnStoreItem { StoreUrl: { Length: > 0 } url }) RequestOpen(DataModels.OpenRequest.ForUrl(url, target));
    }

    // ---------- lifetime (called by the view)

    /// <summary>The page is on screen: follow the wishlist and ownership, and (re)load the entries.</summary>
    public async Task AttachAsync()
    {
        if (!_attached)
        {
            if (_cardActions.Wishlist != null) _cardActions.Wishlist.Changed += OnWishlistChanged;
            if (_ownership != null) _ownership.Changed += OnOwnershipChanged;
            _attached = true;
        }

        await ReloadAsync();
    }

    public void Detach()
    {
        if (!_attached) return;
        if (_cardActions.Wishlist != null) _cardActions.Wishlist.Changed -= OnWishlistChanged;
        if (_ownership != null) _ownership.Changed -= OnOwnershipChanged;
        _attached = false;
    }

    private async void OnWishlistChanged(object? sender, VnKey key)
    {
        try
        {
            await ReloadAsync();
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync($"WishlistViewModel > OnWishlistChanged() :: {ex.Message}");
        }
    }

    private void OnOwnershipChanged(object? sender, EventArgs e)
    {
        RefreshOwnership();
        ApplyView();
    }

    // ---------- loading

    /// <summary>Reads the wishlist and builds a card for each entry (from the catalog when it has the title).</summary>
    public async Task ReloadAsync()
    {
        var reload = ++_reloads;
        var wishlist = _cardActions.Wishlist;
        if (wishlist == null)
        {
            IsLoading = false;
            return;
        }

        try
        {
            var entries = await wishlist.ListAsync();
            var cards = await LoadCardsAsync(entries);
            if (reload != _reloads) return; // a newer reload is under way

            var selected = _rows.Where(r => r.IsSelected).Select(r => r.Entry.Vn).ToHashSet();
            foreach (var row in _rows) row.PropertyChanged -= OnRowChanged;
            _rows.Clear();
            foreach (var entry in entries)
            {
                var card = cards.GetValueOrDefault(entry.Vn.Value) ?? CardFor(entry);
                card.IsOnWishlist = true;
                var row = new WishlistRow(entry, card) { IsSelected = selected.Contains(entry.Vn) };
                row.PropertyChanged += OnRowChanged;
                _rows.Add(row);
            }

            RefreshOwnership();
            StatusText = "";
        }
        catch (Exception ex)
        {
            StatusText = $"Couldn't read your wishlist: {ex.Message}";
        }
        finally
        {
            if (reload == _reloads) IsLoading = false;
        }

        ApplyView();
    }

    // The catalog's card for each entry (keyed by the entry's VnKey), so cards show the art, sources and stats.
    private async Task<Dictionary<string, VnStoreItem>> LoadCardsAsync(IReadOnlyList<WishlistEntry> entries)
    {
        var byKey = new Dictionary<string, VnStoreItem>();
        if (_catalog == null || entries.Count == 0) return byKey;

        var keys = entries.Select(e => (e.Vn.Value, Card: CardKeyOf(e.SourceIds))).Where(k => k.Card != null).ToList();
        try
        {
            var cards = await _catalog.GetCardsAsync(keys.Select(k => k.Card!).ToList());
            var cardsById = cards.GroupBy(c => c.CardKey.Id).ToDictionary(g => g.Key, g => g.First());
            foreach (var (vn, card) in keys)
                if (cardsById.TryGetValue(card!.Id, out var item))
                    byKey[vn] = item;
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync($"WishlistViewModel > LoadCardsAsync() :: {ex.Message}");
        }

        return byKey;
    }

    /// <summary>The catalog card an entry is: its VNDB entry, else its F95zone thread, else its Steam game.</summary>
    public static CatalogCardKey? CardKeyOf(VnSourceIds ids) =>
        !string.IsNullOrWhiteSpace(ids.Vndb) ? CatalogCardKey.Vndb(ids.Vndb.Trim().ToLowerInvariant())
        : ids.F95 is { } thread ? CatalogCardKey.F95(thread)
        : ids.Steam is { } app ? CatalogCardKey.Steam(app)
        : null;

    /// <summary>A card from the entry alone, when the catalog doesn't have the title (yet).</summary>
    public static VnStoreItem CardFor(WishlistEntry entry) => new()
    {
        Title = entry.Title,
        Thumbnail = entry.CoverUrl ?? "",
        VndbId = entry.SourceIds.Vndb,
        F95ThreadId = entry.SourceIds.F95,
        SteamAppId = entry.SourceIds.Steam,
        IsOnWishlist = true
    };

    private void RefreshOwnership()
    {
        if (_ownership == null) return;
        foreach (var row in _rows)
            row.IsOwned = _ownership.GetOwnership(row.Entry.SourceIds).IsOwned ||
                          _ownership.GetOwnership(row.Card.SourceIds).IsOwned;
    }

    private void OnRowChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(WishlistRow.IsSelected)) return;
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(RemoveSelectedText));
        RemoveSelectedCommand.NotifyCanExecuteChanged();
    }

    // ---------- view

    /// <summary>The rows the page shows, given the search, "Hide VNs I already have" and the sort.</summary>
    public static IEnumerable<WishlistRow> Arrange(IEnumerable<WishlistRow> rows, string search, bool hideOwned, string sort)
    {
        var q = search.Trim();
        var shown = rows.Where(r => !hideOwned || !r.IsOwned);
        if (q.Length > 0)
            shown = shown.Where(r => r.Entry.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                                     r.Card.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                                     r.Card.Developer.Contains(q, StringComparison.OrdinalIgnoreCase));
        return sort switch
        {
            "title" => shown.OrderBy(r => r.Entry.Title, StringComparer.CurrentCultureIgnoreCase),
            "owned" => shown.OrderByDescending(r => r.IsOwned).ThenByDescending(r => r.Entry.AddedAt),
            _ => shown.OrderByDescending(r => r.Entry.AddedAt)
        };
    }

    private void ApplyView()
    {
        var target = Arrange(_rows, SearchText, HideOwned, Sort.Value).ToList();
        if (!Rows.SequenceEqual(target))
        {
            Rows.Clear();
            foreach (var row in target) Rows.Add(row);
        }

        RaiseStateChanged();
    }

    private void RaiseStateChanged()
    {
        OnPropertyChanged(nameof(TotalCount));
        OnPropertyChanged(nameof(OwnedCount));
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(RemoveSelectedText));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(HasNoMatches));
        OnPropertyChanged(nameof(NoMatchesText));
        RemoveSelectedCommand.NotifyCanExecuteChanged();
    }

    // ---------- actions (only ever from the user's clicks)

    private async Task RemoveAsync(IReadOnlyList<WishlistRow> rows)
    {
        var wishlist = _cardActions.Wishlist;
        if (wishlist == null || rows.Count == 0) return;
        StatusText = "";
        try
        {
            foreach (var row in rows)
            {
                await wishlist.RemoveAsync(row.Entry.Vn);
                row.Card.IsOnWishlist = false;
            }
        }
        catch (Exception ex)
        {
            StatusText = $"Couldn't remove it: {ex.Message}";
        }

        await ReloadAsync();
    }

    private async Task OpenSourceAsync(SourceLinkRequest? request)
    {
        if (request is not { Item: var card, Link: var link }) return;
        var url = link.Url;
        try
        {
            if (url == null && card.VndbId != null && App.ServiceProvider?.GetService<Services.Catalog.StoreLinkResolver>() is { } resolver)
                url = await resolver.ResolveAsync(card.VndbId, link.SiteId);
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync($"WishlistViewModel > OpenSourceAsync() :: {ex.Message}");
        }

        if (url != null && LinkPolicy.IsAllowed(url) && Uri.TryCreate(url, UriKind.Absolute, out var uri))
            VnCardActions.OpenInBrowser(uri);
        else
            OpenDetailsCommand.Execute(card);
    }
}
