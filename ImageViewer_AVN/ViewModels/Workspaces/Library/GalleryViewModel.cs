using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using ImageViewer_AVN.DataModels;
using ImageViewer_AVN.DataModels.Library;
using ImageViewer_AVN.Repos.DataLayer;

namespace ImageViewer_AVN.ViewModels.Workspaces.Library;

public class GalleryViewModel(IMessenger messenger, ComicsTableRepo comicsTableRepo, GalleryRepo galleryRepo)
    : WorkspaceViewModel
{
    public event EventHandler<int>? OpenPageEvent;

    private CoverThumb? _coverThumb;

    public ObservableCollection<BitmapImage> GalleryThumbs { get; private set; } = [];

    public string TitleString => CoverThumb?.Title ?? "";
    public string TagString { get; set; } = "Tags: TBD";
    public string ArtistString { get; set; } = "Artists: TBD";
    public string GroupString { get; set; } = "Group: TBD";
    public string LanguageString { get; set; } = "Language: TBD";
    public string CategoriesString { get; set; } = "Categories: TBD";
    public string PagesString => $"Pages: {GalleryThumbs.Count}";
    public string DownloadedString => $"Downloaded: {CoverThumb?.UploadDate}";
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
        if (ct == null) return;
        var pgNumber = GalleryThumbs.IndexOf(ct) + 1;
        OpenPageEvent?.Invoke(this, pgNumber);
    });

    public async Task Show(Guid bookId)
    {
        if (CoverThumb != null && bookId == CoverThumb.BookId) return;
        CoverThumb = await comicsTableRepo.GetCoverThumbById(bookId);
        if (CoverThumb == null) return;

        DisplayName = CoverThumb.Title ?? "";

        GalleryThumbs.Clear();
        var directoryPath = CoverThumb.DirectoryPath ?? "";
        await galleryRepo.PopulateGallery(directoryPath);
        GalleryThumbs = new ObservableCollection<BitmapImage>(galleryRepo.GalleryThumbs.Values);
        OnPropertyChanged(nameof(GalleryThumbs));
    }
}