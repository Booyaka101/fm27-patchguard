using System.IO.Compression;
using FM27PatchGuard.Core.Models;
using FM27PatchGuard.Core.Services;
using Xunit;

namespace FM27PatchGuard.Tests;

public sealed class ModInstallerTests
{
    private static (GameInstallation Install, ProcessGuardService Guard, BackupService Backup, StateStore Store, ModPackageInspector Inspector, ModInstallerService Installer) Setup(
        TempDir gameDir,
        TempDir userDir,
        TempDir stateDir,
        bool withBepInEx = true)
    {
        gameDir.CreateFile(@"shared\data\database\db\2700\lnc\all\fake.lnc", "vanilla-fake");
        gameDir.CreateFile(@"shared\data\simatch.fmf", "vanilla-simatch");
        if (withBepInEx)
            gameDir.CreateFile(@"BepInEx\core\BepInEx.Unity.IL2CPP.dll", "bep6");

        var install = new InstallDiscoveryService().InspectPath(gameDir.Path, Storefront.Steam)! with
        {
            UserDataPath = userDir.Path
        };
        var guard = new ProcessGuardService(() => []);
        var backup = new BackupService(guard);
        var rnf = new RealNamesFixService(guard, backup);
        var store = new StateStore(stateDir.Path);
        var inspector = new ModPackageInspector();
        var installer = new ModInstallerService(guard, inspector, rnf, store);
        return (install, guard, backup, store, inspector, installer);
    }

    [Fact]
    public async Task RejectsBepInEx5AndInstallsBepInEx6Loader()
    {
        using var gameDir = new TempDir();
        using var userDir = new TempDir();
        using var stateDir = new TempDir();
        using var pkgDir = new TempDir();

        var (install, _, _, _, inspector, installer) = Setup(gameDir, userDir, stateDir, withBepInEx: false);

        pkgDir.CreateFile(@"bep5\BepInEx\core\BepInEx.dll", "old");
        var bep5Zip = Path.Combine(pkgDir.Path, "bep5.zip");
        ZipFile.CreateFromDirectory(Path.Combine(pkgDir.Path, "bep5"), bep5Zip);

        var bep5Preview = await inspector.InspectAsync(install, bep5Zip);
        Assert.Equal(ModPackageKind.IncompatibleBepInEx5, bep5Preview.DetectedKind);
        Assert.False(bep5Preview.CanInstall);

        pkgDir.CreateFile(@"bep6\winhttp.dll", "doorstop");
        pkgDir.CreateFile(@"bep6\doorstop_config.ini", "cfg");
        pkgDir.CreateFile(@"bep6\BepInEx\core\BepInEx.Unity.IL2CPP.dll", "core6");
        var bep6Zip = Path.Combine(pkgDir.Path, "bep6.zip");
        ZipFile.CreateFromDirectory(Path.Combine(pkgDir.Path, "bep6"), bep6Zip);

        var bep6Preview = await inspector.InspectAsync(install, bep6Zip);
        Assert.Equal(ModPackageKind.BepInEx6Loader, bep6Preview.DetectedKind);
        Assert.True(bep6Preview.CanInstall);

        await installer.InstallAsync(install, bep6Preview, stateDir.Path);
        Assert.True(File.Exists(Path.Combine(gameDir.Path, "winhttp.dll")));
        Assert.True(Directory.Exists(Path.Combine(gameDir.Path, @"BepInEx\plugins")));
    }

    [Fact]
    public async Task InstallsMultiPresetPluginAndUninstallsCleanly()
    {
        using var gameDir = new TempDir();
        using var userDir = new TempDir();
        using var stateDir = new TempDir();
        using var pkgDir = new TempDir();

        var (install, _, _, _, inspector, installer) = Setup(gameDir, userDir, stateDir);

        pkgDir.CreateFile(@"multi\1_Full\BepInEx\plugins\CoolMod\CoolMod.dll", "full");
        pkgDir.CreateFile(@"multi\2_Mild\BepInEx\plugins\CoolMod\CoolMod.dll", "mild");
        var zip = Path.Combine(pkgDir.Path, "CoolMod.zip");
        ZipFile.CreateFromDirectory(Path.Combine(pkgDir.Path, "multi"), zip);

        var preview = await inspector.InspectAsync(install, zip, subChoiceId: "2_Mild");
        Assert.Equal(ModPackageKind.BepInExPlugin, preview.DetectedKind);
        Assert.Equal(2, preview.SubChoices.Count);
        Assert.Equal("2_Mild", preview.SelectedSubChoiceId);

        var record = await installer.InstallAsync(install, preview, stateDir.Path);
        var dllPath = Path.Combine(gameDir.Path, @"BepInEx\plugins\CoolMod\CoolMod.dll");
        Assert.True(File.Exists(dllPath));
        Assert.Equal("mild", File.ReadAllText(dllPath));

        await installer.UninstallAsync(install, record);
        Assert.False(File.Exists(dllPath));
    }

    [Fact]
    public async Task UnwrapsNestedSkinZipCleanly()
    {
        using var gameDir = new TempDir();
        using var userDir = new TempDir();
        using var stateDir = new TempDir();
        using var pkgDir = new TempDir();

        var (install, _, _, _, inspector, installer) = Setup(gameDir, userDir, stateDir);

        pkgDir.CreateFile(@"skinpkg\Wrapper\skins\MySkin\skin.json", "{}");
        pkgDir.CreateFile(@"skinpkg\Wrapper\skins\MySkin\theme.uss", "/* uss */");
        var zip = Path.Combine(pkgDir.Path, "MySkin.zip");
        ZipFile.CreateFromDirectory(Path.Combine(pkgDir.Path, "skinpkg"), zip);

        var preview = await inspector.InspectAsync(install, zip);
        Assert.Equal(ModPackageKind.Skin, preview.DetectedKind);
        Assert.EndsWith(Path.Combine("skins", "MySkin"), preview.TargetDirectory);

        await installer.InstallAsync(install, preview, stateDir.Path);
        Assert.True(File.Exists(Path.Combine(userDir.Path, @"skins\MySkin\skin.json")));
    }

