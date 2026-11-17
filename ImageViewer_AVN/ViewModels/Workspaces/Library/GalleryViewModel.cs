using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using ImageViewer_AVN.DataModels;
using ImageViewer_AVN.DataModels.DownloadManager;
using ImageViewer_AVN.DataModels.Library;
using ImageViewer_AVN.Repos.LocalDB;
using ImageViewer_AVN.Services;
using Microsoft.Extensions.Logging;
using RenpyService = ImageViewer_AVN.Services.VNEngineServices.RenpyService;

namespace ImageViewer_AVN.ViewModels.Workspaces.Library;

public class GalleryViewModel(
    IMessenger messenger,
    AvnTableRepo avnTableRepo,
    GalleryRepo galleryRepo,
    RenpyService renpyService,
    ILogger<GalleryViewModel> logger,
    ISavedSceneRepo savedSceneRepo
)
    : WorkspaceViewModel
{
    public event EventHandler<ImageViewerBook>? OpenPageEvent;

    private ImageViewerBook? _currentGame;
    private CoverThumb? _coverThumb;

    public ObservableCollection<BitmapImage> GalleryThumbs { get; private set; } = [];
    public ObservableCollection<FavoriteSceneTile> FavoriteScenes { get; } = [];

    public string TitleString => CoverThumb?.Title ?? "";
    public string TagString { get; set; } = "Tags: TBD";
    public string DeveloperString { get; set; } = "Artists: TBD";
    public string CategoriesString { get; set; } = "Categories: TBD";
    public string TimeReadString => $"Time Played: {GalleryThumbs.Count}";
    public ImageSource CoverThumbThumbnail => CoverThumb?.Thumbnail ?? new BitmapImage();

    public CoverThumb? CoverThumb
    {
        get => _coverThumb;
        set
        {
            if (_coverThumb == value) return;
            _coverThumb = value;
            OnPropertyChanged(nameof(CoverThumb));
        }
    }

    public ICommand BackToLibraryCommand =>
        new RelayCommand(() => { messenger.Send(new NavigateTo("Library")); });

    public ICommand ViewPageCommand => new RelayCommand<BitmapImage>((ct) =>
    {
        //TODO
    });

    public ICommand PlayCommand => new AsyncRelayCommand(async () =>
    {
        // if (_currentGame != null)
        //     OpenPageEvent?.Invoke(this, _currentGame);

        if (_coverThumb != null)
            await renpyService.LaunchGame(_coverThumb.BookId);
    });

    public ICommand LoadFavoriteSceneCommand =>
        new AsyncRelayCommand(async () => await LoadFavoriteScene(_coverThumb?.BookId ?? Guid.Empty));

    private async Task LoadFavoriteScene(Guid? bookId)
    {
        if (bookId == null) return;
        var sceneTile = FavoriteScenes.FirstOrDefault(fs => fs.Scene.GameId == bookId);
        if (sceneTile == null) return;

        try
        {
            await renpyService.LoadSceneAsync(sceneTile.Scene);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not open saved scene {Slot}", sceneTile.Scene.Slot);
            await Console.Error.WriteLineAsync("GalleryViewModel.cs > LoadFavoritesScene()" + ex);
            // e.g. "Close the running game first" or a timeout: show ex.Message to the user
        }
    }

    private async Task LoadFavoriteScenesAsync(Guid gameId)
    {
        FavoriteScenes.Clear();
        foreach (var scene in await savedSceneRepo.GetForGameAsync(gameId))
            FavoriteScenes.Add(new FavoriteSceneTile(scene));
    }

    public async Task Show(Guid bookId)
    {
        if (CoverThumb != null && bookId == CoverThumb.BookId) return;
        CoverThumb = await avnTableRepo.GetCoverThumbById(bookId);
        if (CoverThumb == null) return;

        DisplayName = CoverThumb.Title ?? "";

        GalleryThumbs.Clear();
        var directoryPath = CoverThumb.DirectoryPath ?? "";
        await galleryRepo.PopulateGallery(directoryPath);
        GalleryThumbs = new ObservableCollection<BitmapImage>(galleryRepo.GalleryThumbs.Values);
        OnPropertyChanged(nameof(GalleryThumbs));

        _currentGame = await avnTableRepo.GetAvnById(bookId);

        await LoadFavoriteScenesAsync(bookId);
    }
}