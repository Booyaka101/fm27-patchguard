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
    public bool HasLog => !string.IsNullOrEmpty(Model.PluginLogPath);

    public string HealthBadgeColor => !Model.IsEnabled ? "#6E7681" : Model.LogHealth switch
    {
        LogHealth.Healthy => "#2EA043",
        LogHealth.Warning => "#D29922",
        LogHealth.Error => "#F85149",
        _ => "#8B949E"
    };

    public string HealthBadgeBg => !Model.IsEnabled ? "#1F2630" : Model.LogHealth switch
    {
        LogHealth.Healthy => "#132A1C",
        LogHealth.Warning => "#2E220D",
        LogHealth.Error => "#321617",
        _ => "#1F2630"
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

    public string StatusColor => Model.IsHealthy ? "#2EA043" : Model.InvalidXmlFiles.Count > 0 ? "#F85149" : "#D29922";
    public string StatusBg => Model.IsHealthy ? "#132A1C" : Model.InvalidXmlFiles.Count > 0 ? "#321617" : "#2E220D";
    public bool CanFixDoubleNest => Model.IsDoubleNested;

    [ObservableProperty]
    private string _sizeText = "Click Measure";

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

    public string AccentColor => Model.Severity switch
    {
        IssueSeverity.Error => "#F85149",
        IssueSeverity.Warning => "#D29922",
        _ => "#58A6FF"
    };

    public string BadgeBg => Model.Severity switch
    {
        IssueSeverity.Error => "#321617",
        IssueSeverity.Warning => "#2E220D",
        _ => "#142338"
    };

    public IssueRowViewModel(DiagnosticIssue model)
    {
        Model = model;
    }
}

public sealed class InstalledModRowViewModel
{
    public InstalledModRecord Model { get; }
    public string Name => Model.Name;
    public string KindLabel => Model.KindLabel;
    public string TargetPath => Model.TargetPath;
    public string FilesText => Model.InstalledFiles.Count > 0 ? $"{Model.InstalledFiles.Count} file(s)" : "Managed";
    public string InstalledAt => Model.InstalledUtc.LocalDateTime.ToString("yyyy-MM-dd HH:mm");
    public bool ReapplyAfterPatch => Model.ReapplyAfterPatch;

    public InstalledModRowViewModel(InstalledModRecord model)
    {
        Model = model;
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
    public bool IsStarterStack => Entry.IsStarterStack;
    public bool IsExternal => ModCatalogService.ResolveEffectiveDelivery(Entry) == CatalogDeliveryKind.ExternalInstaller;

    public string StateText => Status.State switch
    {
        CatalogInstallState.UpToDate => "Up to Date",
        CatalogInstallState.UpdateAvailable => "Update",
        CatalogInstallState.InstalledUnknownVersion => "Installed",
        _ => "Not Installed"
    };

    public string StateColor => Status.State switch
    {
        CatalogInstallState.UpToDate => "#2EA043",
        CatalogInstallState.UpdateAvailable => "#D29922",
        CatalogInstallState.InstalledUnknownVersion => "#58A6FF",
        _ => "#8B949E"
    };

    public string StateBg => Status.State switch
    {
        CatalogInstallState.UpToDate => "#132A1C",
        CatalogInstallState.UpdateAvailable => "#2E220D",
        CatalogInstallState.InstalledUnknownVersion => "#142338",
        _ => "#1F2630"
    };

    public string ActionLabel => Status.State switch
    {
        CatalogInstallState.UpdateAvailable => "Update",
        CatalogInstallState.UpToDate => IsExternal ? "Download Again" : "Reinstall",
        _ => IsExternal ? "Download Installer" : "Install"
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
        SuspectConfidence.High => "#F85149",
        SuspectConfidence.Medium => "#D29922",
        _ => "#58A6FF"
    };

    public string BadgeBg => Model.Confidence switch
    {
        SuspectConfidence.High => "#321617",
        SuspectConfidence.Medium => "#2E220D",
        _ => "#142338"
    };

    public CrashSuspectRowViewModel(CrashSuspect model)
    {
        Model = model;
    }
}

public sealed class LeftoverFolderRowViewModel
{
    public LeftoverGraphicsFolder Model { get; }
    public string GameName => Model.GameName;
    public string FullPath => Model.FullPath;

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
        try
        {
            var bytes = File.ReadAllBytes(model.ImagePath);
            using var ms = new MemoryStream(bytes);
            Thumbnail = Bitmap.DecodeToWidth(ms, 128);
        }
        catch
        {
            Thumbnail = null;
        }
    }

    public void Dispose()
    {
        Thumbnail?.Dispose();
    }
}
