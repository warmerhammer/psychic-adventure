using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Messaging;
using ImageViewer_AVN.Commands;
using ImageViewer_AVN.DataModels;
using ImageViewer_AVN.DataModels.Library;
using ImageViewer_AVN.Repos.DataLayer;
using ImageViewer_AVN.View;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ImageViewer_AVN.ViewModels.Workspaces.Library;

public class BoltImageGalleryViewModel : WorkspaceViewModel
{
    private string _viewMode;
    private readonly ComicsTableRepo _comicsTableRepo;
    public event EventHandler<Guid>? OpenGalleryEvent;

    private static ILogger<BoltImageGalleryViewModel> Logger =>
        App.ServiceProvider!.GetRequiredService<ILogger<BoltImageGalleryViewModel>>();

    public string ViewMode
    {
        get => _viewMode;
        set
        {
            if (_viewMode == value) return;
            _viewMode = value;
            OnPropertyChanged(nameof(ViewMode));
        }
    }

    public ObservableCollection<CoverThumb> FilteredComics { get; set; } = [];

    // Commands
    public ICommand SetViewModeCommand => new RelayCommand(OnSetViewMode);
    public ICommand ComicClick => new RelayCommand(OnComicClick);

    public BoltImageGalleryViewModel(ComicsTableRepo comicsTableRepo, IMessenger messenger)
    {
        messenger.Register<NavigateToGallery>(this,
            (n, msg) => { OpenGalleryEvent?.Invoke(this, msg.BookId); }
        );

        DisplayName = "Cover Page Gallery";

        _viewMode = "Grid";
        _comicsTableRepo = comicsTableRepo;

        SearchQuery = "";
    }

    private void OnSetViewMode(object? parameter)
    {
        if (parameter == null) return;
        var newViewMode = (string)parameter;
        ViewMode = newViewMode;
    }

    private void OnComicClick(object? parameter)
    {
        try
        {
            if (parameter is not CoverThumb thumb) return;
            OpenGalleryEvent?.Invoke(this, thumb.BookId);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, " BoltImageGalleryViewModel.cs > OnComicClick() EXCEPTION ");
        }
    }

    public ICommand ToggleFavoriteCommand => new RelayCommand(OnToggleFavorite);


    private void OnToggleFavorite(object? parameter)
    {
        // not currently in use
        if (parameter == null) return;
        var bookId = (Guid)parameter;
        var existingCt = FilteredComics.FirstOrDefault(ct => ct.BookId == bookId);
        if (existingCt != null)
        {
            existingCt.IsFavorite = !existingCt.IsFavorite;
        }
    }

    public async Task OnLoaded()
    {
        await GetCoverThumbnails();
    }

    private async Task GetCoverThumbnails()
    {
        var thumbs = await _comicsTableRepo.GetCoverThumbs();
        FilteredComics = new ObservableCollection<CoverThumb>(thumbs);
        OnPropertyChanged(nameof(FilteredComics));
    }
}