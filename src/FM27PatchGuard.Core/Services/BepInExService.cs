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

    [GeneratedRegex(@"([A-Za-z0-9_.\-]+)\s+(?:coupée après \d+ erreurs|disabled after \d+ errors)", RegexOptions.IgnoreCase)]
    private static partial Regex SelfIsolatedWidgetRegex();

    [GeneratedRegex(@"^\s*""\*?winhttp(?:\.dll)?""\s*=\s*""([^""]*)""", RegexOptions.IgnoreCase)]
    private static partial Regex UserRegWinhttpOverrideRegex();

    [GeneratedRegex(@"(?:^|[\s;])WINEDLLOVERRIDES=(?:""([^""]*)""|'([^']*)'|(\S+))")]
    private static partial Regex WineDllOverridesEnvRegex();

    public const string ProtonLaunchOptionFixHint =
        "In Steam -> Football Manager 27 -> Properties -> General -> Launch Options, set: WINEDLLOVERRIDES=\"winhttp=n,b\" %command%";

    private sealed record ParsedLogEntry(
        LogHealth Health,
        string Summary,
        string Version,
        string? RawExcerpt = null,
        string? Detail = null,
        string? FixHint = null);

    internal static bool IsBenignLogLine(string line)
        => line.Contains("updater migration: NoUpdater", StringComparison.OrdinalIgnoreCase)
           || line.Contains("] Perf :", StringComparison.OrdinalIgnoreCase);

    internal static bool TryDescribeSelfIsolatedError(
        string line,
        out string plainSummary,
        out string detail,
        out string fixHint)
    {
        var match = SelfIsolatedWidgetRegex().Match(line);
        if (!match.Success)
        {
            plainSummary = "";
            detail = "";
            fixHint = "";
            return false;
        }

        var widget = match.Groups[1].Value.Trim();
        plainSummary = "Disabled 1 optional UI widget (plugin still active)";
        detail = $"This plugin hit repeated UI errors on an optional widget ({widget}) and automatically disabled only that widget so the rest of the plugin keeps working.";
        fixHint = "Safe to dismiss unless you notice a visual glitch. You can also inspect the plugin log or disable the plugin.";
        return true;
    }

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
                Detail = $"{Path.Combine("BepInEx", "core")} is present, but doorstop_config.ini is missing from the game root so plugins will not load.",
                FixHint = "Restore doorstop_config.ini from your BepInEx 6 IL2CPP zip."
            });
        }

        if (kind == BepInExKind.BepInEx6Il2Cpp && (OperatingSystem.IsLinux() || install.IsProton))
        {
            var appId = install.SteamAppId ?? InstallDiscoveryService.ResolveSteamAppId(root) ?? "";
            if (!CheckProtonWinhttpOverride(install.SteamRootPath, appId, install.ProtonPrefixPath))
            {
                issues.Add(new DiagnosticIssue
                {
                    Severity = IssueSeverity.Warning,
                    Code = "BEPINEX_PROTON_MISSING_OVERRIDE",
                    Title = "Proton WINEDLLOVERRIDES missing for winhttp.dll",
                    Detail = "BepInEx 6 IL2CPP is installed under Proton, but no winhttp native override was found in Steam LaunchOptions or the prefix user.reg.",
                    FixHint = ProtonLaunchOptionFixHint
                });
            }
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
                Detail = $"Found {plugins.Count} item(s) in {Path.Combine("BepInEx", "plugins")}, but BepInEx 6 (Unity.IL2CPP) core files are missing.",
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
                Detail = plugin.IssueDetail ?? plugin.LogSummary,
                FixHint = plugin.IssueFixHint ?? "Inspect the plugin log or disable the plugin until it is updated.",
                TargetPluginName = plugin.Name,
                IssueKey = $"PLUGIN_LOG_ERROR:{plugin.Name}"
            });
        }

        foreach (var plugin in plugins.Where(p => p.IsEnabled && p.LogHealth == LogHealth.Warning))
        {
            issues.Add(new DiagnosticIssue
            {
                Severity = IssueSeverity.Warning,
                Code = "PLUGIN_LOG_WARNING",
                Title = $"Warning in {plugin.Name}",
                Detail = plugin.IssueDetail ?? plugin.LogSummary,
                FixHint = plugin.IssueFixHint ?? "Safe to dismiss if the plugin works normally, or inspect the log / disable it.",
                TargetPluginName = plugin.Name,
                IssueKey = $"PLUGIN_LOG_WARNING:{plugin.Name}"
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

    public static bool CheckProtonWinhttpOverride(string? steamRoot, string appId, string? protonPrefixPath)
    {
        if (!string.IsNullOrWhiteSpace(steamRoot) && !string.IsNullOrWhiteSpace(appId))
        {
            var userdataDir = Path.Combine(steamRoot, "userdata");
            if (Directory.Exists(userdataDir))
            {
                try
                {
                    foreach (var userDir in Directory.EnumerateDirectories(userdataDir))
                    {
                        var localConfigPath = Path.Combine(userDir, "config", "localconfig.vdf");
                        if (!File.Exists(localConfigPath))
                            continue;

                        try
                        {
                            var content = File.ReadAllText(localConfigPath);
                            if (HasWinhttpLaunchOverrideInLocalConfig(content, appId))
                                return true;
                        }
                        catch { }
                    }
                }
                catch { }
            }
        }

        if (!string.IsNullOrWhiteSpace(protonPrefixPath))
        {
            var userRegPath = Path.Combine(protonPrefixPath, "user.reg");
            if (File.Exists(userRegPath))
            {
                try
                {
                    if (HasWinhttpOverrideInUserReg(File.ReadLines(userRegPath)))
                        return true;
                }
                catch { }
            }
        }

        return false;
    }

    internal static bool HasWinhttpLaunchOverrideInLocalConfig(string vdfContent, string appId)
    {
        if (string.IsNullOrWhiteSpace(vdfContent) || string.IsNullOrWhiteSpace(appId))
            return false;

        var blockStack = new Stack<string>();
        string? pendingKey = null;
        int i = 0;

        while (i < vdfContent.Length)
        {
            char c = vdfContent[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }

            if (c == '/' && i + 1 < vdfContent.Length && vdfContent[i + 1] == '/')
            {
                while (i < vdfContent.Length && vdfContent[i] != '\n')
                    i++;
                continue;
            }

            if (c == '{')
            {
                blockStack.Push(pendingKey ?? "");
                pendingKey = null;
                i++;
                continue;
            }

            if (c == '}')
            {
                if (blockStack.Count > 0)
                    blockStack.Pop();
                pendingKey = null;
                i++;
                continue;
            }

            if (c == '"')
            {
                var token = ReadVdfQuotedString(vdfContent, ref i);
                if (pendingKey is null)
                {
                    pendingKey = token;
                }
                else
                {
                    if (blockStack.Count > 0
                        && string.Equals(blockStack.Peek(), appId, StringComparison.OrdinalIgnoreCase)
                        && string.Equals(pendingKey, "LaunchOptions", StringComparison.OrdinalIgnoreCase)
                        && HasValidWinhttpLaunchOption(token))
                    {
                        return true;
                    }
                    pendingKey = null;
                }
                continue;
            }

            i++;
        }

        return false;
    }

    internal static bool HasValidWinhttpLaunchOption(string launchOptions)
    {
        if (string.IsNullOrWhiteSpace(launchOptions))
            return false;

        foreach (Match match in WineDllOverridesEnvRegex().Matches(launchOptions))
        {
            var rawValue = match.Groups[1].Success
                ? match.Groups[1].Value
                : match.Groups[2].Success
                    ? match.Groups[2].Value
                    : match.Groups[3].Value;

            foreach (var entry in rawValue.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var eqIdx = entry.IndexOf('=');
                if (eqIdx <= 0)
                    continue;

                var dllList = entry[..eqIdx];
                var mode = entry[(eqIdx + 1)..].Trim();
                bool targetsWinhttp = dllList
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Any(d => d.Equals("winhttp", StringComparison.OrdinalIgnoreCase)
                              || d.Equals("winhttp.dll", StringComparison.OrdinalIgnoreCase));

                if (targetsWinhttp && IsNativeWinhttpMode(mode))
                    return true;
            }
        }

        return false;
    }

    internal static bool HasWinhttpOverrideInUserReg(IEnumerable<string> lines)
    {
        bool inDllOverridesSection = false;
        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            if (line.StartsWith('['))
            {
                var closeBracket = line.IndexOf(']');
                if (closeBracket > 1)
                {
                    var section = line[1..closeBracket].Replace(@"\\", @"\").Trim();
                    inDllOverridesSection = section.Equals(@"Software\Wine\DllOverrides", StringComparison.OrdinalIgnoreCase)
                                            || section.Equals(@"Software\Wine\AppDefaults\fm.exe\DllOverrides", StringComparison.OrdinalIgnoreCase);
                }
                else
                {
                    inDllOverridesSection = false;
                }
                continue;
            }

            if (!inDllOverridesSection)
                continue;

            var match = UserRegWinhttpOverrideRegex().Match(line);
            if (match.Success && IsNativeWinhttpMode(match.Groups[1].Value))
                return true;
        }

        return false;
    }

    private static bool IsNativeWinhttpMode(string mode)
    {
        var parts = mode.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
            return false;

        bool firstIsNative = parts[0].Equals("n", StringComparison.OrdinalIgnoreCase)
                             || parts[0].Equals("native", StringComparison.OrdinalIgnoreCase);
        if (!firstIsNative)
            return false;

        return parts.Length == 1
               || (parts.Length == 2
                   && (parts[1].Equals("b", StringComparison.OrdinalIgnoreCase)
                       || parts[1].Equals("builtin", StringComparison.OrdinalIgnoreCase)));
    }

    private static string ReadVdfQuotedString(string text, ref int index)
    {
        // Advance past opening quote.
        index++;
        var sb = new System.Text.StringBuilder();
        while (index < text.Length)
        {
            char ch = text[index++];
            if (ch == '\\' && index < text.Length)
            {
                char escaped = text[index++];
                sb.Append(escaped switch
                {
                    'n' => '\n',
                    't' => '\t',
                    '"' => '"',
                    '\\' => '\\',
                    _ => escaped
                });
            }
            else if (ch == '"')
            {
                break;
            }
            else
            {
                sb.Append(ch);
            }
        }
        return sb.ToString();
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

    public void RemoveConflictingVersionDll(GameInstallation install)
    {
        _processGuard.EnsureGameNotRunning();

        var root = install.ResolvedPath;
        var winhttp = Path.Combine(root, "winhttp.dll");
        var version = Path.Combine(root, "version.dll");
        if (!File.Exists(winhttp))
            throw new InvalidOperationException("Cannot remove version.dll because winhttp.dll is missing.");
        if (File.Exists(version))
            File.Delete(version);
    }

    public string ReadPluginLinesFromLogOutput(string logOutputPath, string pluginName, int maxLines = 160)
    {
        if (!File.Exists(logOutputPath))
            return "(BepInEx LogOutput.log not found)";

        var stem = Path.GetFileNameWithoutExtension(pluginName);
        var normalizedStem = NormalizeKey(stem);
        var matchedDisplayNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var hits = new List<string>();

        try
        {
            using var fs = new FileStream(logOutputPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(fs);
            int contextRemaining = 0;

            while (reader.ReadLine() is { } line)
            {
                var loadMatch = LoadingLineRegex().Match(line);
                if (loadMatch.Success)
                {
                    var loadedName = loadMatch.Groups[1].Value.Trim();
                    var normLoaded = NormalizeKey(loadedName);
                    if (normLoaded.Contains(normalizedStem, StringComparison.Ordinal)
                        || normalizedStem.Contains(normLoaded, StringComparison.Ordinal))
                    {
                        matchedDisplayNames.Add(loadedName);
                    }
                }

                bool isMatch = line.Contains(stem, StringComparison.OrdinalIgnoreCase)
                               || matchedDisplayNames.Any(n => line.Contains(n, StringComparison.OrdinalIgnoreCase));

                if (isMatch)
                {
                    hits.Add(line);
                    if (line.Contains("[Error", StringComparison.OrdinalIgnoreCase)
                        || line.Contains("[Warning", StringComparison.OrdinalIgnoreCase)
                        || line.Contains("[Fatal", StringComparison.OrdinalIgnoreCase))
                    {
                        contextRemaining = 3;
                    }
                    else
                    {
                        contextRemaining = 0;
                    }
                }
                else if (contextRemaining > 0)
                {
                    hits.Add(line);
                    contextRemaining--;
                }
            }
        }
        catch (Exception ex)
        {
            return $"(unable to read LogOutput.log: {ex.Message})";
        }

        if (hits.Count == 0)
            return $"(no entries matching '{pluginName}' found in LogOutput.log)";

        return string.Join(Environment.NewLine, hits.TakeLast(maxLines));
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
        Dictionary<string, ParsedLogEntry> logInfo)
    {
        if (!Directory.Exists(dir))
            yield break;

        foreach (var sub in Directory.EnumerateDirectories(dir))
        {
            var name = Path.GetFileName(sub);
            var resolved = ResolvePluginHealth(name, sub, isEnabled, logInfo);
            var version = resolved.Version;
            if (string.IsNullOrWhiteSpace(version))
                version = DetectFolderPluginVersion(sub, name, resolved.PluginLog);

            yield return new PluginInfo
            {
                Name = name,
                FullPath = sub,
                IsEnabled = isEnabled,
                IsSingleDll = false,
                LogHealth = resolved.Health,
                LogSummary = resolved.Summary,
                Version = version,
                PluginLogPath = resolved.PluginLog,
                HasLogOutputMatch = resolved.HasLogOutputMatch,
                RawLogExcerpt = resolved.RawExcerpt,
                IssueDetail = resolved.Detail,
                IssueFixHint = resolved.FixHint
            };
        }

        foreach (var dll in Directory.EnumerateFiles(dir, "*.dll"))
        {
            var fileName = Path.GetFileName(dll);
            var stem = Path.GetFileNameWithoutExtension(dll);
            var resolved = ResolvePluginHealth(stem, dir, isEnabled, logInfo);
            var version = resolved.Version;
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
                LogHealth = resolved.Health,
                LogSummary = resolved.Summary,
                Version = version,
                PluginLogPath = resolved.PluginLog,
                HasLogOutputMatch = resolved.HasLogOutputMatch,
                RawLogExcerpt = resolved.RawExcerpt,
                IssueDetail = resolved.Detail,
                IssueFixHint = resolved.FixHint
            };
        }
    }

    private static (LogHealth Health, string Summary, string Version, string? PluginLog, bool HasLogOutputMatch, string? RawExcerpt, string? Detail, string? FixHint) ResolvePluginHealth(
        string pluginName,
        string dirToSearch,
        bool isEnabled,
        Dictionary<string, ParsedLogEntry> logInfo)
    {
        if (!isEnabled)
            return (LogHealth.Unknown, "Disabled", "", null, false, null, null, null);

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
        bool hasLogOutputMatch = false;
        string? rawExcerpt = null;
        string? detail = null;
        string? fixHint = null;

        var normalized = NormalizeKey(pluginName);
        foreach (var kvp in logInfo)
        {
            if (NormalizeKey(kvp.Key).Contains(normalized, StringComparison.Ordinal)
                || normalized.Contains(NormalizeKey(kvp.Key), StringComparison.Ordinal))
            {
                health = kvp.Value.Health;
                summary = kvp.Value.Summary;
                version = kvp.Value.Version;
                rawExcerpt = kvp.Value.RawExcerpt;
                detail = kvp.Value.Detail;
                fixHint = kvp.Value.FixHint;
                hasLogOutputMatch = true;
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
                detail = null;
                fixHint = null;
            }
        }

        return (health, summary, version, sidecarLog, hasLogOutputMatch, rawExcerpt, detail, fixHint);
    }

    private static Dictionary<string, ParsedLogEntry> ParseLogOutput(string logPath)
    {
        var map = new Dictionary<string, ParsedLogEntry>(StringComparer.OrdinalIgnoreCase);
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
                        map[name] = new ParsedLogEntry(LogHealth.Healthy, $"Loaded {ver}", ver);
                    continue;
                }

                if (IsBenignLogLine(line))
                    continue;

                if (line.Contains("[Fatal", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (var key in map.Keys.ToArray())
                    {
                        if (line.Contains(key, StringComparison.OrdinalIgnoreCase))
                            map[key] = new ParsedLogEntry(LogHealth.Error, Truncate(line, 120), map[key].Version, line);
                    }
                }
                else if (line.Contains("[Error", StringComparison.OrdinalIgnoreCase))
                {
                    bool isSelfIsolated = TryDescribeSelfIsolatedError(line, out var plainSummary, out var detail, out var fixHint);
                    foreach (var key in map.Keys.ToArray())
                    {
                        if (!line.Contains(key, StringComparison.OrdinalIgnoreCase))
                            continue;

                        if (isSelfIsolated)
                        {
                            if (map[key].Health < LogHealth.Error)
                                map[key] = new ParsedLogEntry(LogHealth.Warning, plainSummary, map[key].Version, line, detail, fixHint);
                        }
                        else
                        {
                            map[key] = new ParsedLogEntry(LogHealth.Error, Truncate(line, 120), map[key].Version, line);
                        }
                    }
                }
                else if (line.Contains("[Warning", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (var key in map.Keys.ToArray())
                    {
                        if (line.Contains(key, StringComparison.OrdinalIgnoreCase) && map[key].Health < LogHealth.Warning)
                            map[key] = new ParsedLogEntry(LogHealth.Warning, Truncate(line, 120), map[key].Version, line);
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
