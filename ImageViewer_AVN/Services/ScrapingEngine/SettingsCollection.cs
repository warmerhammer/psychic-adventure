using ImageViewer_AVN.Interfaces.ScrapingEngine;

namespace ImageViewer_AVN.Services.ScrapingEngine;

public class SettingsCollection : ISettingsCollection
{
    private readonly Dictionary<string, string> _values = new(StringComparer.OrdinalIgnoreCase);

    public string this[string key] =>
        _values.GetValueOrDefault(key, "");

    public ISettingBuilder AddCheck(string key, bool defaultValue)
    {
        _values[key] = defaultValue.ToString().ToLower();
        return new SettingBuilder(key, _values);
    }

    public void Set(string key, string value) => _values[key] = value;
}