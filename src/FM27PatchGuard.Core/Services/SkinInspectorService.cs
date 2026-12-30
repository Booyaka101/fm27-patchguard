using System.Text.Json;
using FM27PatchGuard.Core.Models;

namespace FM27PatchGuard.Core.Services;

public sealed class SkinInspectorService
{
    private readonly ProcessGuardService _processGuard;
    private readonly ProfileService _profileService;
    private readonly CacheService _cacheService;

    public SkinInspectorService(ProcessGuardService processGuard, ProfileService profileService, CacheService cacheService)
    {
        _processGuard = processGuard;
        _profileService = profileService;
        _cacheService = cacheService;
    }

    public IReadOnlyList<SkinPackageInfo> InspectAll(GameInstallation install, BepInExStatus bepStatus)
    {
        var rawSkins = _profileService.ScanSkins(install);
        var results = new List<SkinPackageInfo>(rawSkins.Count);

        foreach (var skin in rawSkins)
        {
            var manifestPath = Path.Combine(skin.FullPath, "skin.json");
            bool hasManifest = File.Exists(manifestPath);
            string displayName = skin.Name;
            string author = "";
            string version = "";

            if (hasManifest)
            {
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(manifestPath));
                    var root = doc.RootElement;
                    if (root.TryGetProperty("name", out var n) && !string.IsNullOrWhiteSpace(n.GetString()))
                        displayName = n.GetString()!;
                    if (root.TryGetProperty("author", out var a))
                        author = a.GetString() ?? "";
                    if (root.TryGetProperty("version", out var v))
                        version = v.GetString() ?? "";
                }
                catch { }
            }

            int fileCount = CountFilesBounded(skin.FullPath, maxFiles: 5000);
            bool hasCompanion = bepStatus.Plugins.Any(p =>
                p.IsEnabled && p.Name.Contains(skin.Name, StringComparison.OrdinalIgnoreCase));

            bool healthy = fileCount > 0;
            var health = !healthy
                ? "Empty skin folder"
                : hasCompanion
                    ? "OK (companion plugin active)"
                    : hasManifest
                        ? "OK (skin.json)"
                        : "OK";

            results.Add(new SkinPackageInfo
            {
                Name = skin.Name,
                DisplayName = displayName,
                Author = author,
                Version = version,
                FullPath = skin.FullPath,
                IsEnabled = skin.IsEnabled,
                HasSkinJson = hasManifest,
                HasCompanionPlugin = hasCompanion,
                AssetFileCount = fileCount,
                HealthSummary = health,
                IsHealthy = healthy
            });
        }

        return results;
    }

    public (long DeletedCacheFiles, long FreedBytes) ActivateSkinAndClearCache(
        GameInstallation install,
        SkinPackageInfo skin,
        bool disableOtherSkins = false,
        string? cachePathOverride = null)
    {
        _processGuard.EnsureGameNotRunning();

        var allSkins = _profileService.ScanSkins(install);
        foreach (var existing in allSkins)
        {
            bool isTarget = existing.Name.Equals(skin.Name, StringComparison.OrdinalIgnoreCase);
            if (isTarget && !existing.IsEnabled)
                _profileService.SetSkinEnabled(install, existing, enabled: true);
            else if (!isTarget && disableOtherSkins && existing.IsEnabled)
                _profileService.SetSkinEnabled(install, existing, enabled: false);
        }

        return _cacheService.ClearCache(cachePathOverride ?? CacheService.GetCachePath(install));
    }

    private static int CountFilesBounded(string dir, int maxFiles)
    {
        int count = 0;
        try
        {
            var opts = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
            foreach (var _ in Directory.EnumerateFiles(dir, "*", opts))
            {
                count++;
                if (count >= maxFiles)
                    break;
            }
        }
        catch { }
        return count;
    }
}
