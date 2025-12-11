using ImageViewer.DataModels.Browser;
using ImageViewer.Repos;
using Newtonsoft.Json;

namespace ImageViewer.DataModels;

public class SerpApiResponse
{
    [JsonProperty("organic_results")] public List<OrganicResult> OrganicResults { get; set; } = new();
    [JsonProperty("inline_images")] public List<InlineImageResult> ImageResults { get; set; } = new();
}

public class Sitelink
{
    [JsonProperty("title")] public string? Title { get; set; }

    [JsonProperty("link")] public string? Link { get; set; }

    [JsonProperty("snippet")] public string? Snippet { get; set; }
}