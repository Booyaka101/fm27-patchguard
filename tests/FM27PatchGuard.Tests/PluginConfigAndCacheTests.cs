using FM27PatchGuard.Core.Models;
using Xunit;
using FM27PatchGuard.Core.Services;

namespace FM27PatchGuard.Tests;

public sealed class PluginConfigAndCacheTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"fm27-pg-cfg-{Guid.NewGuid():N}");

    public PluginConfigAndCacheTests()
    {
        Directory.CreateDirectory(_tempRoot);
    }

    [Fact]
    public void FootCaFreeConfig_UpdatesValuesAndPreservesComments()
    {
        var install = CreateInstall();
        var cfgPath = Path.Combine(install.ResolvedPath, "BepInEx", "plugins", "FM27FootCaFree", "foot_ca_free.cfg");
        Directory.CreateDirectory(Path.GetDirectoryName(cfgPath)!);
        File.WriteAllText(cfgPath, "# keep me\nmode mild\nscope global\n");

        var svc = new PluginConfigService();
        var before = svc.ReadFootCaFreeConfig(install);
        Assert.True(before.IsInstalled);
        Assert.Equal("mild", before.Mode);
        Assert.Equal("global", before.Scope);

        svc.WriteFootCaFreeConfig(install, "full", "human_club");
        var text = File.ReadAllText(cfgPath);
        Assert.Contains("# keep me", text);
        Assert.Contains("mode full", text);
        Assert.Contains("scope human_club", text);

        Assert.Throws<ArgumentException>(() => svc.WriteFootCaFreeConfig(install, "bogus", "global"));
    }

    [Fact]
    public void BepInExConsoleConfig_TogglesOnlyConsoleSection()
    {
        var install = CreateInstall();
        var cfgPath = Path.Combine(install.ResolvedPath, "BepInEx", "config", "BepInEx.cfg");
        Directory.CreateDirectory(Path.GetDirectoryName(cfgPath)!);
        File.WriteAllText(cfgPath, "[IL2CPP]\nUpdateInteropAssemblies = true\n\n[Logging.Console]\n## Comment\nEnabled = true\nPreventClose = false\n");

        var svc = new PluginConfigService();
        Assert.True(svc.ReadBepInExConsoleConfig(install).IsEnabled);

        svc.SetBepInExConsoleEnabled(install, false);
        Assert.False(svc.ReadBepInExConsoleConfig(install).IsEnabled);
        var updated = File.ReadAllText(cfgPath);
        Assert.Contains("UpdateInteropAssemblies = true", updated);
        Assert.Contains("## Comment", updated);
        Assert.Contains("PreventClose = false", updated);
    }

    [Fact]
    public void CacheService_ClearsSafeCacheAndRefusesArbitraryPaths()
    {
        var cacheDir = Path.Combine(_tempRoot, "Football Manager 27", "Caches");
        Directory.CreateDirectory(Path.Combine(cacheDir, "sub"));
        File.WriteAllText(Path.Combine(cacheDir, "sub", "ui.dat"), "1234567890");

        var guard = new ProcessGuardService(() => []);
        var svc = new CacheService(guard);

        var info = svc.InspectCache(cacheDir);
        Assert.True(info.Exists);
        Assert.Equal(1, info.FileCount);
        Assert.Equal(10, info.SizeBytes);

        var (deleted, freed) = svc.ClearCache(cacheDir);
        Assert.Equal(1, deleted);
        Assert.Equal(10, freed);
        Assert.Empty(Directory.GetFileSystemEntries(cacheDir));

        var unsafePath = Path.Combine(_tempRoot, "Documents");
        Directory.CreateDirectory(unsafePath);
        Assert.Throws<InvalidOperationException>(() => svc.ClearCache(unsafePath));
    }

    private GameInstallation CreateInstall()
    {
        var game = Path.Combine(_tempRoot, "game");
        Directory.CreateDirectory(game);
        return new GameInstallation
        {
            Storefront = Storefront.Steam,
            DisplayPath = game,
            ResolvedPath = game,
            UserDataPath = Path.Combine(_tempRoot, "user"),
            IsWritable = true,
            IsLockedWindowsApps = false,
            DatabaseVersions = ["2700"],
            HasBepInEx = true
        };
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, recursive: true);
    }
}
