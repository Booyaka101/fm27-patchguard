using System.Collections.ObjectModel;
using System.Diagnostics;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FM27PatchGuard.Core.Models;
using FM27PatchGuard.Core.Services;

namespace FM27PatchGuard.App.ViewModels;

public sealed partial class MainWindowViewModel : ObservableObject, IDisposable
{
    private readonly InstallDiscoveryService _discovery = new();
    private readonly ProcessGuardService _processGuard = new();
    private readonly StateStore _stateStore = new();
    private readonly BackupService _backupService;
    private readonly RealNamesFixService _realNamesService;
    private readonly BuildFingerprintService _fingerprintService = new();
    private readonly BepInExService _bepInExService;
    private readonly GraphicsDoctorService _graphicsService = new();
    private readonly GraphicsAuditService _graphicsAuditService = new();
    private readonly EditorDataService _editorService;
    private readonly DiagnosticsExporter _exporter = new();
    private readonly ModPackageInspector _inspector = new();
    private readonly ModInstallerService _installer;
    private readonly ModCatalogService _catalogService = new();
    private readonly ProfileService _profileService;
    private readonly GameLauncherService _launcherService = new();
    private readonly PostPatchRecoveryService _recoveryService;
    private readonly CrashDoctorService _crashDoctor = new();
    private readonly PluginConfigService _pluginConfigService = new();
    private readonly BepInExConfigStudioService _configStudioService = new();
    private readonly ModpackService _modpackService = new();
    private readonly SaveGuardService _saveGuardService;
    private readonly BisectService _bisectService;
    private readonly DatabaseDiffService _dbDiffService;
    private readonly SkinInspectorService _skinInspectorService;
    private readonly CacheService _cacheService;
    private readonly AppUpdateService _appUpdateService = new();
    private readonly DownloadsWatcherService _downloadsWatcher = new();
    private readonly PatchWatcherService _patchWatcher = new();

    private GameInstallation? _install;
    private PatchGuardInstallState? _installState;
    private BuildFingerprint? _currentFingerprint;
    private PatchDriftReport? _driftReport;
    private RealNamesStatus? _realNamesStatus;
    private BepInExStatus? _bepInExStatus;
    private AppUpdateInfo? _pendingAppUpdate;
    private IReadOnlyList<GraphicsPackInfo> _rawPacks = [];
    private IReadOnlyList<LeftoverGraphicsFolder> _leftovers = [];
    private IReadOnlyList<EditorDataFileInfo> _rawEditors = [];
    private IReadOnlyList<PluginInfo> _rawPlugins = [];
    private IReadOnlyList<SkinInfo> _rawSkins = [];
    private IReadOnlyList<DiagnosticIssue> _allIssues = [];
    private CancellationTokenSource? _measureCts;
    private DispatcherTimer? _processTimer;
    private DispatcherTimer? _toastTimer;
    private bool _preferencesLoaded;

    public ObservableCollection<GameInstallation> Installations { get; } = [];
    public ObservableCollection<PluginRowViewModel> Plugins { get; } = [];
    public ObservableCollection<GraphicsPackRowViewModel> GraphicsPacks { get; } = [];
    public ObservableCollection<EditorDataRowViewModel> EditorFiles { get; } = [];
    public ObservableCollection<IssueRowViewModel> Issues { get; } = [];
    public ObservableCollection<InstalledModRowViewModel> InstalledMods { get; } = [];
    public ObservableCollection<ModSubChoice> PreviewChoices { get; } = [];

    [ObservableProperty] private GameInstallation? _selectedInstallation;
    [ObservableProperty] private bool _hasMultipleInstalls;

    [ObservableProperty] private int _selectedTabIndex;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _statusMessage = "Initializing...";
    [ObservableProperty] private bool _isGameRunning;
    [ObservableProperty] private string _gameProcessLabel = "FM27 Closed";
    [ObservableProperty] private string _gameProcessColor = "#34D399";
    [ObservableProperty] private string _appVersionLabel = "v1.0.0  |  MIT License";
    [ObservableProperty] private string _appUpdateBanner = "";
    [ObservableProperty] private bool _hasAppUpdate;

    // Live sidebar badges & shell state
    [ObservableProperty] private int _sidebarBadgeIssues;
    [ObservableProperty] private bool _hasSidebarIssues;
    [ObservableProperty] private int _dismissedIssuesCount;
    [ObservableProperty] private bool _sidebarBadgeDrift;

    public bool HasDismissedIssues => DismissedIssuesCount > 0;
    public bool IsXboxGamePassInstall => _install?.Storefront == Storefront.XboxGamePass;

    partial void OnDismissedIssuesCountChanged(int value) => OnPropertyChanged(nameof(HasDismissedIssues));
    [ObservableProperty] private string _sidebarPluginsLabel = "";
    [ObservableProperty] private string _sidebarGraphicsLabel = "";
    [ObservableProperty] private int _sidebarManagedModsCount;
    [ObservableProperty] private bool _hasManagedMods;
    [ObservableProperty] private bool _isWatchersExpanded;
    [ObservableProperty] private bool _isDragOver;

    // Toast notification banner
    [ObservableProperty] private bool _hasToast;
    [ObservableProperty] private string _toastMessage = "";
    [ObservableProperty] private string _toastAccent = "#34D399";
    [ObservableProperty] private string _toastBg = "#11241C";

    // Sub-tabs for dense views
    [ObservableProperty] private int _pluginsSubTabIndex;
    [ObservableProperty] private int _graphicsSubTabIndex;
    [ObservableProperty] private int _savesSubTabIndex;
    [ObservableProperty] private int _diagnosticsSubTabIndex;

    // Inline 2-click confirmations
    [ObservableProperty] private bool _isConfirmingRestoreBackup;

    // Smart watcher banners & preferences
    [ObservableProperty] private bool _watchDownloadsFolder = true;
    [ObservableProperty] private bool _watchGamePatches = true;
    [ObservableProperty] private bool _minimizeToTrayOnClose;
    [ObservableProperty] private bool _hasDetectedDownload;
    [ObservableProperty] private string _detectedDownloadPath = "";
    [ObservableProperty] private string _detectedDownloadLabel = "";
    [ObservableProperty] private bool _hasPatchAlert;
    [ObservableProperty] private string _patchAlertMessage = "";

