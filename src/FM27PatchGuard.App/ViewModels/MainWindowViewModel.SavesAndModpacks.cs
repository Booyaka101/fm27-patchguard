using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FM27PatchGuard.Core.Models;

namespace FM27PatchGuard.App.ViewModels;

public sealed partial class MainWindowViewModel
{
    public ObservableCollection<SaveFileRowViewModel> Saves { get; } = [];
    public ObservableCollection<SaveSnapshotRowViewModel> Snapshots { get; } = [];

    [ObservableProperty] private SaveFileRowViewModel? _selectedSave;
    [ObservableProperty] private bool _hasSaves;
    [ObservableProperty] private bool _hasSnapshots;
    [ObservableProperty] private string _snapshotNote = "";
    [ObservableProperty] private string _saveBindProfileName = "";

    [ObservableProperty] private string _modpackName = "Our Co-op FM27 Stack";
    [ObservableProperty] private string _modpackAuthor = "";
    [ObservableProperty] private string _modpackDescription = "";
    [ObservableProperty] private ModpackImportPreview? _pendingModpackPreview;
    [ObservableProperty] private bool _hasPendingModpackPreview;
    [ObservableProperty] private string _modpackStatusText = "Export your setup as a tiny .patchguard.json file to share with friends.";

    public string SelectedSaveLabel => SelectedSave is null ? "Select a save above" : $"Selected save: {SelectedSave.FileName}";

    private void RefreshSaves(GameInstallation install, PatchGuardInstallState state)
    {
        var previousName = SelectedSave?.FileName;
        var saves = _saveGuardService.ScanSaves(install, state);
        Saves.Clear();
        foreach (var s in saves)
            Saves.Add(new SaveFileRowViewModel(s));
        HasSaves = Saves.Count > 0;
        SelectedSave = Saves.FirstOrDefault(s => s.FileName.Equals(previousName, StringComparison.OrdinalIgnoreCase))
                       ?? Saves.FirstOrDefault();

        RefreshSnapshotList(install, SelectedSave?.FileName);
    }

    partial void OnSelectedSaveChanged(SaveFileRowViewModel? value)
    {
        OnPropertyChanged(nameof(SelectedSaveLabel));
        if (_install is not null)
            RefreshSnapshotList(_install, value?.FileName);
        if (value is not null && !string.IsNullOrWhiteSpace(value.Model.BoundProfileName))
            SaveBindProfileName = value.Model.BoundProfileName;
    }

    private void RefreshSnapshotList(GameInstallation install, string? saveFileName)
    {
        var list = _saveGuardService.ListSnapshots(install, saveFileName);
        Snapshots.Clear();
        foreach (var item in list)
            Snapshots.Add(new SaveSnapshotRowViewModel(item));
        HasSnapshots = Snapshots.Count > 0;
    }

