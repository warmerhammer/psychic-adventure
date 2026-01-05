using ImageViewer.DataModels;
using ImageViewer.DataModels.Browser;
using ImageViewer.Security;
using RestSharp;
using RestSharp.Serializers.NewtonsoftJson;

namespace ImageViewer.Repos;

public class DuckDuckGoSearchRepo
{
    private readonly string _apiKey = AppSecrets.SerpApiKey;
    private const string UriString = "https://serpapi.com/search.json";
    private readonly RestClient _restClient;
    private readonly CancellationToken _ct;
    private RestRequest _request;

    public DuckDuckGoSearchRepo()
    {
        _restClient = new RestClient(UriString);
        _request = ConstructRestRequest();
        CancellationTokenSource cts = new();
        _ct = cts.Token;
    }

    private RestRequest ConstructRestRequest()
    {
        _request = new RestRequest();
        _request.AddParameter("key", _apiKey);
        _request.AddParameter("engine", "duckduckgo");
        _request.AddParameter("kl", "us-en");
        return _request;
    }

    public async Task<SerpApiResponse?> DuckDuckGoSearch(string query, int start = 0)
    {
        _request.Method = Method.Get;
        _request.RequestFormat = DataFormat.Json;
        _request.AddParameter("q", query);
        _request.AddParameter("start", start);
        try
        {
            var res = await _restClient.ExecuteAsync(_request, _ct);
            var deserializer = new JsonNetSerializer();
            var resDeserializer = deserializer.Deserialize<SerpApiResponse>(res);
            return resDeserializer;
        }
        catch (Exception e)
        {
            await Console.Error.WriteLineAsync(
                $"DuckDuckGoSearchRepo > DuckDuckGoSearch :: Error Retrieving Search Results: {e.Message}");
        }

        return null;
    }
}