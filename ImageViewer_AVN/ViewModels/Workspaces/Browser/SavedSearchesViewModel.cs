using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using ImageViewer_AVN.DataModels.Browser.Store;
using ImageViewer_AVN.Repos.LocalDB;
using ImageViewer_AVN.Services.Catalog;
using ImageViewer_AVN.View;
using Microsoft.Extensions.DependencyInjection;

namespace ImageViewer_AVN.ViewModels.Workspaces.Browser;

/// <summary>
/// The Searches page: Trending and Popular (the public searches), the user's saved searches, and their search
/// history, with a filter box over all of them. Opening a row shows the home page set to that configuration.
/// <para>
/// Saved searches are public: saving one (which needs a title) publishes it, deleting it withdraws it. History is
/// never shared. Trending and Popular list the public pool from <see cref="ISearchSharingService"/>; until a
/// sharing server exists that pool is the searches saved on this machine.
/// </para>
/// Rendered by SavedSearches.xaml.
/// </summary>
public class SavedSearchesViewModel : WorkspaceViewModel
{
    /// <summary>How far back Trending looks.</summary>
    private static readonly TimeSpan TrendingWindow = TimeSpan.FromDays(7);

    private readonly SavedSearchRepo? _repo;
    private readonly ISearchSharingService? _sharing;
    private List<SearchEntry> _all = [];
    private SearchEntryKind _section = SearchEntryKind.Saved;
    private string _filterText = "";
    private bool _isLoading;
    private string _statusText = "";

    public ObservableCollection<SearchEntry> Entries { get; } = [];

    /// <summary>The list shown: Trending, Popular, Saved (the default) or History.</summary>
    public SearchEntryKind Section
    {
        get => _section;
        set
        {
            if (_section == value) return;
            _section = value;
            OnPropertyChanged(nameof(Section));
            OnPropertyChanged(nameof(IsHistorySection));
            OnPropertyChanged(nameof(SectionHint));
            _ = LoadAsync();
        }
    }

    public bool IsHistorySection => _section == SearchEntryKind.History;

    /// <summary>Filters the rows by name or any chip (tags, sites, sliders, …).</summary>
    public string FilterText
    {
        get => _filterText;
        set
        {
            if (_filterText == value) return;
            _filterText = value;
            OnPropertyChanged(nameof(FilterText));
            ApplyFilter();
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
        }
    }

    /// <summary>Shown when the list is empty (or failed to load).</summary>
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

    public bool IsSharingAvailable => _sharing?.IsAvailable == true;

    /// <summary>Tooltip of the "Public" badge on saved rows.</summary>
    public string PublicBadgeToolTip => IsSharingAvailable
        ? "Shared with other users (title and filters only). Delete it to withdraw it."
        : "Will be shared with other users once sharing is online (title and filters only).";

    /// <summary>One line under the section buttons explaining what the list is.</summary>
    public string SectionHint => _section switch
    {
        SearchEntryKind.Trending => IsSharingAvailable
            ? "Public searches searched most in the last 7 days."
            : "Public searches searched most in the last 7 days. For now these are the searches saved on this device; other users' will join them once sharing is online.",
        SearchEntryKind.Popular => IsSharingAvailable
            ? "Public searches, most searched of all time."
            : "Public searches, most searched of all time. For now these are the searches saved on this device; other users' will join them once sharing is online.",
        SearchEntryKind.Saved => IsSharingAvailable
            ? "Your saved searches. Saved searches are public: other users see their title and filters, never who saved them."
            : "Your saved searches. Saved searches are public: once sharing is online, other users will see their title and filters, never who saved them.",
        _ => "Every search you've made, newest first. History is private to this device."
    };

    public ICommand SetSectionCommand { get; }
    public ICommand OpenCommand { get; }
    /// <summary>Shows the row's title box (saving needs a title).</summary>
    public ICommand SaveCommand { get; }

    /// <summary>Saves (and publishes) the row under the title typed in its title box.</summary>
    public ICommand ConfirmSaveCommand { get; }

