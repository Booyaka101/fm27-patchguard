<picture>
  <source media="(prefers-color-scheme: dark)" srcset=".github/assets/banner-dark.svg" />
  <source media="(prefers-color-scheme: light)" srcset=".github/assets/banner-light.svg" />
  <img alt="FM27 PatchGuard" src=".github/assets/banner-light.svg" width="100%" />
</picture>

<p align="center">
  <a href="https://github.com/Booyaka101/fm27-patchguard/releases/latest">
    <picture>
      <source media="(prefers-color-scheme: dark)" srcset=".github/assets/btn-1-dark.svg" />
      <source media="(prefers-color-scheme: light)" srcset=".github/assets/btn-1-light.svg" />
      <img alt="Release v1.3.0" src=".github/assets/btn-1-light.svg" height="34" />
    </picture>
  </a>
  &nbsp;
  <a href="#quick-start">
    <picture>
      <source media="(prefers-color-scheme: dark)" srcset=".github/assets/btn-2-dark.svg" />
      <source media="(prefers-color-scheme: light)" srcset=".github/assets/btn-2-light.svg" />
      <img alt="Quick Start" src=".github/assets/btn-2-light.svg" height="34" />
    </picture>
  </a>
  &nbsp;
  <a href="#cli-and-reference">
    <picture>
      <source media="(prefers-color-scheme: dark)" srcset=".github/assets/btn-3-dark.svg" />
      <source media="(prefers-color-scheme: light)" srcset=".github/assets/btn-3-light.svg" />
      <img alt="CLI and Docs" src=".github/assets/btn-3-light.svg" height="34" />
    </picture>
  </a>
</p>

<p align="center">
  <a href="https://github.com/Booyaka101/fm27-patchguard/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/Booyaka101/fm27-patchguard?style=flat-square&amp;label=release&amp;labelColor=181816&amp;color=c24d2c" /></a>
  <a href="https://github.com/Booyaka101/fm27-patchguard/actions/workflows/ci.yml"><img alt="CI status" src="https://img.shields.io/github/actions/workflow/status/Booyaka101/fm27-patchguard/ci.yml?branch=main&amp;style=flat-square&amp;label=ci&amp;labelColor=181816&amp;color=1f6f4a" /></a>
  <img alt="Platforms" src="https://img.shields.io/badge/platform-win--x64%20%7C%20osx--arm64%20%7C%20linux--x64-5c5a54?style=flat-square&amp;labelColor=181816" />
  <img alt="Runtime" src="https://img.shields.io/badge/runtime-.NET%208%20%7C%20Avalonia%2011-5c5a54?style=flat-square&amp;labelColor=181816" />
  <a href="LICENSE"><img alt="License" src="https://img.shields.io/github/license/Booyaka101/fm27-patchguard?style=flat-square&amp;label=license&amp;labelColor=181816&amp;color=5c5a54" /></a>
</p>

<p align="center">
  <a href="#download">Download</a> &nbsp;&middot;&nbsp;
  <a href="#quick-start">Quick Start</a> &nbsp;&middot;&nbsp;
  <a href="#architecture">Architecture</a> &nbsp;&middot;&nbsp;
  <a href="#features">Features</a> &nbsp;&middot;&nbsp;
  <a href="#catalog-stats">Catalog Stats</a> &nbsp;&middot;&nbsp;
  <a href="#cli-and-reference">CLI &amp; Reference</a>
</p>

Cross-platform mod manager, patch drift guard, crash bisector, and diagnostic tool for Football Manager 27 (Windows, macOS, and Linux / Steam Deck via Proton, built with .NET 8 and Avalonia UI 11).

FM27 updates routinely wipe licensing fixes, restore bundled portrait archives, and silently break mismatched BepInEx plugins. PatchGuard fingerprints your game build, backs up vanilla files with SHA-256 manifests, detects installed mods and graphics packs accurately, isolates mystery crashes, protects career saves (local and Xbox Game Pass cloud), and exports sanitized support bundles.

<p align="center">
  <img src="docs/screenshots/overview.png" alt="FM27 PatchGuard Overview" width="100%" />
</p>

