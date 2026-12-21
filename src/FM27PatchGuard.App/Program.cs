using System.Runtime.InteropServices;
using Avalonia;

namespace FM27PatchGuard.App;

internal static class Program
{
    private const int AttachParentProcess = -1;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(int dwProcessId);

    [STAThread]
    public static int Main(string[] args)
    {
        if (CliCommandRunner.IsCliInvocation(args))
        {
            if (OperatingSystem.IsWindows())
                AttachConsole(AttachParentProcess);

            return CliCommandRunner.RunAsync(args).GetAwaiter().GetResult();
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        return 0;
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
