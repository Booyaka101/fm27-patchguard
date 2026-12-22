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
        AddHandler(DragDrop.DragEnterEvent, OnDragEnter);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DragLeaveEvent, OnDragLeave);
        AddHandler(DragDrop.DropEvent, OnDrop);
        AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel);
    }

    private MainWindowViewModel? ViewModel => DataContext as MainWindowViewModel;

    private void OnDragEnter(object? sender, DragEventArgs e)
    {
        if (ViewModel is not null && e.Data.Contains(DataFormats.Files))
            ViewModel.IsDragOver = true;
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        var hasFiles = e.Data.Contains(DataFormats.Files);
        e.DragEffects = hasFiles ? DragDropEffects.Copy : DragDropEffects.None;
        if (ViewModel is not null)
            ViewModel.IsDragOver = hasFiles;
    }

    private void OnDragLeave(object? sender, DragEventArgs e)
    {
        if (ViewModel is not null)
            ViewModel.IsDragOver = false;
    }

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        if (ViewModel is not null)
            ViewModel.IsDragOver = false;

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

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (ViewModel is null) return;

        if (e.Key == Key.F5 || (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.R))
        {
            e.Handled = true;
            _ = ViewModel.RefreshAllCommand.ExecuteAsync(null);
            return;
        }

        if (e.KeyModifiers == KeyModifiers.Control)
        {
            if (e.Key == Key.O)
            {
                e.Handled = true;
                OnInstallModFileClick(sender, e);
                return;
            }

            var tab = e.Key switch
            {
                Key.D1 => 0,
                Key.D2 => 1,
                Key.D3 => 2,
                Key.D4 => 3,
                Key.D5 => 4,
                Key.D6 => 5,
                Key.D7 => 6,
                Key.D8 => 7,
                _ => -1
            };
            if (tab >= 0)
            {
                e.Handled = true;
                ViewModel.SelectedTabIndex = tab;
            }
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
