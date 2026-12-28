# Code Signing & Security Policy

## Free Code Signing

**CodexTray** is a free, open-source desktop utility for Windows 10/11 developed by **MagInIimo**.

- Source code is fully open in [`src/`](src/).
- No administrator privileges are required.
- CodexTray analyzes local session logs (`%USERPROFILE%\.codex\sessions`) on-device. Chat titles and observed token statistics are not uploaded by the monitoring feature.
- The update feature checks GitHub Releases and downloads updates. The continuation feature uses the installed Codex CLI to read account quota and submit user-configured prompts to selected Codex chats. It does not purchase or redeem credits; the credit toggle gates new dispatches but is not an account-wide spending cap.

## Verifying Releases

Every GitHub Release publishes the `SHA-256` checksum of `CodexTray.exe`. You can also build it locally in one command using the built-in Windows compiler (`csc.exe`, `.NET Framework 4.x`):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

## Contact / Maintainer

- GitHub: [@MagInIimo](https://github.com/MagInIimo)
- Repository: [MagInIimo/CodexTray](https://github.com/MagInIimo/CodexTray)
