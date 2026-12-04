using System.IO;
using ImageViewer_AVN.Data.Database;
using ImageViewer_AVN.Data.Enums;
using ImageViewer_AVN.DataModels.User;

namespace ImageViewer_AVN.Repos.LocalDB;

public class UserSettingsRepo
{
    private readonly IDbConnectionFactory _factory;

    public readonly Dictionary<object, string> Settings = new()
    {
        {
            SettingsIv.DefaultDownloadDirectory, Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "Downloads"
            )
        }
    };

    public UserSettingsRepo(IDbConnectionFactory factory)
    {
        _factory = factory;

        // Key/value settings (UserSettingValues) start at their defaults, so SetSetting can change them before or
        // without a stored row.
        foreach (var (key, value) in SettingsKeys.Defaults) Settings[key] = value;
    }

    public async Task GetUserSettingsByUserId(Guid userId)
    {
        var db = await _factory.CreateOpenConnectionAsync();
        await using var cmd = db.CreateCommand();

        cmd.CommandText = """
                          SELECT * FROM UserSettings
                          WHERE UserId   = @UserId;
                          """;

        cmd.Parameters.AddWithValue("@UserId", userId);

        try
        {
            var found = false;
            await using (var reader = await cmd.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    found = true;
                    Settings["UserSettingsId"] = reader["UserSettingsId"].ToString() ?? "";
                    Settings["UserId"] = reader["UserId"].ToString() ?? "";
                    Settings["ShowImportToastOnLoad"] = reader["ShowImportToastOnLoad"].ToString() ?? "true";
                    Settings["DefaultDownloadDirectory"] = (string)reader["DefaultDownloadDirectory"];
                }
            }

            if (found)
            {
                await LoadValuesAsync();
                return;
            }
        }
        catch (Exception e)
        {
            await Console.Error.WriteLineAsync("UserSettingsRepo.cs > GetUserSettingsByUserId() :: " + e.Message);
        }

        // add new settings if none exist
        var newSettings = new UserSettings
        {
            UserSettingsId = Guid.NewGuid(),
            UserId = userId,
            DefaultDownloadDirectory = "",
            ShowImportToastOnLoad = true
        };

        await AddUserSettings(newSettings);

        Settings["UserSettingsId"] = newSettings.UserSettingsId.ToString();
        Settings["UserId"] = newSettings.UserId.ToString();
        Settings["ShowImportToastOnLoad"] = "";
        Settings["DefaultDownloadDirectory"] = "";

        await LoadValuesAsync();
    }

    /// <summary>
    /// Reads the key/value settings over their defaults. Migration: with no VnSyncDirectory stored yet, the old
    /// "Import destination" (DefaultDownloadDirectory) becomes the sync directory, or the default folder when that is
    /// empty; the result is saved so later default changes don't move the library.
    /// </summary>
    private async Task LoadValuesAsync()
    {
        var stored = new HashSet<string>();
        try
        {
            var db = await _factory.CreateOpenConnectionAsync();
            await using var cmd = db.CreateCommand();
            cmd.CommandText = "SELECT Key, Value FROM UserSettingValues WHERE UserSettingsId = @UserSettingsId";
            cmd.Parameters.AddWithValue("@UserSettingsId", Settings["UserSettingsId"]);
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                var key = reader.GetString(0);
                if (!SettingsKeys.Defaults.ContainsKey(key)) continue;
                Settings[key] = reader.GetString(1);
                stored.Add(key);
            }
        }
        catch (Exception e)
        {
            await Console.Error.WriteLineAsync("UserSettingsRepo.cs > LoadValuesAsync() :: " + e.Message);
            return;
        }

        if (!stored.Contains(SettingsKeys.VnSyncDirectory) || string.IsNullOrWhiteSpace(Settings[SettingsKeys.VnSyncDirectory]))
        {
            var oldDestination = Settings.GetValueOrDefault("DefaultDownloadDirectory", "");
            Settings[SettingsKeys.VnSyncDirectory] = string.IsNullOrWhiteSpace(oldDestination)
                ? SettingsKeys.DefaultSyncDirectory
                : oldDestination;
            await SaveValueAsync(SettingsKeys.VnSyncDirectory);
        }
    }

    /// <summary>Stores one key/value setting (a key from <see cref="SettingsKeys"/>).</summary>
    public async Task SaveValueAsync(string key)
    {
        if (!Settings.TryGetValue("UserSettingsId", out var settingsId)) return; // not loaded yet

        var db = await _factory.CreateOpenConnectionAsync();
        await using var cmd = db.CreateCommand();
        cmd.CommandText = """
                          INSERT INTO UserSettingValues (UserSettingsId, Key, Value)
                          VALUES (@UserSettingsId, @Key, @Value)
                          ON CONFLICT (UserSettingsId, Key) DO UPDATE SET Value = excluded.Value;
                          """;
        cmd.Parameters.AddWithValue("@UserSettingsId", settingsId);
        cmd.Parameters.AddWithValue("@Key", key);
        cmd.Parameters.AddWithValue("@Value", Settings[key]);

        try
        {
            await cmd.ExecuteNonQueryAsync();
        }
        catch (Exception e)
        {
            await Console.Error.WriteLineAsync("UserSettingsRepo.cs > SaveValueAsync() :: " + e.Message);
        }
    }

    public async Task UpdateUserSettingsById()
    {
        var db = await _factory.CreateOpenConnectionAsync();
        await using var cmd = db.CreateCommand();

        cmd.CommandText = """
                          UPDATE UserSettings
                          SET DefaultDownloadDirectory = @DefaultDownloadDirectory
                          WHERE UserSettingsId = @UserSettingsId;
                          """;

        cmd.Parameters.AddWithValue("@DefaultDownloadDirectory", Settings["DefaultDownloadDirectory"]);
        cmd.Parameters.AddWithValue("@UserSettingsId", Settings["UserSettingsId"]);

        try
        {
            await cmd.ExecuteNonQueryAsync();
        }
        catch (Exception e)
        {
            await Console.Error.WriteLineAsync("UserSettingsRepo.cs > UpdateUserSettingsById() EXCEPTION :: " +
                                               e.Message);
        }
    }

    public async Task AddUserSettings(UserSettings userSettings)
    {
        var db = await _factory.CreateOpenConnectionAsync();
        await using var cmd = db.CreateCommand();
        cmd.CommandText = """
                          INSERT INTO UserSettings(
                                     UserSettingsId,
                                     UserId,
                                     ShowImportToastOnLoad,
                                     DefaultDownloadDirectory
                          ) VALUES (
                                    @UserSettingsId,
                                    @UserId,
                                    @ShowImportToastOnLoad,
                                    @DefaultDownloadDirectory
                          )
                          """;

        cmd.Parameters.AddWithValue("@UserSettingsId", userSettings.UserSettingsId);
        cmd.Parameters.AddWithValue("@UserId", userSettings.UserId);
        cmd.Parameters.AddWithValue("@ShowImportToastOnLoad", userSettings.ShowImportToastOnLoad);
        cmd.Parameters.AddWithValue("@DefaultDownloadDirectory", userSettings.DefaultDownloadDirectory);

        try
        {
            await cmd.ExecuteNonQueryAsync();
        }
        catch (Exception e)
        {
            await Console.Error.WriteLineAsync("UserSettingsRepo.cs > AddUserSettings() :: " + e.Message);
        }
    }
}
