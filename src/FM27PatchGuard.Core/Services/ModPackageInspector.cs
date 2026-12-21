using System.Diagnostics;
using System.IO.Compression;
using FM27PatchGuard.Core.Models;

namespace FM27PatchGuard.Core.Services;

public sealed class ModPackageInspector
{
    private static readonly string[] ImageExtensions = [".png", ".jpg", ".jpeg", ".dds", ".tga", ".bmp"];
    private static readonly string[] LegacyFolderMarkers = ["fms anteriores", "old fm", "fm20", "fm21", "fm22", "fm23", "fm24", "fm26"];
    private static readonly string[] GameCoreDllNames = ["GameAssembly.dll", "UnityPlayer.dll", "baselib.dll", "winhttp.dll", "version.dll"];

    public async Task<(string ContentRoot, string? TempDir)> MaterializeSourceAsync(string sourcePath, CancellationToken ct = default)
    {
        if (Directory.Exists(sourcePath))
            return (Path.GetFullPath(sourcePath), null);

        if (!File.Exists(sourcePath))
            throw new FileNotFoundException($"Mod source not found: {sourcePath}");

        var ext = Path.GetExtension(sourcePath).ToLowerInvariant();
        if (ext == ".zip")
        {
            var temp = CreateTempDir();
            await Task.Run(() => ZipFile.ExtractToDirectory(sourcePath, temp), ct).ConfigureAwait(false);
            return (temp, temp);
        }

        if (ext is ".rar" or ".7z")
        {
            var sevenZip = FindSevenZipExecutable()
                ?? throw new NotSupportedException($"Extracting {ext} archives requires 7-Zip. Install 7-Zip or extract the archive first, then select the folder.");

            var temp = CreateTempDir();
            await ExtractWithSevenZipAsync(sevenZip, sourcePath, temp, ct).ConfigureAwait(false);
            return (temp, temp);
        }

        // Single loose file (.dll, .fmf, .bundle)
        var singleTemp = CreateTempDir();
        File.Copy(sourcePath, Path.Combine(singleTemp, Path.GetFileName(sourcePath)), overwrite: true);
        return (singleTemp, singleTemp);
    }

