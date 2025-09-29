using Newtonsoft.Json;

namespace ImageViewer.DataModels;

public class EhentaiRequest
{
    [JsonProperty("method")]
    public string Method { get; set; }

    [JsonProperty("gidlist")]
    public List<List<object>> GidList { get; set; }

    [JsonProperty("namespace")]
    public int Namespace { get; set; }
}