namespace FM27PatchGuard.Core.Models;

public sealed record BuildFingerprint
{
    public string? FmExeHash { get; init; }
    public string? GameAssemblyHash { get; init; }
    public string? PortraitsBundleHash { get; init; }
    public IReadOnlyList<string> DatabaseVersions { get; init; } = [];
    public DateTimeOffset CapturedUtc { get; init; } = DateTimeOffset.UtcNow;
}

public sealed record PatchGuardInstallState
{
    public required string InstallId { get; init; }
    public required string ResolvedPath { get; init; }
    public BuildFingerprint? LastKnownFingerprint { get; init; }
    public string? VanillaBackupPath { get; init; }
    public string? RegisteredRealNamesSource { get; init; }
    public DateTimeOffset? LastAppliedUtc { get; init; }
    public List<InstalledModRecord> InstalledMods { get; init; } = [];
    public List<ModProfile> Profiles { get; init; } = [];
    public string? ActiveProfileName { get; init; }
    public Dictionary<string, string> SaveProfileBindings { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public BisectSession? ActiveBisect { get; init; }
    public List<string> DismissedIssueKeys { get; init; } = [];
}

public sealed record PatchGuardState
{
    public int SchemaVersion { get; init; } = 1;
    public Dictionary<string, PatchGuardInstallState> Installs { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public bool WatchDownloadsFolder { get; init; } = true;
    public bool WatchGamePatches { get; init; } = true;
    public bool MinimizeToTrayOnClose { get; init; }
}

public sealed record PatchDriftReport
{
    public required bool GameBinaryChanged { get; init; }
    public required bool PortraitsBundleChanged { get; init; }
    public required IReadOnlyList<string> RestoredLicensingFiles { get; init; }
    public required IReadOnlyList<string> ChangedComponents { get; init; }
    public required bool NeedsReapply { get; init; }
    public required string Summary { get; init; }
}

public sealed record BackupManifestEntry
{
    public required string RelativePath { get; init; }
    public required string Sha256 { get; init; }
    public required long SizeBytes { get; init; }
}

public sealed record BackupManifest
{
    public int SchemaVersion { get; init; } = 1;
    public required string InstallId { get; init; }
    public required string SourcePath { get; init; }
    public required bool IncludesPortraitsBundle { get; init; }
    public required DateTimeOffset CreatedUtc { get; init; }
    public required List<BackupManifestEntry> Entries { get; init; }
}

public sealed record RealNamesStatus
{
    public required bool IsApplied { get; init; }
    public required int RemainingLicensingFileCount { get; init; }
    public required IReadOnlyList<string> RemainingLicensingFiles { get; init; }
    public required IReadOnlyList<string> InstalledFixFiles { get; init; }
    public required string Summary { get; init; }
}
