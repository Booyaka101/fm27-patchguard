using System.IO.Compression;
using FM27PatchGuard.Core.Models;

namespace FM27PatchGuard.Core.Services;

public sealed class RealNamesFixService
{
    public static readonly string[] LncAllFilesToDelete =
    [
        "fake.lnc",
        "ac milan (wom).lnc",
        "acc Inter unlic 24.lnc",
        "acmilan unlic 24.lnc",
        "inter (wom).lnc",
        "inter unlic 24.lnc",
        "japanese names.lnc",
        "lazio (wom).lnc",
        "lic_dan_swe_fra.lnc",
        "licensing club name_fm24.lnc",
        "men lazio.lnc",
        "men.atalanta.lnc",
        "inter u23 (men).lnc",
        "atalanta u23 (men).lnc"
    ];

    public static readonly string[] DbcRootFilesToDelete = ["germany.dbc"];

    public static readonly string[] DbcPermanentFilesToDelete =
    [
        "1_japan_removed_clubs.dbc",
        "j_league_non_player_random_names_fm27 1.dbc",
        "shonan_randomised_names.dbc",
        "brazil_kits.dbc",
        "brazil_wf_random kits_fm27.dbc",
        "fm_27_italy_kits.dbc",
        "fm27_remove_players ars.dbc",
        "japan_fake.dbc"
    ];

    public static readonly string[] LanguageDbcFilesToDelete =
    [
        "Licensing2.dbc",
        "Licensing2_chn.dbc"
    ];

    private readonly ProcessGuardService _processGuard;
    private readonly BackupService _backupService;

    public RealNamesFixService(ProcessGuardService processGuard, BackupService backupService)
    {
        _processGuard = processGuard;
        _backupService = backupService;
    }

    public static IReadOnlyList<string> EnumerateRemainingLicensingFiles(GameInstallation install)
    {
        var remaining = new List<string>();
        foreach (var dbVer in install.DatabaseVersions)
        {
            var dbDir = Path.Combine(install.DbRootPath, dbVer);
            if (!Directory.Exists(Path.Combine(dbDir, "lnc")))
                continue;

            void Check(string relPath)
            {
                if (File.Exists(Path.Combine(dbDir, relPath)))
                    remaining.Add(Path.Combine(dbVer, relPath).Replace('\\', '/'));
            }

            foreach (var f in LncAllFilesToDelete)
                Check(Path.Combine("lnc", "all", f));

            Check(Path.Combine("edt", "permanent", "fake.edt"));

            foreach (var f in DbcRootFilesToDelete)
                Check(Path.Combine("dbc", f));

            foreach (var f in DbcPermanentFilesToDelete)
                Check(Path.Combine("dbc", "permanent", f));

            foreach (var f in LanguageDbcFilesToDelete)
            {
                Check(Path.Combine("dbc", "permanent", "language", f));
                Check(Path.Combine("dbc", "permanent", f));
            }
        }
        return remaining;
    }

    public RealNamesStatus InspectStatus(GameInstallation install)
    {
        var remaining = EnumerateRemainingLicensingFiles(install);
        var installedFixes = new List<string>();

        var newestDb = install.DatabaseVersions.FirstOrDefault();
        if (newestDb is not null)
        {
            var lncAll = Path.Combine(install.DbRootPath, newestDb, "lnc", "all");
            if (Directory.Exists(lncAll))
            {
                foreach (var file in Directory.EnumerateFiles(lncAll, "*.lnc"))
                {
                    var name = Path.GetFileName(file);
                    if (!name.Equals("thai.lnc", StringComparison.OrdinalIgnoreCase)
                        && !LncAllFilesToDelete.Contains(name, StringComparer.OrdinalIgnoreCase))
                        installedFixes.Add(name);
                }
            }

            var dbcPerm = Path.Combine(install.DbRootPath, newestDb, "dbc", "permanent");
            if (Directory.Exists(dbcPerm))
            {
                var tableFix = Path.Combine(dbcPerm, "FM27 Table Names by FMScout.dbc");
                if (File.Exists(tableFix))
                    installedFixes.Add("FM27 Table Names by FMScout.dbc");
            }
        }

        var isApplied = remaining.Count == 0 && installedFixes.Count > 0;
        var summary = isApplied
            ? $"Applied ({installedFixes.Count} fix file(s) active, 0 licensing blockers remaining)"
            : remaining.Count > 0
                ? $"Needs reapply ({remaining.Count} vanilla licensing file(s) present)"
                : "No Real Names Fix files detected";

        return new RealNamesStatus
        {
            IsApplied = isApplied,
            RemainingLicensingFileCount = remaining.Count,
            RemainingLicensingFiles = remaining,
            InstalledFixFiles = installedFixes.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray(),
            Summary = summary
        };
    }

