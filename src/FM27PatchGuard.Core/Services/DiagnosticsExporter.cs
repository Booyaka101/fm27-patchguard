using System.Runtime.InteropServices;
using System.Text;
using FM27PatchGuard.Core.Models;

namespace FM27PatchGuard.Core.Services;

public sealed class DiagnosticsExporter
{
    public string BuildSanitizedReport(
        GameInstallation install,
        BuildFingerprint fingerprint,
        PatchDriftReport drift,
        RealNamesStatus realNames,
        BepInExStatus bepInEx,
        IReadOnlyList<GraphicsPackInfo> graphicsPacks,
        IReadOnlyList<EditorDataFileInfo> editorData,
        IReadOnlyList<DiagnosticIssue> issues)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# FM27 PatchGuard Diagnostic Report");
        sb.AppendLine();
        sb.AppendLine($"- Generated (UTC): `{DateTimeOffset.UtcNow:yyyy-MM-dd HH:mm:ss}`");
        sb.AppendLine($"- OS: `{RuntimeInformation.OSDescription}` ({RuntimeInformation.OSArchitecture})");
        sb.AppendLine($"- Storefront: **{install.StorefrontLabel}**");
        sb.AppendLine($"- Version label: `{install.DetectedVersionLabel}`");
        sb.AppendLine($"- Install path: `{Sanitize(install.ResolvedPath)}`");
        sb.AppendLine($"- User data path: `{Sanitize(install.UserDataPath)}`");
        if (install.IsProton)
            sb.AppendLine($"- Proton prefix: `{Sanitize(install.ProtonPrefixPath!)}`");
        sb.AppendLine($"- Writable: `{install.IsWritable}` (Locked WindowsApps: `{install.IsLockedWindowsApps}`)");
        sb.AppendLine($"- Database folders: `{string.Join(", ", install.DatabaseVersions)}`");
        sb.AppendLine();

        sb.AppendLine("## Build Fingerprint");
        sb.AppendLine($"- `fm.exe`: `{FormatHash(fingerprint.FmExeHash, Path.Combine(install.ResolvedPath, "fm.exe"))}`");
        sb.AppendLine($"- `GameAssembly.dll`: `{FormatHash(fingerprint.GameAssemblyHash, Path.Combine(install.ResolvedPath, "GameAssembly.dll"))}`");
        sb.AppendLine($"- `portraits_assets_all.bundle`: `{FormatHash(fingerprint.PortraitsBundleHash, Path.Combine(install.ResolvedPath, BuildFingerprintService.PortraitsBundleRelativePath.Replace('/', Path.DirectorySeparatorChar)))}`");
        sb.AppendLine($"- Drift status: {drift.Summary}");
        sb.AppendLine($"- Real Names Fix: {realNames.Summary}");
        sb.AppendLine();

        sb.AppendLine($"## BepInEx ({bepInEx.KindLabel})");
        sb.AppendLine($"- `winhttp.dll`: `{bepInEx.HasWinhttpDll}` | `version.dll`: `{bepInEx.HasVersionDll}` | `doorstop_config.ini`: `{bepInEx.HasDoorstopConfig}`");
        foreach (var p in bepInEx.Plugins)
            sb.AppendLine($"- [{(p.IsEnabled ? "ON" : "OFF")}] **{p.Name}** ({p.LogHealth}): {Sanitize(p.LogSummary)}");
        sb.AppendLine();

        sb.AppendLine($"## Graphics Packs ({graphicsPacks.Count})");
        foreach (var g in graphicsPacks)
        {
            var flags = new List<string>();
            if (g.InvalidXmlFiles.Count > 0) flags.Add($"invalid-xml:{g.InvalidXmlFiles.Count}");
            if (g.IsDoubleNested) flags.Add("double-nested");
            if (g.HasCloudPlaceholders) flags.Add("cloud-placeholder");
            var flagText = flags.Count > 0 ? $" [{string.Join(", ", flags)}]" : "";
            sb.AppendLine($"- **{g.Name}** ({g.Category}, `config.xml`: {g.ConfigXmlCount}){flagText}");
        }
        sb.AppendLine();

        sb.AppendLine($"## Editor Data ({editorData.Count(e => e.IsEnabled)} enabled / {editorData.Count} total)");
        sb.AppendLine();

        sb.AppendLine($"## Issues ({issues.Count})");
        if (issues.Count == 0)
        {
            sb.AppendLine("- None");
        }
        else
        {
            foreach (var issue in issues)
            {
                sb.AppendLine($"- [{issue.Severity}] **{issue.Title}** (`{issue.Code}`): {Sanitize(issue.Detail)}");
                if (!string.IsNullOrWhiteSpace(issue.FixHint))
                    sb.AppendLine($"  - Fix: {Sanitize(issue.FixHint)}");
            }
        }

        return sb.ToString();
    }

    public static string Sanitize(string input)
    {
        if (string.IsNullOrEmpty(input))
            return input;

        var result = input;
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrEmpty(profile))
            result = result.Replace(profile, "<USER_HOME>", StringComparison.OrdinalIgnoreCase);

        var user = Environment.UserName;
        if (!string.IsNullOrEmpty(user) && user.Length >= 3)
        {
            result = result.Replace($@"\{user}\", @"\<USER>\", StringComparison.OrdinalIgnoreCase);
            result = result.Replace($"/{user}/", "/<USER>/", StringComparison.OrdinalIgnoreCase);
        }

        return result;
    }

    private static string FormatHash(string? hash, string fullPath)
    {
        if (!string.IsNullOrEmpty(hash))
            return hash.Length > 16 ? hash[..16] + "..." : hash;
        return File.Exists(fullPath) ? "protected (Game Pass)" : "missing";
    }
}
