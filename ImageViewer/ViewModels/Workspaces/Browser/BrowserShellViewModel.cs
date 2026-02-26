using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Input;
using ImageViewer.Commands;
using ImageViewer.Data.Enums;
using ImageViewer.DataModels;
using ImageViewer.DataModels.Browser;
using ImageViewer.Interfaces;
using ImageViewer.View.Browser;
using Microsoft.Web.WebView2.Core;

namespace ImageViewer.ViewModels.Workspaces.Browser;

public class BrowserShellViewModel : WorkspaceViewModel
{
    // Browser Tabs
    private readonly Dictionary<int, BrowserTab> _browserTabs;

    // Content within each tab
    private ObservableCollection<WorkspaceViewModel>? _tabs;
    private WorkspaceViewModel? _selectedWorkspace;
    private bool _isDownloadPanelVisible;
    private string? _urlInput;
    private int _downloadBadgeCount;

    public ICommand BackCommand { get; }
    public ICommand ForwardCommand { get; }
    public ICommand RefreshCommand { get; }
    public ICommand HomeCommand { get; }
    public ICommand DownloadCommand { get; }
    public ICommand NewTabCommand { get; }
    public ICommand CloseTabCommand { get; }
    public ICommand OnBrowserShellSearchCommand { get; }

    public bool IsDownloadBadgeVisible => DownloadBadgeCount > 0;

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

    public DownloadPanelViewModel DownloadPanelVm { get; }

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

    public bool HasActiveDownloads => DownloadPanelVm.HasDownloads;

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

    public BrowserShellViewModel(ImportPanelViewModel importViewModel)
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
        _isDownloadPanelVisible = false;
        ImportPanelViewModel = importViewModel;

        DownloadPanelVm = new DownloadPanelViewModel();
        DownloadPanelVm.OnDownloadCompleted += OnDownloadCompleted;
        BackCommand = new RelayCommand(_ => OnBack());
        ForwardCommand = new RelayCommand(_ => OnForward());
        RefreshCommand = new RelayCommand(async _ => await OnRefresh());
        HomeCommand = new RelayCommand(_ => OnHome());
        DownloadCommand = new RelayCommand(_ => OnDownload());
        NewTabCommand = new RelayCommand(_ => OnNewTab());
        CloseTabCommand = new RelayCommand(id => OnCloseTab((int?)id));
        OnBrowserShellSearchCommand = new RelayCommand(_ => OnBrowserShellSearch());
    }

    private void ReplaceCurrentWorkspace(WorkspaceViewModel workspace)
    {
        // if (workspace is HomePageViewModel)
        // {
        //     workspace.SearchQuery = "";
        //     workspace.SearchString = "";
        // }

        var replaceWorkspaceIndex = (SelectedWorkspace == null) ? 0 : Tabs.IndexOf(SelectedWorkspace);
        Tabs[replaceWorkspaceIndex] = workspace;
        SelectedWorkspace = Tabs[replaceWorkspaceIndex];

        switch (SelectedWorkspace)
        {
            case HomePageViewModel:
                SelectedWorkspace.SearchQuery = "";
                SelectedWorkspace.SearchString = "";
                UrlInput = SelectedWorkspace.SearchString;
                break;
            case SearchResultsViewModel:
                UrlInput = SelectedWorkspace.SearchString;
                break;
            case WebViewViewModel:
                UrlInput = SelectedWorkspace.SearchString;
                break;
        }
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
                webView.RegisterDownloadEvent += OnRegisterDownloadEvent;
                webView.RegisterImportIntent += OnRegisterImportEvent;
                webView.SourceChangeEvent += OnSourceChange;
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

    private void OnRegisterDownloadEvent(DownloadIntent downloadIntent)
    {
        DownloadPanelVm.OnAddDownloadIntent(downloadIntent);
    }

    private void OnRegisterImportEvent(ImportIntent intent)
    {
        ImportPanelViewModel.AddImportIntent(intent);
    }

    private void OnBack()
    {
        if (SelectedWorkspace is WebViewViewModel webVm && webVm.GoBack()) return;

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
        if (SelectedWorkspace is WebViewViewModel webVm && webVm.GoForward()) return;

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

    private void OnSourceChange(Uri navigationUri)
    {
        if (SelectedWorkspace == null) return;
        UrlInput = navigationUri.ToString();

        // finally replace displayed Workspace
        ReplaceCurrentWorkspace(SelectedWorkspace);
    }

    private async Task OnRefresh()
    {
        switch (SelectedWorkspace)
        {
            case WebViewViewModel webVm:
                webVm.Refresh();
                return;
            case SearchResultsViewModel:
                var searchView = new SearchResultsViewModel(UrlInput);
                var currIndex = (SelectedWorkspace == null) ? 0 : Tabs.IndexOf(SelectedWorkspace);
                var currTab = _browserTabs[currIndex];

                currTab.BrowserWorkspaces[currTab.SelectedWorkspaceIndex].BackWorkspaceIndex = currIndex;

                currTab.SelectedWorkspaceIndex++;
                ReplaceCurrentWorkspace(searchView);
                currTab.BrowserWorkspaces.Add(searchView);

                // await searchView.ExecuteDuckDuckGoSearch();
                await searchView.ExecuteGoogleSearch();
                return;
            case null:
                return;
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

    private void OnDownloadCompleted(object? sender, EventArgs e)
    {
        DownloadBadgeCount++;
        OnPropertyChanged(nameof(DownloadBadgeCount));
        OnPropertyChanged(nameof(IsDownloadBadgeVisible));
        try
        {
            if (sender is not DownloadIntent di) return;
            if (di.DownloadStatus == DownloadStatus.DownloadCompleted)
                _ = ImportPanelViewModel.EnqueueAsync(di.IntentId);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"BrowserShellViewModel > OnDownloadCompleted() Error :: {ex.Message}");
        }
    }

    private void OnDownload()
    {
        IsDownloadPanelVisible = !_isDownloadPanelVisible;
        if (IsDownloadPanelVisible)
            DownloadPanelVm.CalculateTimeSinceDownload();

        DownloadBadgeCount = 0;
        OnPropertyChanged(nameof(DownloadBadgeCount));
        OnPropertyChanged(nameof(IsDownloadBadgeVisible));

        // ImportPanelViewModel.UpdateImportStatusCommand.Execute(currentEnum);
    }

    private void OnNewTab()
    {
        var newIndex = Tabs.Count;
        Tabs.Add(new HomePageViewModel());
        _browserTabs.Add(newIndex, new BrowserTab { BrowserWorkspaces = { Tabs[newIndex] } });
        SelectedWorkspace = Tabs[newIndex];
    }

    private void OnCloseTab(int? tabId)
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

    private async void OnBrowserShellSearch()
    {
        try
        {
            await OnSearch(UrlInput);
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync("BrowserShellViewModel.cs > OnBrowserShellSearch() EXCEPTION: " +
                                               ex.Message);
        }
    }
}