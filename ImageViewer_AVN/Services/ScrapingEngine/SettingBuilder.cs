using ImageViewer_AVN.Interfaces.ScrapingEngine;

namespace ImageViewer_AVN.Services.ScrapingEngine;

public class SettingBuilder : ISettingBuilder
{
    private readonly string _key;
    private readonly Dictionary<string, string> _store;

    public SettingBuilder(string key, Dictionary<string, string> store)
    {
        _key = key;
        _store = store;
    }

    public ISettingBuilder WithToolTip(string tip) => this; // UI hint only, no-op at runtime
}