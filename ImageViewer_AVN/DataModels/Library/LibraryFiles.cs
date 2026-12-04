using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ImageViewer_AVN.DataModels.Library;

/// <summary>Source ids in a visual novel's sidecar. All optional.</summary>
public sealed class VnSourceIds
{
    [JsonPropertyName("vndb")] public string? Vndb { get; set; }
    [JsonPropertyName("steam")] public long? Steam { get; set; }
    [JsonPropertyName("itch")] public string? Itch { get; set; }
    [JsonPropertyName("f95")] public long? F95 { get; set; }

    /// <summary>Fields written by a newer version of the app, kept so a rewrite doesn't drop them.</summary>
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
}

/// <summary>
/// The hidden ".vnlib.json" in a local visual novel's folder. It carries the entry's identity, so the folder can be
/// moved or renamed outside the app without losing metadata.
/// </summary>
public sealed class VnSidecar
{
    public const string FileName = ".vnlib.json";

    [JsonPropertyName("id")] public Guid Id { get; set; }
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("sourceIds")] public VnSourceIds SourceIds { get; set; } = new();

    /// <summary>A <see cref="Data.Enums.VNEngine"/> name, or null when not detected yet.</summary>
    [JsonPropertyName("engine")] public string? Engine { get; set; }

    [JsonPropertyName("executableRelativePath")] public string? ExecutableRelativePath { get; set; }
    [JsonPropertyName("importedAt")] public DateTimeOffset ImportedAt { get; set; }

    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
}

/// <summary>The hidden ".vncollection.json" in each collection folder.</summary>
public sealed class CollectionMarker
{
    public const string FileName = ".vncollection.json";

    [JsonPropertyName("id")] public Guid Id { get; set; }

    /// <summary>True for "Read Later": it can be renamed but never deleted.</summary>
    [JsonPropertyName("isSystem")] public bool IsSystem { get; set; }

    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
}

/// <summary>Reads and writes the hidden JSON files the library keeps next to its folders.</summary>
public static class LibraryJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    /// <summary>The file's contents, or null when it is missing, unreadable or not valid JSON.</summary>
    public static T? TryRead<T>(string path) where T : class
    {
        try
        {
            if (!File.Exists(path)) return null;
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return JsonSerializer.Deserialize<T>(stream, Options);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);

    /// <summary>Writes the file and marks it hidden.</summary>
    public static void Write<T>(string path, T value) => HiddenFile.WriteAllBytes(path, Encoding.UTF8.GetBytes(Serialize(value)));
}

/// <summary>File writes that work on hidden files.</summary>
public static class HiddenFile
{
    /// <summary>
    /// Replaces the file's contents and sets the Hidden attribute. (File.WriteAllBytes opens with CREATE_ALWAYS,
    /// which Windows refuses for an existing hidden file, so this opens the file in place and truncates it.)
    /// </summary>
    public static void WriteAllBytes(string path, byte[] bytes, bool hidden = true)
    {
        using (var stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read))
        {
            stream.SetLength(0);
            stream.Write(bytes);
        }

        if (hidden) File.SetAttributes(path, File.GetAttributes(path) | FileAttributes.Hidden);
    }
}
