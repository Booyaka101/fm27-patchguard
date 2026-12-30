using FM27PatchGuard.Core.Models;
using FM27PatchGuard.Core.Services;

namespace FM27PatchGuard.App;

public static class CliCommandRunner
{
    public static bool IsCliInvocation(string[] args)
    {
        if (args.Length == 0)
            return false;

        var first = args[0].ToLowerInvariant();
        return first is "--verify-live" or "--help" or "-h" or "status" or "db-diff"
            or "audit-graphics" or "profile" or "snapshot" or "recover" or "export-report";
    }

    public static string GetCliVersion()
        => VersionComparer.Normalize(typeof(CliCommandRunner).Assembly.GetName().Version?.ToString(3) ?? "1.0.0");

    public static Task<int> RunAsync(string[] args, TextWriter? output = null)
        => RunAsync(args, output, discoveredInstallsOverride: null, stateStoreOverride: null);

    internal static async Task<int> RunAsync(
        string[] args,
        TextWriter? output,
        IReadOnlyList<GameInstallation>? discoveredInstallsOverride,
        StateStore? stateStoreOverride = null)
    {
        var outWriter = output ?? Console.Out;
        var cmd = args[0].ToLowerInvariant();

        if (cmd is "--help" or "-h")
        {
            outWriter.WriteLine($$"""
                FM27 PatchGuard CLI (v{{GetCliVersion()}})
                Usage:
                  FM27PatchGuard.App status
                  FM27PatchGuard.App db-diff
                  FM27PatchGuard.App audit-graphics
                  FM27PatchGuard.App profile list | switch <name>
                  FM27PatchGuard.App snapshot list | create <saveFileName> [note]
                  FM27PatchGuard.App recover [--disable-unverified]
                  FM27PatchGuard.App export-report [outputPath]
                  FM27PatchGuard.App --verify-live
                """);
            return 0;
        }

        var discovery = new InstallDiscoveryService();
        var processGuard = new ProcessGuardService();
        var backup = new BackupService(processGuard);
        var realNames = new RealNamesFixService(processGuard, backup);
        var fingerprintSvc = new BuildFingerprintService();
        var bepInExSvc = new BepInExService(processGuard);
        var graphicsSvc = new GraphicsDoctorService();
        var graphicsAudit = new GraphicsAuditService();
        var editorSvc = new EditorDataService(processGuard);
        var exporter = new DiagnosticsExporter();
        var launcher = new GameLauncherService();
        var pluginConfig = new PluginConfigService();
        var configStudio = new BepInExConfigStudioService();
        var stateStore = stateStoreOverride ?? new StateStore();
        var profileSvc = new ProfileService(processGuard, bepInExSvc, editorSvc, stateStore);
        var saveGuard = new SaveGuardService(processGuard, stateStore);
        var dbDiffSvc = new DatabaseDiffService(processGuard);
        var cacheSvc = new CacheService(processGuard);
        var crashDoctor = new CrashDoctorService();
        var inspector = new ModPackageInspector();
        var installer = new ModInstallerService(processGuard, inspector, realNames, stateStore);
        var recoverySvc = new PostPatchRecoveryService(processGuard, backup, realNames, fingerprintSvc, bepInExSvc, inspector, installer, stateStore);

        var installs = discoveredInstallsOverride ?? discovery.DiscoverAll();
        if (installs.Count == 0)
        {
            outWriter.WriteLine("No FM27 installations discovered.");
            return 1;
        }

        var install = installs[0];
        var state = await stateStore.GetOrCreateInstallStateAsync(install).ConfigureAwait(false);

        switch (cmd)
        {
            case "--verify-live":
            case "status":
            {
                var cache = cacheSvc.InspectCache(install);
                outWriter.WriteLine($"DISCOVERED {installs.Count} INSTALLATION(S):");
                foreach (var c in installs)
                    outWriter.WriteLine($"  - [{c.StorefrontLabel}] {c.ResolvedPath} (writable={c.IsWritable}, bepinex={c.HasBepInEx})");
                outWriter.WriteLine($"FM27 Cache: {(cache.Exists ? $"{FileOperations.FormatBytes(cache.SizeBytes)} ({cache.FileCount:N0} files)" : "Not created")}");
                outWriter.WriteLine();

                var targets = cmd == "--verify-live" ? installs : [install];
                foreach (var item in targets)
                {
                    var fp = await fingerprintSvc.CaptureAsync(item).ConfigureAwait(false);
                    var st = await stateStore.GetOrCreateInstallStateAsync(item).ConfigureAwait(false);
                    var drift = fingerprintSvc.EvaluateDrift(item, fp, st.LastKnownFingerprint);
                    var rn = realNames.InspectStatus(item);
                    var bep = bepInExSvc.Inspect(item);
                    var packs = graphicsSvc.ScanPacks(item);
                    var leftovers = graphicsSvc.FindLeftoverGraphicsFolders(item);
                    var editors = editorSvc.Scan(item);
                    var launchTarget = launcher.ResolveLaunchTarget(item);
                    var footCfg = pluginConfig.ReadFootCaFreeConfig(item);
                    var consoleCfg = pluginConfig.ReadBepInExConsoleConfig(item);
                    var cfgFiles = configStudio.ScanConfigFiles(item);
                    var saves = saveGuard.ScanSaves(item, st);
                    var crash = crashDoctor.Analyze(item, bep);
                    var issues = bep.Issues.Concat(graphicsSvc.CollectIssues(packs, leftovers)).Concat(editorSvc.CollectIssues(editors)).ToArray();

                    outWriter.WriteLine(exporter.BuildSanitizedReport(item, fp, drift, rn, bep, packs, editors, issues));
                    outWriter.WriteLine($"Loader Version: {bep.DetectedLoaderVersion}");
                    outWriter.WriteLine($"Launch Target: {launchTarget.Description} -> {launchTarget.FileName} {launchTarget.Arguments}");
                    outWriter.WriteLine($"Foot-Free CA: installed={footCfg.IsInstalled}, mode={footCfg.Mode}, scope={footCfg.Scope}");
                    outWriter.WriteLine($"BepInEx Console: hasConfig={consoleCfg.HasConfigFile}, enabled={consoleCfg.IsEnabled}");
                    outWriter.WriteLine($"Config Studio: {cfgFiles.Count} .cfg file(s) ({cfgFiles.Sum(c => c.Entries.Count)} entries)");
                    outWriter.WriteLine($"Save Guard: {saves.Count} .fm save(s) found");
                    outWriter.WriteLine($"Crash Doctor: [{crash.Severity}] {crash.Headline}");
                    outWriter.WriteLine(new string('-', 60));
                }
                return 0;
            }

            case "db-diff":
            {
                var diff = dbDiffSvc.CompareLatestVersions(install);
                outWriter.WriteLine(diff.Summary);
                foreach (var u in diff.UnknownCandidates.Take(30))
                    outWriter.WriteLine($"  [UNKNOWN] {u.RelativePath}");
                return 0;
            }

            case "audit-graphics":
            {
                var report = await graphicsAudit.AuditAsync(install).ConfigureAwait(false);
                outWriter.WriteLine(report.Summary);
                foreach (var c in report.Collisions.Take(20))
                    outWriter.WriteLine($"  [COLLISION] {c.MappingTarget}: {string.Join(" vs ", c.Entries.Select(e => e.PackName))}");
                return 0;
            }

            case "profile":
            {
                var sub = args.Length > 1 ? args[1].ToLowerInvariant() : "list";
                if (sub == "list")
                {
                    outWriter.WriteLine($"Active profile: {state.ActiveProfileName ?? "(none)"}");
                    foreach (var p in state.Profiles)
                        outWriter.WriteLine($"  - {p.Name} ({p.EnabledPlugins.Count} plugins, {p.EnabledEditorData.Count} .fmf, {p.EnabledSkins.Count} skins)");
                    return 0;
                }
                if (sub == "switch" && args.Length > 2)
                {
                    var name = string.Join(' ', args.Skip(2));
                    var res = await profileSvc.ApplyProfileAsync(install, name).ConfigureAwait(false);
                    outWriter.WriteLine($"Switched to '{res.ProfileName}' (changed {res.PluginsChanged} plugin, {res.EditorFilesChanged} .fmf, {res.SkinsChanged} skin).");
                    return 0;
                }
                outWriter.WriteLine("Usage: profile list | profile switch <name>");
                return 1;
            }

            case "snapshot":
            {
                var sub = args.Length > 1 ? args[1].ToLowerInvariant() : "list";
                if (sub == "list")
                {
                    var snaps = saveGuard.ListSnapshots(install);
                    outWriter.WriteLine($"Found {snaps.Count} snapshot(s).");
                    foreach (var s in snaps)
                        outWriter.WriteLine($"  - {s.OriginalFileName} ({s.CreatedUtc:yyyy-MM-dd HH:mm}) {s.Note}");
                    return 0;
                }
                if (sub == "create" && args.Length > 2)
                {
                    var saveName = args[2];
                    var note = args.Length > 3 ? string.Join(' ', args.Skip(3)) : "CLI snapshot";
                    var save = saveGuard.ScanSaves(install, state).FirstOrDefault(s => s.FileName.Equals(saveName, StringComparison.OrdinalIgnoreCase));
                    if (save is null)
                    {
                        outWriter.WriteLine($"Save not found: {saveName}");
                        return 1;
                    }
                    var snap = await saveGuard.CreateSnapshotAsync(install, save, note).ConfigureAwait(false);
                    outWriter.WriteLine($"Snapshot created: {snap.SnapshotFullPath}");
                    return 0;
                }
                outWriter.WriteLine("Usage: snapshot list | snapshot create <saveFileName> [note]");
                return 1;
            }

            case "recover":
            {
                var fp = await fingerprintSvc.CaptureAsync(install).ConfigureAwait(false);
                var drift = fingerprintSvc.EvaluateDrift(install, fp, state.LastKnownFingerprint);
                var rn = realNames.InspectStatus(install);
                var bep = bepInExSvc.Inspect(install);
                var plan = recoverySvc.Analyze(install, state, drift, rn, bep);
                var opts = new PostPatchRecoveryOptions
                {
                    DisableUnverifiedPlugins = args.Contains("--disable-unverified", StringComparer.OrdinalIgnoreCase)
                };
                var res = await recoverySvc.ExecuteRecoveryAsync(install, plan, opts).ConfigureAwait(false);
                outWriter.WriteLine(res.Summary);
                foreach (var s in res.StepsExecuted) outWriter.WriteLine($"  + {s}");
                foreach (var w in res.Warnings) outWriter.WriteLine($"  ! {w}");
                return res.Succeeded ? 0 : 2;
            }

            case "export-report":
            {
                var fp = await fingerprintSvc.CaptureAsync(install).ConfigureAwait(false);
                var drift = fingerprintSvc.EvaluateDrift(install, fp, state.LastKnownFingerprint);
                var rn = realNames.InspectStatus(install);
                var bep = bepInExSvc.Inspect(install);
                var packs = graphicsSvc.ScanPacks(install);
                var leftovers = graphicsSvc.FindLeftoverGraphicsFolders(install);
                var editors = editorSvc.Scan(install);
                var issues = bep.Issues.Concat(graphicsSvc.CollectIssues(packs, leftovers)).Concat(editorSvc.CollectIssues(editors)).ToArray();
                var report = exporter.BuildSanitizedReport(install, fp, drift, rn, bep, packs, editors, issues);

                if (args.Length > 1)
                {
                    await File.WriteAllTextAsync(args[1], report).ConfigureAwait(false);
                    outWriter.WriteLine($"Saved report to {args[1]}");
                }
                else
                {
                    outWriter.WriteLine(report);
                }
                return 0;
            }

            default:
                outWriter.WriteLine($"Unknown command: {cmd}");
                return 1;
        }
    }
}