    [RelayCommand]
    private async Task CreateSaveSnapshotAsync(SaveFileRowViewModel? row)
    {
        var target = row ?? SelectedSave;
        if (target is null || _install is null || IsBusy) return;
        IsBusy = true;
        StatusMessage = $"Creating snapshot of {target.FileName}...";
        try
        {
            var snap = await _saveGuardService.CreateSnapshotAsync(_install, target.Model, SnapshotNote);
            SnapshotNote = "";
            ShowToast($"Snapshot saved for {target.FileName} ({Core.Services.FileOperations.FormatBytes(snap.SizeBytes)}).");
            await ScanCurrentInstallAsync();
        }
        catch (Exception ex)
        {
            ShowToast($"Snapshot failed: {ex.Message}", isError: true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task RestoreSaveSnapshotAsync(SaveSnapshotRowViewModel? row)
    {
        if (row is null || _install is null || IsBusy) return;
        IsBusy = true;
        try
        {
            await _saveGuardService.RestoreSnapshotAsync(_install, row.Model);
            ShowToast($"Restored {row.OriginalFileName} from snapshot.");
            await ScanCurrentInstallAsync();
        }
        catch (Exception ex)
        {
            ShowToast($"Restore failed: {ex.Message}", isError: true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ExportXboxSaveToLocalAsync(SaveFileRowViewModel? row)
    {
        if (row is null || _install is null || IsBusy || !row.IsXboxCloud) return;
        IsBusy = true;
        StatusMessage = $"Exporting {row.FileName} to local .fm file...";
        try
        {
            var outputPath = await _saveGuardService.ExportXboxSaveToLocalFmAsync(_install, row.Model);
            ShowToast($"Exported {Path.GetFileName(outputPath)} to your local FM27 games folder.");
            await ScanCurrentInstallAsync();
        }
        catch (Exception ex)
        {
            ShowToast($"Export failed: {ex.Message}", isError: true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task DeleteSaveSnapshotAsync(SaveSnapshotRowViewModel? row)
    {
        if (row is null || _install is null || IsBusy) return;
        if (!row.IsConfirming)
        {
            row.IsConfirming = true;
            ShowToast($"Click 'Confirm?' again within 4s to delete snapshot for {row.OriginalFileName}.", isWarning: true);
            _ = ResetConfirmFlagAsync(() => row.IsConfirming = false);
            return;
        }

        row.IsConfirming = false;
        try
        {
            await _saveGuardService.DeleteSnapshotAsync(_install, row.Model);
            ShowToast($"Deleted snapshot for {row.OriginalFileName}.");
            await ScanCurrentInstallAsync();
        }
        catch (Exception ex)
        {
            ShowToast($"Could not delete snapshot: {ex.Message}", isError: true);
        }
    }

    [RelayCommand]
    private async Task BindSaveProfileAsync()
    {
        if (SelectedSave is null || _install is null || IsBusy) return;
        try
        {
            await _saveGuardService.BindProfileAsync(_install, SelectedSave.FileName, SaveBindProfileName);
            StatusMessage = string.IsNullOrWhiteSpace(SaveBindProfileName)
                ? $"Cleared profile binding for {SelectedSave.FileName}."
                : $"Bound '{SaveBindProfileName}' to {SelectedSave.FileName}.";
            await ScanCurrentInstallAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Binding failed: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task LaunchSaveWithProfileAsync(SaveFileRowViewModel? row)
    {
        var target = row ?? SelectedSave;
        if (target is null || _install is null || IsBusy) return;
        try
        {
            if (!string.IsNullOrWhiteSpace(target.Model.BoundProfileName))
                await _profileService.ApplyProfileAsync(_install, target.Model.BoundProfileName);

            _launcherService.Launch(_install);
            StatusMessage = string.IsNullOrWhiteSpace(target.Model.BoundProfileName)
                ? "Launched FM27."
                : $"Applied profile '{target.Model.BoundProfileName}' and launched FM27.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Could not launch with profile: {ex.Message}";
        }
    }

    public async Task ExportModpackAsync(string outputPath)
    {
        if (_install is null || _installState is null || _bepInExStatus is null || IsBusy) return;
        IsBusy = true;
        try
        {
            var manifest = await _modpackService.ExportAsync(
                _install, ModpackName, ModpackAuthor, ModpackDescription, outputPath,
                _installState, _bepInExStatus, _profileService, _pluginConfigService, _configStudioService);
            ModpackStatusText = $"Exported '{manifest.Name}' ({manifest.CatalogMods.Count} catalog mod(s), {manifest.BepInExConfigOverrides.Values.Sum(d => d.Count)} config override(s)).";
            StatusMessage = ModpackStatusText;
            await ScanCurrentInstallAsync();
        }
        catch (Exception ex)
        {
            ModpackStatusText = $"Export failed: {ex.Message}";
            StatusMessage = ModpackStatusText;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task InspectModpackImportAsync(string filePath)
    {
        if (_install is null || _installState is null || _bepInExStatus is null) return;
        SelectedTabIndex = 6;
        SavesSubTabIndex = 1;
        try
        {
            var preview = await _modpackService.InspectImportAsync(_install, filePath, _installState, _bepInExStatus, _rawCatalog);
            PendingModpackPreview = preview;
            HasPendingModpackPreview = true;
            ModpackStatusText = preview.Summary;
            StatusMessage = preview.Summary;
        }
        catch (Exception ex)
        {
            ModpackStatusText = $"Could not read modpack: {ex.Message}";
            StatusMessage = ModpackStatusText;
        }
    }

    [RelayCommand]
    private async Task ConfirmModpackImportAsync()
    {
        if (_install is null || PendingModpackPreview is null || IsBusy) return;
        IsBusy = true;
        try
        {
            if (_rawCatalog.Count == 0 && PendingModpackPreview.CatalogModsToInstall.Count > 0)
                await RefreshCatalogAsync();

            var result = await _modpackService.ApplyImportAsync(
                _install, PendingModpackPreview, _catalogService, _inspector, _installer,
                _profileService, _pluginConfigService, _configStudioService, _stateStore, _rawCatalog);
            PendingModpackPreview = null;
            HasPendingModpackPreview = false;
            ModpackStatusText = result.Summary + (result.Warnings.Count > 0 ? $" Warnings: {string.Join("; ", result.Warnings.Take(3))}" : "");
            StatusMessage = result.Summary;
            await ScanCurrentInstallAsync();
        }
        catch (Exception ex)
        {
            ModpackStatusText = $"Import failed: {ex.Message}";
            StatusMessage = ModpackStatusText;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void ClearModpackPreview()
    {
        PendingModpackPreview = null;
        HasPendingModpackPreview = false;
    }
}
