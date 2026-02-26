using System.Text.Json.Serialization;
using NHentaiAPI.Models.Books;

namespace ImageViewer.DataModels;

public class ImageViewer_SearchResults
{
    /// <summary>
    ///     Gets or sets the list of books returned in the search results
    /// </summary>
    [JsonPropertyName("result")]
    public List<ImageViewerBook>? Result { get; init; }

    /// <summary>
    ///     Gets or sets the total number of pages in the search results
    /// </summary>
    [JsonPropertyName("num_pages")]
    public int NumPages { get; init; }

    /// <summary>Gets or sets the number of items per page</summary>
    [JsonPropertyName("per_page")]
    public int PerPage { get; init; }
}