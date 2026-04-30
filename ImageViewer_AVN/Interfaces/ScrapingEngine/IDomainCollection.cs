namespace ImageViewer_AVN.Interfaces.ScrapingEngine;

public interface IDomainCollection
{
    void Add(string domain, string? label = null);
    bool Contains(string domain);
}