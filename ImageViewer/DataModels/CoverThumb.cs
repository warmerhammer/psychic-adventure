using System.Windows.Media;
using ImageViewer.Data;
using NHentaiAPI.Models.Books;

namespace ImageViewer.DataModels;

public class CoverThumb : ObservableObject
{
    private bool? _isFavorite;

    public int BookId { get; init; }

    public string? Title { get; init; }

    public int Pages { get; set; }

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
}