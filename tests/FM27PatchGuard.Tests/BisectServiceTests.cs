using FM27PatchGuard.Core.Models;
using FM27PatchGuard.Core.Services;
using Xunit;

namespace FM27PatchGuard.Tests;

public sealed class BisectServiceTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"fm27-pg-bisect-{Guid.NewGuid():N}");

    public BisectServiceTests()
    {
        Directory.CreateDirectory(_tempRoot);
    }

    [Fact]
    public async Task BisectPlugins_IsolatesExactCulpritAndRestoresOthers()
    {
        var install = CreateInstallWithPlugins(["P1", "P2", "P3", "P4", "P5", "P6"]);
        var guard = new ProcessGuardService(() => []);
        var bep = new BepInExService(guard);
        var stateStore = new StateStore(Path.Combine(_tempRoot, "state"));
        var bisect = new BisectService(guard, bep, new EditorDataService(guard), stateStore);

        const string culprit = "P4";
        var step = await bisect.StartAsync(install, BisectScope.Plugins);

        for (int i = 0; i < 6 && !step.IsComplete; i++)
        {
            var enabled = bep.Inspect(install).Plugins.Where(p => p.IsEnabled).Select(p => p.Name).ToArray();
            bool crashed = enabled.Contains(culprit, StringComparer.OrdinalIgnoreCase);
            step = await bisect.RecordOutcomeAsync(install, crashed);
        }

        Assert.True(step.IsComplete);
        Assert.Equal(culprit, step.IsolatedCulprit);

        var finalPlugins = bep.Inspect(install).Plugins;
        Assert.False(finalPlugins.Single(p => p.Name == culprit).IsEnabled);
        Assert.All(finalPlugins.Where(p => p.Name != culprit), p => Assert.True(p.IsEnabled));
    }

    [Fact]
    public async Task AbortAsync_RestoresAllOriginalPlugins()
    {
        var install = CreateInstallWithPlugins(["A", "B", "C", "D"]);
        var guard = new ProcessGuardService(() => []);
        var bep = new BepInExService(guard);
        var stateStore = new StateStore(Path.Combine(_tempRoot, "state"));
        var bisect = new BisectService(guard, bep, new EditorDataService(guard), stateStore);

        await bisect.StartAsync(install, BisectScope.Plugins);
        Assert.Equal(2, bep.Inspect(install).Plugins.Count(p => p.IsEnabled));

        await bisect.AbortAsync(install);
        Assert.Equal(4, bep.Inspect(install).Plugins.Count(p => p.IsEnabled));
    }

    private GameInstallation CreateInstallWithPlugins(string[] names)
    {
        var game = Path.Combine(_tempRoot, "game");
        foreach (var n in names)
        {
            var dir = Path.Combine(game, "BepInEx", "plugins", n);
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, $"{n}.dll"), "dll");
        }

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
