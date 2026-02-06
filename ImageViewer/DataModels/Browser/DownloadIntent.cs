using System.IO;
using FluentIcons.Common;
using FluentIcons.Wpf;
using ImageViewer.Data;
using ImageViewer.Data.Enums;
using Microsoft.Web.WebView2.Core;

namespace ImageViewer.DataModels.Browser;

public class DownloadIntent : ObservableObject
{
    public Guid IntentId { get; init; }
    public string? FileName { get; init; } = string.Empty;
    public DownloadStatus DownloadStatus { get; set; } = DownloadStatus.DownloadActive;
    public string? FileSize { get; set; } = string.Empty;
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAt { get; set; }
    public string? ErrorMessage { get; set; } = string.Empty;
    public double ProgressPercent => (Progress ?? 0d) * 100d;
    public string? ResultFilePath { get; set; } = string.Empty;
    public string? SourceUrl { get; set; } = string.Empty;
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
        set => SetProperty(ref _totalBytesToReceive, value);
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

    public string? FileSizeText
    {
        get => FileSize;
    }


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

    private static string ToMiBString(long? bytes)
    {
        if (bytes is null or <= 0)
            return "";

        var mib = bytes.Value / 1024d / 1024d;

        return $"{mib:0.##} MB";
    }
}