using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using ImageViewer.Commands;
using ImageViewer.Interfaces;
using ImageViewer.Services;
using ImageViewer.ViewModels.Workspaces;
using ImageViewer.ViewModels.Workspaces.Browser;
using RelayCommand = ImageViewer.Commands.RelayCommand;

namespace ImageViewer.ViewModels.Workspaces;

public class MainWindowViewModel : WorkspaceViewModel
{
    private ObservableCollection<WorkspaceViewModel>? _workspaces;
    private readonly BrowserShellViewModel _browserShellViewModel;

    public ObservableCollection<WorkspaceViewModel> Workspaces
    {
        get
        {
            if (_workspaces != null) return _workspaces!;
            _workspaces = (ObservableCollection<WorkspaceViewModel>)[];
            _workspaces.CollectionChanged += OnWorkspacesChanged;

            return _workspaces!;
        }
    }

    public WorkspaceViewModel? SelectedWorkspace { get; set; }

    public MainWindowViewModel()
    {
    }

    public MainWindowViewModel(BrowserShellViewModel browserShellViewModel)
    {
        _browserShellViewModel = browserShellViewModel;
        // Workspaces?.Add(new BoltImageGalleryViewModel());
        Workspaces?.Add(browserShellViewModel);

        if (Workspaces != null && Workspaces.Count > 0)
            SelectedWorkspace = Workspaces[0];
    }

    private void OnWorkspacesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems != null && e.NewItems.Count != 0)
            foreach (WorkspaceViewModel workspace in e.NewItems)
                workspace.RequestClose += OnWorkspaceRequestClose;
        if (e.OldItems != null && e.OldItems.Count != 0)
            foreach (WorkspaceViewModel workspace in e.OldItems)
                workspace.RequestClose -= OnWorkspaceRequestClose;
    }

    private void OnWorkspaceRequestClose(object? sender, EventArgs e)
    {
        if (sender is not WorkspaceViewModel ws) return;
        ws.RequestClose -= OnWorkspaceRequestClose; // clean up
        Workspaces.Remove(ws);
    }
}