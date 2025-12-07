namespace ImageViewer.DataModels;

public class BrowserTab
{
    public int Id { get; set; }
    public string? Title { get; set; }
    public string? Url { get; set; }
    public bool IsActive { get; set; }

    public bool ShowCloseButton => true; // or logic for >1 tab
}