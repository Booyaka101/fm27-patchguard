using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using FM27PatchGuard.App.ViewModels;
using FM27PatchGuard.App.Views;

namespace FM27PatchGuard.App;

public sealed class App : Application
{
    private TrayIcon? _trayIcon;
    private bool _isExplicitExit;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var vm = new MainWindowViewModel();
            var window = new MainWindow { DataContext = vm };
            desktop.MainWindow = window;

            window.Closing += (_, e) =>
            {
                if (!_isExplicitExit && vm.MinimizeToTrayOnClose)
                {
                    e.Cancel = true;
                    window.Hide();
                }
            };

            desktop.Exit += (_, _) =>
            {
                _trayIcon?.Dispose();
                vm.Dispose();
            };

            SetupTrayIcon(desktop, window, vm);

            var qaDir = QaScreenshotRunner.TryGetOutputDir(desktop.Args);
            if (!string.IsNullOrWhiteSpace(qaDir))
            {
                window.Opened += async (_, _) =>
                    await QaScreenshotRunner.RunAsync(desktop, window, vm, qaDir);
            }
            else
            {
                if (desktop.Args?.Contains("--minimized", StringComparer.OrdinalIgnoreCase) == true)
                    window.Hide();

                _ = vm.InitializeAsync();
            }
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void SetupTrayIcon(IClassicDesktopStyleApplicationLifetime desktop, MainWindow window, MainWindowViewModel vm)
    {
        try
        {
            var openItem = new NativeMenuItem("Open FM27 PatchGuard");
            openItem.Click += (_, _) =>
            {
                window.Show();
                window.WindowState = WindowState.Normal;
                window.Activate();
            };

            var launchItem = new NativeMenuItem("Launch FM27");
            launchItem.Click += (_, _) => vm.LaunchFm27Command.Execute(null);

            var refreshItem = new NativeMenuItem("Refresh Status");
            refreshItem.Click += (_, _) => _ = vm.RefreshAllCommand.ExecuteAsync(null);

            var exitItem = new NativeMenuItem("Exit");
            exitItem.Click += (_, _) =>
            {
                _isExplicitExit = true;
                desktop.Shutdown();
            };

            var menu = new NativeMenu();
            menu.Items.Add(openItem);
            menu.Items.Add(launchItem);
            menu.Items.Add(refreshItem);
            menu.Items.Add(new NativeMenuItemSeparator());
            menu.Items.Add(exitItem);

            using var iconStream = AssetLoader.Open(new Uri("avares://FM27PatchGuard.App/Assets/icon.png"));
            _trayIcon = new TrayIcon
            {
                Icon = new WindowIcon(iconStream),
                ToolTipText = "FM27 PatchGuard",
                Menu = menu,
                IsVisible = true
            };
            _trayIcon.Clicked += (_, _) =>
            {
                window.Show();
                window.WindowState = WindowState.Normal;
                window.Activate();
            };

            var icons = new TrayIcons { _trayIcon };
            TrayIcon.SetIcons(this, icons);
        }
        catch
        {
            // Headless or unsupported desktop tray environments continue normally.
        }
    }
}
