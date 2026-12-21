using FM27PatchGuard.Core.Models;

namespace FM27PatchGuard.Core.Services;

public sealed class BackupService
{
    public const string ManifestFileName = "backup-manifest.json";

    private readonly ProcessGuardService _processGuard;

    public BackupService(ProcessGuardService processGuard)
    {
        _processGuard = processGuard;
    }

    public string GetBackupDirectory(GameInstallation install, string? backupRootDir = null)
    {
        var root = backupRootDir ?? Path.Combine(FileOperations.GetDefaultAppDataDir(), "backups");
        return Path.Combine(root, FileOperations.ComputeInstallId(install.ResolvedPath));
    }

    public bool HasBackup(GameInstallation install, string? backupRootDir = null)
        => File.Exists(Path.Combine(GetBackupDirectory(install, backupRootDir), ManifestFileName));

    public Task<BackupManifest?> LoadManifestAsync(GameInstallation install, string? backupRootDir = null, CancellationToken ct = default)
        => FileOperations.ReadJsonAsync<BackupManifest>(
            Path.Combine(GetBackupDirectory(install, backupRootDir), ManifestFileName), ct);

    public async Task<BackupManifest> CreateVanillaBackupAsync(
        GameInstallation install,
        bool includePortraitsBundle = false,
        string? backupRootDir = null,
        CancellationToken ct = default,
        string? explicitTargetDir = null)
    {
        var installId = FileOperations.ComputeInstallId(install.ResolvedPath);
        var backupDir = explicitTargetDir ?? GetBackupDirectory(install, backupRootDir);
        Directory.CreateDirectory(backupDir);

        var entries = new List<BackupManifestEntry>();

        foreach (var dbVer in install.DatabaseVersions)
        {
            foreach (var sub in new[] { "dbc", "edt", "lnc" })
            {
                var srcDir = Path.Combine(install.DbRootPath, dbVer, sub);
                if (!Directory.Exists(srcDir))
                    continue;

                foreach (var file in Directory.EnumerateFiles(srcDir, "*", SearchOption.AllDirectories))
                {
                    ct.ThrowIfCancellationRequested();
                    var rel = Path.GetRelativePath(install.ResolvedPath, file).Replace('\\', '/');
                    entries.Add(await CopyAndHashAsync(file, Path.Combine(backupDir, rel.Replace('/', Path.DirectorySeparatorChar)), rel, ct).ConfigureAwait(false));
                }
            }
        }

        bool copiedPortraits = false;
        if (includePortraitsBundle)
        {
            var rel = BuildFingerprintService.PortraitsBundleRelativePath;
            var src = Path.Combine(install.ResolvedPath, rel.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(src))
            {
                entries.Add(await CopyAndHashAsync(src, Path.Combine(backupDir, rel.Replace('/', Path.DirectorySeparatorChar)), rel, ct).ConfigureAwait(false));
                copiedPortraits = true;
            }
        }

        var manifest = new BackupManifest
        {
            InstallId = installId,
            SourcePath = install.ResolvedPath,
            IncludesPortraitsBundle = copiedPortraits,
            CreatedUtc = DateTimeOffset.UtcNow,
            Entries = entries
        };

        await FileOperations.WriteJsonAtomicAsync(Path.Combine(backupDir, ManifestFileName), manifest, ct).ConfigureAwait(false);
        return manifest;
    }

    public async Task<int> RestoreBackupAsync(
        GameInstallation install,
        string? backupRootDir = null,
        CancellationToken ct = default)
    {
        _processGuard.EnsureGameNotRunning();

        if (!install.IsWritable)
            throw new UnauthorizedAccessException($"Game directory is not writable: {install.ResolvedPath}");

        var backupDir = GetBackupDirectory(install, backupRootDir);
        var manifest = await LoadManifestAsync(install, backupRootDir, ct).ConfigureAwait(false)
            ?? throw new FileNotFoundException("No vanilla backup manifest exists for this installation.");

        int restored = 0;
        foreach (var entry in manifest.Entries)
        {
            ct.ThrowIfCancellationRequested();
            var src = Path.Combine(backupDir, entry.RelativePath.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(src))
                throw new FileNotFoundException($"Backup file missing: {entry.RelativePath}");

            var backupHash = await FileOperations.ComputeSha256Async(src, ct).ConfigureAwait(false);
            if (!string.Equals(backupHash, entry.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Backup hash mismatch for {entry.RelativePath}. Restore aborted.");

            var dest = Path.Combine(install.ResolvedPath, entry.RelativePath.Replace('/', Path.DirectorySeparatorChar));
            var destDir = Path.GetDirectoryName(dest);
            if (!string.IsNullOrEmpty(destDir))
                Directory.CreateDirectory(destDir);

            File.Copy(src, dest, overwrite: true);
            restored++;
        }

        return restored;
    }

    private static async Task<BackupManifestEntry> CopyAndHashAsync(
        string sourceFile,
        string destFile,
        string relativePath,
        CancellationToken ct)
    {
        var destParent = Path.GetDirectoryName(destFile);
        if (!string.IsNullOrEmpty(destParent))
            Directory.CreateDirectory(destParent);

        File.Copy(sourceFile, destFile, overwrite: true);
        var sha = await FileOperations.ComputeSha256Async(destFile, ct).ConfigureAwait(false);
        var size = new FileInfo(destFile).Length;

        return new BackupManifestEntry
        {
            RelativePath = relativePath,
            Sha256 = sha,
            SizeBytes = size
        };
    }
}
