namespace FM27PatchGuard.Core.Models;

public enum SaveStorageKind
{
    LocalFile,
    XboxCloudContainer
}

public sealed record SaveFileInfo
{
    public required string FileName { get; init; }
    public required string FullPath { get; init; }
    public required long SizeBytes { get; init; }
    public required DateTimeOffset LastModifiedUtc { get; init; }
    public string? BoundProfileName { get; init; }
    public int SnapshotCount { get; init; }
    public SaveStorageKind StorageKind { get; init; } = SaveStorageKind.LocalFile;
    public string? ContainerFileName { get; init; }
}

public sealed record SaveSnapshotRecord
{
    public required string Id { get; init; }
    public required string OriginalFileName { get; init; }
    public required string SnapshotFileName { get; init; }
    public required string SnapshotFullPath { get; init; }
    public string Note { get; init; } = "";
    public required string Sha256 { get; init; }
    public required long SizeBytes { get; init; }
    public DateTimeOffset CreatedUtc { get; init; } = DateTimeOffset.UtcNow;
    public SaveStorageKind StorageKind { get; init; } = SaveStorageKind.LocalFile;
    public string? OriginalFullPath { get; init; }
}
