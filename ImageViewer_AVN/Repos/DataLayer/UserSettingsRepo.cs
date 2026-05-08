using System.IO;
using ImageViewer_AVN.Data.Database;
using ImageViewer_AVN.Data.Enums;
using ImageViewer_AVN.DataModels.User;

namespace ImageViewer_AVN.Repos.DataLayer;

public class UserSettingsRepo(IDbConnectionFactory factory)
{
    public readonly Dictionary<object, string> Settings = new()
    {
        {
            SettingsIv.DefaultDownloadDirectory, Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "Downloads"
            )
        }
    };

    public async Task GetUserSettingsByUserId(Guid userId)
    {
        var db = await factory.CreateOpenConnectionAsync();
        await using var cmd = db.CreateCommand();

        cmd.CommandText = """
                          SELECT * FROM UserSettings
                          WHERE UserId   = @UserId; 
                          """;

        cmd.Parameters.AddWithValue("@UserId", userId);

        try
        {
            await using var reader = await cmd.ExecuteReaderAsync();

            if (reader.HasRows)
            {
                while (await reader.ReadAsync())
                {
                    Settings["UserSettingsId"] = reader["UserSettingsId"].ToString() ?? "";
                    Settings["UserId"] = reader["UserId"].ToString() ?? "";
                    Settings["ShowImportToastOnLoad"] = reader["ShowImportToastOnLoad"].ToString() ?? "true";
                    Settings["DefaultDownloadDirectory"] = (string)reader["DefaultDownloadDirectory"];
                }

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
    }

    public async Task UpdateUserSettingsById()
    {
        var db = await factory.CreateOpenConnectionAsync();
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
        var db = await factory.CreateOpenConnectionAsync();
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