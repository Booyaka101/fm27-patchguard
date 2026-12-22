using FM27PatchGuard.App.ViewModels;
using FM27PatchGuard.Core.Models;
using Xunit;

namespace FM27PatchGuard.Tests;

public sealed class UiViewModelTests
{
    [Fact]
    public void CatalogFilterItemFormatsCountAndSelection()
    {
        var item = new CatalogFilterItemViewModel("Plugins", "Plugins");
        Assert.Equal("Plugins", item.DisplayText);
        Assert.False(item.IsSelected);

        item.Count = 12;
        item.IsSelected = true;
        Assert.Equal("Plugins (12)", item.DisplayText);
        Assert.True(item.IsSelected);
    }

    [Fact]
    public void ToastAndWatcherToggleUpdateViewModelState()
    {
        using var vm = new MainWindowViewModel();

        vm.ShowToast("Saved plugin config.");
        Assert.True(vm.HasToast);
        Assert.Equal("Saved plugin config.", vm.ToastMessage);
        Assert.Equal("#22C55E", vm.ToastAccent);
        Assert.Equal("Saved plugin config.", vm.StatusMessage);

        vm.ShowToast("Something broke.", isError: true);
        Assert.Equal("#EF5350", vm.ToastAccent);

        vm.DismissToastCommand.Execute(null);
        Assert.False(vm.HasToast);

        Assert.False(vm.IsWatchersExpanded);
        vm.ToggleWatchersExpandedCommand.Execute(null);
        Assert.True(vm.IsWatchersExpanded);
    }

    [Fact]
    public void SubTabsSwitchProperlyAcrossDenseViews()
    {
        using var vm = new MainWindowViewModel();

        vm.SelectPluginsSubTabCommand.Execute("1");
        Assert.True(vm.IsPluginsConfigSubTab);
        Assert.False(vm.IsPluginsListSubTab);
        vm.SelectPluginsSubTabCommand.Execute("2");
        Assert.True(vm.IsPluginsLogSubTab);

        vm.SelectGraphicsSubTabCommand.Execute("1");
        Assert.True(vm.IsGraphicsEditorSubTab);
        vm.SelectGraphicsSubTabCommand.Execute("3");
        Assert.True(vm.IsGraphicsAuditSubTab);

        vm.SelectSavesSubTabCommand.Execute("1");
        Assert.True(vm.IsModpacksSubTab);

        vm.SelectDiagnosticsSubTabCommand.Execute("1");
        Assert.True(vm.IsSupportBundleSubTab);
    }

    [Fact]
    public void InlineConfirmationLabelsToggleOnRowAndBackup()
    {
        var mod = new InstalledModRowViewModel(new InstalledModRecord
        {
            Id = "test-1",
            Name = "Test Plugin",
            Kind = ModPackageKind.BepInExPlugin,
            SourcePath = @"C:\Downloads\Test.dll",
            TargetPath = @"D:\FM27\BepInEx\plugins\Test.dll"
        });

        Assert.Equal("Uninstall", mod.UninstallButtonText);
        mod.IsConfirming = true;
        Assert.Equal("Confirm?", mod.UninstallButtonText);

        var leftover = new LeftoverFolderRowViewModel(new LeftoverGraphicsFolder
        {
            GameName = "FM26",
            FullPath = @"C:\FM26\graphics"
        });
        Assert.Equal("Remove Old Graphics", leftover.RemoveButtonText);
        leftover.IsConfirming = true;
        Assert.Equal("Confirm Remove?", leftover.RemoveButtonText);

        using var vm = new MainWindowViewModel();
        Assert.Equal("Restore Backup", vm.RestoreBackupButtonText);
        vm.IsConfirmingRestoreBackup = true;
        Assert.Equal("Confirm Restore?", vm.RestoreBackupButtonText);
    }
}
