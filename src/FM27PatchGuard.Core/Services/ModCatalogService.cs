using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using FM27PatchGuard.Core.Models;

namespace FM27PatchGuard.Core.Services;

public sealed partial class ModCatalogService
{
    public const string DefaultRemoteCatalogUrl = "https://raw.githubusercontent.com/Booyaka101/fm27-patchguard/main/catalog/catalog.json";
    private const string EmbeddedCatalogResourceName = "FM27PatchGuard.Core.catalog.json";
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(30);

    private static readonly JsonSerializerOptions CatalogJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private static IReadOnlyList<CatalogModEntry>? _embeddedCatalog;

    private readonly HttpClient _http;
    private readonly string _cacheDir;
    private readonly string _remoteCatalogUrl;
    private Dictionary<string, CachedReleaseEntry> _releaseCache = new(StringComparer.OrdinalIgnoreCase);
    private bool _releaseCacheLoaded;

    [GeneratedRegex(@"href=""([^""]*BepInEx-Unity\.IL2CPP-(win-x64|osx-arm64)-[^""]+\.zip)""", RegexOptions.IgnoreCase)]
    private static partial Regex BepInExAssetLinkRegex();

    [GeneratedRegex(@"6\.0\.0-be\.(\d+)")]
    private static partial Regex BepInExVersionRegex();

    public static IReadOnlyList<CatalogModEntry> CuratedCatalog => _embeddedCatalog ??= LoadEmbeddedCatalog();

    public ModCatalogService(HttpClient? httpClient = null, string? cacheDir = null, string? remoteCatalogUrl = null)
    {
        _http = httpClient ?? AppUpdateService.CreateDefaultClient();
        _cacheDir = cacheDir ?? Path.Combine(FileOperations.GetDefaultAppDataDir(), "cache");
        _remoteCatalogUrl = remoteCatalogUrl ?? DefaultRemoteCatalogUrl;
    }

    public async Task<IReadOnlyList<CatalogModEntry>> LoadCatalogEntriesAsync(bool forceRemoteRefresh = false, CancellationToken ct = default)
    {
        var cachePath = Path.Combine(_cacheDir, "catalog-cache.json");
        if (!forceRemoteRefresh && File.Exists(cachePath) && DateTimeOffset.UtcNow - File.GetLastWriteTimeUtc(cachePath) < CacheTtl)
        {
            var cached = await TryReadCatalogFileAsync(cachePath, ct).ConfigureAwait(false);
            if (cached is { Count: > 0 })
                return cached;
        }

        try
        {
            using var resp = await _http.GetAsync(_remoteCatalogUrl, ct).ConfigureAwait(false);
            if (resp.IsSuccessStatusCode)
            {
                var json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                var remote = JsonSerializer.Deserialize<List<CatalogModEntry>>(json, CatalogJsonOptions);
                if (remote is { Count: > 0 })
                {
                    FileOperations.WriteTextAtomic(cachePath, json);
                    return remote;
                }
            }
        }
        catch { }

        return CuratedCatalog;
    }

    public async Task<IReadOnlyList<CatalogModStatus>> CheckCatalogAsync(
        GameInstallation install,
        PatchGuardInstallState state,
        BepInExStatus bepStatus,
        bool forceRefresh = false,
        CancellationToken ct = default,
        RealNamesStatus? realNamesStatus = null,
        IReadOnlyList<GraphicsPackInfo>? graphicsPacks = null,
        IReadOnlyList<EditorDataFileInfo>? editorDataFiles = null,
        IReadOnlyList<SkinInfo>? skins = null)
    {
        EnsureReleaseCacheLoaded();
        var entries = await LoadCatalogEntriesAsync(forceRefresh, ct).ConfigureAwait(false);
        var results = new List<CatalogModStatus>(entries.Count);

        bool useMacAssets = OperatingSystem.IsMacOS() && !install.IsProton;
        foreach (var entry in entries)
        {
            ct.ThrowIfCancellationRequested();
            var release = await ResolveReleaseAsync(entry, useMacAssets, forceRefresh, ct).ConfigureAwait(false);
            results.Add(EvaluateStatus(entry, release, install, state, bepStatus, realNamesStatus, graphicsPacks, editorDataFiles, skins));
        }

        await PersistReleaseCacheAsync(ct).ConfigureAwait(false);
        return results;
    }

