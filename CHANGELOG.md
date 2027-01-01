# Changelog

All notable changes to FM27 PatchGuard are documented here.

## v1.3.0 (2027-01-01)

### Self-updater security and cross-platform apply
- Changed `AppUpdateService.DownloadAndStageUpdateAsync` to fail closed (throwing `InvalidDataException` and removing any `.part` file) when `SHA256SUMS.txt` fetch fails, omits the asset entry, or when no checksum is provided and `requireChecksum` is true (default).
- Rejected asset filenames containing path separators or traversal segments before staging updates.
- Added `AppUpdateService.BuildUnixApplyStartInfo` with single-quote POSIX shell escaping, `tar -tzf` entry traversal validation (rejecting leading `/` and `..` segments), `tar -xzf` extraction, `chmod +x`, detached relaunch, and trap-based temp script cleanup for Linux and macOS `.tar.gz` archives, plus non-destructive `open` handling for macOS `.dmg` installers.
- Added `BuildApplyStartInfo` and `ShouldExitAfterLaunchingUpdate` and wired them into `MainWindowViewModel.InstallAppUpdateAsync`.

### Bug fixes and packaging hygiene
- Updated `CrashDoctorService` sidecar plugin log scanning to skip `BepInExService.IsBenignLogLine(line)` so benign profiler and updater migration lines no longer trigger crash alerts.
- Fixed `DatabaseDiffService.ToggleDbFileDisabled` to enforce a trailing directory-separator boundary (using `StringComparison.Ordinal` on Linux and `OrdinalIgnoreCase` on Windows/macOS), rejecting sibling-prefix paths such as `db_backup/`.
- Added `isProton` to `ModCatalogService.ResolveEffectiveDelivery` and passed `install.IsProton` so Proton installations on macOS never apply macOS overrides.
- Removed `.GetAwaiter().GetResult()` in `SaveGuardService.LoadManifestSync` by reading `snapshots.json` synchronously with `File.ReadAllText` and shared `FileOperations.JsonOptions`.
- Replaced hardcoded Windows backslashes in `BepInExService` diagnostic messages with `Path.Combine`.
- Updated `.github/workflows/release.yml` so `workflow_dispatch` reads `<Version>` from `FM27PatchGuard.App.csproj` instead of falling back to `1.0.0`, and synced `FM27PatchGuard.Tests.csproj` and the WinGet manifest version/URL to `1.3.0`.
- Expanded the xUnit suite from 97 to 108 tests covering fail-closed checksum verification, Unix apply script generation, traversal rejection, benign sidecar logs, DB sibling-prefix rejection, Proton delivery resolution, corrupt save manifest handling, and cross-platform diagnostic separators.

## v1.2.0 (2026-12-30)

### Linux and Steam Deck (Proton) support
- Added automatic Linux and SteamOS Steam library discovery across `~/.local/share/Steam`, `~/.steam/steam`, Flatpak Steam (`~/.var/app/com.valvesoftware.Steam/.local/share/Steam`), and `libraryfolders.vdf` (preserving POSIX paths and microSD libraries).
- Added shared `appmanifest_*.acf` Steam AppID resolution and Proton `compatdata/<appId>/pfx` prefix detection (with primary-Steam fallback for Steam Deck microSD libraries), wiring Proton prefix paths into `UserDataPath`, `CacheService`, `CrashDoctorService` (`Player.log`), `SkinInspectorService`, `CliCommandRunner`, and `MainWindowViewModel`.
- Updated `GameLauncherService` to launch Linux Steam/Proton installs via `xdg-open steam://rungameid/<appId>` instead of falling into macOS `open`.
- Updated `ProcessGuardService` to detect both `fm` and `fm.exe` processes with deduplicated PIDs.
- Ensured `ModCatalogService` consistently selects `win-x64` BepInEx 6 IL2CPP and Windows plugin archives for Proton installations.

### Proton WINEDLLOVERRIDES diagnostics
- Added `BepInExService.CheckProtonWinhttpOverride` to inspect Steam `userdata/*/config/localconfig.vdf` (`LaunchOptions` scoped to the game AppID) and Proton prefix `user.reg` (`DllOverrides`) for native `winhttp` overrides (`n,b` or `n`).
- Emits `BEPINEX_PROTON_MISSING_OVERRIDE` with the exact copyable Steam launch option (`WINEDLLOVERRIDES="winhttp=n,b" %command%`) when BepInEx 6 IL2CPP is installed under Linux/Proton without the override.
- Included `User data path`, `Proton prefix`, and issue fix hints in `DiagnosticsExporter` reports and CLI `status` output.

