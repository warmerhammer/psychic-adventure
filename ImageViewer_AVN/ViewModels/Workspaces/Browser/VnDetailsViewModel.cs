using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using ImageViewer_AVN.DataModels;
using ImageViewer_AVN.DataModels.Browser.Store;
using ImageViewer_AVN.DataModels.Library;
using ImageViewer_AVN.Interfaces.Library;
using ImageViewer_AVN.Repos.LocalDB;
using ImageViewer_AVN.Services.Catalog;
using ImageViewer_AVN.Services.Library;
using ImageViewer_AVN.View;
using Microsoft.Extensions.DependencyInjection;
using Icon = FluentIcons.Common.Icon;
using RelayCommand = ImageViewer_AVN.Commands.RelayCommand;

namespace ImageViewer_AVN.ViewModels.Workspaces.Browser;

/// <summary>One allowed link in the details page's Sources list.</summary>
public sealed record VnSourceRow(string Label, string Host, Icon Icon, Uri Url, bool IsOfficial)
{
    public string ToolTip => $"Open {Url.AbsoluteUri} in your browser";
}

/// <summary>One of the five rating stars; filled up to the user's rating.</summary>
public sealed record VnRatingStar(int Value, bool IsFilled)
{
    public string ToolTip => Value == 1 ? "1 star" : $"{Value} stars";
}

/// <summary>A review in the details page's list.</summary>
public sealed record VnReviewRow(string Author, int Rating, string Text, bool IsSample, DateTimeOffset CreatedAt)
{
    public string Stars => new string('★', Rating) + new string('☆', IReviewService.MaxRating - Rating);
    public string DateText => CreatedAt.LocalDateTime.ToString("MMM d, yyyy");
}

/// <summary>
/// A visual novel's details page, opened from a card (<c>VnCard</c>) in the same tab: header, Sources (every link
/// <see cref="LinkPolicy"/> allows, official first), wishlist toggle, ownership and Play, the user's own 1–5 rating and
/// notes (autosaved), reviews (sample data for now), and similar visual novels. Rendered by VnDetailsPage.xaml.
/// </summary>
/// <remarks>Services come from the app's container; any that are missing just leave their section empty.</remarks>
public sealed class VnDetailsViewModel : WorkspaceViewModel, IVnCardHost
{
    private static readonly TimeSpan NotesSaveDelay = TimeSpan.FromMilliseconds(600);

    private readonly VnCardActions _cardActions = new();
    private readonly CatalogRepo? _catalog;
    private readonly VnLinks? _links;
    private readonly StoreLinkResolver? _storeLinks;
    private readonly IReviewService? _reviews;
    private readonly IRecommendationService? _recommendations;
    private readonly IVnOwnershipService? _ownership;
    private readonly LibraryService? _library;
    private readonly IVnLauncher? _launcher;

    private bool _loaded;
    private bool _attached;
    private VnOwnership _owned = VnOwnership.None;
    private int? _rating;
    private string _notes = "";
    private bool _notesLoaded;
    private CancellationTokenSource? _notesSave;
    private string _notesStatus = "";
    private string _statusText = "";
    private bool _isLoadingSources = true;
    private bool _isLoadingSimilar = true;

