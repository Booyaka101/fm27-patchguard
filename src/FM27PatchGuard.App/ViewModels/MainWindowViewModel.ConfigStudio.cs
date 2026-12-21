using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FM27PatchGuard.Core.Models;

namespace FM27PatchGuard.App.ViewModels;

public sealed partial class MainWindowViewModel
{
    private List<ConfigEntryRowViewModel> _allConfigEntries = [];

    public ObservableCollection<BepInExConfigFile> ConfigFiles { get; } = [];
    public ObservableCollection<ConfigEntryRowViewModel> FilteredConfigEntries { get; } = [];

    [ObservableProperty] private BepInExConfigFile? _selectedConfigFile;
    [ObservableProperty] private bool _hasConfigFiles;
    [ObservableProperty] private string _configSearchText = "";
    [ObservableProperty] private string _configStudioStatus = "No BepInEx .cfg files found yet.";

    private void RefreshConfigStudio(GameInstallation install)
    {
        var previousName = SelectedConfigFile?.FileName;
        var files = _configStudioService.ScanConfigFiles(install);
        ConfigFiles.Clear();
        foreach (var f in files)
            ConfigFiles.Add(f);

        HasConfigFiles = ConfigFiles.Count > 0;
        SelectedConfigFile = files.FirstOrDefault(f => f.FileName.Equals(previousName, StringComparison.OrdinalIgnoreCase))
                             ?? files.FirstOrDefault();
        ConfigStudioStatus = HasConfigFiles
            ? $"{files.Count} config file(s) discovered in BepInEx\\config"
            : "No BepInEx .cfg files found for this installation.";
    }

    partial void OnSelectedConfigFileChanged(BepInExConfigFile? value)
    {
        _allConfigEntries = value is null
            ? []
            : value.Entries.Select(e => new ConfigEntryRowViewModel(e)).ToList();
        ApplyConfigFilter();
    }

    partial void OnConfigSearchTextChanged(string value) => ApplyConfigFilter();

    private void ApplyConfigFilter()
    {
        var q = (ConfigSearchText ?? "").Trim();
        FilteredConfigEntries.Clear();
        foreach (var entry in _allConfigEntries)
        {
            if (q.Length == 0
                || entry.Section.Contains(q, StringComparison.OrdinalIgnoreCase)
                || entry.Key.Contains(q, StringComparison.OrdinalIgnoreCase)
                || entry.Description.Contains(q, StringComparison.OrdinalIgnoreCase))
            {
                FilteredConfigEntries.Add(entry);
            }
        }
    }

    [RelayCommand]
    private void ResetSingleConfigEntry(ConfigEntryRowViewModel? row)
    {
        row?.ResetToDefault();
    }

    [RelayCommand]
    private void SaveConfigStudio()
    {
        if (SelectedConfigFile is null || _install is null) return;
        try
        {
            var updates = _allConfigEntries.ToDictionary(e => (e.Section, e.Key), e => e.Value);
            var saved = _configStudioService.SaveChanges(SelectedConfigFile, updates);
            RefreshPluginConfigAndCache(_install);
            RefreshConfigStudio(_install);
            StatusMessage = $"Saved {saved.FileName} ({updates.Count} setting(s) preserved with comments).";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Could not save config: {ex.Message}";
        }
    }

    [RelayCommand]
    private void ResetConfigStudioDefaults()
    {
        if (SelectedConfigFile is null || _install is null) return;
        try
        {
            var reset = _configStudioService.ResetFileToDefaults(SelectedConfigFile);
            RefreshPluginConfigAndCache(_install);
            RefreshConfigStudio(_install);
            StatusMessage = $"Reset {reset.FileName} settings to defaults.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Could not reset config: {ex.Message}";
        }
    }
}
