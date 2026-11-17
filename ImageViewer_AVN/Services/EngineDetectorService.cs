using System.IO;
using ImageViewer_AVN.Data.Enums;
using ImageViewer_AVN.DataModels.Browser;
using Microsoft.Extensions.Logging;

namespace ImageViewer_AVN.Services;

public class EngineDetectorService(ILogger<EngineDetectorService> logger)
{
    public VNEngine Detect(ImportIntent ii)
    {
        try
        {
            if (ii.GameFolder == null) return VNEngine.Unknown;
            if (IsRenPy(ii)) return VNEngine.RenPy;
            if (IsTyranoBuilder(ii)) return VNEngine.TyranoBuilder;
            return IsGodot(ii) ? VNEngine.Godot : VNEngine.Unknown;
        }
        catch (Exception e)
        {
            logger.LogError(e, "EngineDetectorService.cs > Detect()");
            Console.Error.WriteLine("EngineDetectorService.cs > Detect() :: " + e.Message);
            return VNEngine.Unknown;
        }
    }

    private bool IsRenPy(ImportIntent ii)
    {
        var gameDir = FindRenpyGameFolder(ii.GameFolder!, maxDepth: 6);

        if (gameDir == null) return false;

        // Primary signals
        var hasGameFolder = Directory.Exists(Path.Combine(gameDir, "game"));
        var hasRenpyFolder = Directory.Exists(Path.Combine(gameDir, "renpy"));
        var hasRpyFiles = Directory.Exists(Path.Combine(gameDir, "game")) &&
                          Directory.EnumerateFiles(Path.Combine(gameDir, "game"), "*.rpy",
                              SearchOption.TopDirectoryOnly).Any();
        var hasRpycFiles = Directory.Exists(Path.Combine(gameDir, "game")) &&
                           Directory.EnumerateFiles(Path.Combine(gameDir, "game"), "*.rpyc",
                               SearchOption.TopDirectoryOnly).Any();

        if ((!hasGameFolder || !hasRenpyFolder) &&
            (!hasGameFolder || (!hasRpyFiles && !hasRpycFiles))) return false;

        ii.GameFolder = gameDir;
        return true;
    }

    private string? FindRenpyGameFolder(string currentDir, int maxDepth)
    {
        if (maxDepth < 0 || !Directory.Exists(currentDir)) return null;

        var candidate = Path.Combine(currentDir, "renpy");
        if (Directory.Exists(candidate))
            return currentDir;

        try
        {
            foreach (var subDir in Directory.GetDirectories(currentDir))
            {
                var result = FindRenpyGameFolder(subDir, maxDepth - 1);
                if (result != null) return result;
            }
        }
        catch (UnauthorizedAccessException e)
        {
            logger.LogError(e, $"{nameof(EngineDetectorService)} > FindDataDirectory");
        }

        return null;
    }

    private bool IsTyranoBuilder(ImportIntent ii)
    {
        var dataDir = FindTyranoDataDirectory(ii.GameFolder!, maxDepth: 6);

        if (dataDir == null) return false;

        var hasScenario = Directory.Exists(Path.Combine(dataDir, "scenario"));
        var hasBgImage = Directory.Exists(Path.Combine(dataDir, "bgimage"));
        var hasFgImage = Directory.Exists(Path.Combine(dataDir, "fgimage"));

        // Also check for Tyrano runtime files
        var appDir = Path.GetDirectoryName(dataDir)!;
        var hasTyranoJs = File.Exists(Path.Combine(appDir, "tyrano.js")) ||
                          File.Exists(Path.Combine(appDir, "index.html")) &&
                          Directory.Exists(Path.Combine(appDir, "tyrano"));

        if ((!hasScenario || (!hasBgImage && !hasFgImage)) && !hasTyranoJs) return false;

        ii.GameFolder = dataDir;
        return true;
    }


    /// <summary>
    /// Recursively searches for a 'data' directory that looks like a TyranoBuilder
    /// data folder (i.e. contains 'scenario' or 'bgimage'/'fgimage' subdirectories).
    /// </summary>
    private string? FindTyranoDataDirectory(string currentDir, int maxDepth)
    {
        if (maxDepth < 0 || !Directory.Exists(currentDir)) return null;

        var candidate = Path.Combine(currentDir, "data");
        if (Directory.Exists(candidate))
        {
            // Confirm it's a Tyrano data dir, not just any folder named 'data'
            var looksLikeTyrano = Directory.Exists(Path.Combine(candidate, "scenario"))
                                  || Directory.Exists(Path.Combine(candidate, "bgimage"))
                                  || Directory.Exists(Path.Combine(candidate, "fgimage"));
            if (looksLikeTyrano) return candidate;
        }

        // Recurse into subdirectories
        try
        {
            foreach (string subDir in Directory.GetDirectories(currentDir))
            {
                var result = FindTyranoDataDirectory(subDir, maxDepth - 1);
                if (result != null) return result;
            }
        }
        catch (UnauthorizedAccessException e)
        {
            logger.LogError(e, $"{nameof(EngineDetectorService)} > FindDataDirectory");
        }

        return null;
    }

