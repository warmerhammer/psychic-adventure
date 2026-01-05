using System.Collections.ObjectModel;
using ImageViewer.DataModels.Browser;

namespace ImageViewer.ViewModels.Workspaces.Browser;

public class DownloadPanelViewModel : WorkspaceViewModel
{
    private ObservableCollection<DownloadIntent> _downloadIntents;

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

    public DownloadPanelViewModel()
    {
    }
}