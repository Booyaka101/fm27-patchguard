using System.Collections.ObjectModel;
using System.Diagnostics;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FM27PatchGuard.Core.Models;

namespace FM27PatchGuard.App.ViewModels;

public sealed partial class MainWindowViewModel
{
    private IReadOnlyList<CatalogModStatus> _rawCatalog = [];

    public ObservableCollection<CatalogModRowViewModel> CatalogMods { get; } = [];

    [ObservableProperty] private bool _isCatalogLoading;
    [ObservableProperty] private bool _isDownloading;
    [ObservableProperty] private double _downloadPercent;
    [ObservableProperty] private string _downloadStatusText = "";
    [ObservableProperty] private string _catalogSummary = "Click Check for Updates to fetch latest versions from GitHub and BepInEx CI.";

    [RelayCommand]
    private async Task RefreshCatalogAsync()
    {
        if (_install is null || _installState is null || _bepInExStatus is null || IsCatalogLoading)
            return;

        IsCatalogLoading = true;
        CatalogSummary = "Checking curated FM27 mods for updates...";
        try
        {
            var statuses = await _catalogService.CheckCatalogAsync(_install, _installState, _bepInExStatus, forceRefresh: true);
            _rawCatalog = statuses;
            CatalogMods.Clear();
            foreach (var s in statuses)
                CatalogMods.Add(new CatalogModRowViewModel(s));

            int updates = statuses.Count(s => s.State == CatalogInstallState.UpdateAvailable);
            int live = statuses.Count(s => s.Release.IsFromLiveApi);
            CatalogSummary = $"{statuses.Count} curated mods ({live} live checked, {updates} update(s) available)";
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
            .Where(s => s.Entry.IsStarterStack && s.State is CatalogInstallState.NotInstalled or CatalogInstallState.UpdateAvailable)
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
