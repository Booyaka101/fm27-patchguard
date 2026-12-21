using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using FM27PatchGuard.Core.Models;

namespace FM27PatchGuard.Core.Services;

public sealed partial class GameLauncherService
{
    private const string DefaultGamePassFamilyName = "SportsInteractive.FootballManager27_5w3tn6tb6stnm";

    private readonly Action<ProcessStartInfo> _processStarter;

    [GeneratedRegex(@"^([^_]+)_[^_]+_[^_]+__([a-z0-9]+)$", RegexOptions.IgnoreCase)]
    private static partial Regex PackageFullNameRegex();

    [GeneratedRegex(@"<Identity[^>]+Name=""([^""]+)""", RegexOptions.IgnoreCase)]
    private static partial Regex IdentityNameRegex();

    [GeneratedRegex(@"<Executable[^>]+Id=""([^""]+)""", RegexOptions.IgnoreCase)]
    private static partial Regex ExecutableIdRegex();

    [GeneratedRegex(@"""appid""\s+""(\d+)""", RegexOptions.IgnoreCase)]
    private static partial Regex SteamAppIdRegex();

    [GeneratedRegex(@"""installdir""\s+""([^""]+)""", RegexOptions.IgnoreCase)]
    private static partial Regex SteamInstallDirRegex();

    public GameLauncherService(Action<ProcessStartInfo>? processStarter = null)
    {
        _processStarter = processStarter ?? (psi => Process.Start(psi));
    }

    public LaunchTarget ResolveLaunchTarget(GameInstallation install)
    {
        if (OperatingSystem.IsWindows())
        {
            if (install.Storefront == Storefront.XboxGamePass)
                return ResolveGamePassTarget(install);

            if (install.Storefront == Storefront.Steam)
            {
                var appId = FindSteamAppId(install);
                if (!string.IsNullOrEmpty(appId))
                {
                    return new LaunchTarget
                    {
                        Storefront = Storefront.Steam,
                        FileName = $"steam://rungameid/{appId}",
                        UseShellExecute = true,
                        Description = $"Steam App {appId}"
                    };
                }
            }

            if (install.Storefront == Storefront.EpicGames)
            {
                var epicAppName = FindEpicAppName(install);
                if (!string.IsNullOrEmpty(epicAppName))
                {
                    return new LaunchTarget
                    {
                        Storefront = Storefront.EpicGames,
                        FileName = $"com.epicgames.launcher://apps/{epicAppName}?action=launch&silent=true",
                        UseShellExecute = true,
                        Description = $"Epic App {epicAppName}"
                    };
                }
            }

            var exePath = Path.Combine(install.ResolvedPath, "fm.exe");
            return new LaunchTarget
            {
                Storefront = install.Storefront,
                FileName = exePath,
                UseShellExecute = true,
                Description = "Direct executable (fm.exe)"
            };
        }

        var appIdx = install.ResolvedPath.IndexOf(".app", StringComparison.OrdinalIgnoreCase);
        var appBundle = appIdx > 0 ? install.ResolvedPath[..(appIdx + 4)] : install.ResolvedPath;
        return new LaunchTarget
        {
            Storefront = install.Storefront,
            FileName = "open",
            Arguments = $"\"{appBundle}\"",
            UseShellExecute = false,
            Description = $"macOS app bundle ({Path.GetFileName(appBundle)})"
        };
    }

    public LaunchTarget Launch(GameInstallation install)
    {
        var target = ResolveLaunchTarget(install);
        var psi = new ProcessStartInfo
        {
            FileName = target.FileName,
            Arguments = target.Arguments,
            UseShellExecute = target.UseShellExecute
        };
        _processStarter(psi);
        return target;
    }

    private static LaunchTarget ResolveGamePassTarget(GameInstallation install)
    {
        var familyName = TryExtractFamilyNameFromPath(install.DisplayPath)
                         ?? TryExtractFamilyNameFromPath(install.ResolvedPath)
                         ?? DefaultGamePassFamilyName;
        var exeId = "App";

        var configPath = Path.Combine(install.ResolvedPath, "MicrosoftGame.config");
        if (File.Exists(configPath))
        {
            try
            {
                var xml = File.ReadAllText(configPath);
                var exeMatch = ExecutableIdRegex().Match(xml);
                if (exeMatch.Success)
                    exeId = exeMatch.Groups[1].Value;

                var idMatch = IdentityNameRegex().Match(xml);
                if (idMatch.Success && familyName.Equals(DefaultGamePassFamilyName, StringComparison.OrdinalIgnoreCase))
                {
                    var pkgName = idMatch.Groups[1].Value;
                    if (!familyName.StartsWith(pkgName + "_", StringComparison.OrdinalIgnoreCase))
                        familyName = $"{pkgName}_5w3tn6tb6stnm";
                }
            }
            catch { }
        }

        var aumid = $"{familyName}!{exeId}";
        return new LaunchTarget
        {
            Storefront = Storefront.XboxGamePass,
            FileName = "explorer.exe",
            Arguments = $"shell:AppsFolder\\{aumid}",
            UseShellExecute = true,
            Description = $"Xbox Game Pass ({aumid})"
        };
    }

    private static string? TryExtractFamilyNameFromPath(string path)
    {
        var segments = path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        foreach (var seg in segments)
        {
            var m = PackageFullNameRegex().Match(seg);
            if (m.Success)
                return $"{m.Groups[1].Value}_{m.Groups[2].Value}";
        }
        return null;
    }

    private static string? FindSteamAppId(GameInstallation install)
    {
        try
        {
            var commonDir = Path.GetDirectoryName(install.ResolvedPath);
            var steamAppsDir = commonDir is null ? null : Path.GetDirectoryName(commonDir);
            if (steamAppsDir is null || !Directory.Exists(steamAppsDir))
                return null;

            var installFolderName = Path.GetFileName(install.ResolvedPath);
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

    private static string? FindEpicAppName(GameInstallation install)
    {
        try
        {
            var manifestDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "Epic", "EpicGamesLauncher", "Data", "Manifests");
            if (!Directory.Exists(manifestDir))
                return null;

            var normalizedTarget = install.ResolvedPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            foreach (var item in Directory.EnumerateFiles(manifestDir, "*.item"))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(item));
                var root = doc.RootElement;
                if (!root.TryGetProperty("InstallLocation", out var locProp))
                    continue;
                var loc = (locProp.GetString() ?? "").TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (!string.Equals(loc, normalizedTarget, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (root.TryGetProperty("AppName", out var appProp))
                    return appProp.GetString();
            }
        }
        catch { }
        return null;
    }
}
