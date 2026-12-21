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
    public IReadOnlyList<string> CatalogCategoryFilters { get; } = ["All", "Starter Stack", "Plugins", "Graphics", "Skins", "Tools"];

    [ObservableProperty] private bool _isCatalogLoading;
    [ObservableProperty] private bool _isDownloading;
    [ObservableProperty] private double _downloadPercent;
    [ObservableProperty] private string _downloadStatusText = "";
    [ObservableProperty] private string _catalogSummary = "Loading curated FM27 catalog...";
    [ObservableProperty] private string _catalogSearchText = "";
    [ObservableProperty] private string _selectedCatalogCategory = "All";

    partial void OnCatalogSearchTextChanged(string value) => ApplyCatalogFilter();
    partial void OnSelectedCatalogCategoryChanged(string value) => ApplyCatalogFilter();

    private void ApplyCatalogFilter()
    {
        var q = (CatalogSearchText ?? "").Trim();
        var cat = SelectedCatalogCategory ?? "All";

        CatalogMods.Clear();
        foreach (var s in _rawCatalog)
        {
            if (cat == "Starter Stack" && !s.Entry.IsStarterStack)
                continue;
            if (cat is not "All" and not "Starter Stack"
                && !s.Entry.Category.Contains(cat, StringComparison.OrdinalIgnoreCase)
                && !(cat == "Plugins" && s.Entry.Category.Equals("Core Loader", StringComparison.OrdinalIgnoreCase)))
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
            ApplyCatalogFilter();

            int installed = statuses.Count(s => s.State != CatalogInstallState.NotInstalled);
            int updates = statuses.Count(s => s.State == CatalogInstallState.UpdateAvailable);
            CatalogSummary = $"{statuses.Count} mods & packs ({installed} installed, {updates} update(s) available)";
            RefreshRecoveryPlan();
            StatusMessage = CatalogSummary;
        }
        catch (Exception ex)
        {
            CatalogSummary = $"Catalog check failed: {ex.Message}";
            StatusMessage = CatalogSummary;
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
                StatusMessage = $"Opened {row.Name} download page. Downloads Watcher will detect the archive automatically.";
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
                StatusMessage = $"Downloaded and launched installer: {Path.GetFileName(downloadedPath)}";
            }
            else
            {
                StatusMessage = $"Installed {record.Name} ({record.Version ?? "latest"}).";
                await ScanCurrentInstallAsync();
                await RefreshCatalogAsync();
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Catalog install failed ({row.Name}): {ex.Message}";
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
            StatusMessage = "All Starter Stack mods are already installed and up to date.";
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

            StatusMessage = $"Starter Stack complete: installed/updated {installedCount} mod(s).";
            await ScanCurrentInstallAsync();
            await RefreshCatalogAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Starter Stack stopped after {installedCount} mod(s): {ex.Message}";
        }
        finally
        {
            IsDownloading = false;
        }
    }
}
