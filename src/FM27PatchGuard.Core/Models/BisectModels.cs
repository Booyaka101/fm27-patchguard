namespace FM27PatchGuard.Core.Models;

public enum BisectScope
{
    Plugins,
    EditorData
}

public sealed record BisectSession
{
    public required BisectScope Scope { get; init; }
    public required List<string> OriginalEnabledItems { get; init; }
    public required List<string> SuspectPool { get; init; }
    public required List<string> CurrentTestBatch { get; init; }
    public int StepNumber { get; init; } = 1;
    public DateTimeOffset StartedUtc { get; init; } = DateTimeOffset.UtcNow;
    public string? IsolatedCulprit { get; init; }
}

public sealed record BisectStepResult
{
    public required bool IsComplete { get; init; }
    public BisectSession? Session { get; init; }
    public string? IsolatedCulprit { get; init; }
    public required string Summary { get; init; }
}
