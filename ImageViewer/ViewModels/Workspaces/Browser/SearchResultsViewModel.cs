using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Input;
using ImageViewer.Commands;
using ImageViewer.Data.Enums;
using ImageViewer.DataModels.Browser;

namespace ImageViewer.ViewModels.Workspaces.Browser;

public class SearchResultsViewModel : WorkspaceViewModel
{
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

    public SearchResultsViewModel()
    {
        // Sample data – mirrors your TypeScript arrays
        _query = "Test";

        SeedAllResults();
        SeedImageResults();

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

    private void SeedAllResults()
    {
        AllResults.Add(new SearchResult
        {
            Id = 1,
            Title = "Understanding Web Search: A Complete Guide",
            Url = "https://example.com/web-search-guide",
            Description =
                "Learn everything about how modern web search engines work, from crawling and indexing to ranking algorithms and user experience design.",
            Domain = "example.com"
        });
        AllResults.Add(new SearchResult
        {
            Id = 2,
            Title = "Best Practices for Search Engine Optimization",
            Url = "https://seo-guide.com/best-practices",
            Description =
                "Comprehensive guide covering the latest SEO techniques, including on-page optimization, link building, and technical SEO improvements.",
            Domain = "seo-guide.com"
        });
        AllResults.Add(new SearchResult
        {
            Id = 3,
            Title = "How Search Algorithms Work - Technical Deep Dive",
            Url = "https://techblog.com/search-algorithms",
            Description =
                "An in-depth exploration of search ranking algorithms, including PageRank, semantic search, and machine learning applications in search.",
            Domain = "techblog.com"
        });
        AllResults.Add(new SearchResult
        {
            Id = 4,
            Title = "Modern Search UX Design Patterns",
            Url = "https://designpatterns.com/search-ux",
            Description =
                "Explore the latest user experience patterns for search interfaces, including autocomplete, filters, and result presentation strategies.",
            Domain = "designpatterns.com"
        });
        AllResults.Add(new SearchResult
        {
            Id = 5,
            Title = "Building a Search Engine from Scratch",
            Url = "https://dev-tutorials.com/search-engine",
            Description =
                "Step-by-step tutorial on creating your own search engine, covering indexing, query processing, and result ranking.",
            Domain = "dev-tutorials.com"
        });
        AllResults.Add(new SearchResult
        {
            Id = 6,
            Title = "Voice Search and the Future of Information Retrieval",
            Url = "https://future-tech.com/voice-search",
            Description =
                "Examining how voice search is changing the way users interact with search engines and what it means for content creators.",
            Domain = "future-tech.com"
        });
        AllResults.Add(new SearchResult
        {
            Id = 7,
            Title = "Search Analytics: Measuring What Matters",
            Url = "https://analytics-pro.com/search-metrics",
            Description =
                "Key metrics and KPIs for evaluating search performance, including click-through rates, bounce rates, and user engagement.",
            Domain = "analytics-pro.com"
        });
        AllResults.Add(new SearchResult
        {
            Id = 8,
            Title = "Natural Language Processing in Search",
            Url = "https://ai-research.com/nlp-search",
            Description =
                "How natural language processing and understanding are revolutionizing search engines and improving result relevance.",
            Domain = "ai-research.com"
        });
    }

    private void SeedImageResults()
    {
        ImageResults.Add(new ImageResult
        {
            Id = 1,
            Title = "Search Interface Design",
            Url = "https://images.example.com/search-ui-1",
            ImageUrl =
                "https://images.pexels.com/photos/270404/pexels-photo-270404.jpeg?auto=compress&cs=tinysrgb&w=400",
            Source = "example.com",
            Width = 400,
            Height = 300
        });

        ImageResults.Add(new ImageResult
        {
            Id = 2,
            Title = "Modern Search Bar",
            Url = "https://images.example.com/search-bar-2",
            ImageUrl =
                "https://images.pexels.com/photos/1089438/pexels-photo-1089438.jpeg?auto=compress&cs=tinysrgb&w=400",
            Source = "designhub.com",
            Width = 400,
            Height = 300
        });

        ImageResults.Add(new ImageResult
        {
            Id = 3,
            Title = "Data Visualization",
            Url = "https://images.example.com/data-viz-3",
            ImageUrl =
                "https://images.pexels.com/photos/669615/pexels-photo-669615.jpeg?auto=compress&cs=tinysrgb&w=400",
            Source = "dataviz.com",
            Width = 400,
            Height = 300
        });

        ImageResults.Add(new ImageResult
        {
            Id = 4,
            Title = "Search Analytics Dashboard",
            Url = "https://images.example.com/dashboard-4",
            ImageUrl =
                "https://images.pexels.com/photos/590022/pexels-photo-590022.jpeg?auto=compress&cs=tinysrgb&w=400",
            Source = "analytics.com",
            Width = 400,
            Height = 300
        });

        ImageResults.Add(new ImageResult
        {
            Id = 5,
            Title = "Search Algorithm Concept",
            Url = "https://images.example.com/algorithm-5",
            ImageUrl =
                "https://images.pexels.com/photos/577585/pexels-photo-577585.jpeg?auto=compress&cs=tinysrgb&w=400",
            Source = "techconcepts.com",
            Width = 400,
            Height = 300
        });

        ImageResults.Add(new ImageResult
        {
            Id = 6,
            Title = "Mobile Search Experience",
            Url = "https://images.example.com/mobile-6",
            ImageUrl =
                "https://images.pexels.com/photos/607812/pexels-photo-607812.jpeg?auto=compress&cs=tinysrgb&w=400",
            Source = "mobileui.com",
            Width = 400,
            Height = 300
        });

        ImageResults.Add(new ImageResult
        {
            Id = 7,
            Title = "Search Engine Technology",
            Url = "https://images.example.com/tech-7",
            ImageUrl =
                "https://images.pexels.com/photos/1181675/pexels-photo-1181675.jpeg?auto=compress&cs=tinysrgb&w=400",
            Source = "techblog.com",
            Width = 400,
            Height = 300
        });

        ImageResults.Add(new ImageResult
        {
            Id = 8,
            Title = "Voice Search Interface",
            Url = "https://images.example.com/voice-8",
            ImageUrl =
                "https://images.pexels.com/photos/4523926/pexels-photo-4523926.jpeg?auto=compress&cs=tinysrgb&w=400",
            Source = "voicetech.com",
            Width = 400,
            Height = 300
        });

        ImageResults.Add(new ImageResult
        {
            Id = 9,
            Title = "Search Results Page",
            Url = "https://images.example.com/serp-9",
            ImageUrl =
                "https://images.pexels.com/photos/1181244/pexels-photo-1181244.jpeg?auto=compress&cs=tinysrgb&w=400",
            Source = "webdesign.com",
            Width = 400,
            Height = 300
        });

        ImageResults.Add(new ImageResult
        {
            Id = 10,
            Title = "AI Search Technology",
            Url = "https://images.example.com/ai-10",
            ImageUrl =
                "https://images.pexels.com/photos/8386440/pexels-photo-8386440.jpeg?auto=compress&cs=tinysrgb&w=400",
            Source = "aitech.com",
            Width = 400,
            Height = 300
        });

        ImageResults.Add(new ImageResult
        {
            Id = 11,
            Title = "Search Index Structure",
            Url = "https://images.example.com/index-11",
            ImageUrl =
                "https://images.pexels.com/photos/1181263/pexels-photo-1181263.jpeg?auto=compress&cs=tinysrgb&w=400",
            Source = "databases.com",
            Width = 400,
            Height = 300
        });

        ImageResults.Add(new ImageResult
        {
            Id = 12,
            Title = "User Search Behavior",
            Url = "https://images.example.com/behavior-12",
            ImageUrl =
                "https://images.pexels.com/photos/3184465/pexels-photo-3184465.jpeg?auto=compress&cs=tinysrgb&w=400",
            Source = "uxresearch.com",
            Width = 400,
            Height = 300
        });
    }

    #endregion
}