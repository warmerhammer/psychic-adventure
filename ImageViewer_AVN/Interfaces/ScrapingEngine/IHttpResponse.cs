namespace ImageViewer_AVN.Interfaces.ScrapingEngine;

public interface IHttpResponse
{
    string Body { get; }
    ICookieCollection Cookies { get; }
}