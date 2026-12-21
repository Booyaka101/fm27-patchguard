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
        {
            if (first.EndsWith(".patchguard.json", StringComparison.OrdinalIgnoreCase))
                await ViewModel.InspectModpackImportAsync(first);
            else
                await ViewModel.InspectModSourceAsync(first);
        }
    }

    private async void OnBrowseInstallClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is not null
            && await PickerHelper.PickSingleFolderAsync(this, "Select Football Manager 27 Installation Folder") is { } path)
            await ViewModel.SetManualInstallPathAsync(path);
    }

    private async void OnInstallModFileClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is not null && await PickerHelper.PickModArchiveAsync(this) is { } path)
            await ViewModel.InspectModSourceAsync(path);
    }
}
