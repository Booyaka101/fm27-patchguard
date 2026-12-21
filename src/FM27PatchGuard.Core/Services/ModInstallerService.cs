using FM27PatchGuard.Core.Models;

namespace FM27PatchGuard.Core.Services;

public sealed class ModInstallerService
{
    private readonly ProcessGuardService _processGuard;
    private readonly ModPackageInspector _inspector;
    private readonly RealNamesFixService _realNamesService;
    private readonly StateStore _stateStore;

    public ModInstallerService(
        ProcessGuardService processGuard,
        ModPackageInspector inspector,
        RealNamesFixService realNamesService,
        StateStore stateStore)
    {
        _processGuard = processGuard;
        _inspector = inspector;
        _realNamesService = realNamesService;
        _stateStore = stateStore;
    }

    public async Task<InstalledModRecord> InstallAsync(
        GameInstallation install,
        ModInstallPreview preview,
        string? backupRootDir = null,
        CancellationToken ct = default)
    {
        if (!preview.CanInstall)
            throw new InvalidOperationException($"This package cannot be installed: {preview.Summary}");

        if (preview.RequiresGameClosed)
            _processGuard.EnsureGameNotRunning();

        var modId = Guid.NewGuid().ToString("N")[..10];
        var installedFiles = new List<string>();
        string? coreBackupDir = null;

        if (preview.DetectedKind == ModPackageKind.RealNamesFix)
        {
            await _realNamesService.ApplyAsync(install, preview.SourcePath, backupRootDir, ct).ConfigureAwait(false);
        }
        else
        {
            var (contentRoot, tempDir) = await _inspector.MaterializeSourceAsync(preview.SourcePath, ct).ConfigureAwait(false);
            try
            {
                var root = ModPackageInspector.UnwrapNoiseFolders(contentRoot);
                switch (preview.DetectedKind)
                {
                    case ModPackageKind.BepInEx6Loader:
                        installedFiles.AddRange(CopyTree(root, preview.TargetDirectory, ct));
                        Directory.CreateDirectory(Path.Combine(preview.TargetDirectory, "BepInEx", "plugins"));
                        break;

                    case ModPackageKind.BepInExPlugin:
                        InstallPluginTree(root, preview, installedFiles, ct);
                        break;

                    case ModPackageKind.Skin:
                        InstallSkinTree(root, preview.TargetDirectory, installedFiles, ct);
                        break;

                    case ModPackageKind.GraphicsPack:
                        installedFiles.AddRange(CopyTree(root, preview.TargetDirectory, ct));
                        break;

                    case ModPackageKind.EditorData:
                    case ModPackageKind.Tactics:
                        InstallFmfFiles(root, preview.TargetDirectory, installedFiles, ct);
                        break;

                    case ModPackageKind.CoreFileMod:
                        coreBackupDir = await InstallCoreFileModAsync(install, root, preview, modId, backupRootDir, installedFiles, ct).ConfigureAwait(false);
                        break;

                    default:
                        throw new NotSupportedException($"Unsupported mod type: {preview.DetectedKind}");
                }
            }
            finally
            {
                ModPackageInspector.CleanupTempDir(tempDir);
            }
        }

        var record = new InstalledModRecord
        {
            Id = modId,
            Name = preview.PackageName,
            Kind = preview.DetectedKind,
            SourcePath = preview.SourcePath,
            TargetPath = preview.TargetDirectory,
            BackupDirectory = coreBackupDir,
            InstalledFiles = installedFiles,
            InstalledUtc = DateTimeOffset.UtcNow,
            ReapplyAfterPatch = preview.ReapplyAfterPatch
        };

        var state = await _stateStore.GetOrCreateInstallStateAsync(install, ct).ConfigureAwait(false);
        state.InstalledMods.RemoveAll(m =>
            m.Kind == record.Kind && string.Equals(m.Name, record.Name, StringComparison.OrdinalIgnoreCase));
        state.InstalledMods.Add(record);

        var updated = preview.DetectedKind == ModPackageKind.RealNamesFix
            ? state with { RegisteredRealNamesSource = preview.SourcePath, LastAppliedUtc = DateTimeOffset.UtcNow }
            : state;

        await _stateStore.UpdateInstallStateAsync(updated, ct).ConfigureAwait(false);
        return record;
    }

