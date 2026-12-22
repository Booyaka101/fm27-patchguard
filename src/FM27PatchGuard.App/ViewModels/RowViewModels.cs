using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using FM27PatchGuard.Core.Models;
using FM27PatchGuard.Core.Services;

namespace FM27PatchGuard.App.ViewModels;

public sealed partial class PluginRowViewModel : ObservableObject
{
    public PluginInfo Model { get; }
    public string Name => Model.Name;
    public string KindText => Model.IsSingleDll ? "Single DLL" : "Folder";
    public string VersionText => string.IsNullOrWhiteSpace(Model.Version) ? "-" : Model.Version;
    public string LogSummary => Model.LogSummary;
    public string HealthText => Model.IsEnabled ? Model.LogHealth.ToString() : "Disabled";
    public bool IsEnabled => Model.IsEnabled;
    public string ToggleLabel => Model.IsEnabled ? "Disable" : "Enable";
    public bool HasLog => !string.IsNullOrEmpty(Model.PluginLogPath) || Model.HasLogOutputMatch;

    public string StatusDotColor => !Model.IsEnabled ? "#666E7C" : Model.LogHealth switch
    {
        LogHealth.Healthy => "#34D399",
        LogHealth.Warning => "#E5A93B",
        LogHealth.Error => "#F06060",
        _ => "#9BA3B0"
    };

    public string HealthBadgeColor => !Model.IsEnabled ? "#666E7C" : Model.LogHealth switch
    {
        LogHealth.Healthy => "#34D399",
        LogHealth.Warning => "#E5A93B",
        LogHealth.Error => "#F06060",
        _ => "#9BA3B0"
    };

    public string HealthBadgeBg => !Model.IsEnabled ? "#1D212A" : Model.LogHealth switch
    {
        LogHealth.Healthy => "#11241C",
        LogHealth.Warning => "#292112",
        LogHealth.Error => "#2B1618",
        _ => "#1D212A"
    };

    public PluginRowViewModel(PluginInfo model)
    {
        Model = model;
    }
}

public sealed partial class GraphicsPackRowViewModel : ObservableObject
{
    public GraphicsPackInfo Model { get; }
    public string Name => Model.Name;
    public string Category => Model.Category;
    public string ConfigText => Model.ConfigXmlCount > 0 ? $"{Model.ConfigXmlCount} valid" : "Missing";
    public string StatusText
    {
        get
        {
            if (Model.InvalidXmlFiles.Count > 0) return $"Invalid XML ({Model.InvalidXmlFiles.Count})";
            if (Model.IsDoubleNested) return "Double-nested";
            if (Model.HasCloudPlaceholders) return "OneDrive cloud";
            if (Model.ConfigXmlCount == 0) return "No config.xml";
            return "Healthy";
        }
    }

    public string StatusDotColor => Model.IsHealthy ? "#34D399" : Model.InvalidXmlFiles.Count > 0 ? "#F06060" : "#E5A93B";
    public string StatusColor => Model.IsHealthy ? "#34D399" : Model.InvalidXmlFiles.Count > 0 ? "#F06060" : "#E5A93B";
    public string StatusBg => Model.IsHealthy ? "#11241C" : Model.InvalidXmlFiles.Count > 0 ? "#2B1618" : "#292112";
    public bool CanFixDoubleNest => Model.IsDoubleNested;

    [ObservableProperty]
    private string _sizeText = "-";

    public GraphicsPackRowViewModel(GraphicsPackInfo model)
    {
        Model = model;
        if (model.SizeBytes is { } bytes && model.FileCount is { } count)
            _sizeText = $"{FileOperations.FormatBytes(bytes)} ({count:N0} files)";
    }
}

public sealed partial class EditorDataRowViewModel : ObservableObject
{
    public EditorDataFileInfo Model { get; }
    public string FileName => Model.FileName;
    public string SizeText => FileOperations.FormatBytes(Model.SizeBytes);
    public string StateText => Model.IsEnabled ? "Enabled" : "Disabled";
    public string ToggleLabel => Model.IsEnabled ? "Disable" : "Enable";
    public string ConflictText => Model.ConflictGroup ?? "";
    public bool HasConflict => !string.IsNullOrEmpty(Model.ConflictGroup);

