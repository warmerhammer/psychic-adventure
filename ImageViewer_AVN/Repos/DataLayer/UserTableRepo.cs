using ImageViewer_AVN.Data.Database;
using ImageViewer_AVN.DataModels.User;
using Microsoft.Data.Sqlite;

namespace ImageViewer_AVN.Repos.DataLayer;

public class UserTableRepo(IDbConnectionFactory factory)
{
    public async Task<ImageViewerUser?> GetUserByEmail(string email)
    {
        await using var db = await factory.CreateOpenConnectionAsync();
        await using var cmd = db.CreateCommand();
        var user = new ImageViewerUser();

        cmd.CommandText = """
                          SELECT * FROM User
                          WHERE UserEmail = @UserEmail; 
                          """;

        cmd.Parameters.AddWithValue("@UserEmail", email);

        try
        {
            await using var reader = await cmd.ExecuteReaderAsync();

            if (reader.HasRows)
                while (await reader.ReadAsync())
                {
                    user = MapRow(reader);
                    break;
                }
            else
            {
                user = new ImageViewerUser
                {
                    UserId = Guid.NewGuid(),
                    UserName = "",
                    Email = email
                };
                await AddNewUser(user);
            }
        }
        catch (Exception e)
        {
            await Console.Error.WriteLineAsync("UserTableRepo.cs > GetUserByEmail() :: " + e.Message);
        }

        return user;
    }

    public async Task AddNewUser(ImageViewerUser user)
    {
        await using var db = await factory.CreateOpenConnectionAsync();
        await using var cmd = db.CreateCommand();

        cmd.CommandText = """
                          INSERT INTO User (
                                            UserId,
                                            UserName,
                                            UserEmail
                          )
                          VALUES (
                                  @UserId,
                                  @UserName,
                                  @UserEmail
                          )
                          """;

        cmd.Parameters.AddWithValue("@UserId", user.UserId);
        cmd.Parameters.AddWithValue("@UserName", user.UserName);
        cmd.Parameters.AddWithValue("@UserEmail", user.Email);

        try
        {
            await cmd.ExecuteNonQueryAsync();
        }
        catch (Exception e)
        {
            await Console.Error.WriteLineAsync("ImportRepo.cs > UpdateImportIntent() :: " + e.Message);
        }
    }


    private static ImageViewerUser MapRow(SqliteDataReader r) => new()
    {
        UserId = Guid.Parse(r.GetString(r.GetOrdinal("UserId"))),
        UserName = r.GetString(r.GetOrdinal("UserName")),
        Email = r.GetString(r.GetOrdinal("UserEmail")),
        IsLoggedInFlag = r.GetBoolean(r.GetOrdinal("IsLoggedInFlag"))
    };
}