using FM27PatchGuard.Core.Models;
using FM27PatchGuard.Core.Services;
using Xunit;

namespace FM27PatchGuard.Tests;

public sealed class GraphicsAuditTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"fm27-pg-audit-{Guid.NewGuid():N}");

    public GraphicsAuditTests()
    {
        Directory.CreateDirectory(_tempRoot);
    }

    [Fact]
    public async Task AuditAndPrune_FindsCollisionsAndRemovesBrokenEntries()
    {
        var install = CreateInstall();
        var packA = Path.Combine(install.UserDataPath, "graphics", "A_Faces");
        var packB = Path.Combine(install.UserDataPath, "graphics", "B_Faces");
        Directory.CreateDirectory(packA);
        Directory.CreateDirectory(packB);

        File.WriteAllText(Path.Combine(packA, "100.png"), "png-a");
        File.WriteAllText(Path.Combine(packB, "100.png"), "png-b");

        var cfgA = Path.Combine(packA, "config.xml");
        File.WriteAllText(cfgA, """
            <record>
              <list id="maps">
                <record from="100" to="graphics/pictures/person/100/portrait"/>
                <record from="999" to="graphics/pictures/person/999/portrait"/>
              </list>
            </record>
            """);

        File.WriteAllText(Path.Combine(packB, "config.xml"), """
            <record>
              <list id="maps">
                <record from="100" to="graphics/pictures/person/100/portrait"/>
              </list>
            </record>
            """);

        var auditor = new GraphicsAuditService();
        var report = await auditor.AuditAsync(install);

        Assert.Equal(2, report.ScannedConfigCount);
        Assert.Equal(3, report.TotalMappingsChecked);
        Assert.Single(report.Collisions);
        Assert.Equal("A_Faces", report.Collisions[0].Entries.Single(e => e.IsWinner).PackName);
        Assert.Equal("B_Faces", report.Collisions[0].Entries.Single(e => !e.IsWinner).PackName);
        Assert.Single(report.MissingEntries);
        Assert.Equal("999", report.MissingEntries[0].FromAttr);

        var pruned = auditor.PruneBrokenMappings(cfgA);
        Assert.Equal(1, pruned);
        Assert.True(File.Exists(cfgA + ".bak"));
        var afterText = File.ReadAllText(cfgA);
        Assert.Contains("from=\"100\"", afterText);
        Assert.DoesNotContain("from=\"999\"", afterText);
    }

    private GameInstallation CreateInstall()
    {
        var game = Path.Combine(_tempRoot, "game");
        var user = Path.Combine(_tempRoot, "user");
        Directory.CreateDirectory(game);
        Directory.CreateDirectory(Path.Combine(user, "graphics"));
        return new GameInstallation
        {
            Storefront = Storefront.Steam,
            DisplayPath = game,
            ResolvedPath = game,
            UserDataPath = user,
            IsWritable = true,
            IsLockedWindowsApps = false,
            DatabaseVersions = ["2700"],
            HasBepInEx = false
        };
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, recursive: true);
    }
}
