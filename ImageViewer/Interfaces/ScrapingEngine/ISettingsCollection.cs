namespace ImageViewer.Interfaces.ScrapingEngine;

public interface ISettingsCollection
{
    string this[string key] { get; }
    ISettingBuilder AddCheck(string key, bool defaultValue);
}