using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using ABI.Windows.UI.Notifications;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using ImageViewer_AVN.DataModels;
using ImageViewer_AVN.DataModels.Library;
using ImageViewer_AVN.Repos.DataLayer;
using ImageViewer_AVN.View.AiEnhanceWindow;
using Microsoft.Extensions.DependencyInjection;

namespace ImageViewer_AVN.ViewModels.Workspaces.Library;

public class PageViewViewModel(GalleryRepo galleryRepo, IMessenger messenger) : WorkspaceViewModel
{
    private Guid _bookId;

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

    public ICommand PreviousPageCommand => new RelayCommand(() =>
    {
        if (CurrentPageNumber == 0) return;
        CurrentPageNumber--;
        if (!galleryRepo.GalleryThumbs.TryGetValue(CurrentPageNumber, out var img)) return;
        CurrentPageImage = img;
        UpdateProperties();
    });

    public ICommand NextPageCommand => new RelayCommand(() =>
    {
        if (CurrentPageNumber >= TotalPages) return;
        CurrentPageNumber++;
        if (!galleryRepo.GalleryThumbs.TryGetValue(CurrentPageNumber, out var img)) return;
        CurrentPageImage = img;
        UpdateProperties();
    });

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

    public void Show(int pageNumber, CoverThumb? ct)
    {
        if (ct == null || ct.Pages == null) return;
        _bookId = ct.BookId;
        ComicTitle = ct.Title;
        CurrentPageNumber = pageNumber;
        TotalPages = ct.Pages ?? 0;
        if (galleryRepo.GalleryThumbs.TryGetValue(pageNumber, out var img))
        {
            CurrentPageImage = img;
        }
    }
}