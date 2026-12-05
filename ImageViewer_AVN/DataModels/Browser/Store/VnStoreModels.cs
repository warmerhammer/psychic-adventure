namespace ImageViewer_AVN.DataModels.Browser.Store;

/// <summary>
/// Display model for one visual novel card (<c>VnCard</c>): the home page catalog, similar visual novels on the details
/// page, and later the wishlist and search pickers.
/// </summary>
public class VnStoreItem : ObservableObject
{
    private bool _isOnWishlist;

    /// <summary>Whether the title is on the user's wishlist (toggled from the card or the details page).</summary>
    public bool IsOnWishlist
    {
        get => _isOnWishlist;
        set => SetProperty(ref _isOnWishlist, value);
    }

    public string Title { get; init; } = "";
    public string Description { get; init; } = "";
    public string Developer { get; init; } = "";
    public string Thumbnail { get; init; } = "";

    /// <summary>Landscape art for the 16:9 grid cards. Stores without one leave it empty.</summary>
    public string WideThumbnail { get; init; } = "";

    /// <summary>The image shown on grid cards: <see cref="WideThumbnail"/>, else <see cref="Thumbnail"/>.</summary>
    public string GridImage => string.IsNullOrEmpty(WideThumbnail) ? Thumbnail : WideThumbnail;

    public string Price { get; init; } = "";

    /// <summary>Version / build label shown in the card corner (e.g. F95zone "v0.12.2").</summary>
    public string Version { get; init; } = "";

    /// <summary>Short score next to the like icon, e.g. "92%" or "4.7". Hidden when empty.</summary>
    public string ScoreText { get; init; } = "";

    /// <summary>Text after the score, e.g. "Very Positive" or "13,246 likes".</summary>
    public string ScoreLabel { get; init; } = "";

    /// <summary>Longer review line for list mode, e.g. "Very Positive (1,234 reviews)".</summary>
    public string ReviewSummary { get; init; } = "";

    /// <summary>Rating stat: the store score, or 0 as a placeholder when the store gives none.</summary>
    public string RatingText => string.IsNullOrEmpty(ScoreText) ? "0" : ScoreText;

    /// <summary>The score as a number for ranking ("92%" → 92, "4.5" → 4.5); 0 when there is none.</summary>
    public double ScoreValue =>
        double.TryParse(ScoreText.TrimEnd('%'), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.CurrentCulture, out var v) ? v : 0;

    /// <summary>Tooltip for the rating stat, e.g. "Very Positive (1,234 reviews)".</summary>
    public string RatingTooltip => string.IsNullOrEmpty(ReviewSummary) ? "No rating yet" : ReviewSummary;

    /// <summary>Total votes, reviews and likes across the sites carrying the title (VNDB, Steam, F95zone).</summary>
    public long Engagement { get; init; }
    public string EngagementText => Engagement.ToString("N0");

    /// <summary>Short form for the grid cards, e.g. "12.3K".</summary>
    public string EngagementShortText => ToShort(Engagement);

    /// <summary>Tooltip for the engagement stat, e.g. "350 VNDB votes · 873 Steam reviews · 221 F95zone likes".</summary>
    public string EngagementTooltip { get; init; } = "";

    private static string ToShort(long n) => n switch
    {
        >= 1_000_000 => $"{n / 1_000_000d:0.#}M",
        >= 1_000 => $"{n / 1_000d:0.#}K",
        _ => n.ToString()
    };

    /// <summary>How many times the title has been downloaded into the app. Not tracked yet, so it shows 0 as a placeholder.</summary>
    public int Downloads { get; init; }
    public string DownloadsText => Downloads.ToString("N0");
    public string DownloadsShortText => ToShort(Downloads);

    /// <summary>Estimated playtime. No store fills this yet, so it shows 0:00 as a placeholder.</summary>
    public TimeSpan Playtime { get; init; }
    public string PlaytimeText => $"{(int)Playtime.TotalHours}:{Playtime.Minutes:00}";

    public List<string> Tags { get; init; } = [];

