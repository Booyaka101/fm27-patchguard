using FM27PatchGuard.Core.Models;

namespace FM27PatchGuard.Core.Services;

public sealed class BisectService
{
    private readonly ProcessGuardService _processGuard;
    private readonly BepInExService _bepInExService;
    private readonly EditorDataService _editorService;
    private readonly StateStore _stateStore;

    public BisectService(
        ProcessGuardService processGuard,
        BepInExService bepInExService,
        EditorDataService editorService,
        StateStore stateStore)
    {
        _processGuard = processGuard;
        _bepInExService = bepInExService;
        _editorService = editorService;
        _stateStore = stateStore;
    }

    public async Task<BisectStepResult> StartAsync(GameInstallation install, BisectScope scope, CancellationToken ct = default)
    {
        _processGuard.EnsureGameNotRunning();

        var enabled = GetEnabledNames(install, scope);
        if (enabled.Count < 2)
            throw new InvalidOperationException($"Need at least 2 enabled {scope} items to bisect.");

        var halfCount = (enabled.Count + 1) / 2;
        var batch = enabled.Take(halfCount).ToList();

        ApplyEnabledSet(install, scope, batch);

        var session = new BisectSession
        {
            Scope = scope,
            OriginalEnabledItems = enabled,
            SuspectPool = enabled.ToList(),
            CurrentTestBatch = batch,
            StepNumber = 1,
            StartedUtc = DateTimeOffset.UtcNow
        };

        var state = await _stateStore.GetOrCreateInstallStateAsync(install, ct).ConfigureAwait(false);
        await _stateStore.UpdateInstallStateAsync(state with { ActiveBisect = session }, ct).ConfigureAwait(false);

        return new BisectStepResult
        {
            IsComplete = false,
            Session = session,
            Summary = $"Step 1: enabled {batch.Count} of {enabled.Count} {scope}. Launch FM27 and report if it crashes."
        };
    }

    public async Task<BisectStepResult> RecordOutcomeAsync(GameInstallation install, bool crashed, CancellationToken ct = default)
    {
        _processGuard.EnsureGameNotRunning();

        var state = await _stateStore.GetOrCreateInstallStateAsync(install, ct).ConfigureAwait(false);
        var session = state.ActiveBisect
            ?? throw new InvalidOperationException("No active crash bisect session.");

        var nextPool = crashed
            ? session.CurrentTestBatch.ToList()
            : session.SuspectPool.Except(session.CurrentTestBatch, StringComparer.OrdinalIgnoreCase).ToList();

        if (nextPool.Count == 0)
        {
            ApplyEnabledSet(install, session.Scope, session.OriginalEnabledItems);
            await _stateStore.UpdateInstallStateAsync(state with { ActiveBisect = null }, ct).ConfigureAwait(false);
            return new BisectStepResult
            {
                IsComplete = true,
                Summary = "Inconsistent outcome (pool empty). Restored all original items."
            };
        }

        if (nextPool.Count == 1)
        {
            var culprit = nextPool[0];
            var restoredWithoutCulprit = session.OriginalEnabledItems
                .Where(item => !item.Equals(culprit, StringComparison.OrdinalIgnoreCase))
                .ToList();
            ApplyEnabledSet(install, session.Scope, restoredWithoutCulprit);

            await _stateStore.UpdateInstallStateAsync(state with { ActiveBisect = null }, ct).ConfigureAwait(false);
            return new BisectStepResult
            {
                IsComplete = true,
                IsolatedCulprit = culprit,
                Summary = $"Isolated culprit: {culprit}. Restored all other {session.Scope} and left {culprit} disabled."
            };
        }

        var nextHalf = (nextPool.Count + 1) / 2;
        var nextBatch = nextPool.Take(nextHalf).ToList();
        ApplyEnabledSet(install, session.Scope, nextBatch);

        var nextSession = session with
        {
            SuspectPool = nextPool,
            CurrentTestBatch = nextBatch,
            StepNumber = session.StepNumber + 1
        };

        await _stateStore.UpdateInstallStateAsync(state with { ActiveBisect = nextSession }, ct).ConfigureAwait(false);
        return new BisectStepResult
        {
            IsComplete = false,
            Session = nextSession,
            Summary = $"Step {nextSession.StepNumber}: {nextPool.Count} suspects left. Testing {nextBatch.Count} item(s). Launch FM27 and report if it crashes."
        };
    }

    public async Task AbortAsync(GameInstallation install, CancellationToken ct = default)
    {
        _processGuard.EnsureGameNotRunning();

        var state = await _stateStore.GetOrCreateInstallStateAsync(install, ct).ConfigureAwait(false);
        if (state.ActiveBisect is { } session)
            ApplyEnabledSet(install, session.Scope, session.OriginalEnabledItems);

        await _stateStore.UpdateInstallStateAsync(state with { ActiveBisect = null }, ct).ConfigureAwait(false);
    }

    private List<string> GetEnabledNames(GameInstallation install, BisectScope scope)
        => scope == BisectScope.Plugins
            ? _bepInExService.Inspect(install).Plugins.Where(p => p.IsEnabled).Select(p => p.Name).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList()
            : _editorService.Scan(install).Where(e => e.IsEnabled).Select(e => e.FileName).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();

    private void ApplyEnabledSet(GameInstallation install, BisectScope scope, IReadOnlyCollection<string> enabledNames)
    {
        var desired = new HashSet<string>(enabledNames, StringComparer.OrdinalIgnoreCase);
        if (scope == BisectScope.Plugins)
        {
            foreach (var p in _bepInExService.Inspect(install).Plugins)
            {
                bool shouldEnable = desired.Contains(p.Name);
                if (p.IsEnabled != shouldEnable)
                    _bepInExService.SetPluginEnabled(install, p, shouldEnable);
            }
        }
        else
        {
            foreach (var e in _editorService.Scan(install))
            {
                bool shouldEnable = desired.Contains(e.FileName);
                if (e.IsEnabled != shouldEnable)
                    _editorService.SetEnabled(install, e, shouldEnable);
            }
        }
    }
}
