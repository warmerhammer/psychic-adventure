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
    public ImportStatus Status { get; set; }
    public string? FileSize { get; set; } = string.Empty;
    public FileTypes FileType { get; set; }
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
        ImportStatus.Imported => "Completed",
        ImportStatus.Importing => "• Downloading",
        ImportStatus.PendingImport => "Queued",
        ImportStatus.Failed => "Failed",
        _ => ""
    };
}