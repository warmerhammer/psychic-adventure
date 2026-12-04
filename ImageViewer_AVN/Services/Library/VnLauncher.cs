using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Windows;
using ImageViewer_AVN.Data.Enums;
using ImageViewer_AVN.DataModels.Library;
using ImageViewer_AVN.Interfaces.Library;
using ImageViewer_AVN.Services.GameProcess;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ImageViewer_AVN.Services.Library;

/// <summary>
/// Default <see cref="IVnLauncher"/>. A Steam link is opened through the shell (Steam starts the game, as when the .url is
/// double-clicked in Explorer). A local visual novel runs the sidecar's executableRelativePath with the executable's
/// folder as the working directory; without one, the user picks the program (with the best guess preselected) and the
/// choice is saved to the sidecar, so they are asked once.
/// <para>
/// With a <see cref="VnProcessService"/>, a local visual novel's program is started through it, under the entry's AVN
/// row (kept by <see cref="LibraryAvnSync"/>): the session's play time is added to the row when it exits, and Ren'Py
/// saves are captured as saved scenes (if the player allows it). It runs one visual novel at a time; a second one is
/// started untracked.
/// </para>
/// </summary>
public sealed class VnLauncher(
    LibraryService library,
    IExecutablePicker picker,
    ILogger<VnLauncher>? logger = null,
    VnProcessService? sessions = null,
    LibraryAvnSync? avnSync = null) : IVnLauncher
{
    private readonly ILogger _logger = (ILogger?)logger ?? NullLogger.Instance;
    private readonly ConcurrentDictionary<Guid, Process> _running = new();

    public bool IsRunning(Guid entryId)
    {
        if (sessions?.CurrentVnId == entryId) return true;
        if (!_running.TryGetValue(entryId, out var process)) return false;
        try
        {
            if (!process.HasExited) return true;
        }
        catch (InvalidOperationException)
        {
        }

        _running.TryRemove(entryId, out _);
        return false;
    }

    public async Task<bool> LaunchAsync(LibraryEntry entry, CancellationToken ct = default)
    {
        if (entry.Kind == LibraryEntryKind.SteamLink)
        {
            if (!File.Exists(entry.Path)) throw new FileNotFoundException("The Steam link file is missing.", entry.Path);
            using var _ = Process.Start(new ProcessStartInfo(entry.Path) { UseShellExecute = true });
            return true;
        }

        var exe = ResolveExecutable(entry);
        if (exe == null)
        {
            if (!await ChooseExecutableAsync(entry)) return false;
            exe = ResolveExecutable(library.FindEntry(entry.Id) ?? entry)
                  ?? throw new FileNotFoundException("The chosen program couldn't be found.");
        }

        ct.ThrowIfCancellationRequested();
        if (await TryStartTrackedAsync(entry, exe)) return true;
        Start(entry.Id, exe);
        return true;
    }

    public Task LaunchSteamAppAsync(long appId)
    {
        using var _ = Process.Start(new ProcessStartInfo(InternetShortcut.SteamRunUrl(appId)) { UseShellExecute = true });
        return Task.CompletedTask;
    }

    public async Task<bool> ChooseExecutableAsync(LibraryEntry entry)
    {
        if (entry.Kind != LibraryEntryKind.LocalVn) return false;
        if (!Directory.Exists(entry.Path)) throw new DirectoryNotFoundException($"The folder is missing: {entry.Path}");

        var picked = picker.PickExecutable(entry.Title, entry.Path, ResolveExecutable(entry) ?? SuggestExecutable(entry.Path));
        if (picked == null) return false;

        var full = Path.GetFullPath(picked);
        if (!IsInside(full, entry.Path))
            throw new InvalidOperationException("Choose a program inside the visual novel's own folder.");

        await library.SetExecutableAsync(entry.Id, Path.GetRelativePath(entry.Path, full), DetectEngine(full)?.ToString());
        return true;
    }

    /// <summary>
    /// Starts a local visual novel's program through <see cref="VnProcessService"/> (play time, saved scenes). False
    /// when that isn't possible (no service, an HTML visual novel, or another visual novel is already tracked), so the
    /// caller starts it the plain way.
    /// </summary>
    private async Task<bool> TryStartTrackedAsync(LibraryEntry entry, string exe)
    {
        if (sessions == null || avnSync == null) return false;
        if (!exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return false;
        if (sessions.IsRunning)
        {
            _logger.LogInformation("{Title} started without play time tracking: another visual novel is running",
                entry.Title);
            return false;
        }

        await avnSync.EnsureAsync(library.FindEntry(entry.Id) ?? entry); // the row must exist and have today's folder
        await sessions.StartVn(entry.Id, exe);
        return true;
    }

    private void Start(Guid entryId, string exe)
    {
        if (!exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            // An HTML visual novel's index.html: open it with the default browser.
            using var _ = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
            return;
        }

        // No stdout/stderr redirection: nothing would read the pipes and the game could block on a full buffer.
        var process = Process.Start(new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(exe)!
        }) ?? throw new InvalidOperationException($"Couldn't start {Path.GetFileName(exe)}.");

        _logger.LogInformation("Launched {Exe} (pid {Pid})", exe, process.Id);
        process.EnableRaisingEvents = true;
        process.Exited += (_, _) =>
        {
            _running.TryRemove(entryId, out _);
            process.Dispose();
        };
        _running[entryId] = process;
    }

    /// <summary>The sidecar's executable as a full path, when it is set, exists and lies inside the folder.</summary>
    public static string? ResolveExecutable(LibraryEntry entry)
    {
        if (entry.Kind != LibraryEntryKind.LocalVn || entry.Sidecar?.ExecutableRelativePath is not { Length: > 0 } relative)
            return null;
        var full = Path.GetFullPath(Path.Combine(entry.Path, relative));
        return IsInside(full, entry.Path) && File.Exists(full) ? full : null;
    }

    /// <inheritdoc cref="VnDetector.SuggestExecutable"/>
    public static string? SuggestExecutable(string folder) => VnDetector.SuggestExecutable(folder);

    /// <inheritdoc cref="VnDetector.DetectEngine"/>
    public static VNEngine? DetectEngine(string exe) => VnDetector.DetectEngine(exe);

    private static bool IsInside(string fullPath, string folder) =>
        fullPath.StartsWith(Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase);
}

/// <summary>Standard Windows "Open" dialog, opened in the visual novel's folder with the best guess preselected.</summary>
public sealed class WpfExecutablePicker : IExecutablePicker
{
    public string? PickExecutable(string title, string folder, string? suggested)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = $"Choose the program that starts “{title}”",
            Filter = "Programs (*.exe)|*.exe",
            InitialDirectory = suggested != null ? Path.GetDirectoryName(suggested) : folder,
            FileName = suggested != null ? Path.GetFileName(suggested) : "",
            CheckFileExists = true,
            DereferenceLinks = true
        };
        return dialog.ShowDialog(Application.Current?.MainWindow) == true ? dialog.FileName : null;
    }
}
