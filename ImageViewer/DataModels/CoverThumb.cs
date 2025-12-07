using System.Collections;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices.JavaScript;
using System.Windows.Media;
using ImageViewer.Data;
using NHentaiAPI.Models.Books;

namespace ImageViewer.DataModels;

public class CoverThumb : ObservableObject
{
    private bool? _isFavorite;

    public int BookId { get; set; }

    public string Title { get; set; }

    public int Pages { get; set; }

    public ImageSource? Thumbnail { get; set; }

    public string? Description { get; set; }

    public List<string>? Tags { get; set; }

    public DateTime? UploadDate { get; set; }

    public bool? IsFavorite
    {
        get => _isFavorite ?? false;
        set => SetProperty(ref _isFavorite, value);
    }

    public int? NumFavorites { get; set; }

    public int? Rating { get; set; }
}