using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using ImageViewer.Data.Enums;
using ImageViewer.DataModels;
using ImageViewer.DataModels.Browser;
using ImageViewer.Repos;
using Wpf.Ui.Input;
using static System.String;
using RelayCommand = ImageViewer.Commands.RelayCommand;

namespace ImageViewer.ViewModels.Workspaces.Browser;

public class SearchResultsViewModel : WorkspaceViewModel
{
    private readonly DuckDuckGoSearchRepo _duckDuckGoSearchRepo;
    private readonly GoogleSearchRepo _googleSearchRepo;
    private string _query;
    private bool _isLoaderVisible;
    private SearchTab _activeTab = SearchTab.All;
    private bool _isMoreButtonEnabled = true;
    private List<OrganicResult> _cacheNextResults = new();
    private List<GoogleImages> _cacheGoogleImageResults = new();
    private string _loaderText;

    public string Query
    {
        get => _query;
        set
        {
            if (_query != value)
            {
                _query = value;
                OnPropertyChanged(nameof(Query));
            }
        }
    }

    public string LoaderText
    {
        get => _loaderText;
        set
        {
            if (_loaderText != value)
            {
                _loaderText = value;
                OnPropertyChanged(nameof(LoaderText));
            }
        }
    }

    public SearchTab ActiveTab
    {
        get => _activeTab;
        set
        {
            if (_activeTab != value)
            {
                _activeTab = value;
                OnPropertyChanged(nameof(ActiveTab));
            }
        }
    }

    public bool IsLoaderVisible
    {
        get => _isLoaderVisible;
        set
        {
            if (_isLoaderVisible != value)
            {
                _isLoaderVisible = value;
                OnPropertyChanged(nameof(IsLoaderVisible));
            }
        }
    }

    public bool IsMoreButtonEnabled
    {
        get => _isMoreButtonEnabled;
        set
        {
            if (_isMoreButtonEnabled != value)
            {
                _isMoreButtonEnabled = value;
                OnPropertyChanged(nameof(IsMoreButtonEnabled));
            }
        }
    }

    public ObservableCollection<SearchResult> AllResults { get; } = new();
    public ObservableCollection<ImageResult> ImageResults { get; } = new();
    public ICommand ShowAllTabCommand { get; }
    public ICommand ShowImagesTabCommand { get; }
    public ICommand NavigateCommand { get; }
    public ICommand MoreResultsCommand { get; }

    public SearchResultsViewModel()
    {
        DisplayName = "Search results";
        _query = "";
        _isLoaderVisible = true;
        _loaderText = "Loading...";

        _duckDuckGoSearchRepo = new DuckDuckGoSearchRepo();
        _googleSearchRepo = new GoogleSearchRepo();
        ShowAllTabCommand = new RelayCommand(OnAllTabClicked);
        ShowImagesTabCommand = new RelayCommand(OnImageTabClicked);
        NavigateCommand = new RelayCommand(Navigate);
        MoreResultsCommand = new AsyncRelayCommand(OnMoreResultsClicked);
    }

    public SearchResultsViewModel(string? query)
    {
        DisplayName = "Search: " + query;
        _isLoaderVisible = true;
        _loaderText = "Loading...";
        if (IsNullOrEmpty(query))
            query = "";
        _query = query;
        _duckDuckGoSearchRepo = new DuckDuckGoSearchRepo();
        _googleSearchRepo = new GoogleSearchRepo();

        ShowAllTabCommand = new RelayCommand(OnAllTabClicked);
        ShowImagesTabCommand = new RelayCommand(OnImageTabClicked);
        NavigateCommand = new RelayCommand(Navigate);
        MoreResultsCommand = new AsyncRelayCommand(OnMoreResultsClicked);
    }

    private void Navigate(object? parameter)
    {
        if (parameter is not string url || IsNullOrWhiteSpace(url))
            return;

        // Equivalent of onNavigate(url) – here we just open in default browser
        try
        {
            SearchQuery = url;
            BrowserSearchCommand.Execute(url);
        }
        catch (Exception ex)
        {
            // handle/log as needed
            Debug.WriteLine(ex);
        }
    }

