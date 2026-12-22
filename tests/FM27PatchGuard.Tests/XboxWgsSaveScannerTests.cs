using System.Text;
using FM27PatchGuard.Core.Models;
using FM27PatchGuard.Core.Services;
using Xunit;

namespace FM27PatchGuard.Tests;

public sealed class XboxWgsSaveScannerTests
{
    [Fact]
    public async Task ScansSyntheticWgsContainerSkipsProfilesAndExportsFmByteForByte()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"fm27_wgs_test_{Guid.NewGuid():N}");
        var wgsRoot = Path.Combine(tempRoot, "wgs");
        var titleDir = Path.Combine(wgsRoot, "000901FC_TITLE");
        var userData = Path.Combine(tempRoot, "userdata");
        Directory.CreateDirectory(titleDir);
        Directory.CreateDirectory(Path.Combine(userData, "games"));

        try
        {
            var saveGuid = Guid.NewGuid();
            var profilesGuid = Guid.NewGuid();
            var saveDir = Path.Combine(titleDir, saveGuid.ToString("N").ToUpperInvariant());
            var profilesDir = Path.Combine(titleDir, profilesGuid.ToString("N").ToUpperInvariant());
            Directory.CreateDirectory(saveDir);
            Directory.CreateDirectory(profilesDir);

            byte[] chunk0 = Encoding.UTF8.GetBytes("FM27_CHUNK_ZERO_");
            byte[] chunk1 = Encoding.UTF8.GetBytes("FM27_CHUNK_ONE!");
            byte[] metaBytes = Encoding.UTF8.GetBytes("meta");
            var g0 = Guid.NewGuid();
            var g1 = Guid.NewGuid();
            var gMeta = Guid.NewGuid();

            await File.WriteAllBytesAsync(Path.Combine(saveDir, g0.ToString("N").ToUpperInvariant()), chunk0);
            await File.WriteAllBytesAsync(Path.Combine(saveDir, g1.ToString("N").ToUpperInvariant()), chunk1);
            await File.WriteAllBytesAsync(Path.Combine(saveDir, gMeta.ToString("N").ToUpperInvariant()), metaBytes);

            WriteContainerFile(Path.Combine(saveDir, "container.104"),
            [
                ("1", g1),
                ("0", g0),
                ("metadata", gMeta)
            ]);

            var gProf = Guid.NewGuid();
            await File.WriteAllBytesAsync(Path.Combine(profilesDir, gProf.ToString("N").ToUpperInvariant()), Encoding.UTF8.GetBytes("<profiles/>"));
            WriteContainerFile(Path.Combine(profilesDir, "container.7"), [("profiles.xml", gProf)]);

            var nowFileTime = DateTimeOffset.UtcNow.ToFileTime();
            long totalSaveBytes = chunk0.Length + chunk1.Length + metaBytes.Length;
            WriteContainersIndex(Path.Combine(titleDir, "containers.index"),
            [
                ("4937602183258269641", "Christo Bosch - Ajax", "\"0xABC\"", 104, saveGuid, nowFileTime, totalSaveBytes),
                ("profiles", "profiles", "\"0xDEF\"", 7, profilesGuid, nowFileTime, 11)
            ]);

            var scanner = new XboxWgsSaveScanner();
            var found = scanner.ScanSaves(wgsRoot);
            var save = Assert.Single(found);
            Assert.Equal("Christo Bosch - Ajax", save.DisplayName);
            Assert.Equal("container.104", save.ContainerFileName);
            Assert.Equal(totalSaveBytes, save.SizeBytes);

            var outFm = Path.Combine(userData, "games", "Ajax.fm");
            await scanner.ExportToLocalFmAsync(save.ContainerDirectory, save.ContainerFileName, outFm);
            var exported = await File.ReadAllBytesAsync(outFm);
            Assert.Equal(chunk0.Concat(chunk1).ToArray(), exported);

            // Round-trip snapshot + restore via SaveGuardService
            var install = new GameInstallation
            {
                Storefront = Storefront.XboxGamePass,
                DisplayPath = Path.Combine(tempRoot, "game"),
                ResolvedPath = Path.Combine(tempRoot, "game"),
                UserDataPath = userData,
                IsWritable = true,
                IsLockedWindowsApps = false,
                DatabaseVersions = ["2700"],
                HasBepInEx = false,
                DetectedVersionLabel = "Pkg Test"
            };
            var state = new PatchGuardInstallState
            {
                InstallId = "test-id",
                ResolvedPath = install.ResolvedPath
            };
            var guard = new SaveGuardService(new ProcessGuardService(), new StateStore(Path.Combine(tempRoot, "state.json")));
            var snapsRoot = Path.Combine(tempRoot, "snapshots");

            var combined = guard.ScanSaves(install, state, snapsRoot, wgsRoot);
            Assert.Contains(combined, s => s.FileName == "Christo Bosch - Ajax" && s.StorageKind == SaveStorageKind.XboxCloudContainer);
            Assert.Contains(combined, s => s.FileName == "Ajax.fm" && s.StorageKind == SaveStorageKind.LocalFile);

            var xboxEntry = combined.Single(s => s.StorageKind == SaveStorageKind.XboxCloudContainer);
            var snap = await guard.CreateSnapshotAsync(install, xboxEntry, "before final", snapsRoot);
            Assert.Equal(SaveStorageKind.XboxCloudContainer, snap.StorageKind);
            Assert.True(File.Exists(snap.SnapshotFullPath));

            // Mutate chunk 0 and restore from snapshot
            var chunk0Path = Path.Combine(saveDir, g0.ToString("N").ToUpperInvariant());
            await File.WriteAllBytesAsync(chunk0Path, Encoding.UTF8.GetBytes("CORRUPTED"));
            await guard.RestoreSnapshotAsync(install, snap, snapsRoot);
            Assert.Equal(chunk0, await File.ReadAllBytesAsync(chunk0Path));
        }
        finally
        {
            try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true); } catch { }
        }
    }

    private static void WriteContainerFile(string path, (string Name, Guid Id)[] blobs)
    {
        using var fs = File.Create(path);
        using var bw = new BinaryWriter(fs);
        bw.Write(4); // version
        bw.Write(blobs.Length);
        foreach (var (name, id) in blobs)
        {
            var buf = new byte[128];
            Encoding.Unicode.GetBytes(name, 0, name.Length, buf, 0);
            bw.Write(buf);
            bw.Write(id.ToByteArray());
            bw.Write(id.ToByteArray());
        }
    }

    private static void WriteContainersIndex(
        string path,
        (string Key, string DisplayName, string Tag, byte ContainerNum, Guid FolderGuid, long FileTime, long Size)[] entries)
    {
        using var fs = File.Create(path);
        using var bw = new BinaryWriter(fs);
        bw.Write(14); // version
        bw.Write(entries.Length);
        bw.Write(0); // unk1
        WriteUtf16(bw, "SportsInteractive.FootballManager27_test!App");
        bw.Write(0L); // headerFileTime
        bw.Write(0); // unk2
        WriteUtf16(bw, "64b61c93-8002-4225-b830-b6322ac6d9cb");
        bw.Write(0L); // unk3

        foreach (var e in entries)
        {
            WriteUtf16(bw, e.Key);
            WriteUtf16(bw, e.DisplayName);
            WriteUtf16(bw, e.Tag);
            bw.Write(e.ContainerNum);
            bw.Write(0); // flags
            bw.Write(e.FolderGuid.ToByteArray());
            bw.Write(e.FileTime);
            bw.Write(0L); // unk5
            bw.Write(e.Size);
        }
    }

    private static void WriteUtf16(BinaryWriter bw, string text)
    {
        bw.Write(text.Length);
        bw.Write(Encoding.Unicode.GetBytes(text));
    }
}
