using FluentIcons.Common;
using FluentIcons.Wpf;
using ImageViewer.Data;
using ImageViewer.Data.Enums;

namespace ImageViewer.DataModels.Browser;

public class DownloadIntent : ObservableObject
{
    public int DownloadId { get; init; }
    private Guid ComicId { get; init; }
    public string? FileName { get; init; } = string.Empty;
    public DownloadStatus DownloadStatus { get; init; } = DownloadStatus.DownloadActive;
    public int? Progress { get; set; } = null;
    public string? FileSize { get; set; } = string.Empty;
    public DateTime Date { get; set; } = DateTime.MinValue;
    public string? ErrorMessage { get; set; } = string.Empty;
    public string? TimeSinceDownload { get; set; } = string.Empty;
}