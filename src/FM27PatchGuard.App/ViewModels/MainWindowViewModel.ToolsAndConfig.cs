using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FM27PatchGuard.Core.Models;
using FM27PatchGuard.Core.Services;

namespace FM27PatchGuard.App.ViewModels;

public sealed partial class MainWindowViewModel
{
    public ObservableCollection<LeftoverFolderRowViewModel> LeftoverFolders { get; } = [];
    public ObservableCollection<GraphicsAssetMatchRowViewModel> AssetLookupMatches { get; } = [];
    public ObservableCollection<GraphicsCollisionRowViewModel> GraphicsCollisions { get; } = [];
    public ObservableCollection<MissingGraphicsRowViewModel> MissingGraphicsFiles { get; } = [];
    public ObservableCollection<SkinPackageRowViewModel> Skins { get; } = [];
    public IReadOnlyList<string> FootCaModeOptions => PluginConfigService.ValidFootCaModes;
    public IReadOnlyList<string> FootCaScopeOptions => PluginConfigService.ValidFootCaScopes;
    public IReadOnlyList<GraphicsMappingKind> ConfigMappingKinds { get; } = Enum.GetValues<GraphicsMappingKind>();

    [ObservableProperty] private bool _hasSkins;
    [ObservableProperty] private string _overrideUid = "";
    [ObservableProperty] private GraphicsMappingKind _overrideMappingKind = GraphicsMappingKind.PersonPortrait;
    [ObservableProperty] private string _overrideStatusText = "Drops a single custom PNG into graphics\\_00_PatchGuard_Overrides without touching big packs.";

    [ObservableProperty] private bool _isAuditingGraphics;
    [ObservableProperty] private string _graphicsAuditSummary = "Click Run Audit to detect duplicate UID overrides and missing PNG entries.";
    [ObservableProperty] private bool _hasGraphicsCollisions;
    [ObservableProperty] private bool _hasMissingGraphicsFiles;

    partial void OnIsAuditingGraphicsChanged(bool value) => OnPropertyChanged(nameof(IsAnyOperationBusy));

    // Foot-Free CA live controls
    [ObservableProperty] private bool _footCaInstalled;
    [ObservableProperty] private string _footCaMode = "mild";
    [ObservableProperty] private string _footCaScope = "global";

    // BepInEx Console toggle
    private bool _syncingConsoleToggle;
    [ObservableProperty] private bool _hasBepInExConfig;
    [ObservableProperty] private bool _bepInExConsoleEnabled;

    partial void OnBepInExConsoleEnabledChanged(bool value)
    {
        if (_syncingConsoleToggle || !_preferencesLoaded || _install is null || !HasBepInExConfig)
            return;
        ApplyBepInExConsoleToggle();
    }

    // Cache cleaner
    [ObservableProperty] private string _cacheSummary = "Cache not checked yet.";

    // Graphics Power Tools
    [ObservableProperty] private bool _hasLeftoverFolders;
    [ObservableProperty] private string _assetLookupUid = "";
    [ObservableProperty] private string _assetLookupStatus = "Enter a player, club, or competition UID to preview matched PNGs.";
    [ObservableProperty] private bool _hasAssetMatches;
    [ObservableProperty] private GraphicsMappingKind _selectedConfigMappingKind = GraphicsMappingKind.PersonPortrait;

    private void RefreshPluginConfigAndCache(GameInstallation install)
    {
        var footCfg = _pluginConfigService.ReadFootCaFreeConfig(install);
        FootCaInstalled = footCfg.IsInstalled;
        FootCaMode = footCfg.Mode;
        FootCaScope = footCfg.Scope;

        var consoleCfg = _pluginConfigService.ReadBepInExConsoleConfig(install);
        HasBepInExConfig = consoleCfg.HasConfigFile;
        _syncingConsoleToggle = true;
        try
        {
            BepInExConsoleEnabled = consoleCfg.IsEnabled;
        }
        finally
        {
            _syncingConsoleToggle = false;
        }

        var cache = _cacheService.InspectCache(install);
        CacheSummary = cache.Exists
            ? $"{FileOperations.FormatBytes(cache.SizeBytes)} ({cache.FileCount:N0} files)"
            : "Empty / not created yet";
    }

