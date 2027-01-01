# Privacy Policy for FM27 PatchGuard

Last updated: 2027-01-01

FM27 PatchGuard is developed and maintained by Christo Bosch (`Booyaka101`).

## Summary

FM27 PatchGuard does not collect, sell, or transmit telemetry, analytics, usage metrics, or crash reports. It has no user accounts, no advertising, and no backend server. All state, backups, snapshots, and diagnostic reports remain strictly on your device unless you choose to share a file yourself.

## Local Data Storage

PatchGuard stores its own working data locally in your OS application data directory:

- Windows: `%APPDATA%\FM27PatchGuard`
- Linux: `$XDG_CONFIG_HOME/FM27PatchGuard` (typically `~/.config/FM27PatchGuard`)
- macOS: `~/Library/Application Support/FM27PatchGuard`

This directory contains:

- `state.json`: discovered install fingerprints, enabled/disabled tracking, profiles, and app preferences.
- `backups/`: SHA-256 verified backups of vanilla game files before edits.
- `save-snapshots/`: local Football Manager 27 save snapshots created by Save Guard.
- `cache/`: cached remote catalog metadata (30-minute TTL) and release metadata.
- `downloads/`: mod archives downloaded when you install an item from the catalog.
- `updates/`: staged PatchGuard update installers downloaded when you run an update.

PatchGuard also reads and modifies local Football Manager 27 game directories, BepInEx configs/logs, graphics packs, editor data, and local or Xbox Game Pass WGS save files solely on your machine to provide mod management, patch drift detection, and recovery.

To remove all locally stored PatchGuard data, uninstall the application and delete the directory above.

## Network Requests

PatchGuard only makes read-only HTTP `GET` requests (never `POST` or `PUT` uploads), sent with the header `User-Agent: FM27PatchGuard/<version>`:

- **App update checks**: `https://api.github.com/repos/Booyaka101/fm27-patchguard/releases/latest`, plus downloading the release asset and `SHA256SUMS.txt` when you update.
- **Curated mod catalog**: `https://raw.githubusercontent.com/Booyaka101/fm27-patchguard/main/catalog/catalog.json` (falls back to the built-in catalog when offline).
- **Catalog version checks and downloads**: `https://api.github.com/repos/<owner>/<repo>/releases?per_page=3`, `https://builds.bepinex.dev/projects/bepinex_be`, and the download URLs of mods you explicitly install.

Like any HTTP request, GitHub and BepInEx CI servers receive standard connection metadata (such as your IP address and `User-Agent` string) and handle it under their own privacy policies:

- GitHub Privacy Statement: https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement
- BepInEx builds host: https://builds.bepinex.dev/

## Diagnostic Reports

When you run `export-report` (or export a report from the UI), PatchGuard writes a local Markdown report to a path you select. Before writing the file, `DiagnosticsExporter` replaces your user profile path with `<USER_HOME>` and your OS username with `<USER>`. PatchGuard does not upload diagnostic reports anywhere; you decide whether to share them (for example, when filing a bug report).

## Note on README Charts

The chart in the repository README is a static breakdown of the curated mod catalog generated in GitHub Actions from repository metadata. It is not collected from user installations.

## Changes and Contact

Updates to this policy are committed directly to this file in the repository. If you have questions about privacy or data handling, open an issue at https://github.com/Booyaka101/fm27-patchguard/issues or email `cbosch101@gmail.com`.
