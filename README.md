# FM27 PatchGuard

Cross-platform mod manager, patch drift guard, crash bisector, and diagnostic tool for Football Manager 27 (Windows and macOS, built with .NET 8 and Avalonia UI 11).

FM27 updates routinely wipe licensing fixes, restore bundled portrait archives, and silently break mismatched BepInEx plugins. PatchGuard fingerprints your game build, backs up vanilla files with SHA-256 manifests, detects all installed mods and graphics packs accurately, isolates mystery crashes, protects career saves, and exports sanitized support bundles.

## Download (v1.1.0)

| Platform | File | Notes |
| --- | --- | --- |
| Windows (x64) | [FM27PatchGuard-Setup-win-x64.exe](https://github.com/Booyaka101/fm27-patchguard/releases/latest/download/FM27PatchGuard-Setup-win-x64.exe) | Recommended installer (Inno Setup) |
| Windows (x64) | [FM27PatchGuard-win-x64.zip](https://github.com/Booyaka101/fm27-patchguard/releases/latest/download/FM27PatchGuard-win-x64.zip) | Portable single-file build |
| macOS (Apple Silicon) | [FM27PatchGuard-osx-arm64.dmg](https://github.com/Booyaka101/fm27-patchguard/releases/latest/download/FM27PatchGuard-osx-arm64.dmg) | App bundle DMG |
| macOS (Apple Silicon) | [FM27PatchGuard-osx-arm64.tar.gz](https://github.com/Booyaka101/fm27-patchguard/releases/latest/download/FM27PatchGuard-osx-arm64.tar.gz) | Portable single-file build |
| Checksums | [SHA256SUMS.txt](https://github.com/Booyaka101/fm27-patchguard/releases/latest/download/SHA256SUMS.txt) | SHA-256 verification |

Browse all releases at [Releases](https://github.com/Booyaka101/fm27-patchguard/releases).

## Screenshots

![FM27 PatchGuard Overview](docs/screenshots/overview.png)

![FM27 PatchGuard Curated Mod Catalog](docs/screenshots/catalog.png)

![FM27 PatchGuard BepInEx Plugins and Config Studio](docs/screenshots/plugins.png)

## Features (v1.1.0)

- **Remote + Embedded Curated Catalog (23 Verified Mods & Packs)**: Loads `catalog/catalog.json` remotely with 30-minute caching and offline embedded fallback. Tracks BepInEx 6 IL2CPP CI, FM27 Engine Tuner, Foot-Free CA, FM Tigrotto 3D Trophies, EGO (Extended Graphics Options), FM View Exporter, FM27 Exporter (F8), Auto Read Messages, T7UI, FM27 Media Mod, Photorealistic Faces, Heffem Skin, FM27 Live Editor, FMSuperScout, 3D Stadiums App, Kits Hub, and guided megapacks (Real Names Fix, Increase Realism, Sortitoutsi Cut-Out Faces, DF11 Facepack, Metallic Logos, TCM Logopack, 2D Trophies). Accurately detects loader, folder plugin, skin, graphics, editor data, and Real Names install states, verifies `SHA256SUMS.txt` when provided, and includes category filters and search.
- **Guided Crash Bisector (Safe Mode Wizard)**: Binary-searches across enabled BepInEx plugins or `.fmf` editor data files when a crash has no obvious culprit in logs, restoring every non-culprit item automatically when isolated (or on Abort).
- **Database Version Diff & Unknown Licensing Detector**: Compares the newest `db\*` directory against the previous version across `dbc`, `edt`, and `lnc` to spot brand-new licensing blockers after major SI updates, with non-destructive `.disabled` toggling.
- **Single-Asset Override (`_00_PatchGuard_Overrides`) & Skin Inspector**: Drop a custom PNG/JPG onto any player, club, or competition UID to override just that graphic without touching 500k-file megapacks. Inspects installed skins (`skin.json`, companion plugins) and switches skins + clears FM27 UI cache in one click.
- **BepInEx Plugin Config Studio**: Parses standard `.cfg` files in `BepInEx\config\` and renders native controls with per-row and full-file Reset to Defaults while preserving comments verbatim.
- **Shareable Modpacks (`.patchguard.json`)**: Export your active profile, catalog mods, Foot-Free CA settings, and modified BepInEx config overrides for online co-op saves.
- **Save-File Snapshot Guard, Xbox Game Pass Saves & Profile Binding**: Scans both local `<UserDataPath>\games\*.fm` files and Xbox Game Pass WGS cloud save containers, binds named Mod Profiles to specific saves, launches with that profile applied, exports Xbox cloud saves to local `.fm` files, and manages SHA-256 verified snapshots.
- **Smart Plugin Log Triage & 1-Click Quick Fixes**: Filters benign startup/profiler warnings, translates self-isolated UI widget errors into plain English, lets you view logs for any plugin from `LogOutput.log` or sidecar logs, and puts 1-click fixes (`Disable Plugin`, `Remove version.dll`, `Fix Nesting`, `Dismiss`, `Open Recovery`) right on the Overview screen.
- **Graphics Conflict Auditor & Power Tools**: Detects multi-pack UID overrides (side-by-side thumbnails) and missing PNG references with one-click broken mapping pruning (`.bak` backup created first), plus double-nested pack un-nesting, `config.xml` generator, UID lookup, and guarded old-FM `graphics` cleanup.
- **Watchers, System Tray & Headless CLI**: Optional Downloads watcher, background patch watcher, close-to-system-tray mode (`--minimized`), and full CLI commands (`status`, `db-diff`, `audit-graphics`, `profile list|switch`, `snapshot list|create`, `recover`, `export-report`).

## Build and Test

Requires the .NET 8 SDK (or .NET 9 SDK with net8.0 targeting).

```bash
dotnet restore FM27PatchGuard.sln
dotnet build FM27PatchGuard.sln -c Release
dotnet test FM27PatchGuard.sln -c Release
```

## CLI Usage

```bash
FM27PatchGuard.App status
FM27PatchGuard.App db-diff
FM27PatchGuard.App audit-graphics
FM27PatchGuard.App profile list
FM27PatchGuard.App snapshot list
FM27PatchGuard.App recover --disable-unverified
FM27PatchGuard.App export-report report.md
```

## Packaging

- Windows: Inno Setup script ([FM27PatchGuard.iss](packaging/windows/FM27PatchGuard.iss))
- macOS: `.app` / `.dmg` packager ([create-dmg.sh](packaging/macos/create-dmg.sh))
- WinGet manifest: [Booyaka101.FM27PatchGuard.yaml](packaging/winget/Booyaka101.FM27PatchGuard.yaml)

## License

MIT License. Copyright (c) 2026 Christo Bosch.
