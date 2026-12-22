using System.Collections.ObjectModel;
using System.Diagnostics;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FM27PatchGuard.Core.Models;
using FM27PatchGuard.Core.Services;

namespace FM27PatchGuard.App.ViewModels;

public sealed partial class MainWindowViewModel
{
    private IReadOnlyList<CatalogModStatus> _rawCatalog = [];

    public ObservableCollection<CatalogModRowViewModel> CatalogMods { get; } = [];
    public ObservableCollection<CatalogFilterItemViewModel> CatalogFilters { get; } =
    [
        new("All", "All", isSelected: true),
        new("Starter Stack", "Starter"),
        new("Plugins", "Plugins"),
        new("Graphics", "Graphics"),
        new("Skins", "Skins"),
        new("Tools", "Tools")
    ];

    [ObservableProperty] private bool _isCatalogLoading;
    [ObservableProperty] private bool _isDownloading;
    [ObservableProperty] private double _downloadPercent;
    [ObservableProperty] private string _downloadStatusText = "";
    [ObservableProperty] private string _catalogSummary = "Loading curated FM27 catalog...";
    [ObservableProperty] private string _catalogSearchText = "";
    [ObservableProperty] private string _selectedCatalogCategory = "All";
    [ObservableProperty] private bool _showUpdatesOnly;
    [ObservableProperty] private bool _hasStarterStackPending;
    [ObservableProperty] private string _starterStackButtonText = "Starter Stack Ready";
    [ObservableProperty] private string _starterStackStatusLabel = "Starter Stack";
    [ObservableProperty] private int _sidebarBadgeUpdates;
    [ObservableProperty] private bool _hasSidebarUpdates;

    public bool HasCatalogSearch => !string.IsNullOrWhiteSpace(CatalogSearchText);

    partial void OnIsCatalogLoadingChanged(bool value) => OnPropertyChanged(nameof(IsAnyOperationBusy));
    partial void OnIsDownloadingChanged(bool value) => OnPropertyChanged(nameof(IsAnyOperationBusy));

    partial void OnCatalogSearchTextChanged(string value)
    {
        OnPropertyChanged(nameof(HasCatalogSearch));
        ApplyCatalogFilter();
    }

    partial void OnSelectedCatalogCategoryChanged(string value)
    {
        foreach (var filter in CatalogFilters)
            filter.IsSelected = string.Equals(filter.Key, value, StringComparison.OrdinalIgnoreCase);
        ApplyCatalogFilter();
    }

    partial void OnShowUpdatesOnlyChanged(bool value) => ApplyCatalogFilter();

    private void UpdateCatalogFilterCounts()
    {
        foreach (var filter in CatalogFilters)
        {
            filter.Count = _rawCatalog.Count(s => MatchesCategory(s, filter.Key));
        }

        int updates = _rawCatalog.Count(s => s.State == CatalogInstallState.UpdateAvailable);
        SidebarBadgeUpdates = updates;
        HasSidebarUpdates = updates > 0;

        var starterManaged = _rawCatalog.Where(s =>
            s.Entry.IsStarterStack
            && ModCatalogService.ResolveEffectiveDelivery(s.Entry) == CatalogDeliveryKind.ManagedArchive).ToArray();
        int starterPending = starterManaged.Count(s =>
            s.State is CatalogInstallState.NotInstalled or CatalogInstallState.UpdateAvailable);
        int starterDone = starterManaged.Length - starterPending;
        HasStarterStackPending = starterPending > 0;
        StarterStackButtonText = starterPending > 0 ? $"Install Starter ({starterPending})" : "Starter Complete";
        StarterStackStatusLabel = starterManaged.Length > 0 ? $"Starter Stack {starterDone}/{starterManaged.Length}" : "Starter Stack";
    }

    private static bool MatchesCategory(CatalogModStatus status, string cat)
    {
        if (cat == "All") return true;
        if (cat == "Starter Stack") return status.Entry.IsStarterStack;
        return status.Entry.Category.Contains(cat, StringComparison.OrdinalIgnoreCase)
               || (cat == "Plugins" && status.Entry.Category.Equals("Core Loader", StringComparison.OrdinalIgnoreCase));
    }

    private void ApplyCatalogFilter()
    {
        var q = (CatalogSearchText ?? "").Trim();
        var cat = SelectedCatalogCategory ?? "All";

        CatalogMods.Clear();
        foreach (var s in _rawCatalog)
        {
            if (ShowUpdatesOnly && s.State != CatalogInstallState.UpdateAvailable)
                continue;
            if (!MatchesCategory(s, cat))
                continue;

            if (q.Length > 0
                && !s.Entry.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
                && !s.Entry.Author.Contains(q, StringComparison.OrdinalIgnoreCase)
                && !s.Entry.Description.Contains(q, StringComparison.OrdinalIgnoreCase))
                continue;

            CatalogMods.Add(new CatalogModRowViewModel(s));
        }
    }

    [RelayCommand]
    private void SetCatalogCategory(string category)
    {
        SelectedCatalogCategory = category;
    }

    [RelayCommand]
    private void ClearCatalogSearch()
    {
        CatalogSearchText = "";
    }

