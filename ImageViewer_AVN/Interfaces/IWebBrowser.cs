namespace ImageViewer_AVN.Interfaces;

public interface IWebBrowser
{
    void Navigate(string url);
    void GoBack();
    void GoForward();
    bool CanGoBack { get; }
    bool CanGoForward { get; }
    void Reload();
}