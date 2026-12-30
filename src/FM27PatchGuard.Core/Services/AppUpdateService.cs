using System.Diagnostics;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using FM27PatchGuard.Core.Models;

namespace FM27PatchGuard.Core.Services;

public sealed class AppUpdateService
{
    private const string DefaultReleaseApiUrl = "https://api.github.com/repos/Booyaka101/fm27-patchguard/releases/latest";

    private readonly HttpClient _http;
    private readonly string _currentVersion;
    private readonly string _releaseApiUrl;

    public AppUpdateService(HttpClient? httpClient = null, string? currentVersion = null, string? releaseApiUrl = null)
    {
        _http = httpClient ?? CreateDefaultClient();
        _currentVersion = VersionComparer.Normalize(currentVersion ?? GetCurrentAssemblyVersion());
        _releaseApiUrl = releaseApiUrl ?? DefaultReleaseApiUrl;
    }

    public static string GetCurrentAssemblyVersion()
        => VersionComparer.Normalize(typeof(AppUpdateService).Assembly.GetName().Version?.ToString(3) ?? "1.0.0");

    public async Task<AppUpdateInfo> CheckForUpdateAsync(CancellationToken ct = default)
    {
        try
        {
            using var response = await _http.GetAsync(_releaseApiUrl, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return new AppUpdateInfo
                {
                    CurrentVersion = _currentVersion,
                    IsUpdateAvailable = false,
                    Summary = $"PatchGuard v{_currentVersion} (up to date or no published release yet)"
                };
            }

            await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
            var root = doc.RootElement;
            var tag = root.TryGetProperty("tag_name", out var tagProp) ? tagProp.GetString() : null;
            var htmlUrl = root.TryGetProperty("html_url", out var urlProp) ? urlProp.GetString() : null;

            if (string.IsNullOrWhiteSpace(tag))
            {
                return new AppUpdateInfo
                {
                    CurrentVersion = _currentVersion,
                    IsUpdateAvailable = false,
                    Summary = $"PatchGuard v{_currentVersion}"
                };
            }

            var (downloadUrl, assetName, checksumsUrl) = PickReleaseAssets(root);
            var latest = VersionComparer.Normalize(tag);
            var cmp = VersionComparer.Compare(_currentVersion, latest);
            bool hasUpdate = cmp is < 0;

            return new AppUpdateInfo
            {
                CurrentVersion = _currentVersion,
                LatestVersion = latest,
                IsUpdateAvailable = hasUpdate,
                ReleaseUrl = htmlUrl,
                DownloadUrl = downloadUrl,
                AssetFileName = assetName,
                ChecksumsUrl = checksumsUrl,
                Summary = hasUpdate
                    ? $"Update available: v{latest} (click to install)"
                    : $"PatchGuard v{_currentVersion} is up to date."
            };
        }
        catch
        {
            return new AppUpdateInfo
            {
                CurrentVersion = _currentVersion,
                IsUpdateAvailable = false,
                Summary = $"PatchGuard v{_currentVersion} (offline)"
            };
        }
    }

    public async Task<string> DownloadAndStageUpdateAsync(
        AppUpdateInfo info,
        IProgress<DownloadProgress>? progress = null,
        string? stagingDir = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(info.DownloadUrl))
            throw new InvalidOperationException("No downloadable release asset was found for this platform.");

        var dir = stagingDir ?? Path.Combine(FileOperations.GetDefaultAppDataDir(), "updates");
        Directory.CreateDirectory(dir);

        var fileName = string.IsNullOrWhiteSpace(info.AssetFileName) ? "FM27PatchGuard-update.zip" : info.AssetFileName;
        var dest = Path.Combine(dir, fileName);
        var temp = $"{dest}.{Guid.NewGuid():N}.part";

        progress?.Report(new DownloadProgress(0, null, 0, $"Downloading {fileName}..."));