    [Fact]
    public async Task ProtectsLargerExistingGraphicsConfigFromPartialOverwrite()
    {
        using var gameDir = new TempDir();
        using var userDir = new TempDir();
        using var stateDir = new TempDir();
        using var pkgDir = new TempDir();

        var (install, _, _, _, inspector, installer) = Setup(gameDir, userDir, stateDir);

        var bigConfig = new string('a', 5000);
        userDir.CreateFile(@"graphics\faces\config.xml", bigConfig);

        pkgDir.CreateFile(@"faces\config.xml", "<record/>");
        pkgDir.CreateFile(@"faces\12345.png", "png");
        var zip = Path.Combine(pkgDir.Path, "faces.zip");
        ZipFile.CreateFromDirectory(Path.Combine(pkgDir.Path, "faces"), zip);

        var preview = await inspector.InspectAsync(install, zip);
        Assert.Equal(ModPackageKind.GraphicsPack, preview.DetectedKind);
        Assert.EndsWith("faces_addon", preview.TargetDirectory);
        Assert.NotEmpty(preview.Warnings);

        await installer.InstallAsync(install, preview, stateDir.Path);
        Assert.Equal(bigConfig, File.ReadAllText(Path.Combine(userDir.Path, @"graphics\faces\config.xml")));
        Assert.True(File.Exists(Path.Combine(userDir.Path, @"graphics\faces_addon\12345.png")));
    }

    [Fact]
    public async Task InstallsEditorDataSkippingLegacyFoldersAndSupportsTacticsOverride()
    {
        using var gameDir = new TempDir();
        using var userDir = new TempDir();
        using var stateDir = new TempDir();
        using var pkgDir = new TempDir();

        var (install, _, _, _, inspector, installer) = Setup(gameDir, userDir, stateDir);

        pkgDir.CreateFile(@"pack\Realism.fmf", "new");
        pkgDir.CreateFile(@"pack\FMs Anteriores - Old FM\OldLeague.fmf", "old");
        var zip = Path.Combine(pkgDir.Path, "leagues.zip");
        ZipFile.CreateFromDirectory(Path.Combine(pkgDir.Path, "pack"), zip);

        var editorPreview = await inspector.InspectAsync(install, zip);
        Assert.Equal(ModPackageKind.EditorData, editorPreview.DetectedKind);
        Assert.Equal(1, editorPreview.FileCount);

        await installer.InstallAsync(install, editorPreview, stateDir.Path);
        Assert.True(File.Exists(Path.Combine(userDir.Path, @"editor data\Realism.fmf")));
        Assert.False(File.Exists(Path.Combine(userDir.Path, @"editor data\OldLeague.fmf")));

        var tacticsPreview = await inspector.InspectAsync(install, zip, subChoiceId: "tactics");
        Assert.Equal(ModPackageKind.Tactics, tacticsPreview.DetectedKind);
        await installer.InstallAsync(install, tacticsPreview, stateDir.Path);
        Assert.True(File.Exists(Path.Combine(userDir.Path, @"tactics\Realism.fmf")));
    }

    [Fact]
    public async Task CoreFileModBacksUpAndRestoresExactVanillaBytesOnUninstall()
    {
        using var gameDir = new TempDir();
        using var userDir = new TempDir();
        using var stateDir = new TempDir();
        using var pkgDir = new TempDir();

        var (install, _, _, _, inspector, installer) = Setup(gameDir, userDir, stateDir);

        var simatchMod = pkgDir.CreateFile("simatch.fmf", "modded-simatch");
        var preview = await inspector.InspectAsync(install, simatchMod);
        Assert.Equal(ModPackageKind.CoreFileMod, preview.DetectedKind);
        Assert.True(preview.WillBackupVanilla);

        var record = await installer.InstallAsync(install, preview, stateDir.Path);
        var target = Path.Combine(gameDir.Path, @"shared\data\simatch.fmf");
        Assert.Equal("modded-simatch", File.ReadAllText(target));

        await installer.UninstallAsync(install, record);
        Assert.Equal("vanilla-simatch", File.ReadAllText(target));
    }

    [Fact]
    public async Task RoutesRealNamesFixThroughUniversalInstaller()
    {
        using var gameDir = new TempDir();
        using var userDir = new TempDir();
        using var stateDir = new TempDir();
        using var pkgDir = new TempDir();

        var (install, _, _, _, inspector, installer) = Setup(gameDir, userDir, stateDir);

        pkgDir.CreateFile(@"rnf\FM27 Fix by FMScout.lnc", "fix");
        pkgDir.CreateFile(@"rnf\FM27 Club Names by FMScout.lnc", "clubs");
        var zip = Path.Combine(pkgDir.Path, "rnf.zip");
        ZipFile.CreateFromDirectory(Path.Combine(pkgDir.Path, "rnf"), zip);

        var preview = await inspector.InspectAsync(install, zip);
        Assert.Equal(ModPackageKind.RealNamesFix, preview.DetectedKind);

        await installer.InstallAsync(install, preview, stateDir.Path);
        Assert.False(File.Exists(Path.Combine(gameDir.Path, @"shared\data\database\db\2700\lnc\all\fake.lnc")));
        Assert.True(File.Exists(Path.Combine(gameDir.Path, @"shared\data\database\db\2700\lnc\all\FM27 Fix by FMScout.lnc")));
    }
}
