using System.Collections.ObjectModel;
using System.Windows.Input;
using ImageViewer_AVN.Commands;
using ImageViewer_AVN.DataModels;

namespace ImageViewer_AVN.ViewModels.Workspaces;

public class WorkspaceViewModel : ViewModelBase
{
    public int BackWorkspaceIndex = 0;

    public int ForwardWorkspaceIndex { get; set; }

    public string SearchString { get; set; } = "";

    public ObservableCollection<CommandViewModel> Commands { get; } = [];
    public event EventHandler? RequestClose;
    private ICommand? _closeCommand;
    public ICommand CloseCommand => _closeCommand ??= new RelayCommand(_ => OnRequestClose(), _ => CanClose());
    protected virtual bool CanClose() => true;
    private void OnRequestClose() => RequestClose?.Invoke(this, EventArgs.Empty);

    #region search

    // search region
    public string? SearchQuery { get; set; }

    public delegate Task BrowserSearchEventHandler(string? searchQuery);

    public event BrowserSearchEventHandler? BrowserSearch;
    private ICommand? _browserSearchCommand;

    public ICommand BrowserSearchCommand =>
        _browserSearchCommand ??=
            new RelayCommand(_ => OnBrowserSearch(SearchQuery), _ => CanBrowserSearch());

    protected virtual bool CanBrowserSearch() => true;
    private void OnBrowserSearch(string? searchQuery) => BrowserSearch?.Invoke(searchQuery);

    #endregion

    /// <summary>Asks the hosting shell to show <paramref name="workspace"/> in the current tab (with history).</summary>
    public event Action<WorkspaceViewModel>? NavigateToWorkspace;

    protected void RequestNavigate(WorkspaceViewModel workspace) => NavigateToWorkspace?.Invoke(workspace);

    /// <summary>
    /// Asks the hosting shell or window to open a page in a new tab, a new window or the library. Shells handle what
    /// they can (a browser shell: new tabs) and pass the rest up by raising this event themselves.
    /// </summary>
    public event Action<OpenRequest>? OpenRequested;

    protected internal void RequestOpen(OpenRequest request) => OpenRequested?.Invoke(request);

    protected WorkspaceViewModel()
    {
        Commands.Add(new CommandViewModel("CloseCommand", CloseCommand));
        Commands.Add(new CommandViewModel("BrowserSearchCommand", BrowserSearchCommand));
    }

    public virtual async void LoadContentAsync()
    {
    }
}