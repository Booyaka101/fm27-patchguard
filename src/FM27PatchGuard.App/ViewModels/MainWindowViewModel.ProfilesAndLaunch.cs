using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FM27PatchGuard.Core.Models;

namespace FM27PatchGuard.App.ViewModels;

public sealed partial class MainWindowViewModel
{
    public ObservableCollection<ModProfileRowViewModel> Profiles { get; } = [];
    public ObservableCollection<string> ProfileNames { get; } = [];

    [ObservableProperty] private string? _selectedProfileName;
    [ObservableProperty] private string _activeProfileLabel = "Default";
    [ObservableProperty] private string _newProfileName = "";
    [ObservableProperty] private bool _hasProfiles;

    private void SyncProfilesFromState(PatchGuardInstallState state)
    {
        Profiles.Clear();
        ProfileNames.Clear();

        foreach (var profile in state.Profiles.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase))
        {
            bool isActive = string.Equals(profile.Name, state.ActiveProfileName, StringComparison.OrdinalIgnoreCase);
            Profiles.Add(new ModProfileRowViewModel(profile, isActive));
            ProfileNames.Add(profile.Name);
        }

        HasProfiles = Profiles.Count > 0;
        ActiveProfileLabel = string.IsNullOrWhiteSpace(state.ActiveProfileName) ? "Custom / Unsaved" : state.ActiveProfileName;
        SelectedProfileName = state.ActiveProfileName ?? ProfileNames.FirstOrDefault();
    }

    [RelayCommand]
    private async Task CaptureCurrentProfileAsync()
    {
        if (_install is null || IsBusy) return;
        var name = (NewProfileName ?? "").Trim();
        if (string.IsNullOrEmpty(name))
        {
            StatusMessage = "Enter a profile name before saving (for example: Main Solo Save).";
            return;
        }

        try
        {
            await _profileService.CaptureCurrentProfileAsync(_install, name);
            NewProfileName = "";
            StatusMessage = $"Saved profile '{name}'.";
            await ScanCurrentInstallAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Could not save profile: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task CreateVanillaProfileAsync()
    {
        if (_install is null || IsBusy) return;
        try
        {
            await _profileService.CreateVanillaProfileAsync(_install);
            StatusMessage = "Created 'Vanilla Clean' profile.";
            await ScanCurrentInstallAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Could not create Vanilla Clean profile: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task ApplySelectedProfileAsync()
    {
        if (_install is null || IsBusy || string.IsNullOrWhiteSpace(SelectedProfileName))
            return;

        IsBusy = true;
        try
        {
            var result = await _profileService.ApplyProfileAsync(_install, SelectedProfileName);
            StatusMessage = $"Switched to '{result.ProfileName}' (changed {result.PluginsChanged} plugin, {result.EditorFilesChanged} .fmf, {result.SkinsChanged} skin).";
            await ScanCurrentInstallAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Profile switch failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task DeleteProfileAsync(ModProfileRowViewModel? row)
    {
        if (_install is null || row is null || IsBusy) return;
        try
        {
            await _profileService.DeleteProfileAsync(_install, row.Name);
            StatusMessage = $"Deleted profile '{row.Name}'.";
            await ScanCurrentInstallAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Could not delete profile: {ex.Message}";
        }
    }

    [RelayCommand]
    private void LaunchFm27()
    {
        if (_install is null)
        {
            StatusMessage = "No FM27 installation selected.";
            return;
        }

        try
        {
            var target = _launcherService.Launch(_install);
            StatusMessage = $"Launching FM27 via {target.Description}...";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to launch FM27: {ex.Message}";
        }
    }
}
