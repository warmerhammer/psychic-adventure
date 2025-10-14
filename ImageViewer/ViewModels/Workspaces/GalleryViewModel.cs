using System.Collections.ObjectModel;
using System.Windows.Input;
using ImageViewer.Commands;
using ImageViewer.DataModels;
using ImageViewer.Interfaces;
using ImageViewer.Repos;
using ImageViewer.View;

namespace ImageViewer.ViewModels;

public class GalleryViewModel(IImagingService imaging) : WorkspaceViewModel
{
    private readonly IImagingService _imaging = imaging;
    private readonly NhentaiRepo _nhentaiRepo = new();

    public ObservableCollection<CoverThumb> Thumbnails { get; } = [];

    public async Task OnLoaded()
    {
        Mouse.OverrideCursor = Cursors.Wait;
        await _nhentaiRepo.SearchNhentai("english, -yaoi, -scat, uploaded:<2d");
        GetCoverThumbnails();
        Mouse.OverrideCursor = null;
    }

    private void GetCoverThumbnails()
    {
        var thumbs = _nhentaiRepo.GetCoverThumbs();

        foreach (var coverThumb in thumbs)
        {
            Thumbnails.Add(new CoverThumb
                {
                    Thumbnail = coverThumb,
                }
            );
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