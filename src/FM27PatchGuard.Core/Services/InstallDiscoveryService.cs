using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using FM27PatchGuard.Core.Models;
using Microsoft.Win32;

namespace FM27PatchGuard.Core.Services;

public sealed partial class InstallDiscoveryService
{
    private const string DbRelativePath = "shared/data/database/db";

    [GeneratedRegex(@"""path""\s+""([^""]+)""", RegexOptions.IgnoreCase)]
    private static partial Regex SteamLibraryPathRegex();

    public IReadOnlyList<GameInstallation> DiscoverAll()
    {
        var results = new List<GameInstallation>();
        var seenResolved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void TryAdd(string candidatePath, Storefront storefront)
        {
            if (string.IsNullOrWhiteSpace(candidatePath) || IsEditorPath(candidatePath))
                return;

            var install = InspectPath(candidatePath, storefront);
            if (install is null)
                return;

            if (seenResolved.Add(install.ResolvedPath))
                results.Add(install);
        }

        if (OperatingSystem.IsWindows())
        {
            foreach (var steamLib in GetSteamLibrariesWindows())
                TryAdd(Path.Combine(steamLib, "steamapps", "common", "Football Manager 27"), Storefront.Steam);

            foreach (var epicLoc in GetEpicInstallLocationsWindows())
                if (epicLoc.Contains("FootballManager27", StringComparison.OrdinalIgnoreCase)
                    || epicLoc.Contains("Football Manager 27", StringComparison.OrdinalIgnoreCase))
                    TryAdd(epicLoc, Storefront.EpicGames);

            foreach (var xgp in GetXboxGamePassCandidatesWindows())
                TryAdd(xgp, Storefront.XboxGamePass);
        }
        else if (OperatingSystem.IsMacOS())
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            TryAdd(Path.Combine(home, "Library", "Application Support", "Steam", "steamapps", "common",
                "Football Manager 27", "fm.app", "Contents", "PlugIns", "game_plugin.bundle", "Contents", "Resources"),
                Storefront.Steam);
            TryAdd("/Users/Shared/Epic Games/FootballManager27/fm.app/Contents/PlugIns/game_plugin.bundle/Contents/Resources",
                Storefront.EpicGames);
        }

