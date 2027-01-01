using FM27PatchGuard.Core.Models;

namespace FM27PatchGuard.Core.Services;

public sealed class DatabaseDiffService
{
    private static readonly string[] KnownVanillaKeepFiles = ["thai.lnc", "readme.txt"];

    private readonly ProcessGuardService _processGuard;

    public DatabaseDiffService(ProcessGuardService processGuard)
    {
        _processGuard = processGuard;
    }

    public DatabaseDiffReport CompareLatestVersions(GameInstallation install)
    {
        if (install.DatabaseVersions.Count == 0)
        {
            return new DatabaseDiffReport
            {
                NewestDbVersion = "-",
                AddedFiles = [],
                RemovedFiles = [],
                UnknownCandidates = [],
                Summary = "No database folders found."
            };
        }

        var newestVer = install.DatabaseVersions[0];
        var prevVer = install.DatabaseVersions.Count > 1 ? install.DatabaseVersions[1] : null;

        var newestMap = ScanDbFiles(Path.Combine(install.DbRootPath, newestVer));
        var prevMap = prevVer is null
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : ScanDbFiles(Path.Combine(install.DbRootPath, prevVer));

        var knownBlockers = BuildKnownBlockerSet();
        var added = new List<DbDiffEntry>();
        foreach (var (rel, fullPath) in newestMap.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
        {
            if (prevVer is not null && prevMap.ContainsKey(rel))
                continue;

            var isDisabled = fullPath.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase);
            var cleanRel = isDisabled ? rel[..^".disabled".Length] : rel;
            var fileName = Path.GetFileName(cleanRel);
            bool isBlocker = knownBlockers.Contains(fileName);
            bool isFix = IsKnownRealNamesFixFile(fileName);
            bool isUnknown = !isBlocker && !isFix && !KnownVanillaKeepFiles.Contains(fileName, StringComparer.OrdinalIgnoreCase)
                             && (cleanRel.EndsWith(".lnc", StringComparison.OrdinalIgnoreCase)
                                 || cleanRel.EndsWith(".dbc", StringComparison.OrdinalIgnoreCase)
                                 || cleanRel.EndsWith(".edt", StringComparison.OrdinalIgnoreCase));

            added.Add(new DbDiffEntry
            {
                RelativePath = rel,
                FullPath = fullPath,
                IsKnownLicensingBlocker = isBlocker,
                IsKnownRealNamesFix = isFix,
                IsUnknownNewFile = isUnknown,
                IsDisabled = isDisabled
            });
        }

        var removed = prevVer is null
            ? []
            : prevMap.Keys.Where(k => !newestMap.ContainsKey(k)).OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToArray();

        var unknowns = added.Where(a => a.IsUnknownNewFile).ToArray();
        var summary = prevVer is null
            ? $"DB {newestVer}: {added.Count} file(s) scanned, {unknowns.Length} non-standard licensing candidate(s)."
            : $"DB {prevVer} -> {newestVer}: {added.Count} added, {removed.Length} removed, {unknowns.Length} unknown candidate(s).";

        return new DatabaseDiffReport
        {
            NewestDbVersion = newestVer,
            PreviousDbVersion = prevVer,
            AddedFiles = added,
            RemovedFiles = removed,
            UnknownCandidates = unknowns,
            Summary = summary
        };
    }

    public string ToggleDbFileDisabled(GameInstallation install, string filePath)
    {
        _processGuard.EnsureGameNotRunning();

        var full = Path.GetFullPath(filePath);
        var trimmedRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(install.DbRootPath));
        var dbRoot = Path.EndsInDirectorySeparator(trimmedRoot)
            ? trimmedRoot
            : trimmedRoot + Path.DirectorySeparatorChar;
        var comparison = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        if (!full.StartsWith(dbRoot, comparison))
            throw new InvalidOperationException($"Refusing to modify file outside database root: {full}");

        if (!File.Exists(full))
            throw new FileNotFoundException($"Database file not found: {full}");

        string dest = full.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase)
            ? full[..^".disabled".Length]
            : full + ".disabled";

        File.Move(full, dest, overwrite: true);
        return dest;
    }

    private static Dictionary<string, string> ScanDbFiles(string dbDir)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var sub in new[] { "dbc", "edt", "lnc" })
        {
            var dir = Path.Combine(dbDir, sub);
            if (!Directory.Exists(dir))
                continue;

            foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(dbDir, file).Replace('\\', '/');
                map[rel] = file;
            }
        }
        return map;
    }

    private static HashSet<string> BuildKnownBlockerSet()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "fake.edt" };
        foreach (var f in RealNamesFixService.LncAllFilesToDelete) set.Add(f);
        foreach (var f in RealNamesFixService.DbcRootFilesToDelete) set.Add(f);
        foreach (var f in RealNamesFixService.DbcPermanentFilesToDelete) set.Add(f);
        foreach (var f in RealNamesFixService.LanguageDbcFilesToDelete) set.Add(f);
        return set;
    }

    private static bool IsKnownRealNamesFixFile(string fileName)
        => fileName.Contains("FMScout", StringComparison.OrdinalIgnoreCase)
           || fileName.Contains("Sortitoutsi", StringComparison.OrdinalIgnoreCase)
           || fileName.Contains("Real Name", StringComparison.OrdinalIgnoreCase);
}
