using System.Globalization;
using System.IO;
using System.Text.Json;
using ImageViewer_AVN.Data.Database;
using ImageViewer_AVN.DataModels.Library;

namespace ImageViewer_AVN.Repos.LocalDB;

/// <summary>Where saved-scene files live: %LOCALAPPDATA%\ImageViewer\SavedScenes\&lt;gameId&gt;\</summary>
public static class SavedSceneLibrary
{
    public static readonly string Root = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ImageViewer", "SavedScenes");
}

/// <summary>
/// Stores saved-scene records. Swap JsonSavedSceneRepo for an implementation on the same
/// database as AvnTableRepo when you're ready; nothing else needs to change.
/// </summary>
public interface ISavedSceneRepo
{
    Task AddAsync(FavoriteScene scene);
    Task<IReadOnlyList<FavoriteScene>> GetForGameAsync(Guid gameId);
    Task DeleteAsync(FavoriteScene scene);
}

/// <summary>Simple implementation: one JSON index file next to the saved-scene files.</summary>
public class SavedSceneRepo(IDbConnectionFactory factory) : ISavedSceneRepo
{
    private static readonly string IndexPath = Path.Combine(SavedSceneLibrary.Root, "saved-scenes.json");
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly SemaphoreSlim _lock = new(1, 1);

    public async Task AddAsync(FavoriteScene scene)
    {
        await _lock.WaitAsync();
        try
        {
            await SaveAsync(scene);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<IReadOnlyList<FavoriteScene>> GetForGameAsync(Guid gameId)
    {
        var scenes = new List<FavoriteScene>();
        await using var db = await factory.CreateOpenConnectionAsync();
        await using var cmd = db.CreateCommand();

        cmd.CommandText = """
                          SELECT FavoriteSceneId, AVNId, Slot, Title, Label, SaveFilePath, ThumbnailPath, SavedAtUtc
                          FROM FavoriteScenes
                          WHERE AVNId = @AVNId
                          ORDER BY SavedAtUtc DESC
                          """;
        cmd.Parameters.AddWithValue("@AVNId", gameId);

        try
        {
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                scenes.Add(new FavoriteScene
                {
                    Id = reader.GetGuid(0),
                    GameId = reader.GetGuid(1),
                    Slot = reader.GetString(2),
                    Title = reader.IsDBNull(3) ? null : reader.GetString(3),
                    Label = reader.IsDBNull(4) ? null : reader.GetString(4),
                    SaveFilePath = reader.GetString(5),
                    ThumbnailPath = reader.IsDBNull(6) ? null : reader.GetString(6),
                    SavedAtUtc = DateTime.Parse(reader.GetString(7), null, DateTimeStyles.RoundtripKind)
                });
            }
        }
        catch (Exception e)
        {
            await Console.Error.WriteLineAsync("SavedSceneRepo.cs > GetForGameAsync() :: " + e.Message);
        }

        return scenes;
    }

    public async Task DeleteAsync(FavoriteScene scene)
    {
        await _lock.WaitAsync();
        try
        {
            // var all = await LoadAsync();
            // all.RemoveAll(s => s.Id == scene.Id);
            // await SaveAsync(all);
        }
        finally
        {
            _lock.Release();
        }

        TryDelete(scene.SaveFilePath);
        TryDelete(scene.ThumbnailPath);
    }

    private async Task SaveAsync(FavoriteScene scene)
    {
        await using var db = await factory.CreateOpenConnectionAsync();
        await using var cmd = db.CreateCommand();

        cmd.CommandText = """
                          INSERT INTO FavoriteScenes (
                              FavoriteSceneId, AVNId, Slot, Title, Label, SaveFilePath, ThumbnailPath, SavedAtUtc
                          ) VALUES (
                              @FavoriteSceneId, @AVNId, @Slot, @Title, @Label, @SaveFilePath, @ThumbnailPath, @SavedAtUtc
                          )
                          """;

        cmd.Parameters.AddWithValue("@FavoriteSceneId", scene.Id);
        cmd.Parameters.AddWithValue("@AVNId", scene.GameId);
        cmd.Parameters.AddWithValue("@Slot", scene.Slot);
        cmd.Parameters.AddWithValue("@Title", (object?)scene.Title ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Label", (object?)scene.Label ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@SaveFilePath", scene.SaveFilePath);
        cmd.Parameters.AddWithValue("@ThumbnailPath", (object?)scene.ThumbnailPath ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@SavedAtUtc", scene.SavedAtUtc.ToString("o"));

        try
        {
            await cmd.ExecuteNonQueryAsync();
        }
        catch (Exception e)
        {
            await Console.Error.WriteLineAsync("SavedSceneRepo.cs > SaveAsync() :: " + e.Message);
        }
    }

    private static void TryDelete(string? path)
    {
        try
        {
            if (!string.IsNullOrEmpty(path)) File.Delete(path);
        }
        catch (IOException)
        {
        }
    }
}