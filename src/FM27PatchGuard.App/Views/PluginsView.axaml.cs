using Avalonia.Controls;
using Avalonia.Interactivity;
using FM27PatchGuard.App.ViewModels;

namespace FM27PatchGuard.App.Views;

public partial class PluginsView : UserControl
{
    public PluginsView()
    {
        InitializeComponent();
    }

    private async void OnCopyLogClick(object? sender, RoutedEventArgs e)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (DataContext is not MainWindowViewModel vm || topLevel?.Clipboard is null)
            return;

        await topLevel.Clipboard.SetTextAsync(vm.LogViewerText ?? string.Empty);
        vm.ShowToast($"Copied {vm.SelectedLogTitle} to clipboard.");
    }
}
