# Changelog

## v1.4.0 — 2026-12-19

### Added / Changed in Both Variants (ARM64 & x64)
- **Half-Window Optimization & Collapsible Sidebar:** Lowered minimum window size (`540 × 520`), added a **collapsible icon-only sidebar (`☰` / `▸`, `220 px` ⇄ `58 px`)** with stacked compact logo, tooltips, and auto-collapse below `920 px` width; converted headers/toolbars to non-overlapping responsive columns (`Overview`, `All Sensors`, `CPU`, `GPU`, `NPU`, `Storage & SSD`, `Battery & Power`, `Benchmark`), added horizontal scrolling where needed (**All Sensors**, **Processes**, **Charging Sessions**, **Power Modes**, **Speed Test History**), and enabled **Precision Touchpad 2-finger left/right swipe (`WM_MOUSEHWHEEL`)** on horizontal `ScrollViewer`s.
- **Processes Ascending / Descending Sort Toggle:** Clicking the active sort button (`CPU`, `RAM`, `GPU`, `Disk`, `Net`) toggles **`▼` (Descending) ⇄ `▲` (Ascending)** in both button labels and table headers.
- **Process Architecture Label Fix (`GetProcessPathAndArch`):** Inaccessible/elevated processes now report **`Protected / Admin Req`** (with `System Kernel` for PID ≤ 4 and PE-header fallback if `IsWow64Process2` fails) instead of silently defaulting to `"x64"`.
- **Internet Speed Test (Network & Wi-Fi Tab):** Built-in Cloudflare HTTPS speed test (`speed.cloudflare.com`) with **Ping, Jitter, Download Mbps, Upload Mbps**, selectable **Quick (`10 MB / 2 MB`)** and **Standard (`25 MB / 5 MB`)** profiles, cancel support, and the **last 3 runs** history.
- **RAM Type Detection:** Decodes `SMBIOSMemoryType` (plus speed/form-factor fallback) to display **`DDR3` / `DDR4` / `DDR5` / `LPDDR4X` / `LPDDR5` / `LPDDR5X`** across **Memory & Display** slot cards, **Overview**, top hardware bar, and **System Summary**.
- **Battery 90% Charge ETA (Battery & Power Tab):** Shows **`90% in ~...`** while charging below `90%` and **`90%+ • Full in ~...`** once at or above `90%`.

### Added in ARM64 Only (`SysPulse-arm64.exe` — `~289 KB`)
- **Qualcomm Oryon Core Labeling:** Detects Snapdragon/Oryon CPUs and labels all cores uniformly as **`P-Core`** instead of showing ACPI cluster scheduling tiers as `"E-Core"`.
- **Studio On-Screen Display (OSD) Section & Floating HUD (`OsdOverlayWindow`):**
  - Added a dedicated **OSD** tab in the left sidebar (above **System Summary**) with a live HUD preview stage; the floating overlay always starts turned off when the app restarts while preserving your layout and metric preferences.
  - Translucent always-on-top floating overlay (`WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE`) with global hotkeys **`Ctrl+Shift+O`** (toggle OSD) and **`Ctrl+Shift+L`** (toggle click-through lock `WS_EX_TRANSPARENT`).
  - Supports **Horizontal Bar** and **Vertical HUD** layouts, screen corner snap presets (`Top-Left`, `Top-Right`, `Bottom-Left`, `Bottom-Right`), drag-anywhere custom position saving, opacity slider (`25%–100%`), font-size slider (`10–22 px`), 5 accent themes, compact mode, border toggle, and per-metric checkboxes (`CPU`, `App FPS`, `GPU`, `NPU`, `Temp`, `RAM`, `Power`, `SSD`, `Network`, `Clock`) using crisp readable decimal formatting (`0.00 W`).
  - **Real-Time App FPS Counter (`FpsEtwMonitor` + `ResolveFpsTarget`):** Measures **DXGI**, **D3D9**, **DxgKrnl**, and **DirectComposition** frame updates & frame time (`ms`) without DLL injection using verified 64-bit ETW buffer offsets, event-timestamp pacing, multi-process GPU child PID aggregation, and UWP `ApplicationFrameHost` unwrapping — defaults to **Auto (Fullscreen)**, plus **Auto (Foreground App)** or any chosen running app (with one-click Admin elevation).
  - Added **Toggle Studio OSD (`Ctrl+Shift+O`)** directly to the Windows tray icon menu.

### x64 Variant (`SysPulse-x64.exe` — `~260 KB`)
- **OSD & ETW FPS Excluded:** Stripped `OsdOverlayWindow`, OSD tab, global hotkeys, tray OSD toggle, and `FpsEtwMonitor` from `SysPulse-x64.exe` via `#if SYSPULSE_ARM64` (leaner `~260 KB` build).
- Retains **NVIDIA NVML (`nvml.dll`)**, **AMD Radeon ADL2 (`atiadlxx.dll`)**, and **Intel Arc IGCL (`ControlLib.dll`)** vendor GPU telemetry.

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
- **New Startup Apps Tab:** Scans `HKCU`/`HKLM` Run keys, Startup folders (resolving `.lnk` targets and filtering uninstalled apps), and Microsoft Store / MSIX StartupTasks (`FindPackagesByPackageFamily`), with one-click **Enable / Disable** startup toggles.
- **Network & USB Tethering Optimization:** Detects USB RNDIS mobile tethering and wired Ethernet adapters (ignoring virtual Hyper-V switches), displays negotiated link speed (`Mbps`) & full two-line IP/Gateway details, and falls back to internet ICMP ping (`1.1.1.1`) when mobile tethering gateways block local ICMP.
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