    public async Task ExecuteDuckDuckGoSearch()
    {
        if (IsNullOrWhiteSpace(Query))
            Query = "";
        var query = Query.Trim();

        try
        {
            var serpApiResults = await _duckDuckGoSearchRepo.DuckDuckGoSearch(query, AllResults.Count);

            switch (serpApiResults?.OrganicResults.Count)
            {
                case 0:
                    LoaderText = "No Search Results Found";
                    IsMoreButtonEnabled = false;
                    break;
                case > 0:
                    IsLoaderVisible = false;
                    SeedAllResults(serpApiResults?.OrganicResults ?? []);
                    IsMoreButtonEnabled = true;
                    break;
            }
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync($"SearchResultsViewModel > ExecuteSearch() :: Error :: {ex.Message}");
        }

        // store next results for efficient loading
        await CacheSearchResults();
    }

    public async Task ExecuteGoogleSearch()
    {
        if (IsNullOrWhiteSpace(Query))
            Query = "";
        var query = Query.Trim();

        try
        {
            var googleSearchResults = await _googleSearchRepo.GoogleSearchApi(query ?? "") ??
                                      throw new Exception("Google Search API returned null");

            switch (googleSearchResults?.OrganicResults.Count)
            {
                case 0:
                    LoaderText = "No Search Results Found";
                    IsMoreButtonEnabled = false;
                    break;
                case > 0:
                    IsLoaderVisible = false;
                    IsMoreButtonEnabled = true;
                    break;
            }

            if (googleSearchResults == null) return;
            SeedAllResults(googleSearchResults.OrganicResults);
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync(
                $"SearchResultsViewModel > ExecuteGoogleSearch() :: Error :: {ex.Message}");
        }

        await CacheSearchResults();
    }

    private async Task CacheSearchResults()
    {
        // store next results for efficient loading
        try
        {
            if (AllResults == null || AllResults?.Count == 0) return;
            var nextResults = await _googleSearchRepo.GoogleSearchApi(Query ?? "", AllResults!.Count + 1) ??
                              throw new Exception("ExecuteGoogleSearch() :: No Results Found");

            if (nextResults?.OrganicResults is not { Count: > 0 })
            {
                IsMoreButtonEnabled = false;
                return;
            }

            _cacheNextResults = nextResults?.OrganicResults ?? [];
        }
        catch (Exception ex)
        {
            LoaderText = "There was an error while searching. Please try again later.";
            IsMoreButtonEnabled = true;
            await Console.Error.WriteLineAsync(
                $"SearchResultsViewModel > ExecuteGoogleSearch() cache :: Error :: {ex.Message}");
        }
    }

    private async Task ExecuteGoogleImageSearch()
    {
        if (IsNullOrWhiteSpace(Query))
            Query = "";
        var query = Query.Trim();

        try
        {
            var googleImageResults = await _googleSearchRepo.GoogleImagesApi(query ?? "") ??
                                     throw new Exception("Google Search API returned null");

            if (googleImageResults?.ImageResults == null) return;
            SeedGoogleImageResults(googleImageResults.ImageResults);
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync(
                $"SearchResultsViewModel > ExecuteGoogleImageSearch() :: Error :: {ex.Message}");
        }

        await CacheGoogleImageResults();
    }

    private async Task CacheGoogleImageResults()
    {
        // store next results for efficient loading
        try
        {
            if (AllResults?.Count == 0) return;
            var nextGoogleImageResults = await _googleSearchRepo.GoogleImagesApi(Query ?? "", AllResults!.Count + 1) ??
                                         throw new Exception("ExecuteGoogleSearch() :: No Results Found");
            if (nextGoogleImageResults?.ImageResults is not { Count: > 0 })
            {
                IsMoreButtonEnabled = false;
                return;
            }

            _cacheGoogleImageResults = nextGoogleImageResults.ImageResults;
        }
        catch (Exception ex)
        {
            LoaderText = "There was an error while searching. Please try again later.";
            IsMoreButtonEnabled = true;
            await Console.Error.WriteLineAsync(
                $"SearchResultsViewModel > ExecuteGoogleSearch() cache :: Error :: {ex.Message}");
        }
    }

