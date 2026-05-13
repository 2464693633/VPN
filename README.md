# ProxyManager

Windows WPF proxy manager built from `开发计划.md`.

## Runtime Notes

- The application targets .NET 8 and uses Prism.DryIoc 9.
- `ProxyManager.App` requests administrator privileges through `app.manifest`.
- sing-box must be v1.10.x and placed at `tools/sing-box/sing-box.exe` before starting the tunnel.
- Wintun should be distributed next to sing-box as required by sing-box TUN mode.
- The first real TUN start can trigger UAC and driver prompts. Windows Defender may also warn on unsigned bundled binaries.

## Implemented Safety Rules

- sing-box config uses v1.10 `address` arrays for TUN.
- JSON output uses snake_case and omits null values.
- DNS config is always emitted to avoid DNS leakage.
- sing-box is started under a Windows Job Object with `KILL_ON_JOB_CLOSE`.
- stdout and stderr are read asynchronously.
- Proxy passwords are encrypted with DPAPI CurrentUser and Base64 encoded.
- Route rules are emitted in ascending `Priority`; `process_name` values are lowercased.
- Clash API is forced to `127.0.0.1` and uses Bearer authentication.
- `/traffic` is consumed as a WebSocket.
- Autostart uses `schtasks.exe` / Task Scheduler rather than `HKCU\Run`.

## Release Build

Create a portable release package:

```powershell
.\scripts\package-portable.ps1
```

The script publishes `ProxyManager.App` in Release mode for `win-x64`, verifies that `sing-box.exe` and `wintun.dll` are present, creates a portable zip under `artifacts/packages/`, and writes `checksums.txt` with a SHA256 hash.

Use `-SelfContained` when a build should include the .NET runtime:

```powershell
.\scripts\package-portable.ps1 -SelfContained
```

Create an Inno Setup installer:

```powershell
.\scripts\package-installer.ps1
```

The installer script publishes `ProxyManager.App` to `Output\publish`, includes `sing-box.exe` and `wintun.dll`, writes the installer to `Output\Installer`, and appends its SHA256 hash to `Output\Installer\checksums.txt`.

If Inno Setup is installed in a non-default location, pass the compiler path explicitly:

```powershell
.\scripts\package-installer.ps1 -InnoSetupCompiler "C:\Path\To\ISCC.exe"
```
