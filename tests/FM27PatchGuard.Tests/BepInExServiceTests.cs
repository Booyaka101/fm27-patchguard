using FM27PatchGuard.Core.Models;
using FM27PatchGuard.Core.Services;
using Xunit;

namespace FM27PatchGuard.Tests;

public sealed class BepInExServiceTests
{
    private static GameInstallation MakeInstall(TempDir dir)
    {
        dir.CreateFile(@"shared\data\database\db\2700\lnc\all\fake.lnc");
        return new InstallDiscoveryService().InspectPath(dir.Path, Storefront.Steam)!;
    }

    [Fact]
    public void DetectsBepInEx6Il2CppConflictsAndLogHealth()
    {
        using var dir = new TempDir();
        dir.CreateFile(@"winhttp.dll");
        dir.CreateFile(@"version.dll");
        dir.CreateFile(@"doorstop_config.ini");
        dir.CreateFile(@"BepInEx\core\BepInEx.Unity.IL2CPP.dll");
        dir.CreateFile(@"BepInEx\plugins\FM27EngineTuner\FM27EngineTuner.dll");
        dir.CreateFile(@"BepInEx\plugins\FM27EngineTuner\FM27EngineTuner.log", "[INFO] Hook installed on GAME_MATCH_BUILDER");
        dir.CreateFile(@"BepInEx\plugins\RealFootball\realfootball_native.dll");
        dir.CreateFile(@"BepInEx\plugins\HeffemSkin.dll");
        dir.CreateFile(@"BepInEx\LogOutput.log", """
            [Info   :   BepInEx] Loading [FM27 Engine Tuner 2.3.3]
            [Info   :   BepInEx] Loading [Heffem Skin 2.0.21]
            [Error  :Heffem Skin] Something went wrong
            """);

        var svc = new BepInExService(new ProcessGuardService());
        var status = svc.Inspect(MakeInstall(dir));

        Assert.Equal(BepInExKind.BepInEx6Il2Cpp, status.Kind);
        Assert.Contains(status.Issues, i => i.Code == "BEPINEX_DUPLICATE_HOOK");
        Assert.Contains(status.Issues, i => i.Code == "PLUGIN_CONFLICT_ENGINE");
        Assert.Contains(status.Issues, i => i.Code == "PLUGIN_LOG_ERROR");

        var heffem = status.Plugins.Single(p => p.Name == "HeffemSkin.dll");
        Assert.Equal(LogHealth.Error, heffem.LogHealth);

        var tuner = status.Plugins.Single(p => p.Name == "FM27EngineTuner");
        Assert.Equal(LogHealth.Healthy, tuner.LogHealth);
    }

    [Fact]
    public void TogglePluginMovesFolderAndSingleDllNonDestructively()
    {
        using var dir = new TempDir();
        dir.CreateFile(@"BepInEx\core\BepInEx.Unity.IL2CPP.dll");
        dir.CreateFile(@"BepInEx\plugins\MyMod\MyMod.dll");
        dir.CreateFile(@"BepInEx\plugins\Standalone.dll");

        var install = MakeInstall(dir);
        var svc = new BepInExService(new ProcessGuardService(() => []));

        var initial = svc.Inspect(install);
        var folderMod = initial.Plugins.Single(p => p.Name == "MyMod");
        var dllMod = initial.Plugins.Single(p => p.Name == "Standalone.dll");

        var disabledFolder = svc.SetPluginEnabled(install, folderMod, false);
        var disabledDll = svc.SetPluginEnabled(install, dllMod, false);

        Assert.False(disabledFolder.IsEnabled);
        Assert.False(disabledDll.IsEnabled);
        Assert.Contains("plugins_disabled", disabledFolder.FullPath);
        Assert.True(File.Exists(disabledDll.FullPath));

        var reenabledFolder = svc.SetPluginEnabled(install, disabledFolder, true);
        Assert.True(reenabledFolder.IsEnabled);
        Assert.True(Directory.Exists(reenabledFolder.FullPath));
    }

    [Fact]
    public void DetectsIncompatibleBepInEx5Mono()
    {
        using var dir = new TempDir();
        dir.CreateFile(@"BepInEx\core\BepInEx.dll");

        var svc = new BepInExService(new ProcessGuardService());
        var status = svc.Inspect(MakeInstall(dir));

        Assert.Equal(BepInExKind.BepInEx5OrMono, status.Kind);
        Assert.Contains(status.Issues, i => i.Code == "BEPINEX_WRONG_EDITION");
    }

    [Fact]
    public void DetectsOrphanPluginsWithoutBepInExCore()
    {
        using var dir = new TempDir();
        dir.CreateFile(@"BepInEx\plugins\FM27EngineTuner\FM27EngineTuner.dll");

        var svc = new BepInExService(new ProcessGuardService());
        var status = svc.Inspect(MakeInstall(dir));

        Assert.Equal(BepInExKind.NotInstalled, status.Kind);
        var orphan = Assert.Single(status.Issues, i => i.Code == "BEPINEX_ORPHAN_PLUGINS");
        Assert.Contains(Path.Combine("BepInEx", "plugins"), orphan.Detail);
    }

    [Fact]
    public void MissingDoorstopMessageUsesPlatformDirectorySeparator()
    {
        using var dir = new TempDir();
        dir.CreateFile(@"BepInEx\core\BepInEx.Unity.IL2CPP.dll");

        var svc = new BepInExService(new ProcessGuardService());
        var status = svc.Inspect(MakeInstall(dir));

        var missing = Assert.Single(status.Issues, i => i.Code == "BEPINEX_MISSING_DOORSTOP_CFG");
        Assert.Contains(Path.Combine("BepInEx", "core"), missing.Detail);
    }
}
