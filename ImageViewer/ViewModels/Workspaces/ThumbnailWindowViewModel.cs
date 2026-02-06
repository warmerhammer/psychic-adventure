using System.Collections.ObjectModel;
using System.Dynamic;
using System.Windows.Input;
using ImageViewer.Commands;
using ImageViewer.DataModels;
using ImageViewer.Interfaces;
using ImageViewer.Repos;
using ImageViewer.View;

namespace ImageViewer.ViewModels.Workspaces;

public class ThumbnailWindowViewModel : WorkspaceViewModel
{
    // private readonly IImagingService _imaging = imaging;
    private readonly NhentaiRepo _nhentaiRepo = new();

    public ObservableCollection<CoverThumb> Thumbnails { get; } = [];

    public ThumbnailWindowViewModel()
    {
        DisplayName = "Thumbnail Window";
    }

    public async Task OnLoaded()
    {
        try
        {
            Mouse.OverrideCursor = Cursors.Wait;
            await _nhentaiRepo.SearchNhentai("english, -yaoi, -scat, uploaded:<2d");
            GetCoverThumbnails();
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync($"ThumbnailWindowViewModel > OnLoaded() :: {ex.Message}");
        }
        finally
        {
            Mouse.OverrideCursor = null;
        }
    }

    private void GetCoverThumbnails()
    {
        var thumbs = _nhentaiRepo.GetCoverThumbs();

        foreach (var coverThumb in thumbs)
        {
            Thumbnails.Add(coverThumb);
        }
    }

    // private async Task LoadAsync(string path)
    // {
    //     var targetSize = new Size(160, 160);
    //
    //     var thumb = await _imaging.LoadFromUrl(path);
    //     Thumbnails.Add(new ImageItem { Path = path, Thumbnail = thumb });
    // }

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