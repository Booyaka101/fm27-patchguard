using System.Net;
using System.Text;
using System.Text.Json;
using FM27PatchGuard.Core.Models;
using FM27PatchGuard.Core.Services;
using Xunit;

namespace FM27PatchGuard.Tests;

public sealed class LinuxProtonTests
{
    [Fact]
    public void ParseSteamLibraryFoldersVdf_PreservesPosixSlashesAndDeduplicates()
    {
        const string vdf = """
            "libraryfolders"
            {
                "0"
                {
                    "path"  "/home/deck/.local/share/Steam"
                }
                "1"
                {
                    "path"  "/run/media/mmcblk0p1/SteamLibrary"
                }
                "2"
                {
                    "path"  "/run/media/mmcblk0p1/SteamLibrary/"
                }
            }
            """;

        var libs = InstallDiscoveryService.ParseSteamLibraryFoldersVdf(vdf);
        Assert.Equal(2, libs.Count);
        Assert.Contains("/home/deck/.local/share/Steam", libs);
        Assert.Contains("/run/media/mmcblk0p1/SteamLibrary", libs);
        Assert.DoesNotContain(libs, p => p.Contains('\\'));
    }

    [Fact]
    public void GetLinuxSteamRoots_IncludesStandardSymlinkAndFlatpakPaths()
    {
        var roots = InstallDiscoveryService.GetLinuxSteamRoots("/home/deck");
        Assert.Equal(3, roots.Count);
        Assert.Contains(roots, r => r.Replace('\\', '/').EndsWith("/.local/share/Steam", StringComparison.Ordinal));
        Assert.Contains(roots, r => r.Replace('\\', '/').EndsWith("/.steam/steam", StringComparison.Ordinal));
        Assert.Contains(roots, r => r.Replace('\\', '/').EndsWith("/.var/app/com.valvesoftware.Steam/.local/share/Steam", StringComparison.Ordinal));
    }

    [Fact]
    public void DiscoverLinuxSteamInstallations_ResolvesAppIdLocalCompatdataAndUserData()
    {
        using var tmp = new TempDir();
        var steamRoot = tmp.FullPath("Steam");
        tmp.CreateFile("Steam/steamapps/appmanifest_4530370.acf", """
            "AppState"
            {
                "appid"         "4530370"
                "installdir"    "Football Manager 27"
            }
            """);
        tmp.CreateFile("Steam/steamapps/common/Football Manager 27/shared/data/database/db/2700/lnc/all/fake.lnc");
        tmp.CreateFile("Steam/steamapps/compatdata/4530370/pfx/user.reg", "");
        tmp.CreateFile("Steam/userdata/42/config/localconfig.vdf", "\"UserLocalConfigStore\" {}");

        var installs = new InstallDiscoveryService().DiscoverLinuxSteamInstallations([steamRoot]);
        var install = Assert.Single(installs);

        Assert.Equal(Storefront.Steam, install.Storefront);
        Assert.Equal("4530370", install.SteamAppId);
        Assert.Equal(Path.GetFullPath(steamRoot), install.SteamRootPath);
        Assert.True(install.IsProton);
        Assert.Equal(
            Path.Combine(steamRoot, "steamapps", "compatdata", "4530370", "pfx"),
            install.ProtonPrefixPath);
        Assert.Equal(
            Path.Combine(steamRoot, "steamapps", "compatdata", "4530370", "pfx", "drive_c", "users", "steamuser", "Documents", "Sports Interactive", "Football Manager 27"),
            install.UserDataPath);
    }

