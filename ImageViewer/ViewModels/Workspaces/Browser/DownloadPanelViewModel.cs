using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using ImageViewer.Commands;
using ImageViewer.Data.Enums;
using ImageViewer.DataModels.Browser;
using ImageViewer.Utilities;
using Wpf.Ui.Input;

namespace ImageViewer.ViewModels.Workspaces.Browser;

public class DownloadPanelViewModel : WorkspaceViewModel
{
    private ObservableCollection<DownloadIntent> _downloadIntents;
    private ObservableCollection<DownloadIntent> _completedDownloadIntents;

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
        DownloadIntents.CollectionChanged += (_, __) =>
            OnPropertyChanged(nameof(DownloadCount));
        CompletedDownloadIntents.CollectionChanged += (_, __) =>
            OnPropertyChanged(nameof(CompletedDownloadIntents));
        CancelDownloadItem = new RelayCommand(di => CancelDownload((DownloadIntent?)di));
        RemoveItem = new RelayCommand(di => RemoveCompletedItem((DownloadIntent?)di));
        ClearAll = new RelayCommand(di => ClearAllIntents());

        DownloadIntents.Add(new DownloadIntent
        {
            DownloadId = 0,
            FileName = "One-Punch-Man-Chapter-1.cbz",
            FileSize = "24.5 MB",
            Progress = 65,
            DownloadStatus = DownloadStatus.DownloadActive
        });
        CompletedDownloadIntents.Add(new DownloadIntent
            {
                DownloadId = 1,
                FileName = "Attack-on-Titan-Vol-1.epub",
                FileSize = "18.2 MB",
                DownloadStatus = DownloadStatus.DownloadCompleted,
                Progress = 100,
                TimeSinceDownload = "6m"
            }
        );

        CompletedDownloadIntents.Add(new DownloadIntent
        {
            DownloadId = 2,
            FileName = "My-Hero-Academia-Chapter-25.pdf",
            FileSize = "12.8 MB",
            DownloadStatus = DownloadStatus.DownloadCompleted,
            Progress = 100,
            TimeSinceDownload = "1h"
        });
        CompletedDownloadIntents.Add(new DownloadIntent
        {
            DownloadId = 3,
            FileName = "Demon-Slayer-Vol-3.cbr",
            FileSize = "32.1 MB",
            DownloadStatus = DownloadStatus.Failed,
            ErrorMessage = "Network connection lost",
            Progress = 100,
            TimeSinceDownload = "2h"
        });
    }

    private void CancelDownload(DownloadIntent? di)
    {
        if (di == null) return;
        DownloadIntents.Remove(di);
        OnPropertyChanged(nameof(HasDownloads));
        OnPropertyChanged(nameof(DownloadCount));
        OnPropertyChanged(nameof(ShowDownloadContent));
    }

    private void RemoveCompletedItem(DownloadIntent? downloadIntent)
    {
        if (downloadIntent == null) return;
        CompletedDownloadIntents.Remove(downloadIntent);
        OnPropertyChanged(nameof(HasCompletedDownloads));
        OnPropertyChanged(nameof(CompletedDownloadCount));
        OnPropertyChanged(nameof(ShowDownloadContent));
    }

    private void ClearAllIntents()
    {
        DownloadIntents.Clear();
        CompletedDownloadIntents.Clear();
        OnPropertyChanged(nameof(ShowDownloadContent));
    }
}