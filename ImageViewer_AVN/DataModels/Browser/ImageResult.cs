namespace ImageViewer_AVN.DataModels.Browser;

public class ImageResult
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public string ImageUrl { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
    public int Width { get; set; }
    public int Height { get; set; }
}