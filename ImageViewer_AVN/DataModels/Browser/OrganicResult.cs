using System.Text.Json.Serialization;

namespace ImageViewer_AVN.DataModels.Browser;

public class OrganicResult //DuckDuckGo Organic Result
{
    [JsonPropertyName("position")] public int Position { get; set; }

    [JsonPropertyName("title")] public string Title { get; set; } = string.Empty;

    [JsonPropertyName("link")] public string Link { get; set; } = string.Empty;

    [JsonPropertyName("snippet")] public string Snippet { get; set; } = string.Empty;

    [JsonPropertyName("favicon")] public string Favicon { get; set; } = string.Empty;
}