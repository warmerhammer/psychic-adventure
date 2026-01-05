using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Input;
using ImageViewer.Commands;
using ImageViewer.Repos;

namespace ImageViewer.ViewModels;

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

    protected WorkspaceViewModel()
    {
        Commands.Add(new CommandViewModel("CloseCommand", CloseCommand));
        Commands.Add(new CommandViewModel("BrowserSearchCommand", BrowserSearchCommand));
    }

    public virtual async void LoadContentAsync()
    {
    }
}