    public EditorDataRowViewModel(EditorDataFileInfo model)
    {
        Model = model;
    }
}

public sealed class IssueRowViewModel
{
    public DiagnosticIssue Model { get; }
    public string SeverityText => Model.Severity.ToString().ToUpperInvariant();
    public string Title => Model.Title;
    public string Detail => Model.Detail;
    public string FixHint => Model.FixHint;

    public int ActionTargetTab { get; }
    public string ActionLabel { get; }
    public string QuickFixLabel { get; }
    public bool HasQuickFix { get; }
    public bool CanViewLog { get; }
    public bool CanDismiss { get; }
    public bool IsErrorSeverity => Model.Severity == IssueSeverity.Error;
    public string QuickFixButtonClass => IsErrorSeverity ? "tonal" : "warn-tonal";

    public string StatusDotColor => Model.Severity switch
    {
        IssueSeverity.Error => "#F06060",
        IssueSeverity.Warning => "#E5A93B",
        _ => "#60A5FA"
    };

    public string AccentColor => Model.Severity switch
    {
        IssueSeverity.Error => "#F06060",
        IssueSeverity.Warning => "#E5A93B",
        _ => "#60A5FA"
    };

    public string BadgeBg => Model.Severity switch
    {
        IssueSeverity.Error => "#2B1618",
        IssueSeverity.Warning => "#292112",
        _ => "#132135"
    };

    public IssueRowViewModel(DiagnosticIssue model)
    {
        Model = model;
        var code = model.Code ?? "";
        if (code.Contains("PLUGIN", StringComparison.OrdinalIgnoreCase)
            || code.Contains("BEPINEX", StringComparison.OrdinalIgnoreCase))
        {
            ActionTargetTab = 4;
            ActionLabel = "Inspect Plugins";
        }
        else if (code.Contains("DRIFT", StringComparison.OrdinalIgnoreCase)
                 || code.Contains("REAL_NAMES", StringComparison.OrdinalIgnoreCase)
                 || code.Contains("REALNAMES", StringComparison.OrdinalIgnoreCase)
                 || code.Contains("WINDOWSAPPS", StringComparison.OrdinalIgnoreCase)
                 || code.Contains("LOCKED", StringComparison.OrdinalIgnoreCase))
        {
            ActionTargetTab = 3;
            ActionLabel = "Open Patch Guard";
        }
        else if (code.Contains("GRAPHICS", StringComparison.OrdinalIgnoreCase)
                 || code.Contains("EDITOR", StringComparison.OrdinalIgnoreCase)
                 || code.Contains("FMF", StringComparison.OrdinalIgnoreCase)
                 || code.Contains("XML", StringComparison.OrdinalIgnoreCase)
                 || code.Contains("LEFTOVER", StringComparison.OrdinalIgnoreCase)
                 || code.Contains("NEST", StringComparison.OrdinalIgnoreCase))
        {
            ActionTargetTab = 5;
            ActionLabel = "Open Graphics";
        }
        else
        {
            ActionTargetTab = 7;
            ActionLabel = "Diagnostics";
        }

        if (string.Equals(code, "BEPINEX_DUPLICATE_HOOK", StringComparison.OrdinalIgnoreCase))
        {
            QuickFixLabel = "Remove version.dll";
            HasQuickFix = true;
        }
        else if ((string.Equals(code, "PLUGIN_LOG_ERROR", StringComparison.OrdinalIgnoreCase)
                  || string.Equals(code, "PLUGIN_LOG_WARNING", StringComparison.OrdinalIgnoreCase))
                 && !string.IsNullOrWhiteSpace(model.TargetPluginName))
        {
            QuickFixLabel = "Disable Plugin";
            HasQuickFix = true;
            CanViewLog = true;
        }
        else if (string.Equals(code, "GRAPHICS_DOUBLE_NESTED", StringComparison.OrdinalIgnoreCase))
        {
            QuickFixLabel = "Fix Nesting";
            HasQuickFix = true;
        }
        else if (string.Equals(code, "BEPINEX_WRONG_EDITION", StringComparison.OrdinalIgnoreCase)
                 || string.Equals(code, "BEPINEX_ORPHAN_PLUGINS", StringComparison.OrdinalIgnoreCase))
        {
            QuickFixLabel = "Open Catalog";
            HasQuickFix = true;
        }
        else if (string.Equals(code, "PATCH_DRIFT_DETECTED", StringComparison.OrdinalIgnoreCase))
        {
            QuickFixLabel = "Open Recovery";
            HasQuickFix = true;
        }
        else
        {
            QuickFixLabel = ActionLabel;
            HasQuickFix = true;
        }

        CanDismiss = model.Severity != IssueSeverity.Error
                     && !string.IsNullOrWhiteSpace(model.IssueKey ?? model.Code);
    }
}

