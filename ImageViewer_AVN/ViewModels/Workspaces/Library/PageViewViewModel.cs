using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using ImageViewer_AVN.DataModels;
using ImageViewer_AVN.DataModels.Library;
using ImageViewer_AVN.Repos.LocalDB;
using ImageViewer_AVN.Services.GameProcess;
using ImageViewer_AVN.View.AiEnhanceWindow;

namespace ImageViewer_AVN.ViewModels.Workspaces.Library;

public class PageViewViewModel(GalleryRepo galleryRepo, IMessenger messenger, GameProcessService gameProcessService)
    : WorkspaceViewModel
{
    private Guid _bookId;
    private ImageViewerBook _currentAvn;
    private int _currentPageIndex = 0;


    // ── Display ──────────────────────────────────────────
    public string? ComicTitle { get; private set; }

    private BitmapImage? _currentPageImage;

    public BitmapImage? CurrentPageImage
    {
        get => _currentPageImage;
        set
        {
            if (_currentPageImage == value) return;
            _currentPageImage = value;
            OnPropertyChanged(nameof(CurrentPageImage));
        }
    }

    // ── Pagination ────────────────────────────────────────
    public int CurrentPageNumber { get; private set; } // 1-based
    public int TotalPages { get; private set; }
    public bool CanGoPrevious => CurrentPageNumber > 1;
    public bool CanGoNext => CurrentPageNumber < TotalPages;

    public double ReadProgressWidth =>
        TotalPages > 0 ? (CurrentPageNumber / (double)TotalPages) * 160 : 0;

    // ── State ─────────────────────────────────────────────
    public bool IsFavorite { get; set; }
    public bool IsZoomed { get; set; }

    // FitHeight — set this to the actual viewport height minus
    // top/bottom bar heights so the page fills the reading area
    private double _fitHeight;

    public double FitHeight
    {
        get => _fitHeight;
        set
        {
            if (Math.Abs(_fitHeight - value) < 1.0) return; // ignore sub-pixel noise
            _fitHeight = value;
            OnPropertyChanged(nameof(FitHeight));
        }
    }

    private void UpdateProperties()
    {
        OnPropertyChanged(nameof(CurrentPageNumber));
        OnPropertyChanged(nameof(CurrentPageImage));
        OnPropertyChanged(nameof(CanGoPrevious));
        OnPropertyChanged(nameof(CanGoNext));
    }

    // ── Commands ──────────────────────────────────────────
    public ICommand NavigateBackCommand => new RelayCommand(() => { messenger.Send(new NavigateToGallery(_bookId)); });

    public ICommand PreviousPageCommand => new AsyncRelayCommand(async () =>
    {
        if (_currentPageIndex == 0) return;
        _currentPageIndex--;
    });

    public ICommand NextPageCommand => new AsyncRelayCommand(async () => { _currentPageIndex++; });


    public ICommand ToggleFavoriteCommand => new RelayCommand(() =>
    {
        //TODO
    });

    public ICommand ToggleZoomCommand => new RelayCommand(() =>
    {
        //TODO
    });

    public ICommand OpenSettingsCommand => new RelayCommand(() =>
    {
        //TODO
    });

    public ICommand OpenAiEnhanceWindow => new RelayCommand(() =>
    {
        var aiEnhanceWindow = new AiEnhanceWindow(ComicTitle ?? "", CurrentPageNumber)
        {
            Owner = Application.Current.MainWindow
        };
        aiEnhanceWindow.ShowDialog();
    });

    public void Show(ImageViewerBook avnBook, CoverThumb? ct)
    {
        _bookId = ct.BookId;
        _currentAvn = avnBook;
        ComicTitle = ct.Title;
    }
}