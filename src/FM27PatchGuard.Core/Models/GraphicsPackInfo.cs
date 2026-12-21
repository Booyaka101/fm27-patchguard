namespace FM27PatchGuard.Core.Models;

public sealed record GraphicsPackInfo
{
    public required string Name { get; init; }
    public required string FullPath { get; init; }
    public required string Category { get; init; }
    public required int ConfigXmlCount { get; init; }
    public required IReadOnlyList<string> InvalidXmlFiles { get; init; }
    public required bool IsDoubleNested { get; init; }
    public required bool HasCloudPlaceholders { get; init; }
    public long? FileCount { get; init; }
    public long? SizeBytes { get; init; }

    public bool IsHealthy => ConfigXmlCount > 0 && InvalidXmlFiles.Count == 0 && !IsDoubleNested && !HasCloudPlaceholders;
}

public sealed record LeftoverGraphicsFolder
{
    public required string GameName { get; init; }
    public required string FullPath { get; init; }
    public long? SizeBytes { get; init; }
}

public sealed record EditorDataFileInfo
{
    public required string FileName { get; init; }
    public required string FullPath { get; init; }
    public required bool IsEnabled { get; init; }
    public required long SizeBytes { get; init; }
    public string? ConflictGroup { get; init; }
}
