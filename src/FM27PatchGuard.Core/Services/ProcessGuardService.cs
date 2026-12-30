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
        var ids = new HashSet<int>();
        foreach (var name in new[] { "fm", "fm.exe" })
        {
            Process[] procs;
            try
            {
                procs = Process.GetProcessesByName(name);
            }
            catch
            {
                continue;
            }

            foreach (var p in procs)
            {
                try
                {
                    ids.Add(p.Id);
                }
                catch { }
                finally
                {
                    p.Dispose();
                }
            }
        }
        return ids.ToArray();
    }
}
