using ImageViewer_AVN.Data.Enums;
using Microsoft.Web.WebView2.Core;

namespace ImageViewer_AVN.DataModels.DownloadManager;

public class DownloadIntent : ObservableObject
{
    public Guid IntentId { get; init; }
    public string? FileName { get; init; } = string.Empty;
    public DownloadStatus DownloadStatus { get; set; } = DownloadStatus.DownloadActive;

    /// <summary>
    /// True when another program does the download (the Steam client) and the app only tracks it, so there is
    /// no WebView2 <see cref="Operation"/> and the result is a game folder rather than a file to import.
    /// </summary>
    public bool IsExternal { get; init; }

    private string? _fileSize = string.Empty;

    public string? FileSize
    {
        get => _fileSize;
        set
        {
            if (!SetProperty(ref _fileSize, value)) return;
            OnPropertyChanged(nameof(FileSizeText));
            OnPropertyChanged(nameof(FileSizeWithBulletChar));
        }
    }

    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAt { get; set; }
    public double ProgressPercent => (Progress ?? 0d) * 100d;
    public string? ResultFilePath { get; private set; } = string.Empty;
    public string? SourceUrl { get; init; } = string.Empty;
    public FileTypes? FileType { get; set; } = FileTypes.Directory;
    public bool IsProgressIndeterminate => TotalBytesToReceive <= 0;

    private string? _timeSinceDownload = string.Empty;

    public string? TimeSinceDownload
    {
        get => _timeSinceDownload;
        set
        {
            if (!SetProperty(ref _timeSinceDownload, value)) return;
            OnPropertyChanged(nameof(TimeSinceDownload));
        }
    }

    private long _bytesReceived;

    public long BytesReceived
    {
        get => _bytesReceived;
        set
        {
            if (!SetProperty(ref _bytesReceived, value)) return;
            OnPropertyChanged(nameof(Progress));
            OnPropertyChanged(nameof(ProgressPercent));
            OnPropertyChanged(nameof(IsProgressIndeterminate));
        }
    }

    private long _totalBytesToReceive;

    public long TotalBytesToReceive
    {
        get => _totalBytesToReceive;
        set
        {
            if (!SetProperty(ref _totalBytesToReceive, value)) return;
            OnPropertyChanged(nameof(Progress));
            OnPropertyChanged(nameof(ProgressPercent));
            OnPropertyChanged(nameof(IsProgressIndeterminate));
        }
    }

    private string? _errorMessage = string.Empty;

    public string? ErrorMessage
    {
        get => _errorMessage;
        set => SetProperty(ref _errorMessage, value);
    }

    private CoreWebView2DownloadState _state;

    public CoreWebView2DownloadState State
    {
        get => _state;
        set => SetProperty(ref _state, value);
    }

    public double? Progress =>
        (TotalBytesToReceive is > 0)
            ? (double)BytesReceived / TotalBytesToReceive
            : null;

    public string? FileSizeWithBulletChar => string.IsNullOrEmpty(FileSize) ? "" : "• " + FileSize;

    public string? FileSizeText => FileSize;


    // Optional: store a reference for cancel/retry UI
    public CoreWebView2DownloadOperation? Operation { get; private set; }

    public void AttachOperation(CoreWebView2DownloadOperation op)
    {
        ResultFilePath = op.ResultFilePath;
        Operation = op;
        _totalBytesToReceive = ToLongSafe(op.TotalBytesToReceive); // can be 0 / unknown initially
        _bytesReceived = op.BytesReceived;
        State = op.State;
        op.StateChanged += (_, _) => { Console.WriteLine(Operation.State); };
        FileSize = ToMiBString(TotalBytesToReceive);
    }

    private static long ToLongSafe(ulong? value)
    {
        if (value == null) return 0L;
        return value > long.MaxValue
            ? long.MaxValue
            : (long)value;
    }

    internal static string ToMiBString(long? bytes)
    {
        if (bytes is null or <= 0)
            return "";

        var mib = bytes.Value / 1024d / 1024d;

        return $"{mib:0.##} MB";
    }
}