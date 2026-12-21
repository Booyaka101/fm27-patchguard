using FM27PatchGuard.Core.Models;
using FM27PatchGuard.Core.Services;
using Xunit;

namespace FM27PatchGuard.Tests;

public sealed class TempDir : IDisposable
{
    public string Path { get; }

    public TempDir()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"fm27-pg-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path);
    }

    public string FullPath(string relativePath)
        => System.IO.Path.Combine(Path, relativePath.Replace('\\', System.IO.Path.DirectorySeparatorChar).Replace('/', System.IO.Path.DirectorySeparatorChar));

    public string CreateFile(string relativePath, string content = "data")
    {
        var full = FullPath(relativePath);
        var parent = System.IO.Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(parent))
            Directory.CreateDirectory(parent);
        File.WriteAllText(full, content);
        return full;
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Path))
                Directory.Delete(Path, recursive: true);
        }
        catch { }
    }
}

public sealed class InstallDiscoveryTests
{
    [Fact]
    public void ParsesSteamLibraryFoldersVdf()
    {
        const string vdf = """
            "libraryfolders"
            {
                "0"
                {
                    "path"  "C:\\Program Files (x86)\\Steam"
                }
                "1"
                {
                    "path"  "D:\\SteamLibrary"
                }
                "2"
                {
                    "path"  "D:\\SteamLibrary"
                }
            }
            """;

        var libs = InstallDiscoveryService.ParseSteamLibraryFoldersVdf(vdf);
        Assert.Equal(2, libs.Count);
        Assert.Contains(@"C:\Program Files (x86)\Steam", libs);
        Assert.Contains(@"D:\SteamLibrary", libs);
    }

    [Fact]
    public void ParsesEpicManifestInstallLocation()
    {
        const string json = """
            {
              "FormatVersion": 0,
              "DisplayName": "Football Manager 27",
              "InstallLocation": "D:\\Epic\\FootballManager27"
            }
            """;

        var loc = InstallDiscoveryService.ParseEpicManifestInstallLocation(json);
        Assert.Equal(@"D:\Epic\FootballManager27", loc);
    }

    [Fact]
    public void ExcludesPreGameEditorPaths()
    {
        Assert.True(InstallDiscoveryService.IsEditorPath(@"C:\Program Files (x86)\Steam\steamapps\common\Football Manager 27 Pre-Game Editor"));
        Assert.True(InstallDiscoveryService.IsEditorPath(@"D:\XboxGames\Football Manager 27 Editor\Content"));
        Assert.False(InstallDiscoveryService.IsEditorPath(@"D:\gamepass\Football Manager 27\Content"));
    }

    [Fact]
    public void InspectPathDetectsParentXboxContentFolderAndDbVersions()
    {
        using var tmp = new TempDir();
        tmp.CreateFile(@"Content\shared\data\database\db\2700\lnc\all\fake.lnc");
        tmp.CreateFile(@"Content\shared\data\database\db\2620\lnc\all\fake.lnc");
        tmp.CreateFile(@"Content\shared\data\database\db\not_a_number\readme.txt");

        var discovery = new InstallDiscoveryService();
        var install = discovery.InspectPath(tmp.Path, Storefront.XboxGamePass);

        Assert.NotNull(install);
        Assert.True(install!.IsWritable);
        Assert.False(install.IsLockedWindowsApps);
        Assert.Equal(["2700", "2620"], install.DatabaseVersions);
        Assert.EndsWith("Content", install.ResolvedPath, StringComparison.OrdinalIgnoreCase);
    }
}
