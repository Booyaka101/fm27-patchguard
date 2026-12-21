using FM27PatchGuard.Core.Models;

namespace FM27PatchGuard.Core.Services;

public sealed class ProfileService
{
    public const string VanillaProfileName = "Vanilla Clean";

    private readonly ProcessGuardService _processGuard;
    private readonly BepInExService _bepInExService;
    private readonly EditorDataService _editorService;
    private readonly StateStore _stateStore;

    public ProfileService(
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

    public IReadOnlyList<SkinInfo> ScanSkins(GameInstallation install)
    {
        var skins = new List<SkinInfo>();
        skins.AddRange(ReadSkinDir(Path.Combine(install.UserDataPath, "skins"), isEnabled: true));
        skins.AddRange(ReadSkinDir(Path.Combine(install.UserDataPath, "skins_disabled"), isEnabled: false));
        return skins.OrderByDescending(s => s.IsEnabled).ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public SkinInfo SetSkinEnabled(GameInstallation install, SkinInfo skin, bool enabled)
    {
        _processGuard.EnsureGameNotRunning();
        if (skin.IsEnabled == enabled)
            return skin;

        var targetRoot = Path.Combine(install.UserDataPath, enabled ? "skins" : "skins_disabled");
        Directory.CreateDirectory(targetRoot);
        var dest = Path.Combine(targetRoot, skin.Name);
        if (Directory.Exists(dest))
            throw new IOException($"Skin destination already exists: {dest}");

        FileOperations.MoveDirectoryOrFile(skin.FullPath, dest);
        return skin with { FullPath = dest, IsEnabled = enabled };
    }

    public async Task<ModProfile> CaptureCurrentProfileAsync(
        GameInstallation install,
        string name,
        string description = "",
        CancellationToken ct = default)
    {
        var cleanName = (name ?? "").Trim();
        if (string.IsNullOrEmpty(cleanName))
            throw new ArgumentException("Profile name cannot be empty.", nameof(name));

        var bep = _bepInExService.Inspect(install);
        var editors = _editorService.Scan(install);
        var skins = ScanSkins(install);

        var profile = new ModProfile
        {
            Name = cleanName,
            Description = description.Trim(),
            CreatedUtc = DateTimeOffset.UtcNow,
            EnabledPlugins = bep.Plugins.Where(p => p.IsEnabled).Select(p => p.Name).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList(),
            EnabledEditorData = editors.Where(e => e.IsEnabled).Select(e => e.FileName).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList(),
            EnabledSkins = skins.Where(s => s.IsEnabled).Select(s => s.Name).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList()
        };

        await UpsertProfileAsync(install, profile, setActive: true, ct).ConfigureAwait(false);
        return profile;
    }

    public async Task<ModProfile> CreateVanillaProfileAsync(GameInstallation install, CancellationToken ct = default)
    {
        var profile = new ModProfile
        {
            Name = VanillaProfileName,
            Description = "Disables all BepInEx plugins, editor data .fmf files, and custom skins.",
            CreatedUtc = DateTimeOffset.UtcNow,
            EnabledPlugins = [],
            EnabledEditorData = [],
            EnabledSkins = []
        };

        await UpsertProfileAsync(install, profile, setActive: false, ct).ConfigureAwait(false);
        return profile;
    }

    public async Task<ProfileSwitchResult> ApplyProfileAsync(
        GameInstallation install,
        string profileName,
        CancellationToken ct = default)
    {
        _processGuard.EnsureGameNotRunning();

        var state = await _stateStore.GetOrCreateInstallStateAsync(install, ct).ConfigureAwait(false);
        var profile = state.Profiles.FirstOrDefault(p => string.Equals(p.Name, profileName, StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException($"Profile not found: {profileName}");

        var desiredPlugins = new HashSet<string>(profile.EnabledPlugins, StringComparer.OrdinalIgnoreCase);
        var desiredEditors = new HashSet<string>(profile.EnabledEditorData, StringComparer.OrdinalIgnoreCase);
        var desiredSkins = new HashSet<string>(profile.EnabledSkins, StringComparer.OrdinalIgnoreCase);

        int pluginsChanged = 0;
        foreach (var plugin in _bepInExService.Inspect(install).Plugins)
        {
            ct.ThrowIfCancellationRequested();
            bool shouldEnable = desiredPlugins.Contains(plugin.Name);
            if (plugin.IsEnabled != shouldEnable)
            {
                _bepInExService.SetPluginEnabled(install, plugin, shouldEnable);
                pluginsChanged++;
            }
        }

        int editorsChanged = 0;
        foreach (var file in _editorService.Scan(install))
        {
            ct.ThrowIfCancellationRequested();
            bool shouldEnable = desiredEditors.Contains(file.FileName);
            if (file.IsEnabled != shouldEnable)
            {
                _editorService.SetEnabled(install, file, shouldEnable);
                editorsChanged++;
            }
        }

        int skinsChanged = 0;
        foreach (var skin in ScanSkins(install))
        {
            ct.ThrowIfCancellationRequested();
            bool shouldEnable = desiredSkins.Contains(skin.Name);
            if (skin.IsEnabled != shouldEnable)
            {
                SetSkinEnabled(install, skin, shouldEnable);
                skinsChanged++;
            }
        }

        var updated = state with { ActiveProfileName = profile.Name };
        await _stateStore.UpdateInstallStateAsync(updated, ct).ConfigureAwait(false);

        return new ProfileSwitchResult
        {
            ProfileName = profile.Name,
            PluginsChanged = pluginsChanged,
            EditorFilesChanged = editorsChanged,
            SkinsChanged = skinsChanged
        };
    }

    public async Task DeleteProfileAsync(GameInstallation install, string profileName, CancellationToken ct = default)
    {
        var state = await _stateStore.GetOrCreateInstallStateAsync(install, ct).ConfigureAwait(false);
        state.Profiles.RemoveAll(p => string.Equals(p.Name, profileName, StringComparison.OrdinalIgnoreCase));
        var active = string.Equals(state.ActiveProfileName, profileName, StringComparison.OrdinalIgnoreCase)
            ? null
            : state.ActiveProfileName;
        await _stateStore.UpdateInstallStateAsync(state with { ActiveProfileName = active }, ct).ConfigureAwait(false);
    }

    private async Task UpsertProfileAsync(GameInstallation install, ModProfile profile, bool setActive, CancellationToken ct)
    {
        var state = await _stateStore.GetOrCreateInstallStateAsync(install, ct).ConfigureAwait(false);
        state.Profiles.RemoveAll(p => string.Equals(p.Name, profile.Name, StringComparison.OrdinalIgnoreCase));
        state.Profiles.Add(profile);
        var updated = setActive ? state with { ActiveProfileName = profile.Name } : state;
        await _stateStore.UpdateInstallStateAsync(updated, ct).ConfigureAwait(false);
    }

    private static IEnumerable<SkinInfo> ReadSkinDir(string dir, bool isEnabled)
    {
        if (!Directory.Exists(dir))
            yield break;

        foreach (var sub in Directory.EnumerateDirectories(dir))
        {
            yield return new SkinInfo
            {
                Name = Path.GetFileName(sub),
                FullPath = sub,
                IsEnabled = isEnabled
            };
        }
    }
}
