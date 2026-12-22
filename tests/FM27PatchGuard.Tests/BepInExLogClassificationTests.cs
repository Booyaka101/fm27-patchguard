using FM27PatchGuard.Core.Models;
using FM27PatchGuard.Core.Services;
using Xunit;

namespace FM27PatchGuard.Tests;

public sealed class BepInExLogClassificationTests
{
    [Fact]
    public void ClassifiesBenignSelfIsolatedAndFatalLogLinesProperly()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"fm27_bep_log_test_{Guid.NewGuid():N}");
        var bepDir = Path.Combine(tempRoot, "BepInEx");
        var pluginsDir = Path.Combine(bepDir, "plugins");
        Directory.CreateDirectory(Path.Combine(bepDir, "core"));
        Directory.CreateDirectory(Path.Combine(pluginsDir, "EGO"));
        Directory.CreateDirectory(Path.Combine(pluginsDir, "BrokenMod"));

        try
        {
            File.WriteAllBytes(Path.Combine(bepDir, "core", "BepInEx.Unity.IL2CPP.dll"), [1, 2, 3]);
            File.WriteAllBytes(Path.Combine(tempRoot, "winhttp.dll"), [1, 2, 3]);
            File.WriteAllBytes(Path.Combine(tempRoot, "version.dll"), [1, 2, 3]);
            File.WriteAllText(Path.Combine(tempRoot, "doorstop_config.ini"), "[General]");
            File.WriteAllBytes(Path.Combine(pluginsDir, "HeffemSkin.dll"), [1, 2, 3]);

            var logPath = Path.Combine(bepDir, "LogOutput.log");
            File.WriteAllLines(logPath,
            [
                "[Info   :   BepInEx] Loading [Extended Graphics Options (EGO) 0.9.7]",
                "[Warning:Extended Graphics Options (EGO)] EGO updater migration: NoUpdater",
                "[Info   :   BepInEx] Loading [Heffem Skin 2.0.21]",
                "[Warning:Heffem Skin] Perf : image de 901 ms (plugin 2 ms dans l'image ; page  -> )",
                "[Error  :Heffem Skin] joueur.entrainement.fleche coupée après 3 erreurs",
                "[Info   :   BepInEx] Loading [BrokenMod 1.0.0]",
                "[Error  :BrokenMod] HarmonyException: Failed to patch method"
            ]);

            var install = new GameInstallation
            {
                Storefront = Storefront.Manual,
                DisplayPath = tempRoot,
                ResolvedPath = tempRoot,
                UserDataPath = tempRoot,
                IsWritable = true,
                IsLockedWindowsApps = false,
                DatabaseVersions = ["2700"],
                HasBepInEx = true,
                DetectedVersionLabel = "Test"
            };

            var svc = new BepInExService(new ProcessGuardService());
            var status = svc.Inspect(install);

            var ego = status.Plugins.Single(p => p.Name == "EGO");
            Assert.Equal(LogHealth.Healthy, ego.LogHealth);
            Assert.True(ego.HasLogOutputMatch);

            var heffem = status.Plugins.Single(p => p.Name == "HeffemSkin.dll");
            Assert.Equal(LogHealth.Warning, heffem.LogHealth);
            Assert.Contains("optional UI widget", heffem.LogSummary, StringComparison.OrdinalIgnoreCase);
            Assert.True(heffem.HasLogOutputMatch);

            var heffemIssue = Assert.Single(status.Issues, i => i.TargetPluginName == "HeffemSkin.dll");
            Assert.Equal(IssueSeverity.Warning, heffemIssue.Severity);
            Assert.Equal("PLUGIN_LOG_WARNING", heffemIssue.Code);
            Assert.Equal("PLUGIN_LOG_WARNING:HeffemSkin.dll", heffemIssue.IssueKey);

            var broken = status.Plugins.Single(p => p.Name == "BrokenMod");
            Assert.Equal(LogHealth.Error, broken.LogHealth);
            var brokenIssue = Assert.Single(status.Issues, i => i.TargetPluginName == "BrokenMod");
            Assert.Equal(IssueSeverity.Error, brokenIssue.Severity);
            Assert.Equal("PLUGIN_LOG_ERROR", brokenIssue.Code);

            var filteredLines = svc.ReadPluginLinesFromLogOutput(logPath, "HeffemSkin.dll");
            Assert.Contains("joueur.entrainement.fleche", filteredLines);

            // Quick fix: remove conflicting version.dll
            Assert.Contains(status.Issues, i => i.Code == "BEPINEX_DUPLICATE_HOOK");
            svc.RemoveConflictingVersionDll(install);
            Assert.False(File.Exists(Path.Combine(tempRoot, "version.dll")));
            Assert.True(File.Exists(Path.Combine(tempRoot, "winhttp.dll")));
        }
        finally
        {
            try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true); } catch { }
        }
    }
}
