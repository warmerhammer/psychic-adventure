using ImageViewer.Data;

namespace ImageViewer.DataModels.Browser;

public class DownloadIntent : ObservableObject
{
    private Guid DownloadId { get; init; }
    private Guid ComicId { get; init; }
    public int? Progress { get; set; } = null;
    public string? Size { get; set; } = string.Empty;
    public DateTime Date { get; set; } = DateTime.MinValue;
    public string? ErrorMessage { get; set; } = string.Empty;
}