public sealed partial class InstalledModRowViewModel : ObservableObject
{
    public InstalledModRecord Model { get; }
    public string Name => Model.Name;
    public string KindLabel => Model.KindLabel;
    public string TargetPath => Model.TargetPath;
    public string FilesText => Model.InstalledFiles.Count > 0 ? $"{Model.InstalledFiles.Count} file(s)" : "Managed";
    public string InstalledAt => Model.InstalledUtc.LocalDateTime.ToString("yyyy-MM-dd HH:mm");
    public bool ReapplyAfterPatch => Model.ReapplyAfterPatch;

    [ObservableProperty] private bool _isConfirming;

    partial void OnIsConfirmingChanged(bool value)
    {
        OnPropertyChanged(nameof(UninstallButtonText));
    }

    public string UninstallButtonText => IsConfirming ? "Confirm?" : "Uninstall";

    public InstalledModRowViewModel(InstalledModRecord model)
    {
        Model = model;
    }
}

public sealed partial class CatalogFilterItemViewModel : ObservableObject
{
    public string Key { get; }
    public string Label { get; }

    [ObservableProperty] private int _count;
    [ObservableProperty] private bool _isSelected;

    public string DisplayText => Count > 0 ? $"{Label} ({Count})" : Label;

    partial void OnCountChanged(int value) => OnPropertyChanged(nameof(DisplayText));

    public CatalogFilterItemViewModel(string key, string label, bool isSelected = false)
    {
        Key = key;
        Label = label;
        _isSelected = isSelected;
    }
}

public sealed class CatalogModRowViewModel
{
    public CatalogModStatus Status { get; }
    public CatalogModEntry Entry => Status.Entry;
    public string Name => Entry.Name;
    public string Author => Entry.Author;
    public string Category => Entry.Category;
    public string Description => Entry.Description;
    public string StatusMessage => Status.StatusMessage;
    public string LatestVersionText => Status.Release.LatestVersion;
    public string InstalledVersionText => string.IsNullOrWhiteSpace(Status.InstalledVersion) ? "-" : Status.InstalledVersion;
    public string CompactVersionText => IsUpdateAvailable
        ? $"{InstalledVersionText} -> {LatestVersionText}"
        : (IsInstalled && !string.IsNullOrWhiteSpace(Status.InstalledVersion) ? InstalledVersionText : LatestVersionText);
    public string MetaLine => $"By {Author}  |  Installed: {InstalledVersionText}  |  Latest: {LatestVersionText}";
    public bool IsStarterStack => Entry.IsStarterStack;
    public bool IsExternal => ModCatalogService.ResolveEffectiveDelivery(Entry) == CatalogDeliveryKind.ExternalInstaller;
    public bool IsGuided => ModCatalogService.ResolveEffectiveDelivery(Entry) == CatalogDeliveryKind.GuidedExternal;
    public bool IsInstalled => Status.State != CatalogInstallState.NotInstalled;
    public bool IsUpdateAvailable => Status.State == CatalogInstallState.UpdateAvailable;
    public bool HasCompatNote => !string.IsNullOrWhiteSpace(Entry.CompatibilityNote);
    public string CompatNote => Entry.CompatibilityNote ?? "";
    public bool IsPrimaryAction => !IsGuided && Status.State is CatalogInstallState.NotInstalled or CatalogInstallState.UpdateAvailable;
    public bool IsInstallAction => !IsGuided && Status.State == CatalogInstallState.NotInstalled;
    public bool IsUpdateAction => !IsGuided && Status.State == CatalogInstallState.UpdateAvailable;
    public bool IsQuietAction => !IsInstallAction && !IsUpdateAction;

