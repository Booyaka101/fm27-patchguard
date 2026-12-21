using Avalonia.Controls;
using Avalonia.Interactivity;
using FM27PatchGuard.App.ViewModels;

namespace FM27PatchGuard.App.Views;

public partial class GraphicsDataView : UserControl
{
    public GraphicsDataView() => InitializeComponent();

    private async void OnGenerateConfigXmlClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm
            && await PickerHelper.PickSingleFolderAsync(this, "Select Folder Containing Numeric-ID PNGs") is { } path)
            await vm.GenerateConfigXmlForFolderAsync(path);
    }
}
