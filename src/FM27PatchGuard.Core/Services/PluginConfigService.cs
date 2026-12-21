using FM27PatchGuard.Core.Models;

namespace FM27PatchGuard.Core.Services;

public sealed class PluginConfigService
{
    public static readonly string[] ValidFootCaModes = ["full", "mild", "observe", "off"];
    public static readonly string[] ValidFootCaScopes = ["global", "human_club"];

    public FootCaFreeConfig ReadFootCaFreeConfig(GameInstallation install)
    {
        var path = GetFootCaConfigPath(install);
        if (!File.Exists(path))
        {
            return new FootCaFreeConfig
            {
                IsInstalled = false,
                ConfigPath = path,
                Mode = "mild",
                Scope = "global"
            };
        }

        var mode = "mild";
        var scope = "global";
        foreach (var raw in File.ReadAllLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
                continue;

            if (line.StartsWith("mode ", StringComparison.OrdinalIgnoreCase))
                mode = line["mode ".Length..].Trim().ToLowerInvariant();
            else if (line.StartsWith("scope ", StringComparison.OrdinalIgnoreCase))
                scope = line["scope ".Length..].Trim().ToLowerInvariant();
        }

        return new FootCaFreeConfig
        {
            IsInstalled = true,
            ConfigPath = path,
            Mode = ValidFootCaModes.Contains(mode) ? mode : "mild",
            Scope = ValidFootCaScopes.Contains(scope) ? scope : "global"
        };
    }

    public FootCaFreeConfig WriteFootCaFreeConfig(GameInstallation install, string mode, string scope)
    {
        var normMode = (mode ?? "").Trim().ToLowerInvariant();
        var normScope = (scope ?? "").Trim().ToLowerInvariant();

        if (!ValidFootCaModes.Contains(normMode))
            throw new ArgumentException($"Invalid Foot-Free CA mode: {mode}. Expected one of: {string.Join(", ", ValidFootCaModes)}.");

        if (!ValidFootCaScopes.Contains(normScope))
            throw new ArgumentException($"Invalid Foot-Free CA scope: {scope}. Expected one of: {string.Join(", ", ValidFootCaScopes)}.");

        var path = GetFootCaConfigPath(install);
        var lines = File.Exists(path) ? File.ReadAllLines(path).ToList() : [];

        bool updatedMode = false;
        bool updatedScope = false;
        for (int i = 0; i < lines.Count; i++)
        {
            var trimmed = lines[i].Trim();
            if (trimmed.StartsWith("mode ", StringComparison.OrdinalIgnoreCase))
            {
                lines[i] = $"mode {normMode}";
                updatedMode = true;
            }
            else if (trimmed.StartsWith("scope ", StringComparison.OrdinalIgnoreCase))
            {
                lines[i] = $"scope {normScope}";
                updatedScope = true;
            }
        }

        if (!updatedMode)
            lines.Add($"mode {normMode}");
        if (!updatedScope)
            lines.Add($"scope {normScope}");

        FileOperations.WriteTextAtomic(path, string.Join(Environment.NewLine, lines) + Environment.NewLine);
        return new FootCaFreeConfig
        {
            IsInstalled = true,
            ConfigPath = path,
            Mode = normMode,
            Scope = normScope
        };
    }

    public BepInExConsoleConfig ReadBepInExConsoleConfig(GameInstallation install)
    {
        var path = GetBepInExConfigPath(install);
        if (!File.Exists(path))
        {
            return new BepInExConsoleConfig
            {
                HasConfigFile = false,
                ConfigPath = path,
                IsEnabled = false
            };
        }

        bool inSection = false;
        bool enabled = true;
        foreach (var raw in File.ReadAllLines(path))
        {
            var trimmed = raw.Trim();
            if (trimmed.StartsWith('[') && trimmed.EndsWith(']'))
            {
                inSection = trimmed.Equals("[Logging.Console]", StringComparison.OrdinalIgnoreCase);
                continue;
            }

            if (inSection && trimmed.StartsWith("Enabled", StringComparison.OrdinalIgnoreCase))
            {
                var eq = trimmed.IndexOf('=');
                if (eq > 0 && bool.TryParse(trimmed[(eq + 1)..].Trim(), out var parsed))
                {
                    enabled = parsed;
                    break;
                }
            }
        }

        return new BepInExConsoleConfig
        {
            HasConfigFile = true,
            ConfigPath = path,
            IsEnabled = enabled
        };
    }

    public BepInExConsoleConfig SetBepInExConsoleEnabled(GameInstallation install, bool enabled)
    {
        var path = GetBepInExConfigPath(install);
        if (!File.Exists(path))
            throw new FileNotFoundException($"BepInEx config not found: {path}");

        var lines = File.ReadAllLines(path).ToList();
        var valueText = enabled ? "true" : "false";
        int sectionStart = -1;
        int sectionEnd = lines.Count;
        bool updated = false;

        for (int i = 0; i < lines.Count; i++)
        {
            var trimmed = lines[i].Trim();
            if (trimmed.StartsWith('[') && trimmed.EndsWith(']'))
            {
                if (sectionStart >= 0)
                {
                    sectionEnd = i;
                    break;
                }

                if (trimmed.Equals("[Logging.Console]", StringComparison.OrdinalIgnoreCase))
                    sectionStart = i;
                continue;
            }

            if (sectionStart >= 0 && trimmed.StartsWith("Enabled", StringComparison.OrdinalIgnoreCase))
            {
                var eq = trimmed.IndexOf('=');
                if (eq > 0 && trimmed[..eq].Trim().Equals("Enabled", StringComparison.OrdinalIgnoreCase))
                {
                    lines[i] = $"Enabled = {valueText}";
                    updated = true;
                    break;
                }
            }
        }

        if (!updated)
        {
            if (sectionStart >= 0)
            {
                lines.Insert(sectionEnd, $"Enabled = {valueText}");
            }
            else
            {
                if (lines.Count > 0 && !string.IsNullOrWhiteSpace(lines[^1]))
                    lines.Add("");
                lines.Add("[Logging.Console]");
                lines.Add($"Enabled = {valueText}");
            }
        }

        FileOperations.WriteTextAtomic(path, string.Join(Environment.NewLine, lines) + Environment.NewLine);
        return new BepInExConsoleConfig
        {
            HasConfigFile = true,
            ConfigPath = path,
            IsEnabled = enabled
        };
    }

    private static string GetFootCaConfigPath(GameInstallation install)
        => Path.Combine(install.ResolvedPath, "BepInEx", "plugins", "FM27FootCaFree", "foot_ca_free.cfg");

    private static string GetBepInExConfigPath(GameInstallation install)
        => Path.Combine(install.ResolvedPath, "BepInEx", "config", "BepInEx.cfg");
}
