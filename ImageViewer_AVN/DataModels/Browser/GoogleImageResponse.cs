using Newtonsoft.Json;

namespace ImageViewer_AVN.DataModels.Browser;

public sealed class GoogleImageSearchResponse
{
    [JsonProperty("images_results")] public List<GoogleImages> ImageResults { get; set; } = new();

    [JsonProperty("search_metadata")] public MetaData MetaData { get; set; } = new();
}

public sealed class GoogleImages
{
    [JsonProperty("position")] public int Position { get; set; }

    [JsonProperty("thumbnail")] public string? Thumbnail { get; set; }

    [JsonProperty("serpapi_thumbnail")] public string? SerpapiThumbnail { get; set; }

    [JsonProperty("title")] public string? Title { get; set; }

    [JsonProperty("source")] public string? Source { get; set; }

    [JsonProperty("link")] public string? Link { get; set; }

    [JsonProperty("raw_link")] public string? RawLink { get; set; }

    [JsonProperty("original")] public string? Original { get; set; }

    [JsonProperty("original_width")] public int? OriginalWidth { get; set; }

    [JsonProperty("original_height")] public int? OriginalHeight { get; set; }

    [JsonProperty("related_content_id")] public string? RelatedContentId { get; set; }

    [JsonProperty("serpapi_related_content_link")]
    public string? SerpapiRelatedContentLink { get; set; }

    [JsonProperty("source_logo")] public string? SourceLogo { get; set; }

    [JsonProperty("is_product")] public bool IsProduct { get; set; }
}