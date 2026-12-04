using System.Diagnostics;
using ImageViewer_AVN.DataModels.Library;
using ImageViewer_AVN.Services.Library;
using Xunit.Abstractions;

namespace ImageViewer_AVN.Tests;

/// <summary>
/// Launches real games from a local games folder. Off by default: set VNLIB_REAL_GAMES to the folder (for example
/// D:\Games) to run. Nothing is written into the game folders; launched games are closed again after the check.
/// </summary>
public class RealGameLaunchTests(ITestOutputHelper output) : LibraryFixture
{
    private static readonly string? GamesFolder = Environment.GetEnvironmentVariable("VNLIB_REAL_GAMES");

    [SkippableFact]
    public void Suggests_an_executable_for_every_game_folder()
    {
        Skip.If(GamesFolder == null, "VNLIB_REAL_GAMES not set");
        foreach (var folder in Directory.GetDirectories(GamesFolder!))
        {
            var suggested = VnLauncher.SuggestExecutable(folder);
            var engine = suggested == null ? null : VnLauncher.DetectEngine(suggested);
            output.WriteLine($"{Path.GetFileName(folder),-50} -> {(suggested == null ? "(none)" : Path.GetRelativePath(folder, suggested))} [{engine}]");
        }
    }

    [SkippableTheory]
    [InlineData("CaneandAble-0.12-pc", "RenPy")]
    [InlineData("True_Bond_c1p6s-Win", "Godot")]
    public async Task Plays_a_real_game(string folderName, string engine)
    {
        Skip.If(GamesFolder == null, "VNLIB_REAL_GAMES not set");
        var folder = Path.Combine(GamesFolder!, folderName);
        Skip.IfNot(Directory.Exists(folder), $"{folder} not found");

        var exe = VnLauncher.SuggestExecutable(folder)!;
        Assert.Equal(engine, VnLauncher.DetectEngine(exe)?.ToString());

        // The entry carries the choice in memory, so nothing is written next to the game.
        var entry = new LibraryEntry(Guid.NewGuid(), LibraryEntryKind.LocalVn)
        {
            Title = folderName,
            Path = folder,
            Sidecar = new VnSidecar { ExecutableRelativePath = Path.GetRelativePath(folder, exe) }
        };
        var launcher = new VnLauncher(Library, new FakePicker { Answer = (_, _) => throw new Xunit.Sdk.XunitException("asked") });

        try
        {
            Assert.True(await launcher.LaunchAsync(entry));
            await Task.Delay(TimeSpan.FromSeconds(6));
            var running = ProcessesIn(folder);
            output.WriteLine($"{folderName}: {string.Join(", ", running.Select(p => $"{p.ProcessName} ({p.Id})"))}");
            Assert.NotEmpty(running);
        }
        finally
        {
            foreach (var process in ProcessesIn(folder))
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                }
            }
        }
    }

    private static List<Process> ProcessesIn(string folder)
    {
        var prefix = Path.GetFullPath(folder) + Path.DirectorySeparatorChar;
        var found = new List<Process>();
        foreach (var process in Process.GetProcesses())
        {
            try
            {
                if (process.MainModule?.FileName is { } file && file.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    found.Add(process);
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
            }
        }

        return found;
    }
}
