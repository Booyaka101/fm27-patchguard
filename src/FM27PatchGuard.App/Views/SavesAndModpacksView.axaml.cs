using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using FM27PatchGuard.App.ViewModels;

namespace FM27PatchGuard.App.Views;

public partial class SavesAndModpacksView : UserControl
{
    public SavesAndModpacksView() => InitializeComponent();

    private async void OnExportModpackClick(object? sender, RoutedEventArgs e)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (DataContext is not MainWindowViewModel vm || topLevel is null)
            return;

        var safeName = string.Join("_", (vm.ModpackName ?? "fm27-modpack").Split(Path.GetInvalidFileNameChars())).Trim();
        if (string.IsNullOrEmpty(safeName)) safeName = "fm27-modpack";

        var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export Shareable Modpack",
            SuggestedFileName = $"{safeName}.patchguard.json",
            DefaultExtension = "json"
        });

        var path = file?.TryGetLocalPath();
        if (!string.IsNullOrEmpty(path))
            await vm.ExportModpackAsync(path);
    }

    private async void OnImportModpackClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm
            && await PickerHelper.PickSingleFileAsync(this, "Import Shareable Modpack", "PatchGuard Modpack", ["*.json"]) is { } path)
            await vm.InspectModpackImportAsync(path);
    }
}
