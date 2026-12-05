using System.Collections.ObjectModel;
using System.Windows.Input;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ImageViewer_AVN.DataModels.Browser.Store;
using ImageViewer_AVN.DataModels.Library;
using ImageViewer_AVN.Repos.LocalDB;
using ImageViewer_AVN.Services.Import;
using ImageViewer_AVN.Services.Library;
using ImageViewer_AVN.View;
using Microsoft.Extensions.DependencyInjection;
using RelayCommand = ImageViewer_AVN.Commands.RelayCommand;

namespace ImageViewer_AVN.ViewModels.Workspaces.Browser;

/// <summary>
/// Lets the user choose which visual novel something is ("Change" on an Import Manager match, "Link to a title…").
/// Returns null when the user cancels. Replaceable in tests.
/// </summary>
public interface IVnTitlePicker
{
    /// <param name="heading">What is being linked, e.g. the archive's file name.</param>
    /// <param name="initialQuery">The search the picker starts with.</param>
    TitleMatch? Pick(string heading, string initialQuery);
}

/// <summary>
/// The title picker's view model: a search box, the matching wishlist entries ("From your wishlist") and catalog
/// titles, as shared visual novel cards. Clicking a card picks it; nothing is linked until the caller applies it.
/// </summary>
public sealed class VnTitlePickerViewModel : ObservableObject, IVnCardHost
{
    private const int CatalogPageSize = 24;

    private readonly CatalogRepo? _catalog;
    private readonly ICatalogTitleSearch? _titleSearch;
    private readonly VnCardActions _cardActions;
    private readonly DispatcherTimer? _debounce;
    private readonly Dictionary<VnStoreItem, WishlistEntry> _wishlistCards = [];
    private IReadOnlyList<WishlistEntry> _wishlist = [];
    private int _searches;
    private string _searchText;
    private bool _isSearching;
    private string _statusText = "";

    public VnTitlePickerViewModel(string heading, string initialQuery)
    {
        var services = App.ServiceProvider;
        _catalog = services?.GetService<CatalogRepo>();
        _titleSearch = services?.GetService<ICatalogTitleSearch>();
        _cardActions = new VnCardActions();
        Heading = heading;
        _searchText = initialQuery;

        if (Dispatcher.FromThread(Thread.CurrentThread) != null)
        {
            _debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            _debounce.Tick += (_, _) =>
            {
                _debounce.Stop();
                _ = SearchAsync();
            };
        }

        OpenDetailsCommand = new RelayCommand(p => Choose(p as VnStoreItem));
        GetCommand = new AsyncRelayCommand<VnStoreItem?>(item => item == null ? Task.CompletedTask : _cardActions.GetAsync(item));
        ToggleWishlistCommand = new RelayCommand(p => Choose(p as VnStoreItem)); // the star picks the card too
        ShowTagsCommand = new RelayCommand(p => Choose(p as VnStoreItem));
        OpenSourceCommand = new RelayCommand(p =>
        {
            if (p is SourceLinkRequest { Link.Url: { } url } && Uri.TryCreate(url, UriKind.Absolute, out var uri))
                VnCardActions.OpenInBrowser(uri);
        });
        // A dialog has no tabs: a card's "open its page" (menu, middle-click) goes to the default browser, like its site
        // links, so it never picks the card.
        OpenInNewTabCommand = new RelayCommand(OpenCardPageInBrowser);
        OpenInNewWindowCommand = OpenInNewTabCommand;
        CancelCommand = new RelayCommand(_ => Close(null));
        ClearSearchCommand = new RelayCommand(_ => SearchText = "");
    }

    public string Heading { get; }

    public ObservableCollection<VnStoreItem> WishlistResults { get; } = [];
    public ObservableCollection<VnStoreItem> CatalogResults { get; } = [];

