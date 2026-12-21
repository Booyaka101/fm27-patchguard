namespace FM27PatchGuard.Core.Models;

public sealed record SkinPackageInfo
{
    public required string Name { get; init; }
    public required string DisplayName { get; init; }
    public string Author { get; init; } = "";
    public string Version { get; init; } = "";
    public required string FullPath { get; init; }
    public required bool IsEnabled { get; init; }
    public required bool HasSkinJson { get; init; }
    public required bool HasCompanionPlugin { get; init; }
    public required int AssetFileCount { get; init; }
    public required string HealthSummary { get; init; }
    public required bool IsHealthy { get; init; }
}
