using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Input;
using ImageViewer.Commands;
using ImageViewer.DataModels;
using Wpf.Ui.Input;

namespace ImageViewer.ViewModels.Workspaces.Browser;

public class HomePageViewModel : WorkspaceViewModel
{
    public ObservableCollection<SavedPage>  SavedPages { get; set; }
    public string? SearchQuery { get; set; }

    public ICommand SearchCommand { get; }
    public ICommand RemovePageCommand { get; }

    public class AddNewPageMarker : SavedPage
    {
    }

    public HomePageViewModel()
    {
        DisplayName = "New Tab";

        SavedPages =
        [
            new SavedPage { Id = 1, Title = "Crunchyroll", Url = "https://www.crunchyroll.com" },
            new SavedPage { Id = 2, Title = "MyAnimeList", Url = "https://myanimelist.net" },
            new SavedPage { Id = 3, Title = "AniList", Url = "https://anilist.co" },
            new AddNewPageMarker { Id = -1 }
        ];

        SearchCommand = new RelayCommand(ExecuteSearch);
        RemovePageCommand = new RelayCommand<int>(RemovePage);
    }

    private void ExecuteSearch(object? parameter)
    {
        if (string.IsNullOrWhiteSpace(SearchQuery)) return;
        var query = SearchQuery.Trim();
        var url = query.Contains('.') || query.StartsWith("http")
            ? query
            : $"https://www.google.com/search?q={Uri.EscapeDataString(query)}";

        // Navigate logic here
    }

    private void RemovePage(int id)
    {
        var page = SavedPages.FirstOrDefault(p => p.Id == id);
        if (page != null)
            SavedPages.Remove(page);
    }
}