using System.Net.Http;
using ImageViewer_AVN.Interfaces.ScrapingEngine;

namespace ImageViewer_AVN.Services.ScrapingEngine;

public class PostDataCollection : IPostData
{
    private readonly List<KeyValuePair<string, string>> _items = new();

    public void Add(string key, string value) =>
        _items.Add(new KeyValuePair<string, string>(key, value));

    public void Clear() => _items.Clear();

    public FormUrlEncodedContent ToFormContent() =>
        new FormUrlEncodedContent(_items);
}