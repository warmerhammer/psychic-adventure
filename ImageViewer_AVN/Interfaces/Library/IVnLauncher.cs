using ImageViewer_AVN.DataModels.Library;

namespace ImageViewer_AVN.Interfaces.Library;

/// <summary>
/// What the library's "Open" / "Play" does: launch the visual novel. Only ever called from a user's click. The default
/// (<c>VnLauncher</c>) opens a Steam link through the shell and starts a local visual novel's executable; a custom
/// reader will plug in here later.
/// </summary>
public interface IVnLauncher
{
    /// <summary>
    /// Launches the entry. For a local visual novel without a known executable the user is asked to choose one (and the
    /// choice is saved). Returns false when the user cancelled that choice; throws when launching failed.
    /// </summary>
    Task<bool> LaunchAsync(LibraryEntry entry, CancellationToken ct = default);

    /// <summary>Asks the user which program starts a local visual novel and saves the choice. False when cancelled.</summary>
    Task<bool> ChooseExecutableAsync(LibraryEntry entry);

    /// <summary>
    /// Plays an installed Steam app that may have no link in a collection: opens steam://rungameid/&lt;appid&gt; through
    /// the shell, so Steam starts the game. Only ever called from a user's click.
    /// </summary>
    Task LaunchSteamAppAsync(long appId);

    /// <summary>True while a process this launcher started for the entry is still running.</summary>
    bool IsRunning(Guid entryId);
}

/// <summary>Asks the user to pick a program file (UI). Returns the full path, or null when cancelled.</summary>
public interface IExecutablePicker
{
    string? PickExecutable(string title, string folder, string? suggested);
}
