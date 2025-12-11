using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Input;
using ImageViewer.Commands;
using ImageViewer.Data.Enums;
using ImageViewer.DataModels.Browser;
using ImageViewer.Repos;

namespace ImageViewer.ViewModels.Workspaces.Browser;

public class SearchResultsViewModel : WorkspaceViewModel
{
    private readonly DuckDuckGoSearchRepo _duckDuckGoSearchRepo;
    private string _query = string.Empty;
    private SearchTab _activeTab = SearchTab.All;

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

    public ObservableCollection<SearchResult> AllResults { get; } = new();
    public ObservableCollection<ImageResult> ImageResults { get; } = new();

    public ICommand ShowAllTabCommand { get; }
    public ICommand ShowImagesTabCommand { get; }
    public ICommand NavigateCommand { get; }

    public SearchResultsViewModel(string? query)
    {
        DisplayName = "Search Results";

        _duckDuckGoSearchRepo = new DuckDuckGoSearchRepo();

        if (string.IsNullOrEmpty(query))
            query = "";
        _query = query;

        ShowAllTabCommand = new RelayCommand(_ => ActiveTab = SearchTab.All);
        ShowImagesTabCommand = new RelayCommand(_ => ActiveTab = SearchTab.Images);
        NavigateCommand = new RelayCommand(Navigate);
    }

    private void Navigate(object? parameter)
    {
        if (parameter is not string url || string.IsNullOrWhiteSpace(url))
            return;

        // Equivalent of onNavigate(url) – here we just open in default browser
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            // handle/log as needed
            Debug.WriteLine(ex);
        }
    }

    #region Seed Data

    public async Task ExecuteSearch()
    {
        if (string.IsNullOrWhiteSpace(Query))
            Query = "";
        var query = Query.Trim();

        var serpApiResults = await _duckDuckGoSearchRepo.DuckDuckGoSearch(query);

        SeedAllResults(serpApiResults?.OrganicResults ?? []);
        SeedImageResults(serpApiResults?.ImageResults ?? []);
    }

    private void SeedAllResults(List<OrganicResult> results)
    {
        foreach (var result in results)
        {
            AllResults.Add(new SearchResult
            {
                Id = AllResults.Count,
                Title = result.Title,
                Url = result.Link,
                Description = result.Snippet,
                Domain = result.Link,
            });
        }
    }

    private void SeedImageResults(List<InlineImageResult> results)
    {
        foreach (var result in results)
        {
            ImageResults.Add(new ImageResult
            {
                Id = ImageResults.Count,
                Title = result?.Title ?? "",
                Url = result?.Link ?? "",
                ImageUrl =
                    result?.Thumbnail ?? "",
                Source = result?.Image ?? "",
                Width = 400,
                Height = 300
            });
        }
    }

    #endregion
}