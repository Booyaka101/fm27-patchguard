# FM27 PatchGuard

Cross-platform mod manager, patch drift guard, and diagnostic tool for Football Manager 27 (Windows and macOS, built with .NET 8 and Avalonia UI 11).

FM27 updates routinely wipe licensing fixes, restore bundled portrait archives, and silently break mismatched BepInEx plugins. PatchGuard fingerprints your game build, backs up vanilla files with SHA-256 manifests, checks plugins and graphics packs for real conflicts, protects career saves, and produces sanitized diagnostic reports you can safely share.

## Features

- **Curated Mod Catalog & Auto-Updater**: Checks live releases for verified free FM27 mods (BepInEx 6 IL2CPP CI, FM27 Engine Tuner, Foot-Free CA, FM Tigrotto 3D Trophies, Photorealistic Newgen & Staff Faces, Heffem Skin, 3D Stadiums App, Kits Hub), shows version drift badges, streams downloads with SHA-256 verification, and includes one-click Starter Stack install.
- **BepInEx Plugin Config Studio**: Parses standard `.cfg` files in `BepInEx\config\` (reading `# Setting type`, `# Default value`, and `# Acceptable values` comments) and renders native toggles, dropdowns, and text fields with per-row and full-file Reset to Defaults while preserving comments verbatim.
- **Shareable Modpacks (`.patchguard.json`)**: Export your active profile, catalog mod list, Foot-Free CA settings, and modified BepInEx config overrides into one tiny JSON file for online co-op saves. Friends drop the file onto PatchGuard to mirror your setup in one click.
- **Save-File Snapshot Guard & Profile Binding**: Scans `<UserDataPath>\games\*.fm`, binds a named Mod Profile to each career save, launches with that profile applied, and creates SHA-256 verified snapshots outside FM's rolling autosave loop.
- **Graphics Conflict Auditor & Power Tools**: Detects multi-pack UID overrides (with side-by-side winner vs overridden thumbnails) and missing PNG references across `config.xml` files with one-click broken mapping pruning (`.bak` backup created first). Also includes double-nested pack un-nesting, `config.xml` generation for loose PNG folders, UID thumbnail lookup, and guarded old-FM `graphics` cleanup that never touches `games` saves.
- **Downloads Watcher & Background Patch Watcher**: Optional Downloads folder watcher flags newly finished FM27 archives, `.fmf`, and `.patchguard.json` files with an inline Inspect & Install banner. Optional patch watcher monitors `GameAssembly.dll` and vanilla licensing files for silent updates and alerts before launch. Includes optional close-to-system-tray mode.
- **One-Click Post-Patch Recovery**: Detects changed game binaries or restored licensing files, snapshots newly patched vanilla database files, re-applies registered Real Names Fix and tracked core mods, flags unverified or outdated plugins, and saves the new baseline fingerprint.
- **Crash Doctor & Sanitized Support Bundle**: Correlates Unity `Player.log`, `BepInEx\LogOutput.log`, plugin sidecar logs, and newest `crash dumps\*.dmp` timestamp to pinpoint suspect plugins with one-click disable, and exports redacted Markdown diagnostics with home paths replaced by `<USER>`.
- **Universal Mod Installer (Drag & Drop)**: Drop any `.zip`, `.rar`, `.7z` (via 7-Zip), `.dll`, `.fmf`, `.bundle`, `.patchguard.json`, or extracted folder onto the window.
- **Storefront Auto-Discovery & Launcher**: Detects Steam, Epic Games, Xbox PC Game Pass (resolving multi-hop `WindowsApps` junction chains), and macOS installs, and launches directly via Steam URI, Xbox Game Pass AppsFolder ID, or Epic URI.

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

## Releases & Packaging

GitHub Actions builds portable and installer artifacts on every `v*` tag with `SHA256SUMS.txt`:
- Windows: `FM27PatchGuard-win-x64.zip` and Inno Setup `FM27PatchGuard-Setup-win-x64.exe` ([FM27PatchGuard.iss](packaging/windows/FM27PatchGuard.iss))
- macOS: `FM27PatchGuard-osx-arm64.tar.gz` and `FM27PatchGuard-osx-arm64.dmg` ([create-dmg.sh](packaging/macos/create-dmg.sh))
- WinGet manifest template: [Booyaka101.FM27PatchGuard.yaml](packaging/winget/Booyaka101.FM27PatchGuard.yaml)

The app checks GitHub Releases silently on startup and offers one-click SHA-256 verified self-update from the status bar.

## License

MIT License. Copyright (c) 2026 Christo Bosch.