    private static string GetSiteNameFromUrl(string url)
    {
        try
        {
            var uri = new Uri(url);
            var host = uri.Host; // e.g., "www.yelp.com"

            // Remove "www."
            if (host.StartsWith("www.", StringComparison.OrdinalIgnoreCase))
                host = host[4..];

            // Take only the first portion: "yelp.com" → "yelp"

            var pieces = host.Split('.');
            var name = pieces[^2];
            // Capitalize first letter for display
            return char.ToUpper(name[0]) + name[1..];
        }
        catch
        {
            return string.Empty;
        }
    }

    #region Seed Data

    private void SeedAllResults(List<OrganicResult> results)
    {
        var resultsSortedByPosition = results.OrderBy(r => r.Position);

        foreach (var result in resultsSortedByPosition)
        {
            var truncatedTitle = GetSiteNameFromUrl(result.Link);

            AllResults.Add(new SearchResult
            {
                Id = result.Position,
                Title = result.Title,
                Url = result.Link,
                Description = result.Snippet,
                Domain = result.Link,
                ThumbnailSrc = result.Favicon,
                TruncatedTitle = truncatedTitle
            });
        }
    }

    private void SeedGoogleImageResults(List<GoogleImages> results)
    {
        var resultsSortedByPosition = results.OrderBy(r => r.Position);

        foreach (var result in resultsSortedByPosition)
        {
            ImageResults?.Add(new ImageResult
            {
                Id = AllResults.Count,
                Title = result?.Title ?? "",
                Url = result?.Link ?? "",
                ImageUrl = result?.Thumbnail ?? "",
                Source = result?.Source ?? "",
                Width = 400,
                Height = 300
            });
        }
    }

    #endregion

    # region Events

    private void OnAllTabClicked(object? parameter)
    {
        IsLoaderVisible = true;
        ActiveTab = SearchTab.All;

        switch (AllResults.Count)
        {
            case 0:
                LoaderText = "No Search Results Found";
                IsMoreButtonEnabled = false;
                break;
            case > 0:
                IsLoaderVisible = false;
                IsMoreButtonEnabled = true;
                break;
        }
    }

    private async void OnImageTabClicked(object? parameter)
    {
        try
        {
            IsLoaderVisible = true;
            ActiveTab = SearchTab.Images;

            if (ImageResults.Count == 0)
                await ExecuteGoogleImageSearch();

            switch (ImageResults.Count)
            {
                case 0:
                    LoaderText = "No Image Results Found.";
                    IsMoreButtonEnabled = false;
                    break;
                case > 0:
                    IsLoaderVisible = false;
                    IsMoreButtonEnabled = true;
                    break;
            }
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync(
                $"SearchResultsViewModel > OnImageTabClicked() :: Error :: {ex.Message}");
        }
    }

    private async Task OnMoreResultsClicked()
    {
        switch (ActiveTab)
        {
            case SearchTab.All when _cacheNextResults.Count == 0 && AllResults.Count == 0:
                LoaderText = "No Search Results Found.";
                IsMoreButtonEnabled = false;
                return;
            case SearchTab.Images when _cacheGoogleImageResults?.Count == 0 && ImageResults.Count == 0:
                LoaderText = "No Image Results Found";
                IsMoreButtonEnabled = false;
                return;
        }

        IsLoaderVisible = false;
        IsMoreButtonEnabled = true;

        if (_cacheGoogleImageResults?.Count > 0 && ActiveTab == SearchTab.Images)
        {
            SeedGoogleImageResults(_cacheGoogleImageResults);
            _cacheGoogleImageResults.Clear();
            await CacheGoogleImageResults();
        }
        else if (_cacheNextResults?.Count > 0 && ActiveTab == SearchTab.All)
        {
            SeedAllResults(_cacheNextResults);
            _cacheNextResults.Clear();
            await CacheSearchResults();
        }
        else
        {
            IsMoreButtonEnabled = false;
        }
    }

    #endregion
}