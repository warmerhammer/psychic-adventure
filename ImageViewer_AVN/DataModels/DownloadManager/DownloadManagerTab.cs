namespace ImageViewer_AVN.DataModels.DownloadManager;

public class DownloadManagerTab
{
    public required string Title { get; set; }

    public string? FilterByString { get; set; }

    public string? OrderByString { get; set; }

    public bool CloseTabVisible { get; set; }
}