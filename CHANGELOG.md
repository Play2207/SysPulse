# Changelog

## v1.0.0 — 2026-12-12

### Added
- Native Windows WPF desktop interface with dark titlebar and multi-tab navigation (`Overview`, `All Sensors`, `CPU & GPU`, `Processes`, `Battery & Power`, `Storage & SSD`, `Network & Wi-Fi`, `Alerts & Logs`, `System Summary`).
- Native **ARM64** (`0xAA64`) and **x64** (`0x8664`) standalone `.exe` builds targeting built-in .NET Framework 4.x (no external runtime installer required).
- Direct **`IOCTL_BATTERY_QUERY_STATUS`** polling so live charging/discharging wattage, voltage, current, and ETA update reliably without third-party EC tools.
- Direct **NVMe SMART Health Log (`0x02`)** reading via `IOCTL_STORAGE_QUERY_PROPERTY` (SSD Health %, Wear %, Temperature, Data Written, Data Read, Power-On Hours, Power Cycles, Unsafe Shutdowns, Media Errors) without administrator privileges.
- Live **All Sensors** table with Current / Minimum / Maximum / Average, inline sparklines, pin-to-overview favorites, click-to-inspect live sensor graph popup, and CSV export.
- **Processes** view with live per-process CPU %, Private RAM, and GPU % and highlighted active sort controls.
- **Network & Wi-Fi** diagnostics with `wlanapi.dll` + Windows 11 Location-Off fallback (`MSFT_NetConnectionProfile` / `NetworkInterface`) and live gateway ping latency.
- **Charging Curve (`%` vs. `W`)**, long-term Battery & SSD health history (`data/history.json`), custom thermal/power alerts, continuous CSV session recorder, **Mini Mode**, **System Tray** mode, and one-click HTML **Health Report** export.