        return results
            .OrderByDescending(i => i.HasBepInEx && File.Exists(Path.Combine(i.ResolvedPath, "BepInEx", "LogOutput.log")))
            .ThenByDescending(i => i.HasBepInEx)
            .ThenByDescending(i => i.IsWritable)
            .ToArray();
    }

    public GameInstallation? InspectPath(string candidatePath, Storefront storefrontHint = Storefront.Manual)
    {
        if (string.IsNullOrWhiteSpace(candidatePath) || IsEditorPath(candidatePath))
            return null;

        if (!Directory.Exists(candidatePath))
            return null;

        var resolved = FileOperations.ResolveJunctionChain(candidatePath);
        if (!Directory.Exists(resolved))
            return null;

        var dbRoot = Path.Combine(resolved, "shared", "data", "database", "db");
        if (!Directory.Exists(dbRoot))
        {
            // Users often select the parent XboxGames\Football Manager 27 folder instead of Content\.
            var contentSub = Path.Combine(resolved, "Content");
            if (Directory.Exists(Path.Combine(contentSub, "shared", "data", "database", "db")))
            {
                resolved = FileOperations.ResolveJunctionChain(contentSub);
                dbRoot = Path.Combine(resolved, "shared", "data", "database", "db");
            }
            else
            {
                return null;
            }
        }

        var dbVersions = Directory.EnumerateDirectories(dbRoot)
            .Select(Path.GetFileName)
            .Where(name => !string.IsNullOrEmpty(name) && name.All(char.IsDigit))
            .OrderByDescending(name => name, StringComparer.Ordinal)
            .Cast<string>()
            .ToArray();

        if (dbVersions.Length == 0)
            return null;

        var isWritable = FileOperations.ProbeDirectoryWritable(resolved);
        var isLockedWindowsApps = !isWritable && resolved.Contains("WindowsApps", StringComparison.OrdinalIgnoreCase);
        var hasBepInEx = Directory.Exists(Path.Combine(resolved, "BepInEx"));
        var versionLabel = DetectVersionLabel(resolved, dbVersions);

        return new GameInstallation
        {
            Storefront = storefrontHint,
            DisplayPath = Path.GetFullPath(candidatePath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            ResolvedPath = resolved,
            UserDataPath = GetDefaultUserDataPath(),
            IsWritable = isWritable,
            IsLockedWindowsApps = isLockedWindowsApps,
            DatabaseVersions = dbVersions,
            HasBepInEx = hasBepInEx,
            DetectedVersionLabel = versionLabel
        };
    }

    public static IReadOnlyList<string> ParseSteamLibraryFoldersVdf(string vdfContent)
    {
        var paths = new List<string>();
        foreach (Match match in SteamLibraryPathRegex().Matches(vdfContent))
        {
            var raw = match.Groups[1].Value.Replace(@"\\", @"\").Trim();
            if (!string.IsNullOrEmpty(raw))
                paths.Add(raw);
        }
        return paths.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public static string? ParseEpicManifestInstallLocation(string jsonContent)
    {
        try
        {
            using var doc = JsonDocument.Parse(jsonContent);
            if (doc.RootElement.TryGetProperty("InstallLocation", out var prop))
                return prop.GetString();
        }
        catch
        {
            // Ignore corrupt or partial manifest files.
        }
        return null;
    }

    public static bool IsEditorPath(string path)
        => path.Contains("Pre-Game Editor", StringComparison.OrdinalIgnoreCase)
           || path.Contains("Football Manager 27 Editor", StringComparison.OrdinalIgnoreCase)
           || path.Contains("Resource Archiver", StringComparison.OrdinalIgnoreCase);

    public static string GetDefaultUserDataPath()
    {
        if (OperatingSystem.IsMacOS())
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(home, "Library", "Application Support", "Sports Interactive", "Football Manager 27");
        }

        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "Sports Interactive", "Football Manager 27");
    }

    public static string GetDatabaseRelativePath() => DbRelativePath;

    private static string DetectVersionLabel(string resolvedPath, IReadOnlyList<string> dbVersions)
    {
        var manifest = Path.Combine(resolvedPath, "MicrosoftGame.config");
        if (File.Exists(manifest))
        {
            try
            {
                var content = File.ReadAllText(manifest);
                var m = Regex.Match(content, @"<Identity[^>]+Version=""([^""]+)""");
                if (m.Success)
                    return $"Pkg {m.Groups[1].Value} (DB {dbVersions[0]})";
            }
            catch
            {
                // Fall through to executable/DB label.
            }
        }

        var exe = Path.Combine(resolvedPath, "fm.exe");
        if (File.Exists(exe))
        {
            try
            {
                var info = FileVersionInfo.GetVersionInfo(exe);
                if (!string.IsNullOrWhiteSpace(info.FileVersion))
                    return $"{info.FileVersion} (DB {dbVersions[0]})";
            }
            catch
            {
                // Ignore unreadable PE metadata.
            }
        }

        return $"DB {dbVersions[0]}";
    }

    private static IEnumerable<string> GetSteamLibrariesWindows()
    {
        var libs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!OperatingSystem.IsWindows())
            return libs;

        var roots = new List<string?>();
        try
        {
            using var hkcu = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            roots.Add(hkcu?.GetValue("SteamPath") as string);
        }
        catch { }

        try
        {
            using var hklm = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Valve\Steam");
            roots.Add(hklm?.GetValue("InstallPath") as string);
        }
        catch { }

        foreach (var rawRoot in roots)
        {
            if (string.IsNullOrWhiteSpace(rawRoot))
                continue;

            var root = rawRoot.Replace('/', '\\');
            libs.Add(root);

            var vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
            if (!File.Exists(vdf))
                continue;

            try
            {
                foreach (var p in ParseSteamLibraryFoldersVdf(File.ReadAllText(vdf)))
                    libs.Add(p);
            }
            catch { }
        }

        foreach (var drive in DriveInfo.GetDrives().Where(d => d.IsReady && d.DriveType == DriveType.Fixed))
        {
            libs.Add(Path.Combine(drive.RootDirectory.FullName, "SteamLibrary"));
            libs.Add(Path.Combine(drive.RootDirectory.FullName, "Program Files (x86)", "Steam"));
        }

        return libs;
    }

    private static IEnumerable<string> GetEpicInstallLocationsWindows()
    {
        var manifestDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Epic", "EpicGamesLauncher", "Data", "Manifests");

        if (!Directory.Exists(manifestDir))
            yield break;

        foreach (var item in Directory.EnumerateFiles(manifestDir, "*.item"))
        {
            string? loc = null;
            try
            {
                loc = ParseEpicManifestInstallLocation(File.ReadAllText(item));
            }
            catch { }

            if (!string.IsNullOrWhiteSpace(loc))
                yield return loc;
        }
    }

    private static IEnumerable<string> GetXboxGamePassCandidatesWindows()
    {
        var candidates = new List<string>();
        var windowsApps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps");
        if (Directory.Exists(windowsApps))
        {
            try
            {
                foreach (var dir in Directory.EnumerateDirectories(windowsApps, "SportsInteractive.FootballManager27*"))
                    candidates.Add(dir);
            }
            catch
            {
                // Enumeration on Program Files\WindowsApps can fail without rights; fall back to fixed drive scans.
            }
        }

        foreach (var drive in DriveInfo.GetDrives().Where(d => d.IsReady && d.DriveType == DriveType.Fixed))
        {
            var root = drive.RootDirectory.FullName;
            candidates.Add(Path.Combine(root, "XboxGames", "Football Manager 27", "Content"));
            candidates.Add(Path.Combine(root, "gamepass", "Football Manager 27", "Content"));

            var driveWinApps = Path.Combine(root, "WindowsApps");
            if (!Directory.Exists(driveWinApps))
                continue;

            try
            {
                foreach (var dir in Directory.EnumerateDirectories(driveWinApps, "SportsInteractive.FootballManager27*"))
                    candidates.Add(dir);
            }
            catch { }
        }

        return candidates;
    }
}
