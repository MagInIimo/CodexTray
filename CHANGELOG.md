# Changelog

All notable changes to **CodexTray** from `v1.0.0` onward. Downloads are available on the [releases page](https://github.com/MagInIimo/CodexTray/releases).

## v1.0.13 — 2026-12-28

- **One-click in-app auto-update:** clicking **`↑ Update`** now downloads the latest `CodexTray.exe` straight inside the app (with live `↓ %` progress), verifies `MZ` header, `ProductName`, and version, atomically replaces the running executable, and restarts automatically — without opening GitHub in a browser.
- **Automatic background update checks:** checks GitHub Releases not only at startup, but also every **30 minutes** in the background and quietly on popup open (if no update has been found yet and at least 10 minutes passed since the last check).

## v1.0.12 — 2026-12-28

- **Automatic Codex folder discovery:** checks `CODEX_HOME` (`Process / User / Machine`), `%USERPROFILE%\.codex`, and if no logs are found, scans all fixed drives for moved/portable layouts including `E:\Codex\home`, `E:\Codex\home\.codex`, `E:\.codex`, `E:\*\.codex`, and `E:\Users\*\.codex`.
- **Manual folder picker:** added a **Choose Codex folder…** button directly in the empty chat list and a **Codex folder → Choose manually… / Auto-detect** menu item in the right-click menu. Selecting a parent folder like `E:\Codex` automatically resolves nested `home` / `.codex` directories and isolates the chosen folder from stale default logs.
- **Broader log parsing:** reads `archived_sessions` alongside `sessions`, matches all `*.jsonl` files (not only `rollout-*.jsonl`), accepts `rate_limits` even without a `timestamp` field (falls back to file write time), and shows chats even when `session_index.jsonl` is missing (uses the first user message or project name + date).
- **Honest empty status UI:** displays `No data` / `No logs` (instead of placeholder `Plus plan` / green `Codex • Live`) when no Codex logs exist yet, with a clear reason in both the popup and tooltip.

## v1.0.11 — 2026-12-27

- **Tooltip above the pill:** hovering the taskbar widget now opens the tooltip cleanly above it (`PlacementMode.Top`, `-6 px` offset, `450 ms` delay) with smooth `Ideal` text, matching TempTray.
- **Cleaner header:** removed the `RU / EN` button from the popup header; language switching remains in the right-click menu (`Language → Auto / Русский / English`).
- **Smooth, readable typography:** restored `TextFormattingMode.Ideal` across the popup (fixing pixelated small text introduced in `v1.0.10`) and enlarged chat row titles/subtitles, toggle chips, inputs, chart headers and status line.
- **Chat list & scrollbar:** raised recent rollout scan from `16` to `60` files so subagents no longer hide regular chats, refined the thin scrollbar with subtle track & hover thumb, and set exact `44 px` card height / `140 px` list height for 3 clean full cards with no clipped sliver.
- **New open-in-Codex icon:** replaced the `↗` text arrow with a crisp `24×24` vector external-link button with accent hover highlight.

## v1.0.10 — 2026-12-27

- Switched popup text rendering to `TextFormattingMode.Display` (later reverted in `v1.0.11` for smoother small-text clarity) while keeping `Ideal` on the Autostart label.

## v1.0.9 — 2026-12-27

- Reverted `GWLP_HWNDPARENT = Shell_TrayWnd` (which let pills appear over fullscreen YouTube in Firefox).
- Restored `HWND_TOPMOST` with instant `0 ms` hide/show, Explorer taskbar WinEvent hooks, and strict taskbar Z-order guards.

## v1.0.8 — 2026-12-27

- Aligned the popup panel directly above the `CodexTray` pill.
- Renamed popup window title to `CodexTray — Limits Panel` so it never collides with the taskbar pill handle.
- Kept the popup open during `Win+Shift+S` and common screenshot overlays (`ScreenClippingHost`, `SnippingTool`, `ShareX`, `Lightshot`, `Greenshot`, `Flameshot`).

## v1.0.7 — 2026-12-27

- Added shared dock anchor protocol with `TempTray v1.0.3+` (`TempTray_DockLeftPx`, `TempTray_DockTrayLeftPx`, `TempTray_DockUpdated_v1`) to eliminate overlap even when hidden or when tray icons shift.
- Added `SearchApp.exe` / `XamlExplorerHostIslandWindow` handling.

## v1.0.6 — 2026-12-27

- Eliminated fullscreen-exit flicker by resolving hidden `TempTray` anchors, moving/resizing while hidden before showing, and disabling DWM transitions.

## v1.0.5 — 2026-12-27

- Instant taskbar show/hide response when pressing `Win` or opening Start/Search overlays, plus `MINIMIZESTART/END` hook and position sync burst.

## v1.0.4 — 2026-12-27

- Added clickable master **`ON / OFF`** pill toggle in the auto-continue header (and RMB menu): turns off all auto-continue actions while keeping `5h / 7d` percentages and the chart live.

## v1.0.3 — 2026-12-27

- Snapped remaining 5h quota directly to `0%` when a fresh `usage_limit_exceeded` event arrives in the current window right after `99%` without a final `100%` `rate_limits` record.

## v1.0.2 — 2026-12-27

- Aligned `Stacked` and `Compact` row height, spacing, `3×10` color bars, fonts (`10.0 / 12.0`), and `ClearType` rendering pixel-for-pixel with `TempTray`.

## v1.0.1 — 2026-12-27

- Switched draft sending to safe **Enter-first** inside the composer text row (supports tall cards with screenshots up to `460 px`, waits for rollout confirmation, and never clicks the bottom-right Voice Chat button).

## v1.0.0 — 2026-12-27

- Initial stable release: Fluent popup panel matching `TempTray`, right-click Fluent context menu with submenus, constant-border edge hit-testing, dark rounded control tooltips, reliable `↑ Update` release link, per-user installer (`%LOCALAPPDATA%\Programs\CodexTray\`, Start Menu shortcut, Windows uninstaller via `--uninstall`), `SentHistory` window safety, and zero-flash popup first-open.
