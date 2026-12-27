<p align="center">
  <b>English</b> | <a href="README.ru.md">Русский</a> | <a href="README.es.md">Español</a> | <a href="README.pt-BR.md">Português (Brasil)</a>
</p>

# CodexTray

Lightweight native **5-hour / weekly rate-limit monitor & auto-continue widget** for **OpenAI Codex Desktop** on **Windows 10 / 11**, styled to match Fluent Design.

<p align="center">
  <img src="docs/demo.gif" alt="CodexTray demo" width="420" />
</p>

![CodexTray pill (single row)](docs/widget_horizontal.png)

![CodexTray pill (two rows)](docs/widget_stacked.png)

![CodexTray pill (compact)](docs/widget_compact.png)

![CodexTray panel (English)](docs/popup_en.png)

## Features

- **Live Codex usage limits** (read directly from `~/.codex/sessions`):
  - **5-hour limit:** remaining `%`, color-coded progress bar, live history sparkline, and exact local reset time + countdown.
  - **Weekly limit:** remaining `%`, progress bar, and reset date/time.
  - Snaps 5h remaining straight to `0%` on fresh `usage_limit_exceeded` events.
- **Smart multi-chat auto-continue:**
  - Master **`ON / OFF`** pill toggle in the header (and RMB menu): disables all auto-continue actions while keeping `5h / 7d` limits and the chart live.
  - Scans the **60 most recent** session logs (so subagents don't crowd out real chats), hiding subagents and `Guardian review`.
  - Clean 3-row scrollable chat list with thin hover scrollbar, smooth `Ideal` text rendering, checkboxes, live status dots, and crisp vector open-in-Codex icons.
  - Safe **Enter-first** sending: handles existing drafts and screenshot cards cleanly without clicking the Voice Chat button, verifies a new turn started in the log, and restores cursor/minimizes Codex back.
  - Optional **CLI queue** mode (`codex.exe queue --thread <id> --resume`) without touching the mouse.
- **Native Windows 10 / 11 taskbar experience:**
  - **3 pill layouts:** *1 row*, *2 rows*, *Mini (Compact)* — with hover tooltip cleanly **above** the pill.
  - **Tray docking + `TempTray` sync:** adjusts offset from the tray (`GapPx`) and stays docked cleanly beside [`TempTray`](https://github.com/MagInIimo/TempTray) via a shared anchor protocol with zero overlap.
  - Customizable pill background (*Transparent*, *Subtle glass*, *Dark*, *Light*, *Custom color + opacity + thin border*).
  - Auto-switches Dark/Light theme, hides instantaneously in fullscreen games/videos (`Win` / Start / Search stay fast), stays open during `Win+Shift+S` and screenshot overlays, handles DPI changes and `explorer.exe` restarts cleanly.
  - Standalone ~196 KB `.exe` on `.NET Framework 4.8`, zero dependencies, streaming log reader (skips huge base64 lines in raw bytes).
- **Extras:**
  - **English / Russian** UI (auto-detected from Windows, switched via the **right-click menu → Language**).
  - **GitHub update checker** (compact `↑ Update` pill in the header opening the latest release page).
  - **Support project** dialog (`♥`) with one-click copy for wallet addresses.
  - **Per-user installer & autostart:** installs to `%LOCALAPPDATA%\Programs\CodexTray\` without admin rights, adds a Start Menu shortcut and Windows Installed Apps uninstall entry (`--uninstall`), and toggles `HKCU\Run` startup cleanly.

## Installation

1. Download **`CodexTray.exe`** from [Releases](https://github.com/MagInIimo/CodexTray/releases/latest).
2. Run **`CodexTray.exe`** (no administrator rights required; re-running updates your installed copy automatically).
3. Left-click the taskbar pill to choose chat(s) and adjust your message or delay (composer box is detected automatically on any screen/DPI).

## Build from source

Only built-in Windows `csc.exe` (`.NET Framework 4.x`, 64-bit) is required:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

## Support the project

If you find **CodexTray** useful, you can support development via any of the wallets below:

<details>
<summary><b>Show wallet addresses (BTC, ETH, GRAM/TON, SOL, TRC-20)</b></summary>

### Bitcoin (BTC)
```text
bc1qmgm8kumzesyp3uvzs00x2l7dkx37gxncxg6aeq
```
```text
bc1quz3akscxttvq22u3kg60hqcq4d6up99j3r2s2j
```

### Ethereum (ETH)
```text
0xD944B27A340786b107B3190E6A5C6232fE4fdF1D
```
```text
0xfE0A8163Eb49a7d173b3C9C5bC46e28B3A95aF58
```

### GRAM (TON)
```text
UQDz4pObm1jmI5KPgOYDckno1jt5KH4X50wHNiEKCtPIB8iW
```
```text
UQDTC2KAZc65Nm2P_50RQ7AYHvhWAYZ6tjaFlkzUyJ0YIFW-
```
```text
UQCGVX9IpbBsunHZoy0jlcliB4MZd9_8XCiLGa70vJIsxxRk
```

### Solana (SOL)
```text
7ng6DzVquxZdhx4zDfDAM17EwQbH6FEYV8YopbLHUuEz
```
```text
CZvKBoecfKfULZP3Bi7s8B7hdTtxUyQ77qWkBhhJJhHh
```

### Tron (TRC-20)
```text
TDuMsoWon25xuW3RCWiJfFkGNfSap4nHaZ
```
```text
TTcnfCQeyjVe27YAEVwDWAVAtaYjSAssbw
```

</details>

*(Also accessible inside the app: LMB → **♥** button in the panel header.)*

## Related projects

- **[TempTray](https://github.com/MagInIimo/TempTray)** — lightweight native CPU & GPU temperature monitor widget for the Windows 10/11 taskbar (Intel, AMD, NVIDIA, Intel Arc).

## License

- Source code: [MIT License](LICENSE) © 2026 MagInIimo.
- Security & code signing policy: [`CODE_SIGNING_POLICY.md`](CODE_SIGNING_POLICY.md).
