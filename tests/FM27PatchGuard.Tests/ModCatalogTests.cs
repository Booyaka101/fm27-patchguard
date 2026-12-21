using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using FM27PatchGuard.Core.Models;
using FM27PatchGuard.Core.Services;
using Xunit;

namespace FM27PatchGuard.Tests;

public sealed class ModCatalogTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"fm27-pg-cat-{Guid.NewGuid():N}");

    public ModCatalogTests()
    {
        Directory.CreateDirectory(_tempRoot);
    }

    [Fact]
    public void EmbeddedCatalog_LoadsAll23CuratedEntries()
    {
        var catalog = ModCatalogService.CuratedCatalog;
        Assert.Equal(23, catalog.Count);
        Assert.Contains(catalog, e => e.Id == "fm27-ego");
        Assert.Contains(catalog, e => e.Id == "fm27-view-exporter");
        Assert.Contains(catalog, e => e.Id == "sortitoutsi-cutout-faces");
        Assert.Contains(catalog, e => e.Id == "daveincid-realism");
        Assert.Equal(
            BuildFingerprintService.PortraitsBundleRelativePath,
            catalog.Single(e => e.Id == "fm27-photorealistic-faces").CoreFileMatchRelativePath);
    }

    [Fact]
    public void VersionComparer_OrdersSemanticAndBepInExBuilds()
    {
        Assert.True(VersionComparer.Compare("v1.2.0", "1.2.1") < 0);
        Assert.Equal(0, VersionComparer.Compare("v2.3.3", "2.3.3"));
        Assert.True(VersionComparer.Compare("2.4.0", "v2.3.9") > 0);
        Assert.True(VersionComparer.Compare("6.0.0-be.790", "6.0.0-be.794") < 0);
        Assert.Equal(0, VersionComparer.Compare("6.0.0-be.794", "6.0.0-be.794"));
    }

    [Fact]
    public async Task CheckCatalogAsync_DetectsAllInstalledPluginsSkinsAndMegapacks()
    {
        var install = CreateInstall();
        var state = new PatchGuardInstallState
        {
            InstallId = FileOperations.ComputeInstallId(install.ResolvedPath),
            ResolvedPath = install.ResolvedPath
        };

        var bepStatus = new BepInExStatus
        {
            Kind = BepInExKind.BepInEx6Il2Cpp,
            HasWinhttpDll = true,
            HasVersionDll = false,
            HasDoorstopConfig = true,
            LogOutputPath = Path.Combine(install.ResolvedPath, "BepInEx", "LogOutput.log"),
            HasLogOutput = true,
            DetectedLoaderVersion = "6.0.0-be.794",
            Plugins =
            [
                new PluginInfo { Name = "FM27EngineTuner", FullPath = "p1", IsEnabled = true, IsSingleDll = false, Version = "2.3.3" },
                new PluginInfo { Name = "FM27FootCaFree", FullPath = "p2", IsEnabled = true, IsSingleDll = false, Version = "1.2.1" },
                new PluginInfo { Name = "HeffemSkin.dll", FullPath = "p3", IsEnabled = true, IsSingleDll = true, Version = "2.0.21" }
            ],
            Issues = []
        };

        var rnStatus = new RealNamesStatus { IsApplied = true, RemainingLicensingFileCount = 0, RemainingLicensingFiles = [], InstalledFixFiles = ["fix.lnc"], Summary = "ok" };
        var packs = new[] { new GraphicsPackInfo { Name = "faces", FullPath = "g1", Category = "Faces", ConfigXmlCount = 1, InvalidXmlFiles = [], IsDoubleNested = false, HasCloudPlaceholders = false } };
        var editors = new[] { new EditorDataFileInfo { FileName = "Daveincid Realism.fmf", FullPath = "e1", IsEnabled = true, SizeBytes = 100 } };

        var handler = new StubHttpHandler(req =>
        {
            var url = req.RequestUri!.ToString();
            if (url.Contains("fm27-engine-tuner"))
                return JsonResponse("""[{"tag_name":"v2.3.3","draft":false,"prerelease":false,"html_url":"https://example/r","assets":[{"name":"FM27EngineTuner-v2.3.3-win64.zip","browser_download_url":"https://dl.example/tuner.zip","size":1234},{"name":"FM27EngineTuner-v2.3.3-macos-arm64.zip","browser_download_url":"https://dl.example/tuner-mac.zip","size":1234}]}]""");
            if (url.Contains("fm27-foot-ca-free"))
                return JsonResponse("""[{"tag_name":"v1.2.1","draft":false,"prerelease":false,"html_url":"https://example/r","assets":[{"name":"FM27FootCaFree-v1.2.1-all-in-one-win64.zip","browser_download_url":"https://dl.example/foot.zip","size":2345},{"name":"FM27FootCaFree-v1.2.1-macos-arm64.zip","browser_download_url":"https://dl.example/foot-mac.zip","size":2345}]}]""");
            if (url.Contains("heffem-mods"))
                return JsonResponse("""[{"tag_name":"skin-2.0.21","draft":false,"prerelease":false,"html_url":"https://example/r","assets":[{"name":"Heffem-Skin-Setup-2.0.21.exe","browser_download_url":"https://dl.example/heffem.exe","size":4000},{"name":"Heffem-Skin-Mac-2.0.21.zip","browser_download_url":"https://dl.example/heffem-mac.zip","size":4000}]}]""");
            if (url.Contains("bepinex_be"))
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""<a href="/projects/bepinex_be/795/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.795.zip">dl</a><a href="/projects/bepinex_be/795/BepInEx-Unity.IL2CPP-osx-arm64-6.0.0-be.795.zip">dl</a>""")
                };
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        using var http = new HttpClient(handler);
        var service = new ModCatalogService(http, cacheDir: Path.Combine(_tempRoot, "cache"), remoteCatalogUrl: "https://offline.example/catalog.json");

        var statuses = await service.CheckCatalogAsync(install, state, bepStatus, forceRefresh: true,
            realNamesStatus: rnStatus, graphicsPacks: packs, editorDataFiles: editors);

        var bep = statuses.Single(s => s.Entry.Id == "bepinex-6-il2cpp");
        Assert.Equal(CatalogInstallState.UpdateAvailable, bep.State);
        Assert.Equal("6.0.0-be.794", bep.InstalledVersion);

        Assert.Equal(CatalogInstallState.UpToDate, statuses.Single(s => s.Entry.Id == "fm27-engine-tuner").State);
        Assert.Equal(CatalogInstallState.UpToDate, statuses.Single(s => s.Entry.Id == "fm27-foot-ca-free").State);
        Assert.Equal(CatalogInstallState.UpToDate, statuses.Single(s => s.Entry.Id == "heffem-skin").State);
        Assert.NotEqual(CatalogInstallState.NotInstalled, statuses.Single(s => s.Entry.Id == "sortitoutsi-real-names").State);
        Assert.NotEqual(CatalogInstallState.NotInstalled, statuses.Single(s => s.Entry.Id == "sortitoutsi-cutout-faces").State);
        Assert.NotEqual(CatalogInstallState.NotInstalled, statuses.Single(s => s.Entry.Id == "daveincid-realism").State);
    }

    [Fact]
    public async Task DownloadAndInstallAsync_VerifiesSha256AndInstallsPlugin()
    {
        var install = CreateInstall();
        var zipBytes = BuildPluginZipBytes("SampleMod", "SampleMod.dll");
        var realSha = Convert.ToHexString(SHA256.HashData(zipBytes));

        using var http = new HttpClient(new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(zipBytes)
        }));

        var catalog = new ModCatalogService(http, cacheDir: Path.Combine(_tempRoot, "cache"));
        var stateStore = new StateStore(Path.Combine(_tempRoot, "state"));
        var guard = new ProcessGuardService(() => []);
        var inspector = new ModPackageInspector();
        var installer = new ModInstallerService(guard, inspector, new RealNamesFixService(guard, new BackupService(guard)), stateStore);

        var entry = new CatalogModEntry
        {
            Id = "sample-mod",
            Name = "Sample Mod",
            Author = "Tester",
            Category = "Plugins",
            Description = "Test plugin",
            SourceKind = CatalogSourceKind.DirectUrl,
            DeliveryKind = CatalogDeliveryKind.ManagedArchive,
            DirectUrl = "https://dl.example/sample.zip",
            ExpectedSha256 = "0000000000000000000000000000000000000000000000000000000000000000"
        };

        var badStatus = new CatalogModStatus
        {
            Entry = entry,
            Release = new CatalogReleaseInfo
            {
                LatestVersion = "1.0.0",
                DownloadUrl = "https://dl.example/sample.zip",
                FileName = "sample.zip",
                ExpectedSha256 = entry.ExpectedSha256
            },
            State = CatalogInstallState.NotInstalled,
            StatusMessage = "test"
        };

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            catalog.DownloadAndInstallAsync(install, badStatus, inspector, installer, stateStore, downloadsDir: Path.Combine(_tempRoot, "dl")));

        var goodStatus = badStatus with
        {
            Entry = entry with { ExpectedSha256 = realSha },
            Release = badStatus.Release with { ExpectedSha256 = realSha }
        };

        var (_, record) = await catalog.DownloadAndInstallAsync(
            install, goodStatus, inspector, installer, stateStore, downloadsDir: Path.Combine(_tempRoot, "dl"));

        Assert.NotNull(record);
        Assert.Equal("sample-mod", record.CatalogId);
        Assert.Equal("1.0.0", record.Version);
        Assert.Equal(realSha, record.DownloadSha256);
    }

    [Fact]
    public async Task CheckCatalogAsync_PreservesCachedLiveReleaseOnRateLimit()
    {
        var install = CreateInstall();
        var state = new PatchGuardInstallState
        {
            InstallId = FileOperations.ComputeInstallId(install.ResolvedPath),
            ResolvedPath = install.ResolvedPath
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

        bool rateLimited = false;
        var handler = new StubHttpHandler(req =>
        {
            var url = req.RequestUri!.ToString();
            if (rateLimited)
                return new HttpResponseMessage(HttpStatusCode.Forbidden);
            if (url.Contains("fm27-engine-tuner"))
                return JsonResponse("""[{"tag_name":"v2.3.3","draft":false,"prerelease":false,"html_url":"https://example/r","assets":[{"name":"FM27EngineTuner-v2.3.3-win64.zip","browser_download_url":"https://dl.example/tuner.zip","size":1234}]}]""");
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        using var http = new HttpClient(handler);
        var service = new ModCatalogService(http, cacheDir: Path.Combine(_tempRoot, "rl-cache"), remoteCatalogUrl: "https://offline.example/catalog.json");

        var first = await service.CheckCatalogAsync(install, state, bepStatus, forceRefresh: true);
        Assert.Equal("v2.3.3", first.Single(s => s.Entry.Id == "fm27-engine-tuner").Release.LatestVersion);

        rateLimited = true;
        var second = await service.CheckCatalogAsync(install, state, bepStatus, forceRefresh: true);
        var tunerAfter = second.Single(s => s.Entry.Id == "fm27-engine-tuner");
        Assert.Equal("v2.3.3", tunerAfter.Release.LatestVersion);
        Assert.True(tunerAfter.Release.IsFromLiveApi);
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

    private static byte[] BuildPluginZipBytes(string folderName, string dllName)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = zip.CreateEntry($"BepInEx/plugins/{folderName}/{dllName}");
            using var s = entry.Open();
            s.Write(Encoding.UTF8.GetBytes("fake-dll-bytes"));
        }
        return ms.ToArray();
    }

    private static HttpResponseMessage JsonResponse(string json)
        => new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, recursive: true);
    }

    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }
}
