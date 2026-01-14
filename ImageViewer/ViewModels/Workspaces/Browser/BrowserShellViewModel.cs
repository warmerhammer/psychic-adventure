using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Input;
using ImageViewer.Commands;
using ImageViewer.Data.Enums;
using ImageViewer.DataModels;
using ImageViewer.DataModels.Browser;
using ImageViewer.View.Browser;

namespace ImageViewer.ViewModels.Workspaces.Browser;

public class BrowserShellViewModel : WorkspaceViewModel
{
    // Browser Tabs
    private readonly Dictionary<int, BrowserTab> _browserTabs;

    // Content within each tab
    private ObservableCollection<WorkspaceViewModel>? _tabs;
    private WorkspaceViewModel? _selectedWorkspace;
    private ObservableCollection<ImportIntent> _importIntents;
    private ObservableCollection<DownloadIntent> _downloadIntents;
    private bool _isDownloadPanelVisible;
    private string? _urlInput;
    private Visibility _downloadsBadgeVisibility;
    private int _downloadBadgeCount;

    public ICommand BackCommand { get; }
    public ICommand ForwardCommand { get; }
    public ICommand RefreshCommand { get; }
    public ICommand HomeCommand { get; }
    public ICommand DownloadCommand { get; }
    public ICommand NewTabCommand { get; }
    public ICommand CloseTabCommand { get; }
    public ICommand OnBrowserShellSearchCommand { get; }

    public Visibility DownloadsBadgeVisibility
    {
        get => _downloadsBadgeVisibility;
        set
        {
            if (_downloadsBadgeVisibility == value) return;
            _downloadsBadgeVisibility = value;
            OnPropertyChanged(nameof(DownloadsBadgeVisibility));
        }
    }

    public string? UrlInput
    {
        get => _urlInput;
        set
        {
            _urlInput = value;
            OnPropertyChanged(nameof(UrlInput));
        }
    }

    public ObservableCollection<WorkspaceViewModel> Tabs
    {
        get
        {
            if (_tabs == null)
            {
                _tabs = (ObservableCollection<WorkspaceViewModel>)[];
                _tabs.CollectionChanged += OnWorkspacesChanged;
            }

            if (_tabs.Count == 0)
                _tabs.Add(new HomePageViewModel());

            return _tabs;
        }

        set
        {
            if (value != _tabs)
            {
                _tabs = value;
                OnPropertyChanged(nameof(Tabs));
            }
        }
    }

    public WorkspaceViewModel? SelectedWorkspace
    {
        get => _selectedWorkspace;
        set
        {
            if (_selectedWorkspace != value)
            {
                _selectedWorkspace = value;
                OnPropertyChanged(nameof(SelectedWorkspace));
            }
        }
    }

    public ImportPanelViewModel ImportPanelViewModel { get; }

    public DownloadPanelViewModel DownloadPanelViewModel { get; }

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

    public int DownloadBadgeCount
    {
        get => _downloadBadgeCount;
        set
        {
            if (_downloadBadgeCount == value) return;
            _downloadBadgeCount = value;
            OnPropertyChanged(nameof(DownloadBadgeCount));
        }
    }

    public bool IsDownloadPanelVisible
    {
        get => _isDownloadPanelVisible;
        set
        {
            if (_isDownloadPanelVisible == value) return;
            _isDownloadPanelVisible = value;
            OnPropertyChanged(nameof(IsDownloadPanelVisible));
        }
    }

    public BrowserShellViewModel()
    {
        DisplayName = "Browser";
        if (Tabs is { Count: > 0 })
            _selectedWorkspace = Tabs[0];
        _browserTabs = new Dictionary<int, BrowserTab>
        {
            {
                0, new BrowserTab { BrowserWorkspaces = { Tabs[0] } }
            }
        };

        DownloadBadgeCount = 1;
        _importIntents = [];
        _downloadIntents = [];
        _isDownloadPanelVisible = false;
        DownloadIntents.CollectionChanged += OnDownloadsChanged;
        DownloadPanelViewModel = new DownloadPanelViewModel();
        ImportPanelViewModel = new ImportPanelViewModel();
        BackCommand = new RelayCommand(_ => OnBack());
        ForwardCommand = new RelayCommand(_ => OnForward());
        RefreshCommand = new RelayCommand(_ => OnRefresh());
        HomeCommand = new RelayCommand(_ => OnHome());
        DownloadCommand = new RelayCommand(_ => OnDownload());
        NewTabCommand = new RelayCommand(_ => OnNewTab());
        CloseTabCommand = new RelayCommand(id => OnCloseTab((int)id));
        OnBrowserShellSearchCommand = new RelayCommand(_ => OnBrowserShellSearch());
    }