### Packaging, updater, and testing
- Added `ubuntu-latest` / `linux-x64` CI test and publish jobs plus `FM27PatchGuard-linux-x64.tar.gz` release archives with SHA-256 checksums.
- Updated `AppUpdateService` to select `FM27PatchGuard-linux-x64.tar.gz` on Linux and read the assembly version dynamically in both `AppUpdateService` User-Agent headers and `CliCommandRunner` (`--help`).
- Expanded the xUnit suite from 70 to 97 tests covering POSIX VDF parsing, microSD compatdata fallback, Proton cache/`Player.log` resolution, `localconfig.vdf` and `user.reg` override parsing, Linux `xdg-open` launch, Proton catalog selection, and CLI `status`.

## v1.1.0 (2026-12-22)

### UI and scrolling overhaul
- Redesigned the desktop shell as a calmer pitch-slate workbench with grouped sidebar navigation, solid filled icons, sub-tabs for dense views (`Plugins`, `Graphics & Data`, `Saves & Modpacks`, `Diagnostics`), toast feedback, inline 2-click confirmations, and a full-window drag-and-drop overlay.
- Calmed the palette and button hierarchy with tonal row actions, sentence-case section headings, aligned table headers, and plugin search plus an `Issues Only` filter chip.
- Auto-saved the `Console on launch` toggle, replaced repeated `"Click Measure"` text with `"-"`, and showed the selected save name above the save bind bar.
- Fixed `ScrollViewer` container wrapping and an Avalonia 11.2.3 `ScrollViewer.Padding` bottom-clipping quirk so Catalog, Patch Guard, Plugins, and Editor Data scroll cleanly to the last row.
- Fixed raw C# record `ToString()` leaks in ComboBoxes, top bar layout overlap at `1060x640`, and the `portraits_assets_all.bundle` underscore mnemonic bug.

### Xbox Game Pass saves
- Added `XboxWgsSaveScanner` to read Windows Gaming Services `containers.index` and container chunk layouts for Xbox Game Pass FM27 career saves (skipping non-career `profiles` containers).
- Listed `Xbox Cloud` and `Local` saves side by side in `Saves & Modpacks`, with uncompressed SHA-256 verified zip snapshots/restores (creating pre-restore backups before overwriting) and 1-click export to a local `.fm` file.
- Added an `Open Xbox Saves` folder shortcut when an Xbox Game Pass install is selected.

### Plugin log triage and quick fixes
- Filtered benign startup/profiler lines (`updater migration: NoUpdater` and Heffem Skin `] Perf :` entries) out of warning/error states in `BepInExService` and `CrashDoctorService`.
- Classified self-isolated UI widget circuit-breakers (such as `coupée après 3 erreurs` / `disabled after 3 errors`) as plain-English warnings instead of red errors.
- Added 1-click finding actions directly on `Overview` (`Disable Plugin`, `View Log`, `Dismiss`, `Remove version.dll`, `Fix Nesting`, `Open Catalog`, `Open Recovery`), persisted dismissed warnings per install, and added `Restore Dismissed Warnings` in `Diagnostics`.
- Added `ReadPluginLinesFromLogOutput` so the `Log` button works for every plugin even without a sidecar `.log` file, sharing `OpenPluginLogText` across `Plugins` and `Overview`.

### Testing and QA
- Added automated `--qa-capture` visual, overlap, and bottom-scroll verification.
- Added unit tests covering synthetic Xbox WGS containers, snapshot/restore round-trips, `.fm` export, smart log classification, `version.dll` removal, issue targets, and UI state (70 tests passing).

## v1.0.0

- Initial public release with remote and embedded curated mod catalog (23 entries), patch drift guard, SHA-256 verified vanilla backups, Real Names license fix support, BepInEx 6 plugin manager and Config Studio, graphics conflict auditor, editor data toggles, save snapshots, guided crash bisector, shareable `.patchguard.json` modpacks, watchers/system tray, and headless CLI.
