using ImageViewer_AVN.Data.Enums;
using ImageViewer_AVN.Data;
using Microsoft.Web.WebView2.Core;

namespace ImageViewer_AVN.DataModels.Browser;

public class ImportIntent : ObservableObject
{
    public Guid IntentId { get; init; }
    public Guid ComicId { get; init; }
    public string? SourceUrl { get; init; }
    public string? TargetOriginalFolder { get; init; }

    public string? SourceIcon
    {
        get
        {
            if (SourceUrl == null) return null;
            var site = SiteModulesResolver.Resolve(SourceUrl);
            return site switch
            {
                SiteModules.NHentai => "/View/Resources/Icons/nhentai.png",
                _ => "/View/Resources/Icons/hentai_girl_icon.png"
            };
        }
    }

    private ImportStatus _status;

    public ImportStatus Status
    {
        get => _status;
        set
        {
            if (_status == value) return;
            _status = value;
            OnPropertyChanged(nameof(Status));
            OnPropertyChanged(nameof(StatusLabel));
        }
    }

    public DateTime CreatedAtUtc { get; init; }
    public DateTime UpdatedAtUtc { get; set; }
    public double ProgressPercent => (Progress ?? 0d) * 100d;
    public string? FileName { get; init; }

    private long _totalPages;

    public long TotalPages
    {
        get => _totalPages;
        set
        {
            if (_totalPages == value) return;
            _totalPages = value;
            OnPropertyChanged(nameof(TotalPages));
        }
    }

    public FileTypes FileType { get; set; }

    public string? FileSizeText
    {
        get
        {
            if (TotalBytesReceived <= 0)
                return "Unknown";
            var kib = Math.Ceiling(TotalBytesReceived / 1024d);
            return $"{kib:0.##} MB";
        }
    }

    private long _totalBytesReceived;

    public long TotalBytesReceived
    {
        get => _totalBytesReceived;
        set
        {
            if (_totalBytesReceived == value) return;
            _totalBytesReceived = value;
            OnPropertyChanged(nameof(TotalBytesReceived));
            OnPropertyChanged(nameof(FileSizeText));
        }
    }

    private long _pagesReceived;

    public long PagesReceived
    {
        get => _pagesReceived;
        set
        {
            if (!SetProperty(ref _pagesReceived, value)) return;
            OnPropertyChanged(nameof(Progress));
            OnPropertyChanged(nameof(ProgressPercent));
        }
    }

    public double? Progress => TotalPages > 0 ? (double?)PagesReceived / TotalPages * 100d : 0;
    public string? DownloadedFilePath { get; init; } = string.Empty;
    public string? FailureReason { get; set; } = string.Empty;

    public string StatusLabel => Status switch
    {
        ImportStatus.Imported => "Completed",
        ImportStatus.Importing => "Downloading...",
        ImportStatus.IsTorrent => "Queued",
        ImportStatus.PendingImport => "Queued",
        ImportStatus.Failed => "Failed",
        ImportStatus.Rejected => "Rejected",
        _ => ""
    };
};