    [ObservableProperty] private bool _hasInstall;
    [ObservableProperty] private string _storefrontLabel = "No install";
    [ObservableProperty] private string _installPath = "Browse to select your FM27 folder";
    [ObservableProperty] private string _versionLabel = "-";
    [ObservableProperty] private string _writabilityLabel = "-";
    [ObservableProperty] private string _dbVersionsLabel = "-";

    // Overview KPIs
    [ObservableProperty] private string _kpiPatchStatus = "-";
    [ObservableProperty] private string _kpiPatchSub = "Waiting for scan";
    [ObservableProperty] private string _kpiPatchColor = "#8B949E";
    [ObservableProperty] private string _kpiPluginCount = "0";
    [ObservableProperty] private string _kpiPluginSub = "BepInEx not scanned";
    [ObservableProperty] private string _kpiGraphicsCount = "0";
    [ObservableProperty] private string _kpiGraphicsSub = "Graphics not scanned";
    [ObservableProperty] private string _kpiIssueCount = "0";
    [ObservableProperty] private string _kpiIssueSub = "No issues";

    // Patch Guard tab
    [ObservableProperty] private string _driftSummary = "Run Refresh to inspect patch drift.";
    [ObservableProperty] private string _driftColor = "#8B949E";
    [ObservableProperty] private string _driftBg = "#1F2630";
    [ObservableProperty] private string _realNamesSummary = "-";
    [ObservableProperty] private string _fmExeHashText = "-";
    [ObservableProperty] private string _gameAssemblyHashText = "-";
    [ObservableProperty] private string _portraitsHashText = "-";
    [ObservableProperty] private string _backupSummary = "No vanilla backup yet";
    [ObservableProperty] private bool _hasBackup;
    [ObservableProperty] private bool _includePortraitsInBackup;
    [ObservableProperty] private string _registeredRealNamesPath = "None selected";
    [ObservableProperty] private bool _canReapplyRealNames;

    // BepInEx tab
    [ObservableProperty] private string _bepInExKindLabel = "Not scanned";
    [ObservableProperty] private string _bepInExHooksLabel = "-";
    [ObservableProperty] private string _selectedLogTitle = "BepInEx LogOutput.log";
    [ObservableProperty] private string _logViewerText = "Select a plugin log or click View LogOutput.log.";
    [ObservableProperty] private string _pluginSearchText = "";
    [ObservableProperty] private bool _showProblemPluginsOnly;

    public bool HasPluginSearch => !string.IsNullOrWhiteSpace(PluginSearchText);

    // Graphics & Data tab
    [ObservableProperty] private string _graphicsSummary = "-";
    [ObservableProperty] private string _editorSummary = "-";
    [ObservableProperty] private bool _isMeasuringSizes;
    [ObservableProperty] private string _editorSearchText = "";

    // Install Mods tab
    [ObservableProperty] private ModInstallPreview? _pendingPreview;
    [ObservableProperty] private bool _hasPendingPreview;
    [ObservableProperty] private ModSubChoice? _selectedPreviewChoice;
    [ObservableProperty] private bool _hasPreviewChoices;
    [ObservableProperty] private string _previewWarningsText = "";
    [ObservableProperty] private bool _hasPreviewWarnings;

    // Diagnostics tab
    [ObservableProperty] private string _diagnosticReportText = "";

    public MainWindowViewModel()
    {
        _backupService = new BackupService(_processGuard);
        _realNamesService = new RealNamesFixService(_processGuard, _backupService);
        _bepInExService = new BepInExService(_processGuard);
        _editorService = new EditorDataService(_processGuard);
        _installer = new ModInstallerService(_processGuard, _inspector, _realNamesService, _stateStore);
        _profileService = new ProfileService(_processGuard, _bepInExService, _editorService, _stateStore);
        _recoveryService = new PostPatchRecoveryService(
            _processGuard, _backupService, _realNamesService, _fingerprintService, _bepInExService, _inspector, _installer, _stateStore);
        _saveGuardService = new SaveGuardService(_processGuard, _stateStore);
        _bisectService = new BisectService(_processGuard, _bepInExService, _editorService, _stateStore);
        _dbDiffService = new DatabaseDiffService(_processGuard);
        _cacheService = new CacheService(_processGuard);
        _skinInspectorService = new SkinInspectorService(_processGuard, _profileService, _cacheService);

        _downloadsWatcher.ModDownloadDetected += path =>
        {
            Dispatcher.UIThread.Post(() =>
            {
                DetectedDownloadPath = path;
                DetectedDownloadLabel = $"New FM27 download detected: {Path.GetFileName(path)}";
                HasDetectedDownload = true;
            });
        };

        _patchWatcher.PatchActivityDetected += msg =>
        {
            Dispatcher.UIThread.Post(() =>
            {
                PatchAlertMessage = $"FM27 update detected: {msg}";
                HasPatchAlert = true;
            });
        };

        var ver = typeof(MainWindowViewModel).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";
        _appVersionLabel = $"v{ver}  |  MIT License";
    }

    public bool IsOverviewTab => SelectedTabIndex == 0;
    public bool IsCatalogTab => SelectedTabIndex == 1;
    public bool IsInstallModsTab => SelectedTabIndex == 2;
    public bool IsPatchGuardTab => SelectedTabIndex == 3;
    public bool IsPluginsTab => SelectedTabIndex == 4;
    public bool IsGraphicsTab => SelectedTabIndex == 5;
    public bool IsSavesTab => SelectedTabIndex == 6;
    public bool IsDiagnosticsTab => SelectedTabIndex == 7;

    public bool IsPluginsListSubTab => PluginsSubTabIndex == 0;
    public bool IsPluginsConfigSubTab => PluginsSubTabIndex == 1;
    public bool IsPluginsLogSubTab => PluginsSubTabIndex == 2;

    public bool IsGraphicsPacksSubTab => GraphicsSubTabIndex == 0;
    public bool IsGraphicsEditorSubTab => GraphicsSubTabIndex == 1;
    public bool IsGraphicsLookupSubTab => GraphicsSubTabIndex == 2;
    public bool IsGraphicsAuditSubTab => GraphicsSubTabIndex == 3;

    public bool IsSavesListSubTab => SavesSubTabIndex == 0;
    public bool IsModpacksSubTab => SavesSubTabIndex == 1;

    public bool IsCrashDoctorSubTab => DiagnosticsSubTabIndex == 0;
    public bool IsSupportBundleSubTab => DiagnosticsSubTabIndex == 1;

