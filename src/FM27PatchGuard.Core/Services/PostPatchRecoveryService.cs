using FM27PatchGuard.Core.Models;

namespace FM27PatchGuard.Core.Services;

public sealed class PostPatchRecoveryService
{
    private readonly ProcessGuardService _processGuard;
    private readonly BackupService _backupService;
    private readonly RealNamesFixService _realNamesService;
    private readonly BuildFingerprintService _fingerprintService;
    private readonly BepInExService _bepInExService;
    private readonly ModPackageInspector _inspector;
    private readonly ModInstallerService _installer;
    private readonly StateStore _stateStore;

    public PostPatchRecoveryService(
        ProcessGuardService processGuard,
        BackupService backupService,
        RealNamesFixService realNamesService,
        BuildFingerprintService fingerprintService,
        BepInExService bepInExService,
        ModPackageInspector inspector,
        ModInstallerService installer,
        StateStore stateStore)
    {
        _processGuard = processGuard;
        _backupService = backupService;
        _realNamesService = realNamesService;
        _fingerprintService = fingerprintService;
        _bepInExService = bepInExService;
        _inspector = inspector;
        _installer = installer;
        _stateStore = stateStore;
    }

    public PostPatchRecoveryPlan Analyze(
        GameInstallation install,
        PatchGuardInstallState state,
        PatchDriftReport drift,
        RealNamesStatus rnStatus,
        BepInExStatus bepStatus,
        IReadOnlyList<CatalogModStatus>? catalogStatuses = null)
    {
        var steps = new List<string>();
        bool willBackup = drift.GameBinaryChanged || drift.RestoredLicensingFiles.Count > 0;
        if (willBackup)
            steps.Add("Snapshot newly patched vanilla database files");

        var realNamesSource = state.RegisteredRealNamesSource;
        bool hasRealNamesSource = !string.IsNullOrEmpty(realNamesSource)
                                  && (File.Exists(realNamesSource) || Directory.Exists(realNamesSource));
        bool willReapplyRealNames = hasRealNamesSource && (!rnStatus.IsApplied || drift.RestoredLicensingFiles.Count > 0);
        if (willReapplyRealNames)
            steps.Add($"Re-apply Real Names Fix across {install.DatabaseVersions.Count} DB folder(s)");

        var coreMods = state.InstalledMods
            .Where(m => m.ReapplyAfterPatch
                        && m.Kind != ModPackageKind.RealNamesFix
                        && (File.Exists(m.SourcePath) || Directory.Exists(m.SourcePath)))
            .ToArray();
        if (coreMods.Length > 0 && (drift.GameBinaryChanged || drift.PortraitsBundleChanged))
            steps.Add($"Re-apply {coreMods.Length} tracked core file mod(s)");

        var outdatedPluginIds = (catalogStatuses ?? [])
            .Where(c => c.State == CatalogInstallState.UpdateAvailable && !string.IsNullOrEmpty(c.Entry.PluginMatchName))
            .Select(c => c.Entry.PluginMatchName!)
            .ToArray();

        var unverified = bepStatus.Plugins
            .Where(p => p.IsEnabled && (
                drift.GameBinaryChanged
                || p.LogHealth == LogHealth.Error
                || outdatedPluginIds.Any(id => p.Name.Contains(id, StringComparison.OrdinalIgnoreCase))))
            .ToArray();

        if (unverified.Length > 0)
            steps.Add($"Flag {unverified.Length} plugin(s) for verification or temporary disable");

        bool needsRecovery = willBackup || willReapplyRealNames || (coreMods.Length > 0 && (drift.GameBinaryChanged || drift.PortraitsBundleChanged));
        var summary = needsRecovery
            ? $"Post-patch recovery ready: {steps.Count} step(s) planned."
            : unverified.Length > 0
                ? $"No database drift detected, but {unverified.Length} plugin(s) need attention."
                : "No post-patch recovery needed. Your FM27 setup looks consistent.";

        return new PostPatchRecoveryPlan
        {
            NeedsRecovery = needsRecovery,
            WillBackupNewVanilla = willBackup,
            WillReapplyRealNames = willReapplyRealNames,
            RealNamesSourcePath = hasRealNamesSource ? realNamesSource : null,
            CoreModsToReapply = drift.GameBinaryChanged || drift.PortraitsBundleChanged ? coreMods : [],
            UnverifiedPlugins = unverified,
            Summary = summary,
            PlannedSteps = steps
        };
    }

