using ImageViewer.DataModels;
using ImageViewer.Interfaces.ScrapingEngine;
using ImageViewer.Services.ScrapingEngine;

namespace ImageViewer.Repos.ScrapingEngine;

public abstract class ScraperModuleBase
{
    public Dom? Dom { get; set; }

    public virtual void Login()
    {
    }

    public virtual ImageViewerBook? GetBook()
    {
        return null;
    }

    public virtual IEnumerable<string> GetPages()
    {
        return [];
    }

    public virtual void Register()
    {
    }
}