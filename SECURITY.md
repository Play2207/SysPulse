# Security Policy

## Built-In Defenses

SysPulse is designed as an offline-first, read-only local hardware monitor with the following protections:

- **DLL Search-Order Hijacking Protection:** All native P/Invoke imports in `NativeWin32` are pinned with `[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]`, preventing untrusted DLLs in `Downloads` or the working folder from being loaded instead of `C:\Windows\System32\`.
- **HTML & XSS Prevention:** Exported HTML health reports apply `WebUtility.HtmlEncode` to all device/firmware/sensor strings and enforce a strict Content-Security-Policy (`default-src 'none'; style-src 'unsafe-inline';`).
- **CSV Formula Injection Protection:** Exported CSV files and continuous session logs escape quotes/newlines and neutralize leading formula characters (`=`, `+`, `-`, `@`, `\t`).
- **Bounds-Checked Native Buffers:** Unmanaged buffers for `WlanQueryInterface`, `IOCTL_STORAGE_QUERY_PROPERTY` (NVMe SMART), `SetupDiGetDeviceInterfaceDetail`, and PDH counter arrays validate returned byte lengths and cap maximum allocations (`16 MB` PDH limit).
- **Safe Local Config & History:** `settings.json` and `history.json` reject reparse points/symlinks and files larger than `2 MB`, use atomic replacement writes for settings, and clamp polling intervals and alert thresholds to safe ranges.
- **No Telemetry / No Network Exfiltration:** SysPulse never phones home or sends system data off your PC. Optional gateway ping only probes your local default gateway IP.
- **Least-Privilege CI & Checksums:** Release builds generate `SHA256SUMS.txt` so users can verify binary integrity, and GitHub Actions restricts `contents: write` exclusively to tag release jobs.

## Reporting a Vulnerability

If you discover a security issue in SysPulse, please open a private security advisory on GitHub (under **Security → Advisories → Report a vulnerability**) rather than posting exploit details in a public issue.
