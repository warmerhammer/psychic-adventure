namespace ImageViewer_AVN.Interfaces.ScrapingEngine;

public interface IHttp
{
    string Cookies { get; set; }
    Dictionary<string, string> Headers { get; }
    IPostData PostData { get; }

    string Get(string url);
    IHttpResponse PostResponse(string url);
}