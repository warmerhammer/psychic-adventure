using ImageViewer.Interfaces.ScrapingEngine;

namespace ImageViewer.Services.ScrapingEngine;

public class HttpResponseWrapper : IHttpResponse
{
    public string Body { get; }
    public ICookieCollection Cookies { get; }

    public HttpResponseWrapper(string body, ICookieCollection cookies)
    {
        Body = body;
        Cookies = cookies;
    }
}