    public async Task<(int DeletedCount, int CopiedCount, string Layout)> ApplyAsync(
        GameInstallation install,
        string sourceZipOrFolder,
        string? backupRootDir = null,
        CancellationToken ct = default)
    {
        _processGuard.EnsureGameNotRunning();

        if (!install.IsWritable)
            throw new UnauthorizedAccessException($"Game directory is not writable: {install.ResolvedPath}");

        if (!_backupService.HasBackup(install, backupRootDir))
            await _backupService.CreateVanillaBackupAsync(install, includePortraitsBundle: false, backupRootDir, ct).ConfigureAwait(false);

        string? tempDir = null;
        string rootDir;
        try
        {
            if (File.Exists(sourceZipOrFolder) && sourceZipOrFolder.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                tempDir = Path.Combine(Path.GetTempPath(), $"fm27-patchguard-rnf-{Guid.NewGuid():N}");
                ZipFile.ExtractToDirectory(sourceZipOrFolder, tempDir);
                rootDir = UnwrapSingleFolder(tempDir);
            }
            else if (Directory.Exists(sourceZipOrFolder))
            {
                rootDir = sourceZipOrFolder;
            }
            else
            {
                throw new FileNotFoundException($"Real Names Fix source not found: {sourceZipOrFolder}");
            }

            var hasFmScoutLayout = File.Exists(Path.Combine(rootDir, "FM27 Fix by FMScout.lnc"))
                                   || File.Exists(Path.Combine(rootDir, "FM27 Club Names by FMScout.lnc"));
            var hasFolderLayout = Directory.Exists(Path.Combine(rootDir, "lnc"))
                                  || Directory.Exists(Path.Combine(rootDir, "dbc"))
                                  || Directory.Exists(Path.Combine(rootDir, "edt"));

            if (!hasFmScoutLayout && !hasFolderLayout)
                throw new InvalidDataException("Unrecognized Real Names Fix layout. Expected FM Scout .lnc/.dbc files or Sortitoutsi dbc/edt/lnc folders.");

            int deleted = 0;
            int copied = 0;

            foreach (var dbVer in install.DatabaseVersions)
            {
                ct.ThrowIfCancellationRequested();
                var dbDir = Path.Combine(install.DbRootPath, dbVer);
                if (!Directory.Exists(Path.Combine(dbDir, "lnc")))
                    continue;

                deleted += DeleteKnownLicensingFiles(dbDir);

                if (hasFmScoutLayout)
                {
                    var lncAll = Path.Combine(dbDir, "lnc", "all");
                    Directory.CreateDirectory(lncAll);
                    foreach (var lncFile in Directory.EnumerateFiles(rootDir, "*.lnc"))
                    {
                        File.Copy(lncFile, Path.Combine(lncAll, Path.GetFileName(lncFile)), overwrite: true);
                        copied++;
                    }

                    if (dbVer.StartsWith("27", StringComparison.Ordinal))
                    {
                        var dbcPerm = Path.Combine(dbDir, "dbc", "permanent");
                        Directory.CreateDirectory(dbcPerm);
                        foreach (var dbcFile in Directory.EnumerateFiles(rootDir, "*.dbc"))
                        {
                            File.Copy(dbcFile, Path.Combine(dbcPerm, Path.GetFileName(dbcFile)), overwrite: true);
                            copied++;
                        }
                    }
                }
                else
                {
                    foreach (var sub in new[] { "dbc", "edt", "lnc" })
                    {
                        var srcSub = Path.Combine(rootDir, sub);
                        if (!Directory.Exists(srcSub))
                            continue;
                        copied += CopyDirectoryRecursive(srcSub, Path.Combine(dbDir, sub));
                    }
                }
            }

            var layout = hasFmScoutLayout ? "FM Scout" : "dbc/edt/lnc folders";
            return (deleted, copied, layout);
        }
        finally
        {
            if (tempDir is not null && Directory.Exists(tempDir))
            {
                try { Directory.Delete(tempDir, recursive: true); } catch { }
            }
        }
    }

    private static int DeleteKnownLicensingFiles(string dbDir)
    {
        int deleted = 0;

        void TryRemove(string path)
        {
            if (!File.Exists(path))
                return;
            File.Delete(path);
            deleted++;
        }

        foreach (var f in LncAllFilesToDelete)
            TryRemove(Path.Combine(dbDir, "lnc", "all", f));

        TryRemove(Path.Combine(dbDir, "edt", "permanent", "fake.edt"));

        foreach (var f in DbcRootFilesToDelete)
            TryRemove(Path.Combine(dbDir, "dbc", f));

        foreach (var f in DbcPermanentFilesToDelete)
            TryRemove(Path.Combine(dbDir, "dbc", "permanent", f));

        foreach (var f in LanguageDbcFilesToDelete)
        {
            TryRemove(Path.Combine(dbDir, "dbc", "permanent", "language", f));
            TryRemove(Path.Combine(dbDir, "dbc", "permanent", f));
        }

        return deleted;
    }

    private static int CopyDirectoryRecursive(string sourceDir, string targetDir)
    {
        int count = 0;
        Directory.CreateDirectory(targetDir);
        foreach (var file in Directory.EnumerateFiles(sourceDir, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(sourceDir, file);
            var dest = Path.Combine(targetDir, rel);
            var destParent = Path.GetDirectoryName(dest);
            if (!string.IsNullOrEmpty(destParent))
                Directory.CreateDirectory(destParent);
            File.Copy(file, dest, overwrite: true);
            count++;
        }
        return count;
    }

    private static string UnwrapSingleFolder(string dir)
    {
        var files = Directory.GetFiles(dir);
        var subdirs = Directory.GetDirectories(dir);
        if (files.Length == 0 && subdirs.Length == 1)
            return subdirs[0];
        return dir;
    }
}
