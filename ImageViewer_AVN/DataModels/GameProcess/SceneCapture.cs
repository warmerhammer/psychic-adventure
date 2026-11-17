namespace ImageViewer_AVN.DataModels.GameProcess;

/// <summary>One "Save scene" capture, read from the JSON file the overlay writes next to the screenshot.</summary>
public class SceneCapture
{
    public string Id { get; set; } = "";
    public Guid GameId { get; set; }
    public string? Screenshot { get; set; }

    /// <summary>Ren'Py save slot name; the file is &lt;slot&gt;.save in one of <see cref="SaveDirs"/>.</summary>
    public string? SaveSlot { get; set; }

    public List<string> SaveDirs { get; set; } = [];
    public string? Filename { get; set; }
    public int? Line { get; set; }
    public string? Label { get; set; }
    public string? Who { get; set; }
    public string? What { get; set; }
    public DateTime CapturedAt { get; set; }
    public string MetadataPath { get; set; } = "";
}