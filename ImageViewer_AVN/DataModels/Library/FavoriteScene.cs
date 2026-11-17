namespace ImageViewer_AVN.DataModels.Library;

/// <summary>A favorite = a named Ren'Py save slot plus metadata your app keeps.</summary>
public class FavoriteScene
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid GameId { get; set; }
    public string Slot { get; set; } = ""; // the game's slot name, e.g. "1-3" or "quick-1"
    public string? Title { get; set; } // the save name the player typed, if any
    public string? Label { get; set; } // script label at the moment of saving
    public string SaveFilePath { get; set; } = ""; // library copy of the .save
    public string? ThumbnailPath { get; set; } // screenshot.png from the save
    public DateTime SavedAtUtc { get; set; }
}