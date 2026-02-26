using ImageViewer.Data;
using ImageViewer.Data.Enums;
using Microsoft.Web.WebView2.Core;

namespace ImageViewer.DataModels.Browser;

public class ImportIntent : ObservableObject
{
    public Guid IntentId { get; init; }
    public Guid ComicId { get; init; }
    public string? SourceUrl { get; set; }
    public string? TargetOriginalFolder { get; set; }
    public ImportStatus Status { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public CoreWebView2DownloadOperation? Operation { get; set; }
    private long _bytesReceived;
    public double ProgressPercent => (Progress ?? 0d) * 100d;
    public string? FileName { get; set; }
    public long TotalBytesToReceive { get; set; }
    public FileTypes FileType { get; set; }

    public long BytesReceived
    {
        get => _bytesReceived;
        set
        {
            if (!SetProperty(ref _bytesReceived, value)) return;
            OnPropertyChanged(nameof(Progress));
            OnPropertyChanged(nameof(ProgressPercent));
        }
    }

    public double? Progress => BytesReceived / TotalBytesToReceive;

    public string? DownloadedFilePath { get; set; } = string.Empty;
    public string? FailureReason { get; set; } = string.Empty;
};