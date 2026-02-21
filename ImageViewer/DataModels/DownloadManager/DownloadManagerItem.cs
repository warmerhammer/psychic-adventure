using System.ComponentModel;
using FluentIcons.Common;
using ImageViewer.Data;
using ImageViewer.Data.Enums;

namespace ImageViewer.DataModels.DownloadManager;

public class DownloadManagerItem : ObservableObject
{
    private double _progress;

    public Guid Id { get; set; }
    public string? Filename { get; set; } = string.Empty;
    public DownloadStatus Status { get; set; }
    public string? FileSize { get; set; } = string.Empty;
    public string? FileType { get; set; } = string.Empty;
    public Symbol? StatusIcon { get; set; }
    public int? Chapters { get; set; } = 0;
    public int? Pages { get; set; } = 0;
    public string? SourceIcon { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public string? ErrorMessage { get; set; } = string.Empty;

    public double Progress
    {
        get => _progress;
        set
        {
            _progress = value;
            OnPropertyChanged(nameof(Progress));
        }
    }

    public string StatusLabel => Status switch
    {
        DownloadStatus.DownloadCompleted => "Completed",
        DownloadStatus.DownloadActive => "• Downloading",
        DownloadStatus.Pending => "Queued",
        DownloadStatus.Failed => "Failed",
        _ => ""
    };
}