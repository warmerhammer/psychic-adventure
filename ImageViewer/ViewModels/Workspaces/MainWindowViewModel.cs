using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Input;
using ImageViewer.Commands;
using ImageViewer.Interfaces;
using ImageViewer.Services;
using ImageViewer.ViewModels.Workspaces;
using ImageViewer.ViewModels.Workspaces.Browser;

namespace ImageViewer.ViewModels;

public class MainWindowViewModel : WorkspaceViewModel
{
    private ObservableCollection<WorkspaceViewModel>? _workspaces;
    private bool _showFilters = false;

    public ICommand SelectTagCommand => new RelayCommand(_ => OnSelectTag());

    public IEnumerable<string> AvailableTags =>
    [
        "netorare",
        "test"
    ];

    public ObservableCollection<WorkspaceViewModel> Workspaces
    {
        get
        {
            if (_workspaces != null) return _workspaces!;
            _workspaces = (ObservableCollection<WorkspaceViewModel>) [];
            _workspaces.CollectionChanged += OnWorkspacesChanged;

            return _workspaces!;
        }
    }

    public WorkspaceViewModel? SelectedWorkspace { get; set; }

    private void OnSelectTag()
    {
        //ToDo;
    }

    public bool ShowFilters
    {
        get => _showFilters;
        set
        {
            if (_showFilters == value) return;
            _showFilters = value;
            OnPropertyChanged(nameof(ShowFilters));
        }
    }

    public void OnToggleFilters()
    {
        ShowFilters = !ShowFilters;
    }

    public MainWindowViewModel()
    {
        // Workspaces?.Add(new BoltImageGalleryViewModel());
        Workspaces?.Add(new BrowserShellViewModel());
        Workspaces?.Add(new SearchResultsViewModel());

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