    [Fact]
    public void DiscoverLinuxSteamInstallations_FallsBackToPrimarySteamCompatdataForSdCardLibrary()
    {
        using var tmp = new TempDir();
        var primarySteam = tmp.FullPath("primary_steam");
        var sdCardLib = tmp.FullPath("sdcard_steamlib");
        var escapedSdPath = sdCardLib.Replace(@"\", @"\\");

        tmp.CreateFile("primary_steam/userdata/777/config/localconfig.vdf", "\"UserLocalConfigStore\" {}");
        tmp.CreateFile("primary_steam/steamapps/compatdata/4530370/pfx/user.reg", "");
        tmp.CreateFile("primary_steam/steamapps/libraryfolders.vdf", $$"""
            "libraryfolders"
            {
                "0"
                {
                    "path"  "{{primarySteam.Replace(@"\", @"\\")}}"
                }
                "1"
                {
                    "path"  "{{escapedSdPath}}"
                }
            }
            """);

        // Game and manifest live on microSD library without local compatdata.
        tmp.CreateFile("sdcard_steamlib/steamapps/appmanifest_4530370.acf", """
            "AppState"
            {
                "appid"         "4530370"
                "installdir"    "Football Manager 27"
            }
            """);
        tmp.CreateFile("sdcard_steamlib/steamapps/common/Football Manager 27/shared/data/database/db/2700/lnc/all/fake.lnc");

        var installs = new InstallDiscoveryService().DiscoverLinuxSteamInstallations([primarySteam]);
        var install = Assert.Single(installs);

        Assert.Equal("4530370", install.SteamAppId);
        Assert.Equal(Path.GetFullPath(primarySteam), install.SteamRootPath);
        Assert.True(install.IsProton);
        Assert.Equal(
            Path.Combine(primarySteam, "steamapps", "compatdata", "4530370", "pfx"),
            install.ProtonPrefixPath);
        Assert.StartsWith(install.ProtonPrefixPath!, install.UserDataPath);
    }

    [Fact]
    public void CacheService_AndCrashDoctorService_UseProtonPrefixPaths()
    {
        using var tmp = new TempDir();
        var pfx = tmp.FullPath("pfx");
        var game = tmp.FullPath("game");
        Directory.CreateDirectory(game);

        var cacheFile = tmp.CreateFile("pfx/drive_c/users/steamuser/AppData/Local/Sports Interactive/Football Manager 27/Caches/ui.cache", "0123456789");
        var playerLog = tmp.CreateFile("pfx/drive_c/users/steamuser/AppData/LocalLow/Sports Interactive/Football Manager 27/Player.log", "Crash!!!\nSIGSEGV in GameAssembly\n");

        var install = new GameInstallation
        {
            Storefront = Storefront.Steam,
            DisplayPath = game,
            ResolvedPath = game,
            UserDataPath = InstallDiscoveryService.GetProtonUserDataPath(pfx),
            IsWritable = true,
            IsLockedWindowsApps = false,
            DatabaseVersions = ["2700"],
            HasBepInEx = true,
            SteamAppId = "4530370",
            ProtonPrefixPath = pfx
        };

        var expectedCache = Path.GetDirectoryName(cacheFile)!;
        Assert.Equal(expectedCache, CacheService.GetCachePath(install));
        Assert.Equal(CacheService.GetDefaultCachePath(), CacheService.GetCachePath(null));

        var cacheSvc = new CacheService(new ProcessGuardService(() => []));
        var info = cacheSvc.InspectCache(install);
        Assert.True(info.Exists);
        Assert.Equal(1, info.FileCount);
        Assert.Equal(10, info.SizeBytes);

        var (deleted, freed) = cacheSvc.ClearCache(install);
        Assert.Equal(1, deleted);
        Assert.Equal(10, freed);

        Assert.Equal(playerLog, CrashDoctorService.GetPlayerLogPath(install));
        Assert.Equal(CrashDoctorService.GetDefaultPlayerLogPath(), CrashDoctorService.GetPlayerLogPath(null));

        var bepStatus = new BepInExStatus
        {
            Kind = BepInExKind.BepInEx6Il2Cpp,
            HasWinhttpDll = true,
            HasVersionDll = false,
            HasDoorstopConfig = true,
            LogOutputPath = Path.Combine(game, "BepInEx", "LogOutput.log"),
            HasLogOutput = false,
            Plugins = [],
            Issues = []
        };

        var report = new CrashDoctorService().Analyze(install, bepStatus);
        Assert.Equal(CrashSeverity.CrashDetected, report.Severity);
        Assert.Contains("Unity Player.log", report.AnalyzedSources);
    }

    [Fact]
    public void GameLauncherService_LinuxUsesXdgOpenSteamUriAndNeverMacOpen()
    {
        var launcher = new GameLauncherService(_ => { });
        var steamInstall = new GameInstallation
        {
            Storefront = Storefront.Steam,
            DisplayPath = "/home/deck/.local/share/Steam/steamapps/common/Football Manager 27",
            ResolvedPath = "/home/deck/.local/share/Steam/steamapps/common/Football Manager 27",
            UserDataPath = "/home/deck/Documents",
            IsWritable = true,
            IsLockedWindowsApps = false,
            DatabaseVersions = ["2700"],
            HasBepInEx = true,
            SteamAppId = "4530370",
            ProtonPrefixPath = "/home/deck/.local/share/Steam/steamapps/compatdata/4530370/pfx"
        };

        var target = launcher.ResolveLaunchTarget(steamInstall, isWindows: false, isLinux: true);
        Assert.Equal("xdg-open", target.FileName);
        Assert.Equal("steam://rungameid/4530370", target.Arguments);
        Assert.False(target.UseShellExecute);

        var noAppIdInstall = steamInstall with { SteamAppId = null, ResolvedPath = "/tmp/manual-fm27" };
        var fallbackTarget = launcher.ResolveLaunchTarget(noAppIdInstall, isWindows: false, isLinux: true);
        Assert.Equal("xdg-open", fallbackTarget.FileName);
        Assert.NotEqual("open", fallbackTarget.FileName);
    }

    [Theory]
    [InlineData(@"WINEDLLOVERRIDES=\""winhttp=n,b\"" %command%", true)]
    [InlineData(@"WINEDLLOVERRIDES=\""winhttp.dll=n,b\"" %command%", true)]
    [InlineData(@"WINEDLLOVERRIDES=\""winhttp=n\"" %command%", true)]
    [InlineData(@"WINEDLLOVERRIDES=winhttp=n,b %command%", true)]
    [InlineData(@"PROTON_LOG=1 WINEDLLOVERRIDES=\""dinput8=n,b;winhttp.dll=n,b\"" gamemoderun %command%", true)]
    [InlineData(@"FOO=1;WINEDLLOVERRIDES=\""winhttp=n,b\"" %command%", true)]
    [InlineData(@"WINEDLLOVERRIDES=\""winhttp=b,n\"" %command%", false)]
    [InlineData(@"WINEDLLOVERRIDES=\""dinput8=n,b\"" %command%", false)]
    [InlineData("", false)]
    public void BepInExService_ParsesLocalConfigVdfLaunchOptions(string launchOptionVdfEscaped, bool expected)
    {
        using var tmp = new TempDir();
        var steamRoot = tmp.FullPath("Steam");
        tmp.CreateFile("Steam/userdata/1001/config/localconfig.vdf", $$"""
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
                                "294100"
                                {
                                    "LaunchOptions" "WINEDLLOVERRIDES=\"winhttp=n,b\" %command%"
                                }
                                "4530370"
                                {
                                    "cloud"
                                    {
                                        "last_sync_state" "synchronized"
                                    }
                                    "LaunchOptions" "{{launchOptionVdfEscaped}}"
                                }
                            }
                        }
                    }
                }
            }
            """);

        var actual = BepInExService.CheckProtonWinhttpOverride(steamRoot, "4530370", protonPrefixPath: null);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void BepInExService_ChecksMultipleSteamUsersInLocalConfig()
    {
        using var tmp = new TempDir();
        var steamRoot = tmp.FullPath("Steam");
        tmp.CreateFile("Steam/userdata/1001/config/localconfig.vdf", """
            "UserLocalConfigStore" { "apps" { "4530370" { "LaunchOptions" "" } } }
            """);
        tmp.CreateFile("Steam/userdata/2002/config/localconfig.vdf", """
            "UserLocalConfigStore" { "apps" { "4530370" { "LaunchOptions" "WINEDLLOVERRIDES=\"winhttp=n,b\" %command%" } } }
            """);

        Assert.True(BepInExService.CheckProtonWinhttpOverride(steamRoot, "4530370", protonPrefixPath: null));
    }

    [Theory]
    [InlineData("[Software\\\\Wine\\\\DllOverrides] 1735500000\n\"winhttp\"=\"native,builtin\"\n", true)]
    [InlineData("[Software\\\\Wine\\\\DllOverrides]\n\"*winhttp\"=\"native\"\n", true)]
    [InlineData("[Software\\\\Wine\\\\DllOverrides]\n\"winhttp.dll\"=\"native,builtin\"\n", true)]
    [InlineData("[Software\\\\Wine\\\\AppDefaults\\\\fm.exe\\\\DllOverrides]\n\"winhttp\"=\"n,b\"\n", true)]
    [InlineData("[Software\\\\Wine\\\\DllOverrides]\n\"winhttp\"=\"builtin,native\"\n", false)]
    [InlineData("[Software\\\\Other]\n\"winhttp\"=\"native,builtin\"\n", false)]
    public void BepInExService_ParsesProtonUserRegDllOverrides(string userRegContent, bool expected)
    {
        using var tmp = new TempDir();
        var pfx = tmp.FullPath("pfx");
        tmp.CreateFile("pfx/user.reg", userRegContent);

        var actual = BepInExService.CheckProtonWinhttpOverride(steamRoot: null, appId: "4530370", protonPrefixPath: pfx);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void BepInExService_InspectEmitsAndClearsMissingProtonOverrideWarning()
    {
        using var tmp = new TempDir();
        var steamRoot = tmp.FullPath("Steam");
        tmp.CreateFile("Steam/steamapps/appmanifest_4530370.acf", """
            "AppState" { "appid" "4530370" "installdir" "Football Manager 27" }
            """);
        tmp.CreateFile("Steam/steamapps/common/Football Manager 27/shared/data/database/db/2700/lnc/all/fake.lnc");
        tmp.CreateFile("Steam/steamapps/common/Football Manager 27/winhttp.dll");
        tmp.CreateFile("Steam/steamapps/common/Football Manager 27/doorstop_config.ini");
        tmp.CreateFile("Steam/steamapps/common/Football Manager 27/BepInEx/core/BepInEx.Unity.IL2CPP.dll");
        tmp.CreateFile("Steam/steamapps/compatdata/4530370/pfx/user.reg", "[Software\\\\Wine\\\\DllOverrides]\n");
        var localConfig = tmp.CreateFile("Steam/userdata/1234/config/localconfig.vdf", """
            "UserLocalConfigStore" { "apps" { "4530370" { "LaunchOptions" "" } } }
            """);

        var install = Assert.Single(new InstallDiscoveryService().DiscoverLinuxSteamInstallations([steamRoot]));
        var bepSvc = new BepInExService(new ProcessGuardService(() => []));

        var before = bepSvc.Inspect(install);
        var issue = Assert.Single(before.Issues, i => i.Code == "BEPINEX_PROTON_MISSING_OVERRIDE");
        Assert.Equal(IssueSeverity.Warning, issue.Severity);
        Assert.Equal(
            "In Steam -> Football Manager 27 -> Properties -> General -> Launch Options, set: WINEDLLOVERRIDES=\"winhttp=n,b\" %command%",
            issue.FixHint);

        File.WriteAllText(localConfig, """
            "UserLocalConfigStore" { "apps" { "4530370" { "LaunchOptions" "WINEDLLOVERRIDES=\"winhttp=n,b\" %command%" } } }
            """);

        var after = bepSvc.Inspect(install);
        Assert.DoesNotContain(after.Issues, i => i.Code == "BEPINEX_PROTON_MISSING_OVERRIDE");
    }

    [Fact]
    public async Task ModCatalogService_SelectsWinX64BepInExAndWindowsPluginsForProtonInstall()
    {
        using var tmp = new TempDir();
        var pfx = tmp.FullPath("pfx");
        var game = tmp.FullPath("game");
        Directory.CreateDirectory(Path.Combine(game, "shared", "data", "database", "db", "2700", "lnc", "all"));
        Directory.CreateDirectory(pfx);

        var protonInstall = new GameInstallation
        {
            Storefront = Storefront.Steam,
            DisplayPath = game,
            ResolvedPath = game,
            UserDataPath = InstallDiscoveryService.GetProtonUserDataPath(pfx),
            IsWritable = true,
            IsLockedWindowsApps = false,
            DatabaseVersions = ["2700"],
            HasBepInEx = false,
            SteamAppId = "4530370",
            ProtonPrefixPath = pfx
        };

        var state = new PatchGuardInstallState
        {
            InstallId = FileOperations.ComputeInstallId(game),
            ResolvedPath = game
        };

        var bepStatus = new BepInExStatus
        {
            Kind = BepInExKind.NotInstalled,
            HasWinhttpDll = false,
            HasVersionDll = false,
            HasDoorstopConfig = false,
            LogOutputPath = "",
            HasLogOutput = false,
            Plugins = [],
            Issues = []
        };

        var handler = new StubHttpHandler(req =>
        {
            var url = req.RequestUri!.ToString();
            if (url.Contains("bepinex_be"))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        """<a href="/projects/bepinex_be/795/BepInEx-Unity.IL2CPP-osx-arm64-6.0.0-be.795.zip">mac</a><a href="/projects/bepinex_be/795/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.795.zip">win</a>""")
                };
            }
            if (url.Contains("fm27-engine-tuner"))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        """[{"tag_name":"v2.3.3","draft":false,"prerelease":false,"html_url":"https://example/r","assets":[{"name":"FM27EngineTuner-v2.3.3-macos-arm64.zip","browser_download_url":"https://dl.example/tuner-mac.zip","size":1234},{"name":"FM27EngineTuner-v2.3.3-win64.zip","browser_download_url":"https://dl.example/tuner-win.zip","size":1234}]}]""",
                        Encoding.UTF8,
                        "application/json")
                };
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        using var http = new HttpClient(handler);
        var catalog = new ModCatalogService(http, cacheDir: tmp.FullPath("cache"), remoteCatalogUrl: "https://offline.example/catalog.json");
        var statuses = await catalog.CheckCatalogAsync(protonInstall, state, bepStatus, forceRefresh: true);

        var bep = statuses.Single(s => s.Entry.Id == "bepinex-6-il2cpp");
        Assert.Contains("win-x64", bep.Release.FileName, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("osx-arm64", bep.Release.DownloadUrl, StringComparison.OrdinalIgnoreCase);

        var tuner = statuses.Single(s => s.Entry.Id == "fm27-engine-tuner");
        Assert.Equal("FM27EngineTuner-v2.3.3-win64.zip", tuner.Release.FileName);
    }

    [Theory]
    [InlineData(false, true, CatalogDeliveryKind.ManagedArchive)]
    [InlineData(true, true, CatalogDeliveryKind.ExternalInstaller)]
    [InlineData(false, false, CatalogDeliveryKind.ExternalInstaller)]
    [InlineData(true, false, CatalogDeliveryKind.ExternalInstaller)]
    public void ModCatalogService_ResolveEffectiveDelivery_HonorsProtonOverride(
        bool isProton,
        bool isMacOS,
        CatalogDeliveryKind expected)
    {
        var entry = new CatalogModEntry
        {
            Id = "sample-mod",
            Name = "Sample Mod",
            Author = "test",
            Category = "Plugin",
            Description = "test",
            SourceKind = CatalogSourceKind.DirectUrl,
            DeliveryKind = CatalogDeliveryKind.ExternalInstaller,
            MacDeliveryManagedOverride = true
        };

        Assert.Equal(expected, ModCatalogService.ResolveEffectiveDelivery(entry, isProton, isMacOS));
    }

    [Fact]
    public void AppUpdateService_PicksLinuxTarGzAndUsesDynamicAssemblyVersionInUserAgent()
    {
        const string releaseJson = """
            {
                "tag_name": "v1.2.0",
                "assets": [
                    {"name": "FM27PatchGuard-Setup-win-x64.exe", "browser_download_url": "https://dl.example/win-setup.exe"},
                    {"name": "FM27PatchGuard-win-x64.zip", "browser_download_url": "https://dl.example/win.zip"},
                    {"name": "FM27PatchGuard-osx-arm64.dmg", "browser_download_url": "https://dl.example/mac.dmg"},
                    {"name": "FM27PatchGuard-linux-x64.tar.gz", "browser_download_url": "https://dl.example/linux.tar.gz"},
                    {"name": "SHA256SUMS.txt", "browser_download_url": "https://dl.example/SHA256SUMS.txt"}
                ]
            }
            """;

        using var doc = JsonDocument.Parse(releaseJson);
        var (url, assetName, checksums) = AppUpdateService.PickReleaseAssets(doc.RootElement, "linux-x64");
        Assert.Equal("https://dl.example/linux.tar.gz", url);
        Assert.Equal("FM27PatchGuard-linux-x64.tar.gz", assetName);
        Assert.Equal("https://dl.example/SHA256SUMS.txt", checksums);

        using var client = AppUpdateService.CreateDefaultClient();
        var expectedVersion = AppUpdateService.GetCurrentAssemblyVersion();
        Assert.NotEqual("1.0.0", expectedVersion);
        Assert.Contains(client.DefaultRequestHeaders.UserAgent, ua =>
            ua.Product?.Name == "FM27PatchGuard" && ua.Product?.Version == expectedVersion);
    }

    [Fact]
    public void ProcessGuardService_LiveQueryReturnsDistinctPidsWithoutThrowing()
    {
        var guard = new ProcessGuardService();
        _ = guard.IsGameRunning(out var pids);
        Assert.Equal(pids.Length, pids.Distinct().Count());
    }

    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }
}
