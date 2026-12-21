# FM27 PatchGuard

Cross-platform mod manager, patch drift guard, and diagnostic tool for Football Manager 27 (Windows and macOS, built with .NET 8 and Avalonia UI 11).

FM27 updates routinely wipe licensing fixes, restore bundled portrait archives, and silently break mismatched BepInEx plugins. PatchGuard fingerprints your game build, backs up vanilla files with SHA-256 manifests, checks plugins and graphics packs for real conflicts, and produces sanitized diagnostic reports you can safely share.

## Features

- **Curated Mod Catalog & Auto-Updater**: Checks live releases for verified free FM27 mods (BepInEx 6 IL2CPP CI, FM27 Engine Tuner, FM27 Foot-Free CA, FM Tigrotto 3D Trophies, Photorealistic Newgen & Staff Faces, Heffem Skin, 3D Stadiums App, Kits Hub), shows version drift badges, streams downloads with SHA-256 verification, and includes one-click Starter Stack install.
- **Mod Profiles & Launch FM27**: Save named profiles capturing your exact enabled BepInEx plugins, `.fmf` editor data files, and skins, switch between setups (including Vanilla Clean) in one click, and launch FM27 via Steam URI, Xbox Game Pass AppsFolder ID, or Epic launcher URI.
- **Universal Mod Installer (Drag & Drop)**: Drop any `.zip`, `.rar`, `.7z` (via 7-Zip), `.dll`, `.fmf`, `.bundle`, or extracted folder onto the window. Automatically classifies and safely installs BepInEx 6 loaders (rejects incompatible BepInEx 5/Mono), single-DLL and multi-preset plugins, Real Names Fix, custom skins, graphics packs, `.fmf` Editor Data / Tactics, and core file mods (`simatch.fmf`, `portraits_assets_all.bundle`) with automatic backup and uninstall.
- **One-Click Post-Patch Recovery**: Detects changed game binaries or restored licensing files, snapshots newly patched vanilla database files, re-applies registered Real Names Fix and tracked core mods, flags unverified or outdated plugins, and optionally disables them until updated.
- **Crash Doctor**: Correlates Unity `Player.log`, `BepInEx\LogOutput.log`, plugin sidecar logs, and newest `crash dumps\*.dmp` timestamp to pinpoint suspect plugins with plain-English explanations and one-click disable.
- **Live Plugin Config & Cache Tools**: Edit Foot-Free CA mode (`full`, `mild`, `observe`, `off`) and scope (`global`, `human_club`) live with hot-reload, toggle the BepInEx console window in `BepInEx.cfg` while preserving comments, and safely clear FM27's UI/skin cache.
- **Graphics Power Tools**: Fix double-nested packs (`pack\pack\*`) in one click, generate valid `config.xml` files for loose numeric-ID PNG folders, look up and preview graphics thumbnails by UID, and safely remove leftover old-FM `graphics` folders without touching `games` saves.
- **Storefront Auto-Discovery & Sanitized Support Bundle**: Detects Steam, Epic Games, Xbox PC Game Pass (resolving multi-hop `WindowsApps` junction chains), and macOS installs, and exports redacted Markdown diagnostics with home paths replaced by `<USER>`.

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

## Releases

GitHub Actions builds self-contained single-file archives for `win-x64` and `osx-arm64` along with `SHA256SUMS.txt` on every `v*` tag. The app checks GitHub Releases silently on startup and surfaces a status-bar badge when a newer version is available.

## Supported Paths

- **Steam (Windows)**: `<SteamLibrary>\steamapps\common\Football Manager 27`
- **Epic Games (Windows)**: `<EpicInstall>\FootballManager27`
- **Xbox Game Pass (Windows)**: `C:\Program Files\WindowsApps\SportsInteractive.FootballManager27*` (resolved to `Content\`) or `<Drive>:\XboxGames\Football Manager 27\Content`
- **Steam (macOS)**: `~/Library/Application Support/Steam/steamapps/common/Football Manager 27/fm.app/Contents/PlugIns/game_plugin.bundle/Contents/Resources`
- **Epic Games (macOS)**: `/Users/Shared/Epic Games/FootballManager27/fm.app/Contents/PlugIns/game_plugin.bundle/Contents/Resources`

## License

MIT License. Copyright (c) 2026 Christo Bosch.
