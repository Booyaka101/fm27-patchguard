using FM27PatchGuard.Core.Models;

namespace FM27PatchGuard.Core.Services;

public sealed class PatchWatcherService : IDisposable
{
    private FileSystemWatcher? _rootWatcher;
    private FileSystemWatcher? _dbWatcher;
    private Timer? _debounceTimer;
    private string? _lastReason;
    private readonly object _gate = new();

    public event Action<string>? PatchActivityDetected;

    public void Start(GameInstallation install)
    {
        Stop();

        if (Directory.Exists(install.ResolvedPath))
        {
            _rootWatcher = new FileSystemWatcher(install.ResolvedPath, "GameAssembly.dll")
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
                EnableRaisingEvents = true
            };
            _rootWatcher.Changed += OnRootChanged;
            _rootWatcher.Created += OnRootChanged;
        }

        if (Directory.Exists(install.DbRootPath))
        {
            _dbWatcher = new FileSystemWatcher(install.DbRootPath)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite,
                EnableRaisingEvents = true
            };
            _dbWatcher.Created += OnDbChanged;
            _dbWatcher.Changed += OnDbChanged;
        }
    }

    public void Stop()
    {
        if (_rootWatcher is not null)
        {
            _rootWatcher.EnableRaisingEvents = false;
            _rootWatcher.Changed -= OnRootChanged;
            _rootWatcher.Created -= OnRootChanged;
            _rootWatcher.Dispose();
            _rootWatcher = null;
        }

        if (_dbWatcher is not null)
        {
            _dbWatcher.EnableRaisingEvents = false;
            _dbWatcher.Created -= OnDbChanged;
            _dbWatcher.Changed -= OnDbChanged;
            _dbWatcher.Dispose();
            _dbWatcher = null;
        }

        lock (_gate)
        {
            _debounceTimer?.Dispose();
            _debounceTimer = null;
        }
    }

    private void OnRootChanged(object sender, FileSystemEventArgs e)
        => ScheduleAlert("GameAssembly.dll was modified by a game update.");

    private void OnDbChanged(object sender, FileSystemEventArgs e)
    {
        var name = Path.GetFileName(e.FullPath);
        if (name.Equals("fake.lnc", StringComparison.OrdinalIgnoreCase)
            || name.Equals("Licensing2.dbc", StringComparison.OrdinalIgnoreCase))
        {
            ScheduleAlert($"Vanilla licensing file ({name}) reappeared in database folders.");
        }
    }

    private void ScheduleAlert(string reason)
    {
        lock (_gate)
        {
            _lastReason = reason;
            _debounceTimer?.Dispose();
            _debounceTimer = new Timer(_ =>
            {
                string? msg;
                lock (_gate)
                {
                    msg = _lastReason;
                    _lastReason = null;
                }
                if (msg is not null)
                    PatchActivityDetected?.Invoke(msg);
            }, null, dueTime: TimeSpan.FromSeconds(2), period: Timeout.InfiniteTimeSpan);
        }
    }

    public void Dispose() => Stop();
}
