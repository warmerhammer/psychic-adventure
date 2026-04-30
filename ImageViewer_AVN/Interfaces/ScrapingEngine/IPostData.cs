namespace ImageViewer_AVN.Interfaces.ScrapingEngine;

public interface IPostData
{
    void Add(string key, string value);
    void Clear();
}