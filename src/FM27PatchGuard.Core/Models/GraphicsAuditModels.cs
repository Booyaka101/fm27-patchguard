namespace FM27PatchGuard.Core.Models;

public sealed record GraphicsCollisionEntry
{
    public required string PackName { get; init; }
    public required string ConfigXmlPath { get; init; }
    public required string ImagePath { get; init; }
    public required bool IsWinner { get; init; }
}

public sealed record GraphicsCollision
{
    public required string MappingTarget { get; init; }
    public string? Uid { get; init; }
    public required IReadOnlyList<GraphicsCollisionEntry> Entries { get; init; }
}

public sealed record MissingGraphicsEntry
{
    public required string PackName { get; init; }
    public required string ConfigXmlPath { get; init; }
    public required string FromAttr { get; init; }
    public required string ToAttr { get; init; }
}

public sealed record GraphicsAuditReport
{
    public required int ScannedConfigCount { get; init; }
    public required long TotalMappingsChecked { get; init; }
    public required IReadOnlyList<GraphicsCollision> Collisions { get; init; }
    public required IReadOnlyList<MissingGraphicsEntry> MissingEntries { get; init; }
    public required string Summary { get; init; }
}
