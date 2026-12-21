using System.IO.Compression;
using FM27PatchGuard.Core.Models;
using FM27PatchGuard.Core.Services;
using Xunit;

namespace FM27PatchGuard.Tests;

public sealed class RealNamesFixTests
{
    private static GameInstallation CreateFakeInstall(TempDir gameDir)
    {
        gameDir.CreateFile(@"fm.exe", "exe-v1");
        gameDir.CreateFile(@"GameAssembly.dll", "ga-v1");
        gameDir.CreateFile(@"shared\data\database\db\2700\lnc\all\fake.lnc", "vanilla-fake");
        gameDir.CreateFile(@"shared\data\database\db\2700\lnc\all\thai.lnc", "keep-thai");
        gameDir.CreateFile(@"shared\data\database\db\2700\edt\permanent\fake.edt", "vanilla-edt");
        gameDir.CreateFile(@"shared\data\database\db\2700\dbc\germany.dbc", "vanilla-ger");
        gameDir.CreateFile(@"shared\data\database\db\2700\dbc\permanent\brazil_kits.dbc", "vanilla-br");
        gameDir.CreateFile(@"shared\data\database\db\2700\dbc\permanent\language\Licensing2.dbc", "vanilla-lic");
        gameDir.CreateFile(@"shared\data\database\db\2600\lnc\all\fake.lnc", "vanilla-2600");
        gameDir.CreateFile(@"shared\data\database\db\2600\dbc\permanent\language\Licensing2_chn.dbc", "vanilla-chn");

        return new InstallDiscoveryService().InspectPath(gameDir.Path, Storefront.Steam)!;
    }

    [Fact]
    public async Task ApplyFmScoutZipBacksUpVanillaRemovesBlockersAndRestoresByteForByte()
    {
        using var gameDir = new TempDir();
        using var backupDir = new TempDir();
        using var fixDir = new TempDir();

        var install = CreateFakeInstall(gameDir);

        fixDir.CreateFile(@"src\FM27 Fix by FMScout.lnc", "fix-main");
        fixDir.CreateFile(@"src\FM27 Club Names by FMScout.lnc", "fix-clubs");
        fixDir.CreateFile(@"src\FM27 Table Names by FMScout.dbc", "fix-tables");
        var zipPath = Path.Combine(fixDir.Path, "rnf.zip");
        ZipFile.CreateFromDirectory(Path.Combine(fixDir.Path, "src"), zipPath);

        var guard = new ProcessGuardService(() => []);
        var backup = new BackupService(guard);
        var rnf = new RealNamesFixService(guard, backup);

        var (deleted, copied, layout) = await rnf.ApplyAsync(install, zipPath, backupDir.Path);
        Assert.Equal("FM Scout", layout);
        Assert.Equal(7, deleted);
        Assert.Equal(5, copied); // 2 lnc * 2 dbs + 1 dbc for 2700

        var status = rnf.InspectStatus(install);
        Assert.True(status.IsApplied);
        Assert.Equal(0, status.RemainingLicensingFileCount);
        Assert.True(File.Exists(Path.Combine(gameDir.Path, @"shared\data\database\db\2700\lnc\all\thai.lnc")));
        Assert.True(File.Exists(Path.Combine(gameDir.Path, @"shared\data\database\db\2700\dbc\permanent\FM27 Table Names by FMScout.dbc")));
        Assert.False(File.Exists(Path.Combine(gameDir.Path, @"shared\data\database\db\2600\dbc\permanent\FM27 Table Names by FMScout.dbc")));

        // Verify byte-for-byte vanilla restore
        var restoredCount = await backup.RestoreBackupAsync(install, backupDir.Path);
        Assert.Equal(8, restoredCount);
        Assert.Equal("vanilla-fake", File.ReadAllText(Path.Combine(gameDir.Path, @"shared\data\database\db\2700\lnc\all\fake.lnc")));
        Assert.Equal("vanilla-lic", File.ReadAllText(Path.Combine(gameDir.Path, @"shared\data\database\db\2700\dbc\permanent\language\Licensing2.dbc")));
    }

    [Fact]
    public async Task ApplyFolderLayoutAndDetectPatchDrift()
    {
        using var gameDir = new TempDir();
        using var backupDir = new TempDir();
        using var fixDir = new TempDir();

        var install = CreateFakeInstall(gameDir);
        fixDir.CreateFile(@"lnc\all\sortitoutsi_fix.lnc", "si-fix");
        fixDir.CreateFile(@"dbc\permanent\custom.dbc", "si-dbc");

        var guard = new ProcessGuardService(() => []);
        var backup = new BackupService(guard);
        var rnf = new RealNamesFixService(guard, backup);
        var fpSvc = new BuildFingerprintService();

        await rnf.ApplyAsync(install, fixDir.Path, backupDir.Path);
        var baseline = await fpSvc.CaptureAsync(install);

        var cleanDrift = fpSvc.EvaluateDrift(install, baseline, baseline);
        Assert.False(cleanDrift.NeedsReapply);

        // Simulate a game update overwriting binary and restoring fake.lnc
        File.WriteAllText(Path.Combine(gameDir.Path, "fm.exe"), "exe-v2");
        gameDir.CreateFile(@"shared\data\database\db\2700\lnc\all\fake.lnc", "restored-fake");

        var afterPatch = await fpSvc.CaptureAsync(install);
        var drift = fpSvc.EvaluateDrift(install, afterPatch, baseline);
        Assert.True(drift.NeedsReapply);
        Assert.True(drift.GameBinaryChanged);
        Assert.Contains("fm.exe", drift.ChangedComponents);
        Assert.Single(drift.RestoredLicensingFiles);
    }
}
