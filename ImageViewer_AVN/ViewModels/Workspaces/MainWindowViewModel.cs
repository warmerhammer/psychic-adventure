using System.Collections.ObjectModel;
using System.Collections.Specialized;
using ImageViewer_AVN.View;
using ImageViewer_AVN.ViewModels.Workspaces.Browser;
using ImageViewer_AVN.ViewModels.Workspaces.ImportManager;
using ImageViewer_AVN.ViewModels.Workspaces.Library;
using Microsoft.Extensions.DependencyInjection;

namespace ImageViewer_AVN.ViewModels.Workspaces;

public class MainWindowViewModel : WorkspaceViewModel
{
    private ObservableCollection<WorkspaceViewModel>? _workspaces;
    private readonly BrowserShellViewModel? _browserShellViewModel;
    private readonly ImportManagerViewModel? _importManagerViewModel;
    private readonly BoltImageGalleryViewModel? _boltImageGalleryViewModel;
    private readonly GalleryViewModel? _galleryViewModel;
    private readonly PageViewViewModel? _pageViewViewModel;

    public NavigationSidebarViewModel? NavigationSidebarViewModel { get; }

    private ObservableCollection<WorkspaceViewModel> Workspaces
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
        if (App.ServiceProvider == null) return;
        NavigationSidebarViewModel = App.ServiceProvider.GetService<NavigationSidebarViewModel>();
        _browserShellViewModel = App.ServiceProvider.GetService<BrowserShellViewModel>();
        _importManagerViewModel = App.ServiceProvider.GetService<ImportManagerViewModel>();
        _boltImageGalleryViewModel = App.ServiceProvider.GetService<BoltImageGalleryViewModel>();
        _galleryViewModel = App.ServiceProvider.GetService<GalleryViewModel>();
        _pageViewViewModel = App.ServiceProvider.GetService<PageViewViewModel>();

        if (NavigationSidebarViewModel != null)
            NavigationSidebarViewModel.NavigateEvent += OnNavigate;
        if (_boltImageGalleryViewModel != null)
        {
            _boltImageGalleryViewModel.OpenGalleryEvent += async (_, guid) =>
            {
                if (_galleryViewModel == null) return;
                _galleryViewModel.OpenPageEvent += (_, currentGame) =>
                {
                    if (_pageViewViewModel == null) return;
                    _pageViewViewModel?.Show(currentGame, _galleryViewModel.CoverThumb);
                    OnNavigate(this, "Page View");
                };
                await _galleryViewModel.Show(guid);
                OnNavigate(this, "Gallery");
            };
            Workspaces.Add(_boltImageGalleryViewModel);
        }

        if (_importManagerViewModel != null)
        {
            Workspaces.Add(_importManagerViewModel);
            // Load imports now (not only on first visit) so Steam installs left running last session resume.
            _ = _importManagerViewModel.InitializeAsync();
        }
        if (_browserShellViewModel != null)
            Workspaces.Add(_browserShellViewModel);

        if (Workspaces is { Count: > 0 })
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
                case "Import Manager":
                    if (SelectedWorkspace is not null && SelectedWorkspace == _importManagerViewModel)
                        return;
                    if (_importManagerViewModel is null) return;
                    SelectedWorkspace = _importManagerViewModel;
                    await _importManagerViewModel.InitializeAsync();
                    break;
                case "Library":
                    if (SelectedWorkspace is not null && SelectedWorkspace == _boltImageGalleryViewModel)
                        return;
                    SelectedWorkspace = _boltImageGalleryViewModel;
                    break;
                case "Gallery":
                    if (SelectedWorkspace is not null && SelectedWorkspace == _galleryViewModel) return;
                    SelectedWorkspace = _galleryViewModel;
                    break;
                case "Page View":
                    if (SelectedWorkspace is not null && SelectedWorkspace == _pageViewViewModel) return;
                    SelectedWorkspace = _pageViewViewModel;
                    break;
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