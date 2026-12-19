# SysPulse

**A modern, lightweight, native Windows hardware and live sensor monitor — inspired by HWiNFO.**

Built as a single standalone `.exe` (~289 KB ARM64 / ~260 KB x64) in C# / WPF with native **ARM64** (Snapdragon / NVIDIA N1X / Copilot+ PCs) and **x64** (Intel / AMD) builds. Requires **no installer**, **no external dependencies**, and **no administrator privileges** for core sensors.

---

## Features

- **Overview Dashboard:** Live KPI cards (CPU, GPU, Memory, Peak ACPI Thermal, Battery Power / dGPU Power), dual multi-series live charts, clickable NPU badge, pinned favorite sensors, active thermal zone pills, and Disk/Network I/O.
- **All Sensors (HWiNFO View):** Searchable sensor table tracking **Current / Minimum / Maximum / Session Average** with inline sparklines, **Pin to Overview (`★`)**, click-any-sensor **live graph window**, **Reset Min/Max**, and **Export CSV**.
- **Studio On-Screen Display (OSD):** Dedicated left-sidebar **OSD** studio with a floating always-on-top translucent HUD overlay (`Ctrl+Shift+O` show/hide, `Ctrl+Shift+L` click-through lock), Horizontal Bar or Vertical HUD layouts, corner snap presets + drag-anywhere positioning, opacity & font-size sliders, accent color themes, and per-sensor toggles (CPU, **App FPS** for Auto-Fullscreen or any chosen app via ETW `Present` counters when elevated, GPU, NPU, Temp, RAM, Power, SSD, Network, Clock).
- **CPU, GPU & NPU:** Per-core live utilization and clock speed (`MHz`) with **P-Core / E-Core** hybrid labeling, **multi-GPU** detection via **DXGI**, live **NPU** telemetry via **DXCore**, plus vendor GPU telemetry:
  - **ARM64 Build:** Supports **NVIDIA NVML (`nvml.dll`)** for Windows 11 ARM64 systems (such as NVIDIA N1X / RTX Spark) alongside Snapdragon Adreno & Hexagon NPU; excludes desktop-only AMD/Intel dGPU bloat.
  - **x64 Build:** Supports **NVIDIA NVML (`nvml.dll`)**, **AMD Radeon ADL2 (`atiadlxx.dll`)**, and **Intel Arc / Core IGCL (`ControlLib.dll`)** directly from `System32`.
- **Memory & Display:** Live RAM architecture breakdown (Active In-Use, Commit / Limit, System Cache, Kernel Paged & Non-Paged Pools, Handles/Threads), physical DIMM/LPDDR slot details, and connected monitor EDID model, resolution, refresh rate, bit depth, and DPI scaling.
- **Processes & Task Actions:** Search filter, Group-by-App or Individual PIDs, live **CPU %**, **Private RAM**, **GPU %**, **Disk MB/s**, and **TCP Connections** (zero-admin) or **exact Per-Process Net KB/s / Mbps** (optional one-click Admin elevation), plus **End Task**, **Open Location**, and **Process Details** (architecture & path).
- **Battery & Power:** Queries **`IOCTL_BATTERY_QUERY_STATUS`** directly, includes a one-click **Windows Power Mode Switcher** (`Best Power Efficiency`, `Balanced`, `Best Performance`), **USB-C / AC Charging Session Logger** (`Peak W`, `Avg W`), **Sleep / Standby Drain & Last Wake** diagnostics, and live **Charging Curve (`%` vs. `W`)**.
- **Storage & SSD (NVMe SMART):** Reads NVMe SMART Health Log (`0x02`) directly via `IOCTL_STORAGE_QUERY_PROPERTY` without admin rights — shows **SSD Health %**, **Drive Temperature (`°C`)**, **Total Data Written / Read**, **Power-On Hours**, **Power Cycles**, **Available Spare %**, **Unsafe Shutdowns**, **Media Errors**, and mounted volume usage bars.
- **Network & Wi-Fi Diagnostics:** Displays SSID, band & channel, Wi-Fi standard, link speed (`Rx`/`Tx` Mbps), signal quality, local/gateway IP, gateway ping latency, and live throughput graph — including a Windows 11 fallback that still detects your connected Wi-Fi network name and link speed when **Location Services** is turned off.
- **Startup Apps:** Inspects `HKCU`/`HKLM` `Run` keys and Windows Startup folders with Enabled/Disabled status and quick folder navigation.
- **Quick Benchmark (15s Safe Stress):** Multi-core CPU math & memory copy bandwidth test with live thermal/clock monitoring and saved history comparison (`data/benchmarks.json`).
- **Alerts, Logging & Degradation Trends:** Configurable temperature/charging alerts, continuous **CSV session recorder**, **Battery & SSD Degradation Trend Charts**, and one-click **HTML Health Report** export.
- **Tray & Mini Mode:** Minimize to the Windows notification tray with live hover telemetry, or switch to a compact always-on-top **Mini Mode** bar.

---

## Download & Portable Usage

1. Download the binary for your PC from **Releases**:
   - **Snapdragon / Windows on ARM:** `SysPulse-arm64.exe`
   - **Intel / AMD (64-bit):** `SysPulse-x64.exe`
2. Place the `.exe` in its own writable folder (for example `D:\SysPulse\` or `Desktop\SysPulse\`).
3. Double-click to run. All settings, health history, and exported reports are stored locally next to the `.exe`:
   - `data/settings.json`
   - `data/history.json`
   - `exports/*.csv` and `exports/*.html`

> **Note on SmartScreen:** Because release binaries are unsigned, Windows SmartScreen may show *"Windows protected your PC"* on first launch. Click **More info → Run anyway**, or build directly from source below.

---

## Building from Source

SysPulse compiles using the `.NET Framework 4.x` C# compiler (`csc.exe`) included with Windows 10 and Windows 11 — no Visual Studio or NuGet packages required.

```bat
git clone https://github.com/<your-username>/SysPulse.git
cd SysPulse
src\build.bat
```

Outputs are created in `dist\`:
- `dist\SysPulse-arm64.exe` (Native ARM64 `PE32+`, `0xAA64`)
- `dist\SysPulse-x64.exe` (Native x64 `PE32+`, `0x8664`)

### CLI Diagnostics Mode

Run a one-shot headless telemetry check from PowerShell or Command Prompt:

```bat
SysPulse.exe --headless-test
```

---

## Notes & Limitations

- **Net Battery Power:** Windows ACPI reports the net power entering or leaving the battery. Total charger draw from the wall/USB-C adapter is higher while the laptop is powered on and running.
- **ACPI Thermal Zones & Wi-Fi Channel/Signal:** Available thermal zones depend on the laptop's BIOS/ACPI firmware. On Windows 11, turning **Location Services** off restricts raw Wi-Fi channel and signal strength queries at the OS level, though connected network name, link speed, IP, and ping still work.

---

## License

MIT License — see [LICENSE](LICENSE).