        string sha256;
        try
        {
            using var resp = await _http.GetAsync(info.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();
            var total = resp.Content.Headers.ContentLength;
            long received = 0;

            using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var remote = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
            await using (var local = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var buffer = new byte[81920];
                int read;
                while ((read = await remote.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    await local.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    hasher.AppendData(buffer, 0, read);
                    received += read;
                    progress?.Report(new DownloadProgress(received, total, total is > 0 ? Math.Min(100.0, received * 100.0 / total.Value) : 0, $"Downloading {fileName}..."));
                }
                await local.FlushAsync(ct).ConfigureAwait(false);
            }

            sha256 = Convert.ToHexString(hasher.GetHashAndReset());
            var expected = info.ExpectedSha256 ?? await FetchChecksumForAssetAsync(_http, info.ChecksumsUrl, fileName, ct).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(expected) && !string.Equals(sha256, expected.Trim(), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Update checksum mismatch for {fileName}. Expected {expected}, got {sha256}.");

            File.Move(temp, dest, overwrite: true);
        }
        catch
        {
            FileOperations.TryDeleteFile(temp);
            throw;
        }

        progress?.Report(new DownloadProgress(100, 100, 100, $"Update ready: {fileName}"));
        return dest;
    }

    public static ProcessStartInfo BuildWindowsApplyStartInfo(string downloadedPath, string currentAppDir, int currentPid)
    {
        if (downloadedPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            return new ProcessStartInfo
            {
                FileName = downloadedPath,
                Arguments = "/SILENT /CLOSEAPPLICATIONS",
                UseShellExecute = true
            };
        }

        var scriptPath = Path.Combine(Path.GetTempPath(), $"fm27-patchguard-apply-{Guid.NewGuid():N}.ps1");
        var exeName = "FM27PatchGuard.App.exe";
        var script = $$"""
            $pidToWait = {{currentPid}}
            $zip = '{{downloadedPath.Replace("'", "''")}}'
            $dest = '{{currentAppDir.Replace("'", "''")}}'
            while (Get-Process -Id $pidToWait -ErrorAction SilentlyContinue) { Start-Sleep -Milliseconds 250 }
            Expand-Archive -Path $zip -DestinationPath $dest -Force
            Start-Process -FilePath (Join-Path $dest '{{exeName}}')
            Remove-Item -LiteralPath $MyInvocation.MyCommand.Path -Force -ErrorAction SilentlyContinue
            """;
        File.WriteAllText(scriptPath, script);

        return new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{scriptPath}\"",
            UseShellExecute = true
        };
    }

    internal static async Task<string?> FetchChecksumForAssetAsync(HttpClient http, string? checksumsUrl, string assetName, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(checksumsUrl))
            return null;

        try
        {
            var text = await http.GetStringAsync(checksumsUrl, ct).ConfigureAwait(false);
            foreach (var raw in text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var parts = raw.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2 && parts[^1].TrimStart('*').Equals(assetName, StringComparison.OrdinalIgnoreCase))
                    return parts[0];
            }
        }
        catch { }

        return null;
    }

    private static (string? DownloadUrl, string? AssetName, string? ChecksumsUrl) PickReleaseAssets(JsonElement root)
    {
        var ridToken = OperatingSystem.IsMacOS()
            ? "osx-arm64"
            : OperatingSystem.IsLinux()
                ? "linux-x64"
                : "win-x64";
        return PickReleaseAssets(root, ridToken);
    }

    internal static (string? DownloadUrl, string? AssetName, string? ChecksumsUrl) PickReleaseAssets(JsonElement root, string ridToken)
    {
        if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
            return (null, null, null);

        string? preferredUrl = null;
        string? preferredName = null;
        string? fallbackUrl = null;
        string? fallbackName = null;
        string? checksumsUrl = null;

        foreach (var asset in assets.EnumerateArray())
        {
            var name = asset.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
            var url = asset.TryGetProperty("browser_download_url", out var u) ? u.GetString() ?? "" : "";
            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(url))
                continue;

            if (name.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
            {
                checksumsUrl = url;
                continue;
            }

            if (!name.Contains(ridToken, StringComparison.OrdinalIgnoreCase))
                continue;

            bool isInstaller = ridToken switch
            {
                "win-x64" => name.Contains("Setup", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase),
                "osx-arm64" => name.EndsWith(".dmg", StringComparison.OrdinalIgnoreCase),
                _ => false
            };

            if (isInstaller)
            {
                preferredUrl = url;
                preferredName = name;
            }
            else if (fallbackUrl is null && (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase)))
            {
                fallbackUrl = url;
                fallbackName = name;
            }
        }

        return (preferredUrl ?? fallbackUrl, preferredName ?? fallbackName, checksumsUrl);
    }

    internal static HttpClient CreateDefaultClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("FM27PatchGuard", GetCurrentAssemblyVersion()));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return client;
    }
}