    public static CatalogDeliveryKind ResolveEffectiveDelivery(CatalogModEntry entry, bool isProton = false)
        => ResolveEffectiveDelivery(entry, isProton, OperatingSystem.IsMacOS());

    internal static CatalogDeliveryKind ResolveEffectiveDelivery(CatalogModEntry entry, bool isProton, bool isMacOS)
    {
        if (isMacOS && !isProton && entry.MacDeliveryManagedOverride)
            return CatalogDeliveryKind.ManagedArchive;
        return entry.DeliveryKind;
    }

    public async Task<(string DownloadedPath, InstalledModRecord? InstalledRecord)> DownloadAndInstallAsync(
        GameInstallation install,
        CatalogModStatus status,
        ModPackageInspector inspector,
        ModInstallerService installer,
        StateStore stateStore,
        IProgress<DownloadProgress>? progress = null,
        string? downloadsDir = null,
        string? backupRootDir = null,
        CancellationToken ct = default)
    {
        var release = status.Release;
        if (string.IsNullOrWhiteSpace(release.DownloadUrl))
            throw new InvalidOperationException($"No download URL available for {status.Entry.Name}.");

        var targetDir = downloadsDir ?? Path.Combine(FileOperations.GetDefaultAppDataDir(), "downloads");
        Directory.CreateDirectory(targetDir);

        var safeFileName = SanitizeFileName(string.IsNullOrWhiteSpace(release.FileName) ? $"{status.Entry.Id}.zip" : release.FileName);
        var finalPath = Path.Combine(targetDir, safeFileName);
        var tempPath = $"{finalPath}.{Guid.NewGuid():N}.part";

        progress?.Report(new DownloadProgress(0, release.SizeBytes, 0, $"Downloading {status.Entry.Name}..."));

        string sha256;
        try
        {
            using var response = await _http.GetAsync(release.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            var totalBytes = response.Content.Headers.ContentLength ?? release.SizeBytes;
            var disposition = response.Content.Headers.ContentDisposition;
            var rawDispName = disposition?.FileNameStar ?? disposition?.FileName;
            if (!string.IsNullOrEmpty(rawDispName))
            {
                var dispName = rawDispName.Trim('"');
                if (!string.IsNullOrWhiteSpace(dispName))
                {
                    safeFileName = SanitizeFileName(dispName);
                    finalPath = Path.Combine(targetDir, safeFileName);
                }
            }

            long received = 0;
            using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var remote = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
            await using (var local = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var buffer = new byte[81920];
                int read;
                while ((read = await remote.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    await local.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    hasher.AppendData(buffer, 0, read);
                    received += read;
                    var pct = totalBytes is > 0 ? Math.Min(100.0, received * 100.0 / totalBytes.Value) : 0;
                    progress?.Report(new DownloadProgress(received, totalBytes, pct, $"Downloading {status.Entry.Name}..."));
                }
                await local.FlushAsync(ct).ConfigureAwait(false);
            }

            sha256 = Convert.ToHexString(hasher.GetHashAndReset());
            var expected = release.ExpectedSha256 ?? status.Entry.ExpectedSha256;
            if (!string.IsNullOrWhiteSpace(expected) && !string.Equals(sha256, expected.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"SHA-256 verification failed for {status.Entry.Name}. Expected {expected}, got {sha256}.");
            }

            File.Move(tempPath, finalPath, overwrite: true);
        }
        catch
        {
            FileOperations.TryDeleteFile(tempPath);
            throw;
        }

        if (ResolveEffectiveDelivery(status.Entry, install.IsProton) != CatalogDeliveryKind.ManagedArchive)
        {
            progress?.Report(new DownloadProgress(100, 100, 100, $"Downloaded {safeFileName}"));
            return (finalPath, null);
        }

        progress?.Report(new DownloadProgress(100, 100, 100, $"Installing {status.Entry.Name}..."));
        var preview = await inspector.InspectAsync(install, finalPath, ct: ct).ConfigureAwait(false);
        var record = await installer.InstallAsync(install, preview, backupRootDir, ct).ConfigureAwait(false);

        var stamped = record with
        {
            CatalogId = status.Entry.Id,
            Version = VersionComparer.Normalize(release.LatestVersion),
            DownloadSha256 = sha256
        };

        var state = await stateStore.GetOrCreateInstallStateAsync(install, ct).ConfigureAwait(false);
        var idx = state.InstalledMods.FindIndex(m => m.Id == record.Id);
        if (idx >= 0)
            state.InstalledMods[idx] = stamped;
        await stateStore.UpdateInstallStateAsync(state, ct).ConfigureAwait(false);

        progress?.Report(new DownloadProgress(100, 100, 100, $"Installed {status.Entry.Name} ({release.LatestVersion})"));
        return (finalPath, stamped);
    }

    private async Task<CatalogReleaseInfo> ResolveReleaseAsync(CatalogModEntry entry, bool useMacAssets, bool forceRefresh, CancellationToken ct)
    {
        bool hasCached = _releaseCache.TryGetValue(entry.Id, out var cached);
        if (!forceRefresh && hasCached && DateTimeOffset.UtcNow - cached!.CachedUtc < CacheTtl)
            return cached.Release;

        CatalogReleaseInfo? resolved = null;
        try
        {
            resolved = entry.SourceKind switch
            {
                CatalogSourceKind.GitHubRelease => await ResolveGitHubReleaseAsync(entry, useMacAssets, ct).ConfigureAwait(false),
                CatalogSourceKind.BepInExBleedingEdge => await ResolveBepInExAsync(entry, useMacAssets, ct).ConfigureAwait(false),
                CatalogSourceKind.DirectUrl => BuildDirectRelease(entry),
                _ => null
            };
        }
        catch { }

        if (resolved is not null)
        {
            _releaseCache[entry.Id] = new CachedReleaseEntry(resolved, DateTimeOffset.UtcNow);
            return resolved;
        }

        // Preserve any previously verified live release rather than clobbering it on rate limit or offline error.
        if (hasCached && cached!.Release.IsFromLiveApi)
            return cached.Release;

        var fallback = new CatalogReleaseInfo
        {
            LatestVersion = entry.FallbackVersion ?? "unknown",
            DownloadUrl = entry.FallbackDownloadUrl ?? entry.DirectUrl ?? "",
            FileName = DeriveFileNameFromUrl(entry.FallbackDownloadUrl ?? entry.DirectUrl, entry.Id),
            ReleaseNotesUrl = entry.HomepageUrl,
            ExpectedSha256 = entry.ExpectedSha256,
            IsFromLiveApi = false
        };

        if (!hasCached)
            _releaseCache[entry.Id] = new CachedReleaseEntry(fallback, DateTimeOffset.UtcNow);
        return fallback;
    }

    private async Task<CatalogReleaseInfo?> ResolveGitHubReleaseAsync(CatalogModEntry entry, bool useMacAssets, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(entry.GitHubOwner) || string.IsNullOrWhiteSpace(entry.GitHubRepo))
            return null;

        var listUrl = $"https://api.github.com/repos/{entry.GitHubOwner}/{entry.GitHubRepo}/releases?per_page=3";
        using var resp = await _http.GetAsync(listUrl, ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
            return null;

        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
        if (doc.RootElement.ValueKind != JsonValueKind.Array || doc.RootElement.GetArrayLength() == 0)
            return null;

        JsonElement? stable = null;
        JsonElement? firstNonDraft = null;
        foreach (var item in doc.RootElement.EnumerateArray())
        {
            if (item.TryGetProperty("draft", out var d) && d.GetBoolean())
                continue;
            firstNonDraft ??= item;
            bool prerelease = item.TryGetProperty("prerelease", out var pr) && pr.GetBoolean();
            if (!prerelease)
            {
                stable = item;
                break;
            }
        }

        if ((stable ?? firstNonDraft) is not { } releaseEl)
            return null;

        var tag = releaseEl.TryGetProperty("tag_name", out var tagProp) ? tagProp.GetString() ?? "latest" : "latest";
        var htmlUrl = releaseEl.TryGetProperty("html_url", out var htmlProp) ? htmlProp.GetString() : entry.HomepageUrl;
        DateTimeOffset? published = releaseEl.TryGetProperty("published_at", out var pubProp) && pubProp.TryGetDateTimeOffset(out var dto)
            ? dto
            : null;

        var preferredPattern = useMacAssets ? entry.MacAssetPattern : entry.WindowsAssetPattern;
        var fallbackPattern = useMacAssets ? ".zip" : "win64.zip";

        var (assetUrl, assetName, assetSize, checksumsUrl) = PickAsset(releaseEl, preferredPattern, fallbackPattern, useMacAssets);
        if (string.IsNullOrEmpty(assetUrl))
            return null;

        string? expectedSha = entry.ExpectedSha256;
        if (string.IsNullOrWhiteSpace(expectedSha) && !string.IsNullOrWhiteSpace(checksumsUrl))
            expectedSha = await AppUpdateService.FetchChecksumForAssetAsync(_http, checksumsUrl, assetName, ct).ConfigureAwait(false);

        return new CatalogReleaseInfo
        {
            LatestVersion = tag,
            DownloadUrl = assetUrl,
            FileName = assetName,
            SizeBytes = assetSize,
            ReleaseNotesUrl = htmlUrl,
            ExpectedSha256 = expectedSha,
            PublishedUtc = published,
            IsFromLiveApi = true
        };
    }

    private async Task<CatalogReleaseInfo?> ResolveBepInExAsync(CatalogModEntry entry, bool useMacAssets, CancellationToken ct)
    {
        var html = await _http.GetStringAsync(entry.DirectUrl ?? "https://builds.bepinex.dev/projects/bepinex_be", ct).ConfigureAwait(false);
        var platformToken = useMacAssets ? "osx-arm64" : "win-x64";

        foreach (Match match in BepInExAssetLinkRegex().Matches(html))
        {
            var href = match.Groups[1].Value;
            if (!href.Contains(platformToken, StringComparison.OrdinalIgnoreCase))
                continue;

            var fullUrl = href.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                ? href
                : $"https://builds.bepinex.dev{(href.StartsWith('/') ? "" : "/")}{href}";
            var verMatch = BepInExVersionRegex().Match(href);
            var version = verMatch.Success ? $"6.0.0-be.{verMatch.Groups[1].Value}" : (entry.FallbackVersion ?? "6.0.0-be");

            return new CatalogReleaseInfo
            {
                LatestVersion = version,
                DownloadUrl = fullUrl,
                FileName = DeriveFileNameFromUrl(fullUrl, "BepInEx-Unity.IL2CPP.zip"),
                ReleaseNotesUrl = entry.HomepageUrl,
                IsFromLiveApi = true
            };
        }

        return null;
    }

    private static CatalogReleaseInfo BuildDirectRelease(CatalogModEntry entry)
    {
        var url = entry.DirectUrl ?? entry.FallbackDownloadUrl ?? "";
        return new CatalogReleaseInfo
        {
            LatestVersion = entry.FallbackVersion ?? "latest",
            DownloadUrl = url,
            FileName = DeriveFileNameFromUrl(url, $"{entry.Id}.zip"),
            ReleaseNotesUrl = entry.HomepageUrl,
            ExpectedSha256 = entry.ExpectedSha256,
            IsFromLiveApi = true
        };
    }

    private static (string Url, string Name, long? Size, string? ChecksumsUrl) PickAsset(JsonElement releaseEl, string? preferred, string fallback, bool useMacAssets)
    {
        if (!releaseEl.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
            return ("", "", null, null);

        JsonElement? preferredEl = null;
        JsonElement? fallbackMatch = null;
        JsonElement? firstZip = null;
        string? checksumsUrl = null;

        foreach (var asset in assets.EnumerateArray())
        {
            var name = asset.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
            var url = asset.TryGetProperty("browser_download_url", out var u) ? u.GetString() ?? "" : "";
            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(url))
                continue;

            if (name.StartsWith("SHA256SUMS", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
            {
                if (checksumsUrl is null || (useMacAssets == name.Contains("macos", StringComparison.OrdinalIgnoreCase)))
                    checksumsUrl = url;
                continue;
            }

            if (preferredEl is null && !string.IsNullOrEmpty(preferred) && name.Contains(preferred, StringComparison.OrdinalIgnoreCase))
                preferredEl = asset;
            else if (fallbackMatch is null && name.Contains(fallback, StringComparison.OrdinalIgnoreCase))
                fallbackMatch = asset;

            if (firstZip is null && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                firstZip = asset;
        }

        var chosen = preferredEl ?? fallbackMatch ?? firstZip;
        if (chosen is not { } el)
            return ("", "", null, checksumsUrl);

        long? size = el.TryGetProperty("size", out var s2) && s2.TryGetInt64(out var l2) ? l2 : null;
        return (el.GetProperty("browser_download_url").GetString() ?? "", el.GetProperty("name").GetString() ?? "", size, checksumsUrl);
    }

    private static CatalogModStatus EvaluateStatus(
        CatalogModEntry entry,
        CatalogReleaseInfo release,
        GameInstallation install,
        PatchGuardInstallState state,
        BepInExStatus bepStatus,
        RealNamesStatus? realNamesStatus,
        IReadOnlyList<GraphicsPackInfo>? graphicsPacks,
        IReadOnlyList<EditorDataFileInfo>? editorDataFiles,
        IReadOnlyList<SkinInfo>? skins)
    {
        string? installedVersion = null;
        bool isInstalled = false;
        bool isDisabled = false;

        var tracked = state.InstalledMods.FirstOrDefault(m =>
            string.Equals(m.CatalogId, entry.Id, StringComparison.OrdinalIgnoreCase));
        if (tracked is not null)
        {
            isInstalled = true;
            installedVersion = tracked.Version;
        }

        if (entry.Id == "bepinex-6-il2cpp" && bepStatus.Kind == BepInExKind.BepInEx6Il2Cpp)
        {
            isInstalled = true;
            if (string.IsNullOrWhiteSpace(installedVersion) && !string.IsNullOrWhiteSpace(bepStatus.DetectedLoaderVersion))
                installedVersion = bepStatus.DetectedLoaderVersion;
        }

        if (!string.IsNullOrEmpty(entry.PluginMatchName))
        {
            var plugin = bepStatus.Plugins.FirstOrDefault(p =>
                p.Name.Contains(entry.PluginMatchName, StringComparison.OrdinalIgnoreCase));
            if (plugin is not null)
            {
                isInstalled = true;
                isDisabled = !plugin.IsEnabled;
                if (string.IsNullOrWhiteSpace(installedVersion) && !string.IsNullOrWhiteSpace(plugin.Version))
                    installedVersion = plugin.Version;
            }
        }

        if (!isInstalled && !string.IsNullOrEmpty(entry.SkinMatchName) && skins is not null)
        {
            var skin = skins.FirstOrDefault(s => s.Name.Contains(entry.SkinMatchName, StringComparison.OrdinalIgnoreCase));
            if (skin is not null)
            {
                isInstalled = true;
                isDisabled = !skin.IsEnabled;
            }
        }

        if (!isInstalled && !string.IsNullOrEmpty(entry.CoreFileMatchRelativePath))
        {
            var full = Path.Combine(install.ResolvedPath, entry.CoreFileMatchRelativePath.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(full) && new FileInfo(full).Length > 200L * 1024 * 1024)
                isInstalled = true;
        }

        if (!isInstalled && entry.MatchesRealNamesFix && realNamesStatus?.IsApplied == true)
            isInstalled = true;

        if (!isInstalled && entry.GraphicsPackMatchKeywords.Count > 0 && graphicsPacks is not null)
        {
            if (graphicsPacks.Any(p => entry.GraphicsPackMatchKeywords.Any(k => p.Name.Contains(k, StringComparison.OrdinalIgnoreCase))))
                isInstalled = true;
        }

        if (!isInstalled && entry.EditorDataMatchKeywords.Count > 0 && editorDataFiles is not null)
        {
            if (editorDataFiles.Any(e => entry.EditorDataMatchKeywords.Any(k => e.FileName.Contains(k, StringComparison.OrdinalIgnoreCase))))
                isInstalled = true;
        }

        if (!isInstalled)
        {
            var msg = ResolveEffectiveDelivery(entry) == CatalogDeliveryKind.GuidedExternal
                ? "Download from official site"
                : release.IsFromLiveApi ? $"Latest: {release.LatestVersion}" : "Offline (fallback link ready)";
            return new CatalogModStatus
            {
                Entry = entry,
                Release = release,
                State = CatalogInstallState.NotInstalled,
                StatusMessage = msg
            };
        }

        var disabledSuffix = isDisabled ? " (disabled)" : "";
        var cmp = VersionComparer.Compare(installedVersion, release.LatestVersion);
        if (cmp is < 0)
        {
            return new CatalogModStatus
            {
                Entry = entry,
                Release = release,
                State = CatalogInstallState.UpdateAvailable,
                InstalledVersion = installedVersion,
                StatusMessage = $"Update available: {installedVersion} -> {release.LatestVersion}{disabledSuffix}"
            };
        }

        if (cmp is >= 0)
        {
            return new CatalogModStatus
            {
                Entry = entry,
                Release = release,
                State = CatalogInstallState.UpToDate,
                InstalledVersion = installedVersion,
                StatusMessage = $"Up to date ({installedVersion}){disabledSuffix}"
            };
        }

        return new CatalogModStatus
        {
            Entry = entry,
            Release = release,
            State = CatalogInstallState.InstalledUnknownVersion,
            InstalledVersion = installedVersion,
            StatusMessage = $"Installed{disabledSuffix}"
        };
    }

    private void EnsureReleaseCacheLoaded()
    {
        if (_releaseCacheLoaded)
            return;
        _releaseCacheLoaded = true;
        var path = Path.Combine(_cacheDir, "release-cache.json");
        if (!File.Exists(path))
            return;
        try
        {
            var loaded = JsonSerializer.Deserialize<Dictionary<string, CachedReleaseEntry>>(File.ReadAllText(path), CatalogJsonOptions);
            if (loaded is not null)
                _releaseCache = new Dictionary<string, CachedReleaseEntry>(loaded, StringComparer.OrdinalIgnoreCase);
        }
        catch { }
    }

    private async Task PersistReleaseCacheAsync(CancellationToken ct)
    {
        try
        {
            var path = Path.Combine(_cacheDir, "release-cache.json");
            await FileOperations.WriteJsonAtomicAsync(path, _releaseCache, ct).ConfigureAwait(false);
        }
        catch { }
    }

    private static IReadOnlyList<CatalogModEntry> LoadEmbeddedCatalog()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(EmbeddedCatalogResourceName)
            ?? throw new InvalidOperationException($"Missing embedded resource: {EmbeddedCatalogResourceName}");
        return JsonSerializer.Deserialize<List<CatalogModEntry>>(stream, CatalogJsonOptions) ?? [];
    }

    private static async Task<IReadOnlyList<CatalogModEntry>?> TryReadCatalogFileAsync(string path, CancellationToken ct)
    {
        try
        {
            var json = await File.ReadAllTextAsync(path, ct).ConfigureAwait(false);
            return JsonSerializer.Deserialize<List<CatalogModEntry>>(json, CatalogJsonOptions);
        }
        catch
        {
            return null;
        }
    }

    private static string DeriveFileNameFromUrl(string? url, string fallback)
    {
        if (string.IsNullOrWhiteSpace(url))
            return fallback;

        if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            var seg = Uri.UnescapeDataString(Path.GetFileName(uri.AbsolutePath));
            if (!string.IsNullOrWhiteSpace(seg) && seg.Contains('.'))
                return SanitizeFileName(seg);
        }

        return fallback;
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        return string.IsNullOrEmpty(cleaned) ? "download.zip" : cleaned;
    }

    private sealed record CachedReleaseEntry(CatalogReleaseInfo Release, DateTimeOffset CachedUtc);
}
