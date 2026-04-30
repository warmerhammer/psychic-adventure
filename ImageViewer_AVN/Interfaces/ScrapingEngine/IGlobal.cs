namespace ImageViewer_AVN.Interfaces.ScrapingEngine;

public interface IGlobal
{
    string GetSetting(string key);
    void SetCookies(ICookieCollection cookies);
}