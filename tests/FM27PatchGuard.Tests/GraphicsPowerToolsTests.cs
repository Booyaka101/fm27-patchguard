using FM27PatchGuard.Core.Models;
using Xunit;
using FM27PatchGuard.Core.Services;

namespace FM27PatchGuard.Tests;

public sealed class GraphicsPowerToolsTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"fm27-pg-gtools-{Guid.NewGuid():N}");

    public GraphicsPowerToolsTests()
    {
        Directory.CreateDirectory(_tempRoot);
    }

    [Fact]
    public void FixDoubleNestedPack_PromotesInnerFolderCleanly()
    {
        var install = CreateInstall();
        var outer = Path.Combine(install.UserDataPath, "graphics", "MyLogos");
        var inner = Path.Combine(outer, "MyLogos");
        Directory.CreateDirectory(inner);
        File.WriteAllText(Path.Combine(inner, "config.xml"), "<record/>");
        File.WriteAllText(Path.Combine(inner, "123.png"), "png");

        var svc = new GraphicsDoctorService();
        var pack = svc.ScanPacks(install).Single();
        Assert.True(pack.IsDoubleNested);

        svc.FixDoubleNestedPack(pack);

        Assert.True(File.Exists(Path.Combine(outer, "config.xml")));
        Assert.True(File.Exists(Path.Combine(outer, "123.png")));
        Assert.False(Directory.Exists(inner));
        Assert.True(svc.ScanPacks(install).Single().IsHealthy);
    }

    [Fact]
    public async Task GenerateConfigXml_And_LookupAssetByUidAsync_WorkEndToEnd()
    {
        var install = CreateInstall();
        var facesDir = Path.Combine(install.UserDataPath, "graphics", "CustomFaces");
        Directory.CreateDirectory(facesDir);
        File.WriteAllText(Path.Combine(facesDir, "29179241.png"), "png-a");
        File.WriteAllText(Path.Combine(facesDir, "notes.png"), "ignored");

        var svc = new GraphicsDoctorService();
        var count = svc.GenerateConfigXml(facesDir, GraphicsMappingKind.PersonPortrait);
        Assert.Equal(1, count);

        var xml = File.ReadAllText(Path.Combine(facesDir, "config.xml"));
        Assert.Contains("graphics/pictures/person/29179241/portrait", xml);
        Assert.DoesNotContain("notes", xml);

        var matches = await svc.LookupAssetByUidAsync(install, "29179241");
        Assert.Single(matches);
        Assert.Equal("CustomFaces", matches[0].PackName);
        Assert.Equal("Faces", matches[0].Category);
    }

    [Fact]
    public void DeleteLeftoverGraphicsFolder_PreservesSavesAndRefusesCurrentInstall()
    {
        var install = CreateInstall();
        var siRoot = Path.GetDirectoryName(install.UserDataPath)!;
        var oldFm = Path.Combine(siRoot, "Football Manager 26");
        var oldGraphics = Path.Combine(oldFm, "graphics");
        var oldSaves = Path.Combine(oldFm, "games");
        Directory.CreateDirectory(oldGraphics);
        Directory.CreateDirectory(oldSaves);
        File.WriteAllText(Path.Combine(oldGraphics, "old.png"), "old");
        File.WriteAllText(Path.Combine(oldSaves, "save.fm"), "keep-me");

        var svc = new GraphicsDoctorService();
        var leftovers = svc.FindLeftoverGraphicsFolders(install);
        Assert.Single(leftovers);

        svc.DeleteLeftoverGraphicsFolder(leftovers[0], install);
        Assert.False(Directory.Exists(oldGraphics));
        Assert.True(File.Exists(Path.Combine(oldSaves, "save.fm")));

        var fakeCurrent = new LeftoverGraphicsFolder
        {
            GameName = "Football Manager 27",
            FullPath = Path.Combine(install.UserDataPath, "graphics")
        };
        Assert.Throws<InvalidOperationException>(() => svc.DeleteLeftoverGraphicsFolder(fakeCurrent, install));
    }

    private GameInstallation CreateInstall()
    {
        var game = Path.Combine(_tempRoot, "game");
        var user = Path.Combine(_tempRoot, "Sports Interactive", "Football Manager 27");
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
