using System.IO.Compression;
using Xunit;
using FM27PatchGuard.Core.Models;
using FM27PatchGuard.Core.Services;

namespace FM27PatchGuard.Tests;

public sealed class PostPatchRecoveryTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"fm27-pg-rec-{Guid.NewGuid():N}");

    public PostPatchRecoveryTests()
    {
        Directory.CreateDirectory(_tempRoot);
    }

    [Fact]
    public async Task ExecuteRecoveryAsync_SnapshotsDbReappliesRealNamesAndDisablesUnverified()
    {
        var game = Path.Combine(_tempRoot, "game");
        var dbAll = Path.Combine(game, "shared", "data", "database", "db", "2700", "lnc", "all");
        var pluginDir = Path.Combine(game, "BepInEx", "plugins", "ErroredPlugin");
        Directory.CreateDirectory(dbAll);
        Directory.CreateDirectory(pluginDir);
        File.WriteAllText(Path.Combine(dbAll, "fake.lnc"), "vanilla-blocker");
        File.WriteAllText(Path.Combine(game, "GameAssembly.dll"), "new-binary");
        File.WriteAllText(Path.Combine(pluginDir, "ErroredPlugin.dll"), "dll");

        var rnfZip = Path.Combine(_tempRoot, "rnf.zip");
        using (var zip = ZipFile.Open(rnfZip, ZipArchiveMode.Create))
        {
            var e = zip.CreateEntry("FM27 Fix by FMScout.lnc");
            using var w = new StreamWriter(e.Open());
            w.Write("fix");
        }

        var install = new GameInstallation
        {
            Storefront = Storefront.Steam,
            DisplayPath = game,
            ResolvedPath = game,
            UserDataPath = Path.Combine(_tempRoot, "user"),
            IsWritable = true,
            IsLockedWindowsApps = false,
            DatabaseVersions = ["2700"],
            HasBepInEx = true
        };

        var guard = new ProcessGuardService(() => []);
        var backupDir = Path.Combine(_tempRoot, "backups");
        var backupSvc = new BackupService(guard);
        var realNames = new RealNamesFixService(guard, backupSvc);
        var fingerprint = new BuildFingerprintService();
        var bepSvc = new BepInExService(guard);
        var stateStore = new StateStore(Path.Combine(_tempRoot, "state"));
        var inspector = new ModPackageInspector();
        var installer = new ModInstallerService(guard, inspector, realNames, stateStore);
        var recovery = new PostPatchRecoveryService(guard, backupSvc, realNames, fingerprint, bepSvc, inspector, installer, stateStore);

        var state = new PatchGuardInstallState
        {
            InstallId = FileOperations.ComputeInstallId(game),
            ResolvedPath = game,
            RegisteredRealNamesSource = rnfZip
        };

        var drift = new PatchDriftReport
        {
            GameBinaryChanged = true,
            PortraitsBundleChanged = false,
            RestoredLicensingFiles = ["2700/lnc/all/fake.lnc"],
            ChangedComponents = ["GameAssembly.dll"],
            NeedsReapply = true,
            Summary = "Patch detected"
        };

        var rnStatus = realNames.InspectStatus(install);
        var bepStatus = bepSvc.Inspect(install);
        var plan = recovery.Analyze(install, state, drift, rnStatus, bepStatus);

        Assert.True(plan.NeedsRecovery);
        Assert.True(plan.WillBackupNewVanilla);
        Assert.True(plan.WillReapplyRealNames);
        Assert.Single(plan.UnverifiedPlugins);

        var result = await recovery.ExecuteRecoveryAsync(
            install,
            plan,
            new PostPatchRecoveryOptions { DisableUnverifiedPlugins = true },
            backupRootDir: backupDir);

        Assert.True(result.Succeeded);
        Assert.False(File.Exists(Path.Combine(dbAll, "fake.lnc")));
        Assert.True(File.Exists(Path.Combine(dbAll, "FM27 Fix by FMScout.lnc")));
        Assert.Contains("ErroredPlugin", result.DisabledPlugins);
        Assert.False(Directory.Exists(pluginDir));
        Assert.True(Directory.Exists(Path.Combine(game, "BepInEx", "plugins_disabled", "ErroredPlugin")));

        var installBackupRoot = backupSvc.GetBackupDirectory(install, backupDir);
        Assert.Contains(Directory.GetDirectories(installBackupRoot), d => Path.GetFileName(d).StartsWith("post-patch-"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, recursive: true);
    }
}