    public async Task<ModInstallPreview> InspectAsync(
        GameInstallation install,
        string sourcePath,
        string? subChoiceId = null,
        CancellationToken ct = default)
    {
        var (contentRoot, tempDir) = await MaterializeSourceAsync(sourcePath, ct).ConfigureAwait(false);
        try
        {
            var packageName = DerivePackageName(sourcePath);
            var root = UnwrapNoiseFolders(contentRoot);
            var allFiles = EnumerateCleanFiles(root).ToArray();
            var warnings = new List<string>();

            if (allFiles.Length == 0)
            {
                return Reject(sourcePath, packageName, "No installable files found in this package.", warnings);
            }

            // 1. Check BepInEx loader editions first
            if (HasRelativeFile(allFiles, root, "BepInEx/core/BepInEx.dll")
                || HasRelativeFile(allFiles, root, "BepInEx/core/BepInEx.Unity.Mono.dll"))
            {
                warnings.Add("FM27 runs on Unity 6 IL2CPP. BepInEx 5 / Mono will not work and can break launches.");
                return new ModInstallPreview
                {
                    SourcePath = sourcePath,
                    PackageName = packageName,
                    DetectedKind = ModPackageKind.IncompatibleBepInEx5,
                    TargetDirectory = install.ResolvedPath,
                    Summary = "Incompatible BepInEx 5 / Mono loader detected.",
                    FileCount = allFiles.Length,
                    Warnings = warnings,
                    RequiresGameClosed = true,
                    WillBackupVanilla = false,
                    CanInstall = false,
                    ReapplyAfterPatch = false
                };
            }

            if (HasRelativeFile(allFiles, root, "BepInEx/core/BepInEx.Unity.IL2CPP.dll"))
            {
                if (File.Exists(Path.Combine(install.ResolvedPath, "version.dll"))
                    && HasRelativeFile(allFiles, root, "winhttp.dll"))
                    warnings.Add("version.dll exists in game root. Remove it after installing to avoid duplicate hooks.");

                if (!install.IsWritable)
                    warnings.Add($"Game folder is not writable: {install.ResolvedPath}");

                return new ModInstallPreview
                {
                    SourcePath = sourcePath,
                    PackageName = packageName,
                    DetectedKind = ModPackageKind.BepInEx6Loader,
                    TargetDirectory = install.ResolvedPath,
                    Summary = "Installs BepInEx 6 (Unity IL2CPP) directly alongside fm.exe.",
                    FileCount = allFiles.Length,
                    Warnings = warnings,
                    RequiresGameClosed = true,
                    WillBackupVanilla = false,
                    CanInstall = install.IsWritable,
                    ReapplyAfterPatch = false
                };
            }

            // 2. Real Names Fix
            if (IsFmScoutRealNames(root) || IsFolderRealNames(root))
            {
                if (!install.IsWritable)
                    warnings.Add($"Game folder is not writable: {install.ResolvedPath}");

                return new ModInstallPreview
                {
                    SourcePath = sourcePath,
                    PackageName = packageName,
                    DetectedKind = ModPackageKind.RealNamesFix,
                    TargetDirectory = install.DbRootPath,
                    Summary = "Removes unlicensed FM27 restrictions and applies Real Names Fix across all db/* folders.",
                    FileCount = allFiles.Length,
                    Warnings = warnings,
                    RequiresGameClosed = true,
                    WillBackupVanilla = true,
                    CanInstall = install.IsWritable,
                    ReapplyAfterPatch = true
                };
            }

            // 3. Core Game File Mods (simatch.fmf, portraits_assets_all.bundle, StreamingAssets bundles)
            var coreMatch = DetectCoreFileMod(root, allFiles, install);
            if (coreMatch is not null)
            {
                if (!install.IsWritable)
                    warnings.Add($"Game folder is not writable: {install.ResolvedPath}");
                warnings.Add("Core file mods are overwritten by official game updates. PatchGuard backs up the original file first.");
                return new ModInstallPreview
                {
                    SourcePath = sourcePath,
                    PackageName = packageName,
                    DetectedKind = ModPackageKind.CoreFileMod,
                    TargetDirectory = coreMatch.Value.TargetDir,
                    Summary = coreMatch.Value.Summary,
                    FileCount = coreMatch.Value.Count,
                    Warnings = warnings,
                    RequiresGameClosed = true,
                    WillBackupVanilla = true,
                    CanInstall = install.IsWritable,
                    ReapplyAfterPatch = true
                };
            }

            // 4. Custom UI Skin (skin.json)
            var skinFile = allFiles.FirstOrDefault(f => Path.GetFileName(f).Equals("skin.json", StringComparison.OrdinalIgnoreCase));
            if (skinFile is not null)
            {
                var skinRoot = Path.GetDirectoryName(skinFile)!;
                var skinName = Path.GetFileName(skinRoot);
                if (string.IsNullOrWhiteSpace(skinName) || skinRoot.Equals(root, StringComparison.OrdinalIgnoreCase))
                    skinName = SanitizeFolderName(packageName);

                var skinTarget = Path.Combine(install.UserDataPath, "skins", skinName);
                var skinFiles = EnumerateCleanFiles(skinRoot).Count();

                // Hybrid skin notice (e.g. contains BepInEx DLLs alongside skin.json)
                if (allFiles.Any(f => f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
                    warnings.Add("This skin also bundles BepInEx DLLs. For Game Pass hybrid skins, verify its official installer instructions.");

                return new ModInstallPreview
                {
                    SourcePath = sourcePath,
                    PackageName = skinName,
                    DetectedKind = ModPackageKind.Skin,
                    TargetDirectory = skinTarget,
                    Summary = $"Installs custom skin '{skinName}' into Documents skins folder (skin.json verified).",
                    FileCount = skinFiles,
                    Warnings = warnings,
                    RequiresGameClosed = false,
                    WillBackupVanilla = false,
                    CanInstall = true,
                    ReapplyAfterPatch = false
                };
            }

            // 5. Multi-preset or standard BepInEx Plugin
            var pluginPreview = DetectBepInExPlugin(install, sourcePath, packageName, root, allFiles, subChoiceId, warnings);
            if (pluginPreview is not null)
                return pluginPreview;

            // 6. Graphics Pack (config.xml + image files)
            var gfxPreview = DetectGraphicsPack(install, sourcePath, packageName, root, allFiles, warnings);
            if (gfxPreview is not null)
                return gfxPreview;

            // 7. Editor Data / Tactics (.fmf)
            var fmfFiles = allFiles.Where(f => f.EndsWith(".fmf", StringComparison.OrdinalIgnoreCase)).ToArray();
            if (fmfFiles.Length > 0)
            {
                var nonLegacy = fmfFiles.Where(f => !IsInsideLegacyFolder(root, f)).ToArray();
                var skipped = fmfFiles.Length - nonLegacy.Length;
                if (skipped > 0)
                    warnings.Add($"Skipping {skipped} legacy .fmf file(s) inside Old FM / FMs Anteriores folders.");

                var useFiles = nonLegacy.Length > 0 ? nonLegacy : fmfFiles;
                var editorTarget = Path.Combine(install.UserDataPath, "editor data");
                var tacticsTarget = Path.Combine(install.UserDataPath, "tactics");

                var choices = new List<ModSubChoice>
                {
                    new() { Id = "editor", Label = "Editor Data (database rules / leagues)", SubPath = "", KindOverride = ModPackageKind.EditorData, TargetDirectoryOverride = editorTarget },
                    new() { Id = "tactics", Label = "Tactics (matchday tactics)", SubPath = "", KindOverride = ModPackageKind.Tactics, TargetDirectoryOverride = tacticsTarget }
                };

                var selected = choices.FirstOrDefault(c => c.Id == subChoiceId) ?? choices[0];
                var kind = selected.KindOverride;
                var targetDir = selected.TargetDirectoryOverride!;

                return new ModInstallPreview
                {
                    SourcePath = sourcePath,
                    PackageName = packageName,
                    DetectedKind = kind,
                    TargetDirectory = targetDir,
                    Summary = $"Copies {useFiles.Length} .fmf file(s) into {Path.GetFileName(targetDir)}.",
                    FileCount = useFiles.Length,
                    Warnings = warnings,
                    RequiresGameClosed = false,
                    WillBackupVanilla = false,
                    CanInstall = true,
                    ReapplyAfterPatch = false,
                    SelectedSubChoiceId = selected.Id,
                    SubChoices = choices
                };
            }

            return Reject(sourcePath, packageName,
                "Could not classify this package automatically. Supported: BepInEx 6 loader/plugins, Real Names Fix, Skins, Graphics packs, .fmf Editor Data/Tactics, simatch.fmf, and portraits bundles.",
                warnings);
        }
        finally
        {
            CleanupTempDir(tempDir);
        }
    }

    public static void CleanupTempDir(string? tempDir)
    {
        if (string.IsNullOrEmpty(tempDir) || !Directory.Exists(tempDir))
            return;
        try { Directory.Delete(tempDir, recursive: true); } catch { }
    }

    public static bool IsInsideLegacyFolder(string root, string fullPath)
    {
        var rel = Path.GetRelativePath(root, fullPath).ToLowerInvariant();
        var segments = rel.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return segments.Any(seg => LegacyFolderMarkers.Any(m => seg.Contains(m, StringComparison.Ordinal)));
    }

    public static IEnumerable<string> EnumerateCleanFiles(string root)
    {
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(root, file);
            var segments = rel.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (segments.Any(s => s.Equals("__MACOSX", StringComparison.OrdinalIgnoreCase)
                                  || s.Equals(".DS_Store", StringComparison.OrdinalIgnoreCase)
                                  || s.Equals("Thumbs.db", StringComparison.OrdinalIgnoreCase)))
                continue;

            yield return file;
        }
    }

    public static string? FindSevenZipExecutable()
    {
        var candidates = new[]
        {
            @"C:\Program Files\7-Zip\7z.exe",
            @"C:\Program Files (x86)\7-Zip\7z.exe",
            "/opt/homebrew/bin/7zz",
            "/usr/local/bin/7zz",
            "/usr/bin/7z"
        };

        foreach (var c in candidates)
            if (File.Exists(c))
                return c;

        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var exe in new[] { "7z.exe", "7z", "7zz" })
            {
                var full = Path.Combine(dir.Trim(), exe);
                if (File.Exists(full))
                    return full;
            }
        }
        return null;
    }

    private static ModInstallPreview? DetectBepInExPlugin(
        GameInstallation install,
        string sourcePath,
        string packageName,
        string root,
        string[] allFiles,
        string? subChoiceId,
        List<string> warnings)
    {
        // Check for multi-preset plugin layout (e.g. 1_Full_1of20/BepInEx/plugins/..., 2_Mild_10of20/BepInEx/plugins/...)
        var pluginMarkers = allFiles
            .Select(f => Path.GetRelativePath(root, f).Replace('\\', '/'))
            .Select(rel =>
            {
                var idx = rel.IndexOf("BepInEx/plugins/", StringComparison.OrdinalIgnoreCase);
                return idx >= 0 ? (Prefix: rel[..idx].TrimEnd('/'), Rel: rel[(idx + "BepInEx/plugins/".Length)..]) : (Prefix: (string?)null, Rel: "");
            })
            .Where(x => x.Prefix is not null)
            .GroupBy(x => x.Prefix!, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (!install.HasBepInEx)
            warnings.Add("BepInEx 6 (IL2CPP) is not installed on this FM27 build yet. Install BepInEx 6 first so this plugin loads.");
        if (!install.IsWritable)
            warnings.Add($"Game folder is not writable: {install.ResolvedPath}");

        if (pluginMarkers.Length > 1)
        {
            var choices = pluginMarkers
                .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                .Select(g => new ModSubChoice
                {
                    Id = g.Key,
                    Label = string.IsNullOrEmpty(g.Key) ? "Default" : g.Key.Replace('_', ' '),
                    SubPath = g.Key,
                    KindOverride = ModPackageKind.BepInExPlugin
                })
                .ToArray();

            var selected = choices.FirstOrDefault(c => c.Id.Equals(subChoiceId, StringComparison.OrdinalIgnoreCase)) ?? choices[0];
            var selectedFiles = pluginMarkers.First(g => g.Key.Equals(selected.Id, StringComparison.OrdinalIgnoreCase)).ToArray();

            return new ModInstallPreview
            {
                SourcePath = sourcePath,
                PackageName = packageName,
                DetectedKind = ModPackageKind.BepInExPlugin,
                TargetDirectory = Path.Combine(install.ResolvedPath, "BepInEx", "plugins"),
                Summary = $"Installs preset '{selected.Label}' ({selectedFiles.Length} file(s)) into BepInEx\\plugins.",
                FileCount = selectedFiles.Length,
                Warnings = warnings,
                RequiresGameClosed = true,
                WillBackupVanilla = false,
                CanInstall = install.IsWritable,
                ReapplyAfterPatch = false,
                SelectedSubChoiceId = selected.Id,
                SubChoices = choices
            };
        }

        if (pluginMarkers.Length == 1)
        {
            var count = pluginMarkers[0].Count();
            return new ModInstallPreview
            {
                SourcePath = sourcePath,
                PackageName = packageName,
                DetectedKind = ModPackageKind.BepInExPlugin,
                TargetDirectory = Path.Combine(install.ResolvedPath, "BepInEx", "plugins"),
                Summary = $"Extracts {count} plugin file(s) directly into BepInEx\\plugins.",
                FileCount = count,
                Warnings = warnings,
                RequiresGameClosed = true,
                WillBackupVanilla = false,
                CanInstall = install.IsWritable,
                ReapplyAfterPatch = false,
                SelectedSubChoiceId = pluginMarkers[0].Key
            };
        }

        // Loose .dll plugin (non-game core DLL)
        var dllFiles = allFiles
            .Where(f => f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                        && !GameCoreDllNames.Contains(Path.GetFileName(f), StringComparer.OrdinalIgnoreCase))
            .ToArray();

        if (dllFiles.Length > 0)
        {
            var folderName = SanitizeFolderName(packageName);
            return new ModInstallPreview
            {
                SourcePath = sourcePath,
                PackageName = folderName,
                DetectedKind = ModPackageKind.BepInExPlugin,
                TargetDirectory = Path.Combine(install.ResolvedPath, "BepInEx", "plugins", folderName),
                Summary = $"Installs loose plugin ({dllFiles.Length} DLL, {allFiles.Length} total file(s)) into BepInEx\\plugins\\{folderName}.",
                FileCount = allFiles.Length,
                Warnings = warnings,
                RequiresGameClosed = true,
                WillBackupVanilla = false,
                CanInstall = install.IsWritable,
                ReapplyAfterPatch = false
            };
        }

        return null;
    }

    private static ModInstallPreview? DetectGraphicsPack(
        GameInstallation install,
        string sourcePath,
        string packageName,
        string root,
        string[] allFiles,
        List<string> warnings)
    {
        var hasConfig = allFiles.Any(f => Path.GetFileName(f).Equals("config.xml", StringComparison.OrdinalIgnoreCase));
        var hasImages = allFiles.Any(f => ImageExtensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase));
        if (!hasConfig || !hasImages)
            return null;

        var packName = SanitizeFolderName(packageName);
        var graphicsRoot = Path.Combine(install.UserDataPath, "graphics");
        var targetDir = Path.Combine(graphicsRoot, packName);

        // Protect an existing large config.xml from being overwritten by a smaller partial update pack.
        var existingCfg = Path.Combine(targetDir, "config.xml");
        var incomingCfg = allFiles.FirstOrDefault(f => Path.GetFileName(f).Equals("config.xml", StringComparison.OrdinalIgnoreCase));
        if (File.Exists(existingCfg) && incomingCfg is not null)
        {
            var existingSize = new FileInfo(existingCfg).Length;
            var incomingSize = new FileInfo(incomingCfg).Length;
            if (existingSize > 1000 && incomingSize < existingSize * 0.5)
            {
                packName = $"{packName}_addon";
                targetDir = Path.Combine(graphicsRoot, packName);
                warnings.Add("Detected a smaller partial config.xml than the existing pack; routed into a separate subfolder so existing portraits/logos are preserved.");
            }
        }

        return new ModInstallPreview
        {
            SourcePath = sourcePath,
            PackageName = packName,
            DetectedKind = ModPackageKind.GraphicsPack,
            TargetDirectory = targetDir,
            Summary = $"Installs {allFiles.Length} graphics file(s) into Documents\\...\\graphics\\{packName}.",
            FileCount = allFiles.Length,
            Warnings = warnings,
            RequiresGameClosed = false,
            WillBackupVanilla = false,
            CanInstall = true,
            ReapplyAfterPatch = false
        };
    }

    private static (string TargetDir, string Summary, int Count)? DetectCoreFileMod(string root, string[] allFiles, GameInstallation install)
    {
        var simatch = allFiles.FirstOrDefault(f => Path.GetFileName(f).Equals("simatch.fmf", StringComparison.OrdinalIgnoreCase));
        if (simatch is not null)
        {
            var target = Path.Combine(install.ResolvedPath, "shared", "data");
            return (target, "Replaces shared\\data\\simatch.fmf (vanilla copy backed up automatically).", 1);
        }

        var portraits = allFiles.FirstOrDefault(f => Path.GetFileName(f).Equals("portraits_assets_all.bundle", StringComparison.OrdinalIgnoreCase));
        if (portraits is not null)
        {
            var target = Path.Combine(install.ResolvedPath, "fm_Data", "StreamingAssets", "AddrData");
            return (target, "Replaces portraits_assets_all.bundle (vanilla copy backed up automatically).", 1);
        }

        var bundles = allFiles
            .Where(f => f.EndsWith(".bundle", StringComparison.OrdinalIgnoreCase)
                        && Path.GetRelativePath(root, f).Replace('\\', '/').Contains("StreamingAssets/", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        if (bundles.Length > 0)
        {
            var target = Path.Combine(install.ResolvedPath, "fm_Data", "StreamingAssets");
            return (target, $"Replaces {bundles.Length} StreamingAssets bundle file(s) (vanilla copies backed up automatically).", bundles.Length);
        }

        return null;
    }

    private static bool IsFmScoutRealNames(string root)
        => File.Exists(Path.Combine(root, "FM27 Fix by FMScout.lnc"))
           || File.Exists(Path.Combine(root, "FM27 Club Names by FMScout.lnc"));

    private static bool IsFolderRealNames(string root)
        => (Directory.Exists(Path.Combine(root, "lnc")) || Directory.Exists(Path.Combine(root, "dbc")))
           && !Directory.Exists(Path.Combine(root, "BepInEx"));

    private static bool HasRelativeFile(string[] allFiles, string root, string expectedRel)
    {
        var norm = expectedRel.Replace('\\', '/');
        return allFiles.Any(f =>
            Path.GetRelativePath(root, f).Replace('\\', '/').Equals(norm, StringComparison.OrdinalIgnoreCase));
    }

    public static string UnwrapNoiseFolders(string root)
    {
        var current = root;
        for (int i = 0; i < 4; i++)
        {
            var files = Directory.GetFiles(current).Where(f => !Path.GetFileName(f).Equals(".DS_Store", StringComparison.OrdinalIgnoreCase)).ToArray();
            var dirs = Directory.GetDirectories(current).Where(d => !Path.GetFileName(d).Equals("__MACOSX", StringComparison.OrdinalIgnoreCase)).ToArray();
            if (files.Length == 0 && dirs.Length == 1)
            {
                var singleName = Path.GetFileName(dirs[0]);
                if (singleName.Equals("BepInEx", StringComparison.OrdinalIgnoreCase)
                    || singleName.Equals("skins", StringComparison.OrdinalIgnoreCase)
                    || singleName.Equals("dbc", StringComparison.OrdinalIgnoreCase)
                    || singleName.Equals("edt", StringComparison.OrdinalIgnoreCase)
                    || singleName.Equals("lnc", StringComparison.OrdinalIgnoreCase))
                    break;
                current = dirs[0];
            }
            else
            {
                break;
            }
        }
        return current;
    }

    private static string DerivePackageName(string sourcePath)
    {
        var name = Directory.Exists(sourcePath)
            ? Path.GetFileName(sourcePath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
            : Path.GetFileNameWithoutExtension(sourcePath);
        return string.IsNullOrWhiteSpace(name) ? "mod_package" : name;
    }

    private static string SanitizeFolderName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var clean = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        return string.IsNullOrWhiteSpace(clean) ? "mod_pack" : clean;
    }

    private static string CreateTempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"fm27-pg-pkg-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static async Task ExtractWithSevenZipAsync(string sevenZipExe, string archivePath, string destDir, CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            FileName = sevenZipExe,
            Arguments = $"x -y -o\"{destDir}\" \"{archivePath}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to launch 7-Zip.");
        await proc.WaitForExitAsync(ct).ConfigureAwait(false);
        if (proc.ExitCode != 0)
        {
            var err = await proc.StandardError.ReadToEndAsync(ct).ConfigureAwait(false);
            throw new InvalidOperationException($"7-Zip failed (exit {proc.ExitCode}): {err.Trim()}");
        }
    }

    private static ModInstallPreview Reject(string sourcePath, string name, string reason, List<string> warnings)
    {
        warnings.Add(reason);
        return new ModInstallPreview
        {
            SourcePath = sourcePath,
            PackageName = name,
            DetectedKind = ModPackageKind.Unknown,
            TargetDirectory = "",
            Summary = reason,
            FileCount = 0,
            Warnings = warnings,
            RequiresGameClosed = false,
            WillBackupVanilla = false,
            CanInstall = false,
            ReapplyAfterPatch = false
        };
    }
}
