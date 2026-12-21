using Avalonia.Controls;
using Avalonia.Interactivity;
using FM27PatchGuard.App.ViewModels;

namespace FM27PatchGuard.App.Views;

public partial class OverviewView : UserControl
{
    public OverviewView() => InitializeComponent();

    private async void OnCopyReportClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
            await PickerHelper.CopyReportAsync(this, vm);
    }
}