    public string StatusDotColor => Status.State switch
    {
        CatalogInstallState.UpToDate => "#34D399",
        CatalogInstallState.UpdateAvailable => "#E5A93B",
        CatalogInstallState.InstalledUnknownVersion => "#60A5FA",
        _ => "#666E7C"
    };

    public string StateText => Status.State switch
    {
        CatalogInstallState.UpToDate => "Up to Date",
        CatalogInstallState.UpdateAvailable => "Update",
        CatalogInstallState.InstalledUnknownVersion => "Installed",
        _ => "Not Installed"
    };

    public string StateColor => Status.State switch
    {
        CatalogInstallState.UpToDate => "#34D399",
        CatalogInstallState.UpdateAvailable => "#E5A93B",
        CatalogInstallState.InstalledUnknownVersion => "#60A5FA",
        _ => "#9BA3B0"
    };

    public string StateBg => Status.State switch
    {
        CatalogInstallState.UpToDate => "#11241C",
        CatalogInstallState.UpdateAvailable => "#292112",
        CatalogInstallState.InstalledUnknownVersion => "#132135",
        _ => "#1D212A"
    };

    public string ActionLabel => IsGuided
        ? (IsInstalled ? "Open Page ↗" : "Download ↗")
        : Status.State switch
        {
            CatalogInstallState.UpdateAvailable => "Update",
            CatalogInstallState.UpToDate => IsExternal ? "Download Again" : "Reinstall",
            CatalogInstallState.InstalledUnknownVersion => IsExternal ? "Download Again" : "Reinstall",
            _ => IsExternal ? "Download" : "Install"
        };

    public CatalogModRowViewModel(CatalogModStatus status)
    {
        Status = status;
    }
}

public sealed class ModProfileRowViewModel
{
    public ModProfile Model { get; }
    public string Name => Model.Name;
    public string Description => string.IsNullOrWhiteSpace(Model.Description)
        ? $"{Model.EnabledPlugins.Count} plugin(s), {Model.EnabledEditorData.Count} .fmf, {Model.EnabledSkins.Count} skin(s)"
        : Model.Description;
    public bool IsActive { get; }
    public string ActiveText => IsActive ? "Active" : "";

    public ModProfileRowViewModel(ModProfile model, bool isActive)
    {
        Model = model;
        IsActive = isActive;
    }
}

public sealed class CrashSuspectRowViewModel
{
    public CrashSuspect Model { get; }
    public string PluginName => Model.PluginName;
    public string ConfidenceText => Model.Confidence.ToString().ToUpperInvariant();
    public string Reason => Model.PlainEnglishReason;
    public string Evidence => Model.EvidenceExcerpt;
    public bool CanDisable => Model.CanDisablePlugin;

    public string AccentColor => Model.Confidence switch
    {
        SuspectConfidence.High => "#F06060",
        SuspectConfidence.Medium => "#E5A93B",
        _ => "#60A5FA"
    };

    public string BadgeBg => Model.Confidence switch
    {
        SuspectConfidence.High => "#2B1618",
        SuspectConfidence.Medium => "#292112",
        _ => "#132135"
    };

    public CrashSuspectRowViewModel(CrashSuspect model)
    {
        Model = model;
    }
}

public sealed partial class LeftoverFolderRowViewModel : ObservableObject
{
    public LeftoverGraphicsFolder Model { get; }
    public string GameName => Model.GameName;
    public string FullPath => Model.FullPath;

    [ObservableProperty] private bool _isConfirming;

    partial void OnIsConfirmingChanged(bool value)
    {
        OnPropertyChanged(nameof(RemoveButtonText));
    }

