namespace FM27PatchGuard.Core.Models;

public enum ConfigValueKind
{
    Boolean,
    Choice,
    Integer,
    Decimal,
    Text
}

public sealed record BepInExConfigEntry
{
    public required string Section { get; init; }
    public required string Key { get; init; }
    public required string Value { get; init; }
    public string? DefaultValue { get; init; }
    public string Description { get; init; } = "";
    public string RawTypeName { get; init; } = "String";
    public required ConfigValueKind Kind { get; init; }
    public IReadOnlyList<string> AcceptableValues { get; init; } = [];
    public required int LineIndex { get; init; }

    public bool IsModifiedFromDefault =>
        DefaultValue is not null && !string.Equals(Value.Trim(), DefaultValue.Trim(), StringComparison.OrdinalIgnoreCase);
}

public sealed record BepInExConfigFile
{
    public required string FileName { get; init; }
    public required string FullPath { get; init; }
    public required string DisplayName { get; init; }
    public string? PluginGuid { get; init; }
    public required IReadOnlyList<BepInExConfigEntry> Entries { get; init; }

    public override string ToString() => DisplayName;
}
