namespace ImageViewer.Data.Enums;

public enum SiteModules
{
    Unknown = 0,
    NHentai = 1, // nhentai.net, nhentai.xxx, nhentai.to, nhentai.uk, hitomila.to, simplyhentai.org
}

public static class SiteModulesResolver
{
    private static readonly Dictionary<string, SiteModules> DomainMap = new(StringComparer.OrdinalIgnoreCase)
    {
        // NHentai mirrors
        ["nhentai.net"] = SiteModules.NHentai,
        ["nhentai.xxx"] = SiteModules.NHentai,
        ["nhentai.to"] = SiteModules.NHentai,
        ["nhentai.uk"] = SiteModules.NHentai,

        // 3Hentai regional mirrors
        ["3hentai.net"] = SiteModules.NHentai,
        ["es.3hentai.net"] = SiteModules.NHentai,
        ["fra.3hentai.net"] = SiteModules.NHentai,
        ["it.3hentai.net"] = SiteModules.NHentai,
        ["pt.3hentai.net"] = SiteModules.NHentai,
        ["ru.3hentai.net"] = SiteModules.NHentai,

        // Others
        ["hitomila.to"] = SiteModules.NHentai,
        ["simplyhentai.org"] = SiteModules.NHentai,
    };

    public static SiteModules Resolve(string domain)
    {
        if (string.IsNullOrWhiteSpace(domain)) return SiteModules.Unknown;

        // Strip www. prefix if present
        var cleaned = domain.StartsWith("www.", StringComparison.OrdinalIgnoreCase)
            ? domain[4..]
            : domain;

        return DomainMap.TryGetValue(cleaned, out var site) ? site : SiteModules.Unknown;
    }

    public static SiteModules ResolveFromUrl(string url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return Resolve(uri.Host);

        return SiteModules.Unknown;
    }
}