using FM27PatchGuard.App;
using FM27PatchGuard.App.ViewModels;
using FM27PatchGuard.Core.Models;
using Xunit;

namespace FM27PatchGuard.Tests;

public sealed class QaStressTests
{
    [Fact]
    public void GameInstallationToStringReturnsDisplayLabelNotRawRecord()
    {
        var install = new GameInstallation
        {
            Storefront = Storefront.XboxGamePass,
            DisplayPath = @"D:\gamepass\Football Manager 27\Content",
            ResolvedPath = @"D:\gamepass\Football Manager 27\Content",
            UserDataPath = @"C:\Users\Test\Documents\Sports Interactive\Football Manager 27",
            IsWritable = true,
            IsLockedWindowsApps = false,
            DatabaseVersions = ["2700"],
            HasBepInEx = true,
            DetectedVersionLabel = "Pkg 0.9.2701.0 (DB 2700)"
        };

        var str = install.ToString();
        Assert.Equal("Xbox Game Pass (Content)", str);
        Assert.DoesNotContain("{", str);
        Assert.DoesNotContain("=", str);

        var cfg = new BepInExConfigFile
        {
            FileName = "test.cfg",
            FullPath = @"D:\FM27\BepInEx\config\test.cfg",
            DisplayName = "Test Plugin v1.0",
            Entries = []
        };
        Assert.Equal("Test Plugin v1.0", cfg.ToString());

        var choice = new ModSubChoice
        {
            Id = "default",
            Label = "Standard Preset",
            SubPath = "standard"
        };
        Assert.Equal("Standard Preset", choice.ToString());
    }

    [Fact]
    public void TabAndSubTabCommandsHandleOutOfRangeAndInvalidInputs()
    {
        using var vm = new MainWindowViewModel();

        for (int i = 0; i <= 7; i++)
            vm.SelectTabCommand.Execute(i.ToString());

        vm.SelectTabCommand.Execute("99");
        vm.SelectTabCommand.Execute("not-a-number");
        vm.SelectPluginsSubTabCommand.Execute("abc");
        vm.SelectGraphicsSubTabCommand.Execute("xyz");
        vm.SelectSavesSubTabCommand.Execute("bad");
        vm.SelectDiagnosticsSubTabCommand.Execute("nope");
    }

    [Fact]
    public void SearchAndFilterCommandsSurviveSpecialCharsAndUnicode()
    {
        using var vm = new MainWindowViewModel();
        string[] inputs = ["", "   ", @"[.*+?^${}()|[\]\\]", "ajax's \"tactic\"", "Übung"];

        foreach (var q in inputs)
        {
            vm.CatalogSearchText = q;
            vm.EditorSearchText = q;
            vm.ConfigSearchText = q;
        }

        vm.ClearCatalogSearchCommand.Execute(null);
        Assert.Equal("", vm.CatalogSearchText);
        Assert.False(vm.HasCatalogSearch);

        vm.ToggleUpdatesOnlyCommand.Execute(null);
        Assert.True(vm.ShowUpdatesOnly);
        vm.ToggleUpdatesOnlyCommand.Execute(null);
        Assert.False(vm.ShowUpdatesOnly);
    }

    [Fact]
    public async Task InvalidManualPathAndEmptyProfileDoNotThrow()
    {
        using var vm = new MainWindowViewModel();

        await vm.SetManualInstallPathAsync(Path.Combine(Path.GetTempPath(), $"nonexistent_fm27_{Guid.NewGuid():N}"));
        Assert.Contains("does not contain", vm.StatusMessage, StringComparison.OrdinalIgnoreCase);

        vm.NewProfileName = "   ";
        await vm.CaptureCurrentProfileCommand.ExecuteAsync(null);
        Assert.Empty(vm.Profiles);
    }

    [Fact]
    public void LaunchButtonStateTracksInstallAndRunningFlags()
    {
        using var vm = new MainWindowViewModel();

        Assert.False(vm.CanLaunchFm27);
        Assert.Equal("Launch FM27", vm.LaunchButtonText);

        vm.HasInstall = true;
        Assert.True(vm.CanLaunchFm27);

        vm.IsGameRunning = true;
        Assert.False(vm.CanLaunchFm27);
        Assert.Equal("FM27 Running", vm.LaunchButtonText);

        vm.IsGameRunning = false;
        Assert.True(vm.CanLaunchFm27);
    }

    [Fact]
    public async Task CliHelpCommandExitsZero()
    {
        var code = await CliCommandRunner.RunAsync(["--help"]);
        Assert.Equal(0, code);
    }
}
