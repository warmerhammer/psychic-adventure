using ImageViewer_AVN.Interfaces.ScrapingEngine;

namespace ImageViewer_AVN.Services.ScrapingEngine;

public class DomainCollection : IDomainCollection
{
    private readonly Dictionary<string, string> _domains = new(StringComparer.OrdinalIgnoreCase);

    public void Add(string domain, string? label = null) =>
        _domains[domain] = label ?? domain;

    public bool Contains(string domain) => _domains.ContainsKey(domain);

    public string GetLabel(string domain) =>
        _domains.TryGetValue(domain, out var label) ? label : domain;
}