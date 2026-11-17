using System.Windows.Media;

namespace ImageViewer_AVN.DataModels.Library;

public class CoverThumb : ObservableObject
{
    private bool? _isFavorite;

    public Guid BookId { get; init; }

    public string? Title { get; init; }

    public TimeSpan TimePlayed { get; set; }

    public ImageSource? Thumbnail { get; init; }

    public string? Description { get; init; }

    public List<string>? Tags { get; init; }

    public DateTime? UploadDate { get; set; }

    public bool? IsFavorite
    {
        get => _isFavorite ?? false;
        set => SetProperty(ref _isFavorite, value);
    }

    public int? NumFavorites { get; set; }

    public int? Rating { get; set; }

    public string? DirectoryPath { get; set; }

    public string? GameFolder { get; set; }
}