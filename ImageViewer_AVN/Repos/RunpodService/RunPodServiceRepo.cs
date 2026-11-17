using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace ImageViewer_AVN.Repos.RunpodService;

public class RunPodServiceRepo(HttpClient httpClient)
{
    private const string EndpointId = "9819ux6i19mwve";
    private const string ApiKey = "YOUR_API_KEY";

    public async Task<string> RunImg2ImgSimpleUpscaleAsync(string imageBase64)
    {
        var payload = new
        {
            input = new
            {
                workflow = GetSimpleUpscaleWorkflow(), // your API-format workflow object
                images = new[]
                {
                    new
                    {
                        name = "input.png",
                        image = imageBase64 // base64 string, no data:image prefix
                    }
                }
            }
        };

        var json = JsonSerializer.Serialize(payload);
        var content = new StringContent(json, Encoding.UTF8, "application/json");

        httpClient.DefaultRequestHeaders.Clear();
        httpClient.DefaultRequestHeaders.Add("Authorization", $"Bearer {ApiKey}");

        // Submit the job
        var response = await httpClient.PostAsync(
            $"https://api.runpod.ai/v2/{EndpointId}/run",
            content);

        var responseBody = await response.Content.ReadAsStringAsync();
        var jobResult = JsonSerializer.Deserialize<JsonElement>(responseBody);
        var jobId = jobResult.GetProperty("id").GetString();

        // Poll for result
        if (jobId == null) return "";
        return await PollForResultAsync(jobId) ?? "";
    }

    private async Task<string?> PollForResultAsync(string jobId)
    {
        while (true)
        {
            await Task.Delay(2000);

            var statusResponse = await httpClient.GetAsync(
                $"https://api.runpod.ai/v2/{EndpointId}/status/{jobId}");

            var body = await statusResponse.Content.ReadAsStringAsync();
            var result = JsonSerializer.Deserialize<JsonElement>(body);
            var status = result.GetProperty("status").GetString();

            if (status == "COMPLETED")
            {
                // Returns base64 image
                return result
                    .GetProperty("output")
                    .GetProperty("images")[0]
                    .GetString();
            }
            else if (status == "FAILED")
            {
                throw new Exception($"RunPod job failed: {body}");
            }
            // else IN_QUEUE or IN_PROGRESS — keep polling
        }
    }

    private static Dictionary<string, object> GetSimpleUpscaleWorkflow()
    {
        // Paste your API-format workflow here
        // Make sure node 13 (LoadImage) has "image": "input.png"
        // to match the name you passed in the images array
        var workflow = new Dictionary<string, object>
        {
            ["9"] = new
            {
                inputs = new
                {
                    filename_prefix = "ComfyUI",
                    images = new object[] { "11", 0 }
                },
                class_type = "SaveImage",
                _meta = new { title = "Save Image" }
            },
            ["10"] = new
            {
                inputs = new
                {
                    model_name = "realesrganX4plusAnime_v1.pt"
                },
                class_type = "Upscale Model Loader",
                _meta = new { title = "Upscale Model Loader" }
            },
            ["11"] = new
            {
                inputs = new
                {
                    upscale_model = new object[] { "10", 0 },
                    image = new object[] { "13", 0 }
                },
                class_type = "ImageUpscaleWithModel",
                _meta = new { title = "Upscale Image (using Model)" }
            },
            ["13"] = new
            {
                inputs = new
                {
                    image = "input.png" // 👈 replace with your dynamic input image name
                },
                class_type = "LoadImage",
                _meta = new { title = "Load Image" }
            }
        };

        return workflow;
    }
}