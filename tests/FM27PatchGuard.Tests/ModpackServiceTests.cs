using FM27PatchGuard.Core.Models;
using FM27PatchGuard.Core.Services;
using Xunit;

namespace FM27PatchGuard.Tests;

public sealed class ModpackServiceTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"fm27-pg-pack-{Guid.NewGuid():N}");

    public ModpackServiceTests()
    {
        Directory.CreateDirectory(_tempRoot);
    }

    [Fact]
    public async Task ExportInspectAndApply_TransfersOverridesAndProfile()
    {
        var host = CreateInstall("host");
        var friend = CreateInstall("friend");

        WriteCfg(host, "sample.cfg", "true", "2.0");
        WriteCfg(friend, "sample.cfg", "false", "1.0");
        WriteFootCa(host, "full", "human_club");
        WriteFootCa(friend, "mild", "global");

        var hostPlugin = Path.Combine(host.ResolvedPath, "BepInEx", "plugins", "FM27EngineTuner");
        var friendPlugin = Path.Combine(friend.ResolvedPath, "BepInEx", "plugins", "FM27EngineTuner");
        Directory.CreateDirectory(hostPlugin);
        Directory.CreateDirectory(friendPlugin);
        File.WriteAllText(Path.Combine(hostPlugin, "FM27EngineTuner.dll"), "x");
        File.WriteAllText(Path.Combine(friendPlugin, "FM27EngineTuner.dll"), "x");

        var guard = new ProcessGuardService(() => []);
        var stateStore = new StateStore(Path.Combine(_tempRoot, "state"));
        var bepSvc = new BepInExService(guard);
        var editorSvc = new EditorDataService(guard);
        var profileSvc = new ProfileService(guard, bepSvc, editorSvc, stateStore);
        var pluginConfig = new PluginConfigService();
        var studio = new BepInExConfigStudioService();
        var modpackSvc = new ModpackService();

        var hostState = await stateStore.GetOrCreateInstallStateAsync(host);
        var hostBep = bepSvc.Inspect(host);
        var packPath = Path.Combine(_tempRoot, "coop.patchguard.json");

        var exported = await modpackSvc.ExportAsync(
            host, "Co-op Stack", "Christo", "Shared setup", packPath,
            hostState, hostBep, profileSvc, pluginConfig, studio);

        Assert.Equal("Co-op Stack", exported.Name);
        Assert.NotNull(exported.FootCaFree);
        Assert.Equal("full", exported.FootCaFree.Mode);
        Assert.True(exported.BepInExConfigOverrides.ContainsKey("sample.cfg"));

        var friendState = await stateStore.GetOrCreateInstallStateAsync(friend);
        var friendBep = bepSvc.Inspect(friend);
        var preview = await modpackSvc.InspectImportAsync(friend, packPath, friendState, friendBep);

        Assert.Empty(preview.CatalogModsToInstall);
        Assert.True(preview.ConfigOverrideCount >= 2);

        var inspector = new ModPackageInspector();
        var installer = new ModInstallerService(guard, inspector, new RealNamesFixService(guard, new BackupService(guard)), stateStore);
        var result = await modpackSvc.ApplyImportAsync(
            friend, preview, new ModCatalogService(), inspector, installer,
            profileSvc, pluginConfig, studio, stateStore);

        Assert.True(result.ProfileApplied);
        Assert.Equal("full", pluginConfig.ReadFootCaFreeConfig(friend).Mode);
        Assert.Equal("human_club", pluginConfig.ReadFootCaFreeConfig(friend).Scope);
        var friendCfg = studio.ParseFile(Path.Combine(friend.ResolvedPath, "BepInEx", "config", "sample.cfg"));
        Assert.Equal("2.0", friendCfg.Entries[1].Value);
    }

    private GameInstallation CreateInstall(string name)
    {
        var game = Path.Combine(_tempRoot, name, "game");
        var user = Path.Combine(_tempRoot, name, "user");
        Directory.CreateDirectory(Path.Combine(game, "BepInEx", "config"));
        Directory.CreateDirectory(Path.Combine(game, "BepInEx", "plugins"));
        Directory.CreateDirectory(user);
        return new GameInstallation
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
    }

    private static void WriteCfg(GameInstallation install, string name, string enabled, string scale)
    {
        var path = Path.Combine(install.ResolvedPath, "BepInEx", "config", name);
        File.WriteAllText(path, $"""
            ## Settings file was created by plugin Sample v1.0
            [General]
            # Setting type: Boolean
            # Default value: true
            Enabled = {enabled}
            # Setting type: Single
            # Default value: 1.0
            Scale = {scale}
            """);
    }

    private static void WriteFootCa(GameInstallation install, string mode, string scope)
    {
        var dir = Path.Combine(install.ResolvedPath, "BepInEx", "plugins", "FM27FootCaFree");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "foot_ca_free.cfg"), $"mode {mode}\nscope {scope}\n");
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, recursive: true);
    }
}
