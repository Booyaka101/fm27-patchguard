using FM27PatchGuard.Core.Models;
using FM27PatchGuard.Core.Services;
using Xunit;

namespace FM27PatchGuard.Tests;

public sealed class SaveGuardTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"fm27-pg-save-{Guid.NewGuid():N}");

    public SaveGuardTests()
    {
        Directory.CreateDirectory(_tempRoot);
    }

    [Fact]
    public async Task SaveGuard_SnapshotsBindsRestoresAndDetectsCorruption()
    {
        var game = Path.Combine(_tempRoot, "game");
        var user = Path.Combine(_tempRoot, "user");
        var gamesDir = Path.Combine(user, "games");
        var snapsRoot = Path.Combine(_tempRoot, "snaps");
        Directory.CreateDirectory(game);
        Directory.CreateDirectory(gamesDir);

        var savePath = Path.Combine(gamesDir, "United.fm");
        File.WriteAllText(savePath, "season-1-state");

        var install = new GameInstallation
        {
            Storefront = Storefront.Steam,
            DisplayPath = game,
            ResolvedPath = game,
            UserDataPath = user,
            IsWritable = true,
            IsLockedWindowsApps = false,
            DatabaseVersions = ["2700"],
            HasBepInEx = false
        };

        var guard = new ProcessGuardService(() => []);
        var stateStore = new StateStore(Path.Combine(_tempRoot, "state"));
        var service = new SaveGuardService(guard, stateStore);

        await service.BindProfileAsync(install, "United.fm", "Main Solo Save");
        var state = await stateStore.GetOrCreateInstallStateAsync(install);
        var saves = service.ScanSaves(install, state, snapsRoot);

        Assert.Single(saves);
        Assert.Equal("Main Solo Save", saves[0].BoundProfileName);

        var snap = await service.CreateSnapshotAsync(install, saves[0], "Pre-final", snapsRoot);
        Assert.True(File.Exists(snap.SnapshotFullPath));

        File.WriteAllText(savePath, "season-2-corrupted");
        await service.RestoreSnapshotAsync(install, snap);

        Assert.Equal("season-1-state", File.ReadAllText(savePath));
        Assert.Equal("season-2-corrupted", File.ReadAllText(savePath + ".pre-restore.bak"));

        // Corrupt snapshot and confirm restore refuses it
        File.WriteAllText(snap.SnapshotFullPath, "tampered");
        await Assert.ThrowsAsync<InvalidDataException>(() => service.RestoreSnapshotAsync(install, snap));

        await service.DeleteSnapshotAsync(install, snap, snapsRoot);
        Assert.Empty(service.ListSnapshots(install, "United.fm", snapsRoot));

        var manifestDir = service.GetSnapshotsDirectory(install, snapsRoot);
        Directory.CreateDirectory(manifestDir);
        File.WriteAllText(Path.Combine(manifestDir, "snapshots.json"), "{ not valid json");
        Assert.Empty(service.ListSnapshots(install, "United.fm", snapsRoot));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, recursive: true);
    }
}
