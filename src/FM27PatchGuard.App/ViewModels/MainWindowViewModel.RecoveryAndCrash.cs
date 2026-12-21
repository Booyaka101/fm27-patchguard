using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FM27PatchGuard.Core.Models;

namespace FM27PatchGuard.App.ViewModels;

public sealed partial class MainWindowViewModel
{
    private PostPatchRecoveryPlan? _recoveryPlan;

    public ObservableCollection<string> RecoveryPlannedSteps { get; } = [];
    public ObservableCollection<CrashSuspectRowViewModel> CrashSuspects { get; } = [];
    public ObservableCollection<string> CrashGeneralFindings { get; } = [];

    [ObservableProperty] private string _recoverySummary = "Scan an installation to analyze post-patch recovery steps.";
    [ObservableProperty] private bool _recoveryNeedsAction;
    [ObservableProperty] private bool _disableUnverifiedOnRecovery;
    [ObservableProperty] private string _recoveryResultText = "";
    [ObservableProperty] private bool _hasRecoveryResult;
    [ObservableProperty] private int _unverifiedPluginCount;

    [ObservableProperty] private string _crashHeadline = "No crash analysis run yet.";
    [ObservableProperty] private string _crashSeverityColor = "#8B949E";
    [ObservableProperty] private string _crashSeverityBg = "#1F2630";
    [ObservableProperty] private string _crashDumpInfo = "No crash dumps detected.";
    [ObservableProperty] private string _crashSourcesText = "-";
    [ObservableProperty] private bool _hasCrashSuspects;
    [ObservableProperty] private bool _hasCrashGeneralFindings;

    private void RefreshRecoveryPlan()
    {
        if (_install is null || _installState is null || _driftReport is null || _realNamesStatus is null || _bepInExStatus is null)
            return;

        _recoveryPlan = _recoveryService.Analyze(_install, _installState, _driftReport, _realNamesStatus, _bepInExStatus, _rawCatalog);
        RecoverySummary = _recoveryPlan.Summary;
        RecoveryNeedsAction = _recoveryPlan.NeedsRecovery || _recoveryPlan.UnverifiedPlugins.Count > 0;
        UnverifiedPluginCount = _recoveryPlan.UnverifiedPlugins.Count;

        RecoveryPlannedSteps.Clear();
        foreach (var step in _recoveryPlan.PlannedSteps)
            RecoveryPlannedSteps.Add(step);
    }

    [RelayCommand]
    private async Task RunPostPatchRecoveryAsync()
    {
        if (_install is null || _recoveryPlan is null || IsBusy)
            return;

        IsBusy = true;
        StatusMessage = "Running post-patch recovery...";
        try
        {
            var options = new PostPatchRecoveryOptions
            {
                CreateTimestampedBackup = true,
                ReapplyRealNames = true,
                ReapplyCoreMods = true,
                DisableUnverifiedPlugins = DisableUnverifiedOnRecovery,
                SaveNewBaseline = true
            };

            var result = await _recoveryService.ExecuteRecoveryAsync(_install, _recoveryPlan, options);
            HasRecoveryResult = true;
            var lines = new List<string> { result.Summary };
            lines.AddRange(result.StepsExecuted.Select(s => $"+ {s}"));
            lines.AddRange(result.Warnings.Select(w => $"! {w}"));
            RecoveryResultText = string.Join(Environment.NewLine, lines);
            StatusMessage = result.Summary;
            await ScanCurrentInstallAsync();
        }
        catch (Exception ex)
        {
            HasRecoveryResult = true;
            RecoveryResultText = $"Recovery failed: {ex.Message}";
            StatusMessage = RecoveryResultText;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void RunCrashDoctor()
    {
        if (_install is null || _bepInExStatus is null)
            return;

        RunCrashDoctorInternal(_install, _bepInExStatus);
        StatusMessage = CrashHeadline;
    }

    private void RunCrashDoctorInternal(GameInstallation install, BepInExStatus bepStatus)
    {
        var report = _crashDoctor.Analyze(install, bepStatus);
        CrashHeadline = report.Headline;
        CrashSeverityColor = report.Severity switch
        {
            CrashSeverity.CrashDetected => "#F85149",
            CrashSeverity.Warning => "#D29922",
            _ => "#2EA043"
        };
        CrashSeverityBg = report.Severity switch
        {
            CrashSeverity.CrashDetected => "#321617",
            CrashSeverity.Warning => "#2E220D",
            _ => "#132A1C"
        };
        CrashDumpInfo = report.LatestCrashDumpPath is not null
            ? $"Newest dump: {Path.GetFileName(report.LatestCrashDumpPath)} ({report.LatestCrashDumpUtc?.LocalDateTime:yyyy-MM-dd HH:mm})"
            : "No .dmp crash dumps found.";
        CrashSourcesText = report.AnalyzedSources.Count > 0
            ? $"Checked: {string.Join(", ", report.AnalyzedSources)}"
            : "Checked: no log files found yet.";

        CrashSuspects.Clear();
        foreach (var s in report.Suspects)
            CrashSuspects.Add(new CrashSuspectRowViewModel(s));
        HasCrashSuspects = CrashSuspects.Count > 0;

        CrashGeneralFindings.Clear();
        foreach (var g in report.GeneralFindings)
            CrashGeneralFindings.Add(g);
        HasCrashGeneralFindings = CrashGeneralFindings.Count > 0;
    }

    [RelayCommand]
    private async Task DisableCrashSuspectAsync(CrashSuspectRowViewModel? row)
    {
        if (row is null || _install is null || _bepInExStatus is null || IsBusy)
            return;

        var plugin = _bepInExStatus.Plugins.FirstOrDefault(p =>
            p.Name.Equals(row.PluginName, StringComparison.OrdinalIgnoreCase));
        if (plugin is null)
        {
            StatusMessage = $"Plugin not found: {row.PluginName}";
            return;
        }

        try
        {
            _bepInExService.SetPluginEnabled(_install, plugin, enabled: false);
            StatusMessage = $"Disabled suspect plugin: {plugin.Name}.";
            await ScanCurrentInstallAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Could not disable {plugin.Name}: {ex.Message}";
        }
    }
}