    public async Task<PostPatchRecoveryResult> ExecuteRecoveryAsync(
        GameInstallation install,
        PostPatchRecoveryPlan plan,
        PostPatchRecoveryOptions options,
        string? backupRootDir = null,
        CancellationToken ct = default)
    {
        _processGuard.EnsureGameNotRunning();

        var executed = new List<string>();
        var warnings = new List<string>();
        var disabled = new List<string>();

        if (options.CreateTimestampedBackup && plan.WillBackupNewVanilla)
        {
            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            var snapshotDir = Path.Combine(_backupService.GetBackupDirectory(install, backupRootDir), $"post-patch-{stamp}");
            var manifest = await _backupService.CreateVanillaBackupAsync(
                install,
                includePortraitsBundle: false,
                backupRootDir: backupRootDir,
                ct: ct,
                explicitTargetDir: snapshotDir).ConfigureAwait(false);
            executed.Add($"Saved vanilla snapshot ({manifest.Entries.Count} files) to post-patch-{stamp}");
        }

        if (options.ReapplyRealNames && plan.WillReapplyRealNames && !string.IsNullOrEmpty(plan.RealNamesSourcePath))
        {
            var (deleted, copied, layout) = await _realNamesService.ApplyAsync(install, plan.RealNamesSourcePath, backupRootDir, ct).ConfigureAwait(false);
            executed.Add($"Re-applied Real Names Fix ({layout}): deleted {deleted}, copied {copied}");
        }

        if (options.ReapplyCoreMods && plan.CoreModsToReapply.Count > 0)
        {
            foreach (var mod in plan.CoreModsToReapply)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    var preview = await _inspector.InspectAsync(install, mod.SourcePath, ct: ct).ConfigureAwait(false);
                    if (!preview.CanInstall)
                    {
                        warnings.Add($"Skipped {mod.Name}: {preview.Summary}");
                        continue;
                    }
                    await _installer.InstallAsync(install, preview, backupRootDir, ct).ConfigureAwait(false);
                    executed.Add($"Re-applied core mod: {mod.Name}");
                }
                catch (Exception ex)
                {
                    warnings.Add($"Failed to re-apply {mod.Name}: {ex.Message}");
                }
            }
        }

        if (options.DisableUnverifiedPlugins && plan.UnverifiedPlugins.Count > 0)
        {
            foreach (var plugin in plan.UnverifiedPlugins)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    _bepInExService.SetPluginEnabled(install, plugin, enabled: false);
                    disabled.Add(plugin.Name);
                }
                catch (Exception ex)
                {
                    warnings.Add($"Could not disable {plugin.Name}: {ex.Message}");
                }
            }

            if (disabled.Count > 0)
                executed.Add($"Temporarily disabled {disabled.Count} unverified plugin(s)");
        }

        if (options.SaveNewBaseline)
        {
            var state = await _stateStore.GetOrCreateInstallStateAsync(install, ct).ConfigureAwait(false);
            var fp = await _fingerprintService.CaptureAsync(install, ct).ConfigureAwait(false);
            await _stateStore.UpdateInstallStateAsync(state with
            {
                LastKnownFingerprint = fp,
                LastAppliedUtc = DateTimeOffset.UtcNow
            }, ct).ConfigureAwait(false);
            executed.Add("Updated baseline build fingerprint");
        }

        var summary = executed.Count > 0
            ? $"Recovery finished ({executed.Count} step(s), {warnings.Count} warning(s))."
            : "Recovery completed with no changes needed.";

        return new PostPatchRecoveryResult
        {
            Succeeded = warnings.Count == 0,
            StepsExecuted = executed,
            Warnings = warnings,
            DisabledPlugins = disabled,
            Summary = summary
        };
    }
}