    public ICommand CancelSaveCommand { get; }
    public ICommand DeleteCommand { get; }
    public ICommand ClearHistoryCommand { get; }
    public ICommand ClearFilterCommand { get; }

    public SavedSearchesViewModel()
    {
        DisplayName = "Searches";
        SearchString = "";

        _repo = App.ServiceProvider?.GetService<SavedSearchRepo>();
        _sharing = App.ServiceProvider?.GetService<ISearchSharingService>();

        SetSectionCommand = new RelayCommand<object?>(p =>
        {
            if (Enum.TryParse<SearchEntryKind>(p?.ToString(), out var section)) Section = section;
        });
        OpenCommand = new AsyncRelayCommand<SearchEntry?>(OpenAsync);
        SaveCommand = new RelayCommand<SearchEntry?>(BeginSave);
        ConfirmSaveCommand = new AsyncRelayCommand<SearchEntry?>(ConfirmSaveAsync);
        CancelSaveCommand = new RelayCommand<SearchEntry?>(e =>
        {
            if (e != null) e.IsNaming = false;
        });
        DeleteCommand = new AsyncRelayCommand<SearchEntry?>(DeleteAsync);
        ClearHistoryCommand = new AsyncRelayCommand(ClearHistoryAsync);
        ClearFilterCommand = new RelayCommand(() => FilterText = "");
    }

    /// <summary>Called by the view on Loaded: (re)reads the current section, since searches may have been made since.</summary>
    public Task RefreshAsync() => LoadAsync();

    private async Task LoadAsync()
    {
        if (_repo == null) return;
        IsLoading = true;
        try
        {
            var section = _section;
            var savedKeys = await _repo.GetSavedKeysAsync();
            var entries = section switch
            {
                SearchEntryKind.Saved => (await _repo.GetSavedAsync()).Select(s => new SearchEntry
                {
                    Kind = section, Id = s.Id, Config = s.Config, Name = s.Name,
                    Chips = SearchDescriber.Chips(s.Config, CatalogRepoSorts),
                    CountText = s.OpenCount == 1 ? "Opened once" : $"Opened {s.OpenCount} times",
                    WhenText = $"Saved {SearchDescriber.Ago(s.CreatedUtc)}",
                    IsSaved = true
                }).ToList(),
                SearchEntryKind.History => (await _repo.GetHistoryAsync()).Select(h => new SearchEntry
                {
                    Kind = section, Id = h.Id, Config = h.Config,
                    Name = SearchDescriber.Describe(h.Config, CatalogRepoSorts),
                    Chips = SearchDescriber.Chips(h.Config, CatalogRepoSorts),
                    WhenText = SearchDescriber.Ago(h.SearchedUtc),
                    IsSaved = savedKeys.Contains(h.Config.Key)
                }).ToList(),
                _ => (await GetUsageAsync(section == SearchEntryKind.Trending
                        ? DateTime.UtcNow - TrendingWindow
                        : null))
                    .Select(u => new SearchEntry
                    {
                        Kind = section, Config = u.Config,
                        Name = u.Title ?? SearchDescriber.Describe(u.Config, CatalogRepoSorts),
                        Chips = SearchDescriber.Chips(u.Config, CatalogRepoSorts),
                        CountText = u.Count switch
                        {
                            0 => "Not searched yet",
                            1 => "Searched once",
                            _ => $"Searched {u.Count:N0} times"
                        },
                        WhenText = u.Count > 0 ? $"Last {SearchDescriber.Ago(u.LastUtc)}" : "",
                        IsSaved = savedKeys.Contains(u.Config.Key)
                    }).ToList()
            };

            if (section != _section) return; // switched while loading
            _all = entries;
            ApplyFilter();
        }
        catch (Exception ex)
        {
            _all = [];
            Entries.Clear();
            StatusText = "Couldn't read your searches.";
            await Console.Error.WriteLineAsync($"SavedSearchesViewModel > LoadAsync() :: {ex.Message}");
        }
        finally
        {
            IsLoading = false;
        }
    }