    public async Task UninstallAsync(
        GameInstallation install,
        InstalledModRecord record,
        CancellationToken ct = default)
    {
        if (record.Kind is ModPackageKind.BepInEx6Loader or ModPackageKind.BepInExPlugin or ModPackageKind.CoreFileMod or ModPackageKind.RealNamesFix)
            _processGuard.EnsureGameNotRunning();

        if (record.Kind == ModPackageKind.CoreFileMod && !string.IsNullOrEmpty(record.BackupDirectory) && Directory.Exists(record.BackupDirectory))
        {
            foreach (var rel in record.InstalledFiles)
            {
                ct.ThrowIfCancellationRequested();
                var backupFile = Path.Combine(record.BackupDirectory, rel.Replace('/', Path.DirectorySeparatorChar));
                var targetFile = Path.Combine(record.TargetPath, rel.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(backupFile))
                {
                    var parent = Path.GetDirectoryName(targetFile);
                    if (!string.IsNullOrEmpty(parent))
                        Directory.CreateDirectory(parent);
                    File.Copy(backupFile, targetFile, overwrite: true);
                }
                else
                {
                    FileOperations.TryDeleteFile(targetFile);
                }
            }
            try { Directory.Delete(record.BackupDirectory, recursive: true); } catch { }
        }
        else if (record.InstalledFiles.Count > 0)
        {
            foreach (var rel in record.InstalledFiles)
            {
                ct.ThrowIfCancellationRequested();
                var full = Path.Combine(record.TargetPath, rel.Replace('/', Path.DirectorySeparatorChar));
                FileOperations.TryDeleteFile(full);
            }
            CleanupEmptySubdirectories(record.TargetPath);
        }

        var state = await _stateStore.GetOrCreateInstallStateAsync(install, ct).ConfigureAwait(false);
        state.InstalledMods.RemoveAll(m => m.Id == record.Id);
        await _stateStore.UpdateInstallStateAsync(state, ct).ConfigureAwait(false);
    }

    private static void InstallPluginTree(string root, ModInstallPreview preview, List<string> installedFiles, CancellationToken ct)
    {
        var baseDir = string.IsNullOrEmpty(preview.SelectedSubChoiceId)
            ? root
            : Path.Combine(root, preview.SelectedSubChoiceId.Replace('/', Path.DirectorySeparatorChar));

        var all = ModPackageInspector.EnumerateCleanFiles(baseDir).ToArray();
        var hasPluginSub = all.Any(f =>
            Path.GetRelativePath(baseDir, f).Replace('\\', '/').Contains("BepInEx/plugins/", StringComparison.OrdinalIgnoreCase));

        if (hasPluginSub)
        {
            Directory.CreateDirectory(preview.TargetDirectory);
            foreach (var file in all)
            {
                ct.ThrowIfCancellationRequested();
                var rel = Path.GetRelativePath(baseDir, file).Replace('\\', '/');
                var idx = rel.IndexOf("BepInEx/plugins/", StringComparison.OrdinalIgnoreCase);
                if (idx < 0) continue;

                var destRel = rel[(idx + "BepInEx/plugins/".Length)..];
                var dest = Path.Combine(preview.TargetDirectory, destRel.Replace('/', Path.DirectorySeparatorChar));
                CopyWithDirs(file, dest);
                installedFiles.Add(destRel);
            }
        }
        else
        {
            installedFiles.AddRange(CopyTree(baseDir, preview.TargetDirectory, ct));
        }
    }

    private static void InstallSkinTree(string root, string targetDir, List<string> installedFiles, CancellationToken ct)
    {
        var skinJson = ModPackageInspector.EnumerateCleanFiles(root)
            .First(f => Path.GetFileName(f).Equals("skin.json", StringComparison.OrdinalIgnoreCase));
        var skinRoot = Path.GetDirectoryName(skinJson)!;
        installedFiles.AddRange(CopyTree(skinRoot, targetDir, ct));
    }

