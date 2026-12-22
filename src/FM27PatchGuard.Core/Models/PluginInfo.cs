namespace FM27PatchGuard.Core.Models;

public enum LogHealth
{
    Unknown,
    Healthy,
    Warning,
    Error
}

public enum BepInExKind
{
    NotInstalled,
    BepInEx6Il2Cpp,
    BepInEx5OrMono
}

public sealed record PluginInfo
{
    public required string Name { get; init; }
    public required string FullPath { get; init; }
    public required bool IsEnabled { get; init; }
    public required bool IsSingleDll { get; init; }
    public LogHealth LogHealth { get; init; } = LogHealth.Unknown;
    public string LogSummary { get; init; } = "No log output yet";
    public string Version { get; init; } = "";
    public string? PluginLogPath { get; init; }
    public bool HasLogOutputMatch { get; init; }
    public string? RawLogExcerpt { get; init; }
    public string? IssueDetail { get; init; }
    public string? IssueFixHint { get; init; }
}

public sealed record BepInExStatus
{
    public required BepInExKind Kind { get; init; }
    public required bool HasWinhttpDll { get; init; }
    public required bool HasVersionDll { get; init; }
    public required bool HasDoorstopConfig { get; init; }
    public required string LogOutputPath { get; init; }
    public required bool HasLogOutput { get; init; }
    public string DetectedLoaderVersion { get; init; } = "";
    public required IReadOnlyList<PluginInfo> Plugins { get; init; }
    public required IReadOnlyList<DiagnosticIssue> Issues { get; init; }

    public string KindLabel => Kind switch
    {
        BepInExKind.BepInEx6Il2Cpp => "BepInEx 6 (IL2CPP)",
        BepInExKind.BepInEx5OrMono => "BepInEx 5 / Mono (incompatible)",
        _ => "Not installed"
    };
}
