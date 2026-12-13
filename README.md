# SysPulse

**A modern, lightweight, native Windows hardware and live sensor monitor — inspired by HWiNFO.**

Built as a single standalone `.exe` (~114 KB) in C# / WPF with native **ARM64** (Snapdragon / Copilot+ PCs) and **x64** (Intel / AMD) builds. Requires **no installer**, **no external dependencies**, and **no administrator privileges** for core sensors.

---

## Features

- **Overview Dashboard:** Live KPI cards (CPU, GPU, Memory, Peak ACPI Thermal, Battery Power), dual multi-series live charts, pinned favorite sensors, active thermal zone pills, and Disk/Network I/O.
- **All Sensors (HWiNFO View):** Searchable sensor table tracking **Current / Minimum / Maximum / Session Average** with inline sparklines, **Pin to Overview (`★`)**, click-any-sensor **live graph window**, **Reset Min/Max**, and **Export CSV**.
- **CPU, GPU & NPU (Multi-GPU, dGPU & Copilot+ NPU):** Per-core live utilization and clock speed (`MHz`), **multi-GPU** detection via **DXGI** (true 64-bit VRAM size & per-LUID engine breakdown `3D`, `Compute`, `Video`, `Copy`, Dedicated VRAM vs Shared memory), safe **NVIDIA NVML (`nvml.dll`)** live sensors (Core Temp, Core/VRAM MHz, Fan %, Power Draw W), and live **Neural Processing Unit (NPU)** detection & AI compute monitoring via **DXCore (`dxcore.dll`)**, `ComputeAccelerator` driver info, and per-LUID MCDM utilization/memory counters (Qualcomm Hexagon, Intel AI Boost, AMD Ryzen AI).
- **Desktop & Laptop Adaptive:** Automatically adapts Overview and Power views on desktop PCs with no system battery.
- **Processes:** Live top resource consumers sortable by **CPU %**, **Private RAM**, and **GPU %**.
- **Battery & Power:** Queries **`IOCTL_BATTERY_QUERY_STATUS`** directly (updates live without needing HWiNFO or third-party tools running) — displays net charging/discharging power (`W`), voltage (`V`), estimated current (`A`), remaining/full capacity (`Wh`), battery health & cycle count, ETA, and a live **Charging Curve (`%` vs. `W`)**.
- **Storage & SSD (NVMe SMART):** Reads NVMe SMART Health Log (`0x02`) directly via `IOCTL_STORAGE_QUERY_PROPERTY` without admin rights — shows **SSD Health %**, **Drive Temperature (`°C`)**, **Total Data Written / Read (`GB` & `TB`)**, **Power-On Hours**, **Power Cycles**, **Available Spare %**, **Unsafe Shutdowns**, **Media Errors**, and mounted volume usage bars.
- **Network & Wi-Fi Diagnostics:** Displays SSID, band & channel, Wi-Fi standard, link speed (`Rx`/`Tx` Mbps), signal quality, local/gateway IP, gateway ping latency, and live throughput graph — including a Windows 11 fallback that still detects your connected Wi-Fi network name and link speed when **Location Services** is turned off.
- **Alerts, Logging & Health Report:** Configurable temperature/charging alerts with tray notifications, continuous **CSV session recorder**, long-term Battery/SSD health log (`data/history.json`), and one-click **HTML Health Report** export.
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