    public DateTime? Date { get; init; }
    public string DateText => Date?.ToString("MMM d, yyyy") ?? "";

    /// <summary>Tooltip for the date, e.g. "Released on Steam" or "Last updated".</summary>
    public string DateLabel { get; init; } = "Released";

    /// <summary>Sites hosting the title (F95zone, Steam, itch.io, …), shown as links on the card. Hidden when empty.</summary>
    public IReadOnlyList<SourceLink> Sources { get; init; } = [];

    public bool HasSources => Sources.Count > 0;

    /// <summary>VNDB id ("v17") when the title is on VNDB; used to look up its store links.</summary>
    public string? VndbId { get; init; }

    /// <summary>Its F95zone thread, when it has one.</summary>
    public long? F95ThreadId { get; init; }

    /// <summary>Its Steam app, when the catalog has one.</summary>
    public long? SteamAppId { get; init; }

    /// <summary>VNDB store site ids it has a release on ("steam", "itch", "patreon", …); their URLs are looked up when needed.</summary>
    public IReadOnlyList<string> StoreSiteIds { get; init; } = [];

    /// <summary>The title's own page: its F95zone thread, else VNDB, else Steam. Used for de-duplicating results.</summary>
    public string StoreUrl { get; init; } = "";

    /// <summary>Every id the title is known by (for ownership and the wishlist).</summary>
    public Library.VnSourceIds SourceIds => new() { Vndb = VndbId, F95 = F95ThreadId, Steam = SteamAppId };

    /// <summary>The key its wishlist entry, rating and notes are stored under (VNDB id first); null when it has no id.</summary>
    public Library.VnKey? Key => Library.VnKey.FromSources(SourceIds);

    /// <summary>The catalog card it is (a VNDB entry, else its F95zone thread, else its Steam game).</summary>
    public Services.Library.CatalogCardKey CardKey => new(VndbId, VndbId == null ? F95ThreadId : null,
        VndbId == null && F95ThreadId == null ? SteamAppId : null);

    /// <summary>What "Get" and the details page's Sources use.</summary>
    public Services.Library.VnLinkSource LinkSource => new(VndbId, F95ThreadId, SteamAppId, StoreSiteIds);
}

/// <summary>One selectable entry in the tag dropdown or site chips. <see cref="Id"/> is what the query filters on.</summary>
public class VnTagOption(string id, string name) : ObservableObject
{
    private bool _isSelected;
    private bool _isExcluded;

    public string Id { get; } = id;
    public string Name { get; } = name;

    /// <summary>Results must have this tag.</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    /// <summary>Results must not have this tag. A tag isn't both: the store browser turns the other off.</summary>
    public bool IsExcluded
    {
        get => _isExcluded;
        set => SetProperty(ref _isExcluded, value);
    }
}

/// <summary>One entry in the Sort dropdown. <see cref="Value"/> is the store-specific sort key.</summary>
public record VnSortOption(string Label, string Value);

/// <summary>
/// One site on a card (F95zone, Steam, itch.io, VNDB). <see cref="Url"/> is known up front for F95zone, VNDB and
/// mirrored Steam games; for other VNDB store links (itch.io) it's null and looked up from VNDB's release links.
/// Hovering the link shows the title's main image on that site (<see cref="Image"/>), looked up on first hover when
/// the catalog doesn't have it.
/// </summary>
public class SourceLink : ObservableObject
{
    private string? _image;
    private string _imageStatus;

    /// <param name="siteId">An id from CatalogSites ("f95", "steam", "itch", "vndb").</param>
    /// <param name="isFirst">First in the list (no "·" separator before it).</param>
    /// <param name="image">The site's main image URL when the catalog has it.</param>
    public SourceLink(string siteId, string name, string? url, bool isFirst, string? image = null)
    {
        SiteId = siteId;
        Name = name;
        Url = url;
        IsFirst = isFirst;
        _image = string.IsNullOrEmpty(image) ? null : image;
        _imageStatus = _image == null ? "Loading image…" : "";
    }

    public string SiteId { get; }
    public string Name { get; }
    public string? Url { get; }
    public bool IsFirst { get; }

