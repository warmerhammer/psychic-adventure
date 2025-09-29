using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Windows;
using ImageViewer.Interfaces;
using ImageViewer.Services;

namespace ImageViewer.ViewModels;

public class MainWindowViewModel : WorkspaceViewModel
{
    private ObservableCollection<WorkspaceViewModel> _workspaces;

    public ObservableCollection<WorkspaceViewModel> Workspaces
    {
        get
        {
            if (_workspaces == null)
            {
                _workspaces = new ObservableCollection<WorkspaceViewModel>();
                _workspaces.CollectionChanged += OnWorkspacesChanged;
            }

            return _workspaces;
        }
    }

    public MainWindowViewModel()
    {
        Workspaces.Add(new GalleryViewModel(new ImagingService()));
    }

    private void OnWorkspacesChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems != null && e.NewItems.Count != 0)
            foreach (WorkspaceViewModel workspace in e.NewItems)
                workspace.RequestClose += OnWorkspaceRequestClose;
        if (e.OldItems != null && e.OldItems.Count != 0)
            foreach (WorkspaceViewModel workspace in e.OldItems)
                workspace.RequestClose -= OnWorkspaceRequestClose;
    }

    private void OnWorkspaceRequestClose(object sender, EventArgs e)
    {
        Workspaces.Remove(sender as WorkspaceViewModel);
    }
}