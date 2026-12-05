using Newtonsoft.Json;

namespace ImageViewer_AVN.DataModels.Browser.Store;

/// <summary>A selected tag in a <see cref="SearchConfig"/>: its id (lowercase name) and display name.</summary>
public record SearchConfigTag(string Id, string Name);

/// <summary>
/// Everything the home page's search and filters are set to, so it can be saved, kept in history and opened again.
/// Stored as JSON; slider positions are stop indexes (see VnStoreBrowserViewModel).
/// </summary>
public record SearchConfig
{
    public string Text { get; init; } = "";
    public List<SearchConfigTag> Tags { get; init; } = [];

    /// <summary>Tags results must not have.</summary>
    public List<SearchConfigTag> ExcludedTags { get; init; } = [];
    public List<string> Sites { get; init; } = [];

    /// <summary>A sort value from CatalogRepo.SortOptions.</summary>
    public string Sort { get; init; } = "best";

    /// <summary>Updated slider: 0 = 7 days … 5 = all time (the default).</summary>
    public int DateRangeIndex { get; init; } = 5;

    /// <summary>Sexual content slider: 0 = Safe (the default), 1 = Both, 2 = NSFW.</summary>
    public int ContentIndex { get; init; }

    public int RatingIndex { get; init; }
    public int EngagementIndex { get; init; }

    /// <summary>
    /// Identity of the configuration, the same however its tags and sites were ordered or capitalised. Used to
    /// count repeats of a search and to save it only once.
    /// </summary>
    [JsonIgnore]
    public string Key => string.Join("|",
        Text.Trim().ToLowerInvariant(),
        string.Join(",", Tags.Select(t => t.Id).OrderBy(id => id, StringComparer.Ordinal)),
        string.Join(",", Sites.OrderBy(s => s, StringComparer.Ordinal)),
        Sort, DateRangeIndex, ContentIndex, RatingIndex, EngagementIndex)
        // Only when there are any, so searches saved before excluded tags existed keep their key.
        + (ExcludedTags.Count == 0
            ? ""
            : "|-" + string.Join(",", ExcludedTags.Select(t => t.Id).OrderBy(id => id, StringComparer.Ordinal)));

    /// <summary>True when nothing differs from a fresh home page (not worth keeping in history).</summary>
    [JsonIgnore]
    public bool IsDefault => Key == new SearchConfig { Sort = Sort }.Key;

    public string ToJson() => JsonConvert.SerializeObject(this);

    public static SearchConfig FromJson(string json) =>
        JsonConvert.DeserializeObject<SearchConfig>(json) ?? new SearchConfig();
}

/// <summary>Which list a <see cref="SearchEntry"/> came from on the Searches page.</summary>
public enum SearchEntryKind
{
    Trending,
    Popular,
    Saved,
    History
}

/// <summary>A row on the Searches page: a saved search, a history entry, or a trending / popular configuration.</summary>
public class SearchEntry : ObservableObject
{
    private bool _isSaved;
    private bool _isNaming;
    private string _draftTitle = "";

    public required SearchEntryKind Kind { get; init; }

    /// <summary>Row id in SavedSearches (saved) or SearchHistory (history); 0 for trending / popular.</summary>
    public long Id { get; init; }

    public required SearchConfig Config { get; init; }

    /// <summary>The saved name; for other rows, a short description of the configuration.</summary>
    public required string Name { get; init; }

    /// <summary>The filters as short chips ("Tag: Romance", "Rating 7.0+", …).</summary>
    public required IReadOnlyList<string> Chips { get; init; }

    /// <summary>"Searched 12 times", "Opened 3 times", …</summary>
    public string CountText { get; init; } = "";

    /// <summary>"2 hours ago", "Mar 4", …</summary>
    public string WhenText { get; init; } = "";

    /// <summary>True while the row shows the title box for saving it (a title is required to save).</summary>
    public bool IsNaming
    {
        get => _isNaming;
        set => SetProperty(ref _isNaming, value);
    }

    /// <summary>The title being typed while <see cref="IsNaming"/>.</summary>
    public string DraftTitle
    {
        get => _draftTitle;
        set
        {
            if (SetProperty(ref _draftTitle, value)) OnPropertyChanged(nameof(HasDraftTitle));
        }
    }

    public bool HasDraftTitle => !string.IsNullOrWhiteSpace(_draftTitle);

    /// <summary>Whether this configuration is on the user's saved list.</summary>
    public bool IsSaved
    {
        get => _isSaved;
        set => SetProperty(ref _isSaved, value);
    }

    public bool IsSavedRow => Kind == SearchEntryKind.Saved;
    public bool IsHistoryRow => Kind == SearchEntryKind.History;
}

/// <summary>
/// A public (saved) configuration with how often it was searched, for the Trending and Popular lists.
/// <see cref="Title"/> is the title it was saved under.
/// </summary>
public record SearchUsage(SearchConfig Config, int Count, DateTime LastUtc, string? Title = null);

/// <summary>A row of the SavedSearches table.</summary>
public record SavedSearch(long Id, string Name, SearchConfig Config, DateTime CreatedUtc, DateTime? LastOpenedUtc,
    int OpenCount);

/// <summary>A row of the SearchHistory table.</summary>
public record SearchHistoryEntry(long Id, SearchConfig Config, DateTime SearchedUtc);
