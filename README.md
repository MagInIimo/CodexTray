<p align="center">
  <b>English</b> | <a href="README.ru.md">Русский</a> | <a href="README.es.md">Español</a> | <a href="README.pt-BR.md">Português (Brasil)</a>
</p>

# CodexTray

**A lightweight native rate-limit monitor and multi-chat auto-continue widget for OpenAI Codex Desktop on Windows 10 / 11.**

<p align="center">
  <img src="docs/demo.gif" alt="CodexTray demo" width="420" />
</p>

![CodexTray pill (single row)](docs/widget_horizontal.png)

![CodexTray pill (two rows)](docs/widget_stacked.png)

![CodexTray pill (compact)](docs/widget_compact.png)

![CodexTray panel (English)](docs/popup_en.png)

## What you will find

- **Live Codex limits from `~/.codex/sessions`.** 5-hour remaining `%`, color-coded progress bar, live history sparkline, exact local reset time + countdown, and weekly limit bar with reset date. Snaps straight to `0%` on fresh `usage_limit_exceeded` events.
- **Smart multi-chat auto-continue.** Pick one or multiple Codex chats via a clean 3-row scrollable checklist (scans the **60 most recent** session logs so subagents never hide regular chats, with smooth `Ideal` fonts, thin hover scrollbar, live status dots, and crisp vector open-in-Codex icons).
- **Master `ON / OFF` switch.** Turn all auto-continue actions off from the header toggle (or right-click menu) while keeping `5h / 7d` percentages and the chart live.
- **Safe Enter-first sending.** Handles existing drafts and screenshot cards cleanly without clicking the Voice Chat button, checks the session log to confirm the new turn actually started, restores your cursor, and minimizes Codex back. Optional `CLI queue` mode included.
- **3 native taskbar layouts.** *1 row*, *2 rows*, or *Mini (Compact)*, with hover tooltip cleanly **above** the pill.
- **Plays nicely with `TempTray`.** Shares a zero-overlap dock anchor protocol with [`TempTray`](https://github.com/MagInIimo/TempTray), supports custom tray offset (`GapPx`), custom pill backgrounds/opacity/border, and automatic Dark/Light theme switching.
- **Stays out of your way.** Hides instantaneously in fullscreen games and videos (`Win` / Start / Search stay instant), stays open during `Win+Shift+S` and screenshot overlays, handles DPI changes and `explorer.exe` restarts cleanly.
- **Extras included.** Update check pill (`↑ Update`), **♥ Support project** dialog with one-click wallet copy, and `HKCU\Run` startup toggle.

## Download

| Platform | Runtime | File | Size |
|---|---|---|---|
| Windows 10 / 11 (x64) | `.NET Framework 4.8` (built-in) | [CodexTray.exe](https://github.com/MagInIimo/CodexTray/releases/download/v1.0.11/CodexTray.exe) | ~196 KB |

Version **1.0.11**, see the [changelog](CHANGELOG.md). Run **`CodexTray.exe`** — no administrator rights required; re-running updates your installed copy automatically. All versions are on the [releases page](https://github.com/MagInIimo/CodexTray/releases).

## Good to know

- No external dependencies and no admin rights required. Installs per-user to `%LOCALAPPDATA%\Programs\CodexTray\` with a Start Menu shortcut and Windows Installed Apps uninstall entry (`--uninstall`).
- English and Russian are included (auto-detected from Windows). Switch anytime via **right-click → Language**.
- The composer input box is detected automatically on any screen resolution or DPI.
- Reading logs is streaming and read-only; no credentials (`auth.json`) are sent anywhere.
- Built with the built-in Windows compiler: `powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1`.
- Policy on binaries and code signing: [`CODE_SIGNING_POLICY.md`](CODE_SIGNING_POLICY.md).

Found a bug? [Open an issue](https://github.com/MagInIimo/CodexTray/issues) and mention your Windows version.

## Support the project

CodexTray is free and open-source. If you enjoy it, you can say thanks with any wallet from the **[donation page](DONATE.md)** (or click **♥** inside the panel). Donations unlock nothing in the app.

## Related projects

- **[TempTray](https://github.com/MagInIimo/TempTray)** — lightweight native CPU & GPU temperature monitor widget for the Windows 10/11 taskbar (Intel, AMD, NVIDIA, Intel Arc).

---

[MIT License](LICENSE) © 2026 MagInIimo.
