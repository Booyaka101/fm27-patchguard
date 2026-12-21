namespace FM27PatchGuard.Core.Models;

public sealed record PostPatchRecoveryPlan
{
    public required bool NeedsRecovery { get; init; }
    public required bool WillBackupNewVanilla { get; init; }
    public required bool WillReapplyRealNames { get; init; }
    public string? RealNamesSourcePath { get; init; }
    public required IReadOnlyList<InstalledModRecord> CoreModsToReapply { get; init; }
    public required IReadOnlyList<PluginInfo> UnverifiedPlugins { get; init; }
    public required string Summary { get; init; }
    public required IReadOnlyList<string> PlannedSteps { get; init; }
}

public sealed record PostPatchRecoveryOptions
{
    public bool CreateTimestampedBackup { get; init; } = true;
    public bool ReapplyRealNames { get; init; } = true;
    public bool ReapplyCoreMods { get; init; } = true;
    public bool DisableUnverifiedPlugins { get; init; }
    public bool SaveNewBaseline { get; init; } = true;
}

public sealed record PostPatchRecoveryResult
{
    public required bool Succeeded { get; init; }
    public required IReadOnlyList<string> StepsExecuted { get; init; }
    public required IReadOnlyList<string> Warnings { get; init; }
    public required IReadOnlyList<string> DisabledPlugins { get; init; }
    public required string Summary { get; init; }
}
