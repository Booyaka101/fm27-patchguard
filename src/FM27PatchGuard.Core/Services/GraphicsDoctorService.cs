using System.Xml;
using FM27PatchGuard.Core.Models;

namespace FM27PatchGuard.Core.Services;

public sealed class GraphicsDoctorService
{
    public IReadOnlyList<GraphicsPackInfo> ScanPacks(GameInstallation install)
    {
        var graphicsDir = Path.Combine(install.UserDataPath, "graphics");
        if (!Directory.Exists(graphicsDir))
            return [];

        var packs = new List<GraphicsPackInfo>();
        foreach (var dir in Directory.EnumerateDirectories(graphicsDir).OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase))
        {
            var name = Path.GetFileName(dir);
            var category = InferCategory(name);
            var isDoubleNested = DetectDoubleNesting(dir, name);
            var hasCloud = HasCloudPlaceholdersShallow(dir);
            var configFiles = FindConfigXmlSmart(dir, maxDepth: 4);
            var invalid = new List<string>();

            foreach (var cfg in configFiles)
            {
                if (!ValidateXml(cfg))
                    invalid.Add(Path.GetRelativePath(dir, cfg));
            }

            packs.Add(new GraphicsPackInfo
            {
                Name = name,
                FullPath = dir,
                Category = category,
                ConfigXmlCount = configFiles.Count,
                InvalidXmlFiles = invalid,
                IsDoubleNested = isDoubleNested,
                HasCloudPlaceholders = hasCloud
            });
        }