    public string RemoveButtonText => IsConfirming ? "Confirm Remove?" : "Remove Old Graphics";

    public LeftoverFolderRowViewModel(LeftoverGraphicsFolder model)
    {
        Model = model;
    }
}

public sealed class GraphicsAssetMatchRowViewModel : IDisposable
{
    public GraphicsAssetMatch Model { get; }
    public string PackName => Model.PackName;
    public string Category => Model.Category;
    public string MappingTarget => Model.MappingTarget;
    public string SizeText => FileOperations.FormatBytes(Model.FileSizeBytes);
    public Bitmap? Thumbnail { get; }

    public GraphicsAssetMatchRowViewModel(GraphicsAssetMatch model)
    {
        Model = model;
        Thumbnail = ThumbnailHelper.TryDecode(model.ImagePath, 128);
    }

    public void Dispose()
    {
        Thumbnail?.Dispose();
    }
}

internal static class ThumbnailHelper
{
    public static Bitmap? TryDecode(string path, int width)
    {
        try
        {
            var bytes = File.ReadAllBytes(path);
            using var ms = new MemoryStream(bytes);
            return Bitmap.DecodeToWidth(ms, width);
        }
        catch
        {
            return null;
        }
    }
}

public sealed partial class ConfigEntryRowViewModel : ObservableObject
{
    public BepInExConfigEntry Model { get; }
    public string Section => Model.Section;
    public string Key => Model.Key;
    public string Description => Model.Description;
    public string DefaultLabel => Model.DefaultValue is null ? "" : $"Default: {Model.DefaultValue}";
    public IReadOnlyList<string> AcceptableValues => Model.AcceptableValues;
    public bool IsBoolean => Model.Kind == ConfigValueKind.Boolean;
    public bool IsChoice => Model.Kind == ConfigValueKind.Choice;
    public bool IsText => !IsBoolean && !IsChoice;
    public bool CanReset => Model.DefaultValue is not null;

    [ObservableProperty]
    private string _value;

    public bool BoolValue
    {
        get => bool.TryParse(Value, out var b) && b;
        set
        {
            Value = value ? "true" : "false";
            OnPropertyChanged();
        }
    }

    public bool IsModified =>
        Model.DefaultValue is not null && !string.Equals(Value.Trim(), Model.DefaultValue.Trim(), StringComparison.OrdinalIgnoreCase);

    partial void OnValueChanged(string value)
    {
        OnPropertyChanged(nameof(IsModified));
        if (IsBoolean)
            OnPropertyChanged(nameof(BoolValue));
    }

    public void ResetToDefault()
    {
        if (Model.DefaultValue is not null)
            Value = Model.DefaultValue;
    }

    public ConfigEntryRowViewModel(BepInExConfigEntry model)
    {
        Model = model;
        _value = model.Value;
    }
}

public sealed class SaveFileRowViewModel
{
    public SaveFileInfo Model { get; }
    public string FileName => Model.FileName;
    public string SizeText => FileOperations.FormatBytes(Model.SizeBytes);
    public string ModifiedText => Model.LastModifiedUtc.LocalDateTime.ToString("yyyy-MM-dd HH:mm");
    public bool IsBound => !string.IsNullOrWhiteSpace(Model.BoundProfileName);
    public string BoundProfileText => IsBound ? Model.BoundProfileName! : "Unbound";
    public bool IsXboxCloud => Model.StorageKind == SaveStorageKind.XboxCloudContainer;
    public string SourceLabel => IsXboxCloud ? "Xbox Cloud" : "Local";
    public string SourceColor => IsXboxCloud ? "#60A5FA" : "#9BA3B0";
    public string SourceBg => IsXboxCloud ? "#132135" : "#1D212A";
    public string BoundBadgeColor => IsBound ? "#34D399" : "#666E7C";
    public string BoundBadgeBg => IsBound ? "#11241C" : "#1D212A";
    public string SnapshotsText => $"{Model.SnapshotCount} snapshot(s)";

