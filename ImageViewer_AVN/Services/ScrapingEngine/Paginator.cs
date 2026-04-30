using ImageViewer_AVN.Interfaces.ScrapingEngine;

namespace ImageViewer_AVN.Services.ScrapingEngine;

// ═══════════════════════════════════════════════════════════════════════════════
//  PAGINATOR  — follows "next page" links and yields a DOM per page
// ═══════════════════════════════════════════════════════════════════════════════

public class Paginator
{
    private readonly IHttp _http;
    private IDom _currentDom;
    private readonly string _nextLinkXpath;

    private Paginator(IHttp http, IDom initialDom, string nextLinkXpath)
    {
        _http = http;
        _currentDom = initialDom;
        _nextLinkXpath = nextLinkXpath;
    }

    public static IEnumerable<IDom> New(IHttp http, IDom initialDom, string nextLinkXpath)
    {
        var paginator = new Paginator(http, initialDom, nextLinkXpath);
        return paginator.Pages();
    }

    private IEnumerable<IDom> Pages()
    {
        while (true)
        {
            yield return _currentDom;

            var nextUrl = _currentDom.SelectValue(_nextLinkXpath);
            if (string.IsNullOrEmpty(nextUrl)) yield break;

            var html = _http.Get(nextUrl);
            _currentDom = Dom.New(html);
        }
    }
}