        return packs;
    }

    public Task<(long FileCount, long SizeBytes)> MeasurePackAsync(string packPath, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            long files = 0;
            long bytes = 0;
            if (!Directory.Exists(packPath))
                return (0L, 0L);

            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                IgnoreInaccessible = true
            };

            foreach (var fi in new DirectoryInfo(packPath).EnumerateFiles("*", options))
            {
                ct.ThrowIfCancellationRequested();
                files++;
                bytes += fi.Length;
            }
            return (files, bytes);
        }, ct);
    }

    public IReadOnlyList<LeftoverGraphicsFolder> FindLeftoverGraphicsFolders(GameInstallation install)
    {
        var siRoot = Path.GetDirectoryName(install.UserDataPath);
        if (string.IsNullOrEmpty(siRoot) || !Directory.Exists(siRoot))
            return [];

        var currentName = Path.GetFileName(install.UserDataPath);
        var leftovers = new List<LeftoverGraphicsFolder>();

        foreach (var gameDir in Directory.EnumerateDirectories(siRoot, "Football Manager*"))
        {
            var name = Path.GetFileName(gameDir);
            if (name.Equals(currentName, StringComparison.OrdinalIgnoreCase))
                continue;

            var graphics = Path.Combine(gameDir, "graphics");
            if (!Directory.Exists(graphics))
                continue;

            leftovers.Add(new LeftoverGraphicsFolder
            {
                GameName = name,
                FullPath = graphics
            });
        }

        return leftovers;
    }

    public IReadOnlyList<DiagnosticIssue> CollectIssues(IReadOnlyList<GraphicsPackInfo> packs, IReadOnlyList<LeftoverGraphicsFolder> leftovers)
    {
        var issues = new List<DiagnosticIssue>();
        foreach (var pack in packs)
        {
            if (pack.InvalidXmlFiles.Count > 0)
            {
                issues.Add(new DiagnosticIssue
                {
                    Severity = IssueSeverity.Error,
                    Code = "GRAPHICS_INVALID_XML",
                    Title = $"Malformed config.xml in {pack.Name}",
                    Detail = $"Invalid XML detected in: {string.Join(", ", pack.InvalidXmlFiles.Take(3))}",
                    FixHint = "Re-extract the pack or fix the broken XML tag."
                });
            }
            if (pack.IsDoubleNested)
            {
                issues.Add(new DiagnosticIssue
                {
                    Severity = IssueSeverity.Warning,
                    Code = "GRAPHICS_DOUBLE_NESTED",
                    Title = $"Possible double-nested folder in {pack.Name}",
                    Detail = $"{pack.Name} contains an inner subfolder with the same name and its own config.xml.",
                    FixHint = "Move the inner contents up one level so config.xml sits directly under the pack folder."
                });
            }
            if (pack.HasCloudPlaceholders)
            {
                issues.Add(new DiagnosticIssue
                {
                    Severity = IssueSeverity.Warning,
                    Code = "GRAPHICS_ONEDRIVE_PLACEHOLDER",
                    Title = $"Cloud-only files detected in {pack.Name}",
                    Detail = "OneDrive Files On-Demand placeholders prevent FM27 from loading custom graphics.",
                    FixHint = "Right-click the Football Manager 27 folder and select 'Always keep on this device'."
                });
            }
            if (pack.ConfigXmlCount == 0)
            {
                issues.Add(new DiagnosticIssue
                {
                    Severity = IssueSeverity.Warning,
                    Code = "GRAPHICS_MISSING_CONFIG",
                    Title = $"No config.xml found in {pack.Name}",
                    Detail = "FM27 ignores custom graphics folders that have no config.xml mappings.",
                    FixHint = "Verify the pack extracted completely and contains config.xml."
                });
            }
        }

        foreach (var leftover in leftovers)
        {
            issues.Add(new DiagnosticIssue
            {
                Severity = IssueSeverity.Info,
                Code = "GRAPHICS_LEFTOVER_OLD_FM",
                Title = $"Old graphics folder found for {leftover.GameName}",
                Detail = leftover.FullPath,
                FixHint = "If you no longer play that version, you can delete its graphics folder to reclaim disk space."
            });
        }

        return issues;
    }

    /// <summary>
    /// Avoids recursively scanning massive flat PNG folders (e.g. 540k+ facepacks) when
    /// config.xml is already present at the folder root.
    /// </summary>
    private static List<string> FindConfigXmlSmart(string rootDir, int maxDepth)
    {
        var results = new List<string>();
        var queue = new Queue<(string Dir, int Depth)>();
        queue.Enqueue((rootDir, 0));

        while (queue.Count > 0)
        {
            var (dir, depth) = queue.Dequeue();
            var cfg = Path.Combine(dir, "config.xml");
            if (File.Exists(cfg))
                results.Add(cfg);

            if (depth >= maxDepth)
                continue;

            try
            {
                foreach (var sub in Directory.EnumerateDirectories(dir))
                    queue.Enqueue((sub, depth + 1));
            }
            catch { }
        }

        return results;
    }

    private static bool DetectDoubleNesting(string packDir, string packName)
    {
        var nested = Path.Combine(packDir, packName);
        return Directory.Exists(nested)
               && !File.Exists(Path.Combine(packDir, "config.xml"))
               && File.Exists(Path.Combine(nested, "config.xml"));
    }

    private static bool HasCloudPlaceholdersShallow(string packDir)
    {
        try
        {
            var dirInfo = new DirectoryInfo(packDir);
            if (FileOperations.IsOneDriveCloudPlaceholder(dirInfo))
                return true;

            foreach (var entry in dirInfo.EnumerateFileSystemInfos().Take(25))
            {
                if (FileOperations.IsOneDriveCloudPlaceholder(entry))
                    return true;
            }
        }
        catch { }

        return false;
    }

    private static bool ValidateXml(string path)
    {
        try
        {
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                IgnoreComments = true,
                IgnoreWhitespace = true
            };
            using var reader = XmlReader.Create(path, settings);
            while (reader.Read()) { }
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string InferCategory(string name)
    {
        if (name.Contains("face", StringComparison.OrdinalIgnoreCase) || name.Contains("regen", StringComparison.OrdinalIgnoreCase))
            return "Faces";
        if (name.Contains("logo", StringComparison.OrdinalIgnoreCase))
            return "Logos";
        if (name.Contains("kit", StringComparison.OrdinalIgnoreCase))
            return "Kits";
        if (name.Contains("troph", StringComparison.OrdinalIgnoreCase))
            return "Trophies";
        if (name.Contains("stad", StringComparison.OrdinalIgnoreCase) || name.Contains("background", StringComparison.OrdinalIgnoreCase))
            return "Stadiums / BG";
        return "Other";
    }
}
