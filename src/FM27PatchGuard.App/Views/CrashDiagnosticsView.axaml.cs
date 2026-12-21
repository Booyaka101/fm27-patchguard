using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using FM27PatchGuard.App.ViewModels;

namespace FM27PatchGuard.App.Views;

public partial class CrashDiagnosticsView : UserControl
{
    public CrashDiagnosticsView() => InitializeComponent();

    private async void OnCopyReportClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
            await PickerHelper.CopyReportAsync(this, vm);
    }

    private async void OnSaveReportClick(object? sender, RoutedEventArgs e)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (DataContext is not MainWindowViewModel vm || topLevel is null)
            return;

        var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save Diagnostic Report",
            SuggestedFileName = $"fm27-patchguard-report-{DateTime.Now:yyyyMMdd-HHmm}.md",
            DefaultExtension = "md"
        });

        var path = file?.TryGetLocalPath();
        if (!string.IsNullOrEmpty(path))
        {
            await File.WriteAllTextAsync(path, vm.DiagnosticReportText);
            vm.StatusMessage = $"Saved report to {Path.GetFileName(path)}.";
        }
    }
}
