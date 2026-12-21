using System.Diagnostics;

namespace FM27PatchGuard.Core.Services;

public sealed class ProcessGuardService
{
    private readonly Func<int[]> _runningPidsProvider;

    public ProcessGuardService(Func<int[]>? runningPidsProvider = null)
    {
        _runningPidsProvider = runningPidsProvider ?? QueryRealFmProcesses;
    }

    public bool IsGameRunning(out int[] pids)
    {
        try
        {
            pids = _runningPidsProvider();
            return pids.Length > 0;
        }
        catch
        {
            pids = [];
            return false;
        }
    }

    public void EnsureGameNotRunning()
    {
        if (IsGameRunning(out var pids))
            throw new InvalidOperationException($"Football Manager 27 is currently running (PID {string.Join(", ", pids)}). Close the game before modifying files.");
    }

    private static int[] QueryRealFmProcesses()
    {
        var procs = Process.GetProcessesByName("fm");
        var ids = procs.Select(p => p.Id).ToArray();
        foreach (var p in procs)
            p.Dispose();
        return ids;
    }
}