    private static void InstallFmfFiles(string root, string targetDir, List<string> installedFiles, CancellationToken ct)
    {
        Directory.CreateDirectory(targetDir);
        var fmfAll = ModPackageInspector.EnumerateCleanFiles(root)
            .Where(f => f.EndsWith(".fmf", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        var nonLegacy = fmfAll.Where(f => !ModPackageInspector.IsInsideLegacyFolder(root, f)).ToArray();
        var toCopy = nonLegacy.Length > 0 ? nonLegacy : fmfAll;

        foreach (var file in toCopy)
        {
            ct.ThrowIfCancellationRequested();
            var name = Path.GetFileName(file);
            File.Copy(file, Path.Combine(targetDir, name), overwrite: true);
            installedFiles.Add(name);
        }
    }

    private static async Task<string> InstallCoreFileModAsync(
        GameInstallation install,
        string root,
        ModInstallPreview preview,
        string modId,
        string? backupRootDir,
        List<string> installedFiles,
        CancellationToken ct)
    {
        var backupRoot = backupRootDir ?? Path.Combine(FileOperations.GetDefaultAppDataDir(), "backups");
        var coreBackupDir = Path.Combine(backupRoot, FileOperations.ComputeInstallId(install.ResolvedPath), "core-mods", modId);
        Directory.CreateDirectory(coreBackupDir);

        var all = ModPackageInspector.EnumerateCleanFiles(root).ToArray();
        var targets = new List<(string Src, string Rel)>();

        var simatch = all.FirstOrDefault(f => Path.GetFileName(f).Equals("simatch.fmf", StringComparison.OrdinalIgnoreCase));
        var portraits = all.FirstOrDefault(f => Path.GetFileName(f).Equals("portraits_assets_all.bundle", StringComparison.OrdinalIgnoreCase));
        if (simatch is not null)
        {
            targets.Add((simatch, "simatch.fmf"));
        }
        else if (portraits is not null)
        {
            targets.Add((portraits, "portraits_assets_all.bundle"));
        }
        else
        {
            foreach (var f in all.Where(f => f.EndsWith(".bundle", StringComparison.OrdinalIgnoreCase)))
            {
                var rel = Path.GetRelativePath(root, f).Replace('\\', '/');
                var idx = rel.IndexOf("StreamingAssets/", StringComparison.OrdinalIgnoreCase);
                if (idx >= 0)
                    targets.Add((f, rel[(idx + "StreamingAssets/".Length)..]));
            }
        }

        foreach (var (src, rel) in targets)
        {
            ct.ThrowIfCancellationRequested();
            var dest = Path.Combine(preview.TargetDirectory, rel.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(dest))
            {
                var bkp = Path.Combine(coreBackupDir, rel.Replace('/', Path.DirectorySeparatorChar));
                CopyWithDirs(dest, bkp);
            }
            CopyWithDirs(src, dest);
            installedFiles.Add(rel);
        }

        await Task.CompletedTask.ConfigureAwait(false);
        return coreBackupDir;
    }

    private static List<string> CopyTree(string sourceRoot, string targetRoot, CancellationToken ct)
    {
        var copied = new List<string>();
        Directory.CreateDirectory(targetRoot);
        foreach (var file in ModPackageInspector.EnumerateCleanFiles(sourceRoot))
        {
            ct.ThrowIfCancellationRequested();
            var rel = Path.GetRelativePath(sourceRoot, file).Replace('\\', '/');
            var dest = Path.Combine(targetRoot, rel.Replace('/', Path.DirectorySeparatorChar));
            CopyWithDirs(file, dest);
            copied.Add(rel);
        }
        return copied;
    }

    private static void CopyWithDirs(string src, string dest)
    {
        var parent = Path.GetDirectoryName(dest);
        if (!string.IsNullOrEmpty(parent))
            Directory.CreateDirectory(parent);
        File.Copy(src, dest, overwrite: true);
    }

    private static void CleanupEmptySubdirectories(string dir)
    {
        if (!Directory.Exists(dir))
            return;

        foreach (var sub in Directory.EnumerateDirectories(dir))
            CleanupEmptySubdirectories(sub);

        try
        {
            if (!Directory.EnumerateFileSystemEntries(dir).Any()
                && !dir.EndsWith("plugins", StringComparison.OrdinalIgnoreCase)
                && !dir.EndsWith("editor data", StringComparison.OrdinalIgnoreCase)
                && !dir.EndsWith("tactics", StringComparison.OrdinalIgnoreCase)
                && !dir.EndsWith("skins", StringComparison.OrdinalIgnoreCase)
                && !dir.EndsWith("graphics", StringComparison.OrdinalIgnoreCase))
                Directory.Delete(dir);
        }
        catch { }
    }
}
