namespace ImageViewer_AVN.DataModels.User;

public class ImageViewerUser
{
    public Guid UserId { get; init; }
    public string? UserName { get; init; }
    public string? Password { get; init; }
    public string? Email { get; init; }
    public bool IsLoggedInFlag { get; init; } = false;
}