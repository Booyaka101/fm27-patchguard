using FM27PatchGuard.Core.Models;
using FM27PatchGuard.Core.Services;
using Xunit;

namespace FM27PatchGuard.Tests;

public sealed class DatabaseDiffAndSkinTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"fm27-pg-v1-{Guid.NewGuid():N}");

    public DatabaseDiffAndSkinTests()
    {
        Directory.CreateDirectory(_tempRoot);
    }

    [Fact]
    public void DatabaseDiff_DetectsUnknownLicensingFileAndTogglesDisabled()
    {
        var game = Path.Combine(_tempRoot, "game");
        var db2700 = Path.Combine(game, "shared", "data", "database", "db", "2700", "lnc", "all");
        var db2710 = Path.Combine(game, "shared", "data", "database", "db", "2710", "lnc", "all");
        Directory.CreateDirectory(db2700);
        Directory.CreateDirectory(db2710);
        File.WriteAllText(Path.Combine(db2700, "thai.lnc"), "old");
        File.WriteAllText(Path.Combine(db2710, "thai.lnc"), "new");
        var newUnknown = Path.Combine(db2710, "mystery_club_lock_2710.lnc");
        File.WriteAllText(newUnknown, "lock");

        var install = new GameInstallation
        {
            Storefront = Storefront.Steam,
            DisplayPath = game,
            ResolvedPath = game,
            UserDataPath = Path.Combine(_tempRoot, "user"),
            IsWritable = true,
            IsLockedWindowsApps = false,
            DatabaseVersions = ["2710", "2700"],
            HasBepInEx = false
        };

        var guard = new ProcessGuardService(() => []);
        var diffSvc = new DatabaseDiffService(guard);
        var report = diffSvc.CompareLatestVersions(install);

        Assert.Single(report.UnknownCandidates);
        Assert.Contains("mystery_club_lock_2710.lnc", report.UnknownCandidates[0].RelativePath);

        var disabled = diffSvc.ToggleDbFileDisabled(install, newUnknown);
        Assert.EndsWith(".disabled", disabled);
        Assert.True(File.Exists(disabled));
        Assert.False(File.Exists(newUnknown));

        var restored = diffSvc.ToggleDbFileDisabled(install, disabled);
        Assert.Equal(newUnknown, restored);
        Assert.True(File.Exists(newUnknown));
    }

    [Fact]
    public void ToggleDbFileDisabled_RejectsSiblingPrefixDirectory()
    {
        var game = Path.Combine(_tempRoot, "game");
        var dbRoot = Path.Combine(game, "shared", "data", "database", "db");
        var siblingDir = Path.Combine(game, "shared", "data", "database", "db_backup");
        Directory.CreateDirectory(dbRoot);
        Directory.CreateDirectory(siblingDir);

        var siblingFile = Path.Combine(siblingDir, "test.lnc");
        File.WriteAllText(siblingFile, "untouchable");

        var install = new GameInstallation
        {
            Storefront = Storefront.Steam,
            DisplayPath = game,
            ResolvedPath = game,
            UserDataPath = Path.Combine(_tempRoot, "user"),
            IsWritable = true,
            IsLockedWindowsApps = false,
            DatabaseVersions = ["2700"],
            HasBepInEx = false
        };

        var diffSvc = new DatabaseDiffService(new ProcessGuardService(() => []));
        Assert.Throws<InvalidOperationException>(() => diffSvc.ToggleDbFileDisabled(install, siblingFile));
        Assert.Throws<InvalidOperationException>(() => diffSvc.ToggleDbFileDisabled(install, dbRoot));
        Assert.True(File.Exists(siblingFile));
    }

    [Fact]
    public void SkinInspector_And_SingleAssetOverride_WorkCleanly()
    {
        var game = Path.Combine(_tempRoot, "game");
        var user = Path.Combine(_tempRoot, "Sports Interactive", "Football Manager 27");
        var skinDir = Path.Combine(user, "skins_disabled", "heffem");
        var cacheDir = Path.Combine(_tempRoot, "Football Manager 27", "Caches");
        Directory.CreateDirectory(game);
        Directory.CreateDirectory(skinDir);
        Directory.CreateDirectory(cacheDir);
        File.WriteAllText(Path.Combine(skinDir, "skin.json"), """{"name":"Heffem Skin","author":"Krysler","version":"2.0.21"}""");
        File.WriteAllText(Path.Combine(cacheDir, "ui.cache"), "cache");

        var install = new GameInstallation
        {
            Storefront = Storefront.Steam,
            DisplayPath = game,
            ResolvedPath = game,
            UserDataPath = user,
            IsWritable = true,
            IsLockedWindowsApps = false,
            DatabaseVersions = ["2700"],
            HasBepInEx = true
        };

        var bepStatus = new BepInExStatus
        {
            Kind = BepInExKind.BepInEx6Il2Cpp,
            HasWinhttpDll = true,
            HasVersionDll = false,
            HasDoorstopConfig = true,
            LogOutputPath = "",
            HasLogOutput = false,
            Plugins = [new PluginInfo { Name = "HeffemSkin.dll", FullPath = "p", IsEnabled = true, IsSingleDll = true }],
            Issues = []
        };

        var guard = new ProcessGuardService(() => []);
        var profiles = new ProfileService(guard, new BepInExService(guard), new EditorDataService(guard), new StateStore(Path.Combine(_tempRoot, "state")));
        var skinSvc = new SkinInspectorService(guard, profiles, new CacheService(guard));

        var skins = skinSvc.InspectAll(install, bepStatus);
        Assert.Single(skins);
        Assert.Equal("Heffem Skin", skins[0].DisplayName);
        Assert.True(skins[0].HasCompanionPlugin);
        Assert.False(skins[0].IsEnabled);

        var (deleted, _) = skinSvc.ActivateSkinAndClearCache(install, skins[0], cachePathOverride: cacheDir);
        Assert.Equal(1, deleted);
        Assert.True(Directory.Exists(Path.Combine(user, "skins", "heffem")));

        // Test single-asset override merging multiple UIDs into _00_PatchGuard_Overrides
        var img1 = Path.Combine(_tempRoot, "p1.png");
        var img2 = Path.Combine(_tempRoot, "p2.png");
        File.WriteAllText(img1, "img1");
        File.WriteAllText(img2, "img2");

        var graphics = new GraphicsDoctorService();
        graphics.InstallSingleAssetOverride(install, img1, "1001", GraphicsMappingKind.PersonPortrait);
        graphics.InstallSingleAssetOverride(install, img2, "2002", GraphicsMappingKind.ClubLogoNormal);

        var cfg = File.ReadAllText(Path.Combine(user, "graphics", "_00_PatchGuard_Overrides", "config.xml"));
        Assert.Contains("graphics/pictures/person/1001/portrait", cfg);
        Assert.Contains("graphics/pictures/club/2002/logo", cfg);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, recursive: true);
    }
}