    private static IReadOnlyList<VnSortOption> CatalogRepoSorts => CatalogRepo.SortOptions;

    // The public searches (saved searches; this machine's own until sharing is online), by use.
    private async Task<IReadOnlyList<SearchUsage>> GetUsageAsync(DateTime? sinceUtc) =>
        _sharing == null ? [] : await _sharing.GetSharedUsageAsync(sinceUtc, 50);

    private void ApplyFilter()
    {
        var q = FilterText.Trim();
        var rows = q.Length == 0
            ? _all
            : _all.Where(e => e.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                              e.Chips.Any(c => c.Contains(q, StringComparison.OrdinalIgnoreCase))).ToList();

        Entries.Clear();
        foreach (var row in rows) Entries.Add(row);

        StatusText = Entries.Count > 0 ? "" : q.Length > 0 ? "No searches match your filter." : _section switch
        {
            SearchEntryKind.Saved => "No saved searches yet. Use Save search on the home page to keep one.",
            SearchEntryKind.History => "No searches yet. Searches you make on the home page show up here.",
            SearchEntryKind.Trending => "No public search was used in the last 7 days.",
            _ => "No public searches yet. Saved searches are public: save one to see it here."
        };
    }

    // Shows the home page set to the row's configuration, in this tab (Back returns here).
    private async Task OpenAsync(SearchEntry? entry)
    {
        if (entry == null) return;
        RequestNavigate(new HomePageViewModel(entry.Config, entry.Kind == SearchEntryKind.Saved ? entry.Name : null));
        try
        {
            if (_repo != null) await _repo.MarkOpenedAsync(entry.Config);
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync($"SavedSearchesViewModel > OpenAsync() :: {ex.Message}");
        }
    }

    // History / trending / popular row: ask for a title first (one row at a time).
    private void BeginSave(SearchEntry? entry)
    {
        if (entry == null || entry.IsSaved) return;
        foreach (var row in _all) row.IsNaming = false;
        entry.DraftTitle = "";
        entry.IsNaming = true;
    }

    // Saves the row under the typed title and publishes it (saved searches are public).
    private async Task ConfirmSaveAsync(SearchEntry? entry)
    {
        if (entry is not { HasDraftTitle: true } || _repo == null) return;
        var title = entry.DraftTitle.Trim();
        try
        {
            await _repo.SaveAsync(title, entry.Config);
            entry.IsNaming = false;
            foreach (var row in _all.Where(r => r.Config.Key == entry.Config.Key)) row.IsSaved = true;
            if (_sharing != null) await _sharing.PublishAsync(title, entry.Config);
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync($"SavedSearchesViewModel > ConfirmSaveAsync() :: {ex.Message}");
        }
    }

    // Saved rows: removes the saved search (and withdraws it from sharing). History rows: removes the entry.
    private async Task DeleteAsync(SearchEntry? entry)
    {
        if (entry == null || _repo == null) return;
        try
        {
            if (entry.Kind == SearchEntryKind.Saved)
            {
                await _repo.DeleteSavedAsync(entry.Id);
                if (_sharing != null) await _sharing.UnpublishAsync(entry.Config);
            }
            else if (entry.Kind == SearchEntryKind.History)
            {
                await _repo.DeleteHistoryEntryAsync(entry.Id);
            }
            else return;

            _all.Remove(entry);
            Entries.Remove(entry);
            if (Entries.Count == 0) ApplyFilter();
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync($"SavedSearchesViewModel > DeleteAsync() :: {ex.Message}");
        }
    }

    private async Task ClearHistoryAsync()
    {
        if (_repo == null) return;
        try
        {
            await _repo.ClearHistoryAsync();
            await LoadAsync();
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync($"SavedSearchesViewModel > ClearHistoryAsync() :: {ex.Message}");
        }
    }
}
