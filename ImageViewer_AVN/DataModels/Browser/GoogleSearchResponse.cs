using System.Text.Json.Serialization;
using Newtonsoft.Json;

namespace ImageViewer_AVN.DataModels.Browser;

public sealed class GoogleSearchResponse
{
    [JsonProperty("organic_results")] public List<OrganicResult> OrganicResults { get; set; } = new();

    [JsonProperty("search_metadata")] public MetaData MetaData { get; set; } = new();
}

public sealed class MetaData
{
    [JsonProperty("id")] public string Id { get; set; } = string.Empty;

    [JsonProperty("status")] public string Status { get; set; } = string.Empty;

    [JsonProperty("json_endpoint")] public string JsonEndpoint { get; set; } = string.Empty;

    [JsonProperty("created_at")] public string CreatedAt { get; set; } = string.Empty;

    [JsonProperty("processed_at")] public string ProcessedAt { get; set; } = string.Empty;

    [JsonProperty("google_images_light_url")]
    public string? GoogleImagesLightUrl { get; set; }

    [JsonProperty("raw_html_file")] public string? RawHtmlFile { get; set; }

    [JsonProperty("total_time_taken")] public double TotalTimeTaken { get; set; }
}