    public bool HasWishlistResults => WishlistResults.Count > 0;
    public bool HasCatalogResults => CatalogResults.Count > 0;
    public bool HasNoResults => !_isSearching && WishlistResults.Count == 0 && CatalogResults.Count == 0;

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (!SetProperty(ref _searchText, value)) return;
            if (_debounce == null) return;
            _debounce.Stop();
            _debounce.Start();
        }
    }

    public bool IsSearching
    {
        get => _isSearching;
        private set
        {
            if (SetProperty(ref _isSearching, value)) OnPropertyChanged(nameof(HasNoResults));
        }
    }

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    /// <summary>The title the user clicked, once they have.</summary>
    public TitleMatch? Result { get; private set; }

    /// <summary>Raised when the picker should close (a title was picked, or Cancel).</summary>
    public event EventHandler? CloseRequested;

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

    private static void OpenCardPageInBrowser(object? parameter)
    {
        if (parameter is VnStoreItem { StoreUrl: { Length: > 0 } url } && LinkPolicy.IsAllowed(url)
            && Uri.TryCreate(url, UriKind.Absolute, out var uri))
            VnCardActions.OpenInBrowser(uri);
    }
    public ICommand CancelCommand { get; }
    public ICommand ClearSearchCommand { get; }

    /// <summary>Reads the wishlist once and runs the first search.</summary>
    public async Task LoadAsync()
    {
        try
        {
            if (_cardActions.Wishlist != null) _wishlist = await _cardActions.Wishlist.ListAsync();
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync($"VnTitlePickerViewModel > LoadAsync() :: {ex.Message}");
        }

        await SearchAsync();
    }

    /// <summary>Wishlist entries for a search, best first; all of them when the search is empty.</summary>
    public static IEnumerable<WishlistEntry> FilterWishlist(IEnumerable<WishlistEntry> entries, string search)
    {
        var text = search.Trim();
        if (text.Length == 0) return entries.OrderBy(e => e.Title, StringComparer.OrdinalIgnoreCase);

        var tokens = DownloadNames.Tokens(text);
        return entries
            .Select(e => (Entry: e, Score: e.Title.Contains(text, StringComparison.OrdinalIgnoreCase)
                ? 1
                : tokens.Count == 0 ? 0 : TitleSimilarity.Score(tokens, e.Title)))
            .Where(x => x.Score >= 0.5)
            .OrderByDescending(x => x.Score).ThenBy(x => x.Entry.Title, StringComparer.OrdinalIgnoreCase)
            .Select(x => x.Entry);
    }

    /// <summary>The match a picked card stands for: its wishlist entry if it came from there, else the catalog title.</summary>
    public static TitleMatch? MatchFor(VnStoreItem card, WishlistEntry? entry)
    {
        if (entry != null)
        {
            var ids = entry.SourceIds;
            var merged = new VnSourceIds
            {
                Vndb = ids.Vndb ?? card.VndbId,
                Steam = ids.Steam ?? card.SteamAppId,
                Itch = ids.Itch,
                F95 = ids.F95 ?? card.F95ThreadId,
                Extra = ids.Extra
            };
            return new TitleMatch(entry.Vn, entry.Title, merged, MatchSource.Wishlist);
        }

        return card.Key is { } key && !string.IsNullOrWhiteSpace(card.Title)
            ? new TitleMatch(key, card.Title, card.SourceIds, MatchSource.Catalog)
            : null;
    }

    private void Choose(VnStoreItem? card)
    {
        if (card == null) return;
        var match = MatchFor(card, _wishlistCards.GetValueOrDefault(card));
        if (match == null)
        {
            StatusText = $"“{card.Title}” has no VNDB, F95zone or Steam id to link to.";
            return;
        }

        Close(match);
    }

    private void Close(TitleMatch? result)
    {
        _debounce?.Stop();
        Result = result;
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    private async Task SearchAsync()
    {
        var search = ++_searches;
        var text = SearchText.Trim();
        IsSearching = true;
        StatusText = "";
        try
        {
            var entries = FilterWishlist(_wishlist, text).Take(12).ToList();
            var wishlistCards = await CardsForAsync(entries);
            var catalogCards = text.Length == 0 ? [] : await SearchCatalogAsync(text);
            if (search != _searches) return; // a newer search is under way

            _wishlistCards.Clear();
            WishlistResults.Clear();
            foreach (var (entry, card) in wishlistCards)
            {
                card.IsOnWishlist = true;
                _wishlistCards[card] = entry;
                WishlistResults.Add(card);
            }

            // A title already listed under the wishlist isn't repeated.
            var shown = wishlistCards.Select(w => w.Card.CardKey.Id).ToHashSet();
            CatalogResults.Clear();
            foreach (var card in catalogCards.Where(c => shown.Add(c.CardKey.Id))) CatalogResults.Add(card);
            await _cardActions.MarkWishlistedAsync(CatalogResults);
        }
        catch (Exception ex)
        {
            if (search == _searches) StatusText = $"Couldn't search: {ex.Message}";
        }
        finally
        {
            if (search == _searches)
            {
                IsSearching = false;
                OnPropertyChanged(nameof(HasWishlistResults));
                OnPropertyChanged(nameof(HasCatalogResults));
                OnPropertyChanged(nameof(HasNoResults));
            }
        }
    }

    // The catalog's card for each wishlist entry, or one built from the entry.
    private async Task<List<(WishlistEntry Entry, VnStoreItem Card)>> CardsForAsync(IReadOnlyList<WishlistEntry> entries)
    {
        var cardsById = new Dictionary<string, VnStoreItem>();
        var keys = entries.Select(e => WishlistViewModel.CardKeyOf(e.SourceIds)).OfType<CatalogCardKey>().ToList();
        if (_catalog != null && keys.Count > 0)
            foreach (var card in await _catalog.GetCardsAsync(keys))
                cardsById.TryAdd(card.CardKey.Id, card);

        return entries.Select(e =>
            (e, WishlistViewModel.CardKeyOf(e.SourceIds) is { } k && cardsById.TryGetValue(k.Id, out var card)
                ? card
                : WishlistViewModel.CardFor(e))).ToList();
    }

    // The catalog's own search first (title, original title, developer); when it finds nothing, the same word search
    // the Import Manager's suggestions use, so a run-together file name ("BeingADik") still finds the title.
    private async Task<IReadOnlyList<VnStoreItem>> SearchCatalogAsync(string text)
    {
        if (_catalog == null) return [];
        var page = await _catalog.SearchAsync(new CatalogQuery(text, [], [], "best", 0, CatalogPageSize));
        if (page.Items.Count > 0 || _titleSearch == null) return page.Items;

        var tokens = DownloadNames.Tokens(text);
        if (tokens.Count == 0) return [];
        var keys = (await _titleSearch.FindAsync(tokens))
            .Select(t => (Title: t, Score: t.OtherTitles.Prepend(t.Title).Max(x => TitleSimilarity.Score(tokens, x))))
            .Where(x => x.Score >= 0.5)
            .OrderByDescending(x => x.Score)
            .Select(x => WishlistViewModel.CardKeyOf(x.Title.SourceIds))
            .OfType<CatalogCardKey>()
            .DistinctBy(k => k.Id)
            .Take(CatalogPageSize)
            .ToList();
        if (keys.Count == 0) return [];

        // Keep the score order.
        var cards = (await _catalog.GetCardsAsync(keys)).GroupBy(c => c.CardKey.Id).ToDictionary(g => g.Key, g => g.First());
        return keys.Select(k => cards.GetValueOrDefault(k.Id)).OfType<VnStoreItem>().ToList();
    }
}
