using System.Text;

namespace FM27PatchGuard.Core.Services;

public sealed record XboxWgsSaveContainer
{
    public required string DisplayName { get; init; }
    public required string ContainerDirectory { get; init; }
    public required string ContainerFileName { get; init; }
    public required long SizeBytes { get; init; }
    public required DateTimeOffset LastModifiedUtc { get; init; }
}

public sealed class XboxWgsSaveScanner
{
    private const string PackagePrefix = "SportsInteractive.FootballManager27_";

    public static string? FindDefaultWgsRoot()
    {
        if (!OperatingSystem.IsWindows())
            return null;

        var packagesDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Packages");
        if (!Directory.Exists(packagesDir))
            return null;

        try
        {
            foreach (var pkgDir in Directory.EnumerateDirectories(packagesDir, $"{PackagePrefix}*"))
            {
                var wgs = Path.Combine(pkgDir, "SystemAppData", "wgs");
                if (Directory.Exists(wgs))
                    return wgs;
            }
        }
        catch
        {
            // Ignore inaccessible package folders.
        }

        return null;
    }

    public IReadOnlyList<XboxWgsSaveContainer> ScanSaves(string? wgsRootOverride = null)
    {
        var wgsRoot = wgsRootOverride ?? FindDefaultWgsRoot();
        if (string.IsNullOrWhiteSpace(wgsRoot) || !Directory.Exists(wgsRoot))
            return [];

        var results = new List<XboxWgsSaveContainer>();
        IEnumerable<string> titleDirs;
        try
        {
            titleDirs = Directory.EnumerateDirectories(wgsRoot);
        }
        catch
        {
            return [];
        }

        foreach (var titleDir in titleDirs)
        {
            var folderName = Path.GetFileName(titleDir);
            if (string.Equals(folderName, "t", StringComparison.OrdinalIgnoreCase))
                continue;

            var indexPath = Path.Combine(titleDir, "containers.index");
            if (!File.Exists(indexPath))
                continue;

            results.AddRange(ParseContainersIndex(titleDir, indexPath));
        }

        return results
            .OrderByDescending(s => s.LastModifiedUtc)
            .ThenBy(s => s.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public static IReadOnlyList<(string Name, string FileName)> ParseContainerBlobs(string containerFilePath)
    {
        if (!File.Exists(containerFilePath))
            return [];

        try
        {
            using var fs = new FileStream(containerFilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var br = new BinaryReader(fs, Encoding.Unicode, leaveOpen: false);
            if (fs.Length < 8)
                return [];

            _ = br.ReadInt32(); // version (typically 4)
            int blobCount = br.ReadInt32();
            if (blobCount <= 0 || blobCount > 10000)
                return [];

            const int entrySize = 128 + 16 + 16;
            var blobs = new List<(string Name, string FileName)>(blobCount);
            for (int i = 0; i < blobCount; i++)
            {
                if (fs.Position + entrySize > fs.Length)
                    break;

                var nameBytes = br.ReadBytes(128);
                var name = Encoding.Unicode.GetString(nameBytes).TrimEnd('\0');
                var g1 = new Guid(br.ReadBytes(16));
                _ = br.ReadBytes(16); // g2
                blobs.Add((name, g1.ToString("N").ToUpperInvariant()));
            }

            return blobs;
        }
        catch
        {
            return [];
        }
    }

    public async Task ExportToLocalFmAsync(
        string containerDir,
        string containerFileName,
        string outputFmPath,
        CancellationToken ct = default)
    {
        var containerPath = Path.Combine(containerDir, containerFileName);
        var blobs = ParseContainerBlobs(containerPath);
        var chunks = blobs
            .Select(b => (Ok: int.TryParse(b.Name, out var idx), Index: idx, b.FileName))
            .Where(x => x.Ok)
            .OrderBy(x => x.Index)
            .ToArray();

        if (chunks.Length == 0)
            throw new InvalidDataException($"No numeric save data chunks found in {containerFileName}.");

        var outputDir = Path.GetDirectoryName(outputFmPath);
        if (!string.IsNullOrEmpty(outputDir))
            Directory.CreateDirectory(outputDir);

        var tempPath = $"{outputFmPath}.{Guid.NewGuid():N}.part";
        try
        {
            await using (var dst = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1024 * 256, useAsync: true))
            {
                foreach (var chunk in chunks)
                {
                    ct.ThrowIfCancellationRequested();
                    var chunkPath = Path.Combine(containerDir, chunk.FileName);
                    if (!File.Exists(chunkPath))
                        throw new FileNotFoundException($"Missing Xbox save chunk {chunk.Index}: {chunk.FileName}", chunkPath);

                    await using var src = new FileStream(chunkPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1024 * 256, useAsync: true);
                    await src.CopyToAsync(dst, ct).ConfigureAwait(false);
                }
                await dst.FlushAsync(ct).ConfigureAwait(false);
            }

            File.Move(tempPath, outputFmPath, overwrite: true);
        }
        catch
        {
            FileOperations.TryDeleteFile(tempPath);
            throw;
        }
    }

    private static IEnumerable<XboxWgsSaveContainer> ParseContainersIndex(string titleDir, string indexPath)
    {
        byte[] bytes;
        try
        {
            using var fs = new FileStream(indexPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            bytes = new byte[fs.Length];
            int totalRead = 0;
            while (totalRead < bytes.Length)
            {
                int read = fs.Read(bytes, totalRead, bytes.Length - totalRead);
                if (read == 0) break;
                totalRead += read;
            }
        }
        catch
        {
            yield break;
        }

        if (bytes.Length < 24)
            yield break;

        using var ms = new MemoryStream(bytes);
        using var br = new BinaryReader(ms, Encoding.Unicode);

        int count;
        try
        {
            _ = br.ReadInt32(); // version (typically 14)
            count = br.ReadInt32();
            if (count <= 0 || count > 4096)
                yield break;

            _ = br.ReadInt32(); // unk1
            if (!TryReadUtf16String(br, out _)) yield break; // pkgId
            if (!CanRead(br, 8 + 4)) yield break;
            _ = br.ReadInt64(); // headerFileTime
            _ = br.ReadInt32(); // unk2
            if (!TryReadUtf16String(br, out _)) yield break; // storeId
            if (!CanRead(br, 8)) yield break;
            _ = br.ReadInt64(); // unk3
        }
        catch
        {
            yield break;
        }

        for (int i = 0; i < count; i++)
        {
            string s1;
            string s2;
            byte containerNum;
            Guid guid;
            long fileTime;
            long sizeBytes;

            try
            {
                if (!TryReadUtf16String(br, out s1)) yield break;
                if (!TryReadUtf16String(br, out s2)) yield break;
                if (!TryReadUtf16String(br, out _)) yield break; // tag / s3
                if (!CanRead(br, 1 + 4 + 16 + 8 + 8 + 8)) yield break;

                containerNum = br.ReadByte();
                _ = br.ReadInt32(); // flags
                guid = new Guid(br.ReadBytes(16));
                fileTime = br.ReadInt64();
                _ = br.ReadInt64(); // unk5
                sizeBytes = br.ReadInt64();
            }
            catch
            {
                yield break;
            }

            if (string.IsNullOrWhiteSpace(s2)
                || string.Equals(s1, "profiles", StringComparison.OrdinalIgnoreCase)
                || string.Equals(s2, "profiles", StringComparison.OrdinalIgnoreCase))
                continue;

            var subDir = Path.Combine(titleDir, guid.ToString("N").ToUpperInvariant());
            if (!Directory.Exists(subDir))
                continue;

            var preferred = Path.Combine(subDir, $"container.{containerNum}");
            string? containerFilePath = File.Exists(preferred)
                ? preferred
                : Directory.EnumerateFiles(subDir, "container.*").FirstOrDefault();

            if (containerFilePath is null)
                continue;

            var blobs = ParseContainerBlobs(containerFilePath);
            if (!blobs.Any(b => b.Name == "0"))
                continue;

            var containerInfo = new FileInfo(containerFilePath);
            var containerTime = new DateTimeOffset(containerInfo.LastWriteTimeUtc, TimeSpan.Zero);
            var indexTime = TryFromFileTimeUtc(fileTime);
            var modified = indexTime.HasValue && indexTime.Value > containerTime ? indexTime.Value : containerTime;

            long resolvedSize = sizeBytes > 0 ? sizeBytes : SumBlobSizes(subDir, blobs);
            yield return new XboxWgsSaveContainer
            {
                DisplayName = s2.Trim(),
                ContainerDirectory = subDir,
                ContainerFileName = containerInfo.Name,
                SizeBytes = resolvedSize,
                LastModifiedUtc = modified
            };
        }
    }

    private static bool CanRead(BinaryReader br, int byteCount)
        => br.BaseStream.Position + byteCount <= br.BaseStream.Length;

    private static bool TryReadUtf16String(BinaryReader br, out string value)
    {
        value = "";
        if (!CanRead(br, 4))
            return false;

        int charCount = br.ReadInt32();
        if (charCount < 0 || charCount > 4096)
            return false;

        int byteCount = charCount * 2;
        if (!CanRead(br, byteCount))
            return false;

        value = charCount == 0 ? "" : Encoding.Unicode.GetString(br.ReadBytes(byteCount));
        return true;
    }

    private static DateTimeOffset? TryFromFileTimeUtc(long fileTime)
    {
        if (fileTime <= 0)
            return null;

        try
        {
            return DateTimeOffset.FromFileTime(fileTime).ToUniversalTime();
        }
        catch
        {
            return null;
        }
    }

    private static long SumBlobSizes(string containerDir, IReadOnlyList<(string Name, string FileName)> blobs)
    {
        long total = 0;
        foreach (var blob in blobs)
        {
            var path = Path.Combine(containerDir, blob.FileName);
            if (File.Exists(path))
            {
                try { total += new FileInfo(path).Length; } catch { }
            }
        }
        return total;
    }
}
