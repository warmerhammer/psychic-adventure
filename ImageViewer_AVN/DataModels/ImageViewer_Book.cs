using System.Text.Json;
using System.Text.Json.Serialization;
using ImageViewer_AVN.Data.Enums;
using ImageViewer_AVN.DataModels.DownloadManager;
using ImageViewer_AVN.Interfaces.ScrapingEngine;
using NHentaiAPI.JsonConverters;
using NHentaiAPI.Models.Books;

namespace ImageViewer_AVN.DataModels;

public class ImageViewerBook
{
    public bool Ignore { get; init; } = false;

    public string? Developer { get; init; }

    public string FilePath { get; set; } = string.Empty;

    public string ExtractedFilesPath { get; set; } = string.Empty;

    public string SourceUrl { get; set; } = string.Empty;

    public string GameFolder { get; set; } = string.Empty;

    public VNEngine Engine { get; set; }

    public bool IsFavorite { get; init; } = false;

    public string CoverThumbnailPath { get; set; } = "";

    public int TotalPages { get; init; } = 0;

    public int GameResolutionWidth { get; set; }
    public int GameResolutionHeight { get; set; }

    public TimeSpan Playtime { get; set; }

    /// <summary>Gets or sets the unique identifier for the book</summary>
    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>Gets or sets the media identifier for the book</summary>
    [JsonPropertyName("media_id")]
    public string? MediaId { get; init; }

    /// <summary>
    ///     Gets or sets the titles of the book in different languages
    /// </summary>
    [JsonPropertyName("title")]
    public string? Title { get; init; }

    /// <summary>
    ///     Gets or sets the collection of images associated with the book
    /// </summary>
    [JsonPropertyName("images")]
    public Images? Images { get; init; }

    /// <summary>
    ///     Gets or sets the list of tags associated with the book
    /// </summary>
    [JsonPropertyName("tags")]
    public List<Tag> Tags { get; init; } = [];
}