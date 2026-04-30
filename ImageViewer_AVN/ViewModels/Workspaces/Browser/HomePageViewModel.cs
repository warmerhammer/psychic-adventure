using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Documents;
using System.Windows.Input;
using ImageViewer_AVN.DataModels;
using ImageViewer_AVN.Commands;
using Wpf.Ui.Input;

namespace ImageViewer_AVN.ViewModels.Workspaces.Browser;

public class HomePageViewModel : WorkspaceViewModel
{
    public ObservableCollection<SavedPage> SavedPages { get; set; }
    public ICommand RemovePageCommand { get; }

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

        RemovePageCommand = new RelayCommand<int>(RemovePage);
    }

    public class AddNewPageMarker : SavedPage
    {
    }

    private void RemovePage(int id)
    {
        var page = SavedPages.FirstOrDefault(p => p.Id == id);
        if (page != null)
            SavedPages.Remove(page);
    }
}