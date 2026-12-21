using System.Diagnostics;
using System.Text.RegularExpressions;
using FM27PatchGuard.Core.Models;

namespace FM27PatchGuard.Core.Services;

public sealed partial class BepInExService
{
    private readonly ProcessGuardService _processGuard;

    [GeneratedRegex(@"Loading \[(.+?)\s+([0-9][^\]]*)\]")]
    private static partial Regex LoadingLineRegex();

    [GeneratedRegex(@"BepInEx\s+(6\.0\.0-be\.\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex LoaderVersionRegex();

    [GeneratedRegex(@"\bv(\d+\.\d+(?:\.\d+)?)\b", RegexOptions.IgnoreCase)]
    private static partial Regex SemanticVersionRegex();

    public BepInExService(ProcessGuardService processGuard)
    {
        _processGuard = processGuard;
    }

    public BepInExStatus Inspect(GameInstallation install)
    {
        var root = install.ResolvedPath;
        var bepDir = Path.Combine(root, "BepInEx");
        var hasWinhttp = File.Exists(Path.Combine(root, "winhttp.dll"));
        var hasVersion = File.Exists(Path.Combine(root, "version.dll"));
        var hasDoorstop = File.Exists(Path.Combine(root, "doorstop_config.ini"));
        var logOutputPath = Path.Combine(bepDir, "LogOutput.log");
        var hasLogOutput = File.Exists(logOutputPath);

        var kind = DetectKind(bepDir);
        var issues = new List<DiagnosticIssue>();

        if (kind == BepInExKind.BepInEx5OrMono)
        {
            issues.Add(new DiagnosticIssue
            {
                Severity = IssueSeverity.Error,
                Code = "BEPINEX_WRONG_EDITION",
                Title = "Incompatible BepInEx edition detected",
                Detail = "FM27 runs on Unity 6 IL2CPP and requires BepInEx 6 (Unity.IL2CPP win-x64/osx-arm64), not BepInEx 5 or Mono.",
                FixHint = "Replace BepInEx with a BepInEx 6 Bleeding Edge IL2CPP build."
            });
        }

        if (hasWinhttp && hasVersion)
        {
            issues.Add(new DiagnosticIssue
            {
                Severity = IssueSeverity.Error,
                Code = "BEPINEX_DUPLICATE_HOOK",
                Title = "Duplicate injector DLLs (winhttp.dll + version.dll)",
                Detail = "Both winhttp.dll and version.dll exist in the game root, which causes double loading or startup crashes.",
                FixHint = "Keep only winhttp.dll and remove version.dll."
            });
        }

        if (kind == BepInExKind.BepInEx6Il2Cpp && !hasDoorstop)
        {
            issues.Add(new DiagnosticIssue
            {
                Severity = IssueSeverity.Warning,
                Code = "BEPINEX_MISSING_DOORSTOP_CFG",
                Title = "Missing doorstop_config.ini",
                Detail = "BepInEx\u005ccore is present, but doorstop_config.ini is missing from the game root so plugins will not load.",
                FixHint = "Restore doorstop_config.ini from your BepInEx 6 IL2CPP zip."
            });
        }

        var loadedLogInfo = ParseLogOutput(logOutputPath);
        var plugins = new List<PluginInfo>();
        plugins.AddRange(ScanPluginDir(Path.Combine(bepDir, "plugins"), isEnabled: true, loadedLogInfo));
        plugins.AddRange(ScanPluginDir(Path.Combine(bepDir, "plugins_disabled"), isEnabled: false, loadedLogInfo));

        if (kind == BepInExKind.NotInstalled && plugins.Count > 0)
        {
            issues.Add(new DiagnosticIssue
            {
                Severity = IssueSeverity.Warning,
                Code = "BEPINEX_ORPHAN_PLUGINS",
                Title = "Plugins found without BepInEx loader installed",
                Detail = $"Found {plugins.Count} item(s) in BepInEx\\plugins, but BepInEx 6 (Unity.IL2CPP) core files are missing.",
                FixHint = "Install BepInEx 6 (Unity.IL2CPP win-x64/osx-arm64) into the game root so plugins can load."
            });
        }

        var enabledNames = plugins.Where(p => p.IsEnabled).Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool hasRealFootball = plugins.Any(p => p.IsEnabled && ContainsFile(p.FullPath, "realfootball_native.dll"));
        if (enabledNames.Contains("FM27EngineTuner") && hasRealFootball)
        {
            issues.Add(new DiagnosticIssue
            {
                Severity = IssueSeverity.Error,
                Code = "PLUGIN_CONFLICT_ENGINE",
                Title = "Conflicting match-engine hooks",
                Detail = "FM27EngineTuner and realfootball_native.dll are both enabled and hook the same match-engine routines.",
                FixHint = "Disable one of the two plugins before launching FM27."
            });
        }

        foreach (var plugin in plugins.Where(p => p.IsEnabled && p.LogHealth == LogHealth.Error))
        {
            issues.Add(new DiagnosticIssue
            {
                Severity = IssueSeverity.Error,
                Code = "PLUGIN_LOG_ERROR",
                Title = $"Plugin error in {plugin.Name}",
                Detail = plugin.LogSummary,
                FixHint = "Check the plugin log in the BepInEx Plugins tab or disable the plugin temporarily."
            });
        }

        return new BepInExStatus
        {
            Kind = kind,
            HasWinhttpDll = hasWinhttp,
            HasVersionDll = hasVersion,
            HasDoorstopConfig = hasDoorstop,
            LogOutputPath = logOutputPath,
            HasLogOutput = hasLogOutput,
            DetectedLoaderVersion = DetectLoaderVersion(bepDir, logOutputPath),
            Plugins = plugins.OrderByDescending(p => p.IsEnabled).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToArray(),
            Issues = issues
        };
    }

    public PluginInfo SetPluginEnabled(GameInstallation install, PluginInfo plugin, bool enabled)
    {
        _processGuard.EnsureGameNotRunning();

        if (plugin.IsEnabled == enabled)
            return plugin;

        var bepDir = Path.Combine(install.ResolvedPath, "BepInEx");
        var targetRoot = Path.Combine(bepDir, enabled ? "plugins" : "plugins_disabled");
        Directory.CreateDirectory(targetRoot);

        var targetName = Path.GetFileName(plugin.FullPath);
        var destination = Path.Combine(targetRoot, targetName);
        if (Directory.Exists(destination) || File.Exists(destination))
            throw new IOException($"Destination already exists: {destination}");

        FileOperations.MoveDirectoryOrFile(plugin.FullPath, destination);

        return plugin with
        {
            FullPath = destination,
            IsEnabled = enabled
        };
    }

    public string ReadLogTail(string logPath, int maxLines = 120)
    {
        if (!File.Exists(logPath))
            return "(log file not found)";

        try
        {
            var lines = FileOperations.ReadTailLines(logPath, maxLines);
            return lines.Length > 0 ? string.Join(Environment.NewLine, lines) : "(empty log)";
        }
        catch (Exception ex)
        {
            return $"(unable to read log: {ex.Message})";
        }
    }

    private static BepInExKind DetectKind(string bepDir)
    {
        var core = Path.Combine(bepDir, "core");
        if (!Directory.Exists(core))
            return BepInExKind.NotInstalled;

        if (File.Exists(Path.Combine(core, "BepInEx.Unity.IL2CPP.dll")))
            return BepInExKind.BepInEx6Il2Cpp;

        if (File.Exists(Path.Combine(core, "BepInEx.dll"))
            || File.Exists(Path.Combine(core, "BepInEx.Unity.Mono.dll")))
            return BepInExKind.BepInEx5OrMono;

        return BepInExKind.NotInstalled;
    }

    private static IEnumerable<PluginInfo> ScanPluginDir(
        string dir,
        bool isEnabled,
        Dictionary<string, (LogHealth Health, string Summary, string Version)> logInfo)
    {
        if (!Directory.Exists(dir))
            yield break;

        foreach (var sub in Directory.EnumerateDirectories(dir))
        {
            var name = Path.GetFileName(sub);
            var (health, summary, version, pluginLog) = ResolvePluginHealth(name, sub, isEnabled, logInfo);
            if (string.IsNullOrWhiteSpace(version))
                version = DetectFolderPluginVersion(sub, name, pluginLog);

            yield return new PluginInfo
            {
                Name = name,
                FullPath = sub,
                IsEnabled = isEnabled,
                IsSingleDll = false,
                LogHealth = health,
                LogSummary = summary,
                Version = version,
                PluginLogPath = pluginLog
            };
        }

        foreach (var dll in Directory.EnumerateFiles(dir, "*.dll"))
        {
            var fileName = Path.GetFileName(dll);
            var stem = Path.GetFileNameWithoutExtension(dll);
            var (health, summary, version, pluginLog) = ResolvePluginHealth(stem, dir, isEnabled, logInfo);
            if (string.IsNullOrEmpty(version))
            {
                try { version = FileVersionInfo.GetVersionInfo(dll).FileVersion ?? ""; } catch { }
            }
            yield return new PluginInfo
            {
                Name = fileName,
                FullPath = dll,
                IsEnabled = isEnabled,
                IsSingleDll = true,
                LogHealth = health,
                LogSummary = summary,
                Version = version,
                PluginLogPath = pluginLog
            };
        }
    }

    private static (LogHealth Health, string Summary, string Version, string? PluginLog) ResolvePluginHealth(
        string pluginName,
        string dirToSearch,
        bool isEnabled,
        Dictionary<string, (LogHealth Health, string Summary, string Version)> logInfo)
    {
        if (!isEnabled)
            return (LogHealth.Unknown, "Disabled", "", null);

        string? sidecarLog = null;
        if (Directory.Exists(dirToSearch))
        {
            sidecarLog = Directory.EnumerateFiles(dirToSearch, "*.log")
                .FirstOrDefault(f => Path.GetFileNameWithoutExtension(f).Contains(pluginName, StringComparison.OrdinalIgnoreCase))
                ?? (Directory.Exists(dirToSearch) && !dirToSearch.EndsWith("plugins", StringComparison.OrdinalIgnoreCase)
                    ? Directory.EnumerateFiles(dirToSearch, "*.log").FirstOrDefault()
                    : null);
        }

        var health = LogHealth.Unknown;
        var summary = "No log output yet";
        var version = "";

        var normalized = NormalizeKey(pluginName);
        foreach (var kvp in logInfo)
        {
            if (NormalizeKey(kvp.Key).Contains(normalized, StringComparison.Ordinal)
                || normalized.Contains(NormalizeKey(kvp.Key), StringComparison.Ordinal))
            {
                health = kvp.Value.Health;
                summary = kvp.Value.Summary;
                version = kvp.Value.Version;
                break;
            }
        }

        if (sidecarLog is not null)
        {
            var (sHealth, sSummary) = InspectSidecarLog(sidecarLog);
            if (sHealth == LogHealth.Error || (health == LogHealth.Unknown && sHealth != LogHealth.Unknown) || sHealth > health)
            {
                health = sHealth;
                summary = sSummary;
            }
        }

        return (health, summary, version, sidecarLog);
    }

    private static Dictionary<string, (LogHealth Health, string Summary, string Version)> ParseLogOutput(string logPath)
    {
        var map = new Dictionary<string, (LogHealth Health, string Summary, string Version)>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(logPath))
            return map;

        try
        {
            using var fs = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(fs);
            while (reader.ReadLine() is { } line)
            {
                var loadMatch = LoadingLineRegex().Match(line);
                if (loadMatch.Success)
                {
                    var name = loadMatch.Groups[1].Value.Trim();
                    var ver = loadMatch.Groups[2].Value.Trim();
                    if (!map.ContainsKey(name))
                        map[name] = (LogHealth.Healthy, $"Loaded {ver}", ver);
                    continue;
                }

                if (line.Contains("[Error", StringComparison.OrdinalIgnoreCase) || line.Contains("[Fatal", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (var key in map.Keys.ToArray())
                    {
                        if (line.Contains(key, StringComparison.OrdinalIgnoreCase))
                            map[key] = (LogHealth.Error, Truncate(line, 120), map[key].Version);
                    }
                }
                else if (line.Contains("[Warning", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (var key in map.Keys.ToArray())
                    {
                        if (line.Contains(key, StringComparison.OrdinalIgnoreCase) && map[key].Health < LogHealth.Warning)
                            map[key] = (LogHealth.Warning, Truncate(line, 120), map[key].Version);
                    }
                }
            }
        }
        catch { }

        return map;
    }

    private static (LogHealth Health, string Summary) InspectSidecarLog(string path)
    {
        try
        {
            var lines = File.ReadLines(path).TakeLast(80).ToArray();
            var errorLine = lines.LastOrDefault(l => l.Contains("[ERROR]", StringComparison.OrdinalIgnoreCase)
                                                     || l.Contains("layout mismatch", StringComparison.OrdinalIgnoreCase)
                                                     || l.Contains("Hook inactive", StringComparison.OrdinalIgnoreCase));
            if (errorLine is not null)
                return (LogHealth.Error, Truncate(errorLine, 120));

            var warnLine = lines.LastOrDefault(l => l.Contains("[WARN]", StringComparison.OrdinalIgnoreCase));
            if (warnLine is not null)
                return (LogHealth.Warning, Truncate(warnLine, 120));

            var infoLine = lines.LastOrDefault(l => l.Contains("Installed", StringComparison.OrdinalIgnoreCase)
                                                    || l.Contains("Hook installed", StringComparison.OrdinalIgnoreCase));
            if (infoLine is not null)
                return (LogHealth.Healthy, Truncate(infoLine, 120));

            return lines.Length > 0 ? (LogHealth.Healthy, "Active (no errors)") : (LogHealth.Unknown, "Empty log");
        }
        catch
        {
            return (LogHealth.Unknown, "Could not read log");
        }
    }

    private static bool ContainsFile(string pluginPath, string fileName)
    {
        if (File.Exists(pluginPath))
            return Path.GetFileName(pluginPath).Equals(fileName, StringComparison.OrdinalIgnoreCase);

        if (!Directory.Exists(pluginPath))
            return false;

        return File.Exists(Path.Combine(pluginPath, fileName));
    }

    private static string NormalizeKey(string name)
        => new string(name.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

    private static string Truncate(string s, int max)
        => s.Length <= max ? s : s[..max] + "...";

    private static string DetectLoaderVersion(string bepDir, string logOutputPath)
    {
        if (File.Exists(logOutputPath))
        {
            try
            {
                using var fs = new FileStream(logOutputPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(fs);
                for (int i = 0; i < 5; i++)
                {
                    var line = reader.ReadLine();
                    if (line is null) break;
                    var m = LoaderVersionRegex().Match(line);
                    if (m.Success)
                        return m.Groups[1].Value;
                }
            }
            catch { }
        }

        foreach (var dllName in new[] { "BepInEx.Core.dll", "BepInEx.Unity.IL2CPP.dll" })
        {
            var dll = Path.Combine(bepDir, "core", dllName);
            if (!File.Exists(dll)) continue;
            try
            {
                var info = FileVersionInfo.GetVersionInfo(dll);
                var prod = info.ProductVersion ?? info.FileVersion ?? "";
                var m = LoaderVersionRegex().Match(prod);
                if (m.Success)
                    return m.Groups[1].Value;
                if (!string.IsNullOrWhiteSpace(info.FileVersion) && info.FileVersion != "0.0.0.0")
                    return info.FileVersion;
            }
            catch { }
        }

        return "";
    }

    private static string DetectFolderPluginVersion(string folderPath, string pluginName, string? sidecarLogPath)
    {
        try
        {
            var dlls = Directory.EnumerateFiles(folderPath, "*.dll")
                .Where(f => !Path.GetFileName(f).Contains("hook", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(f => Path.GetFileNameWithoutExtension(f).Equals(pluginName, StringComparison.OrdinalIgnoreCase))
                .ToArray();

            foreach (var dll in dlls)
            {
                var info = FileVersionInfo.GetVersionInfo(dll);
                var raw = !string.IsNullOrWhiteSpace(info.ProductVersion) ? info.ProductVersion : info.FileVersion;
                if (!string.IsNullOrWhiteSpace(raw) && raw != "1.0.0.0" && raw != "0.0.0.0")
                {
                    var plusIdx = raw.IndexOf('+');
                    return plusIdx > 0 ? raw[..plusIdx] : raw;
                }
            }

            foreach (var cfg in Directory.EnumerateFiles(folderPath, "*.cfg"))
            {
                foreach (var line in File.ReadLines(cfg).Take(5))
                {
                    var m = SemanticVersionRegex().Match(line);
                    if (m.Success)
                        return m.Groups[1].Value;
                }
            }

            if (!string.IsNullOrEmpty(sidecarLogPath) && File.Exists(sidecarLogPath))
            {
                var tailLines = FileOperations.ReadTailLines(sidecarLogPath, 40);
                for (int i = tailLines.Length - 1; i >= 0; i--)
                {
                    var m = SemanticVersionRegex().Match(tailLines[i]);
                    if (m.Success)
                        return m.Groups[1].Value;
                }
            }
        }
        catch { }

        return "";
    }
}
