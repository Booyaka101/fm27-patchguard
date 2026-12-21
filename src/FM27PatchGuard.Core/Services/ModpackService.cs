using FM27PatchGuard.Core.Models;

namespace FM27PatchGuard.Core.Services;

public sealed class ModpackService
{
    public async Task<ModpackManifest> ExportAsync(
        GameInstallation install,
        string packName,
        string author,
        string description,
        string outputPath,
        PatchGuardInstallState state,
        BepInExStatus bepStatus,
        ProfileService profileService,
        PluginConfigService pluginConfig,
        BepInExConfigStudioService configStudio,
        CancellationToken ct = default)
    {
        var cleanName = (packName ?? "").Trim();
        if (string.IsNullOrEmpty(cleanName))
            throw new ArgumentException("Modpack name cannot be empty.", nameof(packName));

        var capturedProfile = await profileService.CaptureCurrentProfileAsync(install, cleanName, description, ct).ConfigureAwait(false);

        var catalogRefs = new List<ModpackCatalogRef>();
        foreach (var entry in ModCatalogService.CuratedCatalog)
        {
            var tracked = state.InstalledMods.FirstOrDefault(m =>
                string.Equals(m.CatalogId, entry.Id, StringComparison.OrdinalIgnoreCase));
            bool present = tracked is not null;
            string? version = tracked?.Version;

            if (entry.Id == "bepinex-6-il2cpp" && bepStatus.Kind == BepInExKind.BepInEx6Il2Cpp)
                present = true;
            else if (!string.IsNullOrEmpty(entry.PluginMatchName))
            {
                var plugin = bepStatus.Plugins.FirstOrDefault(p =>
                    p.IsEnabled && p.Name.Contains(entry.PluginMatchName, StringComparison.OrdinalIgnoreCase));
                if (plugin is not null)
                {
                    present = true;
                    version ??= string.IsNullOrWhiteSpace(plugin.Version) ? null : plugin.Version;
                }
            }

            if (present)
            {
                catalogRefs.Add(new ModpackCatalogRef
                {
                    Id = entry.Id,
                    Name = entry.Name,
                    Version = version
                });
            }
        }

        var footCfg = pluginConfig.ReadFootCaFreeConfig(install);
        ModpackFootCaSettings? footSettings = footCfg.IsInstalled
            ? new ModpackFootCaSettings { Mode = footCfg.Mode, Scope = footCfg.Scope }
            : null;

        var overrides = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var cfgFile in configStudio.ScanConfigFiles(install))
        {
            var modified = cfgFile.Entries
                .Where(e => e.IsModifiedFromDefault && !IsMachineSpecificKey(cfgFile.FileName, e.Section, e.Key))
                .ToArray();
            if (modified.Length == 0)
                continue;

            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in modified)
                dict[$"{entry.Section}::{entry.Key}"] = entry.Value;
            overrides[cfgFile.FileName] = dict;
        }

        var manifest = new ModpackManifest
        {
            Name = cleanName,
            Author = (author ?? "").Trim(),
            Description = (description ?? "").Trim(),
            CreatedUtc = DateTimeOffset.UtcNow,
            Fm27VersionHint = install.DetectedVersionLabel,
            CatalogMods = catalogRefs,
            Profile = capturedProfile,
            FootCaFree = footSettings,
            BepInExConfigOverrides = overrides
        };

        await FileOperations.WriteJsonAtomicAsync(outputPath, manifest, ct).ConfigureAwait(false);
        return manifest;
    }

    public async Task<ModpackImportPreview> InspectImportAsync(
        GameInstallation install,
        string filePath,
        PatchGuardInstallState state,
        BepInExStatus bepStatus,
        IReadOnlyList<CatalogModStatus>? catalogStatuses = null,
        CancellationToken ct = default)
    {
        var manifest = await FileOperations.ReadJsonAsync<ModpackManifest>(filePath, ct).ConfigureAwait(false)
            ?? throw new InvalidDataException("Invalid or empty .patchguard.json modpack file.");

        var installedCatalogIds = state.InstalledMods
            .Where(m => !string.IsNullOrEmpty(m.CatalogId))
            .Select(m => m.CatalogId!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (bepStatus.Kind == BepInExKind.BepInEx6Il2Cpp)
            installedCatalogIds.Add("bepinex-6-il2cpp");

        var toInstall = new List<string>();
        foreach (var modRef in manifest.CatalogMods)
        {
            if (installedCatalogIds.Contains(modRef.Id))
                continue;

            var entry = ModCatalogService.CuratedCatalog.FirstOrDefault(e => e.Id.Equals(modRef.Id, StringComparison.OrdinalIgnoreCase));
            if (entry is not null && !string.IsNullOrEmpty(entry.PluginMatchName)
                && bepStatus.Plugins.Any(p => p.Name.Contains(entry.PluginMatchName, StringComparison.OrdinalIgnoreCase)))
                continue;

            toInstall.Add(modRef.Name);
        }

        var knownPluginStems = ModCatalogService.CuratedCatalog
            .Where(e => !string.IsNullOrEmpty(e.PluginMatchName))
            .Select(e => e.PluginMatchName!)
            .ToArray();

        var missingManual = new List<string>();
        foreach (var pluginName in manifest.Profile.EnabledPlugins)
        {
            bool installed = bepStatus.Plugins.Any(p => p.Name.Equals(pluginName, StringComparison.OrdinalIgnoreCase));
            bool inCatalog = knownPluginStems.Any(stem => pluginName.Contains(stem, StringComparison.OrdinalIgnoreCase));
            if (!installed && !inCatalog)
                missingManual.Add(pluginName);
        }

        int configOverrideCount = manifest.BepInExConfigOverrides.Values.Sum(d => d.Count)
                                  + (manifest.FootCaFree is not null ? 1 : 0);

        var summary = $"'{manifest.Name}': {toInstall.Count} catalog mod(s) to install, {configOverrideCount} config override(s), {missingManual.Count} manual plugin(s) missing.";

        return new ModpackImportPreview
        {
            SourcePath = filePath,
            Manifest = manifest,
            CatalogModsToInstall = toInstall,
            MissingNonCatalogPlugins = missingManual,
            ConfigOverrideCount = configOverrideCount,
            Summary = summary
        };
    }

    public async Task<ModpackImportResult> ApplyImportAsync(
        GameInstallation install,
        ModpackImportPreview preview,
        ModCatalogService catalogService,
        ModPackageInspector inspector,
        ModInstallerService installer,
        ProfileService profileService,
        PluginConfigService pluginConfig,
        BepInExConfigStudioService configStudio,
        StateStore stateStore,
        IReadOnlyList<CatalogModStatus>? catalogStatuses = null,
        IProgress<DownloadProgress>? progress = null,
        CancellationToken ct = default)
    {
        var manifest = preview.Manifest;
        var warnings = new List<string>();
        int modsInstalled = 0;

        if (catalogStatuses is not null && preview.CatalogModsToInstall.Count > 0)
        {
            foreach (var modRef in manifest.CatalogMods)
            {
                ct.ThrowIfCancellationRequested();
                if (!preview.CatalogModsToInstall.Contains(modRef.Name, StringComparer.OrdinalIgnoreCase))
                    continue;

                var status = catalogStatuses.FirstOrDefault(s =>
                    s.Entry.Id.Equals(modRef.Id, StringComparison.OrdinalIgnoreCase));
                if (status is null)
                {
                    warnings.Add($"Catalog entry not found for {modRef.Name}.");
                    continue;
                }

                try
                {
                    await catalogService.DownloadAndInstallAsync(install, status, inspector, installer, stateStore, progress, ct: ct).ConfigureAwait(false);
                    modsInstalled++;
                }
                catch (Exception ex)
                {
                    warnings.Add($"Failed to install {modRef.Name}: {ex.Message}");
                }
            }
        }

        int configsApplied = 0;
        if (manifest.FootCaFree is { } foot && pluginConfig.ReadFootCaFreeConfig(install).IsInstalled)
        {
            pluginConfig.WriteFootCaFreeConfig(install, foot.Mode, foot.Scope);
            configsApplied++;
        }

        var existingCfgs = configStudio.ScanConfigFiles(install)
            .ToDictionary(c => c.FileName, StringComparer.OrdinalIgnoreCase);

        foreach (var (fileName, kvps) in manifest.BepInExConfigOverrides)
        {
            if (!existingCfgs.TryGetValue(fileName, out var cfgFile))
            {
                warnings.Add($"Skipped config {fileName} (not installed locally).");
                continue;
            }

            var updates = new Dictionary<(string Section, string Key), string>();
            foreach (var (compoundKey, value) in kvps)
            {
                var sep = compoundKey.IndexOf("::", StringComparison.Ordinal);
                if (sep < 0) continue;
                updates[(compoundKey[..sep], compoundKey[(sep + 2)..])] = value;
            }

            if (updates.Count > 0)
            {
                configStudio.SaveChanges(cfgFile, updates);
                configsApplied += updates.Count;
            }
        }

        var state = await stateStore.GetOrCreateInstallStateAsync(install, ct).ConfigureAwait(false);
        state.Profiles.RemoveAll(p => p.Name.Equals(manifest.Profile.Name, StringComparison.OrdinalIgnoreCase));
        state.Profiles.Add(manifest.Profile);
        await stateStore.UpdateInstallStateAsync(state, ct).ConfigureAwait(false);

        bool profileApplied = false;
        try
        {
            await profileService.ApplyProfileAsync(install, manifest.Profile.Name, ct).ConfigureAwait(false);
            profileApplied = true;
        }
        catch (Exception ex)
        {
            warnings.Add($"Could not apply profile '{manifest.Profile.Name}': {ex.Message}");
        }

        foreach (var missing in preview.MissingNonCatalogPlugins)
            warnings.Add($"Install manually to match host setup: {missing}");

        return new ModpackImportResult
        {
            Succeeded = warnings.Count == 0,
            ModsInstalled = modsInstalled,
            ConfigsApplied = configsApplied,
            ProfileApplied = profileApplied,
            Warnings = warnings,
            Summary = $"Imported '{manifest.Name}': {modsInstalled} mod(s) installed, {configsApplied} config(s) applied, {warnings.Count} warning(s)."
        };
    }

    private static bool IsMachineSpecificKey(string fileName, string section, string key)
        => fileName.Equals("BepInEx.cfg", StringComparison.OrdinalIgnoreCase)
           && section.Equals("IL2CPP", StringComparison.OrdinalIgnoreCase)
           && key.Contains("Path", StringComparison.OrdinalIgnoreCase);
}