    private void ReplaceCurrentWorkspace(WorkspaceViewModel workspace)
    {
        SelectedWorkspace!.SearchString = UrlInput ?? "";
        var replaceWorkspaceIndex = (SelectedWorkspace == null) ? 0 : Tabs.IndexOf(SelectedWorkspace);
        Tabs[replaceWorkspaceIndex] = workspace;
        SelectedWorkspace = Tabs[replaceWorkspaceIndex];
        UrlInput = SelectedWorkspace.SearchString;
        if (workspace is HomePageViewModel) workspace.SearchQuery = "";
    }

    private async Task OnSearch(string? searchString)
    {
        if (string.IsNullOrEmpty(searchString))
            searchString = "";

        var intent = OmniboxClassifier.Classify(searchString);

        var currTabIndex = (SelectedWorkspace == null) ? 0 : Tabs.IndexOf(SelectedWorkspace);
        var currTab = _browserTabs[currTabIndex];
        var newIndex = currTab.BrowserWorkspaces.Count; // increments index

        switch (intent.Kind)
        {
            case OmniboxIntentKind.Navigate:
                if (SelectedWorkspace!.SearchString == intent.NavigateUri) break;
                UrlInput = intent?.NavigateUri ?? "";
                var webView = new WebViewViewModel(intent?.NavigateUri ?? "");
                currTab.BrowserWorkspaces.Add(webView);
                currTab.BrowserWorkspaces[newIndex].SearchString = UrlInput;
                ImportPanelViewModel.IsVisible = true;
                ReplaceCurrentWorkspace(webView);
                break;
            case OmniboxIntentKind.Search:
                if (SelectedWorkspace!.SearchString == intent.SearchQuery) break;
                UrlInput = intent.SearchQuery;
                var searchView = new SearchResultsViewModel(intent.SearchQuery);
                currTab.BrowserWorkspaces.Add(searchView);
                currTab.BrowserWorkspaces[newIndex].SearchString = UrlInput ?? "";
                ImportPanelViewModel.IsVisible = false;
                ReplaceCurrentWorkspace(searchView);
                // await searchView.ExecuteDuckDuckGoSearch();
                await searchView.ExecuteGoogleSearch();
                break;
            default:
                break;
        }

        currTab.BrowserWorkspaces[newIndex].BackWorkspaceIndex = currTab.SelectedWorkspaceIndex;
        currTab.SelectedWorkspaceIndex = newIndex;
    }

    private void OnBack()
    {
        var currTabIndex = (SelectedWorkspace == null) ? 0 : Tabs.IndexOf(SelectedWorkspace);
        var currTab = _browserTabs[currTabIndex];
        var backIndex = currTab.BrowserWorkspaces[currTab.SelectedWorkspaceIndex].BackWorkspaceIndex;

        if (backIndex == currTab.SelectedWorkspaceIndex) return;
        if (currTab.BrowserWorkspaces.Count <= 1 || currTab.SelectedWorkspaceIndex <= 0) return;
        currTab.BrowserWorkspaces[backIndex].ForwardWorkspaceIndex = currTab.SelectedWorkspaceIndex;
        currTab.SelectedWorkspaceIndex = backIndex;

        // finally replace currently displayed Workspace
        ReplaceCurrentWorkspace(currTab.BrowserWorkspaces[backIndex]);
    }

    private void OnForward()
    {
        var currTabIndex = (SelectedWorkspace == null) ? 0 : Tabs.IndexOf(SelectedWorkspace);
        var currTab = _browserTabs[currTabIndex];
        var forwardIndex = currTab.BrowserWorkspaces[currTab.SelectedWorkspaceIndex].ForwardWorkspaceIndex;

        if (currTab.BrowserWorkspaces.Count <= 1 ||
            currTab.SelectedWorkspaceIndex >= currTab.BrowserWorkspaces.Count - 1) return;
        currTab.BrowserWorkspaces[forwardIndex].BackWorkspaceIndex = currTab.SelectedWorkspaceIndex;
        currTab.SelectedWorkspaceIndex = forwardIndex;

        // finally replace displayed Workspace
        ReplaceCurrentWorkspace(currTab.BrowserWorkspaces[forwardIndex]);
    }

