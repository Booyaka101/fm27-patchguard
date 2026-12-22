namespace FM27PatchGuard.Core.Models;

public enum ModPackageKind
{
    Unknown,
    BepInEx6Loader,
    IncompatibleBepInEx5,
    BepInExPlugin,
    RealNamesFix,
    EditorData,
    Tactics,
    Skin,
    GraphicsPack,
    CoreFileMod
}

public sealed record ModSubChoice
{
    public required string Id { get; init; }
    public required string Label { get; init; }
    public required string SubPath { get; init; }
    public ModPackageKind KindOverride { get; init; }
    public string? TargetDirectoryOverride { get; init; }

    public override string ToString() => Label;
}

public sealed record ModInstallPreview
{
    public required string SourcePath { get; init; }
    public required string PackageName { get; init; }
    public required ModPackageKind DetectedKind { get; init; }
    public required string TargetDirectory { get; init; }
    public required string Summary { get; init; }
    public required int FileCount { get; init; }
    public required IReadOnlyList<string> Warnings { get; init; }
    public required bool RequiresGameClosed { get; init; }
    public required bool WillBackupVanilla { get; init; }
    public required bool CanInstall { get; init; }
    public required bool ReapplyAfterPatch { get; init; }
    public string? SelectedSubChoiceId { get; init; }
    public IReadOnlyList<ModSubChoice> SubChoices { get; init; } = [];

    public string KindLabel => DetectedKind switch
    {
        ModPackageKind.BepInEx6Loader => "BepInEx 6 Loader (IL2CPP)",
        ModPackageKind.IncompatibleBepInEx5 => "BepInEx 5 / Mono (Incompatible)",
        ModPackageKind.BepInExPlugin => "BepInEx Plugin",
        ModPackageKind.RealNamesFix => "Real Names License Fix",
        ModPackageKind.EditorData => "Editor Data (.fmf)",
        ModPackageKind.Tactics => "Tactics (.fmf)",
        ModPackageKind.Skin => "Custom UI Skin",
        ModPackageKind.GraphicsPack => "Graphics Pack",
        ModPackageKind.CoreFileMod => "Core Game File Mod",
        _ => "Unknown Package"
    };
}

public sealed record InstalledModRecord
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required ModPackageKind Kind { get; init; }
    public required string SourcePath { get; init; }
    public required string TargetPath { get; init; }
    public string? BackupDirectory { get; init; }
    public List<string> InstalledFiles { get; init; } = [];
    public DateTimeOffset InstalledUtc { get; init; } = DateTimeOffset.UtcNow;
    public bool ReapplyAfterPatch { get; init; }
    public string? CatalogId { get; init; }
    public string? Version { get; init; }
    public string? DownloadSha256 { get; init; }

    public string KindLabel => Kind switch
    {
        ModPackageKind.BepInEx6Loader => "BepInEx 6 Loader",
        ModPackageKind.BepInExPlugin => "BepInEx Plugin",
        ModPackageKind.RealNamesFix => "Real Names Fix",
        ModPackageKind.EditorData => "Editor Data",
        ModPackageKind.Tactics => "Tactics",
        ModPackageKind.Skin => "Skin",
        ModPackageKind.GraphicsPack => "Graphics",
        ModPackageKind.CoreFileMod => "Core File",
        _ => Kind.ToString()
    };
}
