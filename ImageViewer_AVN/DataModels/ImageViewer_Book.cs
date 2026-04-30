using System.Text.Json.Serialization;
using ImageViewer_AVN.Interfaces.ScrapingEngine;
using NHentaiAPI.JsonConverters;
using NHentaiAPI.Models.Books;

namespace ImageViewer_AVN.DataModels;

public class ImageViewerBook
{
    public bool Ignore { get; init; } = false;

    public string? Artist { get; init; }

    public string FilePath { get; set; } = string.Empty;

    public string SourceUrl { get; set; } = string.Empty;

    public bool IsFavorite { get; init; } = false;

    public string CoverThumb { get; set; } = "";

    /// <summary>Gets or sets the unique identifier for the book</summary>
    public Guid Id { get; } = Guid.NewGuid();

    /// <summary>Gets or sets the media identifier for the book</summary>
    [JsonPropertyName("media_id")]
    public string? MediaId { get; init; }

    /// <summary>
    ///     Gets or sets the titles of the book in different languages
    /// </summary>
    [JsonPropertyName("title")]
    public Title? Title { get; init; }

    /// <summary>
    ///     Gets or sets the collection of images associated with the book
    /// </summary>
    [JsonPropertyName("images")]
    public Images? Images { get; init; }

    /// <summary>Gets or sets the scanlator/translator of the book</summary>
    [JsonPropertyName("scanlator")]
    public string? Scanlator { get; init; }

    /// <summary>Gets or sets the date when the book was uploaded</summary>
    [JsonPropertyName("upload_date")]
    [JsonConverter(typeof(UnixTimestampConverter))]
    public DateTime UploadDate { get; init; }

    /// <summary>
    ///     Gets or sets the list of tags associated with the book
    /// </summary>
    [JsonPropertyName("tags")]
    public List<Tag> Tags { get; init; } = [];

    /// <summary>
    ///     Gets or sets the total number of pages in the book
    /// </summary>
    [JsonPropertyName("num_pages")]
    public int NumPages { get; init; }

    /// <summary>
    ///     Gets or sets the number of times the book has been favorited
    /// </summary>
    [JsonPropertyName("num_favorites")]
    public int NumFavorites { get; init; }
}