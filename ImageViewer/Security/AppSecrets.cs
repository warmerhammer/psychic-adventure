namespace ImageViewer.Security;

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
}