    public VnDetailsViewModel(VnStoreItem item)
    {
        Item = item;
        DisplayName = item.Title;

        var services = App.ServiceProvider;
        _catalog = services?.GetService<CatalogRepo>();
        _links = services?.GetService<VnLinks>();
        _storeLinks = services?.GetService<StoreLinkResolver>();
        _reviews = services?.GetService<IReviewService>();
        _recommendations = services?.GetService<IRecommendationService>();
        _ownership = services?.GetService<IVnOwnershipService>();
        _library = services?.GetService<LibraryService>();
        _launcher = services?.GetService<IVnLauncher>();

        foreach (var tag in item.Tags) Tags.Add(tag);
        RebuildStars();

        ToggleItemWishlistCommand = new AsyncRelayCommand(ToggleItemWishlistAsync);
        PlayCommand = new AsyncRelayCommand(PlayAsync, () => IsOwned);
        SetRatingCommand = new AsyncRelayCommand<VnRatingStar?>(SetRatingAsync);
        ClearRatingCommand = new AsyncRelayCommand(() => SaveRatingAsync(null));
        OpenLinkCommand = new RelayCommand(p =>
        {
            if (p is VnSourceRow row) VnCardActions.OpenInBrowser(row.Url);
        });

        OpenDetailsCommand = new RelayCommand(p =>
        {
            if (p is VnStoreItem other) RequestNavigate(new VnDetailsViewModel(other));
        });
        GetCommand = new AsyncRelayCommand<VnStoreItem?>(i => i == null ? Task.CompletedTask : _cardActions.GetAsync(i));
        ToggleWishlistCommand = new AsyncRelayCommand<VnStoreItem?>(ToggleCardWishlistAsync);
        ShowTagsCommand = OpenDetailsCommand; // a similar card's "…" opens its page, which lists every tag
        OpenSourceCommand = new AsyncRelayCommand<SourceLinkRequest?>(OpenCardSourceAsync);
        OpenInNewTabCommand = new RelayCommand(p => OpenCardPageIn(p, OpenTarget.NewTab));
        OpenInNewWindowCommand = new RelayCommand(p => OpenCardPageIn(p, OpenTarget.NewWindow));

        _cardActions.Failed += (_, message) => StatusText = message;
        Item.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(VnStoreItem.IsOnWishlist)) return;
            OnPropertyChanged(nameof(IsOnWishlist));
            OnPropertyChanged(nameof(WishlistText));
        };
    }

    /// <summary>The card this page was opened from (shared, so a wishlist change shows on it when going back).</summary>
    public VnStoreItem Item { get; }

    // ---------- header

    /// <summary>The portrait cover when the catalog has one, else the wide art.</summary>
    public string Cover => string.IsNullOrEmpty(Item.Thumbnail) ? Item.GridImage : Item.Thumbnail;

    /// <summary>"Released Mar 3, 2024 · v0.12.2", or what of it is known.</summary>
    public string ReleaseText => string.Join(" · ", new[]
    {
        string.IsNullOrEmpty(Item.DateText) ? "" : $"{Item.DateLabel} {Item.DateText}",
        Item.Version
    }.Where(s => !string.IsNullOrWhiteSpace(s)));

    /// <summary>Every tag (VNDB's spoiler-free tags, then F95zone's and Steam's).</summary>
    public ObservableCollection<string> Tags { get; } = [];

    /// <summary>A message about the last action that failed (empty when none).</summary>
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

    // ---------- sources

    public ObservableCollection<VnSourceRow> Sources { get; } = [];

    public bool IsLoadingSources
    {
        get => _isLoadingSources;
        private set
        {
            if (_isLoadingSources == value) return;
            _isLoadingSources = value;
            OnPropertyChanged(nameof(IsLoadingSources));
            OnPropertyChanged(nameof(HasNoSources));
        }
    }

    public bool HasNoSources => !IsLoadingSources && Sources.Count == 0;

    /// <summary>Opens a <see cref="VnSourceRow"/> in the default browser.</summary>
    public ICommand OpenLinkCommand { get; }

    // ---------- wishlist and library

    public bool IsOnWishlist => Item.IsOnWishlist;
    public string WishlistText => Item.IsOnWishlist ? "On Wishlist ✓" : "Add to Wishlist";
    public bool CanWishlist => Item.Key != null && _cardActions.Wishlist != null;

    /// <summary>"Add to Wishlist" ⇄ "On Wishlist ✓".</summary>
    public ICommand ToggleItemWishlistCommand { get; }

    public bool IsOwned => _owned.IsOwned;

    /// <summary>"In your library (Favorites, Steam)".</summary>
    public string OwnedText => _owned.IsOwned ? $"In your library ({string.Join(", ", _owned.Locations)})" : "";

    public IAsyncRelayCommand PlayCommand { get; }

    // ---------- the user's rating and notes

    /// <summary>False when the title has no id to store a rating, notes or reviews under.</summary>
    public bool HasPersonalSection => Item.Key != null && _reviews != null;

    public ObservableCollection<VnRatingStar> RatingStars { get; } = [];

    public int? Rating
    {
        get => _rating;
        private set
        {
            if (_rating == value) return;
            _rating = value;
            OnPropertyChanged(nameof(Rating));
            OnPropertyChanged(nameof(RatingText));
            OnPropertyChanged(nameof(HasRating));
            RebuildStars();
        }
    }

    public bool HasRating => Rating != null;
    public string RatingText => Rating is { } r ? $"Your rating: {r} / {IReviewService.MaxRating}" : "Not rated yet";

    /// <summary>Clicking a star sets that rating; clicking the current rating's star clears it.</summary>
    public ICommand SetRatingCommand { get; }

    public ICommand ClearRatingCommand { get; }

    /// <summary>Private notes, saved shortly after typing stops.</summary>
    public string Notes
    {
        get => _notes;
        set
        {
            value ??= "";
            if (_notes == value) return;
            _notes = value;
            OnPropertyChanged(nameof(Notes));
            if (_notesLoaded) ScheduleNotesSave();
        }
    }

    /// <summary>"Saving…", "Saved", or why saving failed.</summary>
    public string NotesStatus
    {
        get => _notesStatus;
        private set
        {
            if (_notesStatus == value) return;
            _notesStatus = value;
            OnPropertyChanged(nameof(NotesStatus));
        }
    }

    public ObservableCollection<VnReviewRow> Reviews { get; } = [];
    public bool HasSampleReviews => Reviews.Any(r => r.IsSample);

    // ---------- similar visual novels

    public ObservableCollection<VnStoreItem> Similar { get; } = [];

    public bool IsLoadingSimilar
    {
        get => _isLoadingSimilar;
        private set
        {
            if (_isLoadingSimilar == value) return;
            _isLoadingSimilar = value;
            OnPropertyChanged(nameof(IsLoadingSimilar));
            OnPropertyChanged(nameof(HasNoSimilar));
        }
    }

    public bool HasNoSimilar => !IsLoadingSimilar && Similar.Count == 0;

    // ---------- IVnCardHost (the similar cards)

    public ICommand OpenDetailsCommand { get; }
    public ICommand GetCommand { get; }
    public ICommand ToggleWishlistCommand { get; }
    public ICommand ShowTagsCommand { get; }
    public ICommand OpenSourceCommand { get; }
    public ICommand OpenInNewTabCommand { get; }
    public ICommand OpenInNewWindowCommand { get; }

    public Task LoadSourceImageAsync(VnStoreItem item, SourceLink link) =>
        VnCardActions.LoadSourceImageAsync(link, async () =>
            item.VndbId != null && _storeLinks != null ? await _storeLinks.ResolveAsync(item.VndbId, link.SiteId) : null);

    private void OpenCardPageIn(object? parameter, OpenTarget target)
    {
        if (parameter is VnStoreItem { StoreUrl: { Length: > 0 } url }) RequestOpen(OpenRequest.ForUrl(url, target));
    }

    // ---------- lifetime (called by the view)

    /// <summary>The page is on screen: follow ownership changes, and load everything the first time.</summary>
    public async Task AttachAsync()
    {
        if (!_attached && _ownership != null)
        {
            _ownership.Changed += OnOwnershipChanged;
            _attached = true;
        }

        RefreshOwnership();
        if (_loaded) return;
        _loaded = true;
        await Task.WhenAll(LoadTagsAsync(), LoadSourcesAsync(), LoadPersonalAsync(), LoadSimilarAsync(),
            _cardActions.MarkWishlistedAsync([Item]));
    }

    /// <summary>The page left the screen: stop following changes and save notes still waiting to be saved.</summary>
    public async Task DetachAsync()
    {
        if (_attached && _ownership != null) _ownership.Changed -= OnOwnershipChanged;
        _attached = false;
        if (_notesSave != null)
        {
            await _notesSave.CancelAsync();
            await SaveNotesAsync(CancellationToken.None);
        }
    }

    private void OnOwnershipChanged(object? sender, EventArgs e) => RefreshOwnership();

    private void RefreshOwnership()
    {
        _owned = _ownership?.GetOwnership(Item.SourceIds) ?? VnOwnership.None;
        OnPropertyChanged(nameof(IsOwned));
        OnPropertyChanged(nameof(OwnedText));
        PlayCommand.NotifyCanExecuteChanged();
    }

    // ---------- loading

    private async Task LoadTagsAsync()
    {
        if (_catalog == null) return;
        try
        {
            var all = await _catalog.GetAllTagsAsync(Item.CardKey);
            if (all.Count == 0) return;
            Tags.Clear();
            foreach (var tag in all) Tags.Add(tag);
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync($"VnDetailsViewModel > LoadTagsAsync() :: {ex.Message}");
        }
    }

    private async Task LoadSourcesAsync()
    {
        try
        {
            var links = _links ?? new VnLinks(null);
            foreach (var link in await links.AllAsync(Item.LinkSource))
                if (link is { IsAllowed: true, Normalized: { } url, Kind: { } kind })
                    Sources.Add(ToRow(url, kind));
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync($"VnDetailsViewModel > LoadSourcesAsync() :: {ex.Message}");
        }
        finally
        {
            IsLoadingSources = false;
        }
    }

    /// <summary>A Sources row: a label and icon for the kind of page.</summary>
    public static VnSourceRow ToRow(Uri url, LinkKind kind)
    {
        var host = url.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? url.Host[4..] : url.Host;
        var (label, icon) = kind switch
        {
            LinkKind.Steam => ("Steam", Icon.Games),
            LinkKind.Itch => ("itch.io", Icon.Games),
            LinkKind.Patreon => ("Patreon", Icon.PeopleCommunity),
            LinkKind.SubscribeStar => ("SubscribeStar", Icon.PeopleCommunity),
            LinkKind.DeveloperSite => ("Developer's site", Icon.Globe),
            LinkKind.Store => (host, Icon.ShoppingBag),
            LinkKind.F95Thread => ("F95zone thread", Icon.Chat),
            LinkKind.Reference => ("VNDB", Icon.BookOpen),
            _ => (host, Icon.Link)
        };
        return new VnSourceRow(label, host, icon, url, kind <= LinkKind.DeveloperSite);
    }

    private async Task LoadPersonalAsync()
    {
        if (_reviews == null || Item.Key is not { } key) return;
        try
        {
            var personal = await _reviews.GetPersonalAsync(key);
            _rating = personal.Rating;
            _notes = personal.Notes;
            OnPropertyChanged(nameof(Rating));
            OnPropertyChanged(nameof(RatingText));
            OnPropertyChanged(nameof(HasRating));
            OnPropertyChanged(nameof(Notes));
            RebuildStars();

            foreach (var review in await _reviews.ListReviewsAsync(key))
                Reviews.Add(new VnReviewRow(review.Author, review.Rating, review.Text, review.IsSample, review.CreatedAt));
            OnPropertyChanged(nameof(HasSampleReviews));
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync($"VnDetailsViewModel > LoadPersonalAsync() :: {ex.Message}");
        }
        finally
        {
            _notesLoaded = true; // only edits after this point are saved
        }
    }

    private async Task LoadSimilarAsync()
    {
        try
        {
            if (_recommendations == null || _catalog == null) return;
            var similar = await _recommendations.SimilarAsync(Item.CardKey);
            var cards = await _catalog.GetCardsAsync(similar.Select(s => s.Key).ToList());
            await _cardActions.MarkWishlistedAsync(cards);
            foreach (var card in cards) Similar.Add(card);
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync($"VnDetailsViewModel > LoadSimilarAsync() :: {ex.Message}");
        }
        finally
        {
            IsLoadingSimilar = false;
        }
    }

    // ---------- actions

    private async Task ToggleItemWishlistAsync()
    {
        StatusText = "";
        await _cardActions.ToggleWishlistAsync(Item);
    }

    private async Task ToggleCardWishlistAsync(VnStoreItem? card)
    {
        if (card == null) return;
        StatusText = "";
        await _cardActions.ToggleWishlistAsync(card);
    }

    // Plays the local copy when there is one, else the installed Steam app. Only ever from the user's click.
    private async Task PlayAsync()
    {
        StatusText = "";
        try
        {
            if (_launcher == null) return;
            if (_owned.LocalEntryId is { } id && _library?.FindEntry(id) is { } entry)
                await _launcher.LaunchAsync(entry);
            else if (_owned.InstalledSteamAppId is { } app)
                await _launcher.LaunchSteamAppAsync(app);
        }
        catch (Exception ex)
        {
            StatusText = $"Couldn't start it: {ex.Message}";
        }
    }

    private Task SetRatingAsync(VnRatingStar? star) =>
        star == null ? Task.CompletedTask : SaveRatingAsync(star.Value == Rating ? null : star.Value);

    private async Task SaveRatingAsync(int? rating)
    {
        if (_reviews == null || Item.Key is not { } key) return;
        var previous = Rating;
        Rating = rating;
        try
        {
            await _reviews.SetRatingAsync(key, rating);
        }
        catch (Exception ex)
        {
            Rating = previous;
            StatusText = $"Couldn't save your rating: {ex.Message}";
        }
    }

    private void RebuildStars()
    {
        RatingStars.Clear();
        for (var v = IReviewService.MinRating; v <= IReviewService.MaxRating; v++)
            RatingStars.Add(new VnRatingStar(v, Rating >= v));
    }

    private async void ScheduleNotesSave()
    {
        _notesSave?.Cancel();
        var cts = _notesSave = new CancellationTokenSource();
        NotesStatus = "Saving…";
        try
        {
            await Task.Delay(NotesSaveDelay, cts.Token);
            await SaveNotesAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            // more typing (or the page closed and saved already)
        }
    }

    private async Task SaveNotesAsync(CancellationToken ct)
    {
        if (_reviews == null || Item.Key is not { } key) return;
        try
        {
            await _reviews.SetNotesAsync(key, Notes, ct);
            NotesStatus = "Saved";
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            NotesStatus = $"Couldn't save: {ex.Message}";
        }
        finally
        {
            if (!ct.IsCancellationRequested) _notesSave = null;
        }
    }

    // A similar card's site link: open its page in the browser, if the link policy allows it; else that card's page.
    private async Task OpenCardSourceAsync(SourceLinkRequest? request)
    {
        if (request is not { Item: var card, Link: var link }) return;
        string? url = link.Url;
        try
        {
            if (url == null && card.VndbId != null && _storeLinks != null)
                url = await _storeLinks.ResolveAsync(card.VndbId, link.SiteId);
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync($"VnDetailsViewModel > OpenCardSourceAsync() :: {ex.Message}");
        }

        if (url != null && LinkPolicy.IsAllowed(url) && Uri.TryCreate(url, UriKind.Absolute, out var uri))
            VnCardActions.OpenInBrowser(uri);
        else if (OpenDetailsCommand.CanExecute(card))
            OpenDetailsCommand.Execute(card);
    }
}
