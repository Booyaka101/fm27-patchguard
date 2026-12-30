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
