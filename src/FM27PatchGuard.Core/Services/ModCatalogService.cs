using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using FM27PatchGuard.Core.Models;

namespace FM27PatchGuard.Core.Services;

public sealed partial class ModCatalogService
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(15);

    private readonly HttpClient _http;
    private readonly Dictionary<string, (CatalogReleaseInfo Release, DateTimeOffset CachedUtc)> _cache = new(StringComparer.OrdinalIgnoreCase);

    [GeneratedRegex(@"href=""([^""]*BepInEx-Unity\.IL2CPP-(win-x64|osx-arm64)-[^""]+\.zip)""", RegexOptions.IgnoreCase)]
    private static partial Regex BepInExAssetLinkRegex();

    [GeneratedRegex(@"6\.0\.0-be\.(\d+)")]
    private static partial Regex BepInExVersionRegex();

    public static IReadOnlyList<CatalogModEntry> CuratedCatalog { get; } =
    [
        new CatalogModEntry
        {
            Id = "bepinex-6-il2cpp",
            Name = "BepInEx 6 (Unity IL2CPP)",
            Author = "BepInEx Team",
            Category = "Core Loader",
            Description = "Required IL2CPP plugin loader for FM27 gameplay, UI, and trophy plugins.",
            SourceKind = CatalogSourceKind.BepInExBleedingEdge,
            DeliveryKind = CatalogDeliveryKind.ManagedArchive,
            IsStarterStack = true,
            DirectUrl = "https://builds.bepinex.dev/projects/bepinex_be",
            HomepageUrl = "https://builds.bepinex.dev/projects/bepinex_be",
            FallbackVersion = "6.0.0-be.794",
            FallbackDownloadUrl = "https://builds.bepinex.dev/projects/bepinex_be/794/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.794%2B7349356.zip"
        },
        new CatalogModEntry
        {
            Id = "fm27-engine-tuner",
            Name = "FM27 Engine Tuner",
            Author = "aa66609",
            Category = "Match Engine",
            Description = "Live match engine tuning plugin with improved balance and responsiveness.",
            SourceKind = CatalogSourceKind.GitHubRelease,
            DeliveryKind = CatalogDeliveryKind.ManagedArchive,
            IsStarterStack = true,
            GitHubOwner = "aa66609",
            GitHubRepo = "fm27-engine-tuner",
            WindowsAssetPattern = "win64.zip",
            MacAssetPattern = "macos-arm64.zip",
            HomepageUrl = "https://github.com/aa66609/fm27-engine-tuner",
            PluginMatchName = "FM27EngineTuner"
        },
        new CatalogModEntry
        {
            Id = "fm27-foot-ca-free",
            Name = "FM27 Foot-Free CA",
            Author = "aa66609",
            Category = "Gameplay",
            Description = "Reduces or removes the two-footed CA tax with live hot-reload modes (mild/full/observe).",
            SourceKind = CatalogSourceKind.GitHubRelease,
            DeliveryKind = CatalogDeliveryKind.ManagedArchive,
            IsStarterStack = true,
            GitHubOwner = "aa66609",
            GitHubRepo = "fm27-foot-ca-free",
            WindowsAssetPattern = "all-in-one-win64.zip",
            MacAssetPattern = "macos-arm64.zip",
            HomepageUrl = "https://github.com/aa66609/fm27-foot-ca-free",
            PluginMatchName = "FM27FootCaFree"
        },
        new CatalogModEntry
        {
            Id = "fm27-tigrotto-trophies",
            Name = "FM Tigrotto 3D Trophies",
            Author = "FM Tigrotto",
            Category = "Graphics / 3D",
            Description = "Adds authentic 3D trophies to FM27 celebrations and trophy cabinets.",
            SourceKind = CatalogSourceKind.DirectUrl,
            DeliveryKind = CatalogDeliveryKind.ManagedArchive,
            IsStarterStack = true,
            DirectUrl = "https://fm-kits-forms.fmkits-hub.workers.dev/d/trophies",
            HomepageUrl = "https://fm-kits-forms.fmkits-hub.workers.dev/d/trophies",
            FallbackVersion = "1.1.1",
            FallbackDownloadUrl = "https://fm-kits-forms.fmkits-hub.workers.dev/d/trophies",
            PluginMatchName = "FMTigrottoTrophies"
        },
        new CatalogModEntry
        {
            Id = "fm27-photorealistic-faces",
            Name = "Photorealistic Newgen & Staff Faces",
            Author = "amnesix-nt",
            Category = "Faces",
            Description = "Replaces default 3D-style generated portraits with photorealistic player and staff faces.",
            SourceKind = CatalogSourceKind.GitHubRelease,
            DeliveryKind = CatalogDeliveryKind.ManagedArchive,
            IsStarterStack = true,
            GitHubOwner = "amnesix-nt",
            GitHubRepo = "FM27-Photorealistic-Faces",
            WindowsAssetPattern = ".zip",
            MacAssetPattern = ".zip",
            HomepageUrl = "https://github.com/amnesix-nt/FM27-Photorealistic-Faces",
            CoreFileMatchRelativePath = BuildFingerprintService.PortraitsBundleRelativePath
        },
        new CatalogModEntry
        {
            Id = "heffem-skin",
            Name = "Heffem Skin",
            Author = "christophersemard",
            Category = "UI Skin",
            Description = "Clean high-contrast custom skin built for FM27.",
            SourceKind = CatalogSourceKind.GitHubRelease,
            DeliveryKind = CatalogDeliveryKind.ExternalInstaller,
            MacDeliveryManagedOverride = true,
            IsStarterStack = false,
            GitHubOwner = "christophersemard",
            GitHubRepo = "heffem-mods",
            WindowsAssetPattern = ".exe",
            MacAssetPattern = ".zip",
            HomepageUrl = "https://github.com/christophersemard/heffem-mods"
        },
        new CatalogModEntry
        {
            Id = "fm27-tigrotto-stadiums",
            Name = "FM Tigrotto 3D Stadiums App",
            Author = "FM Tigrotto",
            Category = "Companion App",
            Description = "Standalone companion installer for custom 3D stadium packs.",
            SourceKind = CatalogSourceKind.DirectUrl,
            DeliveryKind = CatalogDeliveryKind.ExternalInstaller,
            IsStarterStack = false,
            DirectUrl = "https://fm-kits-forms.fmkits-hub.workers.dev/d/stadiums",
            HomepageUrl = "https://fm-kits-forms.fmkits-hub.workers.dev/d/stadiums",
            FallbackVersion = "latest",
            FallbackDownloadUrl = "https://fm-kits-forms.fmkits-hub.workers.dev/d/stadiums"
        },
        new CatalogModEntry
        {
            Id = "fm27-tigrotto-kits-hub",
            Name = "FM Tigrotto Kits Hub",
            Author = "FM Tigrotto",
            Category = "Companion App",
            Description = "Standalone manager for installing and updating FM27 2D/3D kit packs.",
            SourceKind = CatalogSourceKind.DirectUrl,
            DeliveryKind = CatalogDeliveryKind.ExternalInstaller,
            IsStarterStack = false,
            DirectUrl = "https://fm-kits-forms.fmkits-hub.workers.dev/d/hub",
            HomepageUrl = "https://fm-kits-forms.fmkits-hub.workers.dev/d/hub",
            FallbackVersion = "latest",
            FallbackDownloadUrl = "https://fm-kits-forms.fmkits-hub.workers.dev/d/hub"
        }
    ];

    public ModCatalogService(HttpClient? httpClient = null)
    {
        _http = httpClient ?? AppUpdateService.CreateDefaultClient();
    }

    public async Task<IReadOnlyList<CatalogModStatus>> CheckCatalogAsync(
        GameInstallation install,
        PatchGuardInstallState state,
        BepInExStatus bepStatus,
        bool forceRefresh = false,
        CancellationToken ct = default)
    {
        var results = new List<CatalogModStatus>(CuratedCatalog.Count);
        foreach (var entry in CuratedCatalog)
        {
            ct.ThrowIfCancellationRequested();
            var release = await ResolveReleaseAsync(entry, forceRefresh, ct).ConfigureAwait(false);
            results.Add(EvaluateStatus(entry, release, install, state, bepStatus));
        }
        return results;
    }

    public static CatalogDeliveryKind ResolveEffectiveDelivery(CatalogModEntry entry)
    {
        if (OperatingSystem.IsMacOS() && entry.MacDeliveryManagedOverride)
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

        if (ResolveEffectiveDelivery(status.Entry) == CatalogDeliveryKind.ExternalInstaller)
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

    private async Task<CatalogReleaseInfo> ResolveReleaseAsync(CatalogModEntry entry, bool forceRefresh, CancellationToken ct)
    {
        if (!forceRefresh && _cache.TryGetValue(entry.Id, out var cached) && DateTimeOffset.UtcNow - cached.CachedUtc < CacheTtl)
            return cached.Release;

        CatalogReleaseInfo? resolved = null;
        try
        {
            resolved = entry.SourceKind switch
            {
                CatalogSourceKind.GitHubRelease => await ResolveGitHubReleaseAsync(entry, ct).ConfigureAwait(false),
                CatalogSourceKind.BepInExBleedingEdge => await ResolveBepInExAsync(entry, ct).ConfigureAwait(false),
                CatalogSourceKind.DirectUrl => BuildDirectRelease(entry),
                _ => null
            };
        }
        catch
        {
            // Fall back cleanly when offline or rate-limited.
        }

        resolved ??= new CatalogReleaseInfo
        {
            LatestVersion = entry.FallbackVersion ?? "unknown",
            DownloadUrl = entry.FallbackDownloadUrl ?? entry.DirectUrl ?? "",
            FileName = DeriveFileNameFromUrl(entry.FallbackDownloadUrl ?? entry.DirectUrl, entry.Id),
            ReleaseNotesUrl = entry.HomepageUrl,
            ExpectedSha256 = entry.ExpectedSha256,
            IsFromLiveApi = false
        };

        _cache[entry.Id] = (resolved, DateTimeOffset.UtcNow);
        return resolved;
    }

    private async Task<CatalogReleaseInfo?> ResolveGitHubReleaseAsync(CatalogModEntry entry, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(entry.GitHubOwner) || string.IsNullOrWhiteSpace(entry.GitHubRepo))
            return null;

        var baseUrl = $"https://api.github.com/repos/{entry.GitHubOwner}/{entry.GitHubRepo}";
        using var latestResp = await _http.GetAsync($"{baseUrl}/releases/latest", ct).ConfigureAwait(false);

        JsonDocument? doc = null;
        JsonElement releaseEl;
        if (latestResp.IsSuccessStatusCode)
        {
            doc = JsonDocument.Parse(await latestResp.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
            releaseEl = doc.RootElement;
        }
        else if (latestResp.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            using var listResp = await _http.GetAsync($"{baseUrl}/releases", ct).ConfigureAwait(false);
            if (!listResp.IsSuccessStatusCode)
                return null;

            doc = JsonDocument.Parse(await listResp.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
            if (doc.RootElement.ValueKind != JsonValueKind.Array || doc.RootElement.GetArrayLength() == 0)
                return null;

            releaseEl = default;
            foreach (var item in doc.RootElement.EnumerateArray())
            {
                bool draft = item.TryGetProperty("draft", out var d) && d.GetBoolean();
                if (!draft)
                {
                    releaseEl = item;
                    break;
                }
            }
            if (releaseEl.ValueKind != JsonValueKind.Object)
                return null;
        }
        else
        {
            return null;
        }

        using (doc)
        {
            var tag = releaseEl.TryGetProperty("tag_name", out var tagProp) ? tagProp.GetString() ?? "latest" : "latest";
            var htmlUrl = releaseEl.TryGetProperty("html_url", out var htmlProp) ? htmlProp.GetString() : entry.HomepageUrl;
            DateTimeOffset? published = releaseEl.TryGetProperty("published_at", out var pubProp) && pubProp.TryGetDateTimeOffset(out var dto)
                ? dto
                : null;

            var preferredPattern = OperatingSystem.IsMacOS() ? entry.MacAssetPattern : entry.WindowsAssetPattern;
            var fallbackPattern = OperatingSystem.IsMacOS() ? ".zip" : "win64.zip";

            var (assetUrl, assetName, assetSize) = PickAsset(releaseEl, preferredPattern, fallbackPattern);
            if (string.IsNullOrEmpty(assetUrl))
                return null;

            return new CatalogReleaseInfo
            {
                LatestVersion = tag,
                DownloadUrl = assetUrl,
                FileName = assetName,
                SizeBytes = assetSize,
                ReleaseNotesUrl = htmlUrl,
                ExpectedSha256 = entry.ExpectedSha256,
                PublishedUtc = published,
                IsFromLiveApi = true
            };
        }
    }

    private async Task<CatalogReleaseInfo?> ResolveBepInExAsync(CatalogModEntry entry, CancellationToken ct)
    {
        var html = await _http.GetStringAsync(entry.DirectUrl ?? "https://builds.bepinex.dev/projects/bepinex_be", ct).ConfigureAwait(false);
        var platformToken = OperatingSystem.IsMacOS() ? "osx-arm64" : "win-x64";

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

    private static (string Url, string Name, long? Size) PickAsset(JsonElement releaseEl, string? preferred, string fallback)
    {
        if (!releaseEl.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
            return ("", "", null);

        JsonElement? firstZip = null;
        JsonElement? fallbackMatch = null;
        foreach (var asset in assets.EnumerateArray())
        {
            var name = asset.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
            var url = asset.TryGetProperty("browser_download_url", out var u) ? u.GetString() ?? "" : "";
            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(url))
                continue;

            if (!string.IsNullOrEmpty(preferred) && name.Contains(preferred, StringComparison.OrdinalIgnoreCase))
            {
                long? sz = asset.TryGetProperty("size", out var s) && s.TryGetInt64(out var l) ? l : null;
                return (url, name, sz);
            }

            if (fallbackMatch is null && name.Contains(fallback, StringComparison.OrdinalIgnoreCase))
                fallbackMatch = asset;

            if (firstZip is null && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                firstZip = asset;
        }

        var chosen = fallbackMatch ?? firstZip;
        if (chosen is not { } el)
            return ("", "", null);

        long? size = el.TryGetProperty("size", out var s2) && s2.TryGetInt64(out var l2) ? l2 : null;
        return (el.GetProperty("browser_download_url").GetString() ?? "", el.GetProperty("name").GetString() ?? "", size);
    }

    private static CatalogModStatus EvaluateStatus(
        CatalogModEntry entry,
        CatalogReleaseInfo release,
        GameInstallation install,
        PatchGuardInstallState state,
        BepInExStatus bepStatus)
    {
        string? installedVersion = null;
        bool isInstalled = false;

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
        }
        else if (!string.IsNullOrEmpty(entry.PluginMatchName))
        {
            var plugin = bepStatus.Plugins.FirstOrDefault(p =>
                p.Name.Contains(entry.PluginMatchName, StringComparison.OrdinalIgnoreCase));
            if (plugin is not null)
            {
                isInstalled = true;
                if (string.IsNullOrWhiteSpace(installedVersion) && !string.IsNullOrWhiteSpace(plugin.Version))
                    installedVersion = plugin.Version;
            }
        }
        else if (!string.IsNullOrEmpty(entry.CoreFileMatchRelativePath))
        {
            var full = Path.Combine(install.ResolvedPath, entry.CoreFileMatchRelativePath.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(full) && new FileInfo(full).Length > 200L * 1024 * 1024)
                isInstalled = true;
        }

        if (!isInstalled)
        {
            return new CatalogModStatus
            {
                Entry = entry,
                Release = release,
                State = CatalogInstallState.NotInstalled,
                StatusMessage = release.IsFromLiveApi ? $"Latest: {release.LatestVersion}" : "Offline (fallback link ready)"
            };
        }

        var cmp = VersionComparer.Compare(installedVersion, release.LatestVersion);
        if (cmp is < 0)
        {
            return new CatalogModStatus
            {
                Entry = entry,
                Release = release,
                State = CatalogInstallState.UpdateAvailable,
                InstalledVersion = installedVersion,
                StatusMessage = $"Update available: {installedVersion} -> {release.LatestVersion}"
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
                StatusMessage = $"Up to date ({installedVersion})"
            };
        }

        return new CatalogModStatus
        {
            Entry = entry,
            Release = release,
            State = CatalogInstallState.InstalledUnknownVersion,
            InstalledVersion = installedVersion,
            StatusMessage = "Installed (version not tracked yet)"
        };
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
}
