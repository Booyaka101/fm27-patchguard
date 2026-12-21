namespace FM27PatchGuard.Core.Models;

public sealed record ModpackCatalogRef
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public string? Version { get; init; }
}

public sealed record ModpackFootCaSettings
{
    public required string Mode { get; init; }
    public required string Scope { get; init; }
}

public sealed record ModpackManifest
{
    public int SchemaVersion { get; init; } = 1;
    public required string Name { get; init; }
    public string Author { get; init; } = "";
    public string Description { get; init; } = "";
    public DateTimeOffset CreatedUtc { get; init; } = DateTimeOffset.UtcNow;
    public string? Fm27VersionHint { get; init; }
    public List<ModpackCatalogRef> CatalogMods { get; init; } = [];
    public required ModProfile Profile { get; init; }
    public ModpackFootCaSettings? FootCaFree { get; init; }
    public Dictionary<string, Dictionary<string, string>> BepInExConfigOverrides { get; init; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed record ModpackImportPreview
{
    public required string SourcePath { get; init; }
    public required ModpackManifest Manifest { get; init; }
    public required IReadOnlyList<string> CatalogModsToInstall { get; init; }
    public required IReadOnlyList<string> MissingNonCatalogPlugins { get; init; }
    public required int ConfigOverrideCount { get; init; }
    public required string Summary { get; init; }
}

public sealed record ModpackImportResult
{
    public required bool Succeeded { get; init; }
    public required int ModsInstalled { get; init; }
    public required int ConfigsApplied { get; init; }
    public required bool ProfileApplied { get; init; }
    public required IReadOnlyList<string> Warnings { get; init; }
    public required string Summary { get; init; }
}
