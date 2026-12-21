using FM27PatchGuard.App;
using Xunit;

namespace FM27PatchGuard.Tests;

public sealed class CliRunnerTests
{
    [Fact]
    public void IsCliInvocation_RecognizesSupportedCommands()
    {
        Assert.True(CliCommandRunner.IsCliInvocation(["status"]));
        Assert.True(CliCommandRunner.IsCliInvocation(["db-diff"]));
        Assert.True(CliCommandRunner.IsCliInvocation(["audit-graphics"]));
        Assert.True(CliCommandRunner.IsCliInvocation(["--verify-live"]));
        Assert.True(CliCommandRunner.IsCliInvocation(["--help"]));
        Assert.False(CliCommandRunner.IsCliInvocation([]));
        Assert.False(CliCommandRunner.IsCliInvocation(["--minimized"]));
    }

    [Fact]
    public async Task HelpCommand_PrintsUsageAndReturnsZero()
    {
        using var sw = new StringWriter();
        var exitCode = await CliCommandRunner.RunAsync(["--help"], sw);
        Assert.Equal(0, exitCode);
        Assert.Contains("FM27 PatchGuard CLI (v1.0.0)", sw.ToString());
        Assert.Contains("db-diff", sw.ToString());
    }
}