    private async Task OnRefresh()
    {
        if (SelectedWorkspace is null) return;
        if (SelectedWorkspace.GetType() == typeof(SearchResultsViewModel))
        {
            var searchView = new SearchResultsViewModel(UrlInput);
            var currIndex = (SelectedWorkspace == null) ? 0 : Tabs.IndexOf(SelectedWorkspace);
            var currTab = _browserTabs[currIndex];

            currTab.BrowserWorkspaces[currTab.SelectedWorkspaceIndex].BackWorkspaceIndex = currIndex;

            currTab.SelectedWorkspaceIndex++;
            ReplaceCurrentWorkspace(searchView);
            currTab.BrowserWorkspaces.Add(searchView);

            // await searchView.ExecuteDuckDuckGoSearch();
            await searchView.ExecuteGoogleSearch();
        }
    }

    private void OnHome()
    {
        if (SelectedWorkspace is null) return;
        if (SelectedWorkspace.GetType() == typeof(HomePageViewModel)) return;

        var currIndex = (SelectedWorkspace == null) ? 0 : Tabs.IndexOf(SelectedWorkspace);
        var currTab = _browserTabs[currIndex];

        var newHomePageView = new HomePageViewModel();
        currTab.BrowserWorkspaces.Add(newHomePageView);
        var tmpBackWorkSpaceIdx = currTab.SelectedWorkspaceIndex;
        currTab.SelectedWorkspaceIndex = currTab.BrowserWorkspaces.Count - 1;
        currTab.BrowserWorkspaces[currTab.SelectedWorkspaceIndex].BackWorkspaceIndex = tmpBackWorkSpaceIdx;

        ReplaceCurrentWorkspace(newHomePageView);
    }

    private int currentEnum = 1;

    private void OnDownloadsChanged(object? sender, EventArgs e)
    {
        DownloadsBadgeVisibility = DownloadBadgeCount > 0 ? Visibility.Visible : Visibility.Hidden;

        OnPropertyChanged(nameof(DownloadIntents));
        OnPropertyChanged(nameof(DownloadBadgeCount));
        OnPropertyChanged(nameof(DownloadsBadgeVisibility));
    }

    private void OnDownload()
    {
        IsDownloadPanelVisible = !_isDownloadPanelVisible;
        DownloadsBadgeVisibility = Visibility.Hidden;
        ImportPanelViewModel.UpdateImportStatusCommand.Execute(currentEnum);

        if (currentEnum == 5)
        {
            currentEnum = 0;
        }
        else
        {
            currentEnum++;
        }
    }

    private void OnNewTab()
    {
        var newIndex = Tabs.Count;
        Tabs.Add(new HomePageViewModel());
        _browserTabs.Add(newIndex, new BrowserTab { BrowserWorkspaces = { Tabs[newIndex] } });
        SelectedWorkspace = Tabs[newIndex];
    }

    private void OnCloseTab(int tabId)
    {
        /* logic */
    }

    private void OnWorkspacesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems != null && e.NewItems.Count != 0)
            foreach (WorkspaceViewModel workspace in e.NewItems)
            {
                workspace.RequestClose += OnWorkspaceRequestClose;
                workspace.BrowserSearch += OnSearch;
            }

        if (e.OldItems != null && e.OldItems.Count != 0)
            foreach (WorkspaceViewModel workspace in e.OldItems)
            {
                workspace.RequestClose -= OnWorkspaceRequestClose;
                workspace.BrowserSearch -= OnSearch;
            }
    }

    private void OnWorkspaceRequestClose(object? sender, EventArgs e)
    {
        if (sender is not WorkspaceViewModel ws) return;
        ws.RequestClose -= OnWorkspaceRequestClose; // clean up
        Tabs.Remove(ws);
    }

    private void OnBrowserShellSearch()
    {
        OnSearch(UrlInput);
    }
}