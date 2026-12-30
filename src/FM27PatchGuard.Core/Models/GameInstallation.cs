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
    public string? SteamAppId { get; init; }
    public string? SteamRootPath { get; init; }
    public string? ProtonPrefixPath { get; init; }

    public bool IsProton => !string.IsNullOrEmpty(ProtonPrefixPath);
    public string DbRootPath => Path.Combine(ResolvedPath, "shared", "data", "database", "db");
    public string StorefrontLabel => Storefront switch
    {
        Storefront.Steam => "Steam",
        Storefront.EpicGames => "Epic Games",
        Storefront.XboxGamePass => "Xbox Game Pass",
        _ => "Manual"
    };

    public string DisplayLabel
    {
        get
        {
            var trimmed = ResolvedPath.TrimEnd('/', '\\');
            var sep = trimmed.LastIndexOfAny(['/', '\\']);
            var leaf = sep >= 0 ? trimmed[(sep + 1)..] : trimmed;
            return $"{StorefrontLabel} ({leaf})";
        }
    }

    public override string ToString() => DisplayLabel;
}
