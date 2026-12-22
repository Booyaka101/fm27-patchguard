namespace FM27PatchGuard.Core.Models;

public enum Storefront
{
    Steam,
    EpicGames,
    XboxGamePass,
    Manual
}

public sealed record GameInstallation
{
    public required Storefront Storefront { get; init; }
    public required string DisplayPath { get; init; }
    public required string ResolvedPath { get; init; }
    public required string UserDataPath { get; init; }
    public required bool IsWritable { get; init; }
    public required bool IsLockedWindowsApps { get; init; }
    public required IReadOnlyList<string> DatabaseVersions { get; init; }
    public required bool HasBepInEx { get; init; }
    public string DetectedVersionLabel { get; init; } = "Unknown";

    public string DbRootPath => Path.Combine(ResolvedPath, "shared", "data", "database", "db");
    public string StorefrontLabel => Storefront switch
    {
        Storefront.Steam => "Steam",
        Storefront.EpicGames => "Epic Games",
        Storefront.XboxGamePass => "Xbox Game Pass",
        _ => "Manual"
    };

    public string DisplayLabel => $"{StorefrontLabel} ({Path.GetFileName(ResolvedPath)})";

    public override string ToString() => DisplayLabel;
}
