# Changelog

All notable changes to **CodexTray** from `v1.0.0` onward. Downloads are available on the [releases page](https://github.com/MagInIimo/CodexTray/releases).

## v2.1.10

- Discover recent interactive chats before applying the 20-chat display cap. CLI runs and subagents no longer displace normal chats; selected older interactive chats remain visible. Keep the existing 60-file quota/usage telemetry lane and confirmed-deletion safeguards.

## v2.1.9

- Automatically clear obsolete selected chat IDs after a complete rollout scan and successful read-only checks of the local state databases confirm they no longer exist. A capped recent list, unavailable database or partial scan cannot remove a selection. Preserve per-chat text and receipt history.

## v2.1.8

- Retain the last complete live quota-window observation for up to 120 seconds on the same Codex profile when a transient stdio read fails during rollover. It is reset evidence only; stale/unknown permission cannot authorize a send, and the fresh quota, delay, exact chat and receipt checks remain in force.
- Show a waiting status instead of “Ready to send” when the verified reset has not yet passed the configured send buffer or eligibility checks. Add explicit quota gate and reset timestamps to the voluntary diagnostic report, with no change to its privacy safeguards.

## v2.1.7

- Add a localized **Export diagnostic logs** action to the tray context menu. Export bounded, privacy-safe diagnostics, selected-chat state and decision reasons, and dispatch phase timings; no conversation titles, messages, credentials, raw configuration, or local folder names. Nothing is uploaded automatically.
- Record blocked and attempted continuation checks without changing the existing send safeguards.

## v2.1.6

- Support the updated desktop composer layout with a separate editor frame and sibling primary action. Keep exact chat, unique editor, action, attachment, quota and receipt safeguards; never send an ambiguous draft.

## v2.1.5

- Center button text and icons without the previous one-DIP upward offset; button dimensions and existing hover actions remain unchanged.

## v2.1.4

- Handle the initial Explorer keyboard-layout switcher window as well as its subsequent dismiss overlay. Both exact system window identities preserve the widget state throughout the switcher transition, including mixed taskbar samples.

## v2.1.3

- Fix the Windows 11 keyboard layout switcher when Explorer's invisible dismiss overlay covers the entire taskbar while an unrelated app retains keyboard focus. Preserve prior widget visibility only for verified coverage by the actual system overlay and taskbar.

## v2.1.2

- Keep the tray widget visible when Windows 11 opens the keyboard layout selector on a visible taskbar. Preserve regular fullscreen and taskbar auto-hide behavior.

## v2.0.9 — 2026-12-28

- Fix D01 for relocated, auto-discovered Codex homes (for example on E:). Resolve the actual selected session's nearest home identically to queue and credit checks; read its state database instead of hard-coding the C: user directory.
- Compare native volume/file identities so different path aliases or junctions to the same database are not mistaken for distinct profiles. If multiple distinct known databases exist, require a real exact-thread route transition before submitting; when the route is already matched and ambiguous, ask to open another chat first. Unknown routes, draft metadata and receipt safeguards remain fail-closed.
- Validation: 715 offline assertions, native popup geometry, native file-identity/junction check and independent review. Actual relocated desktop sending requires live retest; no live user prompts were submitted by the test harness.

## v2.0.8 — 2026-12-28

- Identify the actual official OpenAI.Codex Windows package and unique native window without depending on its localized title. For the already-open exact selected composer, two consistent verified observations now avoid unnecessary maximize/restore operations.
- Improve compatibility with older Windows SQLite builds by proving that all relevant stored-draft maps are absent or exactly empty when JSON functions are unavailable. Any nonempty/unknown retained data blocks the configured fallback; verified native Send can still deliver existing drafts. Keep the known Desktop home and exact nearest session ancestor checks.
- Put the exact failure reason first, wrap the status text and retain the full tooltip; use non-sensitive diagnostic stage codes for missing/incompatible state. No unknown button is invoked, no content is copied, and all prior quota and receipt safeguards remain.
- Validation: 713 offline assertions, native window checks, and read-only live verification of a unique official window plus successful database metadata read. No user messages submitted in tests. Original affected computer requires live retest.

## v2.0.7 — 2026-12-28

- Recognize the Ukrainian empty Codex composer and additional localized labels. With an unknown primary label, allow only the exact-thread queue path when the editor value and its single empty structural marker are positively verified, no stored draft, attachment or upload is detected, and the task is not running. Unknown and busy controls are never invoked.
- Preserve existing text/attachments and the known native Send path. Add structural and localized attachment guards, including German/French, and recheck spending permission immediately before queuing.
- Continuous mode (turn off Only on limit) schedules each proven completed turn, independently of the reset window, and does not replay the same completion, any pending receipt, a manually aborted turn, or a more recent user submission. New installations default to continuous mode with zero selected chats; existing saved settings are unchanged.
- Validation: 707 offline assertions plus native window anchor/scroll checks. No live user prompts were submitted in these tests. The reported Ukrainian desktop needs a live retest on that actual machine.

## v2.0.6 — 2026-12-28

- Reserve an explicit gap between localized labels and percentages in the two-row widget, including long labels and 100%. Keep percentage values right-aligned and preserve the compact layout's natural width.
- Use the existing Ukrainian localized week abbreviation, instead of the Russian abbreviation.
- Validation: 662 offline assertions, including actual WPF geometry for all seven languages at 0%, 32%/68% and 100%. Rendered a Ukrainian demonstration at 100%/32%. Installed locally with settings unchanged; the next real quota reset remains scheduled for verification.

## v2.0.5 - 2026-12-28

- Show the available local Codex companion or user-selected fallback portrait in the horizontal taskbar pill, keeping its icon footprint fixed. Use the standard Codex glyph when neither is available. The visible portrait refreshes when the selection or fallback changes; no installed pet artwork is distributed.
- Make the manual folder picker an explicitly owned modal dialog that remains available after closing the context menu. Accept the Codex home, its `sessions` directory, or a home containing `.codex`; report invalid paths and preserve the previous setting on cancellation or failure.
- Serialize left/right click transitions so a pending stale context menu cannot compete with the overview. Defer automation preflight while folder settings are open without interrupting an already started turn.
- Validation: 554 offline assertions, native anchored window checks and a local render of the real selected companion in the 16×16 pill slot. Manual native folder interaction and the newly installed build's next real reset are not independently replayed in the test harness. The real auto-continuation confirmation in v2.0.4 remains documented below.

## v2.0.4 — 2026-12-28

- Recover the original primary quota reset from a time-only usage-limit reply only when the exact stopped turn is corroborated by near-completion typed Codex quota windows. Separate quota buckets and later readings cannot replace that historical identity. Unknown, stale, ambiguous or denied permission remains fail-closed.
- Recognize a single whitespace padding character only inside the exact verified empty ProseMirror structure. A real draft, attachment, pending operation or unverified control remains protected; the voice action is never invoked as Send.
- Exact selected chat/active composer and queue identity, instead of unrelated mouse focus, determine readiness. Native window restoration remains best-effort and does not override user interaction.
- Validation: 540 offline assertions, native window animation/scroll checks and a real post-reset auto-continuation after the updated widget started. Exactly one new request and confirmed receipt, credits disabled; no manual submission. Future reset scenarios and app layout changes may still require verification.

## v2.0.3 — 2026-12-28

- Recognize the native voice placeholder as a positively verified empty composer without invoking the voice action. Continue to require the exact selected chat, a blank provider value and empty editor structure, no stored draft or unknown attachment, and permission to use ordinary quota.
- Wait briefly for the native composer/attachment send state to stabilize; an enabled native Send submits only the existing draft, while pending or unverified content is left intact. Known small toolbar glyphs no longer block a verified empty field.
- Prevent automatic replay of a previously confirmed identical limit completion across a later reset window, while allowing a new completion and preserving explicit manual behavior.
- Validation: 515 offline assertions. Installed locally and verified version/settings; end-to-end auto-send after the next genuine quota reset remains to be confirmed.
## v2.0.2 — 2026-12-28

- Smooth native height transition between the Overview and Auto-continue tabs in both directions. The anchored window edge stays fixed, and rapid tab changes retarget the animation without a jump.
- Suppress transient scrollbar flicker during the animation; genuinely overflowing content remains scrollable.

## v2.0.1 — 2026-12-28

- Smooth anchored native panel resizing as content changes, avoiding abrupt movement of the existing controls.
- Optional user-selected local fallback picture for the companion area when no Codex pet is active or available. If no usable picture is configured, the standard Codex icon remains. Installed pet artwork is neither copied nor bundled.
- Allow up to 25 seconds to open a closed Codex window for the selected chat. When safe, minimize a newly opened window afterwards rather than terminating a running task; existing windows retain their original placement.
- Validation: 480 offline assertions and six native window geometry assertions (including rapid re-selection). Run `tests/run-native.ps1` to exercise synthetic invisible HWND resizing on Windows without using real chat data.

## v2.0.0 — 2026-12-28

### New interface

- Overview and Auto-continue tabs, compact two-mode prompt preview, animated selected-recipient list and integrated resizable side drawer. The drawer uses the available side or an overlay on narrow screens, bounded automatic growth, internal scrolling, character count and Done/Cancel.
- Overview displays remaining 5-hour quota and weekly **used** quota. Missing primary/secondary data is shown independently as a dash; account-quota checking is periodic and separate from local log polling. The taskbar widget defaults to remaining quota, with a context-menu option to display used quota in both windows.
- Replaced the history graph with the daily chat ranking: share of locally observed tokens since local midnight, not quota or credit spend. Explicitly marks incomplete coverage; model weighting, deleted logs and other devices may be missing.
- Display the selected local Codex pet's name and installed artwork where available, with a standard icon fallback. No pet artwork is redistributed.
- Seven UI languages: English, Russian, Ukrainian, Spanish, Brazilian Portuguese, German and French; Windows auto-detection and language-aware default continuation.

### Message automation

- Explicit Shared / Per chat modes with independent stored drafts. The recipient preview distinguishes ready, waiting and paused chats; inactive drafts remain saved but are not dispatched.
- One-shot text is consumed only after a matching confirmed receipt for its own chat. Long prompts are preserved and oversized Windows command lines are rejected instead of truncating the message.
- Verified selected-chat composer handling prioritizes existing text and attachments. A configured fallback is used only when the selected chat and its empty composer are positively verified. Uncertain route, composer state or delivery pauses rather than sending or blindly retrying.
- Manual Continue skips the automatic reset delay while retaining quota and destination checks. Recovered quota states no longer show an obsolete reset wait.
- Updated composer discovery for current Codex Work and docked layouts, including focused editors and native accessibility confirmation of the active sidebar row. Mouse movement alone no longer cancels selected-chat dispatch; exact route, destination and composer checks remain mandatory. Current and legacy rollout receipt formats are supported.
- UUID-addressed fallback requires a running local Codex daemon; unavailable service pauses without consuming a draft. Start it explicitly using `codex app-server daemon start`.

### Quota and credit protection

- Optional use of credits, off by default. Unknown included quota or permitted credits blocks new dispatches. When automation is enabled and included quota exhaustion is explicitly confirmed, interruption of verified active turns in selected chats is attempted. Best effort, not an account-wide or other-app spending cap.
- A narrowly verified OpenAI thread in the same profile may use fresh ordinary account quota when the targeted query explicitly reports an unloaded thread and the paid balance is confirmed zero. Other failures remain blocked.

### Validation

- Added offline tests for quota handling, prompt persistence, receipt matching, transport policy, localization, local usage and companion discovery, and UI animation behavior. Run `tests/run-offline.ps1` to exercise synthetic fixtures without external message dispatch. This build passed 461 assertions; a real selected-chat existing-draft submission and its receipt were also confirmed. Live interruption remains best effort.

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