    public bool CanLaunchFm27 => HasInstall && !IsGameRunning;
    public string LaunchButtonText => IsGameRunning ? "FM27 Running" : "Launch FM27";
    public bool IsAnyOperationBusy => IsBusy || IsCatalogLoading || IsDownloading || IsAuditingGraphics || IsMeasuringSizes;
    public string RestoreBackupButtonText => IsConfirmingRestoreBackup ? "Confirm Restore?" : "Restore Backup";

    partial void OnIsBusyChanged(bool value) => OnPropertyChanged(nameof(IsAnyOperationBusy));
    partial void OnIsMeasuringSizesChanged(bool value) => OnPropertyChanged(nameof(IsAnyOperationBusy));
    partial void OnHasInstallChanged(bool value) => OnPropertyChanged(nameof(CanLaunchFm27));
    partial void OnIsGameRunningChanged(bool value)
    {
        OnPropertyChanged(nameof(CanLaunchFm27));
        OnPropertyChanged(nameof(LaunchButtonText));
    }
    partial void OnIsConfirmingRestoreBackupChanged(bool value) => OnPropertyChanged(nameof(RestoreBackupButtonText));

    partial void OnPluginsSubTabIndexChanged(int value)
    {
        OnPropertyChanged(nameof(IsPluginsListSubTab));
        OnPropertyChanged(nameof(IsPluginsConfigSubTab));
        OnPropertyChanged(nameof(IsPluginsLogSubTab));
    }

    partial void OnGraphicsSubTabIndexChanged(int value)
    {
        OnPropertyChanged(nameof(IsGraphicsPacksSubTab));
        OnPropertyChanged(nameof(IsGraphicsEditorSubTab));
        OnPropertyChanged(nameof(IsGraphicsLookupSubTab));
        OnPropertyChanged(nameof(IsGraphicsAuditSubTab));
    }

    partial void OnSavesSubTabIndexChanged(int value)
    {
        OnPropertyChanged(nameof(IsSavesListSubTab));
        OnPropertyChanged(nameof(IsModpacksSubTab));
    }

    partial void OnDiagnosticsSubTabIndexChanged(int value)
    {
        OnPropertyChanged(nameof(IsCrashDoctorSubTab));
        OnPropertyChanged(nameof(IsSupportBundleSubTab));
    }

    partial void OnSelectedTabIndexChanged(int value)
    {
        OnPropertyChanged(nameof(IsOverviewTab));
        OnPropertyChanged(nameof(IsCatalogTab));
        OnPropertyChanged(nameof(IsInstallModsTab));
        OnPropertyChanged(nameof(IsPatchGuardTab));
        OnPropertyChanged(nameof(IsPluginsTab));
        OnPropertyChanged(nameof(IsGraphicsTab));
        OnPropertyChanged(nameof(IsSavesTab));
        OnPropertyChanged(nameof(IsDiagnosticsTab));

        if (value == 1 && CatalogMods.Count == 0 && !IsCatalogLoading && _install is not null)
            _ = LoadCatalogInternalAsync(forceRefresh: false);
    }

    partial void OnWatchDownloadsFolderChanged(bool value)
    {
        if (!_preferencesLoaded) return;
        if (value) _downloadsWatcher.Start(); else _downloadsWatcher.Stop();
        _ = SavePreferencesAsync();
    }

    partial void OnWatchGamePatchesChanged(bool value)
    {
        if (!_preferencesLoaded) return;
        if (value && _install is not null) _patchWatcher.Start(_install); else _patchWatcher.Stop();
        _ = SavePreferencesAsync();
    }

    partial void OnMinimizeToTrayOnCloseChanged(bool value)
    {
        if (!_preferencesLoaded) return;
        _ = SavePreferencesAsync();
    }

    partial void OnEditorSearchTextChanged(string value) => ApplyEditorFilter();

    partial void OnPluginSearchTextChanged(string value)
    {
        OnPropertyChanged(nameof(HasPluginSearch));
        ApplyPluginFilter();
    }

    partial void OnShowProblemPluginsOnlyChanged(bool value) => ApplyPluginFilter();

    partial void OnSelectedPreviewChoiceChanged(ModSubChoice? value)
    {
        if (value is null || PendingPreview is null || IsBusy)
            return;
        if (string.Equals(value.Id, PendingPreview.SelectedSubChoiceId, StringComparison.OrdinalIgnoreCase))
            return;
        _ = InspectModSourceAsync(PendingPreview.SourcePath, value.Id);
    }

    [RelayCommand]
    private void SelectTab(string indexText)
    {
        if (int.TryParse(indexText, out var idx))
            SelectedTabIndex = idx;
    }

    [RelayCommand]
    private void SelectPluginsSubTab(string indexText)
    {
        if (int.TryParse(indexText, out var idx))
            PluginsSubTabIndex = idx;
    }

    [RelayCommand]
    private void SelectGraphicsSubTab(string indexText)
    {
        if (int.TryParse(indexText, out var idx))
            GraphicsSubTabIndex = idx;
    }

    [RelayCommand]
    private void SelectSavesSubTab(string indexText)
    {
        if (int.TryParse(indexText, out var idx))
            SavesSubTabIndex = idx;
    }

    [RelayCommand]
    private void SelectDiagnosticsSubTab(string indexText)
    {
        if (int.TryParse(indexText, out var idx))
            DiagnosticsSubTabIndex = idx;
    }

    [RelayCommand]
    private void ToggleWatchersExpanded() => IsWatchersExpanded = !IsWatchersExpanded;

    [RelayCommand]
    private void ClearPluginSearch() => PluginSearchText = "";

    [RelayCommand]
    private void ToggleProblemPluginsOnly() => ShowProblemPluginsOnly = !ShowProblemPluginsOnly;

    [RelayCommand]
    private void OpenIssueTarget(IssueRowViewModel? row)
    {
        if (row is null) return;
        SelectedTabIndex = row.ActionTargetTab;
        if (row.ActionTargetTab == 4)
        {
            PluginsSubTabIndex = 0;
            ShowProblemPluginsOnly = true;
        }
    }