    [RelayCommand]
    private void ToggleUpdatesOnly()
    {
        ShowUpdatesOnly = !ShowUpdatesOnly;
    }

    [RelayCommand]
    private Task RefreshCatalogAsync() => LoadCatalogInternalAsync(forceRefresh: true);

    private async Task LoadCatalogInternalAsync(bool forceRefresh)
    {
        if (_install is null || _installState is null || _bepInExStatus is null || IsCatalogLoading)
            return;

        IsCatalogLoading = true;
        CatalogSummary = forceRefresh
            ? "Checking curated FM27 catalog for updates..."
            : "Loading curated FM27 catalog...";
        try
        {
            var statuses = await _catalogService.CheckCatalogAsync(
                _install,
                _installState,
                _bepInExStatus,
                forceRefresh: forceRefresh,
                realNamesStatus: _realNamesStatus,
                graphicsPacks: _rawPacks,
                editorDataFiles: _rawEditors,
                skins: _rawSkins);

            _rawCatalog = statuses;
            UpdateCatalogFilterCounts();
            ApplyCatalogFilter();

            int installed = statuses.Count(s => s.State != CatalogInstallState.NotInstalled);
            int updates = statuses.Count(s => s.State == CatalogInstallState.UpdateAvailable);
            CatalogSummary = $"{statuses.Count} curated items  |  {installed} installed  |  {updates} update(s)";
            RefreshRecoveryPlan();
            StatusMessage = CatalogSummary;
            if (forceRefresh)
                ShowToast(updates > 0 ? $"{updates} mod update(s) available." : "Catalog is up to date.");
        }
        catch (Exception ex)
        {
            CatalogSummary = $"Catalog check failed: {ex.Message}";
            ShowToast(CatalogSummary, isError: true);
        }
        finally
        {
            IsCatalogLoading = false;
        }
    }

    [RelayCommand]
    private async Task InstallCatalogModAsync(CatalogModRowViewModel? row)
    {
        if (row is null || _install is null || IsDownloading)
            return;

        if (row.IsGuided)
        {
            var url = row.Entry.DirectUrl ?? row.Entry.HomepageUrl;
            if (!string.IsNullOrWhiteSpace(url))
            {
                Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
                ShowToast($"Opened {row.Name}. Downloads Watcher will detect the file automatically.");
            }
            return;
        }

        IsDownloading = true;
        DownloadPercent = 0;
        DownloadStatusText = $"Starting {row.Name}...";
        try
        {
            var progress = new Progress<DownloadProgress>(p =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    DownloadPercent = p.Percent;
                    DownloadStatusText = p.TotalBytes is > 0
                        ? $"{p.Stage} ({p.Percent:0}%)"
                        : p.Stage;
                });
            });

            var (downloadedPath, record) = await _catalogService.DownloadAndInstallAsync(
                _install, row.Status, _inspector, _installer, _stateStore, progress);

            if (record is null)
            {
                Process.Start(new ProcessStartInfo { FileName = downloadedPath, UseShellExecute = true });
                ShowToast($"Launched installer: {Path.GetFileName(downloadedPath)}");
            }
            else
            {
                ShowToast($"Installed {record.Name} ({record.Version ?? "latest"}).");
                await ScanCurrentInstallAsync();
                await RefreshCatalogAsync();
            }
        }
        catch (Exception ex)
        {
            ShowToast($"Catalog install failed ({row.Name}): {ex.Message}", isError: true);
            DownloadStatusText = StatusMessage;
        }
        finally
        {
            IsDownloading = false;
        }
    }

    [RelayCommand]
    private async Task InstallStarterStackAsync()
    {
        if (_install is null || IsDownloading)
            return;

        if (_rawCatalog.Count == 0)
            await RefreshCatalogAsync();

        var targets = _rawCatalog
            .Where(s => s.Entry.IsStarterStack
                        && s.State is CatalogInstallState.NotInstalled or CatalogInstallState.UpdateAvailable
                        && ModCatalogService.ResolveEffectiveDelivery(s.Entry) == CatalogDeliveryKind.ManagedArchive)
            .ToArray();

        if (targets.Length == 0)
        {
            ShowToast("All Starter Stack mods are already installed and up to date.");
            return;
        }

        IsDownloading = true;
        int installedCount = 0;
        try
        {
            for (int i = 0; i < targets.Length; i++)
            {
                var status = targets[i];
                var progress = new Progress<DownloadProgress>(p =>
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        DownloadPercent = p.Percent;
                        DownloadStatusText = $"[{i + 1}/{targets.Length}] {p.Stage}";
                    });
                });

                await _catalogService.DownloadAndInstallAsync(
                    _install, status, _inspector, _installer, _stateStore, progress);
                installedCount++;
            }

            ShowToast($"Starter Stack complete: installed/updated {installedCount} mod(s).");
            await ScanCurrentInstallAsync();
            await RefreshCatalogAsync();
        }
        catch (Exception ex)
        {
            ShowToast($"Starter Stack stopped after {installedCount} mod(s): {ex.Message}", isError: true);
        }
        finally
        {
            IsDownloading = false;
        }
    }
}
