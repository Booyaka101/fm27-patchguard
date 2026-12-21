namespace FM27PatchGuard.Core.Models;

public sealed record DbDiffEntry
{
    public required string RelativePath { get; init; }
    public required string FullPath { get; init; }
    public required bool IsKnownLicensingBlocker { get; init; }
    public required bool IsKnownRealNamesFix { get; init; }
    public required bool IsUnknownNewFile { get; init; }
    public required bool IsDisabled { get; init; }
}

public sealed record DatabaseDiffReport
{
    public required string NewestDbVersion { get; init; }
    public string? PreviousDbVersion { get; init; }
    public required IReadOnlyList<DbDiffEntry> AddedFiles { get; init; }
    public required IReadOnlyList<string> RemovedFiles { get; init; }
    public required IReadOnlyList<DbDiffEntry> UnknownCandidates { get; init; }
    public required string Summary { get; init; }
}