    [RelayCommand]
    private async Task ExecuteIssueQuickFixAsync(IssueRowViewModel? row)
    {
        if (row is null || _install is null) return;
        var code = row.Model.Code ?? "";

        try
        {
            if (string.Equals(code, "BEPINEX_DUPLICATE_HOOK", StringComparison.OrdinalIgnoreCase))
            {
                _bepInExService.RemoveConflictingVersionDll(_install);
                ShowToast("Removed conflicting version.dll (kept winhttp.dll).");
                await ScanCurrentInstallAsync();
                return;
            }

            if ((string.Equals(code, "PLUGIN_LOG_ERROR", StringComparison.OrdinalIgnoreCase)
                 || string.Equals(code, "PLUGIN_LOG_WARNING", StringComparison.OrdinalIgnoreCase))
                && !string.IsNullOrWhiteSpace(row.Model.TargetPluginName))
            {
                var plugin = _rawPlugins.FirstOrDefault(p =>
                    p.IsEnabled && p.Name.Equals(row.Model.TargetPluginName, StringComparison.OrdinalIgnoreCase));
                if (plugin is null)
                {
                    ShowToast($"{row.Model.TargetPluginName} is already disabled.", isWarning: true);
                    await ScanCurrentInstallAsync();
                    return;
                }

                _bepInExService.SetPluginEnabled(_install, plugin, false);
                ShowToast($"Disabled {plugin.Name}. You can re-enable it anytime in Plugins.");
                await ScanCurrentInstallAsync();
                return;
            }

            if (string.Equals(code, "GRAPHICS_DOUBLE_NESTED", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(row.Model.TargetPath))
            {
                var pack = _rawPacks.FirstOrDefault(p =>
                    string.Equals(p.FullPath, row.Model.TargetPath, StringComparison.OrdinalIgnoreCase));
                if (pack is not null)
                {
                    _graphicsService.FixDoubleNestedPack(pack);
                    ShowToast($"Fixed double-nested folder in {pack.Name}.");
                    await ScanCurrentInstallAsync();
                    return;
                }
            }

            if (string.Equals(code, "BEPINEX_WRONG_EDITION", StringComparison.OrdinalIgnoreCase)
                || string.Equals(code, "BEPINEX_ORPHAN_PLUGINS", StringComparison.OrdinalIgnoreCase))
            {
                SelectedTabIndex = 1;
                CatalogSearchText = "BepInEx";
                return;
            }

            if (string.Equals(code, "PATCH_DRIFT_DETECTED", StringComparison.OrdinalIgnoreCase)
                || string.Equals(code, "INSTALL_LOCKED_WINDOWSAPPS", StringComparison.OrdinalIgnoreCase))
            {
                SelectedTabIndex = 3;
                return;
            }

            OpenIssueTarget(row);
        }
        catch (Exception ex)
        {
            ShowToast($"Quick fix failed: {ex.Message}", isError: true);
        }
    }

    [RelayCommand]
    private void ViewIssueLog(IssueRowViewModel? row)
    {
        if (row is null || _bepInExStatus is null || string.IsNullOrWhiteSpace(row.Model.TargetPluginName))
            return;

        var plugin = _rawPlugins.FirstOrDefault(p =>
            p.Name.Equals(row.Model.TargetPluginName, StringComparison.OrdinalIgnoreCase));

        SelectedTabIndex = 4;
        PluginsSubTabIndex = 2;

        if (plugin?.PluginLogPath is { } sidecarPath && File.Exists(sidecarPath))
        {
            SelectedLogTitle = $"{plugin.Name} Log";
            LogViewerText = _bepInExService.ReadLogTail(sidecarPath, 160);
        }
        else
        {
            SelectedLogTitle = $"{row.Model.TargetPluginName} (from LogOutput.log)";
            LogViewerText = _bepInExService.ReadPluginLinesFromLogOutput(_bepInExStatus.LogOutputPath, row.Model.TargetPluginName, 160);
        }
    }

    [RelayCommand]
    private async Task DismissIssueAsync(IssueRowViewModel? row)
    {
        if (row is null || _installState is null || row.Model.Severity == IssueSeverity.Error)
            return;

        var key = row.Model.IssueKey ?? row.Model.Code;
        if (string.IsNullOrWhiteSpace(key))
            return;

        if (!_installState.DismissedIssueKeys.Contains(key, StringComparer.OrdinalIgnoreCase))
        {
            _installState.DismissedIssueKeys.Add(key);
            await _stateStore.UpdateInstallStateAsync(_installState);
        }

        ShowToast("Dismissed warning. You can restore dismissed warnings in Diagnostics.");
        await ScanCurrentInstallAsync();
    }

    [RelayCommand]
    private async Task ResetDismissedIssuesAsync()
    {
        if (_installState is null || _installState.DismissedIssueKeys.Count == 0)
            return;

        _installState.DismissedIssueKeys.Clear();
        await _stateStore.UpdateInstallStateAsync(_installState);
        ShowToast("Restored all dismissed warnings.");
        await ScanCurrentInstallAsync();
    }

    [RelayCommand]
    private void DismissToast()
    {
        _toastTimer?.Stop();
        HasToast = false;
    }

    public void ShowToast(string message, bool isError = false, bool isWarning = false)
    {
        StatusMessage = message;
        ToastMessage = message;
        ToastAccent = isError ? "#F06060" : isWarning ? "#E5A93B" : "#34D399";
        ToastBg = isError ? "#2B1618" : isWarning ? "#292112" : "#11241C";
        HasToast = true;

        _toastTimer?.Stop();
        if (!isError)
        {
            _toastTimer ??= CreateToastTimer();
            _toastTimer.Start();
        }
    }

    private DispatcherTimer CreateToastTimer()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4.5) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            HasToast = false;
        };
        return timer;
    }

    [RelayCommand]
    private void OpenInstallFolder()
    {
        if (_install is null) return;
        OpenFolderOrToast(_install.ResolvedPath, "FM27 install folder");
    }

    [RelayCommand]
    private void OpenPluginsFolder()
    {
        if (_install is null) return;
        OpenFolderOrToast(Path.Combine(_install.ResolvedPath, "BepInEx", "plugins"), "BepInEx plugins folder");
    }

    [RelayCommand]
    private void OpenGraphicsFolder()
    {
        if (_install is null) return;
        OpenFolderOrToast(Path.Combine(_install.UserDataPath, "graphics"), "FM27 graphics folder");
    }

    [RelayCommand]
    private void OpenSavesFolder()
    {
        if (_install is null) return;
        OpenFolderOrToast(Path.Combine(_install.UserDataPath, "games"), "FM27 saves folder");
    }

    [RelayCommand]
    private void OpenXboxSavesFolder()
    {
        var wgs = _saveGuardService.GetXboxWgsDirectory();
        if (string.IsNullOrWhiteSpace(wgs))
        {
            ShowToast("Xbox Game Pass saves folder was not found on this PC.", isWarning: true);
            return;
        }
        OpenFolderOrToast(wgs, "Xbox Game Pass saves folder");
    }

    private void OpenFolderOrToast(string path, string label)
    {
        if (!Directory.Exists(path))
        {
            ShowToast($"{label} does not exist yet: {path}", isWarning: true);
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowToast($"Could not open {label}: {ex.Message}", isError: true);
        }
    }

    public async Task InitializeAsync()
    {
        var globalState = await _stateStore.LoadAsync();
        WatchDownloadsFolder = globalState.WatchDownloadsFolder;
        WatchGamePatches = globalState.WatchGamePatches;
        MinimizeToTrayOnClose = globalState.MinimizeToTrayOnClose;
        _preferencesLoaded = true;

        await RefreshAllAsync();

        if (WatchDownloadsFolder)
            _downloadsWatcher.Start();

        _processTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _processTimer.Tick += (_, _) => UpdateProcessStatus();
        _processTimer.Start();

        _ = CheckAppUpdateSilentlyAsync();
    }

    private async Task SavePreferencesAsync()
    {
        var state = await _stateStore.LoadAsync();
        await _stateStore.SaveAsync(state with
        {
            WatchDownloadsFolder = WatchDownloadsFolder,
            WatchGamePatches = WatchGamePatches,
            MinimizeToTrayOnClose = MinimizeToTrayOnClose
        });
    }

    [RelayCommand]
    private async Task InspectDetectedDownloadAsync()
    {
        var path = DetectedDownloadPath;
        HasDetectedDownload = false;
        if (string.IsNullOrEmpty(path)) return;

        if (path.EndsWith(".patchguard.json", StringComparison.OrdinalIgnoreCase))
            await InspectModpackImportAsync(path);
        else
            await InspectModSourceAsync(path);
    }

    [RelayCommand]
    private void DismissDetectedDownload() => HasDetectedDownload = false;

    [RelayCommand]
    private async Task OpenPatchAlertRecoveryAsync()
    {
        HasPatchAlert = false;
        SelectedTabIndex = 3;
        await RefreshAllAsync();
    }

    [RelayCommand]
    private void DismissPatchAlert() => HasPatchAlert = false;

    private async Task CheckAppUpdateSilentlyAsync()
    {
        var info = await _appUpdateService.CheckForUpdateAsync();
        if (info.IsUpdateAvailable)
        {
            Dispatcher.UIThread.Post(() =>
            {
                _pendingAppUpdate = info;
                HasAppUpdate = true;
                AppUpdateBanner = info.Summary;
            });
        }
    }

    [RelayCommand]
    private async Task InstallAppUpdateAsync()
    {
        if (_pendingAppUpdate is null || IsDownloading)
            return;

        if (string.IsNullOrWhiteSpace(_pendingAppUpdate.DownloadUrl))
        {
            if (!string.IsNullOrWhiteSpace(_pendingAppUpdate.ReleaseUrl))
                Process.Start(new ProcessStartInfo { FileName = _pendingAppUpdate.ReleaseUrl, UseShellExecute = true });
            return;
        }

        IsDownloading = true;
        try
        {
            var staged = await _appUpdateService.DownloadAndStageUpdateAsync(_pendingAppUpdate);
            if (OperatingSystem.IsWindows())
            {
                var psi = AppUpdateService.BuildWindowsApplyStartInfo(staged, AppContext.BaseDirectory, Environment.ProcessId);
                Process.Start(psi);
                Environment.Exit(0);
            }
            else
            {
                Process.Start(new ProcessStartInfo { FileName = staged, UseShellExecute = true });
                StatusMessage = $"Downloaded update to {staged}.";
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Self-update failed: {ex.Message}";
        }
        finally
        {
            IsDownloading = false;
        }
    }

    partial void OnSelectedInstallationChanged(GameInstallation? value)
    {
        if (value is null || IsBusy || ReferenceEquals(value, _install))
            return;

        _install = value;
        _ = ScanCurrentInstallAsync();
    }

    public async Task SetManualInstallPathAsync(string folderPath)
    {
        var found = _discovery.InspectPath(folderPath, Storefront.Manual);
        if (found is null)
        {
            StatusMessage = "Selected folder does not contain an FM27 database (shared/data/database/db).";
            return;
        }

        _install = found;
        await ScanCurrentInstallAsync();
    }

    [RelayCommand]
    private async Task RefreshAllAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        StatusMessage = "Scanning FM27 installation...";
        try
        {
            UpdateProcessStatus();

            if (_install is null)
            {
                var found = await Task.Run(() => _discovery.DiscoverAll());
                Installations.Clear();
                foreach (var item in found)
                    Installations.Add(item);
                HasMultipleInstalls = Installations.Count > 1;
                _install = found.FirstOrDefault();
                SelectedInstallation = _install;
            }
            else
            {
                _install = _discovery.InspectPath(_install.DisplayPath, _install.Storefront) ?? _install;
            }

            if (_install is null)
            {
                HasInstall = false;
                StorefrontLabel = "Not found";
                InstallPath = "Click Browse... to locate your FM27 folder";
                StatusMessage = "FM27 installation not found automatically. Use Browse... above.";
                return;
            }

            await ScanCurrentInstallAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Scan error: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ScanCurrentInstallAsync()
    {
        if (_install is null) return;

        var install = _install;
        HasInstall = true;
        StorefrontLabel = install.StorefrontLabel;
        InstallPath = install.ResolvedPath;
        VersionLabel = install.DetectedVersionLabel;
        WritabilityLabel = install.IsWritable ? "Writable" : install.IsLockedWindowsApps ? "Locked WindowsApps" : "Read-only";
        DbVersionsLabel = string.Join(", ", install.DatabaseVersions);

        var (state, fp, drift, rn, bep, packs, leftovers, editors, manifest) = await Task.Run(async () =>
        {
            var st = await _stateStore.GetOrCreateInstallStateAsync(install);
            var f = await _fingerprintService.CaptureAsync(install);
            var d = _fingerprintService.EvaluateDrift(install, f, st.LastKnownFingerprint);
            var r = _realNamesService.InspectStatus(install);
            var b = _bepInExService.Inspect(install);
            var p = _graphicsService.ScanPacks(install);
            var l = _graphicsService.FindLeftoverGraphicsFolders(install);
            var e = _editorService.Scan(install);
            var m = await _backupService.LoadManifestAsync(install);
            return (st, f, d, r, b, p, l, e, m);
        });

        _installState = state;
        OnPropertyChanged(nameof(IsXboxGamePassInstall));
        _currentFingerprint = fp;
        _driftReport = drift;
        _realNamesStatus = rn;
        _bepInExStatus = bep;
        _rawPacks = packs;
        _leftovers = leftovers;
        _rawEditors = editors;
        _rawSkins = _profileService.ScanSkins(install);

        if (WatchGamePatches)
            _patchWatcher.Start(install);

        var issues = new List<DiagnosticIssue>();
        if (install.IsLockedWindowsApps)
        {
            issues.Add(new DiagnosticIssue
            {
                Severity = IssueSeverity.Error,
                Code = "INSTALL_LOCKED_WINDOWSAPPS",
                Title = "Xbox Game Pass folder is locked (WindowsApps)",
                Detail = "Windows blocks direct writes inside C:\\Program Files\\WindowsApps.",
                FixHint = "In the Xbox App, open Football Manager 27 > Manage > Files > Enable advanced management features."
            });
        }
        if (drift.NeedsReapply)
        {
            issues.Add(new DiagnosticIssue
            {
                Severity = drift.GameBinaryChanged ? IssueSeverity.Error : IssueSeverity.Warning,
                Code = "PATCH_DRIFT_DETECTED",
                Title = "Patch drift detected",
                Detail = drift.Summary,
                FixHint = "Open Patch Guard to run One-Click Post-Patch Recovery."
            });
        }
        issues.AddRange(bep.Issues);
        issues.AddRange(_graphicsService.CollectIssues(packs, leftovers));
        issues.AddRange(_editorService.CollectIssues(editors));

        _allIssues = issues.OrderByDescending(i => i.Severity).ToArray();

        DriftSummary = drift.Summary;
        DriftColor = drift.GameBinaryChanged ? "#F06060" : drift.NeedsReapply ? "#E5A93B" : "#34D399";
        DriftBg = drift.GameBinaryChanged ? "#2B1618" : drift.NeedsReapply ? "#292112" : "#11241C";
        RealNamesSummary = rn.Summary;
        FmExeHashText = fp.FmExeHash ?? (install.Storefront == Storefront.XboxGamePass ? "protected (Xbox Game Pass)" : "(not found)");
        GameAssemblyHashText = fp.GameAssemblyHash ?? "(not found)";
        PortraitsHashText = fp.PortraitsBundleHash ?? "(not found)";

        HasBackup = manifest is not null;
        BackupSummary = manifest is not null
            ? $"Verified backup: {manifest.Entries.Count} files ({manifest.CreatedUtc.LocalDateTime:yyyy-MM-dd HH:mm})" + (manifest.IncludesPortraitsBundle ? " + portraits" : "")
            : "No vanilla backup created yet";

        RegisteredRealNamesPath = string.IsNullOrEmpty(state.RegisteredRealNamesSource)
            ? "None registered (choose a Real Names Fix ZIP or folder)"
            : state.RegisteredRealNamesSource;
        CanReapplyRealNames = !string.IsNullOrEmpty(state.RegisteredRealNamesSource)
                              && (File.Exists(state.RegisteredRealNamesSource) || Directory.Exists(state.RegisteredRealNamesSource));

        BepInExKindLabel = bep.KindLabel;
        BepInExHooksLabel = $"winhttp.dll: {(bep.HasWinhttpDll ? "OK" : "missing")}  |  version.dll: {(bep.HasVersionDll ? "PRESENT (conflict)" : "absent")}  |  doorstop_config.ini: {(bep.HasDoorstopConfig ? "OK" : "missing")}";
        _rawPlugins = bep.Plugins;
        ApplyPluginFilter();

        GraphicsPacks.Clear();
        foreach (var g in packs)
            GraphicsPacks.Add(new GraphicsPackRowViewModel(g));
        GraphicsSummary = $"{packs.Count} pack(s), {packs.Count(p => p.IsHealthy)} healthy";

        ApplyEditorFilter();

        InstalledMods.Clear();
        foreach (var mod in state.InstalledMods.OrderByDescending(m => m.InstalledUtc))
            InstalledMods.Add(new InstalledModRowViewModel(mod));

        SyncProfilesFromState(state);
        RefreshRecoveryPlan();
        RefreshPluginConfigAndCache(install);
        RefreshConfigStudio(install);
        RefreshLeftoverFolders(leftovers);
        RefreshSaves(install, state);
        RefreshDatabaseDiff(install);
        RefreshSkins(install, bep);
        SyncBisectState(state);
        RunCrashDoctorInternal(install, bep);

        var dismissedSet = new HashSet<string>(state.DismissedIssueKeys, StringComparer.OrdinalIgnoreCase);
        var visibleIssues = _allIssues
            .Where(i => i.Severity == IssueSeverity.Error || !dismissedSet.Contains(i.IssueKey ?? i.Code))
            .ToArray();
        DismissedIssuesCount = _allIssues.Count - visibleIssues.Length;

        Issues.Clear();
        foreach (var issue in visibleIssues)
            Issues.Add(new IssueRowViewModel(issue));

        DiagnosticReportText = _exporter.BuildSanitizedReport(install, fp, drift, rn, bep, packs, editors, _allIssues);

        KpiPatchStatus = drift.NeedsReapply ? "Drift" : "Clean";
        KpiPatchColor = drift.GameBinaryChanged ? "#F06060" : drift.NeedsReapply ? "#E5A93B" : "#34D399";
        KpiPatchSub = rn.IsApplied ? "Real Names active" : $"{rn.RemainingLicensingFileCount} licensing files";

        var enabledPlugins = bep.Plugins.Count(p => p.IsEnabled);
        KpiPluginCount = $"{enabledPlugins} / {bep.Plugins.Count}";
        KpiPluginSub = bep.KindLabel;
        SidebarPluginsLabel = bep.Plugins.Count > 0 ? $"{enabledPlugins}/{bep.Plugins.Count}" : "";

        KpiGraphicsCount = packs.Count.ToString();
        KpiGraphicsSub = $"{editors.Count(e => e.IsEnabled)} editor .fmf active";
        SidebarGraphicsLabel = packs.Count > 0 ? packs.Count.ToString() : "";

        var errors = visibleIssues.Count(i => i.Severity == IssueSeverity.Error);
        var warnings = visibleIssues.Count(i => i.Severity == IssueSeverity.Warning);
        var totalIssues = errors + warnings;
        KpiIssueCount = totalIssues.ToString();
        KpiIssueSub = errors > 0
            ? (warnings > 0 ? $"{errors} error(s), {warnings} warning(s)" : $"{errors} error(s)")
            : warnings > 0 ? $"{warnings} warning(s)" : "All checks clean";
        SidebarBadgeIssues = totalIssues;
        HasSidebarIssues = totalIssues > 0;
        SidebarBadgeDrift = drift.NeedsReapply;
        SidebarManagedModsCount = state.InstalledMods.Count;
        HasManagedMods = SidebarManagedModsCount > 0;

        StatusMessage = $"Scanned {install.StorefrontLabel} install ({install.DetectedVersionLabel}).";
    }

    [RelayCommand]
    private async Task SaveBaselineAsync()
    {
        if (_install is null || _currentFingerprint is null || _installState is null) return;
        try
        {
            var updated = _installState with { LastKnownFingerprint = _currentFingerprint };
            await _stateStore.UpdateInstallStateAsync(updated);
            _installState = updated;
            ShowToast("Saved current build fingerprint as baseline.");
            await ScanCurrentInstallAsync();
        }
        catch (Exception ex)
        {
            ShowToast($"Failed to save baseline: {ex.Message}", isError: true);
        }
    }

    [RelayCommand]
    private async Task CreateBackupAsync()
    {
        if (_install is null || IsBusy) return;
        IsBusy = true;
        StatusMessage = "Creating SHA-256 verified backup...";
        try
        {
            var manifest = await _backupService.CreateVanillaBackupAsync(_install, IncludePortraitsInBackup);
            if (_installState is not null)
            {
                await _stateStore.UpdateInstallStateAsync(_installState with
                {
                    VanillaBackupPath = _backupService.GetBackupDirectory(_install)
                });
            }
            ShowToast($"Backup created: {manifest.Entries.Count} files verified.");
            await ScanCurrentInstallAsync();
        }
        catch (Exception ex)
        {
            ShowToast($"Backup failed: {ex.Message}", isError: true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task RestoreBackupAsync()
    {
        if (_install is null || IsBusy) return;
        if (!IsConfirmingRestoreBackup)
        {
            IsConfirmingRestoreBackup = true;
            ShowToast("Click 'Confirm Restore?' again within 4s to overwrite game files from backup.", isWarning: true);
            _ = ResetConfirmFlagAsync(() => IsConfirmingRestoreBackup = false);
            return;
        }

        IsConfirmingRestoreBackup = false;
        IsBusy = true;
        StatusMessage = "Restoring files from verified backup...";
        try
        {
            var count = await _backupService.RestoreBackupAsync(_install);
            ShowToast($"Restored {count} verified file(s) from backup.");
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

    private static async Task ResetConfirmFlagAsync(Action resetAction)
    {
        await Task.Delay(4000);
        Dispatcher.UIThread.Post(resetAction);
    }

    public async Task ApplyRealNamesSourceAsync(string sourcePath)
    {
        if (_install is null || IsBusy) return;
        IsBusy = true;
        StatusMessage = "Applying Real Names Fix...";
        try
        {
            var (deleted, copied, layout) = await _realNamesService.ApplyAsync(_install, sourcePath);
            if (_installState is not null)
            {
                await _stateStore.UpdateInstallStateAsync(_installState with
                {
                    RegisteredRealNamesSource = sourcePath,
                    LastAppliedUtc = DateTimeOffset.UtcNow,
                    LastKnownFingerprint = await _fingerprintService.CaptureAsync(_install)
                });
            }
            StatusMessage = $"Applied Real Names Fix ({layout}): deleted {deleted}, copied {copied}.";
            await ScanCurrentInstallAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Real Names Fix failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ReapplyRealNamesAsync()
    {
        if (_installState?.RegisteredRealNamesSource is { } src && (File.Exists(src) || Directory.Exists(src)))
            await ApplyRealNamesSourceAsync(src);
        else
            StatusMessage = "Register a Real Names Fix ZIP first.";
    }

    [RelayCommand]
    private async Task TogglePluginAsync(PluginRowViewModel? row)
    {
        if (row is null || _install is null || IsBusy) return;
        try
        {
            var target = !row.IsEnabled;
            _bepInExService.SetPluginEnabled(_install, row.Model, target);
            ShowToast($"{row.Name} {(target ? "enabled" : "disabled")}.");
            await ScanCurrentInstallAsync();
        }
        catch (Exception ex)
        {
            ShowToast($"Could not toggle {row.Name}: {ex.Message}", isError: true);
        }
    }

    [RelayCommand]
    private void ViewBepInExLog()
    {
        if (_bepInExStatus is null) return;
        SelectedLogTitle = "BepInEx LogOutput.log";
        LogViewerText = _bepInExService.ReadLogTail(_bepInExStatus.LogOutputPath, 160);
        PluginsSubTabIndex = 2;
    }

    [RelayCommand]
    private void ViewPluginLog(PluginRowViewModel? row)
    {
        if (row is null || _bepInExStatus is null) return;
        if (row.Model.PluginLogPath is { } path && File.Exists(path))
        {
            SelectedLogTitle = $"{row.Name} Log";
            LogViewerText = _bepInExService.ReadLogTail(path, 160);
        }
        else
        {
            SelectedLogTitle = $"{row.Name} (from LogOutput.log)";
            LogViewerText = _bepInExService.ReadPluginLinesFromLogOutput(_bepInExStatus.LogOutputPath, row.Name, 160);
        }
        PluginsSubTabIndex = 2;
    }

    [RelayCommand]
    private async Task MeasureGraphicsSizesAsync()
    {
        if (IsMeasuringSizes || GraphicsPacks.Count == 0) return;
        _measureCts?.Cancel();
        _measureCts = new CancellationTokenSource();
        var ct = _measureCts.Token;

        IsMeasuringSizes = true;
        StatusMessage = "Measuring graphics pack sizes in background...";
        try
        {
            foreach (var row in GraphicsPacks.ToArray())
            {
                ct.ThrowIfCancellationRequested();
                row.SizeText = "Measuring...";
                var (files, bytes) = await _graphicsService.MeasurePackAsync(row.Model.FullPath, ct);
                Dispatcher.UIThread.Post(() =>
                {
                    row.SizeText = $"{FileOperations.FormatBytes(bytes)} ({files:N0} files)";
                });
            }
            StatusMessage = "Finished measuring graphics pack sizes.";
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Size measurement cancelled.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Size measurement failed: {ex.Message}";
        }
        finally
        {
            IsMeasuringSizes = false;
        }
    }

    [RelayCommand]
    private async Task ToggleEditorFileAsync(EditorDataRowViewModel? row)
    {
        if (row is null || _install is null || IsBusy) return;
        try
        {
            var target = !row.Model.IsEnabled;
            _editorService.SetEnabled(_install, row.Model, target);
            StatusMessage = $"{row.FileName} {(target ? "enabled" : "disabled")}.";
            await ScanCurrentInstallAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Could not toggle {row.FileName}: {ex.Message}";
        }
    }

    public async Task InspectModSourceAsync(string sourcePath, string? subChoiceId = null)
    {
        if (_install is null)
        {
            StatusMessage = "Select an FM27 installation before installing mods.";
            return;
        }

        IsBusy = true;
        SelectedTabIndex = 2;
        StatusMessage = $"Inspecting {Path.GetFileName(sourcePath)}...";
        try
        {
            var preview = await _inspector.InspectAsync(_install, sourcePath, subChoiceId);
            PendingPreview = preview;
            HasPendingPreview = true;

            PreviewChoices.Clear();
            foreach (var c in preview.SubChoices)
                PreviewChoices.Add(c);
            HasPreviewChoices = PreviewChoices.Count > 1;
            SelectedPreviewChoice = preview.SubChoices.FirstOrDefault(c => c.Id == preview.SelectedSubChoiceId)
                                    ?? preview.SubChoices.FirstOrDefault();

            HasPreviewWarnings = preview.Warnings.Count > 0;
            PreviewWarningsText = string.Join(Environment.NewLine, preview.Warnings);
            StatusMessage = preview.CanInstall
                ? $"Ready to install: {preview.KindLabel}."
                : $"Cannot install: {preview.Summary}";
        }
        catch (Exception ex)
        {
            HasPendingPreview = false;
            PendingPreview = null;
            StatusMessage = $"Inspection failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ConfirmInstallPendingAsync()
    {
        if (_install is null || PendingPreview is null || IsBusy)
            return;

        IsBusy = true;
        StatusMessage = $"Installing {PendingPreview.PackageName}...";
        try
        {
            var record = await _installer.InstallAsync(_install, PendingPreview);
            ClearPendingPreview();
            StatusMessage = $"Installed {record.Name} ({record.KindLabel}).";
            await ScanCurrentInstallAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Install failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void ClearPendingPreview()
    {
        PendingPreview = null;
        HasPendingPreview = false;
        HasPreviewChoices = false;
        PreviewChoices.Clear();
        HasPreviewWarnings = false;
        PreviewWarningsText = "";
    }

    [RelayCommand]
    private async Task UninstallModAsync(InstalledModRowViewModel? row)
    {
        if (_install is null || row is null || IsBusy)
            return;

        if (!row.IsConfirming)
        {
            row.IsConfirming = true;
            ShowToast($"Click 'Confirm?' again within 4s to uninstall {row.Name}.", isWarning: true);
            _ = ResetConfirmFlagAsync(() => row.IsConfirming = false);
            return;
        }

        row.IsConfirming = false;
        IsBusy = true;
        StatusMessage = $"Uninstalling {row.Name}...";
        try
        {
            await _installer.UninstallAsync(_install, row.Model);
            ShowToast($"Uninstalled {row.Name}.");
            await ScanCurrentInstallAsync();
        }
        catch (Exception ex)
        {
            ShowToast($"Uninstall failed: {ex.Message}", isError: true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task SetAllEditorFilesEnabledAsync(string enabledText)
    {
        if (_install is null || IsBusy || !bool.TryParse(enabledText, out var enabled))
            return;

        IsBusy = true;
        try
        {
            int changed = 0;
            foreach (var file in _rawEditors.Where(f => f.IsEnabled != enabled))
            {
                _editorService.SetEnabled(_install, file, enabled);
                changed++;
            }
            StatusMessage = $"{(enabled ? "Enabled" : "Disabled")} {changed} .fmf file(s).";
            await ScanCurrentInstallAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Bulk toggle failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void ApplyPluginFilter()
    {
        var query = (PluginSearchText ?? "").Trim();
        var filtered = _rawPlugins.Where(p =>
        {
            if (ShowProblemPluginsOnly && (!p.IsEnabled || p.LogHealth is not (LogHealth.Warning or LogHealth.Error)))
                return false;
            if (query.Length > 0
                && !p.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                && !p.LogSummary.Contains(query, StringComparison.OrdinalIgnoreCase))
                return false;
            return true;
        }).ToArray();

        Plugins.Clear();
        foreach (var p in filtered)
            Plugins.Add(new PluginRowViewModel(p));
    }

    private void ApplyEditorFilter()
    {
        var query = (EditorSearchText ?? "").Trim();
        var filtered = string.IsNullOrEmpty(query)
            ? _rawEditors
            : _rawEditors.Where(e => e.FileName.Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();

        EditorFiles.Clear();
        foreach (var e in filtered)
            EditorFiles.Add(new EditorDataRowViewModel(e));

        EditorSummary = string.IsNullOrEmpty(query)
            ? $"{_rawEditors.Count(e => e.IsEnabled)} enabled / {_rawEditors.Count} total .fmf file(s)"
            : $"Showing {filtered.Count} of {_rawEditors.Count} .fmf file(s) ({_rawEditors.Count(e => e.IsEnabled)} enabled)";
    }

    private void UpdateProcessStatus()
    {
        IsGameRunning = _processGuard.IsGameRunning(out var pids);
        GameProcessLabel = IsGameRunning ? $"FM27 Running ({pids[0]})" : "FM27 Closed";
        GameProcessColor = IsGameRunning ? "#E5A93B" : "#34D399";
    }

    public void Dispose()
    {
        _processTimer?.Stop();
        _toastTimer?.Stop();
        _downloadsWatcher.Dispose();
        _patchWatcher.Dispose();
        _measureCts?.Dispose();
        ClearAssetMatches();
        ClearCollisionItems();
    }
}
