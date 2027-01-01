using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace FM27PatchGuard.Core.Services;

public static class FileOperations
{
    private const FileAttributes RecallOnOpen = (FileAttributes)0x00040000;
    private const FileAttributes RecallOnDataAccess = (FileAttributes)0x00400000;
    private const int MaxJunctionHops = 8;

    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    /// <summary>
    /// Follows multi-hop NTFS junctions and symlinks (such as Xbox Game Pass
    /// WindowsApps links) up to 8 hops so downstream services inspect the real directory.
    /// </summary>
    public static string ResolveJunctionChain(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return path;

        var current = Path.GetFullPath(path);
        for (int hop = 0; hop < MaxJunctionHops; hop++)
        {
            FileSystemInfo info = Directory.Exists(current)
                ? new DirectoryInfo(current)
                : new FileInfo(current);

            if (!info.Exists || info.LinkTarget is null)
                break;

            var target = info.ResolveLinkTarget(returnFinalTarget: false);
            if (target is null)
                break;

            var next = Path.GetFullPath(target.FullName);
            if (string.Equals(next, current, StringComparison.OrdinalIgnoreCase))
                break;

            current = next;
        }

        return current.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    public static bool ProbeDirectoryWritable(string dir)
    {
        if (!Directory.Exists(dir))
            return false;

        var probeFile = Path.Combine(dir, $".patchguard-write-probe-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var fs = new FileStream(probeFile, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose))
            {
                fs.WriteByte(0);
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static async Task<string> ComputeSha256Async(string filePath, CancellationToken ct = default)
    {
        await using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1024 * 128, useAsync: true);
        var hash = await SHA256.HashDataAsync(stream, ct).ConfigureAwait(false);
        return Convert.ToHexString(hash);
    }

    public static string ComputeInstallId(string resolvedPath)
    {
        var normalized = resolvedPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).ToLowerInvariant();
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
        return Convert.ToHexString(bytes)[..12].ToLowerInvariant();
    }

    public static async Task WriteJsonAtomicAsync<T>(string path, T value, CancellationToken ct = default)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var tempPath = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var fs = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, useAsync: true))
            {
                await JsonSerializer.SerializeAsync(fs, value, JsonOptions, ct).ConfigureAwait(false);
                await fs.FlushAsync(ct).ConfigureAwait(false);
            }
            File.Move(tempPath, path, overwrite: true);
        }
        catch
        {
            TryDeleteFile(tempPath);
            throw;
        }
    }

    public static async Task<T?> ReadJsonAsync<T>(string path, CancellationToken ct = default)
    {
        if (!File.Exists(path))
            return default;

        await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
        return await JsonSerializer.DeserializeAsync<T>(fs, JsonOptions, ct).ConfigureAwait(false);
    }

    public static bool IsOneDriveCloudPlaceholder(FileSystemInfo info)
    {
        if (!OperatingSystem.IsWindows())
            return false;

        try
        {
            var attrs = info.Attributes;
            return (attrs & FileAttributes.Offline) != 0
                   || (attrs & RecallOnOpen) != 0
                   || (attrs & RecallOnDataAccess) != 0;
        }
        catch
        {
            return false;
        }
    }

    public static void MoveDirectoryOrFile(string sourcePath, string destinationPath)
    {
        var destParent = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrEmpty(destParent))
            Directory.CreateDirectory(destParent);

        if (Directory.Exists(sourcePath))
            Directory.Move(sourcePath, destinationPath);
        else
            File.Move(sourcePath, destinationPath, overwrite: false);
    }

    public static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // Best-effort temp cleanup.
        }
    }

    public static void WriteTextAtomic(string path, string content, Encoding? encoding = null)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var tempPath = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(tempPath, content, encoding ?? new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(tempPath, path, overwrite: true);
        }
        catch
        {
            TryDeleteFile(tempPath);
            throw;
        }
    }

    public static string[] ReadTailLines(string path, int maxLines)
    {
        var lines = new Queue<string>(Math.Max(1, maxLines));
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(fs);
        while (reader.ReadLine() is { } line)
        {
            if (lines.Count == maxLines)
                lines.Dequeue();
            lines.Enqueue(line);
        }
        return lines.ToArray();
    }

    public static string GetDefaultAppDataDir()
    {
        if (OperatingSystem.IsMacOS())
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(home, "Library", "Application Support", "FM27PatchGuard");
        }

        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FM27PatchGuard");
    }

    public static string FormatBytes(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        int unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return unit == 0 ? $"{bytes} {units[unit]}" : $"{value:0.0} {units[unit]}";
    }
}
