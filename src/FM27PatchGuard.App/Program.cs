using Avalonia;
using FM27PatchGuard.Core.Services;

namespace FM27PatchGuard.App;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Contains("--verify-live", StringComparer.OrdinalIgnoreCase))
            return RunLiveVerifyAsync().GetAwaiter().GetResult();

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        return 0;
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();

    private static async Task<int> RunLiveVerifyAsync()
    {
        var discovery = new InstallDiscoveryService();
        var processGuard = new ProcessGuardService();
        var backup = new BackupService(processGuard);
        var realNames = new RealNamesFixService(processGuard, backup);
        var fingerprintSvc = new BuildFingerprintService();
        var bepInExSvc = new BepInExService(processGuard);
        var graphicsSvc = new GraphicsDoctorService();
        var editorSvc = new EditorDataService(processGuard);
        var exporter = new DiagnosticsExporter();
        var launcher = new GameLauncherService();
        var pluginConfig = new PluginConfigService();
        var configStudio = new BepInExConfigStudioService();
        var stateStore = new StateStore();
        var saveGuard = new SaveGuardService(processGuard, stateStore);
        var cacheSvc = new CacheService(processGuard);
        var crashDoctor = new CrashDoctorService();

        var installs = discovery.DiscoverAll();
        if (installs.Count == 0)
        {
            Console.WriteLine("LIVE VERIFY: No FM27 installations discovered.");
            return 1;
        }

        Console.WriteLine($"DISCOVERED {installs.Count} INSTALLATION(S):");
        foreach (var candidate in installs)
            Console.WriteLine($"  - [{candidate.StorefrontLabel}] {candidate.ResolvedPath} (writable={candidate.IsWritable}, bepinex={candidate.HasBepInEx})");
        Console.WriteLine();

        var cache = cacheSvc.InspectCache();
        Console.WriteLine($"FM27 Cache: {(cache.Exists ? $"{FileOperations.FormatBytes(cache.SizeBytes)} ({cache.FileCount:N0} files)" : "Not created")}");
        Console.WriteLine();

        foreach (var install in installs)
        {
            var fp = await fingerprintSvc.CaptureAsync(install);
            var drift = fingerprintSvc.EvaluateDrift(install, fp, baseline: null);
            var rn = realNames.InspectStatus(install);
            var bep = bepInExSvc.Inspect(install);
            var packs = graphicsSvc.ScanPacks(install);
            var leftovers = graphicsSvc.FindLeftoverGraphicsFolders(install);
            var editors = editorSvc.Scan(install);
            var launchTarget = launcher.ResolveLaunchTarget(install);
            var footCfg = pluginConfig.ReadFootCaFreeConfig(install);
            var consoleCfg = pluginConfig.ReadBepInExConsoleConfig(install);
            var cfgFiles = configStudio.ScanConfigFiles(install);
            var state = await stateStore.GetOrCreateInstallStateAsync(install);
            var saves = saveGuard.ScanSaves(install, state);
            var crash = crashDoctor.Analyze(install, bep);

            var issues = bep.Issues
                .Concat(graphicsSvc.CollectIssues(packs, leftovers))
                .Concat(editorSvc.CollectIssues(editors))
                .ToArray();

            var report = exporter.BuildSanitizedReport(install, fp, drift, rn, bep, packs, editors, issues);
            Console.WriteLine(report);
            Console.WriteLine($"Launch Target: {launchTarget.Description} -> {launchTarget.FileName} {launchTarget.Arguments}");
            Console.WriteLine($"Foot-Free CA: installed={footCfg.IsInstalled}, mode={footCfg.Mode}, scope={footCfg.Scope}");
            Console.WriteLine($"BepInEx Console: hasConfig={consoleCfg.HasConfigFile}, enabled={consoleCfg.IsEnabled}");
            Console.WriteLine($"Config Studio: {cfgFiles.Count} .cfg file(s) ({cfgFiles.Sum(c => c.Entries.Count)} entries)");
            Console.WriteLine($"Save Guard: {saves.Count} .fm save(s) found");
            Console.WriteLine($"Crash Doctor: [{crash.Severity}] {crash.Headline}");
            Console.WriteLine(new string('-', 60));
        }
        return 0;
    }
}
