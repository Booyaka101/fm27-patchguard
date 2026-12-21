using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using FM27PatchGuard.Core.Models;

namespace FM27PatchGuard.Core.Services;

public sealed partial class GraphicsAuditService
{
    [GeneratedRegex(@"/(\d+)/")]
    private static partial Regex UidSegmentRegex();

    public Task<GraphicsAuditReport> AuditAsync(
        GameInstallation install,
        int maxCollisions = 100,
        int maxMissing = 200,
        CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            var graphicsDir = Path.Combine(install.UserDataPath, "graphics");
            if (!Directory.Exists(graphicsDir))
            {
                return new GraphicsAuditReport
                {
                    ScannedConfigCount = 0,
                    TotalMappingsChecked = 0,
                    Collisions = [],
                    MissingEntries = [],
                    Summary = "No graphics folder found."
                };
            }

            var xmlSettings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                IgnoreComments = true,
                IgnoreWhitespace = true
            };

            var targetMap = new Dictionary<string, List<GraphicsCollisionEntry>>(StringComparer.OrdinalIgnoreCase);
            var missing = new List<MissingGraphicsEntry>();
            int scannedConfigs = 0;
            long totalMappings = 0;

            foreach (var packDir in Directory.EnumerateDirectories(graphicsDir).OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase))
            {
                var packName = Path.GetFileName(packDir);
                foreach (var cfg in GraphicsDoctorService.FindConfigXmlSmart(packDir, maxDepth: 4))
                {
                    ct.ThrowIfCancellationRequested();
                    scannedConfigs++;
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

                            totalMappings++;
                            var imgPath = GraphicsDoctorService.ResolveImagePath(cfgDir, from);
                            if (imgPath is null)
                            {
                                if (missing.Count < maxMissing)
                                {
                                    missing.Add(new MissingGraphicsEntry
                                    {
                                        PackName = packName,
                                        ConfigXmlPath = cfg,
                                        FromAttr = from,
                                        ToAttr = to
                                    });
                                }
                                continue;
                            }

                            if (!targetMap.TryGetValue(to, out var list))
                            {
                                list = [];
                                targetMap[to] = list;
                            }

                            if (!list.Any(e => e.PackName.Equals(packName, StringComparison.OrdinalIgnoreCase)))
                            {
                                list.Add(new GraphicsCollisionEntry
                                {
                                    PackName = packName,
                                    ConfigXmlPath = cfg,
                                    ImagePath = imgPath,
                                    IsWinner = list.Count == 0
                                });
                            }
                        }
                    }
                    catch { }
                }
            }

            var collisions = targetMap
                .Where(kvp => kvp.Value.Count > 1)
                .Take(maxCollisions)
                .Select(kvp =>
                {
                    var uidMatch = UidSegmentRegex().Match(kvp.Key);
                    return new GraphicsCollision
                    {
                        MappingTarget = kvp.Key,
                        Uid = uidMatch.Success ? uidMatch.Groups[1].Value : null,
                        Entries = kvp.Value
                    };
                })
                .ToArray();

            var summary = collisions.Length == 0 && missing.Count == 0
                ? $"Clean: checked {totalMappings:N0} mapping(s) across {scannedConfigs:N0} config.xml file(s)."
                : $"Checked {totalMappings:N0} mapping(s) in {scannedConfigs:N0} config.xml: {collisions.Length} collision(s), {missing.Count} missing image(s).";

            return new GraphicsAuditReport
            {
                ScannedConfigCount = scannedConfigs,
                TotalMappingsChecked = totalMappings,
                Collisions = collisions,
                MissingEntries = missing,
                Summary = summary
            };
        }, ct);
    }

    public int PruneBrokenMappings(string configXmlPath)
    {
        if (!File.Exists(configXmlPath))
            throw new FileNotFoundException($"config.xml not found: {configXmlPath}");

        var cfgDir = Path.GetDirectoryName(configXmlPath)!;
        var doc = XDocument.Load(configXmlPath, LoadOptions.PreserveWhitespace);
        var toRemove = new List<XElement>();

        foreach (var el in doc.Descendants("record"))
        {
            var from = el.Attribute("from")?.Value;
            var to = el.Attribute("to")?.Value;
            if (string.IsNullOrEmpty(from) || string.IsNullOrEmpty(to))
                continue;

            if (GraphicsDoctorService.ResolveImagePath(cfgDir, from) is null)
                toRemove.Add(el);
        }

        if (toRemove.Count == 0)
            return 0;

        var backupPath = configXmlPath + ".bak";
        if (!File.Exists(backupPath))
            File.Copy(configXmlPath, backupPath, overwrite: false);

        foreach (var el in toRemove)
            el.Remove();

        var tempPath = $"{configXmlPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            doc.Save(tempPath);
            File.Move(tempPath, configXmlPath, overwrite: true);
        }
        catch
        {
            FileOperations.TryDeleteFile(tempPath);
            throw;
        }

        return toRemove.Count;
    }
}
