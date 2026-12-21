using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using FM27PatchGuard.App.ViewModels;

namespace FM27PatchGuard.App.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
    }

    private MainWindowViewModel? ViewModel => DataContext as MainWindowViewModel;

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = e.Data.Contains(DataFormats.Files) ? DragDropEffects.Copy : DragDropEffects.None;
    }

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        if (ViewModel is null || !e.Data.Contains(DataFormats.Files))
            return;

        var first = e.Data.GetFiles()?.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrEmpty(first))
            await ViewModel.InspectModSourceAsync(first);
    }

    private async void OnBrowseInstallClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is null) return;
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Select Football Manager 27 Installation Folder",
            AllowMultiple = false
        });

        var path = folders.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrEmpty(path))
            await ViewModel.SetManualInstallPathAsync(path);
    }

    private async void OnInstallModFileClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is null) return;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Select Any FM27 Mod Archive or File",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("FM27 Mod Files") { Patterns = ["*.zip", "*.rar", "*.7z", "*.dll", "*.fmf", "*.bundle"] },
                new FilePickerFileType("All Files") { Patterns = ["*.*"] }
            ]
        });

        var path = files.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrEmpty(path))
            await ViewModel.InspectModSourceAsync(path);
    }

    private async void OnInstallModFolderClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is null) return;
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Select Extracted Mod Folder",
            AllowMultiple = false
        });

        var path = folders.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrEmpty(path))
            await ViewModel.InspectModSourceAsync(path);
    }

    private async void OnApplyRealNamesZipClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is null) return;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Select Real Names Fix Archive (.zip)",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("ZIP Archive") { Patterns = ["*.zip"] }
            ]
        });

        var path = files.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrEmpty(path))
            await ViewModel.ApplyRealNamesSourceAsync(path);
    }

    private async void OnCopyReportClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is null || Clipboard is null) return;
        await Clipboard.SetTextAsync(ViewModel.DiagnosticReportText);
        ViewModel.StatusMessage = "Copied sanitized diagnostic report to clipboard.";
    }

    private async void OnSaveReportClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is null) return;
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save Diagnostic Report",
            SuggestedFileName = $"fm27-patchguard-report-{DateTime.Now:yyyyMMdd-HHmm}.md",
            DefaultExtension = "md"
        });

        var path = file?.TryGetLocalPath();
        if (!string.IsNullOrEmpty(path))
        {
            await File.WriteAllTextAsync(path, ViewModel.DiagnosticReportText);
            ViewModel.StatusMessage = $"Saved report to {Path.GetFileName(path)}.";
        }
    }
}
