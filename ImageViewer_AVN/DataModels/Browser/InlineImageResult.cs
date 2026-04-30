using Newtonsoft.Json;
using static System.String;

namespace ImageViewer_AVN.DataModels.Browser;

public class InlineImageResult
{
    [JsonProperty("position")] public int Position { get; set; }

    [JsonProperty("title")] public string? Title { get; set; } = Empty;

    [JsonProperty("link")] public string? Link { get; set; } = Empty;

    [JsonProperty("thumbnail")] public string? Thumbnail { get; set; } = Empty;

    [JsonProperty("image")] public string? Image { get; set; } = Empty;
}