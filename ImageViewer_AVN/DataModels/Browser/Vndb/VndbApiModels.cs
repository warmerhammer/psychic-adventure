using Newtonsoft.Json;

namespace ImageViewer_AVN.DataModels.Browser.Vndb;

// Response shapes for POST https://api.vndb.org/kana/vn. Only the fields VndbApiClient asks for are mapped.

public class VndbQueryResponse<T>
{
    [JsonProperty("results")] public List<T> Results { get; set; } = [];

    /// <summary>True when another page (or, with an id cursor, another query) would return more.</summary>
    [JsonProperty("more")] public bool More { get; set; }
}

public class VndbVn
{
    /// <summary>vndbid, e.g. "v17".</summary>
    [JsonProperty("id")] public string Id { get; set; } = "";

    [JsonProperty("title")] public string Title { get; set; } = "";
    [JsonProperty("alttitle")] public string? AltTitle { get; set; }
    [JsonProperty("description")] public string? Description { get; set; }

    /// <summary>"YYYY-MM-DD", "YYYY-MM", "YYYY", "TBA" or null.</summary>
    [JsonProperty("released")] public string? Released { get; set; }

    [JsonProperty("devstatus")] public int DevStatus { get; set; }
    [JsonProperty("olang")] public string? OriginalLanguage { get; set; }
    [JsonProperty("languages")] public List<string>? Languages { get; set; }
    [JsonProperty("platforms")] public List<string>? Platforms { get; set; }
    [JsonProperty("image")] public VndbImage? Image { get; set; }

    /// <summary>Bayesian rating 10–100, null when there are no votes.</summary>
    [JsonProperty("rating")] public double? Rating { get; set; }

    [JsonProperty("votecount")] public int VoteCount { get; set; }
    [JsonProperty("length_minutes")] public int? LengthMinutes { get; set; }
    [JsonProperty("tags")] public List<VndbVnTag>? Tags { get; set; }
    [JsonProperty("developers")] public List<VndbProducer>? Developers { get; set; }

    /// <summary>Numeric part of <see cref="Id"/> ("v17" → 17).</summary>
    [JsonIgnore]
    public int NumericId => VndbIds.ToNumber(Id);
}

/// <summary>A /release result row with only its external links (and, when asked for, its VNs) selected.</summary>
public class VndbRelease
{
    [JsonProperty("id")] public string Id { get; set; } = "";
    [JsonProperty("extlinks")] public List<VndbExtLink>? ExtLinks { get; set; }
    [JsonProperty("vns")] public List<VndbVnId>? Vns { get; set; }

    /// <summary>Numeric part of <see cref="Id"/> ("r17" → 17).</summary>
    [JsonIgnore]
    public int NumericId => VndbIds.ToNumber(Id);
}

/// <summary>One external link: <see cref="Name"/> is the site ("steam", "itch", …).</summary>
public class VndbExtLink
{
    [JsonProperty("name")] public string Name { get; set; } = "";
    [JsonProperty("url")] public string Url { get; set; } = "";

    /// <summary>The site's own id for the page when it has one (a Steam app id), else the URL.</summary>
    [JsonProperty("id")] public string? RemoteId { get; set; }
}

/// <summary>A result row when only "id" is selected.</summary>
public class VndbVnId
{
    [JsonProperty("id")] public string Id { get; set; } = "";

    [JsonIgnore]
    public int NumericId => VndbIds.ToNumber(Id);
}

public class VndbImage
{
    [JsonProperty("url")] public string? Url { get; set; }
    [JsonProperty("thumbnail")] public string? Thumbnail { get; set; }

    /// <summary>0 safe, 1 suggestive, 2 explicit (average of flag votes).</summary>
    [JsonProperty("sexual")] public double? Sexual { get; set; }

    [JsonProperty("violence")] public double? Violence { get; set; }
}

public class VndbVnTag
{
    [JsonProperty("id")] public string Id { get; set; } = "";
    [JsonProperty("name")] public string Name { get; set; } = "";

    /// <summary>How strongly the tag applies: 0 (exclusive) to 3.</summary>
    [JsonProperty("rating")] public double Rating { get; set; }

    /// <summary>0 none, 1 minor, 2 major spoiler.</summary>
    [JsonProperty("spoiler")] public int Spoiler { get; set; }

    /// <summary>True when voters flagged the tag as not actually applying.</summary>
    [JsonProperty("lie")] public bool Lie { get; set; }
}

public class VndbProducer
{
    [JsonProperty("id")] public string Id { get; set; } = "";
    [JsonProperty("name")] public string Name { get; set; } = "";
}

public static class VndbIds
{
    /// <summary>"v17" → 17. Returns 0 for anything unparsable.</summary>
    public static int ToNumber(string vndbId) =>
        vndbId.Length > 1 && int.TryParse(vndbId.AsSpan(1), out var n) ? n : 0;
}

/// <summary>A VN with only its screenshots selected (see VndbApiClient.GetScreenshotsAsync).</summary>
public class VndbVnScreenshots
{
    [JsonProperty("id")] public string Id { get; set; } = "";
    [JsonProperty("screenshots")] public List<VndbImage>? Screenshots { get; set; }
}
