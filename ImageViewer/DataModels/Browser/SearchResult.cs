using System.Windows.Input;

namespace ImageViewer.DataModels.Browser;

public class SearchResult
{
    public string Title { get; init; } = string.Empty;

    public string TruncatedTitle { get; init; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public string Domain { get; init; } = string.Empty;
    public string ThumbnailSrc { get; init; } = string.Empty;

    public ICommand? NavigateCommand { get; set; }
}