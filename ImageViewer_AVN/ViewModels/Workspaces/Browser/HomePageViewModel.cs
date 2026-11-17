using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Documents;
using System.Windows.Input;
using ImageViewer_AVN.DataModels;
using ImageViewer_AVN.Commands;
using ImageViewer_AVN.DataModels.Browser;
using Wpf.Ui.Input;

namespace ImageViewer_AVN.ViewModels.Workspaces.Browser;

public class HomePageViewModel : WorkspaceViewModel
{
    public ObservableCollection<SavedPage> SavedPages { get; set; }
    public ICommand RemovePageCommand { get; }

    /// <summary>Sites the user can browse visual novels from. Add new sources here.</summary>
    public ObservableCollection<VnSource> VnSources { get; }

    public HomePageViewModel()
    {
        DisplayName = "New Tab";

        VnSources =
        [
            new VnSource
            {
                Name = "Steam",
                Description = "Browse visual novels on the Steam store",
                AccentKey = "SteamAccentColorBrush",
                LogoKey = "SteamLogo",
                OpenCommand =
                    new ImageViewer_AVN.Commands.RelayCommand(_ => RequestNavigate(new SteamVnBrowserViewModel()))
            },
            new VnSource
            {
                Name = "itch.io",
                Description = "Browse adult visual novels on itch.io",
                AccentKey = "ItchAccentColorBrush",
                LogoKey = "ItchioLogo",
                OpenCommand =
                    new ImageViewer_AVN.Commands.RelayCommand(_ => RequestNavigate(new ItchVnBrowserViewModel()))
            },
            new VnSource
            {
                Name = "F95zone",
                Description = "Browse the latest games on F95zone",
                AccentKey = "F95AccentColorBrush",
                LogoKey = "F95Logo",
                OpenCommand =
                    new ImageViewer_AVN.Commands.RelayCommand(_ => RequestNavigate(new F95VnBrowserViewModel()))
            }
        ];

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