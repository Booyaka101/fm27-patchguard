using Avalonia.Controls;
using Avalonia.Platform.Storage;
using FM27PatchGuard.App.ViewModels;

namespace FM27PatchGuard.App.Views;

internal static class PickerHelper
{
    public static async Task<string?> PickSingleFolderAsync(Control host, string title)
    {
        var topLevel = TopLevel.GetTopLevel(host);
        if (topLevel is null)
            return null;

        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = title,
            AllowMultiple = false
        });
        return folders.FirstOrDefault()?.TryGetLocalPath();
    }

    public static async Task<string?> PickSingleFileAsync(Control host, string title, string filterName, string[] patterns)
    {
        var topLevel = TopLevel.GetTopLevel(host);
        if (topLevel is null)
            return null;

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(filterName) { Patterns = patterns }]
        });
        return files.FirstOrDefault()?.TryGetLocalPath();
    }

    public static async Task CopyReportAsync(Control host, MainWindowViewModel vm)
    {
        var topLevel = TopLevel.GetTopLevel(host);
        if (topLevel?.Clipboard is null)
            return;

        await topLevel.Clipboard.SetTextAsync(vm.DiagnosticReportText);
        vm.StatusMessage = "Copied sanitized diagnostic report to clipboard.";
    }

    public static Task<string?> PickModArchiveAsync(Control host)
        => PickSingleFileAsync(host, "Select Any FM27 Mod Archive or File", "FM27 Mod Files", ["*.zip", "*.rar", "*.7z", "*.dll", "*.fmf", "*.bundle"]);
}
