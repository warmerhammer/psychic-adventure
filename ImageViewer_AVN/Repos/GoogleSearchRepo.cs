using ImageViewer_AVN.DataModels.Browser;
using ImageViewer_AVN.Security;
using ImageViewer_AVN.DataModels;
using RestSharp;
using RestSharp.Serializers.NewtonsoftJson;

namespace ImageViewer_AVN.Repos;

public class GoogleSearchRepo
{
    private readonly string _apiKey = AppSecrets.SerpApiKey;
    private const string UriString = "https://serpapi.com/search.json";
    private readonly RestClient _restClient;
    private readonly CancellationToken _ct;
    private RestRequest _request;

    public GoogleSearchRepo()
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
        _request.AddParameter("hl", "en");
        _request.AddParameter("google_domain", "google.com");
        _request.AddParameter("gl", "us");
        return _request;
    }

    public async Task<GoogleSearchResponse?> GoogleSearchApi(string query, int start = 0)
    {
        _request.RequestFormat = DataFormat.Json;
        _request.AddParameter("q", query);
        _request.AddParameter("start", start);
        _request.AddParameter("engine", "google");

        try
        {
            var res = await _restClient.ExecuteAsync(_request, _ct);
            var deserializer = new JsonNetSerializer();
            var resDeserializer = deserializer.Deserialize<GoogleSearchResponse>(res);
            return resDeserializer?.MetaData.Status != "Success"
                ? throw new Exception("Google Search API MetaData.Status did not return 'Success'")
                : resDeserializer;
        }
        catch (Exception e)
        {
            await Console.Error.WriteLineAsync(
                $"GoogleSearchRepo > GoogleSearchAPI() :: Error Retrieving Search Results: {e.Message}");
        }

        return null;
    }

    public async Task<GoogleImageSearchResponse?> GoogleImagesApi(string query, int start = 0)
    {
        _request.RequestFormat = DataFormat.Json;
        _request.AddParameter("q", query);
        _request.AddParameter("start", start);
        _request.AddParameter("tbm", "isch"); // specifies images API
        _request.AddParameter("engine", "google");

        try
        {
            var res = await _restClient.ExecuteAsync(_request, _ct);
            var deserializer = new JsonNetSerializer();
            var resDeserializer = deserializer.Deserialize<GoogleImageSearchResponse>(res);
            return resDeserializer;
        }
        catch (Exception e)
        {
            await Console.Error.WriteLineAsync(
                $"GoogleSearchRepo > GoogleSearchAPI() :: Error Retrieving Search Results: {e.Message}");
        }

        return null;
    }
}