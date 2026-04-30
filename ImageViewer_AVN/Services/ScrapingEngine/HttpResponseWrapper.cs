using ImageViewer_AVN.Interfaces.ScrapingEngine;

namespace ImageViewer_AVN.Services.ScrapingEngine;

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