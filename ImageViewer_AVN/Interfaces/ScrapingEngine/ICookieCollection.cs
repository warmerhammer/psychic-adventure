namespace ImageViewer_AVN.Interfaces.ScrapingEngine;

public interface ICookieCollection
{
    bool Contains(string name);
    string this[string name] { get; }
    string ToHeaderString();
}