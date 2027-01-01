using FM27PatchGuard.Core.Models;

namespace FM27PatchGuard.Core.Services;

public sealed class CrashDoctorService
{
    private const int TailLineLimit = 400;

    private static readonly string[] CrashMarkers =
    [
        "Crash!!!",
        "Fatal error",
        "[Fatal",
        "Access violation",
        "EXCEPTION_ACCESS_VIOLATION",
        "SIGSEGV",
        "layout mismatch",
        "Hook inactive",
        "0xc0000005",
        "OutOfMemoryException",
        "NullReferenceException"
    ];

    private static readonly string[] ErrorMarkers =
    [
        "[Error",
        "[ERROR]",
        "Exception:",
        "TypeLoadException",
        "MissingMethodException",
        "HarmonyException"
    ];

    public static string GetDefaultPlayerLogPath()
    {
        if (OperatingSystem.IsMacOS())
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(home, "Library", "Logs", "Sports Interactive", "Football Manager 27", "Player.log");
        }

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var localLow = Path.GetFullPath(Path.Combine(localAppData, "..", "LocalLow"));
        return Path.Combine(localLow, "Sports Interactive", "Football Manager 27", "Player.log");
    }

    public static string GetPlayerLogPath(GameInstallation? install)
    {
        if (!string.IsNullOrEmpty(install?.ProtonPrefixPath))
        {
            return Path.Combine(
                install.ProtonPrefixPath,
                "drive_c", "users", "steamuser", "AppData", "LocalLow",
                "Sports Interactive", "Football Manager 27", "Player.log");
        }

        return GetDefaultPlayerLogPath();
    }

    public CrashTriageReport Analyze(
        GameInstallation install,
        BepInExStatus bepStatus,
        string? playerLogPathOverride = null,
        string? crashDumpsDirOverride = null)
    {
        var analyzed = new List<string>();
        var suspects = new Dictionary<string, CrashSuspect>(StringComparer.OrdinalIgnoreCase);
        var generalFindings = new List<string>();

        if (bepStatus.Kind == BepInExKind.BepInEx5OrMono)
            generalFindings.Add("Incompatible BepInEx 5 / Mono edition is installed. FM27 requires BepInEx 6 (Unity IL2CPP).");

        if (bepStatus.HasWinhttpDll && bepStatus.HasVersionDll)
            generalFindings.Add("Both winhttp.dll and version.dll are present in the game root. Remove version.dll to stop double injection.");

        var dumpDir = crashDumpsDirOverride ?? Path.Combine(install.UserDataPath, "crash dumps");
        string? latestDumpPath = null;
        DateTimeOffset? latestDumpUtc = null;
        if (Directory.Exists(dumpDir))
        {
            try
            {
                var newest = new DirectoryInfo(dumpDir)
                    .EnumerateFiles("*.dmp")
                    .OrderByDescending(f => f.LastWriteTimeUtc)
                    .FirstOrDefault();
                if (newest is not null)
                {
                    latestDumpPath = newest.FullName;
                    latestDumpUtc = new DateTimeOffset(newest.LastWriteTimeUtc, TimeSpan.Zero);
                    analyzed.Add($"crash dumps ({newest.Name})");
                }
            }
            catch { }
        }

        var playerLog = playerLogPathOverride ?? GetPlayerLogPath(install);
        bool hasPlayerCrash = false;
        if (File.Exists(playerLog))
        {
            analyzed.Add("Unity Player.log");
            var lines = ReadTailSafe(playerLog);
            foreach (var line in lines)
            {
                if (ContainsAny(line, CrashMarkers))
                    hasPlayerCrash = true;

                if (line.Contains("d3d11", StringComparison.OrdinalIgnoreCase) && line.Contains("error", StringComparison.OrdinalIgnoreCase))
                    AddUnique(generalFindings, "Graphics driver / Direct3D 11 error appeared in Player.log. Try updating GPU drivers or switching display mode.");

                MatchLineToPlugins(line, bepStatus.Plugins, suspects, "Player.log", isNativeCrash: hasPlayerCrash);
            }
        }

        bool hasBepCrash = false;
        if (File.Exists(bepStatus.LogOutputPath))
        {
            analyzed.Add("BepInEx LogOutput.log");
            var lines = ReadTailSafe(bepStatus.LogOutputPath);
            string? lastLoadedPlugin = null;

            foreach (var line in lines)
            {
                var loadMatch = bepStatus.Plugins.FirstOrDefault(p =>
                    line.Contains($"Loading [{p.Name}", StringComparison.OrdinalIgnoreCase));
                if (loadMatch is not null)
                    lastLoadedPlugin = loadMatch.Name;

                if (ContainsAny(line, CrashMarkers))
                    hasBepCrash = true;

                bool matched = MatchLineToPlugins(line, bepStatus.Plugins, suspects, "LogOutput.log", isNativeCrash: ContainsAny(line, CrashMarkers));
                if (!matched && ContainsAny(line, CrashMarkers) && lastLoadedPlugin is not null)
                {
                    var p = bepStatus.Plugins.FirstOrDefault(x => x.Name.Equals(lastLoadedPlugin, StringComparison.OrdinalIgnoreCase));
                    if (p is not null)
                    {
                        UpsertSuspect(suspects, new CrashSuspect
                        {
                            PluginName = p.Name,
                            Confidence = SuspectConfidence.Medium,
                            PlainEnglishReason = $"{p.Name} was the last plugin loaded right before a fatal error in LogOutput.log.",
                            EvidenceExcerpt = Truncate(line, 180),
                            CanDisablePlugin = p.IsEnabled
                        });
                    }
                }
            }
        }

        foreach (var plugin in bepStatus.Plugins.Where(p => p.IsEnabled && !string.IsNullOrEmpty(p.PluginLogPath) && File.Exists(p.PluginLogPath)))
        {
            analyzed.Add($"{plugin.Name} sidecar log");
            var lines = ReadTailSafe(plugin.PluginLogPath!);
            foreach (var line in lines)
            {
                if (BepInExService.IsBenignLogLine(line))
                    continue;

                if (ContainsAny(line, CrashMarkers) || ContainsAny(line, ErrorMarkers))
                {
                    UpsertSuspect(suspects, new CrashSuspect
                    {
                        PluginName = plugin.Name,
                        Confidence = SuspectConfidence.High,
                        PlainEnglishReason = line.Contains("layout mismatch", StringComparison.OrdinalIgnoreCase)
                            ? $"{plugin.Name} hit a game memory layout mismatch. This usually happens right after an FM27 patch."
                            : $"{plugin.Name} logged an error in its own log file.",
                        EvidenceExcerpt = Truncate(line, 180),
                        CanDisablePlugin = true
                    });
                }
            }
        }

        var orderedSuspects = suspects.Values
            .OrderByDescending(s => s.Confidence)
            .ThenBy(s => s.PluginName, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        CrashSeverity severity;
        string headline;
        if (orderedSuspects.Any(s => s.Confidence == SuspectConfidence.High) || hasPlayerCrash || hasBepCrash || latestDumpPath is not null)
        {
            severity = CrashSeverity.CrashDetected;
            headline = orderedSuspects.Length > 0
                ? $"Likely culprit: {orderedSuspects[0].PluginName} ({orderedSuspects[0].Confidence} confidence)."
                : latestDumpPath is not null
                    ? "FM27 crash dump found, but no specific plugin was named in the logs."
                    : "Crash or fatal error detected in game logs.";
        }
        else if (orderedSuspects.Length > 0 || generalFindings.Count > 0)
        {
            severity = CrashSeverity.Warning;
            headline = orderedSuspects.Length > 0
                ? $"Potential plugin issue found in {orderedSuspects[0].PluginName}."
                : "Configuration warning found that could cause instability.";
        }
        else
        {
            severity = CrashSeverity.Healthy;
            headline = analyzed.Count > 0
                ? "No crashes or plugin errors found across available logs."
                : "No logs or crash dumps found yet. Launch FM27 once to generate logs.";
        }

        return new CrashTriageReport
        {
            Severity = severity,
            Headline = headline,
            LatestCrashDumpPath = latestDumpPath,
            LatestCrashDumpUtc = latestDumpUtc,
            AnalyzedSources = analyzed,
            Suspects = orderedSuspects,
            GeneralFindings = generalFindings
        };
    }

    private static bool MatchLineToPlugins(
        string line,
        IReadOnlyList<PluginInfo> plugins,
        Dictionary<string, CrashSuspect> suspects,
        string sourceLabel,
        bool isNativeCrash)
    {
        if (BepInExService.IsBenignLogLine(line))
            return false;

        bool isSelfIsolated = BepInExService.TryDescribeSelfIsolatedError(line, out _, out var isolatedDetail, out _);
        bool isSevere = !isSelfIsolated && (isNativeCrash || ContainsAny(line, CrashMarkers));
        bool isError = isSevere || isSelfIsolated || ContainsAny(line, ErrorMarkers);
        if (!isError)
            return false;

        bool anyMatched = false;
        foreach (var plugin in plugins)
        {
            var stem = Path.GetFileNameWithoutExtension(plugin.Name);
            if (stem.Length < 4)
                continue;

            if (!line.Contains(stem, StringComparison.OrdinalIgnoreCase))
                continue;

            anyMatched = true;
            UpsertSuspect(suspects, new CrashSuspect
            {
                PluginName = plugin.Name,
                Confidence = isSelfIsolated ? SuspectConfidence.Low : isSevere ? SuspectConfidence.High : SuspectConfidence.Medium,
                PlainEnglishReason = isSelfIsolated
                    ? isolatedDetail
                    : isSevere
                        ? $"{plugin.Name} appears directly in a crash or fatal error line in {sourceLabel}."
                        : $"{plugin.Name} triggered an error in {sourceLabel}.",
                EvidenceExcerpt = Truncate(line, 180),
                CanDisablePlugin = plugin.IsEnabled
            });
        }
        return anyMatched;
    }

    private static void UpsertSuspect(Dictionary<string, CrashSuspect> map, CrashSuspect candidate)
    {
        if (!map.TryGetValue(candidate.PluginName, out var existing)
            || candidate.Confidence > existing.Confidence
            || (candidate.Confidence == existing.Confidence
                && candidate.PlainEnglishReason.Contains("layout mismatch", StringComparison.OrdinalIgnoreCase)
                && !existing.PlainEnglishReason.Contains("layout mismatch", StringComparison.OrdinalIgnoreCase)))
        {
            map[candidate.PluginName] = candidate;
        }
    }

    private static string[] ReadTailSafe(string path)
    {
        try
        {
            return FileOperations.ReadTailLines(path, TailLineLimit);
        }
        catch
        {
            return [];
        }
    }

    private static bool ContainsAny(string text, string[] markers)
        => markers.Any(m => text.Contains(m, StringComparison.OrdinalIgnoreCase));

    private static void AddUnique(List<string> list, string message)
    {
        if (!list.Contains(message, StringComparer.OrdinalIgnoreCase))
            list.Add(message);
    }

    private static string Truncate(string text, int max)
        => text.Length <= max ? text.Trim() : text[..max].Trim() + "...";
}
