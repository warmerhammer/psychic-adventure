using System.Net;
using ImageViewer_AVN.Interfaces.ScrapingEngine;

namespace ImageViewer_AVN.Services.ScrapingEngine;

public class CookieCollectionWrapper : ICookieCollection
{
    private readonly Dictionary<string, string> _cookies;

    public CookieCollectionWrapper(CookieCollection cookies)
    {
        _cookies = cookies.Cast<Cookie>()
            .ToDictionary(c => c.Name, c => c.Value, StringComparer.OrdinalIgnoreCase);
    }

    public bool Contains(string name) => _cookies.ContainsKey(name);
    public string this[string name] => _cookies.TryGetValue(name, out var v) ? v : string.Empty;
    public string ToHeaderString() => string.Join("; ", _cookies.Select(kv => $"{kv.Key}={kv.Value}"));
}