<table>
  <tr>
    <td width="50%" align="center">
      <img src="docs/screenshots/catalog.png" alt="FM27 PatchGuard Curated Mod Catalog" width="100%" /><br />
      <sub>Curated Mod Catalog (23 verified entries)</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/screenshots/plugins.png" alt="FM27 PatchGuard BepInEx Plugins and Config Studio" width="100%" /><br />
      <sub>BepInEx Plugins and Config Studio</sub>
    </td>
  </tr>
</table>

<picture>
  <source media="(prefers-color-scheme: dark)" srcset=".github/assets/demo-dark.svg" />
  <source media="(prefers-color-scheme: light)" srcset=".github/assets/demo-light.svg" />
  <img alt="FM27 PatchGuard CLI terminal replay" src=".github/assets/demo-light.svg" width="100%" />
</picture>

<picture>
  <source media="(prefers-color-scheme: dark)" srcset=".github/assets/divider-dark.svg" />
  <source media="(prefers-color-scheme: light)" srcset=".github/assets/divider-light.svg" />
  <img alt="" src=".github/assets/divider-light.svg" width="100%" />
</picture>

## Download

Latest release: **v1.3.0**. Browse all versions on [Releases](https://github.com/Booyaka101/fm27-patchguard/releases).

| Platform | File | Notes |
| --- | --- | --- |
| Windows (x64) | [FM27PatchGuard-Setup-win-x64.exe](https://github.com/Booyaka101/fm27-patchguard/releases/latest/download/FM27PatchGuard-Setup-win-x64.exe) | Recommended installer (Inno Setup) |
| Windows (x64) | [FM27PatchGuard-win-x64.zip](https://github.com/Booyaka101/fm27-patchguard/releases/latest/download/FM27PatchGuard-win-x64.zip) | Portable single-file build |
| macOS (Apple Silicon) | [FM27PatchGuard-osx-arm64.dmg](https://github.com/Booyaka101/fm27-patchguard/releases/latest/download/FM27PatchGuard-osx-arm64.dmg) | App bundle DMG |
| macOS (Apple Silicon) | [FM27PatchGuard-osx-arm64.tar.gz](https://github.com/Booyaka101/fm27-patchguard/releases/latest/download/FM27PatchGuard-osx-arm64.tar.gz) | Portable single-file build |
| Linux / Steam Deck (x64) | [FM27PatchGuard-linux-x64.tar.gz](https://github.com/Booyaka101/fm27-patchguard/releases/latest/download/FM27PatchGuard-linux-x64.tar.gz) | Portable single-file build (Proton aware) |
| Checksums | [SHA256SUMS.txt](https://github.com/Booyaka101/fm27-patchguard/releases/latest/download/SHA256SUMS.txt) | SHA-256 verification |

<picture>
  <source media="(prefers-color-scheme: dark)" srcset=".github/assets/divider-dark.svg" />
  <source media="(prefers-color-scheme: light)" srcset=".github/assets/divider-light.svg" />
  <img alt="" src=".github/assets/divider-light.svg" width="100%" />
</picture>

## Quick Start

Building from source requires the .NET 8 SDK (or .NET 9 SDK with `net8.0` targeting).

```bash
dotnet restore FM27PatchGuard.sln
dotnet build FM27PatchGuard.sln -c Release
dotnet test FM27PatchGuard.sln -c Release
```

Run headless diagnostics or post-patch checks directly from the executable:

```bash
FM27PatchGuard.App status
FM27PatchGuard.App db-diff
FM27PatchGuard.App recover --disable-unverified
```

<picture>
  <source media="(prefers-color-scheme: dark)" srcset=".github/assets/divider-dark.svg" />
  <source media="(prefers-color-scheme: light)" srcset=".github/assets/divider-light.svg" />
  <img alt="" src=".github/assets/divider-light.svg" width="100%" />
</picture>

## Architecture

<picture>
  <source media="(prefers-color-scheme: dark)" srcset=".github/assets/pipeline-dark.svg" />
  <source media="(prefers-color-scheme: light)" srcset=".github/assets/pipeline-light.svg" />
  <img alt="FM27 PatchGuard architecture pipeline" src=".github/assets/pipeline-light.svg" width="100%" />
</picture>

PatchGuard runs as a single .NET 8 solution (`FM27PatchGuard.Core` with 32 services, `FM27PatchGuard.App` Avalonia desktop workbench and headless CLI, and `FM27PatchGuard.Tests` with 108 unit tests across 25 files).

```diff
# Patch drift and non-destructive licensing toggle (illustrative db-diff workflow)
  db/2700/lnc/all/  ->  previous baseline
  db/2710/lnc/all/  ->  newest database directory
+ [UNKNOWN] dbc/edt/lnc licensing candidate detected after SI update
- active_blocker.lnc
+ active_blocker.lnc.disabled
```

<picture>
  <source media="(prefers-color-scheme: dark)" srcset=".github/assets/divider-dark.svg" />
  <source media="(prefers-color-scheme: light)" srcset=".github/assets/divider-light.svg" />
  <img alt="" src=".github/assets/divider-light.svg" width="100%" />
</picture>

## Features

- **Remote + Embedded Curated Catalog (23 Verified Mods & Packs)**: Loads `catalog/catalog.json` remotely with 30-minute caching and offline embedded fallback. Tracks BepInEx 6 IL2CPP CI, FM27 Engine Tuner, Foot-Free CA, FM Tigrotto 3D Trophies, EGO (Extended Graphics Options), FM View Exporter, FM27 Exporter (F8), Auto Read Messages, T7UI, FM27 Media Mod, Photorealistic Faces, Heffem Skin, FM27 Live Editor, FMSuperScout, 3D Stadiums App, Kits Hub, and guided megapacks (Real Names Fix, Increase Realism, Sortitoutsi Cut-Out Faces, DF11 Facepack, Metallic Logos, TCM Logopack, 2D Trophies). Accurately detects loader, folder plugin, skin, graphics, editor data, and Real Names install states, verifies `SHA256SUMS.txt` when provided, and includes category filters and search.
- **Guided Crash Bisector (Safe Mode Wizard)**: Binary-searches across enabled BepInEx plugins or `.fmf` editor data files when a crash has no obvious culprit in logs, restoring every non-culprit item automatically when isolated (or on Abort).
- **Database Version Diff & Unknown Licensing Detector**: Compares the newest `db\*` directory against the previous version across `dbc`, `edt`, and `lnc` to spot brand-new licensing blockers after major SI updates, with non-destructive `.disabled` toggling.
- **Single-Asset Override (`_00_PatchGuard_Overrides`) & Skin Inspector**: Drop a custom PNG/JPG onto any player, club, or competition UID to override just that graphic without touching 500k-file megapacks. Inspects installed skins (`skin.json`, companion plugins) and switches skins plus clears FM27 UI cache in one click.
- **BepInEx Plugin Config Studio**: Parses standard `.cfg` files in `BepInEx\config\` and renders native controls with per-row and full-file Reset to Defaults while preserving comments verbatim.
- **Shareable Modpacks (`.patchguard.json`)**: Export your active profile, catalog mods, Foot-Free CA settings, and modified BepInEx config overrides for online co-op saves.
- **Save-File Snapshot Guard, Xbox Game Pass Saves & Profile Binding**: Scans both local `<UserDataPath>\games\*.fm` files and Xbox Game Pass WGS cloud save containers, binds named Mod Profiles to specific saves, launches with that profile applied, exports Xbox cloud saves to local `.fm` files, and manages SHA-256 verified snapshots.
- **Smart Plugin Log Triage & 1-Click Quick Fixes**: Filters benign startup/profiler warnings, translates self-isolated UI widget errors into plain English, lets you view logs for any plugin from `LogOutput.log` or sidecar logs, and puts 1-click fixes (`Disable Plugin`, `Remove version.dll`, `Fix Nesting`, `Dismiss`, `Open Recovery`) right on the Overview screen.
- **Graphics Conflict Auditor & Power Tools**: Detects multi-pack UID overrides (side-by-side thumbnails) and missing PNG references with one-click broken mapping pruning (`.bak` backup created first), plus double-nested pack un-nesting, `config.xml` generator, UID lookup, and guarded old-FM `graphics` cleanup.
- **Linux & Steam Deck (Proton) Support**: Auto-discovers native, Flatpak, and microSD Steam libraries via `libraryfolders.vdf` and `appmanifest_*.acf`, resolves Proton `compatdata/<appId>/pfx` paths for `UserData`, `Caches`, and `Player.log`, checks Steam `localconfig.vdf` and prefix `user.reg` for the required `WINEDLLOVERRIDES="winhttp=n,b" %command%` override, and launches via `xdg-open steam://rungameid/<appId>`.
- **Watchers, System Tray & Headless CLI**: Optional Downloads watcher, background patch watcher, close-to-system-tray mode (`--minimized`), and full CLI commands (`status`, `db-diff`, `audit-graphics`, `profile list|switch`, `snapshot list|create`, `recover`, `export-report`).

<picture>
  <source media="(prefers-color-scheme: dark)" srcset=".github/assets/divider-dark.svg" />
  <source media="(prefers-color-scheme: light)" srcset=".github/assets/divider-light.svg" />
  <img alt="" src=".github/assets/divider-light.svg" width="100%" />
</picture>

## Catalog Stats

<picture>
  <source media="(prefers-color-scheme: dark)" srcset=".github/assets/metrics-dark.svg" />
  <source media="(prefers-color-scheme: light)" srcset=".github/assets/metrics-light.svg" />
  <img alt="FM27 PatchGuard catalog breakdown" src=".github/assets/metrics-light.svg" width="100%" />
</picture>

<picture>
  <source media="(prefers-color-scheme: dark)" srcset=".github/assets/divider-dark.svg" />
  <source media="(prefers-color-scheme: light)" srcset=".github/assets/divider-light.svg" />
  <img alt="" src=".github/assets/divider-light.svg" width="100%" />
</picture>

## CLI and Reference

<details>
<summary><strong>CLI Commands and Flags</strong></summary>

```bash
FM27PatchGuard.App status
FM27PatchGuard.App db-diff
FM27PatchGuard.App audit-graphics
FM27PatchGuard.App profile list
FM27PatchGuard.App profile switch <name>
FM27PatchGuard.App snapshot list
FM27PatchGuard.App snapshot create <saveFileName> [note]
FM27PatchGuard.App recover [--disable-unverified]
FM27PatchGuard.App export-report [outputPath]
FM27PatchGuard.App --verify-live
FM27PatchGuard.App --help
```

`status` inspects the primary discovered FM27 install, while `--verify-live` checks every discovered installation. `recover --disable-unverified` disables unverified plugins as part of post-patch recovery. Pass `--minimized` to start the desktop app minimized to the system tray.

</details>

<details>
<summary><strong>Packaging and Distribution</strong></summary>

- Windows installer: Inno Setup script ([FM27PatchGuard.iss](packaging/windows/FM27PatchGuard.iss))
- macOS package: `.app` / `.dmg` packager ([create-dmg.sh](packaging/macos/create-dmg.sh))
- WinGet manifest: [Booyaka101.FM27PatchGuard.yaml](packaging/winget/Booyaka101.FM27PatchGuard.yaml)
- CI and releases: [ci.yml](.github/workflows/ci.yml) tests and publishes `win-x64`, `osx-arm64`, and `linux-x64`; [release.yml](.github/workflows/release.yml) packages installers, archives, and `SHA256SUMS.txt` on `v*` tags.

</details>

<details>
<summary><strong>Curated Catalog Breakdown</strong></summary>

`catalog/catalog.json` is embedded directly into `FM27PatchGuard.Core` as an offline fallback and fetched remotely with 30-minute caching.

| Category | Entries |
| --- | --- |
| Core Loader | 1 |
| Plugins | 9 |
| Graphics | 8 |
| Skins | 1 |
| Tools | 4 |
| **Total** | **23** (5 marked `isStarterStack`) |

</details>

<picture>
  <source media="(prefers-color-scheme: dark)" srcset=".github/assets/divider-dark.svg" />
  <source media="(prefers-color-scheme: light)" srcset=".github/assets/divider-light.svg" />
  <img alt="" src=".github/assets/divider-light.svg" width="100%" />
</picture>

## License

[MIT License](LICENSE). Copyright (c) 2026 Christo Bosch. [Privacy Policy](PRIVACY.md).
