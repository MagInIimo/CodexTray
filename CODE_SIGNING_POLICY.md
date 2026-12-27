# Code Signing & Security Policy

## Free Code Signing

**CodexTray** is a free, open-source desktop utility for Windows 10/11 developed by **MagInIimo**.

- Source code is fully open in [`src/`](src/).
- No administrator privileges are required.
- CodexTray reads local session logs (`%USERPROFILE%\.codex\sessions`) strictly on-device and never uploads conversation contents, tokens, or personal data anywhere.
- Network access is limited to checking `https://github.com/MagInIimo/CodexTray/releases/latest` (HEAD request) for new release notifications.

## Verifying Releases

Every GitHub Release publishes the `SHA-256` checksum of `CodexTray.exe`. You can also build it locally in one command using the built-in Windows compiler (`csc.exe`, `.NET Framework 4.x`):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

## Contact / Maintainer

- GitHub: [@MagInIimo](https://github.com/MagInIimo)
- Repository: [MagInIimo/CodexTray](https://github.com/MagInIimo/CodexTray)
