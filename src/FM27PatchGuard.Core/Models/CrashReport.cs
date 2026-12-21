namespace FM27PatchGuard.Core.Models;

public enum CrashSeverity
{
    Healthy,
    Warning,
    CrashDetected
}

public enum SuspectConfidence
{
    Low,
    Medium,
    High
}

public sealed record CrashSuspect
{
    public required string PluginName { get; init; }
    public required SuspectConfidence Confidence { get; init; }
    public required string PlainEnglishReason { get; init; }
    public required string EvidenceExcerpt { get; init; }
    public required bool CanDisablePlugin { get; init; }
}

public sealed record CrashTriageReport
{
    public required CrashSeverity Severity { get; init; }
    public required string Headline { get; init; }
    public string? LatestCrashDumpPath { get; init; }
    public DateTimeOffset? LatestCrashDumpUtc { get; init; }
    public required IReadOnlyList<string> AnalyzedSources { get; init; }
    public required IReadOnlyList<CrashSuspect> Suspects { get; init; }
    public required IReadOnlyList<string> GeneralFindings { get; init; }
}
