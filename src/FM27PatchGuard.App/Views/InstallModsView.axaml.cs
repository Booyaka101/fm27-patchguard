using Avalonia.Controls;
using Avalonia.Interactivity;
using FM27PatchGuard.App.ViewModels;

namespace FM27PatchGuard.App.Views;

public partial class InstallModsView : UserControl
{
    public InstallModsView() => InitializeComponent();

    private async void OnInstallModFileClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm && await PickerHelper.PickModArchiveAsync(this) is { } path)
            await vm.InspectModSourceAsync(path);
    }

    private async void OnInstallModFolderClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm && await PickerHelper.PickSingleFolderAsync(this, "Select Extracted Mod Folder") is { } path)
            await vm.InspectModSourceAsync(path);
    }
}
