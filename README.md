<p align="center">
  <b>English</b> · <a href="README.ru.md">Русский</a> · <a href="README.es.md">Español</a> · <a href="README.pt-BR.md">Português (Brasil)</a>
</p>

<h1 align="center">CodexTray</h1>
<p align="center"><b>Know your limits. Keep your chats moving.</b></p>
<p align="center">A lightweight native Windows companion for Codex Desktop.</p>
<p align="center"><b>v2.1.6</b> · Windows 10 / 11 (x64) · 7 languages · MIT</p>
<p align="center">
  <a href="https://github.com/MagInIimo/CodexTray/releases/download/v2.1.6/CodexTray.exe"><b>Download v2.1.6</b></a> · <a href="CHANGELOG.md">What's new</a> · <a href="https://github.com/MagInIimo/CodexTray/issues">Report an issue</a>
</p>
<p align="right"><sub>Developed by MagInIimo</sub></p>

<p align="center">
  <img src="docs/popup_en.png" alt="CodexTray Overview" width="350" />
  <img src="docs/popup_auto_en.png" alt="CodexTray Auto-continue" width="350" />
</p>
<p align="center"><sub>Overview &amp; Auto-continue — demonstration data</sub></p>

## What's new in 2.0

**v2.1.4:** Keep the widget visible throughout the Windows 11 keyboard layout switcher transition, including the initial switcher window and its subsequent transparent dismiss overlay.

<p align="center"><img src="docs/widget_stacked_uk.png" alt="Two-row Ukrainian widget; demonstration data" width="250" /></p>
<p align="center"><sub>Two-row Ukrainian widget; demonstration data</sub></p>

<p align="center"><img src="docs/widget_horizontal.png" alt="Horizontal widget with a fictional demo companion" width="330" /></p>
<p align="center"><sub>Horizontal widget with a fictional demo companion</sub></p>

### See the numbers that matter

- Overview displays remaining 5-hour quota, weekly **used** quota, reset times where available, and a refreshable account quota check separate from local log polling. Unavailable quotas are shown as a dash.
- Daily chat ranking shows each chat's share of **locally observed tokens since local midnight**; it is not a measurement of account quota or credit spend. Missing/deleted logs, other devices and model weighting can affect coverage.
- The selected Codex pet's name and artwork are shown when locally available. Choose your own local fallback picture for when the pet is disabled or unavailable; otherwise the standard Codex icon appears. Installed pet artwork is not bundled.

### Continue on your terms

- Choose one or several chats in a compact scrollable list. The recipient preview distinguishes ready, waiting and paused chats; the native panel smoothly resizes while staying anchored rather than jumping as the content changes.
- Choose **Shared** or **Per chat** prompts. Inactive drafts stay saved, and a one-shot prompt is consumed only after a matching delivery confirmation for its chat. The next message defaults to the localized continuation.
- Edit long prompts in an integrated resizable drawer that opens on the available side (or overlays the panel on narrow screens). It grows within screen bounds and scrolls, with a character count, Done and Cancel.
- **Continue now** skips the automatic reset delay, but still verifies quota and the selected chat. Existing composer text or attachments take priority when the selected chat and draft are positively verified; the configured fallback is used only when the composer is confirmed empty. Uncertain delivery pauses without blindly retrying.
- **Credits off by default.** Unknown quota or credit availability blocks new dispatches. When automation is enabled and included quota exhaustion is explicitly confirmed, CodexTray attempts to interrupt verified active turns in selected chats. It cannot guarantee zero spending or control other apps or the entire account.

<p align="center"><img src="docs/side_editor_en.png" alt="Resizable integrated prompt editor" width="780" /></p>
<p align="center"><sub>Integrated prompt editor — demonstration data</sub></p>

### A native widget that stays out of the way

- Three taskbar layouts (single row, two rows, compact), configurable style, labels, dark/light themes, fullscreen hiding, DPI handling and optional Windows autostart.
- The small widget displays remaining quota by default; change both percentages via **right-click → Widget percentages → Remaining / Used**.
- Seven UI languages: English, Russian, Ukrainian, Spanish, Brazilian Portuguese, German and French. The default continuation follows the selected language; automatic detection follows Windows.
- Compatible with [TempTray](https://github.com/MagInIimo/TempTray); built-in update checks and a master Auto-continue switch.

## Download

| Platform | Runtime | File | Size |
|---|---|---|---|
| Windows 10 / 11 (x64) | `.NET Framework 4.8` (built-in) | [CodexTray.exe v2.1.6](https://github.com/MagInIimo/CodexTray/releases/download/v2.1.6/CodexTray.exe) | ~487 KiB |

SHA-256: see the [release notes](https://github.com/MagInIimo/CodexTray/releases/tag/v2.1.6).

Run the EXE to install or update your per-user copy. No administrator rights are needed. All published versions are on the [Releases page](https://github.com/MagInIimo/CodexTray/releases).

## Requirements & safety

- Native Windows app, no additional dependencies beyond Windows and Codex Desktop; installed to `%LOCALAPPDATA%\Programs\CodexTray\`. Uninstall from Windows Installed Apps or via `--uninstall`.
- Monitoring reads local logs; it does not upload chat titles or token statistics. Automation uses the installed Codex CLI/local service and verifies destinations. If the daemon is unavailable, dispatch pauses; start it explicitly with `codex app-server daemon start`.
- A fresh verified account-level quota check may cover an unloaded thread only under narrowly checked same-profile conditions, with paid-credit balance explicitly zero. Other uncertain cases remain paused.
- CodexTray is an independent, open-source project, not an official OpenAI product. See the [binary and signing policy](CODE_SIGNING_POLICY.md).

## Build and test

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\run-offline.ps1
```

The offline checks exercise production source and synthetic fixtures without sending messages or consuming credits. See [CHANGELOG.md](CHANGELOG.md) for the full release history.

## Support & related projects

CodexTray is free and open-source. If it helps you, the optional [donation page](DONATE.md) supports development; donations unlock no features.

[TempTray](https://github.com/MagInIimo/TempTray) is a lightweight native CPU/GPU temperature widget for the Windows taskbar.

---

[MIT License](LICENSE) © 2026 MagInIimo.

## Diagnostic export

If auto-continuation does not work, right-click the widget and choose **Export diagnostic logs…**. Save the text file, review it and share it manually with the maintainer. The report includes bounded event codes, phase timings and the current quota/selection/profile metadata (unknown values stay unknown), but no message content, chat titles, account identifiers, tokens or full local paths. Nothing is uploaded automatically.
