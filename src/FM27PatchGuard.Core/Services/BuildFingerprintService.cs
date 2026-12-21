using FM27PatchGuard.Core.Models;

namespace FM27PatchGuard.Core.Services;

public sealed class BuildFingerprintService
{
    public const string PortraitsBundleRelativePath = "fm_Data/StreamingAssets/AddrData/portraits_assets_all.bundle";

    public async Task<BuildFingerprint> CaptureAsync(GameInstallation install, CancellationToken ct = default)
    {
        var fmExe = Path.Combine(install.ResolvedPath, "fm.exe");
        var gameAssembly = Path.Combine(install.ResolvedPath, "GameAssembly.dll");
        var portraits = Path.Combine(install.ResolvedPath, PortraitsBundleRelativePath.Replace('/', Path.DirectorySeparatorChar));

        var fmExeHash = await TryHashFileAsync(fmExe, ct).ConfigureAwait(false);
        var gameAssemblyHash = await TryHashFileAsync(gameAssembly, ct).ConfigureAwait(false);
        var portraitsHash = await TryHashFileAsync(portraits, ct).ConfigureAwait(false);

        return new BuildFingerprint
        {
            FmExeHash = fmExeHash,
            GameAssemblyHash = gameAssemblyHash,
            PortraitsBundleHash = portraitsHash,
            DatabaseVersions = install.DatabaseVersions.ToArray(),
            CapturedUtc = DateTimeOffset.UtcNow
        };
    }

    private static async Task<string?> TryHashFileAsync(string path, CancellationToken ct)
    {
        if (!File.Exists(path))
            return null;

        try
        {
            return await FileOperations.ComputeSha256Async(path, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            // Xbox Game Pass protects fm.exe from direct reads even in writable Content\ installs.
            return null;
        }
    }

    public PatchDriftReport EvaluateDrift(
        GameInstallation install,
        BuildFingerprint current,
        BuildFingerprint? baseline)
    {
        var restoredLicensing = RealNamesFixService.EnumerateRemainingLicensingFiles(install);
        var changed = new List<string>();
        bool binaryChanged = false;
        bool portraitsChanged = false;

        if (baseline is not null)
        {
            if (!HashesEqual(current.FmExeHash, baseline.FmExeHash))
            {
                changed.Add("fm.exe");
                binaryChanged = true;
            }
            if (!HashesEqual(current.GameAssemblyHash, baseline.GameAssemblyHash))
            {
                changed.Add("GameAssembly.dll");
                binaryChanged = true;
            }
            if (!HashesEqual(current.PortraitsBundleHash, baseline.PortraitsBundleHash))
            {
                changed.Add("portraits_assets_all.bundle");
                portraitsChanged = true;
            }
            if (!current.DatabaseVersions.SequenceEqual(baseline.DatabaseVersions, StringComparer.Ordinal))
            {
                changed.Add("database versions");
            }
        }

        bool needsReapply = restoredLicensing.Count > 0 || binaryChanged || portraitsChanged;

        string summary;
        if (restoredLicensing.Count > 0 && binaryChanged)
            summary = $"Game patch detected ({string.Join(", ", changed)}) and {restoredLicensing.Count} licensing file(s) restored";
        else if (restoredLicensing.Count > 0)
            summary = $"{restoredLicensing.Count} vanilla licensing file(s) present; Real Names Fix needs applying";
        else if (binaryChanged)
            summary = $"Game binary changed since baseline ({string.Join(", ", changed)}); verify plugin compatibility";
        else if (portraitsChanged)
            summary = "portraits_assets_all.bundle changed since baseline";
        else if (baseline is null)
            summary = "Clean baseline not saved yet (Real Names Fix looks applied)";
        else
            summary = "No patch drift detected";

        return new PatchDriftReport
        {
            GameBinaryChanged = binaryChanged,
            PortraitsBundleChanged = portraitsChanged,
            RestoredLicensingFiles = restoredLicensing,
            ChangedComponents = changed,
            NeedsReapply = needsReapply,
            Summary = summary
        };
    }

    private static bool HashesEqual(string? a, string? b)
        => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