    private bool IsGodot(ImportIntent ii)
    {
        var gameDir = FindGodotGameFolder(ii.GameFolder!, maxDepth: 6);

        if (gameDir == null) return false;

        // Primary signals: a .pck pack file and/or an executable next to it.
        var pckFiles = Directory.EnumerateFiles(gameDir, "*.pck",
            SearchOption.TopDirectoryOnly).ToList();
        var hasPck = pckFiles.Any();

        // Godot 4 web/standalone exports may embed the pack inside the binary,
        // or ship a .pck whose basename matches the executable.
        var exeFiles = Directory.EnumerateFiles(gameDir, "*.exe",
            SearchOption.TopDirectoryOnly).ToList();
        var hasMatchingExe = pckFiles.Any(pck =>
            exeFiles.Any(exe =>
                string.Equals(
                    Path.GetFileNameWithoutExtension(pck),
                    Path.GetFileNameWithoutExtension(exe),
                    StringComparison.OrdinalIgnoreCase)));

        // Secondary signal: project metadata left in source/exported trees.
        var hasProjectGodot = File.Exists(Path.Combine(gameDir, "project.godot"));
        var hasBootSplash = File.Exists(Path.Combine(gameDir, ".godot")) ||
                            Directory.Exists(Path.Combine(gameDir, ".godot"));

        // Strongest signal: verify the GDPC magic header on any .pck found,
        // which distinguishes a Godot pack from unrelated .pck files
        // (e.g. Wwise audio banks).
        var hasGodotPack = pckFiles.Any(IsGodotPack);

        if (!hasGodotPack && !hasMatchingExe && !hasProjectGodot && !hasBootSplash)
        {
            // Last resort: a .pck exists but failed the magic check, and no
            // other corroborating signal — not confidently Godot.
            if (!hasPck) return false;
            return false;
        }

        ii.GameFolder = gameDir;
        return true;
    }

    private string? FindGodotGameFolder(string root, int maxDepth)
    {
        var queue = new Queue<(string dir, int depth)>();
        queue.Enqueue((root, 0));

        while (queue.Count > 0)
        {
            var (dir, depth) = queue.Dequeue();

            try
            {
                // A folder qualifies if it contains a .pck, a project.godot,
                // or a .godot metadata folder.
                if (Directory.EnumerateFiles(dir, "*.pck",
                        SearchOption.TopDirectoryOnly).Any() ||
                    File.Exists(Path.Combine(dir, "project.godot")) ||
                    Directory.Exists(Path.Combine(dir, ".godot")))
                {
                    return dir;
                }
            }
            catch (UnauthorizedAccessException)
            {
                /* skip */
            }
            catch (DirectoryNotFoundException)
            {
                /* skip */
            }

            if (depth >= maxDepth) continue;

            try
            {
                foreach (var sub in Directory.EnumerateDirectories(dir))
                    queue.Enqueue((sub, depth + 1));
            }
            catch (UnauthorizedAccessException)
            {
                /* skip */
            }
            catch (DirectoryNotFoundException)
            {
                /* skip */
            }
        }

        return null;
    }


// Verifies the Godot pack magic number ("GDPC" = 0x43504447) at the start
// of the file, or at the end for packs embedded in an executable.
    private bool IsGodotPack(string path)
    {
        const uint GDPC_MAGIC = 0x43504447; // 'G','D','P','C' little-endian

        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.Read);
            using var br = new BinaryReader(fs);

            if (fs.Length < 4) return false;

            // Check magic at the start (standalone .pck).
            fs.Seek(0, SeekOrigin.Begin);
            if (br.ReadUInt32() == GDPC_MAGIC) return true;

            // Check magic at the end (pack appended to a binary: the last 4 bytes
            // are the magic, preceded by a reserved field and the pack offset).
            if (fs.Length >= 4)
            {
                fs.Seek(-4, SeekOrigin.End);
                if (br.ReadUInt32() == GDPC_MAGIC) return true;
            }

            return false;
        }
        catch
        {
            return false;
        }
    }
}