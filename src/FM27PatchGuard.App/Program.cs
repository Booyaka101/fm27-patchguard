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

        foreach (var install in installs)
        {
            var fp = await fingerprintSvc.CaptureAsync(install);
            var drift = fingerprintSvc.EvaluateDrift(install, fp, baseline: null);
            var rn = realNames.InspectStatus(install);
            var bep = bepInExSvc.Inspect(install);
            var packs = graphicsSvc.ScanPacks(install);
            var leftovers = graphicsSvc.FindLeftoverGraphicsFolders(install);
            var editors = editorSvc.Scan(install);

            var issues = bep.Issues
                .Concat(graphicsSvc.CollectIssues(packs, leftovers))
                .Concat(editorSvc.CollectIssues(editors))
                .ToArray();

            var report = exporter.BuildSanitizedReport(install, fp, drift, rn, bep, packs, editors, issues);
            Console.WriteLine(report);
            Console.WriteLine(new string('-', 60));
        }
        return 0;
    }
}
