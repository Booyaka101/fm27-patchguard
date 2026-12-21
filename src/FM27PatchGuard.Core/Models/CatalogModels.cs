namespace FM27PatchGuard.Core.Models;

public enum CatalogSourceKind
{
    GitHubRelease,
    BepInExBleedingEdge,
    DirectUrl
}

public enum CatalogDeliveryKind
{
    ManagedArchive,
    ExternalInstaller,
    GuidedExternal
}

public enum CatalogInstallState
{
    NotInstalled,
    UpToDate,
    UpdateAvailable,
    InstalledUnknownVersion
}

public sealed record CatalogModEntry
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Author { get; init; }
    public required string Category { get; init; }
    public required string Description { get; init; }
    public required CatalogSourceKind SourceKind { get; init; }
    public required CatalogDeliveryKind DeliveryKind { get; init; }
    public bool IsStarterStack { get; init; }
    public string? GitHubOwner { get; init; }
    public string? GitHubRepo { get; init; }
    public string? WindowsAssetPattern { get; init; }
    public string? MacAssetPattern { get; init; }
    public string? DirectUrl { get; init; }
    public string? HomepageUrl { get; init; }
    public string? FallbackVersion { get; init; }
    public string? FallbackDownloadUrl { get; init; }
    public string? ExpectedSha256 { get; init; }
    public string? PluginMatchName { get; init; }
    public string? SkinMatchName { get; init; }
    public string? CoreFileMatchRelativePath { get; init; }
    public IReadOnlyList<string> GraphicsPackMatchKeywords { get; init; } = [];
    public IReadOnlyList<string> EditorDataMatchKeywords { get; init; } = [];
    public bool MatchesRealNamesFix { get; init; }
    public string? CompatibilityNote { get; init; }
    public string? KnownBrokenBuild { get; init; }
    public bool MacDeliveryManagedOverride { get; init; }
}

public sealed record CatalogReleaseInfo
{
    public required string LatestVersion { get; init; }
    public required string DownloadUrl { get; init; }
    public required string FileName { get; init; }
    public long? SizeBytes { get; init; }
    public string? ReleaseNotesUrl { get; init; }
    public string? ExpectedSha256 { get; init; }
    public DateTimeOffset? PublishedUtc { get; init; }
    public bool IsFromLiveApi { get; init; }
}

public sealed record CatalogModStatus
{
    public required CatalogModEntry Entry { get; init; }
    public required CatalogReleaseInfo Release { get; init; }
    public required CatalogInstallState State { get; init; }
    public string? InstalledVersion { get; init; }
    public required string StatusMessage { get; init; }
}

public sealed record DownloadProgress(long BytesReceived, long? TotalBytes, double Percent, string Stage);
