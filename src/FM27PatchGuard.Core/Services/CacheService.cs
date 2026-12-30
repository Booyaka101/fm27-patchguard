using FM27PatchGuard.Core.Models;

namespace FM27PatchGuard.Core.Services;

public sealed class CacheService
{
    private readonly ProcessGuardService _processGuard;

    public CacheService(ProcessGuardService processGuard)
    {
        _processGuard = processGuard;
    }

    public static string GetDefaultCachePath()
    {
        if (OperatingSystem.IsMacOS())
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(home, "Library", "Caches", "Sports Interactive", "Football Manager 27");
        }

        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Sports Interactive", "Football Manager 27", "Caches");
    }

    public static string GetCachePath(GameInstallation? install)
    {
        if (!string.IsNullOrEmpty(install?.ProtonPrefixPath))
        {
            return Path.Combine(
                install.ProtonPrefixPath,
                "drive_c", "users", "steamuser", "AppData", "Local",
                "Sports Interactive", "Football Manager 27", "Caches");
        }

        return GetDefaultCachePath();
    }

    public CacheInfo InspectCache(GameInstallation? install)
        => InspectCache(GetCachePath(install));

    public CacheInfo InspectCache(string? cachePathOverride = null)
    {
        var path = cachePathOverride ?? GetDefaultCachePath();
        if (!Directory.Exists(path))
        {
            return new CacheInfo
            {
                CachePath = path,
                Exists = false,
                FileCount = 0,
                SizeBytes = 0
            };
        }

        long files = 0;
        long bytes = 0;
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        foreach (var fi in new DirectoryInfo(path).EnumerateFiles("*", options))
        {
            files++;
            bytes += fi.Length;
        }

        return new CacheInfo
        {
            CachePath = path,
            Exists = true,
            FileCount = files,
            SizeBytes = bytes
        };
    }

    public (long DeletedFiles, long FreedBytes) ClearCache(GameInstallation? install)
        => ClearCache(GetCachePath(install));

    public (long DeletedFiles, long FreedBytes) ClearCache(string? cachePathOverride = null)
    {
        _processGuard.EnsureGameNotRunning();

        var path = Path.GetFullPath(cachePathOverride ?? GetDefaultCachePath()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (!IsSafeCachePath(path))
            throw new InvalidOperationException($"Refusing to clear unsafe cache path: {path}");

        if (!Directory.Exists(path))
            return (0, 0);

        long deleted = 0;
        long freed = 0;
        foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
        {
            try
            {
                var len = new FileInfo(file).Length;
                File.Delete(file);
                deleted++;
                freed += len;
            }
            catch { }
        }

        foreach (var dir in Directory.EnumerateDirectories(path))
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }

        return (deleted, freed);
    }

    private static bool IsSafeCachePath(string fullPath)
    {
        var leaf = Path.GetFileName(fullPath);
        var parent = Path.GetDirectoryName(fullPath) ?? "";
        return (leaf.Equals("Caches", StringComparison.OrdinalIgnoreCase)
                && parent.Contains("Football Manager 27", StringComparison.OrdinalIgnoreCase))
               || (leaf.Equals("Football Manager 27", StringComparison.OrdinalIgnoreCase)
                   && parent.Contains("Caches", StringComparison.OrdinalIgnoreCase));
    }
}
