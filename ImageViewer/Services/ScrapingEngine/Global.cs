using ImageViewer.Interfaces.ScrapingEngine;

namespace ImageViewer.Services.ScrapingEngine;

// ═══════════════════════════════════════════════════════════════════════════════
//  GLOBAL  — cross-module settings and shared cookie store
// ═══════════════════════════════════════════════════════════════════════════════

public class GlobalContext : IGlobal
{
    private readonly Dictionary<string, string> _settings = new(StringComparer.OrdinalIgnoreCase);
    private ICookieCollection? _sharedCookies;

    public string GetSetting(string key) =>
        _settings.GetValueOrDefault(key, "");

    public void SetSetting(string key, string value) =>
        _settings[key] = value;

    public void SetCookies(ICookieCollection cookies) =>
        _sharedCookies = cookies;

    public ICookieCollection? GetCookies() => _sharedCookies;
}