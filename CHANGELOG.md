# Changelog

All notable changes to FM27 PatchGuard are documented here.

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
