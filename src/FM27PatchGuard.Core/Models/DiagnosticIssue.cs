namespace FM27PatchGuard.Core.Models;

public enum IssueSeverity
{
    Info,
    Warning,
    Error
}

public sealed record DiagnosticIssue
{
    public required IssueSeverity Severity { get; init; }
    public required string Code { get; init; }
    public required string Title { get; init; }
    public required string Detail { get; init; }
    public required string FixHint { get; init; }
    public string? TargetPluginName { get; init; }
    public string? TargetPath { get; init; }
    public string? IssueKey { get; init; }
}
