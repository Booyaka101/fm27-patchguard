namespace FM27PatchGuard.Core.Models;

public sealed record ModProfile
{
    public required string Name { get; init; }
    public string Description { get; init; } = "";
    public DateTimeOffset CreatedUtc { get; init; } = DateTimeOffset.UtcNow;
    public List<string> EnabledPlugins { get; init; } = [];
    public List<string> EnabledEditorData { get; init; } = [];
    public List<string> EnabledSkins { get; init; } = [];
}

public sealed record SkinInfo
{
    public required string Name { get; init; }
    public required string FullPath { get; init; }
    public required bool IsEnabled { get; init; }
}

public sealed record ProfileSwitchResult
{
    public required string ProfileName { get; init; }
    public required int PluginsChanged { get; init; }
    public required int EditorFilesChanged { get; init; }
    public required int SkinsChanged { get; init; }
}

public sealed record LaunchTarget
{
    public required Storefront Storefront { get; init; }
    public required string FileName { get; init; }
    public string Arguments { get; init; } = "";
    public bool UseShellExecute { get; init; } = true;
    public required string Description { get; init; }
}
