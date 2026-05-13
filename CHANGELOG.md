# Changelog

## 0.1.0-alpha.1 - Unreleased

### Added

- WPF Prism shell with Dashboard, proxy server, rule, and settings modules.
- sing-box v1.10 TUN config generation with DNS, route rules, Clash API, and DPAPI password protection.
- sing-box lifecycle management with Windows Job Object binding.
- Dashboard status, traffic, active connection details, and recent logs.
- Save-time config application with validation, last-good config backup, and partial recovery.
- System tray support with start, stop, mode switching, restore window, and exit.
- First-run guard that blocks startup until at least one enabled proxy server exists.
- Portable release packaging script with SHA256 checksums.
- Inno Setup installer script and packaging wrapper with SHA256 checksums.

### Known Gaps

- No code signing yet.
- No full first-run wizard yet.
- No automated end-to-end test for real TUN routing yet.
