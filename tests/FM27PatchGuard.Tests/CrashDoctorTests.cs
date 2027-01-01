using FM27PatchGuard.Core.Models;
using Xunit;
using FM27PatchGuard.Core.Services;

namespace FM27PatchGuard.Tests;

public sealed class CrashDoctorTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"fm27-pg-crash-{Guid.NewGuid():N}");

    public CrashDoctorTests()
    {
        Directory.CreateDirectory(_tempRoot);
    }

    [Fact]
    public void Analyze_PinpointsCulpritPluginFromLogsAndDump()
    {
        var game = Path.Combine(_tempRoot, "game");
        var user = Path.Combine(_tempRoot, "user");
        var dumps = Path.Combine(user, "crash dumps");
        var pluginLog = Path.Combine(game, "BepInEx", "plugins", "FM27EngineTuner", "tuner.log");
        var bepLog = Path.Combine(game, "BepInEx", "LogOutput.log");
        var playerLog = Path.Combine(_tempRoot, "Player.log");

        Directory.CreateDirectory(dumps);
        Directory.CreateDirectory(Path.GetDirectoryName(pluginLog)!);
        File.WriteAllText(Path.Combine(dumps, "crash-1.dmp"), "dmp");
        File.WriteAllText(pluginLog, "[INFO] startup\n[ERROR] layout mismatch in GameAssembly\n");
        File.WriteAllText(bepLog, "[Info   :   BepInEx] Loading [FM27EngineTuner 2.3.3]\n[Fatal  :FM27EngineTuner] NullReferenceException\n");
        File.WriteAllText(playerLog, "Crash!!!\n");

        var install = new GameInstallation
        {
            Storefront = Storefront.Steam,
            DisplayPath = game,
            ResolvedPath = game,
            UserDataPath = user,
            IsWritable = true,
            IsLockedWindowsApps = false,
            DatabaseVersions = ["2700"],
            HasBepInEx = true
        };

        var bepStatus = new BepInExStatus
        {
            Kind = BepInExKind.BepInEx6Il2Cpp,
            HasWinhttpDll = true,
            HasVersionDll = false,
            HasDoorstopConfig = true,
            LogOutputPath = bepLog,
            HasLogOutput = true,
            Plugins =
            [
                new PluginInfo
                {
                    Name = "FM27EngineTuner",
                    FullPath = Path.GetDirectoryName(pluginLog)!,
                    IsEnabled = true,
                    IsSingleDll = false,
                    PluginLogPath = pluginLog
                }
            ],
            Issues = []
        };

        var doctor = new CrashDoctorService();
        var report = doctor.Analyze(install, bepStatus, playerLogPathOverride: playerLog, crashDumpsDirOverride: dumps);

        Assert.Equal(CrashSeverity.CrashDetected, report.Severity);
        Assert.NotNull(report.LatestCrashDumpPath);
        Assert.Single(report.Suspects);
        Assert.Equal("FM27EngineTuner", report.Suspects[0].PluginName);
        Assert.Equal(SuspectConfidence.High, report.Suspects[0].Confidence);
        Assert.Contains("layout mismatch", report.Suspects[0].PlainEnglishReason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Analyze_ReturnsHealthyWhenLogsHaveNoErrors()
    {
        var game = Path.Combine(_tempRoot, "game");
        var user = Path.Combine(_tempRoot, "user");
        var bepLog = Path.Combine(game, "BepInEx", "LogOutput.log");
        Directory.CreateDirectory(Path.GetDirectoryName(bepLog)!);
        File.WriteAllText(bepLog, "[Info   :   BepInEx] Chainloader startup complete\n");

        var install = new GameInstallation
        {
            Storefront = Storefront.Steam,
            DisplayPath = game,
            ResolvedPath = game,
            UserDataPath = user,
            IsWritable = true,
            IsLockedWindowsApps = false,
            DatabaseVersions = ["2700"],
            HasBepInEx = true
        };

        var bepStatus = new BepInExStatus
        {
            Kind = BepInExKind.BepInEx6Il2Cpp,
            HasWinhttpDll = true,
            HasVersionDll = false,
            HasDoorstopConfig = true,
            LogOutputPath = bepLog,
            HasLogOutput = true,
            Plugins = [],
            Issues = []
        };

        var report = new CrashDoctorService().Analyze(
            install,
            bepStatus,
            playerLogPathOverride: Path.Combine(_tempRoot, "missing-player.log"),
            crashDumpsDirOverride: Path.Combine(_tempRoot, "missing-dumps"));

        Assert.Equal(CrashSeverity.Healthy, report.Severity);
        Assert.Empty(report.Suspects);
    }

    [Fact]
    public void Analyze_IgnoresBenignLinesInPluginSidecarLog()
    {
        var game = Path.Combine(_tempRoot, "game");
        var user = Path.Combine(_tempRoot, "user");
        var pluginLog = Path.Combine(game, "BepInEx", "plugins", "HeffemSkin", "heffem.log");
        Directory.CreateDirectory(Path.GetDirectoryName(pluginLog)!);
        File.WriteAllText(pluginLog, """
            [Error  :HeffemSkin] Perf : frame build took 18ms
            [ERROR] updater migration: NoUpdater
            """);

        var install = new GameInstallation
        {
            Storefront = Storefront.Steam,
            DisplayPath = game,
            ResolvedPath = game,
            UserDataPath = user,
            IsWritable = true,
            IsLockedWindowsApps = false,
            DatabaseVersions = ["2700"],
            HasBepInEx = true
        };

        var bepStatus = new BepInExStatus
        {
            Kind = BepInExKind.BepInEx6Il2Cpp,
            HasWinhttpDll = true,
            HasVersionDll = false,
            HasDoorstopConfig = true,
            LogOutputPath = Path.Combine(game, "BepInEx", "LogOutput.log"),
            HasLogOutput = false,
            Plugins =
            [
                new PluginInfo
                {
                    Name = "HeffemSkin",
                    FullPath = Path.GetDirectoryName(pluginLog)!,
                    IsEnabled = true,
                    IsSingleDll = false,
                    PluginLogPath = pluginLog
                }
            ],
            Issues = []
        };

        var doctor = new CrashDoctorService();
        var healthy = doctor.Analyze(
            install,
            bepStatus,
            playerLogPathOverride: Path.Combine(_tempRoot, "missing-player.log"),
            crashDumpsDirOverride: Path.Combine(_tempRoot, "missing-dumps"));

        Assert.Equal(CrashSeverity.Healthy, healthy.Severity);
        Assert.Empty(healthy.Suspects);

        File.AppendAllText(pluginLog, "\n[ERROR] MissingMethodException in skin loader\n");
        var failing = doctor.Analyze(
            install,
            bepStatus,
            playerLogPathOverride: Path.Combine(_tempRoot, "missing-player.log"),
            crashDumpsDirOverride: Path.Combine(_tempRoot, "missing-dumps"));

        Assert.Equal(CrashSeverity.CrashDetected, failing.Severity);
        var suspect = Assert.Single(failing.Suspects);
        Assert.Equal("HeffemSkin", suspect.PluginName);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, recursive: true);
    }
}
