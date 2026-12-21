using FM27PatchGuard.Core.Services;
using Xunit;

namespace FM27PatchGuard.Tests;

public sealed class DiagnosticsExporterTests
{
    [Fact]
    public void SanitizesUserHomePathAndUsername()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var user = Environment.UserName;
        var sample = $@"{profile}\Documents\Sports Interactive\Football Manager 27 and C:\Users\{user}\file.txt";

        var sanitized = DiagnosticsExporter.Sanitize(sample);

        Assert.Contains("<USER_HOME>", sanitized);
        Assert.DoesNotContain(profile, sanitized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain($@"\{user}\", sanitized, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ProcessGuardBlocksMutationsWhenGameIsRunning()
    {
        var guard = new ProcessGuardService(() => [4242]);
        var ex = Assert.Throws<InvalidOperationException>(() => guard.EnsureGameNotRunning());
        Assert.Contains("4242", ex.Message);
    }
}
