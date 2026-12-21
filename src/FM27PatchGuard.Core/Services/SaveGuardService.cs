using FM27PatchGuard.Core.Models;

namespace FM27PatchGuard.Core.Services;

public sealed class SaveGuardService
{
    private const string ManifestFileName = "snapshots.json";

    private readonly ProcessGuardService _processGuard;
    private readonly StateStore _stateStore;

    public SaveGuardService(ProcessGuardService processGuard, StateStore stateStore)
    {
        _processGuard = processGuard;
        _stateStore = stateStore;
    }

    public string GetSnapshotsDirectory(GameInstallation install, string? snapshotsRootDir = null)
    {
        var root = snapshotsRootDir ?? Path.Combine(FileOperations.GetDefaultAppDataDir(), "save-snapshots");
        return Path.Combine(root, FileOperations.ComputeInstallId(install.ResolvedPath));
    }

    public IReadOnlyList<SaveFileInfo> ScanSaves(
        GameInstallation install,
        PatchGuardInstallState state,
        string? snapshotsRootDir = null)
    {
        var gamesDir = Path.Combine(install.UserDataPath, "games");
        if (!Directory.Exists(gamesDir))
            return [];

        var allSnapshots = LoadManifestSync(GetSnapshotsDirectory(install, snapshotsRootDir));
        var counts = allSnapshots
            .GroupBy(s => s.OriginalFileName, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(x => File.Exists(x.SnapshotFullPath)), StringComparer.OrdinalIgnoreCase);

        var saves = new List<SaveFileInfo>();
        foreach (var path in Directory.EnumerateFiles(gamesDir, "*.fm").OrderByDescending(File.GetLastWriteTimeUtc))
        {
            var fi = new FileInfo(path);
            state.SaveProfileBindings.TryGetValue(fi.Name, out var boundProfile);
            counts.TryGetValue(fi.Name, out var snapCount);

            saves.Add(new SaveFileInfo
            {
                FileName = fi.Name,
                FullPath = fi.FullName,
                SizeBytes = fi.Length,
                LastModifiedUtc = new DateTimeOffset(fi.LastWriteTimeUtc, TimeSpan.Zero),
                BoundProfileName = boundProfile,
                SnapshotCount = snapCount
            });
        }

        return saves;
    }

    public async Task BindProfileAsync(
        GameInstallation install,
        string saveFileName,
        string? profileName,
        CancellationToken ct = default)
    {
        var state = await _stateStore.GetOrCreateInstallStateAsync(install, ct).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(profileName))
            state.SaveProfileBindings.Remove(saveFileName);
        else
            state.SaveProfileBindings[saveFileName] = profileName.Trim();

        await _stateStore.UpdateInstallStateAsync(state, ct).ConfigureAwait(false);
    }

    public IReadOnlyList<SaveSnapshotRecord> ListSnapshots(
        GameInstallation install,
        string? saveFileName = null,
        string? snapshotsRootDir = null)
    {
        var items = LoadManifestSync(GetSnapshotsDirectory(install, snapshotsRootDir))
            .Where(s => File.Exists(s.SnapshotFullPath));

        if (!string.IsNullOrWhiteSpace(saveFileName))
            items = items.Where(s => s.OriginalFileName.Equals(saveFileName, StringComparison.OrdinalIgnoreCase));

        return items.OrderByDescending(s => s.CreatedUtc).ToArray();
    }

    public async Task<SaveSnapshotRecord> CreateSnapshotAsync(
        GameInstallation install,
        SaveFileInfo save,
        string note = "",
        string? snapshotsRootDir = null,
        CancellationToken ct = default)
    {
        if (!File.Exists(save.FullPath))
            throw new FileNotFoundException($"Save file not found: {save.FullPath}");

        var dir = GetSnapshotsDirectory(install, snapshotsRootDir);
        Directory.CreateDirectory(dir);

        var id = Guid.NewGuid().ToString("N")[..8];
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        var snapName = $"{stamp}_{id}_{save.FileName}";
        var dest = Path.Combine(dir, snapName);

        await using (var src = new FileStream(save.FullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1024 * 128, useAsync: true))
        await using (var dst = new FileStream(dest, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1024 * 128, useAsync: true))
        {
            await src.CopyToAsync(dst, ct).ConfigureAwait(false);
        }

        var sha = await FileOperations.ComputeSha256Async(dest, ct).ConfigureAwait(false);
        var record = new SaveSnapshotRecord
        {
            Id = id,
            OriginalFileName = save.FileName,
            SnapshotFileName = snapName,
            SnapshotFullPath = dest,
            Note = (note ?? "").Trim(),
            Sha256 = sha,
            SizeBytes = new FileInfo(dest).Length,
            CreatedUtc = DateTimeOffset.UtcNow
        };

        var manifest = LoadManifestSync(dir).ToList();
        manifest.Add(record);
        await FileOperations.WriteJsonAtomicAsync(Path.Combine(dir, ManifestFileName), manifest, ct).ConfigureAwait(false);
        return record;
    }

    public async Task RestoreSnapshotAsync(
        GameInstallation install,
        SaveSnapshotRecord snapshot,
        CancellationToken ct = default)
    {
        _processGuard.EnsureGameNotRunning();

        if (!File.Exists(snapshot.SnapshotFullPath))
            throw new FileNotFoundException($"Snapshot file missing: {snapshot.SnapshotFullPath}");

        var actualSha = await FileOperations.ComputeSha256Async(snapshot.SnapshotFullPath, ct).ConfigureAwait(false);
        if (!string.Equals(actualSha, snapshot.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Snapshot integrity check failed for {snapshot.OriginalFileName}. Restore aborted.");

        var gamesDir = Path.Combine(install.UserDataPath, "games");
        Directory.CreateDirectory(gamesDir);
        var target = Path.Combine(gamesDir, snapshot.OriginalFileName);
        if (File.Exists(target))
            File.Copy(target, target + ".pre-restore.bak", overwrite: true);

        File.Copy(snapshot.SnapshotFullPath, target, overwrite: true);
    }

    public async Task DeleteSnapshotAsync(
        GameInstallation install,
        SaveSnapshotRecord snapshot,
        string? snapshotsRootDir = null,
        CancellationToken ct = default)
    {
        FileOperations.TryDeleteFile(snapshot.SnapshotFullPath);
        var dir = GetSnapshotsDirectory(install, snapshotsRootDir);
        var manifest = LoadManifestSync(dir).ToList();
        manifest.RemoveAll(s => s.Id == snapshot.Id);
        await FileOperations.WriteJsonAtomicAsync(Path.Combine(dir, ManifestFileName), manifest, ct).ConfigureAwait(false);
    }

    private static List<SaveSnapshotRecord> LoadManifestSync(string dir)
    {
        var path = Path.Combine(dir, ManifestFileName);
        if (!File.Exists(path))
            return [];

        try
        {
            return FileOperations.ReadJsonAsync<List<SaveSnapshotRecord>>(path).GetAwaiter().GetResult() ?? [];
        }
        catch
        {
            return [];
        }
    }
}
