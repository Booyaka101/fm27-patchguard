# FM27 PatchGuard

Cross-platform mod manager, patch drift guard, and diagnostic tool for Football Manager 27 (Windows and macOS, built with .NET 8 and Avalonia UI 11).

FM27 updates routinely wipe licensing fixes, restore bundled portrait archives, and silently break mismatched BepInEx plugins. PatchGuard fingerprints your game build, backs up vanilla files with SHA-256 manifests, checks plugins and graphics packs for real conflicts, and produces sanitized diagnostic reports you can safely share.

## Features

- **Universal Mod Installer (Drag & Drop)**: Drop any `.zip`, `.rar`, `.7z` (via 7-Zip), `.dll`, `.fmf`, `.bundle`, or extracted folder onto the window. Automatically classifies and safely installs BepInEx 6 loaders (rejects incompatible BepInEx 5/Mono), single-DLL and multi-preset plugins, Real Names Fix, custom skins (`skin.json` auto-unwrap), graphics packs (protecting larger existing `config.xml` files from partial overwrites), `.fmf` Editor Data / Tactics (skipping legacy `Old FM` folders), and core file mods (`simatch.fmf`, `portraits_assets_all.bundle`, `StreamingAssets` bundles) with automatic backup and one-click uninstall.
- **Storefront auto-discovery**: Detects Steam (all `libraryfolders.vdf` libraries), Epic Games manifests, Xbox PC Game Pass (resolving multi-hop `WindowsApps` NTFS junction chains to the writable `Content` folder), and macOS Steam/Epic installs while excluding Pre-Game Editor directories. Supports switching between multiple FM27 installs from the top bar.
- **Patch Drift Guard**: Tracks SHA-256 hashes of `fm.exe`, `GameAssembly.dll`, and `portraits_assets_all.bundle`, detects restored licensing files across every `db\*` directory, and warns when an update requires re-applying your fixes.
- **Vanilla Backup & Restore**: Captures manifest-verified backups of `db\*\{dbc,edt,lnc}` (and optionally `portraits_assets_all.bundle`) with atomic byte-for-byte restore.
- **Real Names Fix Installer**: Supports both FM Scout (`FM27 Fix by FMScout.lnc` / `FM27 Club Names by FMScout.lnc` / `FM27 Table Names by FMScout.dbc`) and Sortitoutsi (`dbc`/`edt`/`lnc` directory layout) archives or extracted folders, enforcing a running-process guard and creating a vanilla backup first.
- **BepInEx 6 Plugin Manager**: Detects BepInEx 6 IL2CPP vs BepInEx 5/Mono, flags duplicate `winhttp.dll` + `version.dll` hooks and known plugin conflicts (`FM27EngineTuner` + `realfootball_native.dll`), parses `LogOutput.log` and plugin logs for health status, and toggles folder or single-DLL plugins non-destructively via `plugins_disabled`.
- **Graphics & Editor Data Doctor**: Validates `config.xml` files without choking on 500k-file facepacks, catches double-nested packs (`faces\faces`) and OneDrive cloud-only placeholders, computes folder sizes asynchronously on demand, toggles `.fmf` editor files non-destructively, and flags overlapping league/fix packs.
- **Sanitized Support Bundle**: Exports a Markdown diagnostic report with your home path and username redacted to `<USER>`.

## Build and Test

Requires the .NET 8 SDK (or .NET 9 SDK with net8.0 targeting).

```bash
dotnet restore FM27PatchGuard.sln
dotnet build FM27PatchGuard.sln -c Release
dotnet test FM27PatchGuard.sln -c Release
```

Run a read-only live check against your installed FM27 without opening the GUI:

```bash
dotnet run --project src/FM27PatchGuard.App -c Release -- --verify-live
```

## Supported Paths

- **Steam (Windows)**: `<SteamLibrary>\steamapps\common\Football Manager 27`
- **Epic Games (Windows)**: `<EpicInstall>\FootballManager27`
- **Xbox Game Pass (Windows)**: `C:\Program Files\WindowsApps\SportsInteractive.FootballManager27*` (resolved to `Content\`) or `<Drive>:\XboxGames\Football Manager 27\Content`
- **Steam (macOS)**: `~/Library/Application Support/Steam/steamapps/common/Football Manager 27/fm.app/Contents/PlugIns/game_plugin.bundle/Contents/Resources`
- **Epic Games (macOS)**: `/Users/Shared/Epic Games/FootballManager27/fm.app/Contents/PlugIns/game_plugin.bundle/Contents/Resources`

## License

MIT License. Copyright (c) 2026 Christo Bosch.
