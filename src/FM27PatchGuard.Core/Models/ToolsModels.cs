namespace FM27PatchGuard.Core.Models;

public sealed record FootCaFreeConfig
{
    public required bool IsInstalled { get; init; }
    public required string ConfigPath { get; init; }
    public required string Mode { get; init; }
    public required string Scope { get; init; }
}

public sealed record BepInExConsoleConfig
{
    public required bool HasConfigFile { get; init; }
    public required string ConfigPath { get; init; }
    public required bool IsEnabled { get; init; }
}

public sealed record CacheInfo
{
    public required string CachePath { get; init; }
    public required bool Exists { get; init; }
    public required long FileCount { get; init; }
    public required long SizeBytes { get; init; }
}

public enum GraphicsMappingKind
{
    PersonPortrait,
    ClubLogoNormal,
    ClubLogoIcon,
    CompLogoNormal,
    CompTrophy
}

public sealed record GraphicsAssetMatch
{
    public required string PackName { get; init; }
    public required string Category { get; init; }
    public required string MappingTarget { get; init; }
    public required string ImagePath { get; init; }
    public required long FileSizeBytes { get; init; }
}

public sealed record AppUpdateInfo
{
    public required string CurrentVersion { get; init; }
    public string? LatestVersion { get; init; }
    public required bool IsUpdateAvailable { get; init; }
    public string? ReleaseUrl { get; init; }
    public string? DownloadUrl { get; init; }
    public string? AssetFileName { get; init; }
    public string? ChecksumsUrl { get; init; }
    public string? ExpectedSha256 { get; init; }
    public required string Summary { get; init; }
}
