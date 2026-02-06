using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.IO;
using System.Windows;
using System.Windows.Input;
using ImageViewer.Commands;
using ImageViewer.Data.Enums;
using ImageViewer.DataModels.Browser;
using ImageViewer.Utilities;
using Microsoft.Web.WebView2.Core;
using Wpf.Ui.Input;

namespace ImageViewer.ViewModels.Workspaces.Browser;

public class DownloadPanelViewModel : WorkspaceViewModel
{
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".cbz", ".zip", ".pdf", ".torrent"
    };

    public event EventHandler OnDownloadCompleted;

    private ObservableCollection<DownloadIntent> _downloadIntents;
    private ObservableCollection<DownloadIntent> _completedDownloadIntents;

    private readonly IDictionary<Guid, DownloadIntent> _byIntentId =
        new Dictionary<Guid, DownloadIntent>();

    public ICommand CancelDownloadItem { get; }

    public ICommand RemoveItem { get; }

    public ICommand ClearAll { get; }

    public ObservableCollection<DownloadIntent> DownloadIntents
    {
        get => _downloadIntents;
        set
        {
            if (_downloadIntents == value) return;
            _downloadIntents = value;
            OnPropertyChanged(nameof(DownloadIntents));
        }
    }

    public ObservableCollection<DownloadIntent> CompletedDownloadIntents
    {
        get => _completedDownloadIntents;
        set
        {
            if (_completedDownloadIntents == value) return;
            _completedDownloadIntents = value;
            OnPropertyChanged(nameof(CompletedDownloadIntents));
        }
    }

    public bool HasDownloads => DownloadIntents.Count > 0;
    public bool HasCompletedDownloads => CompletedDownloadIntents.Count > 0;
    public int DownloadCount => DownloadIntents.Count;
    public int CompletedDownloadCount => CompletedDownloadIntents.Count;
    public bool ShowDownloadContent => HasCompletedDownloads || HasDownloads;

    public DownloadPanelViewModel()
    {
        _downloadIntents = [];
        _completedDownloadIntents = [];
        DownloadIntents.CollectionChanged += OnDownloadIntentCollectionChanged;

        CompletedDownloadIntents.CollectionChanged += OnCompletedDownloadIntentCollectionChanged;
        CancelDownloadItem = new RelayCommand(di => CancelDownload((DownloadIntent?)di));
        RemoveItem = new RelayCommand(di => RemoveCompletedItem((DownloadIntent?)di));
        ClearAll = new RelayCommand(di => ClearAllIntents());
    }

    private void OnDownloadIntentCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        OnPropertyChanged(nameof(HasDownloads));
        OnPropertyChanged(nameof(DownloadCount));
        OnPropertyChanged(nameof(ShowDownloadContent));
    }

    private void OnCompletedDownloadIntentCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        OnPropertyChanged(nameof(HasCompletedDownloads));
        OnPropertyChanged(nameof(CompletedDownloadCount));
        OnPropertyChanged(nameof(ShowDownloadContent));
    }

    private void CancelDownload(DownloadIntent? di)
    {
        if (di == null) return;
        DownloadIntents.Remove(di);
    }

    private void RemoveCompletedItem(DownloadIntent? downloadIntent)
    {
        if (downloadIntent == null) return;
        CompletedDownloadIntents.Remove(downloadIntent);
    }

    private void ClearAllIntents()
    {
        DownloadIntents.Clear();
        CompletedDownloadIntents.Clear();
    }

    public void OnAddDownloadIntent(DownloadIntent downloadIntent)
    {
        if (downloadIntent.Operation == null) return;
        var intentId = downloadIntent.IntentId;
        var download = downloadIntent.Operation;
        download.BytesReceivedChanged += (_, _) => OnBytesReceivedChanged(intentId);
        download.StateChanged += (_, _) => OnStateChanged(intentId);
        _byIntentId[downloadIntent.IntentId] = downloadIntent;

        var ext = Path.GetExtension(downloadIntent.FileName) ?? string.Empty;
        DownloadIntents.Add(downloadIntent);

        if (!AllowedExtensions.Contains(ext))
        {
            downloadIntent.State = CoreWebView2DownloadState.Interrupted;
            downloadIntent.ErrorMessage = $"Download blocked: {ext} is a potentially unsafe file type.";
            OnPropertyChanged(nameof(DownloadIntents));
        }
    }

    private void OnBytesReceivedChanged(Guid intentId)
    {
        if (!_byIntentId.TryGetValue(intentId, out var intent))
            return;

        var op = intent.Operation;
        if (op is null) return;

        // If you need UI-thread affinity, marshal here via Dispatcher.
        intent.BytesReceived = op.BytesReceived;
    }

    private void OnStateChanged(Guid intentId)
    {
        if (!_byIntentId.TryGetValue(intentId, out var intent))
            return;

        var op = intent.Operation;
        if (op is null) return;

        intent.State = op.State;
        intent.BytesReceived = (long)op.BytesReceived;

        switch (intent.State)
        {
            case CoreWebView2DownloadState.InProgress:
                return;
            case CoreWebView2DownloadState.Interrupted:
                OnDownloadInterrupted(intent);
                break;
            case CoreWebView2DownloadState.Completed:
                OnDownloadComplete(intent); // When download COMPLETES 
                break;
            default:
                return;
        }
    }

    private void OnDownloadInterrupted(DownloadIntent intent)
    {
        intent.DownloadStatus = DownloadStatus.Failed;
        DownloadIntents.Remove(intent);
        CompletedDownloadIntents.Add(intent);
        OnDownloadCompleted?.Invoke(intent, EventArgs.Empty);
    }

    private void OnDownloadComplete(DownloadIntent intent)
    {
        intent.CompletedAt = DateTime.UtcNow;
        intent.DownloadStatus = DownloadStatus.DownloadCompleted;
        if (string.IsNullOrEmpty(intent.FileSizeText) && intent.BytesReceived > 0)
        {
            var mib = intent.BytesReceived / 1024d / 1024d;
            intent.FileSize = $"{mib:0.##} MB";
        }

        DownloadIntents.Remove(intent);
        CompletedDownloadIntents.Add(intent);
        OnDownloadCompleted?.Invoke(intent, EventArgs.Empty);
        CalculateTimeSinceDownload();
    }

    public void CalculateTimeSinceDownload()
    {
        foreach (var intent in _completedDownloadIntents)
        {
            var timeSpan = intent.CompletedAt is null
                ? DateTime.UtcNow - intent.StartedAt
                : DateTime.UtcNow - intent.CompletedAt.Value;

            if (timeSpan.Minutes < 1)
                intent.TimeSinceDownload = "just now ";
            else
            {
                intent.TimeSinceDownload =
                    timeSpan.TotalHours < 1
                        ? $"{timeSpan.Minutes}m"
                        : $"{(int)timeSpan.TotalHours}h {timeSpan.Minutes}m ago ";
            }
        }
    }
}