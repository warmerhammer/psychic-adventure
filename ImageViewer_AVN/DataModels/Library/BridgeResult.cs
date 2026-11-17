using System.Text.Json.Serialization;

namespace ImageViewer_AVN.DataModels.Library;

public class BridgeResult
{
    [JsonPropertyName("id")] public string Id { get; set; }
    [JsonPropertyName("op")] public string Op { get; set; }
    [JsonPropertyName("ok")] public bool Ok { get; set; }
    [JsonPropertyName("error")] public string Error { get; set; }
    [JsonPropertyName("slot")] public string Slot { get; set; }
    [JsonPropertyName("title")] public string Title { get; set; }
    [JsonPropertyName("label")] public string Label { get; set; }
    [JsonPropertyName("savedir")] public string SaveDir { get; set; }
    [JsonPropertyName("gamesavedir")] public string GameSaveDir { get; set; }
}