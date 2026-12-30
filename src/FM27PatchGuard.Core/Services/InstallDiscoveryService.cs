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

    [GeneratedRegex(@"""appid""\s+""(\d+)""", RegexOptions.IgnoreCase)]
    private static partial Regex SteamAppIdRegex();

    [GeneratedRegex(@"""installdir""\s+""([^""]+)""", RegexOptions.IgnoreCase)]
    private static partial Regex SteamInstallDirRegex();

    public IReadOnlyList<GameInstallation> DiscoverAll()
    {
        var results = new List<GameInstallation>();
        var pathComparer = OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;
        var seenResolved = new HashSet<string>(pathComparer);

        void TryAdd(string candidatePath, Storefront storefront, string? steamRootHint = null)
        {
            if (string.IsNullOrWhiteSpace(candidatePath) || IsEditorPath(candidatePath))
                return;

            var install = InspectPath(candidatePath, storefront, steamRootHint);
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
        else if (OperatingSystem.IsLinux())
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            foreach (var install in DiscoverLinuxSteamInstallations(GetLinuxSteamRoots(home)))
            {
                if (seenResolved.Add(install.ResolvedPath))
                    results.Add(install);
            }
        }

        return results
            .OrderByDescending(i => i.HasBepInEx && File.Exists(Path.Combine(i.ResolvedPath, "BepInEx", "LogOutput.log")))
            .ThenByDescending(i => i.HasBepInEx)
            .ThenByDescending(i => i.IsWritable)
            .ToArray();
    }

    public IReadOnlyList<GameInstallation> DiscoverLinuxSteamInstallations(IEnumerable<string> steamRoots)
    {
        var pathComparer = OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;
        var results = new List<GameInstallation>();
        var seenResolved = new HashSet<string>(pathComparer);
        var existingRoots = new List<string>();
        var seenRoots = new HashSet<string>(pathComparer);

        foreach (var rawRoot in steamRoots)
        {
            if (string.IsNullOrWhiteSpace(rawRoot) || !Directory.Exists(rawRoot))
                continue;

            var resolvedRoot = FileOperations.ResolveJunctionChain(rawRoot);
            if (Directory.Exists(resolvedRoot) && seenRoots.Add(resolvedRoot))
                existingRoots.Add(resolvedRoot);
        }

        var primaryRoot = existingRoots.FirstOrDefault(r => Directory.Exists(Path.Combine(r, "userdata")))
                          ?? existingRoots.FirstOrDefault();

        foreach (var root in existingRoots)
        {
            var libs = new HashSet<string>(pathComparer) { root };
            foreach (var vdfRel in new[] { Path.Combine("steamapps", "libraryfolders.vdf"), Path.Combine("config", "libraryfolders.vdf") })
            {
                var vdf = Path.Combine(root, vdfRel);
                if (!File.Exists(vdf))
                    continue;

                try
                {
                    foreach (var p in ParseSteamLibraryFoldersVdf(File.ReadAllText(vdf)))
                        libs.Add(p);
                }
                catch { }
            }

            var steamRootHint = Directory.Exists(Path.Combine(root, "userdata")) ? root : (primaryRoot ?? root);
            foreach (var lib in libs)
            {
                var candidate = Path.Combine(lib, "steamapps", "common", "Football Manager 27");
                if (IsEditorPath(candidate))
                    continue;

                var install = InspectPath(candidate, Storefront.Steam, steamRootHint);
                if (install is not null && seenResolved.Add(install.ResolvedPath))
                    results.Add(install);
            }
        }

        return results;
    }

    public GameInstallation? InspectPath(string candidatePath, Storefront storefrontHint = Storefront.Manual, string? steamRootHint = null)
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

        var steamAppId = ResolveSteamAppId(resolved);
        var steamRoot = ResolveSteamRootPath(resolved, steamRootHint);
        var protonPrefix = ResolveProtonPrefixPath(resolved, steamAppId, steamRoot);
        var userDataPath = !string.IsNullOrEmpty(protonPrefix)
            ? GetProtonUserDataPath(protonPrefix)
            : GetDefaultUserDataPath();

        return new GameInstallation
        {
            Storefront = storefrontHint,
            DisplayPath = Path.GetFullPath(candidatePath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            ResolvedPath = resolved,
            UserDataPath = userDataPath,
            IsWritable = isWritable,
            IsLockedWindowsApps = isLockedWindowsApps,
            DatabaseVersions = dbVersions,
            HasBepInEx = hasBepInEx,
            DetectedVersionLabel = versionLabel,
            SteamAppId = steamAppId,
            SteamRootPath = steamRoot,
            ProtonPrefixPath = protonPrefix
        };
    }

    public static IReadOnlyList<string> GetLinuxSteamRoots(string homeDir)
    {
        if (string.IsNullOrWhiteSpace(homeDir))
            return [];

        return
        [
            Path.Combine(homeDir, ".local", "share", "Steam"),
            Path.Combine(homeDir, ".steam", "steam"),
            Path.Combine(homeDir, ".var", "app", "com.valvesoftware.Steam", ".local", "share", "Steam")
        ];
    }

    public static string? ResolveSteamAppId(string installPath)
    {
        if (string.IsNullOrWhiteSpace(installPath))
            return null;

        try
        {
            var trimmed = installPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var commonDir = Path.GetDirectoryName(trimmed);
            var steamAppsDir = commonDir is null ? null : Path.GetDirectoryName(commonDir);
            if (steamAppsDir is null || !Directory.Exists(steamAppsDir))
                return null;

            var installFolderName = Path.GetFileName(trimmed);
            foreach (var manifest in Directory.EnumerateFiles(steamAppsDir, "appmanifest_*.acf"))
            {
                var text = File.ReadAllText(manifest);
                var dirMatch = SteamInstallDirRegex().Match(text);
                if (!dirMatch.Success || !string.Equals(dirMatch.Groups[1].Value, installFolderName, StringComparison.OrdinalIgnoreCase))
                    continue;

                var idMatch = SteamAppIdRegex().Match(text);
                if (idMatch.Success)
                    return idMatch.Groups[1].Value;
            }
        }
        catch { }

        return null;
    }

    public static string? ResolveProtonPrefixPath(string installPath, string? steamAppId, string? primarySteamRoot = null)
    {
        if (string.IsNullOrWhiteSpace(installPath) || string.IsNullOrWhiteSpace(steamAppId))
            return null;

        var trimmed = installPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var commonDir = Path.GetDirectoryName(trimmed);
        var steamAppsDir = commonDir is null ? null : Path.GetDirectoryName(commonDir);

        if (!string.IsNullOrEmpty(steamAppsDir))
        {
            var localPfx = Path.Combine(steamAppsDir, "compatdata", steamAppId, "pfx");
            if (Directory.Exists(localPfx))
                return localPfx;
        }

        if (!string.IsNullOrWhiteSpace(primarySteamRoot))
        {
            var fallbackPfx = Path.Combine(primarySteamRoot, "steamapps", "compatdata", steamAppId, "pfx");
            if (Directory.Exists(fallbackPfx))
                return fallbackPfx;
        }

        if (OperatingSystem.IsLinux())
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            foreach (var root in GetLinuxSteamRoots(home))
            {
                var pfx = Path.Combine(root, "steamapps", "compatdata", steamAppId, "pfx");
                if (Directory.Exists(pfx))
                    return pfx;
            }
        }

        return null;
    }

    public static string GetProtonUserDataPath(string protonPrefixPath)
        => Path.Combine(protonPrefixPath, "drive_c", "users", "steamuser", "Documents", "Sports Interactive", "Football Manager 27");

    public static IReadOnlyList<string> ParseSteamLibraryFoldersVdf(string vdfContent)
    {
        var paths = new List<string>();
        foreach (Match match in SteamLibraryPathRegex().Matches(vdfContent))
        {
            // Unescape Windows VDF double backslashes and any escaped POSIX slashes without mangling '/' paths.
            var raw = match.Groups[1].Value.Replace(@"\\", @"\").Replace(@"\/", "/").Trim();
            if (!string.IsNullOrEmpty(raw))
                paths.Add(raw);
        }
        var comparer = OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;
        return paths.Distinct(comparer).ToArray();
    }

    private static string? ResolveSteamRootPath(string resolvedInstallPath, string? steamRootHint)
    {
        if (!string.IsNullOrWhiteSpace(steamRootHint) && Directory.Exists(steamRootHint))
            return steamRootHint.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        var trimmed = resolvedInstallPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var commonDir = Path.GetDirectoryName(trimmed);
        var steamAppsDir = commonDir is null ? null : Path.GetDirectoryName(commonDir);
        var libraryRoot = steamAppsDir is null ? null : Path.GetDirectoryName(steamAppsDir);

        if (!string.IsNullOrEmpty(libraryRoot) && Directory.Exists(Path.Combine(libraryRoot, "userdata")))
            return libraryRoot;

        if (OperatingSystem.IsLinux())
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            foreach (var root in GetLinuxSteamRoots(home))
            {
                if (Directory.Exists(Path.Combine(root, "userdata")))
                    return FileOperations.ResolveJunctionChain(root);
            }
        }

        return null;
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
