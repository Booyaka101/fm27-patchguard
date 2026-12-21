using FM27PatchGuard.Core.Models;

namespace FM27PatchGuard.Core.Services;

public sealed class StateStore
{
    public string StateFilePath { get; }

    public StateStore(string? baseDir = null)
    {
        var dir = baseDir ?? FileOperations.GetDefaultAppDataDir();
        StateFilePath = Path.Combine(dir, "state.json");
    }

    public async Task<PatchGuardState> LoadAsync(CancellationToken ct = default)
    {
        try
        {
            return await FileOperations.ReadJsonAsync<PatchGuardState>(StateFilePath, ct).ConfigureAwait(false)
                   ?? new PatchGuardState();
        }
        catch
        {
            return new PatchGuardState();
        }
    }

    public Task SaveAsync(PatchGuardState state, CancellationToken ct = default)
        => FileOperations.WriteJsonAtomicAsync(StateFilePath, state, ct);

    public async Task<PatchGuardInstallState> GetOrCreateInstallStateAsync(GameInstallation install, CancellationToken ct = default)
    {
        var state = await LoadAsync(ct).ConfigureAwait(false);
        var id = FileOperations.ComputeInstallId(install.ResolvedPath);
        if (state.Installs.TryGetValue(id, out var existing))
            return existing;

        return new PatchGuardInstallState
        {
            InstallId = id,
            ResolvedPath = install.ResolvedPath
        };
    }

    public async Task UpdateInstallStateAsync(PatchGuardInstallState installState, CancellationToken ct = default)
    {
        var state = await LoadAsync(ct).ConfigureAwait(false);
        state.Installs[installState.InstallId] = installState;
        await SaveAsync(state, ct).ConfigureAwait(false);
    }
}
