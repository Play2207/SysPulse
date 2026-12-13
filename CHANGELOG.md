# Changelog

## v1.3.0 — 2026-12-13

### Added in Both Variants (ARM64 & x64)
- **Memory & Display Tab:**
  - Live kernel/user memory breakdown (`Active In-Use`, `Commit / Limit`, `System Cache`, `Kernel Paged Pool`, `Kernel Non-Paged Pool`, `Handles / Threads`) + physical RAM module slot/channel info (`Win32_PhysicalMemory`).
  - Monitor & panel info (`EnumDisplaySettingsEx`, `WmiMonitorID` friendly model, refresh rate `Hz`, color bit depth, DPI scaling `%`) with on-demand display refresh.
- **Processes Tab Enhancements:**
  - Live per-process **Disk MB/s** (`GetProcessIoCounters`, zero-admin) and **TCP Connections** (`GetExtendedTcpTable`), plus optional one-click **Admin Net Monitor** elevation (`GetPerTcpConnectionEStats`) for exact per-process **Net KB/s / Mbps**.
  - Search filter box, **Disk** & **Net** sort modes, and interactive process bar (**End Task** with confirmation, **Open Location**, **Details** with binary architecture via `IsWow64Process2`).
- **Battery & Power Enhancements:**
  - One-click **Windows Power Mode Switcher** (`Best Power Efficiency`, `Balanced`, `Best Performance`).
  - Automatic **USB-C / AC Charging Session Logger** (`data/charge_sessions.json`) tracking peak/average wattage per session.
  - **Sleep / Standby Drain Tracker** & on-demand **Last Wake** diagnostics (`powercfg /lastwake`, `data/sleep_log.json`).
- **New Startup Apps Tab:** Inspects `HKCU`/`HKLM` Run keys, `StartupApproved` enable state, and Windows Startup folders.
- **New Benchmark Tab:** Safe 15-second multi-core CPU math & sequential RAM copy bandwidth benchmark with thermal/clock monitoring and saved comparison history (`data/benchmarks.json`).
- **CPU Core Classification & Health Trends:** P-Core / E-Core hybrid labeling (`GetLogicalProcessorInformationEx`) and long-term **Battery & SSD Degradation Trend Charts** inside **Alerts & Logs**.

### Added Strictly in x64 Variant (`SysPulse-x64.exe`)
- **AMD Radeon ADL2 (`atiadlxx.dll`) GPU Telemetry:** Edge/Hotspot temperature, GFX/Memory clocks, Fan %, and ASIC Power Draw (excluded from ARM64 binary via `SYSPULSE_X64`).
- **Intel Arc / Core Graphics IGCL (`ControlLib.dll`) GPU Telemetry:** Core temperature and real-time GPU power via microjoule delta (excluded from ARM64 binary via `SYSPULSE_X64`).

### ARM64 Variant (`SysPulse-arm64.exe`) Notes
- Retains **NVIDIA NVML (`nvml.dll`)** alongside **DXCore Hexagon / Neural NPU** and **P/E-Core topology** for Windows 11 on ARM systems (Qualcomm Snapdragon X as well as NVIDIA N1X / RTX Spark ARM64 laptops), while omitting x64-only AMD Radeon & Intel Arc driver bridges.

## v1.2.0 — 2026-12-13

### Added
- **NPU (Neural Processing Unit) Detection & Live Telemetry:**
  - Discovers Windows 11 hardware **NPUs** (Qualcomm Hexagon, Intel AI Boost, AMD Ryzen AI) via **DXCore (`dxcore.dll`, `D3D12_GENERIC_ML` compute-only adapter attribute)** paired with `Win32_PnPEntity` / `Win32_PnPSignedDriver` (`ComputeAccelerator`) metadata (manufacturer, driver version, driver date, device status).
  - Tracks live **NPU AI Compute Utilization (%)**, **NPU Shared Memory Usage (MB)**, and active NPU workload count per adapter LUID using WDDM/MCDM performance counters without polling WMI.
  - Displays dedicated NPU telemetry cards in **CPU, GPU & NPU**, a live NPU badge in **Overview**, tracked `npu*.load` / `npu*.mem` sensors in **All Sensors**, **System Summary** specs, HTML **Health Report**, and `--headless-test` output.

## v1.1.0 — 2026-12-12

### Added
- **Multi-GPU & Dedicated GPU Optimization:**
  - Enumerates all physical GPUs via **DXGI (`IDXGIFactory1`)** with true 64-bit Dedicated VRAM capacities (supports 8 GB, 16 GB, 24 GB+ GPUs without 32-bit WMI 4 GB overflow) and filters out software renderers (`Microsoft Basic Render Driver`).
  - Matches `\GPU Engine(*)` and `\GPU Adapter Memory(*)\Dedicated Usage` + `Shared Usage` **per GPU LUID**, separating **Dedicated GPU** vs **Integrated GPU** in the `CPU & GPU` tab and `All Sensors`.
  - Safe optional **NVIDIA NVML (`nvml.dll`)** integration loaded strictly from `System32` / `NVSMI` (no DLL hijacking): displays live **GPU Core Temperature (°C)**, **Core & VRAM Clocks (MHz)**, **Fan Speed (%)**, **GPU Power Draw / Limit (W)**, and exact **Dedicated VRAM Used/Total**.
- **Desktop PC Support:** Automatically adapts Overview KPI #5 (`Dedicated VRAM` or `Desktop AC Power`) and the `Battery & Power` view on desktops with no system battery.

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
