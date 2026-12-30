using FM27PatchGuard.App;
using FM27PatchGuard.Core.Services;
using Xunit;

namespace FM27PatchGuard.Tests;

public sealed class CliRunnerTests
{
    [Fact]
    public void IsCliInvocation_RecognizesSupportedCommands()
    {
        Assert.True(CliCommandRunner.IsCliInvocation(["status"]));
        Assert.True(CliCommandRunner.IsCliInvocation(["db-diff"]));
        Assert.True(CliCommandRunner.IsCliInvocation(["audit-graphics"]));
        Assert.True(CliCommandRunner.IsCliInvocation(["--verify-live"]));
        Assert.True(CliCommandRunner.IsCliInvocation(["--help"]));
        Assert.False(CliCommandRunner.IsCliInvocation([]));
        Assert.False(CliCommandRunner.IsCliInvocation(["--minimized"]));
    }

    [Fact]
    public async Task HelpCommand_PrintsDynamicAssemblyVersionAndReturnsZero()
    {
        using var sw = new StringWriter();
        var exitCode = await CliCommandRunner.RunAsync(["--help"], sw);
        var output = sw.ToString();
        var expectedVersion = CliCommandRunner.GetCliVersion();

        Assert.Equal(0, exitCode);
        Assert.NotEqual("1.0.0", expectedVersion);
        Assert.Contains($"FM27 PatchGuard CLI (v{expectedVersion})", output);
        Assert.Contains("db-diff", output);
    }

    [Fact]
    public async Task StatusCommand_ReportsProtonUserDataAndMissingOverrideWarning()
    {
        using var tmp = new TempDir();
        var steamRoot = tmp.FullPath("Steam");
        var gameDir = Path.Combine(steamRoot, "steamapps", "common", "Football Manager 27");

        tmp.CreateFile("Steam/steamapps/appmanifest_4530370.acf", """
            "AppState"
            {
                "appid"         "4530370"
                "installdir"    "Football Manager 27"
            }
            """);
        tmp.CreateFile("Steam/steamapps/common/Football Manager 27/shared/data/database/db/2700/lnc/all/fake.lnc");
        tmp.CreateFile("Steam/steamapps/common/Football Manager 27/winhttp.dll");
        tmp.CreateFile("Steam/steamapps/common/Football Manager 27/doorstop_config.ini");
        tmp.CreateFile("Steam/steamapps/common/Football Manager 27/BepInEx/core/BepInEx.Unity.IL2CPP.dll");
        tmp.CreateFile("Steam/steamapps/compatdata/4530370/pfx/drive_c/users/steamuser/Documents/Sports Interactive/Football Manager 27/games/career.fm");
        tmp.CreateFile("Steam/steamapps/compatdata/4530370/pfx/drive_c/users/steamuser/AppData/Local/Sports Interactive/Football Manager 27/Caches/ui.dat", "123456");
        tmp.CreateFile("Steam/userdata/123456/config/localconfig.vdf", """
            "UserLocalConfigStore"
            {
                "Software"
                {
                    "Valve"
                    {
                        "Steam"
                        {
                            "apps"
                            {
                                "4530370"
                                {
                                    "LaunchOptions" ""
                                }
                            }
                        }
                    }
                }
            }
            """);

        var discovery = new InstallDiscoveryService();
        var installs = discovery.DiscoverLinuxSteamInstallations([steamRoot]);
        var install = Assert.Single(installs);
        Assert.Equal(Path.GetFullPath(gameDir), install.ResolvedPath);

        using var sw = new StringWriter();
        var stateStore = new StateStore(tmp.FullPath("state"));
        var exitCode = await CliCommandRunner.RunAsync(["status"], sw, installs, stateStore);
        var output = sw.ToString();

        Assert.Equal(0, exitCode);
        Assert.Contains("compatdata", output, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Sports Interactive", output);
        Assert.Contains("BEPINEX_PROTON_MISSING_OVERRIDE", output);
        Assert.Contains("WINEDLLOVERRIDES=\"winhttp=n,b\" %command%", output);
        Assert.Contains("FM27 Cache: 6 B (1 files)", output);
    }
}