    private void RefreshLeftoverFolders(IReadOnlyList<LeftoverGraphicsFolder> leftovers)
    {
        LeftoverFolders.Clear();
        foreach (var l in leftovers)
            LeftoverFolders.Add(new LeftoverFolderRowViewModel(l));
        HasLeftoverFolders = LeftoverFolders.Count > 0;
    }

    [RelayCommand]
    private void SaveFootCaConfig()
    {
        if (_install is null) return;
        try
        {
            var saved = _pluginConfigService.WriteFootCaFreeConfig(_install, FootCaMode, FootCaScope);
            ShowToast($"Saved Foot-Free CA config: mode={saved.Mode}, scope={saved.Scope} (hot-reloads ~1s).");
        }
        catch (Exception ex)
        {
            ShowToast($"Could not save Foot-Free CA config: {ex.Message}", isError: true);
        }
    }

    [RelayCommand]
    private void ApplyBepInExConsoleToggle()
    {
        if (_install is null || !HasBepInExConfig) return;
        try
        {
            var saved = _pluginConfigService.SetBepInExConsoleEnabled(_install, BepInExConsoleEnabled);
            ShowToast($"BepInEx console window {(saved.IsEnabled ? "enabled" : "hidden")} (applies next launch).");
        }
        catch (Exception ex)
        {
            ShowToast($"Could not update BepInEx.cfg: {ex.Message}", isError: true);
        }
    }

    [RelayCommand]
    private void ClearFm27Cache()
    {
        if (_install is null) return;
        try
        {
            var (deleted, freed) = _cacheService.ClearCache(_install);
            RefreshPluginConfigAndCache(_install);
            ShowToast($"Cleared FM27 cache: {deleted:N0} file(s), freed {FileOperations.FormatBytes(freed)}.");
        }
        catch (Exception ex)
        {
            ShowToast($"Could not clear cache: {ex.Message}", isError: true);
        }
    }

    [RelayCommand]
    private async Task FixDoubleNestedPackAsync(GraphicsPackRowViewModel? row)
    {
        if (row is null || _install is null || IsBusy) return;
        try
        {
            _graphicsService.FixDoubleNestedPack(row.Model);
            StatusMessage = $"Fixed double-nested structure in {row.Name}.";
            await ScanCurrentInstallAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Could not fix {row.Name}: {ex.Message}";
        }
    }

