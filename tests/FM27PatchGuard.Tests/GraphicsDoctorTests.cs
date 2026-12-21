using FM27PatchGuard.Core.Models;
using FM27PatchGuard.Core.Services;
using Xunit;

namespace FM27PatchGuard.Tests;

public sealed class GraphicsDoctorTests
{
    private static GameInstallation MakeInstall(TempDir gameDir, TempDir userDir)
    {
        gameDir.CreateFile(@"shared\data\database\db\2700\lnc\all\fake.lnc");
        return new InstallDiscoveryService().InspectPath(gameDir.Path, Storefront.Steam)! with
        {
            UserDataPath = userDir.Path
        };
    }

    [Fact]
    public void DetectsValidInvalidDoubleNestedAndMissingConfigs()
    {
        using var gameDir = new TempDir();
        using var userDir = new TempDir();

        userDir.CreateFile(@"graphics\faces\config.xml", "<record><list id=\"maps\"/></record>");
        userDir.CreateFile(@"graphics\broken_logos\config.xml", "<record><unclosed>");
        userDir.CreateFile(@"graphics\trophies\trophies\config.xml", "<record/>");
        Directory.CreateDirectory(Path.Combine(userDir.Path, @"graphics\empty_pack"));

        var svc = new GraphicsDoctorService();
        var packs = svc.ScanPacks(MakeInstall(gameDir, userDir));
        var issues = svc.CollectIssues(packs, []);

        Assert.True(packs.Single(p => p.Name == "faces").IsHealthy);
        Assert.Single(packs.Single(p => p.Name == "broken_logos").InvalidXmlFiles);
        Assert.True(packs.Single(p => p.Name == "trophies").IsDoubleNested);
        Assert.Equal(0, packs.Single(p => p.Name == "empty_pack").ConfigXmlCount);

        Assert.Contains(issues, i => i.Code == "GRAPHICS_INVALID_XML");
        Assert.Contains(issues, i => i.Code == "GRAPHICS_DOUBLE_NESTED");
        Assert.Contains(issues, i => i.Code == "GRAPHICS_MISSING_CONFIG");
    }

    [Fact]
    public void EditorDataToggleAndConflictDetection()
    {
        using var gameDir = new TempDir();
        using var userDir = new TempDir();

        userDir.CreateFile(@"editor data\Sortitoutsi Licenses Fix.fmf", "a");
        userDir.CreateFile(@"editor data\FMScout Club Names.fmf", "b");
        userDir.CreateFile(@"editor data\England Level 10.fmf", "c");
        userDir.CreateFile(@"editor data\AFC England Custom.fmf", "d");

        var install = MakeInstall(gameDir, userDir);
        var svc = new EditorDataService(new ProcessGuardService(() => []));
        var files = svc.Scan(install);
        var issues = svc.CollectIssues(files);

        Assert.Contains(issues, i => i.Code == "EDITOR_DUPLICATE_LICENSE_FIX");
        Assert.Contains(issues, i => i.Code == "EDITOR_DUPLICATE_ENGLAND");

        var target = files.Single(f => f.FileName == "England Level 10.fmf");
        var disabled = svc.SetEnabled(install, target, false);
        Assert.False(disabled.IsEnabled);
        Assert.Contains("editor data_disabled", disabled.FullPath);

        var enabledAgain = svc.SetEnabled(install, disabled, true);
        Assert.True(enabledAgain.IsEnabled);
    }
}
