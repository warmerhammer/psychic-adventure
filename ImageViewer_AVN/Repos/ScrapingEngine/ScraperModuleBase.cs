using ImageViewer_AVN.DataModels;
using ImageViewer_AVN.Services.ScrapingEngine;
using ImageViewer_AVN.Interfaces.ScrapingEngine;

namespace ImageViewer_AVN.Repos.ScrapingEngine;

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