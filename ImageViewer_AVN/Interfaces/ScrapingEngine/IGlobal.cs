namespace ImageViewer_AVN.Interfaces.ScrapingEngine;

public interface IGlobal
{
    string GetSetting(object key);
    void SetCookies(ICookieCollection cookies);
}