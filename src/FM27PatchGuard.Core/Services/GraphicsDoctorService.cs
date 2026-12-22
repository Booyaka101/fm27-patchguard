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
                    FixHint = "Move the inner contents up one level so config.xml sits directly under the pack folder.",
                    TargetPath = pack.FullPath,
                    IssueKey = $"GRAPHICS_DOUBLE_NESTED:{pack.Name}"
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

    public void FixDoubleNestedPack(GraphicsPackInfo pack)
    {
        if (!pack.IsDoubleNested)
            throw new InvalidOperationException($"{pack.Name} is not double-nested.");

        var nested = Path.Combine(pack.FullPath, pack.Name);
        if (!Directory.Exists(nested))
            throw new DirectoryNotFoundException($"Nested folder not found: {nested}");

        var tempSibling = Path.Combine(pack.FullPath, $".__patchguard_unnest_{Guid.NewGuid():N}");
        Directory.Move(nested, tempSibling);
        try
        {
            MoveFolderContentsUp(tempSibling, pack.FullPath);
        }
        finally
        {
            if (Directory.Exists(tempSibling))
            {
                try { Directory.Delete(tempSibling, recursive: true); } catch { }
            }
        }
    }

    public int GenerateConfigXml(string folderPath, GraphicsMappingKind kind)
    {
        if (!Directory.Exists(folderPath))
            throw new DirectoryNotFoundException($"Graphics folder not found: {folderPath}");

        var template = GetMappingTemplate(kind);

        var ids = Directory.EnumerateFiles(folderPath, "*.png")
            .Select(Path.GetFileNameWithoutExtension)
            .Where(stem => !string.IsNullOrEmpty(stem) && stem.All(char.IsDigit))
            .Select(stem => stem!)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(id => id.Length)
            .ThenBy(id => id, StringComparer.Ordinal)
            .ToArray();

        if (ids.Length == 0)
            throw new InvalidOperationException("No numeric-ID .png files found directly inside the selected folder.");

        WriteConfigXmlRecords(Path.Combine(folderPath, "config.xml"), ids.Select(id => (id, string.Format(template, id))));
        return ids.Length;
    }

    public string InstallSingleAssetOverride(
        GameInstallation install,
        string sourceImagePath,
        string uid,
        GraphicsMappingKind kind)
    {
        var cleanUid = (uid ?? "").Trim();
        if (string.IsNullOrEmpty(cleanUid) || !cleanUid.All(char.IsDigit))
            throw new ArgumentException("UID must contain digits only.", nameof(uid));

        if (!File.Exists(sourceImagePath))
            throw new FileNotFoundException($"Image file not found: {sourceImagePath}");

        var ext = Path.GetExtension(sourceImagePath).ToLowerInvariant();
        if (ext is not (".png" or ".jpg" or ".jpeg"))
            throw new NotSupportedException("Only .png, .jpg, and .jpeg images are supported for asset overrides.");

        var overrideDir = Path.Combine(install.UserDataPath, "graphics", "_00_PatchGuard_Overrides");
        Directory.CreateDirectory(overrideDir);

        foreach (var oldExt in new[] { ".png", ".jpg", ".jpeg" })
            FileOperations.TryDeleteFile(Path.Combine(overrideDir, cleanUid + oldExt));

        var destImage = Path.Combine(overrideDir, cleanUid + ext);
        File.Copy(sourceImagePath, destImage, overwrite: true);

        var cfgPath = Path.Combine(overrideDir, "config.xml");
        var records = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (File.Exists(cfgPath))
        {
            try
            {
                var doc = System.Xml.Linq.XDocument.Load(cfgPath);
                foreach (var el in doc.Descendants("record"))
                {
                    var from = el.Attribute("from")?.Value;
                    var to = el.Attribute("to")?.Value;
                    if (!string.IsNullOrEmpty(from) && !string.IsNullOrEmpty(to))
                        records[from] = to;
                }
            }
            catch { }
        }

        records[cleanUid] = string.Format(GetMappingTemplate(kind), cleanUid);
        WriteConfigXmlRecords(cfgPath, records.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase).Select(k => (k.Key, k.Value)));
        return destImage;
    }

    private static string GetMappingTemplate(GraphicsMappingKind kind) => kind switch
    {
        GraphicsMappingKind.PersonPortrait => "graphics/pictures/person/{0}/portrait",
        GraphicsMappingKind.ClubLogoNormal => "graphics/pictures/club/{0}/logo",
        GraphicsMappingKind.ClubLogoIcon => "graphics/pictures/club/{0}/icon",
        GraphicsMappingKind.CompLogoNormal => "graphics/pictures/comp/{0}/logo",
        GraphicsMappingKind.CompTrophy => "graphics/pictures/comp/{0}/trophy",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    private static void WriteConfigXmlRecords(string cfgPath, IEnumerable<(string From, string To)> mappings)
    {
        var tempPath = $"{cfgPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            var settings = new XmlWriterSettings
            {
                Indent = true,
                Encoding = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
            };
            using (var writer = XmlWriter.Create(tempPath, settings))
            {
                writer.WriteStartDocument();
                writer.WriteStartElement("record");

                writer.WriteStartElement("boolean");
                writer.WriteAttributeString("id", "preload");
                writer.WriteAttributeString("value", "false");
                writer.WriteEndElement();

                writer.WriteStartElement("boolean");
                writer.WriteAttributeString("id", "amap");
                writer.WriteAttributeString("value", "false");
                writer.WriteEndElement();

                writer.WriteStartElement("list");
                writer.WriteAttributeString("id", "maps");
                foreach (var (from, to) in mappings)
                {
                    writer.WriteStartElement("record");
                    writer.WriteAttributeString("from", from);
                    writer.WriteAttributeString("to", to);
                    writer.WriteEndElement();
                }
                writer.WriteEndElement();
                writer.WriteEndElement();
                writer.WriteEndDocument();
            }

            File.Move(tempPath, cfgPath, overwrite: true);
        }
        catch
        {
            FileOperations.TryDeleteFile(tempPath);
            throw;
        }
    }

    public Task<IReadOnlyList<GraphicsAssetMatch>> LookupAssetByUidAsync(
        GameInstallation install,
        string uid,
        int maxResults = 24,
        CancellationToken ct = default)
    {
        var cleanUid = (uid ?? "").Trim();
        if (string.IsNullOrEmpty(cleanUid) || !cleanUid.All(char.IsDigit))
            throw new ArgumentException("UID must contain digits only.", nameof(uid));

        return Task.Run<IReadOnlyList<GraphicsAssetMatch>>(() =>
        {
            var graphicsDir = Path.Combine(install.UserDataPath, "graphics");
            if (!Directory.Exists(graphicsDir))
                return [];

            var token = $"/{cleanUid}/";
            var matches = new List<GraphicsAssetMatch>();
            var xmlSettings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                IgnoreComments = true,
                IgnoreWhitespace = true
            };

            foreach (var packDir in Directory.EnumerateDirectories(graphicsDir).OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase))
            {
                var packName = Path.GetFileName(packDir);
                var category = InferCategory(packName);
                foreach (var cfg in FindConfigXmlSmart(packDir, maxDepth: 4))
                {
                    ct.ThrowIfCancellationRequested();
                    var cfgDir = Path.GetDirectoryName(cfg)!;
                    try
                    {
                        using var reader = XmlReader.Create(cfg, xmlSettings);
                        while (reader.Read())
                        {
                            ct.ThrowIfCancellationRequested();
                            if (reader.NodeType != XmlNodeType.Element || !reader.Name.Equals("record", StringComparison.OrdinalIgnoreCase))
                                continue;

                            var from = reader.GetAttribute("from");
                            var to = reader.GetAttribute("to");
                            if (string.IsNullOrEmpty(from) || string.IsNullOrEmpty(to))
                                continue;

                            if (!to.Contains(token, StringComparison.OrdinalIgnoreCase)
                                && !string.Equals(from, cleanUid, StringComparison.OrdinalIgnoreCase))
                                continue;

                            var resolvedImg = ResolveImagePath(cfgDir, from);
                            if (resolvedImg is null)
                                continue;

                            matches.Add(new GraphicsAssetMatch
                            {
                                PackName = packName,
                                Category = category,
                                MappingTarget = to,
                                ImagePath = resolvedImg,
                                FileSizeBytes = new FileInfo(resolvedImg).Length
                            });

                            if (matches.Count >= maxResults)
                                return matches;
                        }
                    }
                    catch { }
                }
            }

            return matches;
        }, ct);
    }

    public void DeleteLeftoverGraphicsFolder(LeftoverGraphicsFolder leftover, GameInstallation currentInstall)
    {
        var target = Path.GetFullPath(leftover.FullPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var currentUserData = Path.GetFullPath(currentInstall.UserDataPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var siRoot = Path.GetDirectoryName(currentUserData);
        var parent = Path.GetDirectoryName(target);
        var grandParent = parent is null ? null : Path.GetDirectoryName(parent);
        var parentName = parent is null ? "" : Path.GetFileName(parent);
        var currentName = Path.GetFileName(currentUserData);

        if (!Path.GetFileName(target).Equals("graphics", StringComparison.OrdinalIgnoreCase)
            || !parentName.StartsWith("Football Manager", StringComparison.OrdinalIgnoreCase)
            || parentName.Equals(currentName, StringComparison.OrdinalIgnoreCase)
            || siRoot is null
            || grandParent is null
            || !string.Equals(grandParent, siRoot, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Refusing to delete path outside old FM graphics directories: {target}");
        }

        if (Directory.Exists(target))
            Directory.Delete(target, recursive: true);
    }

    private static void MoveFolderContentsUp(string sourceDir, string destDir)
    {
        foreach (var file in Directory.EnumerateFiles(sourceDir))
        {
            var dest = Path.Combine(destDir, Path.GetFileName(file));
            File.Move(file, dest, overwrite: true);
        }

        foreach (var sub in Directory.EnumerateDirectories(sourceDir))
        {
            var destSub = Path.Combine(destDir, Path.GetFileName(sub));
            if (Directory.Exists(destSub))
            {
                MoveFolderContentsUp(sub, destSub);
                Directory.Delete(sub, recursive: false);
            }
            else
            {
                Directory.Move(sub, destSub);
            }
        }
    }

    internal static string? ResolveImagePath(string cfgDir, string fromAttr)
    {
        var rel = fromAttr.Replace('/', Path.DirectorySeparatorChar);
        foreach (var ext in new[] { ".png", ".jpg", ".jpeg" })
        {
            var candidate = Path.Combine(cfgDir, rel.EndsWith(ext, StringComparison.OrdinalIgnoreCase) ? rel : rel + ext);
            if (File.Exists(candidate))
                return candidate;
        }
        return null;
    }

    /// <summary>
    /// Avoids recursively scanning massive flat PNG folders (e.g. 540k+ facepacks) when
    /// config.xml is already present at the folder root.
    /// </summary>
    internal static List<string> FindConfigXmlSmart(string rootDir, int maxDepth)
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
