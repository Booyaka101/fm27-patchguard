using FM27PatchGuard.Core.Models;

namespace FM27PatchGuard.Core.Services;

public sealed class EditorDataService
{
    private readonly ProcessGuardService _processGuard;

    public EditorDataService(ProcessGuardService processGuard)
    {
        _processGuard = processGuard;
    }

    public IReadOnlyList<EditorDataFileInfo> Scan(GameInstallation install)
    {
        var enabledDir = Path.Combine(install.UserDataPath, "editor data");
        var disabledDir = Path.Combine(install.UserDataPath, "editor data_disabled");

        var list = new List<EditorDataFileInfo>();
        list.AddRange(ReadFolder(enabledDir, isEnabled: true));
        list.AddRange(ReadFolder(disabledDir, isEnabled: false));

        return list.OrderByDescending(f => f.IsEnabled).ThenBy(f => f.FileName, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public EditorDataFileInfo SetEnabled(GameInstallation install, EditorDataFileInfo file, bool enabled)
    {
        _processGuard.EnsureGameNotRunning();

        if (file.IsEnabled == enabled)
            return file;

        var destDir = Path.Combine(install.UserDataPath, enabled ? "editor data" : "editor data_disabled");
        Directory.CreateDirectory(destDir);
        var dest = Path.Combine(destDir, file.FileName);
        if (File.Exists(dest))
            throw new IOException($"Destination file already exists: {dest}");

        File.Move(file.FullPath, dest);
        return file with { FullPath = dest, IsEnabled = enabled };
    }

    public IReadOnlyList<DiagnosticIssue> CollectIssues(IReadOnlyList<EditorDataFileInfo> files)
    {
        var issues = new List<DiagnosticIssue>();
        var enabled = files.Where(f => f.IsEnabled).ToArray();

        bool hasSortitoutsiLic = enabled.Any(f => f.FileName.Contains("Sortitoutsi", StringComparison.OrdinalIgnoreCase) && f.FileName.Contains("License", StringComparison.OrdinalIgnoreCase));
        bool hasFmScoutLic = enabled.Any(f => f.FileName.Contains("FMScout", StringComparison.OrdinalIgnoreCase) && (f.FileName.Contains("Name", StringComparison.OrdinalIgnoreCase) || f.FileName.Contains("Fix", StringComparison.OrdinalIgnoreCase)));
        if (hasSortitoutsiLic && hasFmScoutLic)
        {
            issues.Add(new DiagnosticIssue
            {
                Severity = IssueSeverity.Warning,
                Code = "EDITOR_DUPLICATE_LICENSE_FIX",
                Title = "Multiple licensing fix .fmf files active",
                Detail = "Both Sortitoutsi and FM Scout editor data license fixes are enabled at the same time.",
                FixHint = "Disable one set in Graphics & Data to prevent conflicting club name overrides."
            });
        }

        var englandFiles = enabled.Where(f => f.FileName.Contains("England", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (englandFiles.Length > 1)
        {
            issues.Add(new DiagnosticIssue
            {
                Severity = IssueSeverity.Warning,
                Code = "EDITOR_DUPLICATE_ENGLAND",
                Title = "Multiple England league files active",
                Detail = string.Join(", ", englandFiles.Select(f => f.FileName)),
                FixHint = "Only enable one England pyramid file per new save."
            });
        }

        return issues;
    }

    private static IEnumerable<EditorDataFileInfo> ReadFolder(string dir, bool isEnabled)
    {
        if (!Directory.Exists(dir))
            yield break;

        foreach (var path in Directory.EnumerateFiles(dir, "*.fmf"))
        {
            var fi = new FileInfo(path);
            var conflict = fi.Name.Contains("England", StringComparison.OrdinalIgnoreCase)
                ? "England"
                : fi.Name.Contains("License", StringComparison.OrdinalIgnoreCase)
                    ? "LicenseFix"
                    : null;

            yield return new EditorDataFileInfo
            {
                FileName = fi.Name,
                FullPath = fi.FullName,
                IsEnabled = isEnabled,
                SizeBytes = fi.Length,
                ConflictGroup = conflict
            };
        }
    }
}
