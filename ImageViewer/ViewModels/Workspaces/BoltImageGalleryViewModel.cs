using System.Collections.ObjectModel;
using System.Windows.Input;
using ImageViewer.Commands;
using ImageViewer.DataModels;
using ImageViewer.Interfaces;
using ImageViewer.Repos;
using ImageViewer.View;

namespace ImageViewer.ViewModels.Workspaces;

public class BoltImageGalleryViewModel : WorkspaceViewModel
{
    private string _viewMode;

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

    public ObservableCollection<CoverThumb> FilteredComics { get; } = [];

    // Commands
    public ICommand SetViewModeCommand => new RelayCommand(param => OnSetViewMode((object?)param));

    private void OnSetViewMode(object? parameter)
    {
        if (parameter == null) return;
        var newViewMode = (string)parameter;
        ViewMode = newViewMode;
    }

    public ICommand ToggleFavoriteCommand => new RelayCommand(OnToggleFavorite);

    public BoltImageGalleryViewModel()
    {
        _viewMode = "Grid";
        DisplayName = "Cover Page Gallery";
        SearchQuery = "english";
    }

    private void OnToggleFavorite(object? parameter)
    {
        // not currently in use
        if (parameter == null) return;
        var bookId = (int)parameter;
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
        
    }

    // var request = new EhentaiRequest
    // {
    //     Method = "gdata",
    //     GidList =
    //     [
    //         new List<object> { 2231376, "a7584a5932" },
    //         new List<object> { 3510438, "cdfee3542f" }
    //     ],
    //     Namespace = 1
    // };
}