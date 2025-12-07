using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using ImageViewer.Commands;
using ImageViewer.DataModels;

namespace ImageViewer.ViewModels.Workspaces.Browser;

public class BrowserShellViewModel : WorkspaceViewModel
{
    private string? _urlInput;

    public ICommand BackCommand { get; }
    public ICommand ForwardCommand { get; }
    public ICommand RefreshCommand { get; }
    public ICommand HomeCommand { get; }
    public ICommand DownloadCommand { get; }
    public ICommand NewTabCommand { get; }
    public ICommand CloseTabCommand { get; }

    public string? UrlInput
    {
        get => _urlInput;
        set
        {
            _urlInput = value;
            OnPropertyChanged(_urlInput);
        }
    }

    // workspaces
    private ObservableCollection<WorkspaceViewModel> _workspaces;

    public ObservableCollection<WorkspaceViewModel> Workspaces
    {
        get
        {
            _workspaces ??= [new HomePageViewModel()];
            _workspaces.CollectionChanged += OnWorkspacesChanged;

            return _workspaces!;
        }
    }

    public WorkspaceViewModel? SelectedWorkspace { get; set; }

    public BrowserShellViewModel()
    {
        DisplayName = "Browser";
        SelectedWorkspace = Workspaces[0];
        BackCommand = new RelayCommand(_ => OnBack());
        ForwardCommand = new RelayCommand(_ => OnForward());
        RefreshCommand = new RelayCommand(_ => OnRefresh());
        HomeCommand = new RelayCommand(_ => OnHome());
        DownloadCommand = new RelayCommand(_ => OnDownload());
        NewTabCommand = new RelayCommand(_ => OnNewTab());
        CloseTabCommand = new RelayCommand(id => OnCloseTab((int)id));
    }

    private void OnBack()
    {
        /* logic */
    }

    private void OnForward()
    {
        /* logic */
    }

    private void OnRefresh()
    {
        /* logic */
    }

    private void OnHome()
    {
        /* logic */
    }

    private void OnDownload()
    {
        /* logic */
    }

    private void OnNewTab()
    {
        /* logic */
    }

    private void OnCloseTab(int tabId)
    {
        /* logic */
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