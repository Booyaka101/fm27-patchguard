using FM27PatchGuard.Core.Models;
using Xunit;
using FM27PatchGuard.Core.Services;

namespace FM27PatchGuard.Tests;

public sealed class ProfileAndLauncherTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"fm27-pg-prof-{Guid.NewGuid():N}");

    public ProfileAndLauncherTests()
    {
        Directory.CreateDirectory(_tempRoot);
    }

    [Fact]
    public async Task ProfileService_CapturesSwitchesAndDeletesProfiles()
    {
        var install = CreateInstall();
        var pluginA = Path.Combine(install.ResolvedPath, "BepInEx", "plugins", "PluginA");
        Directory.CreateDirectory(pluginA);
        File.WriteAllText(Path.Combine(pluginA, "PluginA.dll"), "a");

        var editorFile = Path.Combine(install.UserDataPath, "editor data", "England.fmf");
        Directory.CreateDirectory(Path.GetDirectoryName(editorFile)!);
        File.WriteAllText(editorFile, "fmf");

        var skinDir = Path.Combine(install.UserDataPath, "skins", "Heffem");
        Directory.CreateDirectory(skinDir);
        File.WriteAllText(Path.Combine(skinDir, "skin.json"), "{}");

        var guard = new ProcessGuardService(() => []);
        var stateStore = new StateStore(Path.Combine(_tempRoot, "state"));
        var profiles = new ProfileService(guard, new BepInExService(guard), new EditorDataService(guard), stateStore);

        var main = await profiles.CaptureCurrentProfileAsync(install, "Main Save");
        Assert.Equal(["PluginA"], main.EnabledPlugins);
        Assert.Equal(["England.fmf"], main.EnabledEditorData);
        Assert.Equal(["Heffem"], main.EnabledSkins);

        await profiles.CreateVanillaProfileAsync(install);

        var toVanilla = await profiles.ApplyProfileAsync(install, ProfileService.VanillaProfileName);
        Assert.Equal(1, toVanilla.PluginsChanged);
        Assert.Equal(1, toVanilla.EditorFilesChanged);
        Assert.Equal(1, toVanilla.SkinsChanged);
        Assert.False(Directory.Exists(pluginA));
        Assert.False(File.Exists(editorFile));
        Assert.False(Directory.Exists(skinDir));

        var backToMain = await profiles.ApplyProfileAsync(install, "Main Save");
        Assert.Equal(1, backToMain.PluginsChanged);
        Assert.Equal(1, backToMain.EditorFilesChanged);
        Assert.Equal(1, backToMain.SkinsChanged);
        Assert.True(Directory.Exists(pluginA));
        Assert.True(File.Exists(editorFile));
        Assert.True(Directory.Exists(skinDir));

        await profiles.DeleteProfileAsync(install, ProfileService.VanillaProfileName);
        var state = await stateStore.GetOrCreateInstallStateAsync(install);
        Assert.Single(state.Profiles);
    }

    [Fact]
    public void GameLauncherService_ResolvesGamePassAndSteamTargets()
    {
        var launcher = new GameLauncherService(_ => { });

        var gpDir = Path.Combine(_tempRoot, "SportsInteractive.FootballManager27_0.9.2701.0_x64__5w3tn6tb6stnm");
        Directory.CreateDirectory(gpDir);
        File.WriteAllText(
            Path.Combine(gpDir, "MicrosoftGame.config"),
            """<Game><Identity Name="SportsInteractive.FootballManager27" Version="0.9.2701.0"/><ExecutableList><Executable Name="fm.exe" Id="App"/></ExecutableList></Game>""");

        var gpInstall = new GameInstallation
        {
            Storefront = Storefront.XboxGamePass,
            DisplayPath = gpDir,
            ResolvedPath = gpDir,
            UserDataPath = _tempRoot,
            IsWritable = true,
            IsLockedWindowsApps = false,
            DatabaseVersions = ["2700"],
            HasBepInEx = false
        };

        var gpTarget = launcher.ResolveLaunchTarget(gpInstall);
        if (OperatingSystem.IsWindows())
        {
            Assert.Equal("explorer.exe", gpTarget.FileName);
            Assert.Contains("SportsInteractive.FootballManager27_5w3tn6tb6stnm!App", gpTarget.Arguments);
        }

        var steamApps = Path.Combine(_tempRoot, "steamapps");
        var steamGame = Path.Combine(steamApps, "common", "Football Manager 27");
        Directory.CreateDirectory(steamGame);
        File.WriteAllText(
            Path.Combine(steamApps, "appmanifest_3551340.acf"),
            "\"AppState\" { \"appid\" \"3551340\" \"installdir\" \"Football Manager 27\" }");

        var steamInstall = gpInstall with
        {
            Storefront = Storefront.Steam,
            DisplayPath = steamGame,
            ResolvedPath = steamGame
        };

        var steamTarget = launcher.ResolveLaunchTarget(steamInstall);
        if (OperatingSystem.IsWindows())
            Assert.Equal("steam://rungameid/3551340", steamTarget.FileName);
    }

    private GameInstallation CreateInstall()
    {
        var game = Path.Combine(_tempRoot, "game");
        var user = Path.Combine(_tempRoot, "user");
        Directory.CreateDirectory(Path.Combine(game, "shared", "data", "database", "db", "2700", "lnc", "all"));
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

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, recursive: true);
    }
}
