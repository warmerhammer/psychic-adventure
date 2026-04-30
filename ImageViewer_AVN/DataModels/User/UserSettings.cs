namespace ImageViewer_AVN.DataModels.User;

public class UserSettings
{
    public Guid UserSettingsId { get; set; }
    public Guid UserId { get; set; }
    public bool ShowImportToastOnLoad { get; set; }
    public string? DefaultDownloadDirectory { get; init; } = "";
}