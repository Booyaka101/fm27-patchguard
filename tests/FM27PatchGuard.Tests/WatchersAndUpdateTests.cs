using System.Net;
using System.Security.Cryptography;
using System.Text;
using FM27PatchGuard.Core.Models;
using FM27PatchGuard.Core.Services;
using Xunit;

namespace FM27PatchGuard.Tests;

public sealed class WatchersAndUpdateTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"fm27-pg-watch-{Guid.NewGuid():N}");

    public WatchersAndUpdateTests()
    {
        Directory.CreateDirectory(_tempRoot);
    }

    [Theory]
    [InlineData("FM27_Real_Names_Fix.zip", true)]
    [InlineData("sortitoutsi_cutout_faces.rar", true)]
    [InlineData("England_Pyramid.fmf", true)]
    [InlineData("coop.patchguard.json", true)]
    [InlineData("tax_return_2026.pdf", false)]
    [InlineData("random_photos.zip", false)]
    public void DownloadsWatcher_ClassifiesFm27ModFilenames(string fileName, bool expected)
    {
        Assert.Equal(expected, DownloadsWatcherService.IsLikelyFm27ModFile(fileName));
    }

    [Fact]
    public async Task PatchWatcher_DetectsGameAssemblyModification()
    {
        var game = Path.Combine(_tempRoot, "game");
        Directory.CreateDirectory(Path.Combine(game, "shared", "data", "database", "db", "2700"));
        var dll = Path.Combine(game, "GameAssembly.dll");
        File.WriteAllText(dll, "v1");

        var install = new GameInstallation
        {
            Storefront = Storefront.Steam,
            DisplayPath = game,
            ResolvedPath = game,
            UserDataPath = Path.Combine(_tempRoot, "user"),
            IsWritable = true,
            IsLockedWindowsApps = false,
            DatabaseVersions = ["2700"],
            HasBepInEx = false
        };

        var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var watcher = new PatchWatcherService();
        watcher.PatchActivityDetected += msg => tcs.TrySetResult(msg);
        watcher.Start(install);

        File.WriteAllText(dll, "v2-patched");

        var completed = await Task.WhenAny(tcs.Task, Task.Delay(TimeSpan.FromSeconds(5)));
        Assert.Same(tcs.Task, completed);
        Assert.Contains("GameAssembly.dll", await tcs.Task);
    }

    [Fact]
    public async Task AppUpdateService_ParsesReleaseAssetsAndVerifiesChecksums()
    {
        var payload = Encoding.UTF8.GetBytes("installer-bytes");
        var goodSha = Convert.ToHexString(SHA256.HashData(payload));
        var assetName = OperatingSystem.IsMacOS()
            ? "FM27PatchGuard-osx-arm64.dmg"
            : OperatingSystem.IsLinux()
                ? "FM27PatchGuard-linux-x64.tar.gz"
                : "FM27PatchGuard-Setup-win-x64.exe";

        var handler = new StubHandler(req =>
        {
            var url = req.RequestUri!.ToString();
            if (url.EndsWith("/latest"))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent($$"""
                        {"tag_name":"v9.9.9","html_url":"https://example/rel","assets":[
                          {"name":"{{assetName}}","browser_download_url":"https://dl.example/{{assetName}}"},
                          {"name":"SHA256SUMS.txt","browser_download_url":"https://dl.example/SHA256SUMS.txt"}
                        ]}
                        """, Encoding.UTF8, "application/json")
                };
            }
            if (url.EndsWith("SHA256SUMS.txt"))
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent($"{goodSha}  {assetName}\n") };
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(payload) };
        });

        using var http = new HttpClient(handler);
        var svc = new AppUpdateService(http, currentVersion: "0.3.0");
        var info = await svc.CheckForUpdateAsync();

        Assert.True(info.IsUpdateAvailable);
        Assert.Equal("9.9.9", info.LatestVersion);
        Assert.Equal(assetName, info.AssetFileName);
        Assert.NotNull(info.ChecksumsUrl);

        var staged = await svc.DownloadAndStageUpdateAsync(info, stagingDir: Path.Combine(_tempRoot, "upd"));
        Assert.True(File.Exists(staged));

        var badInfo = info with { ExpectedSha256 = "0000000000000000000000000000000000000000000000000000000000000000" };
        await Assert.ThrowsAsync<InvalidDataException>(() => svc.DownloadAndStageUpdateAsync(badInfo, stagingDir: Path.Combine(_tempRoot, "upd-bad")));
    }

    [Fact]
    public async Task AppUpdateService_FailsClosedWhenChecksumMissingOrUnreachable()
    {
        var payload = Encoding.UTF8.GetBytes("installer-bytes");
        const string assetName = "FM27PatchGuard-linux-x64.tar.gz";

        HttpStatusCode sumsStatus = HttpStatusCode.NotFound;
        string sumsBody = "";
        var handler = new StubHandler(req =>
        {
            var url = req.RequestUri!.ToString();
            if (url.EndsWith("SHA256SUMS.txt"))
                return new HttpResponseMessage(sumsStatus) { Content = new StringContent(sumsBody) };
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(payload) };
        });

        using var http = new HttpClient(handler);
        var svc = new AppUpdateService(http, currentVersion: "1.2.0");

        var withManifest = new AppUpdateInfo
        {
            CurrentVersion = "1.2.0",
            LatestVersion = "1.3.0",
            IsUpdateAvailable = true,
            DownloadUrl = $"https://dl.example/{assetName}",
            AssetFileName = assetName,
            ChecksumsUrl = "https://dl.example/SHA256SUMS.txt",
            Summary = "Update available: v1.3.0"
        };

        var dir404 = Path.Combine(_tempRoot, "upd-404");
        await Assert.ThrowsAsync<InvalidDataException>(() => svc.DownloadAndStageUpdateAsync(withManifest, stagingDir: dir404));
        Assert.Empty(Directory.GetFiles(dir404));

        // Even with requireChecksum: false, an advertised ChecksumsUrl must still fail closed.
        var dir404OptOut = Path.Combine(_tempRoot, "upd-404-optout");
        await Assert.ThrowsAsync<InvalidDataException>(() => svc.DownloadAndStageUpdateAsync(withManifest, stagingDir: dir404OptOut, requireChecksum: false));
        Assert.Empty(Directory.GetFiles(dir404OptOut));

        sumsStatus = HttpStatusCode.InternalServerError;
        var dir500 = Path.Combine(_tempRoot, "upd-500");
        await Assert.ThrowsAsync<InvalidDataException>(() => svc.DownloadAndStageUpdateAsync(withManifest, stagingDir: dir500));
        Assert.Empty(Directory.GetFiles(dir500));

        sumsStatus = HttpStatusCode.OK;
        sumsBody = $"{new string('A', 64)}  FM27PatchGuard-win-x64.zip\n";
        var dirMissingEntry = Path.Combine(_tempRoot, "upd-missing-entry");
        await Assert.ThrowsAsync<InvalidDataException>(() => svc.DownloadAndStageUpdateAsync(withManifest, stagingDir: dirMissingEntry));
        Assert.Empty(Directory.GetFiles(dirMissingEntry));

        var noChecksum = withManifest with { ChecksumsUrl = null, ExpectedSha256 = null };
        var dirNone = Path.Combine(_tempRoot, "upd-none");
        await Assert.ThrowsAsync<InvalidDataException>(() => svc.DownloadAndStageUpdateAsync(noChecksum, stagingDir: dirNone));
        Assert.Empty(Directory.GetFiles(dirNone));

        var whitespaceChecksum = withManifest with { ChecksumsUrl = null, ExpectedSha256 = "   " };
        var dirWs = Path.Combine(_tempRoot, "upd-ws");
        await Assert.ThrowsAsync<InvalidDataException>(() => svc.DownloadAndStageUpdateAsync(whitespaceChecksum, stagingDir: dirWs));
        Assert.Empty(Directory.GetFiles(dirWs));

        var dirAllowed = Path.Combine(_tempRoot, "upd-allowed");
        var staged = await svc.DownloadAndStageUpdateAsync(noChecksum, stagingDir: dirAllowed, requireChecksum: false);
        Assert.True(File.Exists(staged));

        var badName = noChecksum with { AssetFileName = "../evil.tar.gz" };
        await Assert.ThrowsAsync<InvalidDataException>(() => svc.DownloadAndStageUpdateAsync(badName, stagingDir: Path.Combine(_tempRoot, "upd-badname"), requireChecksum: false));
    }

    [Fact]
    public async Task AppUpdateService_PropagatesCancellationDuringChecksumFetch()
    {
        using var cts = new CancellationTokenSource();
        var handler = new StubHandler(req =>
        {
            if (req.RequestUri!.ToString().EndsWith("SHA256SUMS.txt"))
            {
                cts.Cancel();
                throw new OperationCanceledException(cts.Token);
            }
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes("bin")) };
        });

        using var http = new HttpClient(handler);
        var svc = new AppUpdateService(http, currentVersion: "1.2.0");
        var info = new AppUpdateInfo
        {
            CurrentVersion = "1.2.0",
            LatestVersion = "1.3.0",
            IsUpdateAvailable = true,
            DownloadUrl = "https://dl.example/FM27PatchGuard-linux-x64.tar.gz",
            AssetFileName = "FM27PatchGuard-linux-x64.tar.gz",
            ChecksumsUrl = "https://dl.example/SHA256SUMS.txt",
            Summary = "Update available: v1.3.0"
        };

        var dir = Path.Combine(_tempRoot, "upd-cancel");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => svc.DownloadAndStageUpdateAsync(info, stagingDir: dir, ct: cts.Token));
        Assert.Empty(Directory.GetFiles(dir));
    }

    [Fact]
    public void AppUpdateService_BuildUnixApplyStartInfo_GeneratesSafeEscapedTarScript()
    {
        const string archive = "/home/deck/it's updates/FM27PatchGuard-linux-x64.tar.gz";
        const string appDir = "/opt/Patch Guard's App/";
        var psi = AppUpdateService.BuildUnixApplyStartInfo(archive, appDir, 4242);
        var scriptPath = Assert.Single(psi.ArgumentList);
        try
        {
            Assert.Equal("/bin/sh", psi.FileName);
            Assert.False(psi.UseShellExecute);
            Assert.True(File.Exists(scriptPath));

            var bytes = File.ReadAllBytes(scriptPath);
            Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
            var script = Encoding.UTF8.GetString(bytes);
            Assert.DoesNotContain("\r", script);
            Assert.Contains("PID=4242", script);
            Assert.Contains("ARCHIVE='/home/deck/it'\\''s updates/FM27PatchGuard-linux-x64.tar.gz'", script);
            Assert.Contains("DEST='/opt/Patch Guard'\\''s App'", script);
            Assert.Contains("tar -tzf \"$ARCHIVE\"", script);
            Assert.Contains("/*|..|../*|*/../*|*/..", script);
            Assert.Contains("tar -xzf \"$ARCHIVE\" -C \"$DEST\"", script);
            Assert.Contains("chmod +x -- \"$DEST/FM27PatchGuard.App\"", script);
            Assert.Contains("nohup \"$DEST/FM27PatchGuard.App\" >/dev/null 2>&1 &", script);
            Assert.Contains("trap 'rm -f -- \"$SELF\" \"$LIST_FILE\"' EXIT", script);
        }
        finally
        {
            FileOperations.TryDeleteFile(scriptPath);
        }
    }

    [Fact]
    public void AppUpdateService_BuildApplyStartInfo_HandlesDmgDispatchAndUnsupportedTypes()
    {
        const string dmgPath = "/tmp/my apps/FM27PatchGuard-osx-arm64.dmg";
        var dmgPsi = AppUpdateService.BuildUnixApplyStartInfo(dmgPath, "/Applications", 1234);
        Assert.Equal("open", dmgPsi.FileName);
        Assert.False(dmgPsi.UseShellExecute);
        Assert.Equal([dmgPath], dmgPsi.ArgumentList);
        Assert.False(AppUpdateService.ShouldExitAfterLaunchingUpdate(dmgPath));
        Assert.True(AppUpdateService.ShouldExitAfterLaunchingUpdate("/tmp/FM27PatchGuard-linux-x64.tar.gz"));
        Assert.True(AppUpdateService.ShouldExitAfterLaunchingUpdate(@"C:\tmp\FM27PatchGuard-Setup-win-x64.exe"));

        Assert.Throws<NotSupportedException>(() => AppUpdateService.BuildUnixApplyStartInfo("/tmp/app.zip", "/opt/app", 1234));

        var winPsi = AppUpdateService.BuildApplyStartInfo(@"C:\tmp\FM27PatchGuard-Setup-win-x64.exe", @"C:\app", 1234, isWindows: true);
        Assert.Equal(@"C:\tmp\FM27PatchGuard-Setup-win-x64.exe", winPsi.FileName);
        Assert.Equal("/SILENT /CLOSEAPPLICATIONS", winPsi.Arguments);

        var unixPsi = AppUpdateService.BuildApplyStartInfo("/tmp/FM27PatchGuard-osx-arm64.tar.gz", "/opt/app", 1234, isWindows: false);
        var scriptPath = Assert.Single(unixPsi.ArgumentList);
        try
        {
            Assert.Equal("/bin/sh", unixPsi.FileName);
            Assert.True(File.Exists(scriptPath));
        }
        finally
        {
            FileOperations.TryDeleteFile(scriptPath);
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, recursive: true);
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }
}
