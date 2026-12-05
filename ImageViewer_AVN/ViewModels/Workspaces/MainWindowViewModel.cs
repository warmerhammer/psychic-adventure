using System.Collections.ObjectModel;
using System.Collections.Specialized;
using ImageViewer_AVN.DataModels;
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
    private readonly LibraryShellViewModel? _libraryViewModel;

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
        _libraryViewModel = App.ServiceProvider.GetService<LibraryShellViewModel>();

        if (NavigationSidebarViewModel != null)
        {
            NavigationSidebarViewModel.NavigateEvent += OnNavigate;
            NavigationSidebarViewModel.LibraryShell = _libraryViewModel; // its collections list sits in the menu
        }
        if (_libraryViewModel != null)
        {
            Workspaces.Add(_libraryViewModel);
            _libraryViewModel.OpenRequested += Open;
            _libraryViewModel.NavRevealRequested += (_, _) => NavigationSidebarViewModel?.RevealLibrary();
        }

        if (_importManagerViewModel != null)
        {
            Workspaces.Add(_importManagerViewModel);
            // Load imports now (not only on first visit) so Steam installs left running last session resume.
            _ = _importManagerViewModel.InitializeAsync();
        }
        if (_browserShellViewModel != null)
        {
            Workspaces.Add(_browserShellViewModel);
            _browserShellViewModel.OpenRequested += Open;
        }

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
                    if (SelectedWorkspace is not null && SelectedWorkspace == _libraryViewModel)
                        return;
                    SelectedWorkspace = _libraryViewModel;
                    break;
            }

            OnPropertyChanged(nameof(SelectedWorkspace));
        }
        catch (Exception e)
        {
            await Console.Error.WriteLineAsync("MainWindowViewModel.cs > OnNavigate() EXCEPTION :: " + e.Message);
        }
    }

    /// <summary>
    /// Opens a page in this window (a browser tab, the Library) or in a new window: requests from this window's
    /// workspaces, and the first page of a window opened by <see cref="App.OpenNewMainWindow"/>.
    /// </summary>
    public void Open(OpenRequest request)
    {
        switch (request.Target)
        {
            case OpenTarget.NewWindow:
                App.OpenNewMainWindow(request with { Target = OpenTarget.Current });
                break;

            case OpenTarget.Library:
                ShowPage("Library");
                if (request.LibraryEntryId is { } id) _libraryViewModel?.ShowEntry(id);
                break;

            // A library entry here: its gallery in the Library page.
            case OpenTarget.Current when request.LibraryEntryId is { } entryId && _libraryViewModel != null:
                ShowPage("Library");
                if (_libraryViewModel.ShowEntry(entryId) &&
                    _libraryViewModel.Rows.OfType<EntryRowViewModel>().FirstOrDefault(r => r.Id == entryId) is { } row)
                    row.OpenCommand.Execute(null);
                break;

            // A web page here: the current browser tab.
            case OpenTarget.Current:
                ShowPage("Browser");
                _browserShellViewModel?.Open(request);
                break;

            // Background tabs open without leaving the page the user is on.
            case OpenTarget.NewTab:
                _browserShellViewModel?.Open(request);
                break;

            case OpenTarget.NewTabForeground:
                ShowPage("Browser");
                _browserShellViewModel?.Open(request);
                break;
        }
    }

    private void ShowPage(string title)
    {
        if (NavigationSidebarViewModel != null) NavigationSidebarViewModel.Navigate(title);
        else OnNavigate(this, title);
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