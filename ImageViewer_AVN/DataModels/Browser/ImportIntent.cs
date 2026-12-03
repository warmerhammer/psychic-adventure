using ImageViewer_AVN.Data.Enums;
using ImageViewer_AVN.Data;
using Microsoft.Web.WebView2.Core;

namespace ImageViewer_AVN.DataModels.Browser;

public class ImportIntent : ObservableObject
{
    public Guid IntentId { get; init; }
    public Guid AvnId { get; init; }
    public string? SourceUrl { get; init; }
    public string? TargetOriginalFolder { get; init; }

    public string? ExtractedFilesPath { get; set; }

    public int GameResolutionWidth { get; set; }
    public int GameResolutionHeight { get; set; }

    public string? GameFolder { get; set; }

    public VNEngine Engine { get; set; }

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

    private string? _coverThumbPath;

    public string? CoverThumbPath
    {
        get => _coverThumbPath;
        set
        {
            if (_coverThumbPath == value) return;
            _coverThumbPath = value;
            OnPropertyChanged(nameof(CoverThumbPath));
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

    private FileTypes _fileType;

    public FileTypes FileType
    {
        get => _fileType;
        set
        {
            if (_fileType == value) return;
            _fileType = value;
            OnPropertyChanged(nameof(FileType));
            OnPropertyChanged(nameof(FileTypeDisplay));
        }
    }

    public string FileTypeDisplay => _fileType.ToString().ToUpper();

    public string? FileSizeText
    {
        get
        {
            if (TotalBytes <= 0)
                return "0 GB";

            return TotalBytes switch
            {
                >= 1_073_741_824 => $"{TotalBytes / 1_073_741_824d:0.##} GB",
                >= 1_048_576 => $"{TotalBytes / 1_048_576d:0.##} MB",
                >= 1_024 => $"{TotalBytes / 1_024d:0.##} KB",
                _ => $"{TotalBytes} B"
            };
        }
    }

    private long _totalBytes;

    public long TotalBytes
    {
        get => _totalBytes;
        set
        {
            if (_totalBytes == value) return;
            _totalBytes = value;
            OnPropertyChanged(nameof(TotalBytes));
            OnPropertyChanged(nameof(FileSizeText)); // notifies any UI bound to FileSizeText too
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
    private IProgress<double>? _extractProgress;

    public IProgress<double>? ExtractProgress
    {
        get => _extractProgress;
        set
        {
            if (_extractProgress == value) return;
            _extractProgress = value;
            OnPropertyChanged(nameof(ExtractProgress));
        }
    }

    private double? _extractProgressValue;

    public double? ExtractProgressValue
    {
        get => _extractProgressValue ?? 0;
        set
        {
            _extractProgressValue = value;
            OnPropertyChanged(nameof(ExtractProgressValue));
        }
    }

    public string? DownloadedFilePath { get; init; } = string.Empty;
    public string? FailureReason { get; set; } = string.Empty;

    private static readonly Dictionary<ImportStatus, string> StatusLabels = new()
    {
        { ImportStatus.DownloadCompleted, "Ready for import" },
        { ImportStatus.Imported, "Completed" },
        { ImportStatus.Importing, "Importing..." },
        { ImportStatus.Extracting, "Extracting" },
        { ImportStatus.Syncing, "Syncing" },
        { ImportStatus.IsTorrent, "Import" },
        { ImportStatus.PendingImport, "Ready for import" },
        { ImportStatus.Failed, "Failed" },
        { ImportStatus.Rejected, "Rejected" },
        { ImportStatus.Downloading, "Downloading" },
    };

    public string StatusLabel
    {
        get => StatusLabels.GetValueOrDefault(Status, "");
        set
        {
            StatusLabels[Status] = value;
            OnPropertyChanged(nameof(StatusLabel));
        }
    }
};