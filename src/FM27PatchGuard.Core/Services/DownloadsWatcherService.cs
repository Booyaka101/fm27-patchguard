namespace FM27PatchGuard.Core.Services;

public sealed class DownloadsWatcherService : IDisposable
{
    private static readonly string[] ArchiveExtensions = [".zip", ".rar", ".7z"];
    private static readonly string[] Keywords =
    [
        "fm27", "fm2027", "football manager", "sortitoutsi", "fmscout", "fm scout",
        "real name", "realnames", "license fix", "bepinex", "tuner", "footca", "foot-ca",
        "heffem", "tigrotto", "facepack", "cut-out", "cutout", "metallic", "logos",
        "trophies", "simatch", "portraits", "daveincid", "realism", "stadium"
    ];

    private FileSystemWatcher? _watcher;
    private readonly HashSet<string> _seen = new(StringComparer.OrdinalIgnoreCase);

    public event Action<string>? ModDownloadDetected;

    public static string GetDefaultDownloadsDirectory()
        => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

    public static bool IsLikelyFm27ModFile(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
            return false;

        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        if (ext == ".fmf" || fileName.EndsWith(".patchguard.json", StringComparison.OrdinalIgnoreCase))
            return true;

        if (ext == ".bundle")
            return fileName.Contains("portrait", StringComparison.OrdinalIgnoreCase)
                   || fileName.Contains("fm27", StringComparison.OrdinalIgnoreCase);

        if (!ArchiveExtensions.Contains(ext))
            return false;

        return Keywords.Any(k => fileName.Contains(k, StringComparison.OrdinalIgnoreCase));
    }

    public void Start(string? downloadsDirOverride = null)
    {
        Stop();
        var dir = downloadsDirOverride ?? GetDefaultDownloadsDirectory();
        if (!Directory.Exists(dir))
            return;

        _watcher = new FileSystemWatcher(dir)
        {
            IncludeSubdirectories = false,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.LastWrite,
            EnableRaisingEvents = true
        };
        _watcher.Created += OnFileEvent;
        _watcher.Renamed += OnFileEvent;
    }

    public void Stop()
    {
        if (_watcher is null)
            return;

        _watcher.EnableRaisingEvents = false;
        _watcher.Created -= OnFileEvent;
        _watcher.Renamed -= OnFileEvent;
        _watcher.Dispose();
        _watcher = null;
    }

    private void OnFileEvent(object sender, FileSystemEventArgs e)
    {
        var name = Path.GetFileName(e.FullPath);
        if (!IsLikelyFm27ModFile(name))
            return;

        lock (_seen)
        {
            if (!_seen.Add(e.FullPath))
                return;
        }

        _ = Task.Run(async () =>
        {
            // Wait briefly for browser rename/flush to complete before notifying.
            for (int attempt = 0; attempt < 10; attempt++)
            {
                await Task.Delay(500).ConfigureAwait(false);
                if (!File.Exists(e.FullPath))
                    return;

                try
                {
                    using var fs = new FileStream(e.FullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                    if (fs.Length > 0)
                    {
                        ModDownloadDetected?.Invoke(e.FullPath);
                        return;
                    }
                }
                catch { }
            }
        });
    }

    public void Dispose() => Stop();
}
