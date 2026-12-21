using System.Net.Http.Headers;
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
        _currentVersion = VersionComparer.Normalize(currentVersion ?? typeof(AppUpdateService).Assembly.GetName().Version?.ToString(3) ?? "0.2.0");
        _releaseApiUrl = releaseApiUrl ?? DefaultReleaseApiUrl;
    }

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

            var latest = VersionComparer.Normalize(tag);
            var cmp = VersionComparer.Compare(_currentVersion, latest);
            bool hasUpdate = cmp is < 0;

            return new AppUpdateInfo
            {
                CurrentVersion = _currentVersion,
                LatestVersion = latest,
                IsUpdateAvailable = hasUpdate,
                ReleaseUrl = htmlUrl,
                Summary = hasUpdate
                    ? $"Update available: v{latest} (current v{_currentVersion})"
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

    internal static HttpClient CreateDefaultClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("FM27PatchGuard", "0.2.0"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return client;
    }
}
