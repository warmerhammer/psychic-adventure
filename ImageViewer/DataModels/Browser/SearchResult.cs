namespace ImageViewer.DataModels.Browser;

public class SearchResult
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;

    public string TruncatedTitle { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Domain { get; set; } = string.Empty;
    public string ThumbnailSrc { get; set; } = string.Empty;
}