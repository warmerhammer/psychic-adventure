using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Input;
using System.Windows.Navigation;
using CommunityToolkit.Mvvm.Input;
using ImageViewer.Commands;
using ImageViewer.Interfaces;
using ImageViewer.Services;
using ImageViewer.ViewModels.Workspaces;
using ImageViewer.ViewModels.Workspaces.Browser;
using ImageViewer.ViewModels.Workspaces.DownloadManager;
using RelayCommand = ImageViewer.Commands.RelayCommand;

namespace ImageViewer.ViewModels.Workspaces;

public class MainWindowViewModel : WorkspaceViewModel
{
    private ObservableCollection<WorkspaceViewModel>? _workspaces;
    private readonly BrowserShellViewModel _browserShellViewModel;
    private readonly NavigationSidebarViewModel _navigationSidebarViewModel;
    private readonly DownloadManagerViewModel _downloadManagerViewModel;

    public NavigationSidebarViewModel NavigationSidebarViewModel
    {
        get => _navigationSidebarViewModel;
    }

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

    public MainWindowViewModel(BrowserShellViewModel browserShellViewModel,
        NavigationSidebarViewModel navigationSidebarViewModel,
        DownloadManagerViewModel downloadManagerViewModel
    )
    {
        _navigationSidebarViewModel = navigationSidebarViewModel;
        _browserShellViewModel = browserShellViewModel;
        _downloadManagerViewModel = downloadManagerViewModel;
        _navigationSidebarViewModel.NavigateEvent += OnNavigate;
        // Workspaces?.Add(new BoltImageGalleryViewModel());
        Workspaces?.Add(browserShellViewModel);
        Workspaces?.Add(downloadManagerViewModel);

        if (Workspaces != null && Workspaces.Count > 0)
            SelectedWorkspace = Workspaces[0];
    }

    private async void OnNavigate(object? sender, string navigateName)
    {
        try
        {
            switch (navigateName)
            {
                case "Browser":
                    if (SelectedWorkspace is not null && SelectedWorkspace == _browserShellViewModel)
                        return;
                    SelectedWorkspace = _browserShellViewModel;
                    break;
                case "Download Manager":
                    if (SelectedWorkspace is not null && SelectedWorkspace == _downloadManagerViewModel)
                        return;
                    SelectedWorkspace = _downloadManagerViewModel;
                    await _downloadManagerViewModel.ReadImports();
                    break;
                default:
                    return;
            }

            OnPropertyChanged(nameof(SelectedWorkspace));
        }
        catch (Exception e)
        {
            await Console.Error.WriteLineAsync("MainWindowViewModel.cs > OnNavigate() EXCEPTION :: " + e.Message);
        }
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