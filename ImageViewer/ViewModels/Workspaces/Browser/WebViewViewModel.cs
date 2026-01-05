namespace ImageViewer.ViewModels.Workspaces.Browser;

public class WebViewViewModel : WorkspaceViewModel
{
    private Uri? _navigateUrl;

    public Uri? NavigateUrl
    {
        get => _navigateUrl;
        set
        {
            if (value == _navigateUrl) return;
            _navigateUrl = value ?? new Uri("about:blank");
            OnPropertyChanged(nameof(NavigateUrl));
        }
    }

    public WebViewViewModel()
    {
        _navigateUrl = new Uri("https://www.duckduckgo.com");
    }

    public WebViewViewModel(string navigateUrl)
    {
        DisplayName = navigateUrl;
        _navigateUrl = Uri.TryCreate(navigateUrl, UriKind.Absolute, out var uri)
            ? uri
            : new Uri("about:blank");
    }
}