namespace ImageViewer_AVN.Security;

public static class AppSecrets
{
    public static string SerpApiKey
    {
        get
        {
            var key = Environment.GetEnvironmentVariable("SerpApiKey");
            return key ?? throw new InvalidOperationException("Environment variable 'SerpApiKey' is not set.");
        }
    }

    public static string RunpodApiKey
    {
        get
        {
            var key = Environment.GetEnvironmentVariable("RunpodApiKey");
            return key ?? throw new InvalidOperationException("Environment variable 'SerpApiKey' is not set.");
        }
    }

    public static string SteamApiKey
    {
        get
        {
            var key = Environment.GetEnvironmentVariable("SteamApiKey");
            return key ?? throw new InvalidOperationException("Environment variable 'SteamApiKey' is not set.");
        }
    }
}