using FM27PatchGuard.Core.Models;

namespace FM27PatchGuard.Core.Services;

public sealed class BepInExConfigStudioService
{
    public IReadOnlyList<BepInExConfigFile> ScanConfigFiles(GameInstallation install)
    {
        var configDir = Path.Combine(install.ResolvedPath, "BepInEx", "config");
        if (!Directory.Exists(configDir))
            return [];

        return Directory.EnumerateFiles(configDir, "*.cfg")
            .OrderBy(p => Path.GetFileName(p).Equals("BepInEx.cfg", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
            .ThenBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
            .Select(ParseFile)
            .ToArray();
    }

    public BepInExConfigFile ParseFile(string filePath)
    {
        var fileName = Path.GetFileName(filePath);
        var lines = File.ReadAllLines(filePath);

        string displayName = Path.GetFileNameWithoutExtension(fileName);
        string? pluginGuid = null;
        string currentSection = "";
        var descriptionLines = new List<string>();
        string? rawType = null;
        string? defaultValue = null;
        var acceptableValues = new List<string>();
        var entries = new List<BepInExConfigEntry>();

        void ClearPending()
        {
            descriptionLines.Clear();
            rawType = null;
            defaultValue = null;
            acceptableValues.Clear();
        }

        for (int i = 0; i < lines.Length; i++)
        {
            var trimmed = lines[i].Trim();
            if (trimmed.Length == 0)
                continue;

            if (trimmed.StartsWith("## Settings file was created by plugin ", StringComparison.OrdinalIgnoreCase))
            {
                displayName = trimmed["## Settings file was created by plugin ".Length..].Trim();
                continue;
            }

            if (trimmed.StartsWith("## Plugin GUID:", StringComparison.OrdinalIgnoreCase))
            {
                pluginGuid = trimmed["## Plugin GUID:".Length..].Trim();
                continue;
            }

            if (trimmed.StartsWith('[') && trimmed.EndsWith(']') && trimmed.Length > 2)
            {
                currentSection = trimmed[1..^1].Trim();
                ClearPending();
                continue;
            }

            if (trimmed.StartsWith("##", StringComparison.Ordinal))
            {
                descriptionLines.Add(trimmed[2..].Trim());
                continue;
            }

            if (trimmed.StartsWith('#'))
            {
                var meta = trimmed[1..].Trim();
                if (meta.StartsWith("Setting type:", StringComparison.OrdinalIgnoreCase))
                    rawType = meta["Setting type:".Length..].Trim();
                else if (meta.StartsWith("Default value:", StringComparison.OrdinalIgnoreCase))
                    defaultValue = meta["Default value:".Length..].Trim();
                else if (meta.StartsWith("Acceptable values:", StringComparison.OrdinalIgnoreCase))
                {
                    acceptableValues.Clear();
                    var rawChoices = meta["Acceptable values:".Length..];
                    foreach (var choice in rawChoices.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                        acceptableValues.Add(choice);
                }
                continue;
            }

            var eq = trimmed.IndexOf('=');
            if (eq <= 0)
            {
                ClearPending();
                continue;
            }

            var key = trimmed[..eq].Trim();
            var value = trimmed[(eq + 1)..].Trim();
            var kind = InferKind(rawType, acceptableValues);

            entries.Add(new BepInExConfigEntry
            {
                Section = currentSection,
                Key = key,
                Value = value,
                DefaultValue = defaultValue,
                Description = string.Join(" ", descriptionLines.Where(d => d.Length > 0)),
                RawTypeName = rawType ?? "String",
                Kind = kind,
                AcceptableValues = acceptableValues.ToArray(),
                LineIndex = i
            });

            ClearPending();
        }

        return new BepInExConfigFile
        {
            FileName = fileName,
            FullPath = filePath,
            DisplayName = displayName,
            PluginGuid = pluginGuid,
            Entries = entries
        };
    }

    public BepInExConfigFile SaveChanges(
        BepInExConfigFile file,
        IReadOnlyDictionary<(string Section, string Key), string> updatedValues)
    {
        if (!File.Exists(file.FullPath))
            throw new FileNotFoundException($"Config file not found: {file.FullPath}");

        var lookup = new Dictionary<(string Section, string Key), string>(SectionKeyComparer.Instance);
        foreach (var kvp in updatedValues)
            lookup[kvp.Key] = kvp.Value;

        var lines = File.ReadAllLines(file.FullPath).ToList();
        string currentSection = "";
        for (int i = 0; i < lines.Count; i++)
        {
            var trimmed = lines[i].Trim();
            if (trimmed.StartsWith('[') && trimmed.EndsWith(']') && trimmed.Length > 2)
            {
                currentSection = trimmed[1..^1].Trim();
                continue;
            }

            if (trimmed.Length == 0 || trimmed.StartsWith('#'))
                continue;

            var eq = trimmed.IndexOf('=');
            if (eq <= 0)
                continue;

            var key = trimmed[..eq].Trim();
            if (lookup.TryGetValue((currentSection, key), out var newValue))
                lines[i] = $"{key} = {newValue.ReplaceLineEndings(" ").Trim()}";
        }

        FileOperations.WriteTextAtomic(file.FullPath, string.Join(Environment.NewLine, lines) + Environment.NewLine);
        return ParseFile(file.FullPath);
    }

    public BepInExConfigFile ResetFileToDefaults(BepInExConfigFile file)
    {
        var defaults = new Dictionary<(string Section, string Key), string>();
        foreach (var entry in file.Entries)
        {
            if (entry.DefaultValue is not null)
                defaults[(entry.Section, entry.Key)] = entry.DefaultValue;
        }
        return SaveChanges(file, defaults);
    }

    private static ConfigValueKind InferKind(string? rawType, IReadOnlyList<string> acceptableValues)
    {
        if (!string.IsNullOrWhiteSpace(rawType) && rawType.Equals("Boolean", StringComparison.OrdinalIgnoreCase))
            return ConfigValueKind.Boolean;

        if (acceptableValues.Count > 1)
            return ConfigValueKind.Choice;

        if (rawType is not null)
        {
            if (rawType.Equals("Int32", StringComparison.OrdinalIgnoreCase) || rawType.Equals("Int64", StringComparison.OrdinalIgnoreCase))
                return ConfigValueKind.Integer;
            if (rawType.Equals("Single", StringComparison.OrdinalIgnoreCase) || rawType.Equals("Double", StringComparison.OrdinalIgnoreCase))
                return ConfigValueKind.Decimal;
        }

        return ConfigValueKind.Text;
    }

    private sealed class SectionKeyComparer : IEqualityComparer<(string Section, string Key)>
    {
        public static readonly SectionKeyComparer Instance = new();

        public bool Equals((string Section, string Key) x, (string Section, string Key) y)
            => string.Equals(x.Section, y.Section, StringComparison.OrdinalIgnoreCase)
               && string.Equals(x.Key, y.Key, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((string Section, string Key) obj)
            => HashCode.Combine(
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Section),
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Key));
    }
}