    public SaveFileRowViewModel(SaveFileInfo model)
    {
        Model = model;
    }
}

public sealed partial class SaveSnapshotRowViewModel : ObservableObject
{
    public SaveSnapshotRecord Model { get; }
    public string OriginalFileName => Model.OriginalFileName;
    public string CreatedText => Model.CreatedUtc.LocalDateTime.ToString("yyyy-MM-dd HH:mm");
    public string SizeText => FileOperations.FormatBytes(Model.SizeBytes);
    public string NoteText => string.IsNullOrWhiteSpace(Model.Note) ? "Manual snapshot" : Model.Note;

    [ObservableProperty] private bool _isConfirming;

    partial void OnIsConfirmingChanged(bool value) => OnPropertyChanged(nameof(DeleteButtonText));

    public string DeleteButtonText => IsConfirming ? "Confirm?" : "Delete";

    public SaveSnapshotRowViewModel(SaveSnapshotRecord model)
    {
        Model = model;
    }
}

public sealed class GraphicsCollisionRowViewModel : IDisposable
{
    public GraphicsCollision Model { get; }
    public string Target => Model.MappingTarget;
    public string WinnerPack => Model.Entries.FirstOrDefault(e => e.IsWinner)?.PackName ?? "-";
    public string ShadowedPack => Model.Entries.FirstOrDefault(e => !e.IsWinner)?.PackName ?? "-";
    public string Summary => $"{WinnerPack} overrides {ShadowedPack}" + (Model.Entries.Count > 2 ? $" (+{Model.Entries.Count - 2} more)" : "");
    public Bitmap? WinnerThumb { get; }
    public Bitmap? ShadowedThumb { get; }

    public GraphicsCollisionRowViewModel(GraphicsCollision model)
    {
        Model = model;
        var winner = model.Entries.FirstOrDefault(e => e.IsWinner);
        var shadowed = model.Entries.FirstOrDefault(e => !e.IsWinner);
        if (winner is not null)
            WinnerThumb = ThumbnailHelper.TryDecode(winner.ImagePath, 96);
        if (shadowed is not null)
            ShadowedThumb = ThumbnailHelper.TryDecode(shadowed.ImagePath, 96);
    }

    public void Dispose()
    {
        WinnerThumb?.Dispose();
        ShadowedThumb?.Dispose();
    }
}

public sealed class MissingGraphicsRowViewModel
{
    public string PackName { get; }
    public string ConfigXmlPath { get; }
    public int MissingCount { get; }
    public string SampleText { get; }

    public MissingGraphicsRowViewModel(string packName, string configXmlPath, int missingCount, string sampleText)
    {
        PackName = packName;
        ConfigXmlPath = configXmlPath;
        MissingCount = missingCount;
        SampleText = sampleText;
    }
}

public sealed class DbDiffRowViewModel
{
    public DbDiffEntry Model { get; }
    public string RelativePath => Model.RelativePath;
    public string ToggleLabel => Model.IsDisabled ? "Restore" : "Disable";
    public string StateText => Model.IsDisabled ? "Disabled" : "Active";

    public DbDiffRowViewModel(DbDiffEntry model)
    {
        Model = model;
    }
}

public sealed class SkinPackageRowViewModel
{
    public SkinPackageInfo Model { get; }
    public string DisplayName => Model.DisplayName;
    public string MetaText => $"{(string.IsNullOrWhiteSpace(Model.Author) ? "Unknown author" : Model.Author)}{(string.IsNullOrWhiteSpace(Model.Version) ? "" : $"  |  v{Model.Version}")}  |  {Model.AssetFileCount:N0} files";
    public string HealthSummary => Model.HealthSummary;
    public string StatusDotColor => Model.IsEnabled ? "#34D399" : "#666E7C";
    public string StateText => Model.IsEnabled ? "Enabled" : "Disabled";
    public string StateColor => Model.IsEnabled ? "#34D399" : "#666E7C";
    public string StateBg => Model.IsEnabled ? "#11241C" : "#1D212A";

    public SkinPackageRowViewModel(SkinPackageInfo model)
    {
        Model = model;
    }
}
