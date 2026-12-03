namespace ImageViewer_AVN.DataModels.ImportManager;

public class ImportManagerTab
{
    public required string Title { get; set; }

    public string? FilterByString { get; set; }

    public string? OrderByString { get; set; }

    public bool CloseTabVisible { get; set; }
}