    /// <summary>The title's main image on this site (cover, capsule, page preview); null while unknown or none.</summary>
    public string? Image
    {
        get => _image;
        set => SetProperty(ref _image, value);
    }

    /// <summary>Shown in the hover popup in place of the image ("Loading image…", "No image on itch.io").</summary>
    public string ImageStatus
    {
        get => _imageStatus;
        set => SetProperty(ref _imageStatus, value);
    }

    /// <summary>Set once the image has been looked up (so hovering again doesn't repeat it).</summary>
    internal bool ImageLookupStarted { get; set; }
}

/// <summary>A click on one of <paramref name="Item"/>'s source links.</summary>
public record SourceLinkRequest(VnStoreItem Item, SourceLink Link);

/// <summary>One stop on the date-range slider (e.g. "30d"). <see cref="Days"/> is null for "All time".</summary>
public class DateRangeOption(int index, string label, int? days) : ObservableObject
{
    private bool _isSelected;

    public int Index { get; } = index;
    public string Label { get; } = label;
    public int? Days { get; } = days;

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}

/// <summary>One stop of a <see cref="FilterStopSlider"/>: its label under the slider and the minimum it sets.</summary>
public class FilterStopOption(int index, string label, string summary, int? minimum) : ObservableObject
{
    private bool _isSelected;

    public int Index { get; } = index;
    public string Label { get; } = label;

    /// <summary>Shown beside the slider's title while this stop is selected, e.g. "7.0+".</summary>
    public string Summary { get; } = summary;

    /// <summary>The filter's minimum; null = no filter.</summary>
    public int? Minimum { get; } = minimum;

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}

/// <summary>
/// A "minimum" filter shown as a slider with clickable stop labels (the home page's Rating and Engagement filters).
/// </summary>
public class FilterStopSlider : ObservableObject
{
    private readonly Action _changed;
    private int _index;

    /// <param name="title">Heading above the slider, e.g. "RATING".</param>
    /// <param name="options">Stops, left to right; their indexes must be 0, 1, 2…</param>
    /// <param name="changed">Called after the position changes.</param>
    public FilterStopSlider(string title, string toolTip, IReadOnlyList<FilterStopOption> options, Action changed)
    {
        Title = title;
        ToolTip = toolTip;
        Options = options;
        _changed = changed;
        Options[0].IsSelected = true;
        SetCommand = new Commands.RelayCommand(p =>
        {
            if (p is FilterStopOption option) Index = option.Index;
        });
    }

    public string Title { get; }
    public string ToolTip { get; }
    public IReadOnlyList<FilterStopOption> Options { get; }

    /// <summary>Highest slider value (the slider runs 0 … MaxIndex).</summary>
    public int MaxIndex => Options.Count - 1;

    /// <summary>Slider position; 0 (the first stop, no filter) by default.</summary>
    public int Index
    {
        get => _index;
        set
        {
            value = Math.Clamp(value, 0, MaxIndex);
            if (_index == value) return;
            _index = value;
            foreach (var option in Options) option.IsSelected = option.Index == value;
            OnPropertyChanged(nameof(Index));
            OnPropertyChanged(nameof(Summary));
            _changed();
        }
    }

    /// <summary>Moves the slider without calling back (when restoring a saved search before the first load).</summary>
    public void SetIndexQuietly(int index)
    {
        _index = Math.Clamp(index, 0, MaxIndex);
        foreach (var option in Options) option.IsSelected = option.Index == _index;
        OnPropertyChanged(nameof(Index));
        OnPropertyChanged(nameof(Summary));
    }

    public int? Minimum => Options[_index].Minimum;
    public string Summary => Options[_index].Summary;

    /// <summary>Moves the slider to the <see cref="FilterStopOption"/> given as the parameter (its label).</summary>
    public System.Windows.Input.ICommand SetCommand { get; }
}

/// <summary>One page of results. <see cref="Total"/> is null when the store doesn't report a total.</summary>
public record VnStorePage(IReadOnlyList<VnStoreItem> Items, int? Total, bool HasMore);