    public async Task GenerateConfigXmlForFolderAsync(string folderPath)
    {
        if (_install is null || IsBusy) return;
        try
        {
            var count = _graphicsService.GenerateConfigXml(folderPath, SelectedConfigMappingKind);
            StatusMessage = $"Generated config.xml with {count} mapping(s) in {Path.GetFileName(folderPath)}.";
            await ScanCurrentInstallAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"config.xml generation failed: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task LookupAssetByUidAsync()
    {
        if (_install is null || IsBusy) return;
        var uid = (AssetLookupUid ?? "").Trim();
        if (string.IsNullOrEmpty(uid) || !uid.All(char.IsDigit))
        {
            AssetLookupStatus = "Please enter digits only (for example: 29179241).";
            return;
        }

        AssetLookupStatus = $"Searching graphics config.xml files for UID {uid}...";
        ClearAssetMatches();
        try
        {
            var matches = await _graphicsService.LookupAssetByUidAsync(_install, uid);
            foreach (var m in matches)
                AssetLookupMatches.Add(new GraphicsAssetMatchRowViewModel(m));

            HasAssetMatches = AssetLookupMatches.Count > 0;
            AssetLookupStatus = HasAssetMatches
                ? $"Found {AssetLookupMatches.Count} image(s) for UID {uid}."
                : $"No graphics mapping found for UID {uid}.";
            StatusMessage = AssetLookupStatus;
        }
        catch (Exception ex)
        {
            AssetLookupStatus = $"UID lookup failed: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task DeleteLeftoverFolderAsync(LeftoverFolderRowViewModel? row)
    {
        if (row is null || _install is null || IsBusy) return;
        if (!row.IsConfirming)
        {
            row.IsConfirming = true;
            ShowToast($"Click 'Confirm Remove?' again within 4s to delete old {row.GameName} graphics (saves untouched).", isWarning: true);
            _ = ResetConfirmFlagAsync(() => row.IsConfirming = false);
            return;
        }

        row.IsConfirming = false;
        try
        {
            _graphicsService.DeleteLeftoverGraphicsFolder(row.Model, _install);
            ShowToast($"Removed old graphics folder for {row.GameName} (saves untouched).");
            await ScanCurrentInstallAsync();
        }
        catch (Exception ex)
        {
            ShowToast($"Could not remove {row.GameName} graphics: {ex.Message}", isError: true);
        }
    }

    private void ClearAssetMatches()
    {
        foreach (var item in AssetLookupMatches)
            item.Dispose();
        AssetLookupMatches.Clear();
        HasAssetMatches = false;
    }

    private void ClearCollisionItems()
    {
        foreach (var item in GraphicsCollisions)
            item.Dispose();
        GraphicsCollisions.Clear();
        HasGraphicsCollisions = false;
    }

    [RelayCommand]
    private async Task RunGraphicsAuditAsync()
    {
        if (_install is null || IsAuditingGraphics) return;
        IsAuditingGraphics = true;
        GraphicsAuditSummary = "Auditing graphics config.xml files...";
        ClearCollisionItems();
        MissingGraphicsFiles.Clear();
        HasMissingGraphicsFiles = false;
        try
        {
            var report = await _graphicsAuditService.AuditAsync(_install);
            GraphicsAuditSummary = report.Summary;

            foreach (var c in report.Collisions.Take(24))
                GraphicsCollisions.Add(new GraphicsCollisionRowViewModel(c));
            HasGraphicsCollisions = GraphicsCollisions.Count > 0;

            var grouped = report.MissingEntries
                .GroupBy(m => (m.PackName, m.ConfigXmlPath))
                .OrderByDescending(g => g.Count());
            foreach (var g in grouped)
            {
                var sample = string.Join(", ", g.Take(3).Select(x => x.FromAttr));
                MissingGraphicsFiles.Add(new MissingGraphicsRowViewModel(g.Key.PackName, g.Key.ConfigXmlPath, g.Count(), $"Missing: {sample}"));
            }
            HasMissingGraphicsFiles = MissingGraphicsFiles.Count > 0;
            StatusMessage = report.Summary;
        }
        catch (Exception ex)
        {
            GraphicsAuditSummary = $"Audit failed: {ex.Message}";
            StatusMessage = GraphicsAuditSummary;
        }
        finally
        {
            IsAuditingGraphics = false;
        }
    }

    [RelayCommand]
    private async Task PruneBrokenMappingsAsync(MissingGraphicsRowViewModel? row)
    {
        if (row is null || IsAuditingGraphics) return;
        try
        {
            var removed = _graphicsAuditService.PruneBrokenMappings(row.ConfigXmlPath);
            StatusMessage = $"Pruned {removed} broken mapping(s) from {row.PackName} (backup saved as config.xml.bak).";
            await RunGraphicsAuditAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Prune failed: {ex.Message}";
        }
    }

    private void RefreshSkins(GameInstallation install, BepInExStatus bepStatus)
    {
        Skins.Clear();
        foreach (var s in _skinInspectorService.InspectAll(install, bepStatus))
            Skins.Add(new SkinPackageRowViewModel(s));
        HasSkins = Skins.Count > 0;
    }

    [RelayCommand]
    private async Task ActivateSkinAndClearCacheAsync(SkinPackageRowViewModel? row)
    {
        if (row is null || _install is null || IsBusy) return;
        try
        {
            var (deleted, freed) = _skinInspectorService.ActivateSkinAndClearCache(_install, row.Model, disableOtherSkins: false);
            StatusMessage = $"Activated '{row.DisplayName}' and cleared cache ({deleted} files, {FileOperations.FormatBytes(freed)}).";
            await ScanCurrentInstallAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Could not activate skin: {ex.Message}";
        }
    }

    public async Task InstallAssetOverrideAsync(string imagePath)
    {
        if (_install is null || IsBusy) return;
        try
        {
            var dest = _graphicsService.InstallSingleAssetOverride(_install, imagePath, OverrideUid, OverrideMappingKind);
            OverrideStatusText = $"Override saved: {Path.GetFileName(dest)} in _00_PatchGuard_Overrides.";
            StatusMessage = OverrideStatusText;
            OverrideUid = "";
            await ScanCurrentInstallAsync();
        }
        catch (Exception ex)
        {
            OverrideStatusText = $"Override failed: {ex.Message}";
            StatusMessage = OverrideStatusText;
        }
    }
}
