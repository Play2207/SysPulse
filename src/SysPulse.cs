using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace SysPulseApp
{
    #region Win32 Native Interop
    public static class NativeWin32
    {
        public const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("powrprof.dll")]
        static extern uint PowerGetEffectiveOverlayScheme(out Guid EffectiveOverlayPolicyGuid);

        public static string GetPowerModeName()
        {
            try
            {
                Guid g;
                if (PowerGetEffectiveOverlayScheme(out g) == 0)
                {
                    string s = g.ToString("D").ToLowerInvariant();
                    if (s == "961cc777-2547-4f9d-8174-7d86181b7a7a") return "Best Power Efficiency";
                    if (s == "ded574b5-45a0-4f42-8737-46345c09c238") return "Best Performance";
                    return "Balanced";
                }
            }
            catch { }
            return "Balanced";
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        public class MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
            public MEMORYSTATUSEX() { dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)); }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX lpBuffer);

        static readonly Guid GUID_DEVCLASS_BATTERY = new Guid("72631e54-78a4-11d0-bcf7-00aa00b7b32a");
        const uint DIGCF_PRESENT = 0x02;
        const uint DIGCF_DEVICEINTERFACE = 0x10;
        const uint GENERIC_READ = 0x80000000;
        const uint FILE_SHARE_READ = 1;
        const uint FILE_SHARE_WRITE = 2;
        const uint OPEN_EXISTING = 3;
        const uint IOCTL_BATTERY_QUERY_TAG = 0x294040;
        const uint IOCTL_BATTERY_QUERY_STATUS = 0x29404C;
        const uint IOCTL_STORAGE_QUERY_PROPERTY = 0x002D1400;

        [StructLayout(LayoutKind.Sequential)]
        struct SP_DEVICE_INTERFACE_DATA
        {
            public uint cbSize;
            public Guid InterfaceClassGuid;
            public uint Flags;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct BATTERY_WAIT_STATUS
        {
            public uint BatteryTag;
            public uint Timeout;
            public uint PowerState;
            public uint LowCapacity;
            public uint HighCapacity;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct BATTERY_STATUS
        {
            public uint PowerState;
            public uint Capacity;
            public uint Voltage;
            public int Rate;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct STORAGE_PROTOCOL_SPECIFIC_DATA
        {
            public uint ProtocolType;
            public uint DataType;
            public uint ProtocolDataRequestValue;
            public uint ProtocolDataRequestSubValue;
            public uint ProtocolDataOffset;
            public uint ProtocolDataLength;
            public uint FixedProtocolReturnData;
            public uint ProtocolDataRequestSubValue2;
            public uint ProtocolDataRequestSubValue3;
            public uint ProtocolDataRequestSubValue4;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct STORAGE_QUERY_BUFFER
        {
            public uint PropertyId;
            public uint QueryType;
            public STORAGE_PROTOCOL_SPECIFIC_DATA ProtocolSpecific;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 512)]
            public byte[] Data;
        }

        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern IntPtr SetupDiGetClassDevs(ref Guid ClassGuid, IntPtr Enumerator, IntPtr hwndParent, uint Flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        static extern bool SetupDiEnumDeviceInterfaces(IntPtr DeviceInfoSet, IntPtr DeviceInfoData, ref Guid InterfaceClassGuid, uint MemberIndex, ref SP_DEVICE_INTERFACE_DATA DeviceInterfaceData);

        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr DeviceInfoSet, ref SP_DEVICE_INTERFACE_DATA DeviceInterfaceData, IntPtr DetailData, uint DetailDataSize, out uint RequiredSize, IntPtr DeviceInfoData);

        [DllImport("setupapi.dll")]
        static extern bool SetupDiDestroyDeviceInfoList(IntPtr DeviceInfoSet);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern IntPtr CreateFile(string lpFileName, uint dwDesiredAccess, uint dwShareMode, IntPtr lpSecurityAttributes, uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(IntPtr hDevice, uint dwIoControlCode, ref uint lpInBuffer, uint nInBufferSize, out uint lpOutBuffer, uint nOutBufferSize, out uint lpBytesReturned, IntPtr lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(IntPtr hDevice, uint dwIoControlCode, ref BATTERY_WAIT_STATUS lpInBuffer, uint nInBufferSize, out BATTERY_STATUS lpOutBuffer, uint nOutBufferSize, out uint lpBytesReturned, IntPtr lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(IntPtr hDevice, uint dwIoControlCode, IntPtr lpInBuffer, uint nInBufferSize, IntPtr lpOutBuffer, uint nOutBufferSize, out uint lpBytesReturned, IntPtr lpOverlapped);

        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr hObject);

        [StructLayout(LayoutKind.Sequential)]
        public struct SYSTEM_PROCESSOR_PERFORMANCE_INFORMATION
        {
            public long IdleTime;
            public long KernelTime;
            public long UserTime;
            public long DpcTime;
            public long InterruptTime;
            public uint InterruptCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct PROCESSOR_POWER_INFORMATION
        {
            public uint Number;
            public uint MaxMhz;
            public uint CurrentMhz;
            public uint MhzLimit;
            public uint MaxIdleState;
            public uint CurrentIdleState;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct PERFORMANCE_INFORMATION
        {
            public int cb;
            public IntPtr CommitTotal;
            public IntPtr CommitLimit;
            public IntPtr CommitPeak;
            public IntPtr PhysicalTotal;
            public IntPtr PhysicalAvailable;
            public IntPtr SystemCache;
            public IntPtr KernelTotal;
            public IntPtr KernelPaged;
            public IntPtr KernelNonpaged;
            public IntPtr PageSize;
            public int HandleCount;
            public int ProcessCount;
            public int ThreadCount;
        }

        [DllImport("ntdll.dll")]
        public static extern int NtQuerySystemInformation(int SystemInformationClass, IntPtr SystemInformation, int SystemInformationLength, out int ReturnLength);

        [DllImport("powrprof.dll")]
        public static extern uint CallNtPowerInformation(int InformationLevel, IntPtr InputBuffer, uint InputBufferLength, IntPtr OutputBuffer, uint OutputBufferLength);

        [DllImport("psapi.dll", SetLastError = true)]
        public static extern bool GetPerformanceInfo(out PERFORMANCE_INFORMATION pPerformanceInformation, int cb);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct PDH_FMT_COUNTERVALUE_ITEM
        {
            public IntPtr szName;
            public uint CStatus;
            public double doubleValue;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct PDH_FMT_COUNTERVALUE
        {
            public uint CStatus;
            public double doubleValue;
        }

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        public static extern int PdhOpenQuery(IntPtr szDataSource, IntPtr dwUserData, out IntPtr phQuery);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        public static extern int PdhAddEnglishCounter(IntPtr hQuery, string szFullCounterPath, IntPtr dwUserData, out IntPtr phCounter);
        [DllImport("pdh.dll")]
        public static extern int PdhCollectQueryData(IntPtr hQuery);
        [DllImport("pdh.dll")]
        public static extern int PdhGetFormattedCounterValue(IntPtr hCounter, uint dwFormat, IntPtr lpdwType, out PDH_FMT_COUNTERVALUE pValue);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        public static extern int PdhGetFormattedCounterArray(IntPtr hCounter, uint dwFormat, ref uint lpdwBufferSize, ref uint lpdwItemCount, IntPtr ItemBuffer);
        [DllImport("pdh.dll")]
        public static extern int PdhCloseQuery(IntPtr hQuery);

        public static bool TryReadBattery(out BATTERY_STATUS status)
        {
            status = new BATTERY_STATUS();
            Guid g = GUID_DEVCLASS_BATTERY;
            IntPtr hDevInfo = SetupDiGetClassDevs(ref g, IntPtr.Zero, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
            if (hDevInfo == new IntPtr(-1)) return false;
            try
            {
                var did = new SP_DEVICE_INTERFACE_DATA();
                did.cbSize = (uint)Marshal.SizeOf(did);
                if (!SetupDiEnumDeviceInterfaces(hDevInfo, IntPtr.Zero, ref g, 0, ref did)) return false;

                uint reqSize;
                SetupDiGetDeviceInterfaceDetail(hDevInfo, ref did, IntPtr.Zero, 0, out reqSize, IntPtr.Zero);
                if (reqSize == 0 || reqSize > 65536) return false;

                IntPtr buf = Marshal.AllocHGlobal((int)reqSize);
                try
                {
                    Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
                    if (!SetupDiGetDeviceInterfaceDetail(hDevInfo, ref did, buf, reqSize, out reqSize, IntPtr.Zero)) return false;
                    string path = Marshal.PtrToStringUni(new IntPtr(buf.ToInt64() + 4));

                    IntPtr hBat = CreateFile(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
                    if (hBat == new IntPtr(-1)) return false;
                    try
                    {
                        uint wait = 0, tag = 0, ret = 0;
                        if (!DeviceIoControl(hBat, IOCTL_BATTERY_QUERY_TAG, ref wait, 4, out tag, 4, out ret, IntPtr.Zero) || tag == 0)
                            return false;
                        var bws = new BATTERY_WAIT_STATUS { BatteryTag = tag };
                        return DeviceIoControl(hBat, IOCTL_BATTERY_QUERY_STATUS, ref bws, (uint)Marshal.SizeOf(bws), out status, (uint)Marshal.SizeOf(typeof(BATTERY_STATUS)), out ret, IntPtr.Zero);
                    }
                    finally { CloseHandle(hBat); }
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
            finally { SetupDiDestroyDeviceInfoList(hDevInfo); }
        }

        public class NvmeSmartRaw
        {
            public byte CriticalWarning;
            public double TempC;
            public int AvailableSparePct;
            public int SpareThresholdPct;
            public int PercentageUsed;
            public double DataReadGB;
            public double DataWrittenGB;
            public ulong PowerCycles;
            public ulong PowerOnHours;
            public ulong UnsafeShutdowns;
            public ulong MediaErrors;
        }

        public static bool TryReadNvmeSmart(string devicePath, out NvmeSmartRaw info)
        {
            info = null;
            if (string.IsNullOrEmpty(devicePath)) return false;
            IntPtr h = CreateFile(devicePath, 0, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
            if (h == new IntPtr(-1)) return false;
            try
            {
                int size = Marshal.SizeOf(typeof(STORAGE_QUERY_BUFFER));
                IntPtr buf = Marshal.AllocHGlobal(size);
                try
                {
                    foreach (uint propId in new uint[] { 49u, 50u })
                    {
                        for (int i = 0; i < size; i++) Marshal.WriteByte(buf, i, 0);
                        var q = new STORAGE_QUERY_BUFFER();
                        q.PropertyId = propId;
                        q.QueryType = 0;
                        q.ProtocolSpecific.ProtocolType = 3; // NVMe
                        q.ProtocolSpecific.DataType = 2;     // LogPage
                        q.ProtocolSpecific.ProtocolDataRequestValue = 2; // SMART
                        q.ProtocolSpecific.ProtocolDataRequestSubValue = 0;
                        q.ProtocolSpecific.ProtocolDataOffset = (uint)Marshal.SizeOf(typeof(STORAGE_PROTOCOL_SPECIFIC_DATA));
                        q.ProtocolSpecific.ProtocolDataLength = 512;
                        q.Data = new byte[512];
                        Marshal.StructureToPtr(q, buf, false);
                        uint ret = 0;
                        if (DeviceIoControl(h, IOCTL_STORAGE_QUERY_PROPERTY, buf, (uint)size, buf, (uint)size, out ret, IntPtr.Zero) && ret >= 220)
                        {
                            var res = (STORAGE_QUERY_BUFFER)Marshal.PtrToStructure(buf, typeof(STORAGE_QUERY_BUFFER));
                            if (res.Data == null || res.Data.Length < 176) continue;
                            int tempK = res.Data[1] | (res.Data[2] << 8);
                            if (tempK > 100 && tempK < 1000)
                            {
                                ulong readUnits = BitConverter.ToUInt64(res.Data, 32);
                                ulong writeUnits = BitConverter.ToUInt64(res.Data, 48);
                                info = new NvmeSmartRaw
                                {
                                    CriticalWarning = res.Data[0],
                                    TempC = Math.Round(tempK - 273.15, 1),
                                    AvailableSparePct = res.Data[3],
                                    SpareThresholdPct = res.Data[4],
                                    PercentageUsed = res.Data[5],
                                    DataReadGB = Math.Round((readUnits * 512000.0) / 1e9, 1),
                                    DataWrittenGB = Math.Round((writeUnits * 512000.0) / 1e9, 1),
                                    PowerCycles = BitConverter.ToUInt64(res.Data, 112),
                                    PowerOnHours = BitConverter.ToUInt64(res.Data, 128),
                                    UnsafeShutdowns = BitConverter.ToUInt64(res.Data, 144),
                                    MediaErrors = BitConverter.ToUInt64(res.Data, 160)
                                };
                                return true;
                            }
                        }
                    }
                    return false;
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
            finally { CloseHandle(h); }
        }

        [DllImport("wlanapi.dll")]
        static extern uint WlanOpenHandle(uint dwClientVersion, IntPtr pReserved, out uint pdwNegotiatedVersion, out IntPtr phClientHandle);
        [DllImport("wlanapi.dll")]
        static extern uint WlanCloseHandle(IntPtr hClientHandle, IntPtr pReserved);
        [DllImport("wlanapi.dll")]
        static extern void WlanFreeMemory(IntPtr pMemory);
        [DllImport("wlanapi.dll")]
        static extern uint WlanEnumInterfaces(IntPtr hClientHandle, IntPtr pReserved, out IntPtr ppInterfaceList);
        [DllImport("wlanapi.dll")]
        static extern uint WlanQueryInterface(IntPtr hClientHandle, ref Guid pInterfaceGuid, int OpCode, IntPtr pReserved, out uint pdwDataSize, out IntPtr ppData, IntPtr pWlanOpcodeValueType);

        public class WifiLiveInfo
        {
            public bool Connected;
            public string Ssid = "Not Connected";
            public string Band = "--";
            public int Channel;
            public string Radio = "--";
            public int SignalPct;
            public double RxMbps;
            public double TxMbps;
        }

        static string _cachedProfileSsid = "";
        static DateTime _cachedProfileTime = DateTime.MinValue;

        public static WifiLiveInfo ReadWifi()
        {
            var info = new WifiLiveInfo();
            try
            {
                IntPtr h; uint ver;
                if (WlanOpenHandle(2, IntPtr.Zero, out ver, out h) != 0) return info;
                try
                {
                    IntPtr list;
                    if (WlanEnumInterfaces(h, IntPtr.Zero, out list) != 0 || list == IntPtr.Zero) return info;
                    int count = Marshal.ReadInt32(list, 0);
                    if (count <= 0 || count > 64) { WlanFreeMemory(list); return info; }
                    byte[] gb = new byte[16];
                    Marshal.Copy(new IntPtr(list.ToInt64() + 8), gb, 0, 16);
                    Guid ifGuid = new Guid(gb);
                    WlanFreeMemory(list);

                    uint sz; IntPtr data;
                    if (WlanQueryInterface(h, ref ifGuid, 7, IntPtr.Zero, out sz, out data, IntPtr.Zero) == 0 && data != IntPtr.Zero)
                    {
                        try
                        {
                            if (sz >= 588)
                            {
                                int isState = Marshal.ReadInt32(data, 0);
                                if (isState == 1)
                                {
                                    info.Connected = true;
                                    int ssidLen = Marshal.ReadInt32(data, 520);
                                    if (ssidLen > 0 && ssidLen <= 32 && (uint)(524 + ssidLen) <= sz)
                                    {
                                        byte[] sb = new byte[ssidLen];
                                        Marshal.Copy(new IntPtr(data.ToInt64() + 524), sb, 0, ssidLen);
                                        info.Ssid = Encoding.UTF8.GetString(sb);
                                    }
                                    uint phy = (uint)Marshal.ReadInt32(data, 568);
                                    info.Radio = phy == 10 ? "Wi-Fi 7 (802.11be)" : (phy == 9 ? "Wi-Fi 6 (802.11ax)" : (phy == 8 ? "Wi-Fi 5 (802.11ac)" : (phy == 7 ? "802.11n" : "Wi-Fi")));
                                    info.SignalPct = Math.Max(0, Math.Min(100, Marshal.ReadInt32(data, 576)));
                                    info.RxMbps = Math.Round(Math.Max(0, Marshal.ReadInt32(data, 580)) / 1000.0, 1);
                                    info.TxMbps = Math.Round(Math.Max(0, Marshal.ReadInt32(data, 584)) / 1000.0, 1);
                                }
                            }
                        }
                        finally { WlanFreeMemory(data); }
                    }

                    if (info.Connected && WlanQueryInterface(h, ref ifGuid, 8, IntPtr.Zero, out sz, out data, IntPtr.Zero) == 0 && data != IntPtr.Zero)
                    {
                        try
                        {
                            if (sz >= 4)
                            {
                                info.Channel = Marshal.ReadInt32(data, 0);
                                if (info.Channel >= 1 && info.Channel <= 14) info.Band = "2.4 GHz";
                                else if (info.Channel >= 32 && info.Channel <= 177) info.Band = "5 GHz";
                                else if (info.Channel > 0) info.Band = "6 GHz / Other";
                            }
                        }
                        finally { WlanFreeMemory(data); }
                    }
                }
                finally { WlanCloseHandle(h, IntPtr.Zero); }
            }
            catch { }

            // Fallback for Windows 11 when Location Services is turned off (wlanapi blocks SSID/RSSI)
            if (!info.Connected)
            {
                try
                {
                    var wifiNi = NetworkInterface.GetAllNetworkInterfaces()
                        .FirstOrDefault(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211);
                    if (wifiNi != null)
                    {
                        info.Connected = true;
                        double linkMbps = wifiNi.Speed > 0 ? Math.Round(wifiNi.Speed / 1000000.0, 1) : 0;
                        info.RxMbps = linkMbps;
                        info.TxMbps = linkMbps;
                        info.Radio = "802.11 Wi-Fi";
                        info.Band = "Hidden (Location Off)";
                        info.SignalPct = -1;
                        info.Ssid = wifiNi.Name;

                        if (string.IsNullOrEmpty(_cachedProfileSsid) || (DateTime.Now - _cachedProfileTime).TotalSeconds > 30)
                        {
                            try
                            {
                                using (var pq = new ManagementObjectSearcher(@"root\StandardCimv2", "SELECT Name, InterfaceAlias FROM MSFT_NetConnectionProfile"))
                                using (var col = pq.Get())
                                {
                                    foreach (ManagementObject po in col)
                                    {
                                        using (po)
                                        {
                                            string alias = po["InterfaceAlias"] != null ? po["InterfaceAlias"].ToString() : "";
                                            string profName = po["Name"] != null ? po["Name"].ToString() : "";
                                            if (!string.IsNullOrEmpty(profName) && (string.Equals(alias, wifiNi.Name, StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(alias)))
                                            {
                                                _cachedProfileSsid = profName;
                                                break;
                                            }
                                        }
                                    }
                                }
                                _cachedProfileTime = DateTime.Now;
                            }
                            catch { }
                        }
                        if (!string.IsNullOrEmpty(_cachedProfileSsid)) info.Ssid = _cachedProfileSsid;
                    }
                }
                catch { }
            }
            return info;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DXGI_ADAPTER_DESC1
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string Description;
            public uint VendorId;
            public uint DeviceId;
            public uint SubSysId;
            public uint Revision;
            public UIntPtr DedicatedVideoMemory;
            public UIntPtr DedicatedSystemMemory;
            public UIntPtr SharedSystemMemory;
            public uint LuidLow;
            public int LuidHigh;
            public uint Flags;
        }

        [ComImport, Guid("770aae78-f26f-4dba-a829-253c83d1b387"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDXGIFactory1
        {
            [PreserveSig] int SetPrivateData(ref Guid Name, uint DataSize, IntPtr pData);
            [PreserveSig] int SetPrivateDataInterface(ref Guid Name, IntPtr pUnknown);
            [PreserveSig] int GetPrivateData(ref Guid Name, ref uint pDataSize, IntPtr pData);
            [PreserveSig] int GetParent(ref Guid riid, out IntPtr ppParent);
            [PreserveSig] int EnumAdapters(uint Adapter, out IntPtr ppAdapter);
            [PreserveSig] int MakeWindowAssociation(IntPtr WindowHandle, uint Flags);
            [PreserveSig] int GetWindowAssociation(out IntPtr pWindowHandle);
            [PreserveSig] int CreateSwapChain(IntPtr pDevice, IntPtr pDesc, out IntPtr ppSwapChain);
            [PreserveSig] int CreateSoftwareAdapter(IntPtr Module, out IntPtr ppAdapter);
            [PreserveSig] int EnumAdapters1(uint Adapter, out IDXGIAdapter1 ppAdapter);
            [PreserveSig] [return: MarshalAs(UnmanagedType.Bool)] bool IsCurrent();
        }

        [ComImport, Guid("29038f61-3839-4626-91fd-086879011a05"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDXGIAdapter1
        {
            [PreserveSig] int SetPrivateData(ref Guid Name, uint DataSize, IntPtr pData);
            [PreserveSig] int SetPrivateDataInterface(ref Guid Name, IntPtr pUnknown);
            [PreserveSig] int GetPrivateData(ref Guid Name, ref uint pDataSize, IntPtr pData);
            [PreserveSig] int GetParent(ref Guid riid, out IntPtr ppParent);
            [PreserveSig] int EnumOutputs(uint Output, out IntPtr ppOutput);
            [PreserveSig] int GetDesc(IntPtr pDesc);
            [PreserveSig] int CheckInterfaceSupport(ref Guid InterfaceName, out long pUMDVersion);
            [PreserveSig] int GetDesc1(out DXGI_ADAPTER_DESC1 pDesc);
        }

        [DllImport("dxgi.dll")]
        static extern int CreateDXGIFactory1(ref Guid riid, out IDXGIFactory1 ppFactory);

        public class DxgiGpuAdapter
        {
            public string Name = "";
            public uint VendorId;
            public string LuidKey = "";
            public long DedicatedVramMB;
            public long SharedSystemMB;
            public bool IsDedicated;
        }

        public static List<DxgiGpuAdapter> EnumerateDxgiGpus()
        {
            var list = new List<DxgiGpuAdapter>();
            try
            {
                Guid g = typeof(IDXGIFactory1).GUID;
                IDXGIFactory1 fac;
                if (CreateDXGIFactory1(ref g, out fac) != 0 || fac == null) return list;
                try
                {
                    for (uint i = 0; i < 16; i++)
                    {
                        IDXGIAdapter1 adp;
                        if (fac.EnumAdapters1(i, out adp) != 0 || adp == null) break;
                        try
                        {
                            DXGI_ADAPTER_DESC1 desc;
                            if (adp.GetDesc1(out desc) == 0 && (desc.Flags & 2u) == 0)
                            {
                                long dedMb = (long)((ulong)desc.DedicatedVideoMemory / (1024UL * 1024UL));
                                long shrMb = (long)((ulong)desc.SharedSystemMemory / (1024UL * 1024UL));
                                string luidKey = string.Format("luid_0x{0:x8}_0x{1:x8}", desc.LuidHigh, desc.LuidLow);
                                bool isDed = (desc.VendorId == 0x10DE) || (dedMb >= 1024 && desc.VendorId != 0x5143);
                                list.Add(new DxgiGpuAdapter
                                {
                                    Name = (desc.Description ?? "").Trim(),
                                    VendorId = desc.VendorId,
                                    LuidKey = luidKey,
                                    DedicatedVramMB = dedMb,
                                    SharedSystemMB = shrMb,
                                    IsDedicated = isDed
                                });
                            }
                        }
                        finally { Marshal.ReleaseComObject(adp); }
                    }
                }
                finally { Marshal.ReleaseComObject(fac); }
            }
            catch { }
            return list;
        }

        [ComImport, Guid("78ee5945-c36e-4b13-a669-005dd11c0f06"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDXCoreAdapterFactory
        {
            [PreserveSig] int CreateAdapterList(uint numAttributes, [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] Guid[] filterAttributes, ref Guid riid, out IDXCoreAdapterList ppvAdapterList);
        }

        [ComImport, Guid("526c7776-40e9-459b-b711-f32ad76dfc28"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDXCoreAdapterList
        {
            [PreserveSig] int GetAdapter(uint index, ref Guid riid, out IDXCoreAdapter ppvAdapter);
            [PreserveSig] uint GetAdapterCount();
            [PreserveSig] [return: MarshalAs(UnmanagedType.Bool)] bool IsStale();
            [PreserveSig] int GetFactory(ref Guid riid, out IntPtr ppvFactory);
            [PreserveSig] int Sort(uint numPreferences, IntPtr preferences);
            [PreserveSig] [return: MarshalAs(UnmanagedType.Bool)] bool IsAdapterPreferenceSupported(uint preference);
        }

        [ComImport, Guid("f0db4c7f-fe5a-42a2-bd62-f2a6cf6fc83e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDXCoreAdapter
        {
            [PreserveSig] [return: MarshalAs(UnmanagedType.Bool)] bool IsValid();
            [PreserveSig] [return: MarshalAs(UnmanagedType.Bool)] bool IsAttributeSupported(ref Guid attributeGUID);
            [PreserveSig] [return: MarshalAs(UnmanagedType.Bool)] bool IsPropertySupported(uint property);
            [PreserveSig] int GetProperty(uint property, UIntPtr bufferSize, IntPtr propertyData);
            [PreserveSig] int GetPropertySize(uint property, out UIntPtr bufferSize);
        }

        [DllImport("dxcore.dll")]
        static extern int DXCoreCreateAdapterFactory(ref Guid riid, out IDXCoreAdapterFactory ppvFactory);

        public class DxCoreNpuAdapter
        {
            public string Name = "";
            public string LuidKey = "";
            public string DriverVersion = "";
            public long DedicatedMemoryMB;
            public long SharedSystemMB;
        }

        public static List<DxCoreNpuAdapter> EnumerateDxCoreNpus()
        {
            var list = new List<DxCoreNpuAdapter>();
            try
            {
                Guid facGuid = typeof(IDXCoreAdapterFactory).GUID;
                IDXCoreAdapterFactory fac;
                if (DXCoreCreateAdapterFactory(ref facGuid, out fac) != 0 || fac == null) return list;
                try
                {
                    Guid genericMl = new Guid("b71b0d41-1088-422f-a27c-0250b7d3a988");
                    Guid d3d12Gfx = new Guid("0c9ece4d-2f6e-4f01-8c96-e89e331b47b1");
                    Guid listGuid = typeof(IDXCoreAdapterList).GUID;
                    Guid adGuid = typeof(IDXCoreAdapter).GUID;
                    IDXCoreAdapterList adList;
                    if (fac.CreateAdapterList(1, new[] { genericMl }, ref listGuid, out adList) != 0 || adList == null) return list;
                    try
                    {
                        uint count = Math.Min(32u, adList.GetAdapterCount());
                        for (uint i = 0; i < count; i++)
                        {
                            IDXCoreAdapter ad;
                            if (adList.GetAdapter(i, ref adGuid, out ad) != 0 || ad == null) continue;
                            try
                            {
                                bool isHw = false;
                                IntPtr pHw = Marshal.AllocHGlobal(1);
                                try
                                {
                                    if (ad.GetProperty(11, (UIntPtr)1, pHw) == 0)
                                        isHw = Marshal.ReadByte(pHw) != 0;
                                }
                                finally { Marshal.FreeHGlobal(pHw); }

                                bool hasGfx = ad.IsAttributeSupported(ref d3d12Gfx);
                                if (!isHw || hasGfx) continue;

                                string luidKey = "";
                                IntPtr pLuid = Marshal.AllocHGlobal(8);
                                try
                                {
                                    if (ad.GetProperty(0, (UIntPtr)8, pLuid) == 0)
                                    {
                                        ulong luid = (ulong)Marshal.ReadInt64(pLuid);
                                        uint low = (uint)(luid & 0xffffffffUL);
                                        uint high = (uint)(luid >> 32);
                                        luidKey = string.Format("luid_0x{0:x8}_0x{1:x8}", high, low);
                                    }
                                }
                                finally { Marshal.FreeHGlobal(pLuid); }

                                string desc = "";
                                UIntPtr descSz;
                                if (ad.GetPropertySize(2, out descSz) == 0)
                                {
                                    uint sz = (uint)descSz;
                                    if (sz > 0 && sz < 4096)
                                    {
                                        IntPtr pDesc = Marshal.AllocHGlobal((int)sz);
                                        try
                                        {
                                            if (ad.GetProperty(2, descSz, pDesc) == 0)
                                                desc = (Marshal.PtrToStringAnsi(pDesc) ?? "").Trim();
                                        }
                                        finally { Marshal.FreeHGlobal(pDesc); }
                                    }
                                }

                                string drvVer = "";
                                long dedMb = 0, shrMb = 0;
                                IntPtr pQword = Marshal.AllocHGlobal(8);
                                try
                                {
                                    if (ad.GetProperty(1, (UIntPtr)8, pQword) == 0)
                                    {
                                        ulong v = (ulong)Marshal.ReadInt64(pQword);
                                        if (v != 0)
                                            drvVer = string.Format("{0}.{1}.{2}.{3}", (v >> 48) & 0xFFFF, (v >> 32) & 0xFFFF, (v >> 16) & 0xFFFF, v & 0xFFFF);
                                    }
                                    if (ad.GetProperty(7, (UIntPtr)8, pQword) == 0)
                                        dedMb = (long)((ulong)Marshal.ReadInt64(pQword) / (1024UL * 1024UL));
                                    if (ad.GetProperty(9, (UIntPtr)8, pQword) == 0)
                                        shrMb = (long)((ulong)Marshal.ReadInt64(pQword) / (1024UL * 1024UL));
                                }
                                finally { Marshal.FreeHGlobal(pQword); }

                                list.Add(new DxCoreNpuAdapter
                                {
                                    Name = string.IsNullOrEmpty(desc) ? "Neural Processing Unit (NPU)" : desc,
                                    LuidKey = luidKey,
                                    DriverVersion = drvVer,
                                    DedicatedMemoryMB = dedMb,
                                    SharedSystemMB = shrMb
                                });
                            }
                            finally { Marshal.ReleaseComObject(ad); }
                        }
                    }
                    finally { Marshal.ReleaseComObject(adList); }
                }
                finally { Marshal.ReleaseComObject(fac); }
            }
            catch { }
            return list;
        }

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern IntPtr LoadLibraryEx(string lpFileName, IntPtr hReservedNull, uint dwFlags);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool FreeLibrary(IntPtr hModule);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Ansi)]
        static extern IntPtr GetProcAddress(IntPtr hModule, string procName);

        public class NvmlLiveInfo
        {
            public string Name = "";
            public double TempC;
            public int CoreMHz;
            public int MemMHz;
            public int FanPct = -1;
            public double PowerW;
            public double PowerLimitW;
            public int GpuUtilPct;
            public long VramUsedMB;
            public long VramTotalMB;
        }

        public sealed class NvmlBridge : IDisposable
        {
            [StructLayout(LayoutKind.Sequential)] struct NvmlUtil { public uint gpu; public uint memory; }
            [StructLayout(LayoutKind.Sequential)] struct NvmlMem { public ulong total; public ulong free; public ulong used; }

            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DInit();
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DShutdown();
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DGetCount(out uint count);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DGetHandle(uint idx, out IntPtr dev);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DGetName(IntPtr dev, byte[] name, uint len);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DGetTemp(IntPtr dev, uint sensor, out uint temp);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DGetClock(IntPtr dev, uint type, out uint mhz);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DGetFan(IntPtr dev, out uint pct);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DGetPower(IntPtr dev, out uint mw);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DGetUtil(IntPtr dev, out NvmlUtil util);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DGetMem(IntPtr dev, out NvmlMem mem);

            IntPtr _lib = IntPtr.Zero;
            bool _inited = false;
            DShutdown _shutdown;
            DGetCount _getCount;
            DGetHandle _getHandle;
            DGetName _getName;
            DGetTemp _getTemp;
            DGetClock _getClock;
            DGetFan _getFan;
            DGetPower _getPower;
            DGetPower _getPowerLim;
            DGetUtil _getUtil;
            DGetMem _getMem;

            static T Bind<T>(IntPtr lib, string name) where T : class
            {
                IntPtr p = GetProcAddress(lib, name);
                return p == IntPtr.Zero ? null : Marshal.GetDelegateForFunctionPointer(p, typeof(T)) as T;
            }

            public bool TryInit()
            {
                if (_inited) return true;
                try
                {
                    string sys32 = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "nvml.dll");
                    if (File.Exists(sys32)) _lib = LoadLibraryEx(sys32, IntPtr.Zero, 0x00000800u); // LOAD_LIBRARY_SEARCH_SYSTEM32
                    if (_lib == IntPtr.Zero)
                    {
                        string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                        string nvsmi = System.IO.Path.Combine(pf, "NVIDIA Corporation\\NVSMI\\nvml.dll");
                        if (File.Exists(nvsmi)) _lib = LoadLibraryEx(nvsmi, IntPtr.Zero, 0x00000100u | 0x00000800u); // DLL_LOAD_DIR | SYSTEM32
                    }
                    if (_lib == IntPtr.Zero) return false;

                    var init = Bind<DInit>(_lib, "nvmlInit_v2");
                    _shutdown = Bind<DShutdown>(_lib, "nvmlShutdown");
                    _getCount = Bind<DGetCount>(_lib, "nvmlDeviceGetCount_v2");
                    _getHandle = Bind<DGetHandle>(_lib, "nvmlDeviceGetHandleByIndex_v2");
                    _getName = Bind<DGetName>(_lib, "nvmlDeviceGetName");
                    _getTemp = Bind<DGetTemp>(_lib, "nvmlDeviceGetTemperature");
                    _getClock = Bind<DGetClock>(_lib, "nvmlDeviceGetClockInfo");
                    _getFan = Bind<DGetFan>(_lib, "nvmlDeviceGetFanSpeed");
                    _getPower = Bind<DGetPower>(_lib, "nvmlDeviceGetPowerUsage");
                    _getPowerLim = Bind<DGetPower>(_lib, "nvmlDeviceGetEnforcedPowerLimit");
                    _getUtil = Bind<DGetUtil>(_lib, "nvmlDeviceGetUtilizationRates");
                    _getMem = Bind<DGetMem>(_lib, "nvmlDeviceGetMemoryInfo");

                    if (init != null && _getCount != null && _getHandle != null && init() == 0)
                    {
                        _inited = true;
                        return true;
                    }
                }
                catch { }
                Dispose();
                return false;
            }

            public List<NvmlLiveInfo> Poll()
            {
                var list = new List<NvmlLiveInfo>();
                if (!_inited) return list;
                try
                {
                    uint count;
                    if (_getCount(out count) != 0 || count == 0 || count > 8) return list;
                    for (uint i = 0; i < count; i++)
                    {
                        IntPtr dev;
                        if (_getHandle(i, out dev) != 0 || dev == IntPtr.Zero) continue;
                        var info = new NvmlLiveInfo();
                        if (_getName != null)
                        {
                            byte[] nb = new byte[96];
                            if (_getName(dev, nb, 96) == 0)
                            {
                                int z = Array.IndexOf(nb, (byte)0);
                                info.Name = Encoding.UTF8.GetString(nb, 0, z >= 0 ? z : nb.Length).Trim();
                            }
                        }
                        uint v;
                        if (_getTemp != null && _getTemp(dev, 0, out v) == 0) info.TempC = v;
                        if (_getClock != null && _getClock(dev, 0, out v) == 0) info.CoreMHz = (int)v;
                        if (_getClock != null && _getClock(dev, 2, out v) == 0) info.MemMHz = (int)v;
                        if (_getFan != null && _getFan(dev, out v) == 0) info.FanPct = (int)v;
                        if (_getPower != null && _getPower(dev, out v) == 0) info.PowerW = Math.Round(v / 1000.0, 1);
                        if (_getPowerLim != null && _getPowerLim(dev, out v) == 0) info.PowerLimitW = Math.Round(v / 1000.0, 0);
                        NvmlUtil ut;
                        if (_getUtil != null && _getUtil(dev, out ut) == 0) info.GpuUtilPct = (int)ut.gpu;
                        NvmlMem mem;
                        if (_getMem != null && _getMem(dev, out mem) == 0)
                        {
                            info.VramTotalMB = (long)(mem.total / (1024UL * 1024UL));
                            info.VramUsedMB = (long)(mem.used / (1024UL * 1024UL));
                        }
                        list.Add(info);
                    }
                }
                catch { }
                return list;
            }

            public void Dispose()
            {
                if (_inited && _shutdown != null) { try { _shutdown(); } catch { } }
                _inited = false;
                if (_lib != IntPtr.Zero) { FreeLibrary(_lib); _lib = IntPtr.Zero; }
            }
        }
    }
    #endregion

    #region Data Models & Settings
    [DataContract]
    public class AppSettings
    {
        [DataMember] public int IntervalMs = 1500;
        [DataMember] public bool AlwaysOnTop = false;
        [DataMember] public bool MinimizeToTray = true;
        [DataMember] public bool EnableAlerts = true;
        [DataMember] public double AlertTempC = 78.0;
        [DataMember] public double AlertSsdTempC = 65.0;
        [DataMember] public double AlertMinChargeW = 15.0;
        [DataMember] public bool EnablePing = true;
        [DataMember] public string ActiveTab = "Overview";
        [DataMember] public List<string> PinnedSensors = new List<string> { "cpu.load", "tz.max", "bat.watts", "ssd0.temp" };
    }

    [DataContract]
    public class HealthHistoryEntry
    {
        [DataMember] public string Timestamp = "";
        [DataMember] public double BatteryFullWh;
        [DataMember] public double BatteryHealthPct;
        [DataMember] public int BatteryCycles;
        [DataMember] public int SsdHealthPct;
        [DataMember] public double SsdWrittenGB;
        [DataMember] public double SsdReadGB;
        [DataMember] public ulong SsdPowerOnHours;
    }

    public class CoreSample
    {
        public string Id;
        public int LoadPct;
        public int FreqMHz;
        public int FreqPct;
    }

    public class ThermalSample
    {
        public string Name;
        public double TempC;
    }

    public class VolumeInfo
    {
        public string Drive;
        public string Label;
        public string FileSystem;
        public double SizeGB;
        public double FreeGB;
        public double UsedGB;
        public double UsedPct;
    }

    public class DiskDeviceInfo
    {
        public string DeviceId;
        public string Model;
        public double SizeGB;
        public string InterfaceType;
        public string HealthStatus = "Healthy";
    }

    public class DriveSmartSnapshot
    {
        public string DeviceId;
        public string Model;
        public double SizeGB;
        public string InterfaceType;
        public string HealthStatus = "Healthy";
        public bool HasSmart;
        public int HealthPct;
        public double TempC;
        public int AvailableSparePct;
        public int SpareThresholdPct;
        public int PercentageUsed;
        public double DataReadGB;
        public double DataWrittenGB;
        public ulong PowerCycles;
        public ulong PowerOnHours;
        public ulong UnsafeShutdowns;
        public ulong MediaErrors;
        public byte CriticalWarning;
    }

    public class ProcessSample
    {
        public int Pid;
        public string Name;
        public double CpuPct;
        public double RamMB;
        public int GpuPct;
    }

    public class GpuDeviceInfo
    {
        public string Name = "";
        public string LuidKey = "";
        public string Driver = "";
        public string DisplayMode = "";
        public long TotalVramMB;
        public long TotalSharedMB;
        public bool IsDedicated;
    }

    public class GpuLiveSnapshot
    {
        public string Name = "";
        public string LuidKey = "";
        public bool IsDedicated;
        public long TotalVramMB;
        public long DedicatedUsedMB;
        public long SharedUsedMB;
        public int LoadPct;
        public int Engine3DPct;
        public int EngineComputePct;
        public int EngineVideoPct;
        public int EngineCopyPct;
        public bool HasNvml;
        public double TempC;
        public int CoreMHz;
        public int MemMHz;
        public int FanPct = -1;
        public double PowerW;
        public double PowerLimitW;
    }

    public class NpuDeviceInfo
    {
        public string Name = "";
        public string LuidKey = "";
        public string Manufacturer = "";
        public string DriverVersion = "";
        public string DriverDate = "";
        public string DeviceId = "";
        public string Status = "";
        public long TotalSharedMB;
    }

    public class NpuLiveSnapshot
    {
        public string Name = "";
        public string LuidKey = "";
        public string Manufacturer = "";
        public string DriverVersion = "";
        public string DriverDate = "";
        public string Status = "OK";
        public long TotalSharedMB;
        public long SharedUsedMB;
        public long DedicatedUsedMB;
        public int LoadPct;
        public int ComputePct;
        public int ActiveTasks;
    }

    public class SystemSummary
    {
        public string Hostname = Environment.MachineName;
        public string Manufacturer = "";
        public string Model = "";
        public string Family = "";
        public string Board = "";
        public string BiosVersion = "";
        public string BiosDate = "";
        public string OsName = "";
        public string OsBuild = "";
        public string OsArch = "";
        public DateTime LastBoot = DateTime.Now;
        public string CpuName = "";
        public string CpuCaption = "";
        public int CpuCores;
        public int CpuThreads;
        public int CpuMaxMHz;
        public int L2CacheKB;
        public double TotalRamGB;
        public int RamSpeedMTs;
        public string GpuName = "";
        public string GpuDriver = "";
        public string DisplayMode = "";
        public List<GpuDeviceInfo> Gpus = new List<GpuDeviceInfo>();
        public List<NpuDeviceInfo> Npus = new List<NpuDeviceInfo>();
        public bool HasBattery = true;
        public string BatteryName = "System Battery";
        public double BatteryDesignWh;
        public double BatteryFullWh;
        public double BatteryHealthPct;
        public int BatteryCycles;
        public List<string> Drives = new List<string>();
        public List<DiskDeviceInfo> DiskDevices = new List<DiskDeviceInfo>();
        public List<string> Networks = new List<string>();
        public List<VolumeInfo> Volumes = new List<VolumeInfo>();
    }

    public class TelemetrySnapshot
    {
        public DateTime Timestamp;
        public double PollMs;
        public string Uptime = "";
        public string PowerMode = "Balanced";

        public int CpuLoadPct;
        public int CpuFreqMHz;
        public List<CoreSample> Cores = new List<CoreSample>();

        public int GpuLoadPct;
        public int Gpu3DPct;
        public int GpuComputePct;
        public int GpuVideoPct;
        public int GpuCopyPct;
        public int GpuSharedMB;
        public long GpuDedicatedUsedMB;
        public long GpuDedicatedTotalMB;
        public double GpuMaxTempC;
        public double GpuTotalPowerW;
        public List<GpuLiveSnapshot> Gpus = new List<GpuLiveSnapshot>();

        public int NpuLoadPct;
        public long NpuSharedMB;
        public List<NpuLiveSnapshot> Npus = new List<NpuLiveSnapshot>();

        public double MemTotalGB;
        public double MemUsedGB;
        public double MemFreeGB;
        public double MemUsedPct;
        public double MemCommitGB;
        public double MemCachedGB;

        public double TempMaxC;
        public double TempAvgC;
        public List<ThermalSample> Thermals = new List<ThermalSample>();

        public string BatState = "IDLE";
        public bool PowerOnline;
        public int BatPct;
        public double BatWatts;
        public double BatVolts;
        public double BatAmps;
        public double BatRemWh;
        public double BatFullWh;
        public double? BatEtaHours;

        public double DiskReadMBs;
        public double DiskWriteMBs;
        public int DiskBusyPct;
        public List<DriveSmartSnapshot> DrivesSmart = new List<DriveSmartSnapshot>();

        public double NetDownMbps;
        public double NetUpMbps;
        public NativeWin32.WifiLiveInfo Wifi = new NativeWin32.WifiLiveInfo();
        public string LocalIp = "--";
        public string GatewayIp = "--";
        public long? PingMs;

        public List<ProcessSample> Processes = new List<ProcessSample>();
    }

    public class SensorStat
    {
        public string Key;
        public string Group;
        public string Name;
        public string Unit;
        public string ColorHex;
        public double Current;
        public double Min;
        public double Max;
        public double Sum;
        public int Count;
        public List<double> Samples = new List<double>();
        public double Average { get { return Count > 0 ? Sum / Count : 0; } }
    }
    #endregion

    #region Telemetry Collector
    public class TelemetryCollector : IDisposable
    {
        public SystemSummary Summary { get; private set; }

        IntPtr _pdhQuery = IntPtr.Zero;
        IntPtr _cTz = IntPtr.Zero, _cGpuEng = IntPtr.Zero, _cGpuMem = IntPtr.Zero, _cGpuDedMem = IntPtr.Zero;
        IntPtr _cDiskR = IntPtr.Zero, _cDiskW = IntPtr.Zero, _cDiskBusy = IntPtr.Zero, _cProcWsPriv = IntPtr.Zero;
        readonly NativeWin32.NvmlBridge _nvml = new NativeWin32.NvmlBridge();
        bool _nvmlTried = false;
        bool _pdhPrimed = false;
        IntPtr _pdhBuf = IntPtr.Zero;
        int _pdhBufSize = 0;

        long[] _prevIdle, _prevKernel, _prevUser;
        long _prevNetRx = -1, _prevNetTx = -1;
        DateTime _prevNetTime = DateTime.MinValue;
        readonly Dictionary<int, TimeSpan> _prevProcCpu = new Dictionary<int, TimeSpan>();
        DateTime _prevProcTime = DateTime.MinValue;

        void EnsurePdh()
        {
            if (_pdhQuery != IntPtr.Zero) return;
            try
            {
                if (NativeWin32.PdhOpenQuery(IntPtr.Zero, IntPtr.Zero, out _pdhQuery) == 0)
                {
                    NativeWin32.PdhAddEnglishCounter(_pdhQuery, @"\Thermal Zone Information(*)\High Precision Temperature", IntPtr.Zero, out _cTz);
                    NativeWin32.PdhAddEnglishCounter(_pdhQuery, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out _cGpuEng);
                    NativeWin32.PdhAddEnglishCounter(_pdhQuery, @"\GPU Adapter Memory(*)\Shared Usage", IntPtr.Zero, out _cGpuMem);
                    NativeWin32.PdhAddEnglishCounter(_pdhQuery, @"\GPU Adapter Memory(*)\Dedicated Usage", IntPtr.Zero, out _cGpuDedMem);
                    NativeWin32.PdhAddEnglishCounter(_pdhQuery, @"\PhysicalDisk(_Total)\Disk Read Bytes/sec", IntPtr.Zero, out _cDiskR);
                    NativeWin32.PdhAddEnglishCounter(_pdhQuery, @"\PhysicalDisk(_Total)\Disk Write Bytes/sec", IntPtr.Zero, out _cDiskW);
                    NativeWin32.PdhAddEnglishCounter(_pdhQuery, @"\PhysicalDisk(_Total)\% Disk Time", IntPtr.Zero, out _cDiskBusy);
                    NativeWin32.PdhAddEnglishCounter(_pdhQuery, @"\Process V2(*)\Working Set - Private", IntPtr.Zero, out _cProcWsPriv);
                    NativeWin32.PdhCollectQueryData(_pdhQuery);
                    _pdhPrimed = true;
                }
            }
            catch { }
        }

        IntPtr GetPdhBuffer(int bytesNeeded)
        {
            const int MaxPdhBytes = 16 * 1024 * 1024;
            if (bytesNeeded <= 0 || bytesNeeded > MaxPdhBytes) return IntPtr.Zero;
            if (bytesNeeded > _pdhBufSize)
            {
                if (_pdhBuf != IntPtr.Zero) Marshal.FreeHGlobal(_pdhBuf);
                _pdhBufSize = Math.Min(MaxPdhBytes, Math.Max(bytesNeeded + 4096, 32768));
                _pdhBuf = Marshal.AllocHGlobal(_pdhBufSize);
            }
            return _pdhBuf;
        }

        public void Dispose()
        {
            _nvml.Dispose();
            if (_pdhQuery != IntPtr.Zero) { NativeWin32.PdhCloseQuery(_pdhQuery); _pdhQuery = IntPtr.Zero; }
            if (_pdhBuf != IntPtr.Zero) { Marshal.FreeHGlobal(_pdhBuf); _pdhBuf = IntPtr.Zero; _pdhBufSize = 0; }
        }

        public SystemSummary LoadSummary()
        {
            var s = new SystemSummary();
            try
            {
                using (var q = new ManagementObjectSearcher("SELECT Manufacturer, Model, SystemFamily, TotalPhysicalMemory FROM Win32_ComputerSystem"))
                {
                    foreach (ManagementObject o in q.Get())
                    {
                        s.Manufacturer = SafeStr(o["Manufacturer"]);
                        s.Model = SafeStr(o["Model"]);
                        s.Family = SafeStr(o["SystemFamily"]);
                        s.TotalRamGB = Math.Round(SafeDbl(o["TotalPhysicalMemory"]) / (1024.0 * 1024.0 * 1024.0), 2);
                        break;
                    }
                }
            }
            catch { }

            try
            {
                using (var q = new ManagementObjectSearcher("SELECT Manufacturer, Product FROM Win32_BaseBoard"))
                {
                    foreach (ManagementObject o in q.Get())
                    {
                        s.Board = (SafeStr(o["Manufacturer"]) + " " + SafeStr(o["Product"])).Trim();
                        break;
                    }
                }
            }
            catch { }

            try
            {
                using (var q = new ManagementObjectSearcher("SELECT SMBIOSBIOSVersion, ReleaseDate FROM Win32_BIOS"))
                {
                    foreach (ManagementObject o in q.Get())
                    {
                        s.BiosVersion = SafeStr(o["SMBIOSBIOSVersion"]);
                        string rd = SafeStr(o["ReleaseDate"]);
                        if (rd.Length >= 8) { try { s.BiosDate = ManagementDateTimeConverter.ToDateTime(rd).ToString("yyyy-MM-dd"); } catch { } }
                        break;
                    }
                }
            }
            catch { }

            try
            {
                using (var q = new ManagementObjectSearcher("SELECT Caption, BuildNumber, OSArchitecture, LastBootUpTime FROM Win32_OperatingSystem"))
                {
                    foreach (ManagementObject o in q.Get())
                    {
                        s.OsName = SafeStr(o["Caption"]);
                        s.OsBuild = SafeStr(o["BuildNumber"]);
                        s.OsArch = SafeStr(o["OSArchitecture"]);
                        string lb = SafeStr(o["LastBootUpTime"]);
                        if (lb.Length >= 8) { try { s.LastBoot = ManagementDateTimeConverter.ToDateTime(lb); } catch { } }
                        break;
                    }
                }
            }
            catch { }

            try
            {
                using (var q = new ManagementObjectSearcher("SELECT Name, Caption, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed, L2CacheSize FROM Win32_Processor"))
                {
                    foreach (ManagementObject o in q.Get())
                    {
                        s.CpuName = SafeStr(o["Name"]).Trim();
                        s.CpuCaption = SafeStr(o["Caption"]);
                        s.CpuCores = SafeInt(o["NumberOfCores"]);
                        s.CpuThreads = SafeInt(o["NumberOfLogicalProcessors"]);
                        s.CpuMaxMHz = SafeInt(o["MaxClockSpeed"]);
                        s.L2CacheKB = SafeInt(o["L2CacheSize"]);
                        break;
                    }
                }
            }
            catch { }

            try
            {
                using (var q = new ManagementObjectSearcher("SELECT ConfiguredClockSpeed, Speed FROM Win32_PhysicalMemory"))
                {
                    foreach (ManagementObject o in q.Get())
                    {
                        int spd = SafeInt(o["ConfiguredClockSpeed"]);
                        if (spd <= 0) spd = SafeInt(o["Speed"]);
                        if (spd > 0) { s.RamSpeedMTs = spd; break; }
                    }
                }
            }
            catch { }

            try
            {
                var dxgi = NativeWin32.EnumerateDxgiGpus();
                var wmiControllers = new List<Tuple<string, string, string>>();
                using (var q = new ManagementObjectSearcher("SELECT Name, DriverVersion, CurrentHorizontalResolution, CurrentVerticalResolution, CurrentRefreshRate FROM Win32_VideoController"))
                using (var col = q.Get())
                {
                    foreach (ManagementObject o in col)
                    {
                        using (o)
                        {
                            string nm = SafeStr(o["Name"]).Trim();
                            string drv = SafeStr(o["DriverVersion"]);
                            int w = SafeInt(o["CurrentHorizontalResolution"]);
                            int h = SafeInt(o["CurrentVerticalResolution"]);
                            int hz = SafeInt(o["CurrentRefreshRate"]);
                            string dm = (w > 0 && h > 0) ? string.Format("{0}x{1} @ {2} Hz", w, h, hz) : "";
                            wmiControllers.Add(Tuple.Create(nm, drv, dm));
                        }
                    }
                }

                if (dxgi.Count > 0)
                {
                    foreach (var d in dxgi)
                    {
                        var match = wmiControllers.FirstOrDefault(w => string.Equals(w.Item1, d.Name, StringComparison.OrdinalIgnoreCase) || w.Item1.IndexOf(d.Name, StringComparison.OrdinalIgnoreCase) >= 0);
                        s.Gpus.Add(new GpuDeviceInfo
                        {
                            Name = d.Name,
                            LuidKey = d.LuidKey,
                            TotalVramMB = d.DedicatedVramMB,
                            TotalSharedMB = d.SharedSystemMB,
                            IsDedicated = d.IsDedicated,
                            Driver = match != null ? match.Item2 : "",
                            DisplayMode = match != null ? match.Item3 : ""
                        });
                    }
                    // Order dedicated GPUs first
                    s.Gpus = s.Gpus.OrderByDescending(g => g.IsDedicated).ThenByDescending(g => g.TotalVramMB).ToList();
                }
                else
                {
                    foreach (var w in wmiControllers)
                    {
                        s.Gpus.Add(new GpuDeviceInfo { Name = w.Item1, Driver = w.Item2, DisplayMode = w.Item3 });
                    }
                }

                if (s.Gpus.Count > 0)
                {
                    var primary = s.Gpus[0];
                    var withDisp = s.Gpus.FirstOrDefault(g => !string.IsNullOrEmpty(g.DisplayMode));
                    s.GpuName = primary.Name;
                    s.GpuDriver = primary.Driver;
                    s.DisplayMode = withDisp != null ? withDisp.DisplayMode : primary.DisplayMode;
                }
            }
            catch { }

            try
            {
                var dxNpus = NativeWin32.EnumerateDxCoreNpus();
                var pnpNpus = new List<Tuple<string, string, string, string>>();
                using (var pq = new ManagementObjectSearcher("SELECT Name, Manufacturer, DeviceID, Status FROM Win32_PnPEntity WHERE PNPClass = 'ComputeAccelerator'"))
                using (var pcol = pq.Get())
                {
                    foreach (ManagementObject o in pcol)
                    {
                        using (o)
                        {
                            pnpNpus.Add(Tuple.Create(SafeStr(o["Name"]).Trim(), SafeStr(o["Manufacturer"]).Trim(), SafeStr(o["DeviceID"]).Trim(), SafeStr(o["Status"]).Trim()));
                        }
                    }
                }
                var drvNpus = new List<Tuple<string, string, string, string>>();
                using (var dq = new ManagementObjectSearcher("SELECT DeviceName, Manufacturer, DriverVersion, DriverDate FROM Win32_PnPSignedDriver WHERE DeviceClass = 'ComputeAccelerator'"))
                using (var dcol = dq.Get())
                {
                    foreach (ManagementObject o in dcol)
                    {
                        using (o)
                        {
                            string rawDate = SafeStr(o["DriverDate"]);
                            string fmtDate = "";
                            try { if (!string.IsNullOrEmpty(rawDate)) fmtDate = ManagementDateTimeConverter.ToDateTime(rawDate).ToString("yyyy-MM-dd"); } catch { }
                            drvNpus.Add(Tuple.Create(SafeStr(o["DeviceName"]).Trim(), SafeStr(o["Manufacturer"]).Trim(), SafeStr(o["DriverVersion"]).Trim(), fmtDate));
                        }
                    }
                }

                foreach (var dx in dxNpus)
                {
                    var pMatch = pnpNpus.FirstOrDefault(p => string.Equals(p.Item1, dx.Name, StringComparison.OrdinalIgnoreCase) || p.Item1.IndexOf(dx.Name, StringComparison.OrdinalIgnoreCase) >= 0 || dx.Name.IndexOf(p.Item1, StringComparison.OrdinalIgnoreCase) >= 0);
                    var dMatch = drvNpus.FirstOrDefault(d => string.Equals(d.Item1, dx.Name, StringComparison.OrdinalIgnoreCase) || d.Item1.IndexOf(dx.Name, StringComparison.OrdinalIgnoreCase) >= 0 || dx.Name.IndexOf(d.Item1, StringComparison.OrdinalIgnoreCase) >= 0);
                    s.Npus.Add(new NpuDeviceInfo
                    {
                        Name = dx.Name,
                        LuidKey = dx.LuidKey,
                        TotalSharedMB = dx.SharedSystemMB,
                        Manufacturer = dMatch != null && !string.IsNullOrEmpty(dMatch.Item2) ? dMatch.Item2 : (pMatch != null ? pMatch.Item2 : ""),
                        DriverVersion = dMatch != null && !string.IsNullOrEmpty(dMatch.Item3) ? dMatch.Item3 : dx.DriverVersion,
                        DriverDate = dMatch != null ? dMatch.Item4 : "",
                        DeviceId = pMatch != null ? pMatch.Item3 : "",
                        Status = pMatch != null && !string.IsNullOrEmpty(pMatch.Item4) ? pMatch.Item4 : "OK"
                    });
                }

                foreach (var p in pnpNpus)
                {
                    if (string.IsNullOrEmpty(p.Item1)) continue;
                    if (s.Npus.Any(x => string.Equals(x.Name, p.Item1, StringComparison.OrdinalIgnoreCase) || x.Name.IndexOf(p.Item1, StringComparison.OrdinalIgnoreCase) >= 0)) continue;
                    var dMatch = drvNpus.FirstOrDefault(d => string.Equals(d.Item1, p.Item1, StringComparison.OrdinalIgnoreCase));
                    s.Npus.Add(new NpuDeviceInfo
                    {
                        Name = p.Item1,
                        Manufacturer = !string.IsNullOrEmpty(p.Item2) ? p.Item2 : (dMatch != null ? dMatch.Item2 : ""),
                        DriverVersion = dMatch != null ? dMatch.Item3 : "",
                        DriverDate = dMatch != null ? dMatch.Item4 : "",
                        DeviceId = p.Item3,
                        Status = string.IsNullOrEmpty(p.Item4) ? "OK" : p.Item4
                    });
                }
            }
            catch { }

            try
            {
                var healthByModel = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    using (var pq = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage", "SELECT FriendlyName, HealthStatus FROM MSFT_PhysicalDisk"))
                    {
                        foreach (ManagementObject po in pq.Get())
                        {
                            string fn = SafeStr(po["FriendlyName"]).Trim();
                            int hs = SafeInt(po["HealthStatus"]);
                            string hsStr = hs == 0 ? "Healthy" : (hs == 1 ? "Warning" : (hs == 2 ? "Unhealthy" : "Healthy"));
                            if (!string.IsNullOrEmpty(fn)) healthByModel[fn] = hsStr;
                        }
                    }
                }
                catch { }

                using (var q = new ManagementObjectSearcher("SELECT DeviceID, Model, Size, InterfaceType FROM Win32_DiskDrive"))
                {
                    foreach (ManagementObject o in q.Get())
                    {
                        string devId = SafeStr(o["DeviceID"]);
                        string model = SafeStr(o["Model"]).Trim();
                        string iface = SafeStr(o["InterfaceType"]);
                        double gb = Math.Round(SafeDbl(o["Size"]) / (1024.0 * 1024.0 * 1024.0), 1);
                        string health = healthByModel.ContainsKey(model) ? healthByModel[model] : "Healthy";
                        s.Drives.Add(string.Format("{0} ({1:0.0} GB {2})", model, gb, iface));
                        s.DiskDevices.Add(new DiskDeviceInfo { DeviceId = devId, Model = model, SizeGB = gb, InterfaceType = iface, HealthStatus = health });
                    }
                }
            }
            catch { }

            try
            {
                using (var q = new ManagementObjectSearcher("SELECT DeviceID, VolumeName, FileSystem, Size, FreeSpace FROM Win32_LogicalDisk WHERE DriveType=3"))
                {
                    foreach (ManagementObject o in q.Get())
                    {
                        double sizeGB = Math.Round(SafeDbl(o["Size"]) / (1024.0 * 1024.0 * 1024.0), 1);
                        double freeGB = Math.Round(SafeDbl(o["FreeSpace"]) / (1024.0 * 1024.0 * 1024.0), 1);
                        double usedGB = Math.Round(sizeGB - freeGB, 1);
                        s.Volumes.Add(new VolumeInfo
                        {
                            Drive = SafeStr(o["DeviceID"]),
                            Label = SafeStr(o["VolumeName"]),
                            FileSystem = SafeStr(o["FileSystem"]),
                            SizeGB = sizeGB,
                            FreeGB = freeGB,
                            UsedGB = usedGB,
                            UsedPct = sizeGB > 0 ? Math.Round((usedGB / sizeGB) * 100.0, 1) : 0
                        });
                    }
                }
            }
            catch { }

            try
            {
                using (var q = new ManagementObjectSearcher("SELECT Name, Speed FROM Win32_NetworkAdapter WHERE PhysicalAdapter=True AND NetEnabled=True"))
                {
                    foreach (ManagementObject o in q.Get())
                    {
                        double mbps = Math.Round(SafeDbl(o["Speed"]) / 1000000.0, 0);
                        s.Networks.Add(string.Format("{0} ({1:0} Mbps)", SafeStr(o["Name"]), mbps));
                    }
                }
            }
            catch { }

            try
            {
                using (var q = new ManagementObjectSearcher(@"root\wmi", "SELECT DeviceName, ManufactureName, DesignedCapacity FROM BatteryStaticData"))
                {
                    foreach (ManagementObject o in q.Get())
                    {
                        string bn = (SafeStr(o["ManufactureName"]) + " " + SafeStr(o["DeviceName"])).Trim();
                        if (!string.IsNullOrEmpty(bn)) s.BatteryName = bn;
                        double cap = SafeDbl(o["DesignedCapacity"]);
                        if (cap > 0 && cap < 500000) s.BatteryDesignWh = Math.Round(cap / 1000.0, 2);
                        break;
                    }
                }
            }
            catch { }

            try
            {
                using (var q = new ManagementObjectSearcher(@"root\wmi", "SELECT FullChargedCapacity FROM BatteryFullChargedCapacity"))
                {
                    foreach (ManagementObject o in q.Get())
                    {
                        double cap = SafeDbl(o["FullChargedCapacity"]);
                        if (cap > 0 && cap < 500000) s.BatteryFullWh = Math.Round(cap / 1000.0, 2);
                        break;
                    }
                }
            }
            catch { }

            if (s.BatteryDesignWh > 0 && s.BatteryFullWh > 0)
                s.BatteryHealthPct = Math.Round((s.BatteryFullWh / s.BatteryDesignWh) * 100.0, 1);

            try
            {
                using (var q = new ManagementObjectSearcher(@"root\wmi", "SELECT CycleCount FROM BatteryCycleCount"))
                {
                    foreach (ManagementObject o in q.Get())
                    {
                        s.BatteryCycles = SafeInt(o["CycleCount"]);
                        break;
                    }
                }
            }
            catch { }

            var pwrStat = System.Windows.Forms.SystemInformation.PowerStatus;
            bool noSysBat = (pwrStat.BatteryChargeStatus & System.Windows.Forms.BatteryChargeStatus.NoSystemBattery) != 0;
            s.HasBattery = !noSysBat || s.BatteryDesignWh > 0 || s.BatteryFullWh > 0;

            Summary = s;
            EnsurePdh();
            if (!_nvmlTried) { _nvmlTried = true; _nvml.TryInit(); }
            GC.Collect();
            GC.WaitForPendingFinalizers();
            return s;
        }

        public TelemetrySnapshot Poll(bool includePing, bool includeProcesses)
        {
            var sw = Stopwatch.StartNew();
            EnsurePdh();
            var t = new TelemetrySnapshot { Timestamp = DateTime.Now, PowerMode = NativeWin32.GetPowerModeName() };

            if (Summary != null)
            {
                TimeSpan up = DateTime.Now - Summary.LastBoot;
                t.Uptime = string.Format("{0}d {1:D2}h {2:D2}m", (int)up.TotalDays, up.Hours, up.Minutes);
                t.BatFullWh = Summary.BatteryFullWh;
            }

            // 1. Battery via direct IOCTL (0 WMI)
            NativeWin32.BATTERY_STATUS bs;
            if (NativeWin32.TryReadBattery(out bs))
            {
                uint st = bs.PowerState;
                t.PowerOnline = (st & 0x1) != 0;
                bool isDischarging = (st & 0x2) != 0;
                bool isCharging = (st & 0x4) != 0;
                bool validRate = bs.Rate != int.MinValue && Math.Abs(bs.Rate) < 500000;
                if (bs.Voltage > 0 && bs.Voltage < 100000) t.BatVolts = Math.Round(bs.Voltage / 1000.0, 3);
                if (bs.Capacity < 500000) t.BatRemWh = Math.Round(bs.Capacity / 1000.0, 2);

                if (isCharging)
                {
                    t.BatState = "CHARGING";
                    double mw = (validRate && bs.Rate > 0) ? bs.Rate : 0;
                    t.BatWatts = Math.Round(mw / 1000.0, 2);
                    if (t.BatWatts > 0 && t.BatFullWh > t.BatRemWh) t.BatEtaHours = (t.BatFullWh - t.BatRemWh) / t.BatWatts;
                }
                else if (isDischarging)
                {
                    t.BatState = "DISCHARGING";
                    double mw = validRate ? Math.Abs(bs.Rate) : 0;
                    t.BatWatts = Math.Round(mw / 1000.0, 2);
                    if (t.BatWatts > 0 && t.BatRemWh > 0) t.BatEtaHours = t.BatRemWh / t.BatWatts;
                }
                else if (t.PowerOnline)
                {
                    t.BatState = "PLUGGED IN";
                }
                if (t.BatVolts > 0) t.BatAmps = Math.Round(t.BatWatts / t.BatVolts, 2);
            }

            var pwrStatus = System.Windows.Forms.SystemInformation.PowerStatus;
            t.BatPct = (int)Math.Round(pwrStatus.BatteryLifePercent * 100.0);
            if (t.BatPct <= 0 && t.BatFullWh > 0) t.BatPct = Math.Min(100, (int)Math.Round((t.BatRemWh / t.BatFullWh) * 100.0));

            // 2. Memory via GlobalMemoryStatusEx + GetPerformanceInfo (0 WMI)
            var memEx = new NativeWin32.MEMORYSTATUSEX();
            if (NativeWin32.GlobalMemoryStatusEx(memEx))
            {
                t.MemTotalGB = Math.Round(memEx.ullTotalPhys / (1024.0 * 1024.0 * 1024.0), 2);
                t.MemFreeGB = Math.Round(memEx.ullAvailPhys / (1024.0 * 1024.0 * 1024.0), 2);
                t.MemUsedGB = Math.Round(t.MemTotalGB - t.MemFreeGB, 2);
                t.MemUsedPct = t.MemTotalGB > 0 ? Math.Round((t.MemUsedGB / t.MemTotalGB) * 100.0, 1) : 0;
            }
            NativeWin32.PERFORMANCE_INFORMATION pi = new NativeWin32.PERFORMANCE_INFORMATION();
            pi.cb = Marshal.SizeOf(pi);
            if (NativeWin32.GetPerformanceInfo(out pi, pi.cb))
            {
                double page = pi.PageSize.ToInt64();
                t.MemCommitGB = Math.Round((pi.CommitTotal.ToInt64() * page) / (1024.0 * 1024.0 * 1024.0), 2);
                t.MemCachedGB = Math.Round((pi.SystemCache.ToInt64() * page) / (1024.0 * 1024.0 * 1024.0), 2);
            }

            // 3. CPU per-core load & clock via NtQuerySystemInformation + CallNtPowerInformation (0 WMI)
            try
            {
                int n = Math.Max(1, Environment.ProcessorCount);
                int szCpu = Marshal.SizeOf(typeof(NativeWin32.SYSTEM_PROCESSOR_PERFORMANCE_INFORMATION));
                int szPwr = Marshal.SizeOf(typeof(NativeWin32.PROCESSOR_POWER_INFORMATION));
                IntPtr pCpu = Marshal.AllocHGlobal(szCpu * n);
                IntPtr pPwr = Marshal.AllocHGlobal(szPwr * n);
                try
                {
                    if (_prevIdle == null)
                    {
                        int ret0;
                        if (NativeWin32.NtQuerySystemInformation(8, pCpu, szCpu * n, out ret0) == 0)
                        {
                            _prevIdle = new long[n]; _prevKernel = new long[n]; _prevUser = new long[n];
                            for (int i = 0; i < n; i++)
                            {
                                var sp = (NativeWin32.SYSTEM_PROCESSOR_PERFORMANCE_INFORMATION)Marshal.PtrToStructure(new IntPtr(pCpu.ToInt64() + i * szCpu), typeof(NativeWin32.SYSTEM_PROCESSOR_PERFORMANCE_INFORMATION));
                                _prevIdle[i] = sp.IdleTime; _prevKernel[i] = sp.KernelTime; _prevUser[i] = sp.UserTime;
                            }
                            System.Threading.Thread.Sleep(120);
                        }
                    }

                    int ret1;
                    bool gotCpu = NativeWin32.NtQuerySystemInformation(8, pCpu, szCpu * n, out ret1) == 0;
                    bool gotPwr = NativeWin32.CallNtPowerInformation(11, IntPtr.Zero, 0, pPwr, (uint)(szPwr * n)) == 0;

                    long sumTotal = 0, sumIdle = 0;
                    int sumFreq = 0;
                    for (int i = 0; i < n; i++)
                    {
                        int loadPct = 0, curMhz = 0, maxMhz = 1;
                        if (gotCpu && _prevIdle != null)
                        {
                            var sp = (NativeWin32.SYSTEM_PROCESSOR_PERFORMANCE_INFORMATION)Marshal.PtrToStructure(new IntPtr(pCpu.ToInt64() + i * szCpu), typeof(NativeWin32.SYSTEM_PROCESSOR_PERFORMANCE_INFORMATION));
                            long dIdle = sp.IdleTime - _prevIdle[i];
                            long dTot = (sp.KernelTime - _prevKernel[i]) + (sp.UserTime - _prevUser[i]);
                            _prevIdle[i] = sp.IdleTime; _prevKernel[i] = sp.KernelTime; _prevUser[i] = sp.UserTime;
                            if (dTot > 0)
                            {
                                loadPct = Math.Max(0, Math.Min(100, (int)Math.Round(((dTot - dIdle) * 100.0) / dTot)));
                                sumTotal += dTot; sumIdle += dIdle;
                            }
                        }
                        if (gotPwr)
                        {
                            var pw = (NativeWin32.PROCESSOR_POWER_INFORMATION)Marshal.PtrToStructure(new IntPtr(pPwr.ToInt64() + i * szPwr), typeof(NativeWin32.PROCESSOR_POWER_INFORMATION));
                            curMhz = (int)pw.CurrentMhz;
                            maxMhz = Math.Max(1, (int)pw.MaxMhz);
                            sumFreq += curMhz;
                        }
                        t.Cores.Add(new CoreSample
                        {
                            Id = "0," + i,
                            LoadPct = loadPct,
                            FreqMHz = curMhz,
                            FreqPct = (int)Math.Round((curMhz * 100.0) / maxMhz)
                        });
                    }
                    t.CpuLoadPct = sumTotal > 0 ? Math.Max(0, Math.Min(100, (int)Math.Round(((sumTotal - sumIdle) * 100.0) / sumTotal))) : 0;
                    t.CpuFreqMHz = n > 0 ? sumFreq / n : 0;
                }
                finally
                {
                    Marshal.FreeHGlobal(pCpu);
                    Marshal.FreeHGlobal(pPwr);
                }
            }
            catch { }

            // 4 & 5 & 6a. Thermals, GPU, Disk Throughput via persistent PDH (0 WMI)
            var gpuByPid = new Dictionary<int, int>();
            if (_pdhQuery != IntPtr.Zero)
            {
                try
                {
                    if (!_pdhPrimed) { NativeWin32.PdhCollectQueryData(_pdhQuery); System.Threading.Thread.Sleep(100); _pdhPrimed = true; }
                    NativeWin32.PdhCollectQueryData(_pdhQuery);
                    int itemSz = Marshal.SizeOf(typeof(NativeWin32.PDH_FMT_COUNTERVALUE_ITEM));

                    // Thermals
                    uint szTz = 0, cntTz = 0;
                    NativeWin32.PdhGetFormattedCounterArray(_cTz, 0x200, ref szTz, ref cntTz, IntPtr.Zero);
                    if (szTz > 0 && cntTz > 0)
                    {
                        IntPtr buf = GetPdhBuffer((int)szTz);
                        if (NativeWin32.PdhGetFormattedCounterArray(_cTz, 0x200, ref szTz, ref cntTz, buf) == 0)
                        {
                            for (int i = 0; i < cntTz; i++)
                            {
                                var item = (NativeWin32.PDH_FMT_COUNTERVALUE_ITEM)Marshal.PtrToStructure(new IntPtr(buf.ToInt64() + i * itemSz), typeof(NativeWin32.PDH_FMT_COUNTERVALUE_ITEM));
                                if (item.CStatus == 0 && item.doubleValue > 2000)
                                {
                                    string nm = Marshal.PtrToStringUni(item.szName) ?? "";
                                    nm = nm.Replace("\\_SB.", "");
                                    t.Thermals.Add(new ThermalSample { Name = nm, TempC = Math.Round((item.doubleValue / 10.0) - 273.15, 1) });
                                }
                            }
                        }
                        t.Thermals = t.Thermals.OrderBy(z => z.Name, StringComparer.Ordinal).ToList();
                        if (t.Thermals.Count > 0)
                        {
                            t.TempMaxC = t.Thermals.Max(z => z.TempC);
                            t.TempAvgC = Math.Round(t.Thermals.Average(z => z.TempC), 1);
                        }
                    }

                    // Multi-GPU & NPU Engines & Memory (per LUID)
                    var gpuMap = new Dictionary<string, GpuLiveSnapshot>(StringComparer.OrdinalIgnoreCase);
                    var npuMap = new Dictionary<string, NpuLiveSnapshot>(StringComparer.OrdinalIgnoreCase);
                    var npuPids = new Dictionary<string, HashSet<int>>(StringComparer.OrdinalIgnoreCase);
                    if (Summary != null)
                    {
                        foreach (var g in Summary.Gpus)
                        {
                            if (!string.IsNullOrEmpty(g.LuidKey) && !gpuMap.ContainsKey(g.LuidKey))
                            {
                                gpuMap[g.LuidKey] = new GpuLiveSnapshot
                                {
                                    Name = g.Name, LuidKey = g.LuidKey, IsDedicated = g.IsDedicated, TotalVramMB = g.TotalVramMB
                                };
                            }
                        }
                        for (int ni = 0; ni < Summary.Npus.Count; ni++)
                        {
                            var np = Summary.Npus[ni];
                            string nKey = !string.IsNullOrEmpty(np.LuidKey) ? np.LuidKey : ("wmi_npu_" + ni);
                            if (!npuMap.ContainsKey(nKey))
                            {
                                npuMap[nKey] = new NpuLiveSnapshot
                                {
                                    Name = np.Name,
                                    LuidKey = np.LuidKey,
                                    Manufacturer = np.Manufacturer,
                                    DriverVersion = np.DriverVersion,
                                    DriverDate = np.DriverDate,
                                    Status = np.Status,
                                    TotalSharedMB = np.TotalSharedMB
                                };
                                npuPids[nKey] = new HashSet<int>();
                            }
                        }
                    }

                    uint szGpu = 0, cntGpu = 0;
                    NativeWin32.PdhGetFormattedCounterArray(_cGpuEng, 0x200, ref szGpu, ref cntGpu, IntPtr.Zero);
                    if (szGpu > 0 && cntGpu > 0)
                    {
                        IntPtr buf = GetPdhBuffer((int)szGpu);
                        if (buf != IntPtr.Zero && NativeWin32.PdhGetFormattedCounterArray(_cGpuEng, 0x200, ref szGpu, ref cntGpu, buf) == 0)
                        {
                            for (int i = 0; i < cntGpu; i++)
                            {
                                var item = (NativeWin32.PDH_FMT_COUNTERVALUE_ITEM)Marshal.PtrToStructure(new IntPtr(buf.ToInt64() + i * itemSz), typeof(NativeWin32.PDH_FMT_COUNTERVALUE_ITEM));
                                string n = Marshal.PtrToStringUni(item.szName) ?? "";
                                string luid = ExtractLuidKey(n);

                                int pid = -1;
                                int pIdx = n.IndexOf("pid_", StringComparison.OrdinalIgnoreCase);
                                if (pIdx >= 0)
                                {
                                    int end = n.IndexOf('_', pIdx + 4);
                                    if (end > pIdx + 4) int.TryParse(n.Substring(pIdx + 4, end - (pIdx + 4)), out pid);
                                }

                                NpuLiveSnapshot nSnap;
                                if (!string.IsNullOrEmpty(luid) && npuMap.TryGetValue(luid, out nSnap))
                                {
                                    if (item.CStatus == 0 && item.doubleValue > 0.4)
                                    {
                                        if (pid > 0) npuPids[luid].Add(pid);
                                        nSnap.ComputePct += (int)Math.Round(item.doubleValue);
                                    }
                                    continue;
                                }

                                if (item.CStatus != 0 || item.doubleValue <= 0.4) continue;
                                int u = (int)Math.Round(item.doubleValue);

                                GpuLiveSnapshot gSnap = null;
                                if (!string.IsNullOrEmpty(luid)) gpuMap.TryGetValue(luid, out gSnap);

                                if (n.IndexOf("engtype_3D", StringComparison.OrdinalIgnoreCase) >= 0) { if (gSnap != null) gSnap.Engine3DPct += u; else t.Gpu3DPct += u; }
                                else if (n.IndexOf("engtype_Compute", StringComparison.OrdinalIgnoreCase) >= 0) { if (gSnap != null) gSnap.EngineComputePct += u; else t.GpuComputePct += u; }
                                else if (n.IndexOf("engtype_Video", StringComparison.OrdinalIgnoreCase) >= 0) { if (gSnap != null) gSnap.EngineVideoPct += u; else t.GpuVideoPct += u; }
                                else if (n.IndexOf("engtype_Copy", StringComparison.OrdinalIgnoreCase) >= 0) { if (gSnap != null) gSnap.EngineCopyPct += u; else t.GpuCopyPct += u; }

                                if (pid > 0)
                                {
                                    int prev;
                                    gpuByPid.TryGetValue(pid, out prev);
                                    gpuByPid[pid] = Math.Min(100, prev + u);
                                }
                            }
                        }
                    }

                    // GPU & NPU Shared Memory per LUID
                    uint szGm = 0, cntGm = 0;
                    NativeWin32.PdhGetFormattedCounterArray(_cGpuMem, 0x200, ref szGm, ref cntGm, IntPtr.Zero);
                    if (szGm > 0 && cntGm > 0)
                    {
                        IntPtr buf = GetPdhBuffer((int)szGm);
                        if (buf != IntPtr.Zero && NativeWin32.PdhGetFormattedCounterArray(_cGpuMem, 0x200, ref szGm, ref cntGm, buf) == 0)
                        {
                            double maxGpuShared = 0;
                            for (int i = 0; i < cntGm; i++)
                            {
                                var item = (NativeWin32.PDH_FMT_COUNTERVALUE_ITEM)Marshal.PtrToStructure(new IntPtr(buf.ToInt64() + i * itemSz), typeof(NativeWin32.PDH_FMT_COUNTERVALUE_ITEM));
                                if (item.CStatus != 0) continue;
                                string nm = Marshal.PtrToStringUni(item.szName) ?? "";
                                long mb = (long)Math.Round(item.doubleValue / (1024.0 * 1024.0));
                                string luid = ExtractLuidKey(nm);
                                NpuLiveSnapshot nSnap;
                                if (!string.IsNullOrEmpty(luid) && npuMap.TryGetValue(luid, out nSnap))
                                {
                                    nSnap.SharedUsedMB = Math.Max(nSnap.SharedUsedMB, mb);
                                    continue;
                                }
                                GpuLiveSnapshot gSnap;
                                if (!string.IsNullOrEmpty(luid) && gpuMap.TryGetValue(luid, out gSnap))
                                    gSnap.SharedUsedMB = Math.Max(gSnap.SharedUsedMB, mb);
                                if (gpuMap.Count == 0 || gpuMap.ContainsKey(luid))
                                {
                                    if (item.doubleValue > maxGpuShared) maxGpuShared = item.doubleValue;
                                }
                            }
                            t.GpuSharedMB = (int)Math.Round(maxGpuShared / (1024.0 * 1024.0));
                        }
                    }

                    // GPU & NPU Dedicated VRAM Used per LUID
                    if (_cGpuDedMem != IntPtr.Zero)
                    {
                        uint szGd = 0, cntGd = 0;
                        NativeWin32.PdhGetFormattedCounterArray(_cGpuDedMem, 0x200, ref szGd, ref cntGd, IntPtr.Zero);
                        if (szGd > 0 && cntGd > 0)
                        {
                            IntPtr buf = GetPdhBuffer((int)szGd);
                            if (buf != IntPtr.Zero && NativeWin32.PdhGetFormattedCounterArray(_cGpuDedMem, 0x200, ref szGd, ref cntGd, buf) == 0)
                            {
                                for (int i = 0; i < cntGd; i++)
                                {
                                    var item = (NativeWin32.PDH_FMT_COUNTERVALUE_ITEM)Marshal.PtrToStructure(new IntPtr(buf.ToInt64() + i * itemSz), typeof(NativeWin32.PDH_FMT_COUNTERVALUE_ITEM));
                                    if (item.CStatus != 0) continue;
                                    string nm = Marshal.PtrToStringUni(item.szName) ?? "";
                                    long mb = (long)Math.Round(item.doubleValue / (1024.0 * 1024.0));
                                    string luid = ExtractLuidKey(nm);
                                    NpuLiveSnapshot nSnap;
                                    if (!string.IsNullOrEmpty(luid) && npuMap.TryGetValue(luid, out nSnap))
                                    {
                                        nSnap.DedicatedUsedMB = Math.Max(nSnap.DedicatedUsedMB, mb);
                                        continue;
                                    }
                                    GpuLiveSnapshot gSnap;
                                    if (!string.IsNullOrEmpty(luid) && gpuMap.TryGetValue(luid, out gSnap))
                                        gSnap.DedicatedUsedMB = Math.Max(gSnap.DedicatedUsedMB, mb);
                                }
                            }
                        }
                    }

                    foreach (var kv in npuMap)
                    {
                        var np = kv.Value;
                        np.ComputePct = Math.Min(100, np.ComputePct);
                        np.LoadPct = np.ComputePct;
                        HashSet<int> pidSet;
                        if (npuPids.TryGetValue(kv.Key, out pidSet)) np.ActiveTasks = pidSet.Count;
                        t.Npus.Add(np);
                    }
                    if (t.Npus.Count > 0)
                    {
                        t.NpuLoadPct = t.Npus.Max(x => x.LoadPct);
                        t.NpuSharedMB = t.Npus[0].SharedUsedMB;
                    }

                    // Overlay NVML metrics (NVIDIA Core Temp, Clocks, Fan, Power W, Exact VRAM)
                    if (!_nvmlTried) { _nvmlTried = true; _nvml.TryInit(); }
                    var nvmlList = _nvml.Poll();
                    foreach (var nv in nvmlList)
                    {
                        var target = gpuMap.Values.FirstOrDefault(g => g.IsDedicated && (string.Equals(g.Name, nv.Name, StringComparison.OrdinalIgnoreCase) || g.Name.IndexOf(nv.Name, StringComparison.OrdinalIgnoreCase) >= 0 || nv.Name.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0));
                        if (target == null)
                        {
                            target = new GpuLiveSnapshot { Name = nv.Name, IsDedicated = true, TotalVramMB = nv.VramTotalMB };
                            gpuMap["nvml_" + nv.Name] = target;
                        }
                        target.HasNvml = true;
                        target.TempC = nv.TempC;
                        target.CoreMHz = nv.CoreMHz;
                        target.MemMHz = nv.MemMHz;
                        target.FanPct = nv.FanPct;
                        target.PowerW = nv.PowerW;
                        target.PowerLimitW = nv.PowerLimitW;
                        if (nv.VramTotalMB > 0) target.TotalVramMB = nv.VramTotalMB;
                        if (nv.VramUsedMB > 0) target.DedicatedUsedMB = nv.VramUsedMB;
                        if (target.LoadPct == 0 && nv.GpuUtilPct > 0) target.LoadPct = nv.GpuUtilPct;
                    }

                    foreach (var g in gpuMap.Values)
                    {
                        g.Engine3DPct = Math.Min(100, g.Engine3DPct);
                        g.EngineComputePct = Math.Min(100, g.EngineComputePct);
                        g.EngineVideoPct = Math.Min(100, g.EngineVideoPct);
                        g.EngineCopyPct = Math.Min(100, g.EngineCopyPct);
                        int engMax = Math.Max(Math.Max(g.Engine3DPct, g.EngineComputePct), Math.Max(g.EngineVideoPct, g.EngineCopyPct));
                        g.LoadPct = Math.Max(g.LoadPct, engMax);
                        t.Gpus.Add(g);
                    }
                    t.Gpus = t.Gpus.OrderByDescending(g => g.IsDedicated).ThenByDescending(g => g.TotalVramMB).ToList();

                    if (t.Gpus.Count > 0)
                    {
                        var primaryGpu = t.Gpus[0];
                        t.GpuLoadPct = primaryGpu.LoadPct;
                        t.Gpu3DPct = primaryGpu.Engine3DPct;
                        t.GpuComputePct = primaryGpu.EngineComputePct;
                        t.GpuVideoPct = primaryGpu.EngineVideoPct;
                        t.GpuCopyPct = primaryGpu.EngineCopyPct;
                        t.GpuSharedMB = (int)primaryGpu.SharedUsedMB;
                        t.GpuDedicatedUsedMB = primaryGpu.DedicatedUsedMB;
                        t.GpuDedicatedTotalMB = primaryGpu.TotalVramMB;
                        t.GpuMaxTempC = t.Gpus.Max(g => g.TempC);
                        t.GpuTotalPowerW = Math.Round(t.Gpus.Sum(g => g.PowerW), 1);
                    }

                    // Disk Read/Write/Busy
                    NativeWin32.PDH_FMT_COUNTERVALUE vDisk;
                    if (NativeWin32.PdhGetFormattedCounterValue(_cDiskR, 0x200, IntPtr.Zero, out vDisk) == 0 && vDisk.CStatus == 0)
                        t.DiskReadMBs = Math.Round(vDisk.doubleValue / (1024.0 * 1024.0), 2);
                    if (NativeWin32.PdhGetFormattedCounterValue(_cDiskW, 0x200, IntPtr.Zero, out vDisk) == 0 && vDisk.CStatus == 0)
                        t.DiskWriteMBs = Math.Round(vDisk.doubleValue / (1024.0 * 1024.0), 2);
                    if (NativeWin32.PdhGetFormattedCounterValue(_cDiskBusy, 0x200, IntPtr.Zero, out vDisk) == 0 && vDisk.CStatus == 0)
                        t.DiskBusyPct = Math.Min(100, (int)Math.Round(vDisk.doubleValue));
                }
                catch { }
            }

            if (Summary != null)
            {
                foreach (var d in Summary.DiskDevices)
                {
                    var ds = new DriveSmartSnapshot
                    {
                        DeviceId = d.DeviceId, Model = d.Model, SizeGB = d.SizeGB,
                        InterfaceType = d.InterfaceType, HealthStatus = d.HealthStatus
                    };
                    NativeWin32.NvmeSmartRaw raw;
                    if (NativeWin32.TryReadNvmeSmart(d.DeviceId, out raw))
                    {
                        ds.HasSmart = true;
                        ds.CriticalWarning = raw.CriticalWarning;
                        ds.TempC = raw.TempC;
                        ds.AvailableSparePct = raw.AvailableSparePct;
                        ds.SpareThresholdPct = raw.SpareThresholdPct;
                        ds.PercentageUsed = raw.PercentageUsed;
                        ds.HealthPct = Math.Max(0, 100 - raw.PercentageUsed);
                        ds.DataReadGB = raw.DataReadGB;
                        ds.DataWrittenGB = raw.DataWrittenGB;
                        ds.PowerCycles = raw.PowerCycles;
                        ds.PowerOnHours = raw.PowerOnHours;
                        ds.UnsafeShutdowns = raw.UnsafeShutdowns;
                        ds.MediaErrors = raw.MediaErrors;
                        if (raw.CriticalWarning != 0) ds.HealthStatus = "Warning";
                    }
                    t.DrivesSmart.Add(ds);
                }
            }

            // 7. Network throughput + Wi-Fi + Ping (0 WMI)
            t.Wifi = NativeWin32.ReadWifi();
            try
            {
                var upIfaces = NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                    .ToList();

                long totalRx = 0, totalTx = 0;
                foreach (var ni in upIfaces)
                {
                    try
                    {
                        var st = ni.GetIPv4Statistics();
                        totalRx += st.BytesReceived;
                        totalTx += st.BytesSent;
                    }
                    catch { }
                }
                DateTime netNow = DateTime.Now;
                if (_prevNetRx >= 0 && totalRx >= _prevNetRx && totalTx >= _prevNetTx)
                {
                    double dt = Math.Max(0.2, (netNow - _prevNetTime).TotalSeconds);
                    t.NetDownMbps = Math.Round(((totalRx - _prevNetRx) * 8.0) / (dt * 1000000.0), 2);
                    t.NetUpMbps = Math.Round(((totalTx - _prevNetTx) * 8.0) / (dt * 1000000.0), 2);
                }
                _prevNetRx = totalRx; _prevNetTx = totalTx; _prevNetTime = netNow;

                var candidates = upIfaces
                    .OrderByDescending(n => n.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork))
                    .ThenByDescending(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211);

                foreach (var ni in candidates)
                {
                    var props = ni.GetIPProperties();
                    var ipv4 = props.UnicastAddresses.FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork);
                    var gw = props.GatewayAddresses.FirstOrDefault(g => g.Address.AddressFamily == AddressFamily.InterNetwork);
                    if (ipv4 != null)
                    {
                        t.LocalIp = ipv4.Address.ToString();
                        if (gw != null) t.GatewayIp = gw.Address.ToString();
                        break;
                    }
                }
                if (includePing && t.GatewayIp != "--")
                {
                    using (var ping = new Ping())
                    {
                        var reply = ping.Send(t.GatewayIp, 400);
                        if (reply != null && reply.Status == IPStatus.Success) t.PingMs = reply.RoundtripTime;
                    }
                }
            }
            catch { }

            // 8. Top Processes via native Process.GetProcesses() + PDH Working Set Private (matches Task Manager)
            if (includeProcesses)
            {
                try
                {
                    var wsPrivByPid = new Dictionary<int, double>();
                    if (_cProcWsPriv != IntPtr.Zero)
                    {
                        uint szPw = 0, cntPw = 0;
                        NativeWin32.PdhGetFormattedCounterArray(_cProcWsPriv, 0x200, ref szPw, ref cntPw, IntPtr.Zero);
                        if (szPw > 0 && cntPw > 0)
                        {
                            IntPtr buf = GetPdhBuffer((int)szPw);
                            if (NativeWin32.PdhGetFormattedCounterArray(_cProcWsPriv, 0x200, ref szPw, ref cntPw, buf) == 0)
                            {
                                int itemSz = Marshal.SizeOf(typeof(NativeWin32.PDH_FMT_COUNTERVALUE_ITEM));
                                for (int i = 0; i < cntPw; i++)
                                {
                                    var item = (NativeWin32.PDH_FMT_COUNTERVALUE_ITEM)Marshal.PtrToStructure(new IntPtr(buf.ToInt64() + i * itemSz), typeof(NativeWin32.PDH_FMT_COUNTERVALUE_ITEM));
                                    if (item.CStatus != 0) continue;
                                    string nm = Marshal.PtrToStringUni(item.szName) ?? "";
                                    int colon = nm.LastIndexOf(':');
                                    int pid;
                                    if (colon > 0 && int.TryParse(nm.Substring(colon + 1), out pid))
                                        wsPrivByPid[pid] = Math.Round(item.doubleValue / (1024.0 * 1024.0), 1);
                                }
                            }
                        }
                    }

                    DateTime pNow = DateTime.Now;
                    double elapsedMs = _prevProcTime != DateTime.MinValue ? Math.Max(100.0, (pNow - _prevProcTime).TotalMilliseconds) : 0;
                    int logical = Math.Max(1, Environment.ProcessorCount);
                    var procs = Process.GetProcesses();
                    foreach (var p in procs)
                    {
                        using (p)
                        {
                            try
                            {
                                int pid = p.Id;
                                string pname = p.ProcessName;
                                if (pid == 0 || string.Equals(pname, "Idle", StringComparison.OrdinalIgnoreCase)) continue;

                                double cpuPct = 0;
                                try
                                {
                                    TimeSpan tot = p.TotalProcessorTime;
                                    TimeSpan prev;
                                    if (elapsedMs > 0 && _prevProcCpu.TryGetValue(pid, out prev))
                                    {
                                        double usedMs = (tot - prev).TotalMilliseconds;
                                        cpuPct = Math.Max(0, Math.Min(100.0, Math.Round((usedMs / (elapsedMs * logical)) * 100.0, 1)));
                                    }
                                    _prevProcCpu[pid] = tot;
                                }
                                catch { }

                                double ramMb;
                                if (!wsPrivByPid.TryGetValue(pid, out ramMb))
                                {
                                    try { ramMb = Math.Round(p.WorkingSet64 / (1024.0 * 1024.0), 1); }
                                    catch { ramMb = 0; }
                                }
                                int gpuPct;
                                gpuByPid.TryGetValue(pid, out gpuPct);
                                t.Processes.Add(new ProcessSample { Pid = pid, Name = pname, CpuPct = cpuPct, RamMB = ramMb, GpuPct = gpuPct });
                            }
                            catch { }
                        }
                    }
                    _prevProcTime = pNow;
                }
                catch { }
            }

            sw.Stop();
            t.PollMs = sw.ElapsedMilliseconds;
            return t;
        }

        static string ExtractLuidKey(string instanceName)
        {
            if (string.IsNullOrEmpty(instanceName)) return "";
            int idx = instanceName.IndexOf("luid_0x", StringComparison.OrdinalIgnoreCase);
            if (idx < 0 || idx + 26 > instanceName.Length) return "";
            return instanceName.Substring(idx, 26).ToLowerInvariant();
        }

        static string SafeStr(object o) { return o == null ? "" : o.ToString(); }
        static int SafeInt(object o) { int v; return o != null && int.TryParse(o.ToString(), out v) ? v : 0; }
        static double SafeDbl(object o) { double v; return o != null && double.TryParse(o.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out v) ? v : 0; }
    }
    #endregion

    #region Sensor Graph Popup Window
    public class SensorDetailWindow : Window
    {
        readonly string _sensorKey;
        readonly Func<Dictionary<string, SensorStat>> _getStats;
        readonly Canvas _canvas;
        readonly TextBlock _txtCurr, _txtMin, _txtMax, _txtAvg;
        readonly DispatcherTimer _timer = new DispatcherTimer();

        public SensorDetailWindow(string sensorKey, string title, Func<Dictionary<string, SensorStat>> getStats)
        {
            _sensorKey = sensorKey;
            _getStats = getStats;

            Title = "Sensor Graph — " + title;
            Width = 640;
            Height = 390;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = SysPulseWindow.BrushHex("#0B0F19");
            Foreground = SysPulseWindow.BrushHex("#F8FAFC");
            FontFamily = new FontFamily("Segoe UI Variable, Segoe UI");
            Icon = SysPulseWindow.LoadAppIconSource();

            SourceInitialized += (s, e) =>
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                int dark = 1;
                NativeWin32.DwmSetWindowAttribute(hwnd, NativeWin32.DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
            };

            var root = new StackPanel { Margin = new Thickness(18) };
            root.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 12) });

            var statsGrid = new UniformGrid { Columns = 4, Margin = new Thickness(0, 0, -8, 14) };
            statsGrid.Children.Add(MakeStatBox("CURRENT", out _txtCurr));
            statsGrid.Children.Add(MakeStatBox("MINIMUM", out _txtMin));
            statsGrid.Children.Add(MakeStatBox("MAXIMUM", out _txtMax));
            statsGrid.Children.Add(MakeStatBox("AVERAGE", out _txtAvg));
            root.Children.Add(statsGrid);

            var box = new Border { Background = SysPulseWindow.BrushHex("#0D1322"), BorderBrush = SysPulseWindow.BrushHex("#24314D"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Height = 210 };
            _canvas = new Canvas { ClipToBounds = true };
            _canvas.SizeChanged += (s, e) => Redraw();
            box.Child = _canvas;
            root.Children.Add(box);
            Content = root;

            Loaded += (s, e) => { Redraw(); _timer.Interval = TimeSpan.FromSeconds(1); _timer.Tick += (ts, te) => Redraw(); _timer.Start(); };
            Closed += (s, e) => _timer.Stop();
        }

        static Border MakeStatBox(string lbl, out TextBlock val)
        {
            var b = new Border { Background = SysPulseWindow.BrushHex("#131B2E"), BorderBrush = SysPulseWindow.BrushHex("#24314D"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(10), Margin = new Thickness(0, 0, 8, 0) };
            var st = new StackPanel();
            st.Children.Add(new TextBlock { Text = lbl, FontSize = 10, FontWeight = FontWeights.Bold, Foreground = SysPulseWindow.BrushHex("#94A3B8") });
            val = new TextBlock { Text = "--", FontSize = 16, FontWeight = FontWeights.Bold, FontFamily = new FontFamily("Cascadia Code, Consolas"), Margin = new Thickness(0, 4, 0, 0) };
            st.Children.Add(val);
            b.Child = st;
            return b;
        }

        void Redraw()
        {
            SensorStat s;
            if (!_getStats().TryGetValue(_sensorKey, out s)) return;
            _txtCurr.Text = SysPulseWindow.FmtSensor(s.Current, s.Unit);
            _txtCurr.Foreground = SysPulseWindow.BrushHex(s.ColorHex);
            _txtMin.Text = SysPulseWindow.FmtSensor(s.Min, s.Unit);
            _txtMax.Text = SysPulseWindow.FmtSensor(s.Max, s.Unit);
            _txtAvg.Text = SysPulseWindow.FmtSensor(s.Average, s.Unit);

            _canvas.Children.Clear();
            double w = _canvas.ActualWidth, h = _canvas.ActualHeight;
            if (w < 20 || h < 20 || s.Samples.Count < 2) return;

            double min = s.Samples.Min(), max = s.Samples.Max();
            if (Math.Abs(max - min) < 0.01) { min = Math.Max(0, min - 5); max = max + 5; }
            else { double pad = (max - min) * 0.15; min = Math.Max(0, min - pad); max += pad; }

            foreach (double frac in new[] { 0.0, 0.5, 1.0 })
            {
                double y = h - 14 - frac * (h - 28);
                _canvas.Children.Add(new Line { X1 = 0, X2 = w, Y1 = y, Y2 = y, Stroke = SysPulseWindow.BrushHex("#1E293B"), StrokeThickness = 1 });
                var tb = new TextBlock { Text = (min + frac * (max - min)).ToString("0.0") + " " + s.Unit, FontSize = 10, Foreground = SysPulseWindow.BrushHex("#64748B"), FontFamily = new FontFamily("Cascadia Code, Consolas") };
                Canvas.SetLeft(tb, 6);
                Canvas.SetTop(tb, y - 13);
                _canvas.Children.Add(tb);
            }

            var pl = new Polyline { Stroke = SysPulseWindow.BrushHex(s.ColorHex), StrokeThickness = 2.4, StrokeLineJoin = PenLineJoin.Round };
            var pts = new PointCollection();
            for (int i = 0; i < s.Samples.Count; i++)
            {
                double x = 8 + (i / (double)(s.Samples.Count - 1)) * (w - 16);
                double norm = (s.Samples[i] - min) / (max - min);
                double y = h - 14 - norm * (h - 28);
                pts.Add(new Point(x, y));
            }
            pl.Points = pts;
            _canvas.Children.Add(pl);
        }
    }
    #endregion

    #region WPF Modern Application Window
    public class SysPulseWindow : Window
    {
        readonly string _baseDir;
        readonly string _dataDir;
        readonly string _exportsDir;
        readonly string _settingsPath;
        readonly string _historyPath;

        AppSettings _settings = new AppSettings();
        List<HealthHistoryEntry> _healthHistory = new List<HealthHistoryEntry>();
        readonly TelemetryCollector _collector = new TelemetryCollector();
        readonly DispatcherTimer _timer = new DispatcherTimer();
        bool _isPolling = false;
        bool _paused = false;
        bool _forceExit = false;
        bool _miniMode = false;
        bool _trayHintShown = false;

        // Session CSV Recorder & Alerts
        bool _isRecording = false;
        string _recordingPath = "";
        int _recordingCount = 0;
        DateTime _lastAlertTime = DateTime.MinValue;
        DateTime _lastHistorySave = DateTime.MinValue;

        // Tray Icon
        System.Windows.Forms.NotifyIcon _trayIcon;

        // Stats & Histories
        readonly Dictionary<string, SensorStat> _stats = new Dictionary<string, SensorStat>();
        readonly List<double> _histCpu = new List<double>();
        readonly List<double> _histGpu = new List<double>();
        readonly List<double> _histTemp = new List<double>();
        readonly List<double> _histRam = new List<double>();
        readonly List<double> _histWatts = new List<double>();
        readonly List<double> _histNetDown = new List<double>();
        readonly List<double> _histNetUp = new List<double>();
        readonly SortedDictionary<int, double> _chargeCurve = new SortedDictionary<int, double>();
        const int MaxHist = 60;
        TelemetrySnapshot _latest;
        string _procSortMode = "CPU";

        static readonly Dictionary<string, Brush> _brushCache = new Dictionary<string, Brush>(StringComparer.OrdinalIgnoreCase);
        static readonly FontFamily FontMono = new FontFamily("Cascadia Code, Consolas");
        static readonly FontFamily FontUi = new FontFamily("Segoe UI");

        // Brushes
        static readonly Brush BgWindow = BrushHex("#0B0F19");
        static readonly Brush BgSidebar = BrushHex("#0E1424");
        static readonly Brush BgCard = BrushHex("#131B2E");
        static readonly Brush BgInner = BrushHex("#0D1322");
        static readonly Brush BorderCard = BrushHex("#24314D");
        static readonly Brush TextPrimary = BrushHex("#F8FAFC");
        static readonly Brush TextMuted = BrushHex("#94A3B8");
        static readonly Brush AccBlue = BrushHex("#38BDF8");
        static readonly Brush AccPurple = BrushHex("#A78BFA");
        static readonly Brush AccCyan = BrushHex("#22D3EE");
        static readonly Brush AccGreen = BrushHex("#4ADE80");
        static readonly Brush AccAmber = BrushHex("#FBBF24");
        static readonly Brush AccRed = BrushHex("#F87171");

        // Layout Roots (Full vs Mini)
        FrameworkElement _fullRoot;
        FrameworkElement _miniRoot;
        TextBlock _miniCpu, _miniTemp, _miniPower, _miniSsd;

        // Navigation
        readonly Dictionary<string, Button> _navButtons = new Dictionary<string, Button>();
        readonly Dictionary<string, FrameworkElement> _tabPanels = new Dictionary<string, FrameworkElement>();
        string _activeTab = "Overview";

        // Sidebar footer & Topbar
        Ellipse _liveDot;
        TextBlock _txtLiveStatus, _txtUptime, _txtPollMs;
        TextBlock _txtTopHardware, _txtPowerModeBadge, _txtToast, _txtAlertBanner;
        Border _alertBannerBorder;
        Button _btnPause;
        CheckBox _chkOnTop;
        ComboBox _cmbRate;

        // Overview controls
        TextBlock _ovCpuVal, _ovCpuBadge, _ovCpuSub; Border _ovCpuBar;
        TextBlock _ovGpuVal, _ovGpuBadge, _ovGpuSub; Border _ovGpuBar;
        TextBlock _ovMemVal, _ovMemBadge, _ovMemSub; Border _ovMemBar;
        TextBlock _ovTempVal, _ovTempBadge, _ovTempSub; Border _ovTempBar;
        TextBlock _ovBatTitle, _ovBatVal, _ovBatBadge, _ovBatSub; Border _ovBatBar;
        WrapPanel _pinnedWrap, _thermalPills;
        Border _ovNpuChipBorder; TextBlock _ovNpuChipText;
        Canvas _chartCompute, _chartPowerMem;
        TextBlock _ovDiskRead, _ovDiskWrite, _ovNetDown, _ovNetUp;

        // Sensors, CPU, Processes, Power, Storage, Network, Alerts, Summary
        TextBox _txtSensorSearch;
        StackPanel _sensorsListHost;
        TextBlock _cpuTitle, _cpuSub, _cpuBadge;
        WrapPanel _coresWrap;
        StackPanel _gpusStack, _npusStack;
        StackPanel _procListHost;
        readonly Dictionary<string, Button> _procSortBtns = new Dictionary<string, Button>();
        bool _groupProcsByApp = true;
        Button _btnGroupProcs;
        TextBlock _pwLabel, _pwWatts, _pwSub, _pwPct, _pwEta, _pwVolts, _pwAmps, _pwEnergy, _pwHealth, _pwPeakAvg;
        Canvas _chartBattery, _chartChargeCurve;
        StackPanel _storageHost;
        TextBlock _wfSsid, _wfBand, _wfLink, _wfSignal, _wfIp, _wfPing, _wfDown, _wfUp;
        Canvas _chartNetwork;
        CheckBox _chkTray, _chkAlerts, _chkPing;
        TextBox _txtAlertTemp, _txtAlertSsd, _txtAlertWatts;
        Button _btnRecord;
        TextBlock _txtRecStatus;
        StackPanel _historyListHost;
        WrapPanel _summaryWrap;

        public SysPulseWindow()
        {
            _baseDir = AppDomain.CurrentDomain.BaseDirectory;
            _dataDir = System.IO.Path.Combine(_baseDir, "data");
            _exportsDir = System.IO.Path.Combine(_baseDir, "exports");
            _settingsPath = System.IO.Path.Combine(_dataDir, "settings.json");
            _historyPath = System.IO.Path.Combine(_dataDir, "history.json");
            Directory.CreateDirectory(_dataDir);
            Directory.CreateDirectory(_exportsDir);
            LoadSettings();
            LoadHealthHistory();

            Title = "SysPulse — Modern Hardware & Sensor Monitor";
            Width = 1260;
            Height = 820;
            MinWidth = 960;
            MinHeight = 640;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = BgWindow;
            Foreground = TextPrimary;
            FontFamily = new FontFamily("Segoe UI Variable, Segoe UI");
            Topmost = _settings.AlwaysOnTop;
            Icon = LoadAppIconSource();

            InitTrayIcon();
            _fullRoot = BuildFullUi();
            _miniRoot = BuildMiniUi();
            Content = _fullRoot;

            SourceInitialized += (s, e) =>
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                int dark = 1;
                NativeWin32.DwmSetWindowAttribute(hwnd, NativeWin32.DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
            };

            Loaded += async (s, e) =>
            {
                SelectTab("Overview");
                await Task.Run(() => _collector.LoadSummary());
                ApplySummary(_collector.Summary);
                await RefreshOnceAsync();
                _timer.Interval = TimeSpan.FromMilliseconds(_settings.IntervalMs);
                _timer.Tick += async (ts, te) => await RefreshOnceAsync();
                _timer.Start();
            };

            Closing += (s, e) =>
            {
                if (!_forceExit && _settings.MinimizeToTray)
                {
                    e.Cancel = true;
                    Hide();
                    if (!_trayHintShown && _trayIcon != null)
                    {
                        _trayHintShown = true;
                        _trayIcon.ShowBalloonTip(2500, "SysPulse", "Minimized to tray. Right-click the tray icon to Exit.", System.Windows.Forms.ToolTipIcon.Info);
                    }
                    return;
                }
                _timer.Stop();
                SaveSettings();
                _collector.Dispose();
                if (_trayIcon != null) { _trayIcon.Visible = false; _trayIcon.Dispose(); }
            };
        }

        static ImageSource _cachedAppIcon;
        public static ImageSource LoadAppIconSource()
        {
            if (_cachedAppIcon != null) return _cachedAppIcon;
            try
            {
                string exe = Process.GetCurrentProcess().MainModule.FileName;
                using (var ico = System.Drawing.Icon.ExtractAssociatedIcon(exe))
                {
                    if (ico != null)
                    {
                        var src = Imaging.CreateBitmapSourceFromHIcon(ico.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                        src.Freeze();
                        _cachedAppIcon = src;
                        return src;
                    }
                }
            }
            catch { }
            return null;
        }

        void InitTrayIcon()
        {
            _trayIcon = new System.Windows.Forms.NotifyIcon();
            try
            {
                string exe = Process.GetCurrentProcess().MainModule.FileName;
                var assoc = System.Drawing.Icon.ExtractAssociatedIcon(exe);
                if (assoc != null)
                {
                    _trayIcon.Icon = assoc;
                }
                else
                {
                    using (var bmp = new System.Drawing.Bitmap(32, 32))
                    using (var g = System.Drawing.Graphics.FromImage(bmp))
                    {
                        g.Clear(System.Drawing.Color.FromArgb(14, 116, 144));
                        IntPtr hIcon = bmp.GetHicon();
                        _trayIcon.Icon = (System.Drawing.Icon)System.Drawing.Icon.FromHandle(hIcon).Clone();
                        NativeWin32.DestroyIcon(hIcon);
                    }
                }
            }
            catch { }
            _trayIcon.Text = "SysPulse Hardware Monitor";
            _trayIcon.Visible = true;
            _trayIcon.DoubleClick += (s, e) => RestoreFromTray();

            var menu = new System.Windows.Forms.ContextMenuStrip();
            menu.Items.Add("Open SysPulse", null, (s, e) => RestoreFromTray());
            menu.Items.Add("Toggle Mini Mode", null, (s, e) => { RestoreFromTray(); ToggleMiniMode(); });
            menu.Items.Add("Export Health Report", null, (s, e) => ExportHealthReport());
            menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            menu.Items.Add("Exit SysPulse", null, (s, e) => { _forceExit = true; Close(); });
            _trayIcon.ContextMenuStrip = menu;
        }

        void RestoreFromTray()
        {
            Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
        }

        void ToggleMiniMode()
        {
            _miniMode = !_miniMode;
            if (_miniMode)
            {
                Width = 430;
                Height = 148;
                MinWidth = 380;
                MinHeight = 135;
                ResizeMode = ResizeMode.NoResize;
                Topmost = true;
                Content = _miniRoot;
            }
            else
            {
                ResizeMode = ResizeMode.CanResize;
                MinWidth = 960;
                MinHeight = 640;
                Width = 1260;
                Height = 820;
                Topmost = _settings.AlwaysOnTop;
                Content = _fullRoot;
            }
            if (_latest != null) RenderSnapshot(_latest);
        }

        static bool IsSafeLocalFile(string path, long maxBytes = 2 * 1024 * 1024)
        {
            try
            {
                if (!File.Exists(path)) return false;
                var fi = new FileInfo(path);
                if ((fi.Attributes & FileAttributes.ReparsePoint) != 0) return false;
                return fi.Length >= 0 && fi.Length <= maxBytes;
            }
            catch { return false; }
        }

        void NormalizeSettings()
        {
            if (_settings == null) _settings = new AppSettings();
            if (_settings.IntervalMs < 500 || _settings.IntervalMs > 60000) _settings.IntervalMs = 1500;
            if (double.IsNaN(_settings.AlertTempC) || double.IsInfinity(_settings.AlertTempC) || _settings.AlertTempC < 20 || _settings.AlertTempC > 120) _settings.AlertTempC = 78.0;
            if (double.IsNaN(_settings.AlertSsdTempC) || double.IsInfinity(_settings.AlertSsdTempC) || _settings.AlertSsdTempC < 20 || _settings.AlertSsdTempC > 110) _settings.AlertSsdTempC = 65.0;
            if (double.IsNaN(_settings.AlertMinChargeW) || double.IsInfinity(_settings.AlertMinChargeW) || _settings.AlertMinChargeW < 1 || _settings.AlertMinChargeW > 200) _settings.AlertMinChargeW = 15.0;
            if (_settings.PinnedSensors == null) _settings.PinnedSensors = new List<string>();
            _settings.PinnedSensors = _settings.PinnedSensors.Where(x => !string.IsNullOrWhiteSpace(x) && x.Length <= 64).Distinct().Take(24).ToList();
        }

        void LoadSettings()
        {
            try
            {
                if (IsSafeLocalFile(_settingsPath))
                {
                    using (var fs = File.OpenRead(_settingsPath))
                    {
                        var ser = new DataContractJsonSerializer(typeof(AppSettings));
                        var loaded = ser.ReadObject(fs) as AppSettings;
                        if (loaded != null) _settings = loaded;
                    }
                }
            }
            catch { }
            NormalizeSettings();
        }

        void SaveSettings()
        {
            NormalizeSettings();
            try
            {
                string tmp = _settingsPath + ".tmp";
                using (var fs = File.Create(tmp))
                {
                    var ser = new DataContractJsonSerializer(typeof(AppSettings));
                    ser.WriteObject(fs, _settings);
                }
                if (File.Exists(_settingsPath)) File.Replace(tmp, _settingsPath, null);
                else File.Move(tmp, _settingsPath);
            }
            catch { }
        }

        void LoadHealthHistory()
        {
            try
            {
                if (IsSafeLocalFile(_historyPath))
                {
                    using (var fs = File.OpenRead(_historyPath))
                    {
                        var ser = new DataContractJsonSerializer(typeof(List<HealthHistoryEntry>));
                        var list = ser.ReadObject(fs) as List<HealthHistoryEntry>;
                        if (list != null) _healthHistory = list.Take(365).ToList();
                    }
                }
            }
            catch { }
        }

        void RecordHealthHistoryIfNeeded(TelemetrySnapshot t)
        {
            if (_collector.Summary == null) return;
            if ((DateTime.Now - _lastHistorySave).TotalHours < 6 && _healthHistory.Count > 0) return;

            var s = _collector.Summary;
            var d0 = t.DrivesSmart.FirstOrDefault(d => d.HasSmart);
            var entry = new HealthHistoryEntry
            {
                Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                BatteryFullWh = s.BatteryFullWh,
                BatteryHealthPct = s.BatteryHealthPct,
                BatteryCycles = s.BatteryCycles,
                SsdHealthPct = d0 != null ? d0.HealthPct : 0,
                SsdWrittenGB = d0 != null ? d0.DataWrittenGB : 0,
                SsdReadGB = d0 != null ? d0.DataReadGB : 0,
                SsdPowerOnHours = d0 != null ? d0.PowerOnHours : 0
            };

            var last = _healthHistory.LastOrDefault();
            if (last != null && last.Timestamp.Substring(0, 10) == entry.Timestamp.Substring(0, 10)
                && Math.Abs(last.BatteryFullWh - entry.BatteryFullWh) < 0.05
                && Math.Abs(last.SsdWrittenGB - entry.SsdWrittenGB) < 1.0)
            {
                _lastHistorySave = DateTime.Now;
                return;
            }

            _healthHistory.Add(entry);
            if (_healthHistory.Count > 365) _healthHistory.RemoveAt(0);
            _lastHistorySave = DateTime.Now;
            try
            {
                using (var fs = File.Create(_historyPath))
                {
                    var ser = new DataContractJsonSerializer(typeof(List<HealthHistoryEntry>));
                    ser.WriteObject(fs, _healthHistory);
                }
            }
            catch { }
        }

        public static Brush BrushHex(string hex)
        {
            Brush cached;
            if (_brushCache.TryGetValue(hex, out cached)) return cached;
            var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
            b.Freeze();
            _brushCache[hex] = b;
            return b;
        }

        static Border MakeCard(double pad = 16)
        {
            return new Border { Background = BgCard, BorderBrush = BorderCard, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(pad) };
        }

        static Border MakeBadge(string text, Brush fg, string bgHex, out TextBlock lbl)
        {
            lbl = new TextBlock { Text = text, Foreground = fg, FontSize = 11, FontWeight = FontWeights.SemiBold };
            return new Border { Background = BrushHex(bgHex), BorderBrush = fg, BorderThickness = new Thickness(0.75), CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 2, 8, 2), Child = lbl };
        }

        static Button MakeToolbarBtn(string text, bool primary = false)
        {
            return new Button
            {
                Content = text,
                Foreground = primary ? BrushHex("#BAE6FD") : TextPrimary,
                Background = primary ? BrushHex("#123552") : BrushHex("#1B253B"),
                BorderBrush = primary ? AccBlue : BorderCard,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 5, 10, 5),
                Margin = new Thickness(6, 0, 0, 0),
                FontSize = 11.5,
                Cursor = Cursors.Hand
            };
        }

        FrameworkElement BuildMiniUi()
        {
            var card = MakeCard(12);
            card.Margin = new Thickness(8);
            var st = new StackPanel();
            var top = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            top.Children.Add(new TextBlock { Text = "⚡ SysPulse Mini", FontSize = 12, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
            var btnExp = MakeToolbarBtn("Expand", true);
            btnExp.HorizontalAlignment = HorizontalAlignment.Right;
            btnExp.Click += (s, e) => ToggleMiniMode();
            top.Children.Add(btnExp);
            st.Children.Add(top);

            var grid = new UniformGrid { Columns = 4 };
            grid.Children.Add(MakeIoBox("CPU", out _miniCpu));
            grid.Children.Add(MakeIoBox("Peak Temp", out _miniTemp));
            grid.Children.Add(MakeIoBox("Battery", out _miniPower));
            grid.Children.Add(MakeIoBox("SSD Temp", out _miniSsd));
            st.Children.Add(grid);
            card.Child = st;
            return card;
        }

        FrameworkElement BuildFullUi()
        {
            var root = new Grid();
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var sidebarBorder = new Border { Background = BgSidebar, BorderBrush = BorderCard, BorderThickness = new Thickness(0, 0, 1, 0), Padding = new Thickness(12, 16, 12, 14) };
            var sideGrid = new Grid();
            sideGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            sideGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            sideGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var brandPanel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 0, 14) };
            var logoCanvas = new Canvas { Width = 28, Height = 28 };
            var logoLine = new Polyline
            {
                Stroke = AccBlue, StrokeThickness = 2.4, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
                Points = new PointCollection { new Point(3, 15), new Point(9, 15), new Point(12, 6), new Point(16, 22), new Point(20, 11), new Point(22, 15), new Point(25, 15) }
            };
            var logoDot = new Ellipse { Width = 4.5, Height = 4.5, Fill = AccGreen };
            Canvas.SetLeft(logoDot, 9.8); Canvas.SetTop(logoDot, 3.8);
            logoCanvas.Children.Add(logoLine);
            logoCanvas.Children.Add(logoDot);

            var iconBox = new Border
            {
                Width = 34, Height = 34, CornerRadius = new CornerRadius(9),
                Background = BgInner,
                BorderBrush = AccBlue,
                BorderThickness = new Thickness(1.2),
                Margin = new Thickness(0, 0, 10, 0),
                Child = logoCanvas
            };
            var brandText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            brandText.Children.Add(new TextBlock { Text = "SysPulse", FontSize = 16.5, FontWeight = FontWeights.Bold });
            brandText.Children.Add(new TextBlock { Text = "Hardware & Sensors", FontSize = 10.5, Foreground = TextMuted });
            brandPanel.Children.Add(iconBox);
            brandPanel.Children.Add(brandText);
            Grid.SetRow(brandPanel, 0);
            sideGrid.Children.Add(brandPanel);

            var navStack = new StackPanel { Margin = new Thickness(0, 2, 0, 0) };
            foreach (var tabName in new[] { "Overview", "All Sensors", "CPU, GPU & NPU", "Processes", "Battery & Power", "Storage & SSD", "Network & Wi-Fi", "Alerts & Logs", "System Summary" })
            {
                var btn = new Button
                {
                    Content = "  •  " + tabName,
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    Padding = new Thickness(10, 8, 10, 8),
                    Margin = new Thickness(0, 0, 0, 3),
                    FontSize = 12.5,
                    FontWeight = FontWeights.Medium,
                    Background = Brushes.Transparent,
                    BorderBrush = Brushes.Transparent,
                    BorderThickness = new Thickness(1),
                    Foreground = TextMuted,
                    Cursor = Cursors.Hand
                };
                string captured = tabName;
                btn.Click += (s, e) => SelectTab(captured);
                _navButtons[tabName] = btn;
                navStack.Children.Add(btn);
            }
            Grid.SetRow(navStack, 1);
            sideGrid.Children.Add(navStack);

            var footCard = MakeCard(11);
            var footStack = new StackPanel();
            var liveRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 5) };
            _liveDot = new Ellipse { Width = 8, Height = 8, Fill = AccGreen, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            _txtLiveStatus = new TextBlock { Text = "Connecting...", FontSize = 11.5, FontWeight = FontWeights.SemiBold };
            liveRow.Children.Add(_liveDot);
            liveRow.Children.Add(_txtLiveStatus);
            footStack.Children.Add(liveRow);
            footStack.Children.Add(MakeMetaRow("Uptime", out _txtUptime));
            footStack.Children.Add(MakeMetaRow("Poll latency", out _txtPollMs));
            footStack.Children.Add(new TextBlock { Text = RuntimeInformation.ProcessArchitecture + " • " + _baseDir.TrimEnd('\\'), FontSize = 10, Foreground = TextMuted, Margin = new Thickness(0, 5, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
            footCard.Child = footStack;
            Grid.SetRow(footCard, 2);
            sideGrid.Children.Add(footCard);

            sidebarBorder.Child = sideGrid;
            Grid.SetColumn(sidebarBorder, 0);
            root.Children.Add(sidebarBorder);

            var mainGrid = new Grid();
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var topBar = new Border { Background = BrushHex("#0D1322"), BorderBrush = BorderCard, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(18, 10, 18, 10) };
            var topGrid = new Grid();
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var topLeft = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            var hwRow = new StackPanel { Orientation = Orientation.Horizontal };
            _txtTopHardware = new TextBlock { Text = "Detecting hardware...", FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 460 };
            var pmBadge = MakeBadge("Balanced", AccCyan, "#0D303A", out _txtPowerModeBadge);
            pmBadge.Margin = new Thickness(10, 0, 0, 0);
            hwRow.Children.Add(_txtTopHardware);
            hwRow.Children.Add(pmBadge);
            _txtToast = new TextBlock { Text = "", FontSize = 11, Foreground = AccGreen, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 2, 0, 0) };
            topLeft.Children.Add(hwRow);
            topLeft.Children.Add(_txtToast);
            Grid.SetColumn(topLeft, 0);
            topGrid.Children.Add(topLeft);

            var topControls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _chkOnTop = new CheckBox { Content = "Top", Foreground = TextMuted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), IsChecked = _settings.AlwaysOnTop, FontSize = 11.5 };
            _chkOnTop.Checked += (s, e) => { Topmost = true; _settings.AlwaysOnTop = true; SaveSettings(); };
            _chkOnTop.Unchecked += (s, e) => { Topmost = false; _settings.AlwaysOnTop = false; SaveSettings(); };
            topControls.Children.Add(_chkOnTop);

            _cmbRate = new ComboBox { Width = 68, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
            foreach (var pair in new[] { new KeyValuePair<string, int>("1.0s", 1000), new KeyValuePair<string, int>("1.5s", 1500), new KeyValuePair<string, int>("3.0s", 3000), new KeyValuePair<string, int>("5.0s", 5000) })
            {
                var item = new ComboBoxItem { Content = pair.Key, Tag = pair.Value };
                _cmbRate.Items.Add(item);
                if (pair.Value == _settings.IntervalMs) _cmbRate.SelectedItem = item;
            }
            if (_cmbRate.SelectedItem == null) _cmbRate.SelectedIndex = 1;
            _cmbRate.SelectionChanged += (s, e) =>
            {
                var item = _cmbRate.SelectedItem as ComboBoxItem;
                if (item != null && item.Tag is int) { _settings.IntervalMs = (int)item.Tag; _timer.Interval = TimeSpan.FromMilliseconds(_settings.IntervalMs); SaveSettings(); }
            };
            topControls.Children.Add(_cmbRate);

            _btnPause = MakeToolbarBtn("Pause");
            _btnPause.Click += (s, e) => { _paused = !_paused; _btnPause.Content = _paused ? "Resume" : "Pause"; _liveDot.Fill = _paused ? AccAmber : AccGreen; if (_paused) _txtLiveStatus.Text = "PAUSED"; };
            topControls.Children.Add(_btnPause);

            var btnReset = MakeToolbarBtn("Reset");
            btnReset.Click += (s, e) => { _stats.Clear(); if (_latest != null) RenderSnapshot(_latest); };
            topControls.Children.Add(btnReset);

            var btnMini = MakeToolbarBtn("Mini");
            btnMini.Click += (s, e) => ToggleMiniMode();
            topControls.Children.Add(btnMini);

            var btnTray = MakeToolbarBtn("Tray");
            btnTray.Click += (s, e) => Hide();
            topControls.Children.Add(btnTray);

            var btnReport = MakeToolbarBtn("Health Report");
            btnReport.Click += (s, e) => ExportHealthReport();
            topControls.Children.Add(btnReport);

            var btnExport = MakeToolbarBtn("Export CSV", true);
            btnExport.Click += (s, e) => ExportCsvToDDrive();
            topControls.Children.Add(btnExport);

            Grid.SetColumn(topControls, 1);
            topGrid.Children.Add(topControls);
            topBar.Child = topGrid;
            Grid.SetRow(topBar, 0);
            mainGrid.Children.Add(topBar);

            // Alert Banner
            _alertBannerBorder = new Border { Background = BrushHex("#450A0A"), BorderBrush = AccRed, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(18, 6, 18, 6), Visibility = Visibility.Collapsed };
            _txtAlertBanner = new TextBlock { Foreground = BrushHex("#FECACA"), FontSize = 12, FontWeight = FontWeights.SemiBold };
            _alertBannerBorder.Child = _txtAlertBanner;
            Grid.SetRow(_alertBannerBorder, 1);
            mainGrid.Children.Add(_alertBannerBorder);

            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(18, 16, 18, 22) };
            var contentHost = new Grid();
            _tabPanels["Overview"] = BuildOverviewTab();
            _tabPanels["All Sensors"] = BuildSensorsTab();
            _tabPanels["CPU, GPU & NPU"] = BuildCpuTab();
            _tabPanels["Processes"] = BuildProcessesTab();
            _tabPanels["Battery & Power"] = BuildPowerTab();
            _tabPanels["Storage & SSD"] = BuildStorageTab();
            _tabPanels["Network & Wi-Fi"] = BuildNetworkTab();
            _tabPanels["Alerts & Logs"] = BuildAlertsLogsTab();
            _tabPanels["System Summary"] = BuildSummaryTab();
            foreach (var p in _tabPanels.Values) { p.Visibility = Visibility.Collapsed; contentHost.Children.Add(p); }
            scroll.Content = contentHost;
            Grid.SetRow(scroll, 2);
            mainGrid.Children.Add(scroll);

            Grid.SetColumn(mainGrid, 1);
            root.Children.Add(mainGrid);
            return root;
        }

        static Grid MakeMetaRow(string label, out TextBlock valBlock)
        {
            var g = new Grid { Margin = new Thickness(0, 2, 0, 0) };
            g.Children.Add(new TextBlock { Text = label, FontSize = 11, Foreground = TextMuted, HorizontalAlignment = HorizontalAlignment.Left });
            valBlock = new TextBlock { Text = "--", FontSize = 11, FontFamily = new FontFamily("Cascadia Code, Consolas"), HorizontalAlignment = HorizontalAlignment.Right };
            g.Children.Add(valBlock);
            return g;
        }

        void SelectTab(string tabName)
        {
            if (!_tabPanels.ContainsKey(tabName)) tabName = "Overview";
            _activeTab = tabName;
            _settings.ActiveTab = tabName;
            foreach (var kv in _tabPanels) kv.Value.Visibility = kv.Key == tabName ? Visibility.Visible : Visibility.Collapsed;
            foreach (var kv in _navButtons)
            {
                bool active = kv.Key == tabName;
                kv.Value.Background = active ? BrushHex("#152B47") : Brushes.Transparent;
                kv.Value.BorderBrush = active ? BrushHex("#2A5480") : Brushes.Transparent;
                kv.Value.Foreground = active ? TextPrimary : TextMuted;
            }
            if (_latest != null) RenderSnapshot(_latest);
        }

        Border MakeKpiCard(string title, Brush accent, string badgeBg, out TextBlock valTxt, out TextBlock badgeTxt, out Border barFill, out TextBlock subTxt)
        {
            TextBlock dummy;
            return MakeKpiCardWithTitle(title, accent, badgeBg, out dummy, out valTxt, out badgeTxt, out barFill, out subTxt);
        }

        Border MakeKpiCardWithTitle(string title, Brush accent, string badgeBg, out TextBlock titleTxt, out TextBlock valTxt, out TextBlock badgeTxt, out Border barFill, out TextBlock subTxt)
        {
            var card = MakeCard(13);
            card.Margin = new Thickness(0, 0, 10, 12);
            var st = new StackPanel();
            var top = new Grid();
            titleTxt = new TextBlock { Text = title, FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = TextMuted, VerticalAlignment = VerticalAlignment.Center };
            top.Children.Add(titleTxt);
            var badge = MakeBadge("--", accent, badgeBg, out badgeTxt);
            badge.HorizontalAlignment = HorizontalAlignment.Right;
            top.Children.Add(badge);
            st.Children.Add(top);
            valTxt = new TextBlock { Text = "--", FontSize = 24, FontWeight = FontWeights.Bold, FontFamily = FontMono, Margin = new Thickness(0, 6, 0, 6) };
            st.Children.Add(valTxt);
            var track = new Grid { Height = 6, Background = BgInner };
            barFill = new Border { Background = accent, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            track.Children.Add(barFill);
            st.Children.Add(track);
            subTxt = new TextBlock { Text = "--", FontSize = 11, Foreground = TextMuted, Margin = new Thickness(0, 6, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            st.Children.Add(subTxt);
            card.Child = st;
            return card;
        }

        FrameworkElement BuildOverviewTab()
        {
            var root = new StackPanel();
            var kpiGrid = new UniformGrid { Columns = 5, Margin = new Thickness(0, 0, -10, 2) };
            kpiGrid.Children.Add(MakeKpiCard("CPU LOAD", AccBlue, "#102A43", out _ovCpuVal, out _ovCpuBadge, out _ovCpuBar, out _ovCpuSub));
            kpiGrid.Children.Add(MakeKpiCard("GPU LOAD", AccPurple, "#251842", out _ovGpuVal, out _ovGpuBadge, out _ovGpuBar, out _ovGpuSub));
            kpiGrid.Children.Add(MakeKpiCard("MEMORY USED", AccCyan, "#0D303A", out _ovMemVal, out _ovMemBadge, out _ovMemBar, out _ovMemSub));
            kpiGrid.Children.Add(MakeKpiCard("PEAK THERMAL", AccAmber, "#3B2B0B", out _ovTempVal, out _ovTempBadge, out _ovTempBar, out _ovTempSub));
            kpiGrid.Children.Add(MakeKpiCardWithTitle("BATTERY POWER", AccGreen, "#113823", out _ovBatTitle, out _ovBatVal, out _ovBatBadge, out _ovBatBar, out _ovBatSub));
            root.Children.Add(kpiGrid);

            // Pinned Favorites strip + NPU pill
            var pinCard = MakeCard(12);
            pinCard.Margin = new Thickness(0, 0, 0, 12);
            var pinSt = new StackPanel();
            var pinHdr = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            pinHdr.Children.Add(new TextBlock { Text = "Pinned Favorite Sensors (pin/unpin in All Sensors)", FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = TextMuted, VerticalAlignment = VerticalAlignment.Center });
            _ovNpuChipBorder = new Border
            {
                Background = BrushHex("#0B3442"),
                BorderBrush = AccCyan,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(99),
                Padding = new Thickness(10, 3, 10, 3),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
                Visibility = Visibility.Collapsed
            };
            _ovNpuChipText = new TextBlock { Text = "NPU --%", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = AccCyan, FontFamily = FontMono };
            _ovNpuChipBorder.Child = _ovNpuChipText;
            _ovNpuChipBorder.MouseLeftButtonUp += (s, e) => SelectTab("CPU, GPU & NPU");
            pinHdr.Children.Add(_ovNpuChipBorder);
            pinSt.Children.Add(pinHdr);
            _pinnedWrap = new WrapPanel();
            pinSt.Children.Add(_pinnedWrap);
            pinCard.Child = pinSt;
            root.Children.Add(pinCard);

            var chartsGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            chartsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            chartsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            chartsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var c1 = MakeChartCard("Compute & Thermals", "CPU % (Blue)  •  GPU % (Purple)  •  Peak °C (Amber)", out _chartCompute, 175);
            Grid.SetColumn(c1, 0);
            chartsGrid.Children.Add(c1);
            var c2 = MakeChartCard("Power & Memory", "Battery Power W (Green)  •  RAM % (Cyan)", out _chartPowerMem, 175);
            Grid.SetColumn(c2, 2);
            chartsGrid.Children.Add(c2);
            root.Children.Add(chartsGrid);

            var bottomGrid = new Grid();
            bottomGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });
            bottomGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            bottomGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var tzCard = MakeCard(14);
            var tzStack = new StackPanel();
            tzStack.Children.Add(new TextBlock { Text = "Active ACPI Thermal Zones (°C)", FontSize = 13.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
            _thermalPills = new WrapPanel();
            tzStack.Children.Add(_thermalPills);
            tzCard.Child = tzStack;
            Grid.SetColumn(tzCard, 0);
            bottomGrid.Children.Add(tzCard);

            var ioCard = MakeCard(14);
            var ioStack = new StackPanel();
            ioStack.Children.Add(new TextBlock { Text = "I/O Throughput", FontSize = 13.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
            var ioGrid = new UniformGrid { Columns = 2 };
            ioGrid.Children.Add(MakeIoBox("Disk Read", out _ovDiskRead));
            ioGrid.Children.Add(MakeIoBox("Disk Write", out _ovDiskWrite));
            ioGrid.Children.Add(MakeIoBox("Network Down", out _ovNetDown));
            ioGrid.Children.Add(MakeIoBox("Network Up", out _ovNetUp));
            ioStack.Children.Add(ioGrid);
            ioCard.Child = ioStack;
            Grid.SetColumn(ioCard, 2);
            bottomGrid.Children.Add(ioCard);

            root.Children.Add(bottomGrid);
            return root;
        }

        Border MakeChartCard(string title, string sub, out Canvas canvas, double height = 190)
        {
            var card = MakeCard(14);
            var st = new StackPanel();
            st.Children.Add(new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeights.SemiBold });
            st.Children.Add(new TextBlock { Text = sub, FontSize = 11, Foreground = TextMuted, Margin = new Thickness(0, 2, 0, 8) });
            var box = new Border { Background = BgInner, BorderBrush = BorderCard, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Height = height };
            canvas = new Canvas { ClipToBounds = true };
            canvas.SizeChanged += (s, e) => { if (_latest != null) RedrawCharts(); };
            box.Child = canvas;
            st.Children.Add(box);
            card.Child = st;
            return card;
        }

        Border MakeIoBox(string label, out TextBlock valTxt)
        {
            var b = new Border { Background = BgInner, BorderBrush = BorderCard, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(9), Margin = new Thickness(3) };
            var st = new StackPanel();
            st.Children.Add(new TextBlock { Text = label, FontSize = 10.5, Foreground = TextMuted });
            valTxt = new TextBlock { Text = "--", FontSize = 14, FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("Cascadia Code, Consolas"), Margin = new Thickness(0, 3, 0, 0) };
            st.Children.Add(valTxt);
            b.Child = st;
            return b;
        }

        FrameworkElement BuildSensorsTab()
        {
            var card = MakeCard(16);
            var st = new StackPanel();
            var hdr = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            var titleStack = new StackPanel();
            titleStack.Children.Add(new TextBlock { Text = "All Sensors (HWiNFO View)", FontSize = 15, FontWeight = FontWeights.SemiBold });
            titleStack.Children.Add(new TextBlock { Text = "Click ☆ to pin to Overview  •  Click any sensor name to open full live graph", FontSize = 11.5, Foreground = TextMuted });
            hdr.Children.Add(titleStack);
            _txtSensorSearch = new TextBox { Width = 260, Height = 28, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Background = BgInner, Foreground = TextPrimary, BorderBrush = BorderCard, Padding = new Thickness(8, 4, 8, 4) };
            _txtSensorSearch.TextChanged += (s, e) => RenderSensorList();
            hdr.Children.Add(_txtSensorSearch);
            st.Children.Add(hdr);

            var colHdr = MakeSensorRowGrid(true);
            colHdr.Children.Add(MakeCell("PIN", 0, TextMuted, true));
            colHdr.Children.Add(MakeCell("SENSOR", 1, TextMuted, true));
            colHdr.Children.Add(MakeCell("CURRENT", 2, TextMuted, true));
            colHdr.Children.Add(MakeCell("MINIMUM", 3, TextMuted, true));
            colHdr.Children.Add(MakeCell("MAXIMUM", 4, TextMuted, true));
            colHdr.Children.Add(MakeCell("AVERAGE", 5, TextMuted, true));
            colHdr.Children.Add(MakeCell("TREND", 6, TextMuted, true));
            st.Children.Add(new Border { BorderBrush = BorderCard, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 0, 0, 6), Child = colHdr });

            _sensorsListHost = new StackPanel();
            st.Children.Add(_sensorsListHost);
            card.Child = st;
            return card;
        }

        FrameworkElement BuildCpuTab()
        {
            var root = new StackPanel();
            var cpuCard = MakeCard(16);
            var st = new StackPanel();
            var hdr = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            var left = new StackPanel();
            _cpuTitle = new TextBlock { Text = "Processor Cores", FontSize = 15, FontWeight = FontWeights.SemiBold };
            _cpuSub = new TextBlock { Text = "--", FontSize = 12, Foreground = TextMuted };
            left.Children.Add(_cpuTitle);
            left.Children.Add(_cpuSub);
            hdr.Children.Add(left);
            var b = MakeBadge("Total --%", AccBlue, "#102A43", out _cpuBadge);
            b.HorizontalAlignment = HorizontalAlignment.Right;
            b.VerticalAlignment = VerticalAlignment.Center;
            hdr.Children.Add(b);
            st.Children.Add(hdr);
            _coresWrap = new WrapPanel();
            st.Children.Add(_coresWrap);
            cpuCard.Child = st;
            root.Children.Add(cpuCard);

            _gpusStack = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
            root.Children.Add(_gpusStack);

            _npusStack = new StackPanel { Margin = new Thickness(0, 0, 0, 0) };
            root.Children.Add(_npusStack);
            return root;
        }

        FrameworkElement BuildProcessesTab()
        {
            var card = MakeCard(16);
            var st = new StackPanel();
            var hdr = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            var left = new StackPanel();
            left.Children.Add(new TextBlock { Text = "Top Resource Consumers", FontSize = 15, FontWeight = FontWeights.SemiBold });
            left.Children.Add(new TextBlock { Text = "Live CPU %, Private Working Set RAM (matches Task Manager), and GPU activity", FontSize = 12, Foreground = TextMuted });
            hdr.Children.Add(left);

            var sortBtns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            _btnGroupProcs = MakeToolbarBtn("Group by App");
            _btnGroupProcs.Margin = new Thickness(0, 0, 10, 0);
            _btnGroupProcs.Click += (s, e) => { _groupProcsByApp = !_groupProcsByApp; UpdateProcSortButtons(); if (_latest != null) RenderProcesses(_latest); };
            sortBtns.Children.Add(_btnGroupProcs);

            _procSortBtns.Clear();
            foreach (var mode in new[] { "CPU", "RAM", "GPU" })
            {
                string m = mode;
                var b = MakeToolbarBtn("Sort: " + m);
                b.Click += (s, e) => { _procSortMode = m; UpdateProcSortButtons(); if (_latest != null) RenderProcesses(_latest); };
                _procSortBtns[m] = b;
                sortBtns.Children.Add(b);
            }
            UpdateProcSortButtons();
            hdr.Children.Add(sortBtns);
            st.Children.Add(hdr);

            _procListHost = new StackPanel();
            st.Children.Add(_procListHost);
            card.Child = st;
            return card;
        }

        FrameworkElement BuildPowerTab()
        {
            var root = new StackPanel();
            var hero = MakeCard(18);
            hero.Margin = new Thickness(0, 0, 0, 12);
            var hg = new Grid();
            var left = new StackPanel();
            _pwLabel = new TextBlock { Text = "NET BATTERY POWER", FontSize = 11, FontWeight = FontWeights.Bold, Foreground = TextMuted };
            _pwWatts = new TextBlock { Text = "-- W", FontSize = 38, FontWeight = FontWeights.Bold, FontFamily = new FontFamily("Cascadia Code, Consolas"), Foreground = AccGreen, Margin = new Thickness(0, 4, 0, 4) };
            _pwSub = new TextBlock { Text = "Direct IOCTL_BATTERY_QUERY_STATUS", FontSize = 12, Foreground = TextMuted };
            left.Children.Add(_pwLabel);
            left.Children.Add(_pwWatts);
            left.Children.Add(_pwSub);
            hg.Children.Add(left);

            var right = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            _pwPct = new TextBlock { Text = "--%", FontSize = 30, FontWeight = FontWeights.Bold, FontFamily = new FontFamily("Cascadia Code, Consolas"), HorizontalAlignment = HorizontalAlignment.Right };
            _pwEta = new TextBlock { Text = "Est. --", FontSize = 12, Foreground = TextMuted, HorizontalAlignment = HorizontalAlignment.Right };
            right.Children.Add(_pwPct);
            right.Children.Add(_pwEta);
            hg.Children.Add(right);
            hero.Child = hg;
            root.Children.Add(hero);

            var metrics = new UniformGrid { Columns = 4, Margin = new Thickness(0, 0, -10, 12) };
            metrics.Children.Add(MakePowerBox("VOLTAGE", out _pwVolts));
            metrics.Children.Add(MakePowerBox("EST. CURRENT", out _pwAmps));
            metrics.Children.Add(MakePowerBox("STORED ENERGY", out _pwEnergy));
            metrics.Children.Add(MakePowerBox("HEALTH & CYCLES", out _pwHealth));
            root.Children.Add(metrics);

            var chartsRow = new Grid();
            chartsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.3, GridUnitType.Star) });
            chartsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            chartsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var chCard = MakeCard(14);
            var cst = new StackPanel();
            var chHdr = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            chHdr.Children.Add(new TextBlock { Text = "Live Wattage Timeline (W)", FontSize = 13.5, FontWeight = FontWeights.SemiBold });
            _pwPeakAvg = new TextBlock { Text = "Peak: -- W  •  Avg: -- W", FontSize = 11.5, Foreground = TextMuted, HorizontalAlignment = HorizontalAlignment.Right, FontFamily = new FontFamily("Cascadia Code, Consolas") };
            chHdr.Children.Add(_pwPeakAvg);
            cst.Children.Add(chHdr);
            var cbox = new Border { Background = BgInner, BorderBrush = BorderCard, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Height = 190 };
            _chartBattery = new Canvas { ClipToBounds = true };
            _chartBattery.SizeChanged += (s, e) => { if (_latest != null) RedrawCharts(); };
            cbox.Child = _chartBattery;
            cst.Children.Add(cbox);
            chCard.Child = cst;
            Grid.SetColumn(chCard, 0);
            chartsRow.Children.Add(chCard);

            var ccCard = MakeChartCard("Charging Curve (% vs W)", "Recorded during active charging sessions", out _chartChargeCurve, 190);
            Grid.SetColumn(ccCard, 2);
            chartsRow.Children.Add(ccCard);
            root.Children.Add(chartsRow);
            return root;
        }

        Border MakePowerBox(string label, out TextBlock valTxt)
        {
            var card = MakeCard(13);
            card.Margin = new Thickness(0, 0, 10, 0);
            var st = new StackPanel();
            st.Children.Add(new TextBlock { Text = label, FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = TextMuted });
            valTxt = new TextBlock { Text = "--", FontSize = 18, FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("Cascadia Code, Consolas"), Margin = new Thickness(0, 5, 0, 0) };
            st.Children.Add(valTxt);
            card.Child = st;
            return card;
        }

        FrameworkElement BuildStorageTab()
        {
            _storageHost = new StackPanel();
            _storageHost.Children.Add(new TextBlock { Text = "Loading SSD & storage SMART telemetry...", FontSize = 13, Foreground = TextMuted });
            return _storageHost;
        }

        FrameworkElement BuildNetworkTab()
        {
            var root = new StackPanel();
            var wifiHero = MakeCard(16);
            wifiHero.Margin = new Thickness(0, 0, 0, 12);
            var st = new StackPanel();
            st.Children.Add(new TextBlock { Text = "Wi-Fi & Network Diagnostics", FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10) });
            var grid = new UniformGrid { Columns = 4 };
            grid.Children.Add(MakeIoBox("SSID", out _wfSsid));
            grid.Children.Add(MakeIoBox("Band & Channel", out _wfBand));
            grid.Children.Add(MakeIoBox("Link Speed (Rx / Tx)", out _wfLink));
            grid.Children.Add(MakeIoBox("Signal Quality", out _wfSignal));
            grid.Children.Add(MakeIoBox("Local / Gateway IP", out _wfIp));
            grid.Children.Add(MakeIoBox("Gateway Ping", out _wfPing));
            grid.Children.Add(MakeIoBox("Download", out _wfDown));
            grid.Children.Add(MakeIoBox("Upload", out _wfUp));
            st.Children.Add(grid);
            wifiHero.Child = st;
            root.Children.Add(wifiHero);

            root.Children.Add(MakeChartCard("Network Throughput (Mbps)", "Download (Cyan)  •  Upload (Purple)", out _chartNetwork, 220));
            return root;
        }

        FrameworkElement BuildAlertsLogsTab()
        {
            var root = new StackPanel();

            // Alerts & Preferences
            var cfgCard = MakeCard(16);
            cfgCard.Margin = new Thickness(0, 0, 0, 12);
            var cst = new StackPanel();
            cst.Children.Add(new TextBlock { Text = "Alerts, Tray & Diagnostics Preferences", FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10) });

            _chkTray = new CheckBox { Content = "Minimize to System Tray when closing window", IsChecked = _settings.MinimizeToTray, Foreground = TextPrimary, Margin = new Thickness(0, 0, 0, 6) };
            _chkAlerts = new CheckBox { Content = "Enable Thermal & Power Threshold Alerts", IsChecked = _settings.EnableAlerts, Foreground = TextPrimary, Margin = new Thickness(0, 0, 0, 6) };
            _chkPing = new CheckBox { Content = "Measure live Gateway Ping latency (ms)", IsChecked = _settings.EnablePing, Foreground = TextPrimary, Margin = new Thickness(0, 0, 0, 10) };

            _chkTray.Checked += (s, e) => { _settings.MinimizeToTray = true; SaveSettings(); };
            _chkTray.Unchecked += (s, e) => { _settings.MinimizeToTray = false; SaveSettings(); };
            _chkAlerts.Checked += (s, e) => { _settings.EnableAlerts = true; SaveSettings(); };
            _chkAlerts.Unchecked += (s, e) => { _settings.EnableAlerts = false; SaveSettings(); };
            _chkPing.Checked += (s, e) => { _settings.EnablePing = true; SaveSettings(); };
            _chkPing.Unchecked += (s, e) => { _settings.EnablePing = false; SaveSettings(); };

            cst.Children.Add(_chkTray);
            cst.Children.Add(_chkAlerts);
            cst.Children.Add(_chkPing);

            var thRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
            thRow.Children.Add(MakeThresholdInput("Max CPU/ACPI Temp (°C):", _settings.AlertTempC.ToString("0"), out _txtAlertTemp));
            thRow.Children.Add(MakeThresholdInput("Max SSD Temp (°C):", _settings.AlertSsdTempC.ToString("0"), out _txtAlertSsd));
            thRow.Children.Add(MakeThresholdInput("Min Charge Power (W):", _settings.AlertMinChargeW.ToString("0"), out _txtAlertWatts));
            var btnSaveTh = MakeToolbarBtn("Save Thresholds", true);
            btnSaveTh.VerticalAlignment = VerticalAlignment.Bottom;
            btnSaveTh.Click += (s, e) =>
            {
                double v1, v2, v3;
                if (double.TryParse(_txtAlertTemp.Text, out v1)) _settings.AlertTempC = v1;
                if (double.TryParse(_txtAlertSsd.Text, out v2)) _settings.AlertSsdTempC = v2;
                if (double.TryParse(_txtAlertWatts.Text, out v3)) _settings.AlertMinChargeW = v3;
                NormalizeSettings();
                _txtAlertTemp.Text = _settings.AlertTempC.ToString("0");
                _txtAlertSsd.Text = _settings.AlertSsdTempC.ToString("0");
                _txtAlertWatts.Text = _settings.AlertMinChargeW.ToString("0");
                SaveSettings();
                ShowToast("Alert thresholds saved (clamped to safe range)");
            };
            thRow.Children.Add(btnSaveTh);
            cst.Children.Add(thRow);
            cfgCard.Child = cst;
            root.Children.Add(cfgCard);

            // Session CSV Logger
            var recCard = MakeCard(16);
            recCard.Margin = new Thickness(0, 0, 0, 12);
            var rst = new StackPanel();
            rst.Children.Add(new TextBlock { Text = "Background CSV Session Logger", FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
            rst.Children.Add(new TextBlock { Text = "Continuously records CPU, GPU, Temp, RAM, Battery, SSD & Network every poll to D:\\SysPulse\\exports\\", FontSize = 12, Foreground = TextMuted, Margin = new Thickness(0, 0, 0, 10) });
            var recRow = new StackPanel { Orientation = Orientation.Horizontal };
            _btnRecord = MakeToolbarBtn("Start Recording", true);
            _btnRecord.Margin = new Thickness(0, 0, 12, 0);
            _btnRecord.Click += (s, e) => ToggleRecording();
            _txtRecStatus = new TextBlock { Text = "Idle", FontSize = 12, Foreground = TextMuted, VerticalAlignment = VerticalAlignment.Center };
            recRow.Children.Add(_btnRecord);
            recRow.Children.Add(_txtRecStatus);
            rst.Children.Add(recRow);
            recCard.Child = rst;
            root.Children.Add(recCard);

            // Long-term Health History
            var histCard = MakeCard(16);
            var hst = new StackPanel();
            hst.Children.Add(new TextBlock { Text = "Long-Term Battery & SSD Health Log (history.json)", FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
            _historyListHost = new StackPanel();
            hst.Children.Add(_historyListHost);
            histCard.Child = hst;
            root.Children.Add(histCard);

            return root;
        }

        static StackPanel MakeThresholdInput(string label, string val, out TextBox tb)
        {
            var st = new StackPanel { Margin = new Thickness(0, 0, 14, 0) };
            st.Children.Add(new TextBlock { Text = label, FontSize = 11, Foreground = TextMuted, Margin = new Thickness(0, 0, 0, 4) });
            tb = new TextBox { Text = val, Width = 80, Height = 26, Background = BgInner, Foreground = TextPrimary, BorderBrush = BorderCard, Padding = new Thickness(6, 3, 6, 3) };
            st.Children.Add(tb);
            return st;
        }

        void ToggleRecording()
        {
            if (!_isRecording)
            {
                Directory.CreateDirectory(_exportsDir);
                _recordingPath = System.IO.Path.Combine(_exportsDir, "session-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".csv");
                File.WriteAllText(_recordingPath, "Timestamp,CPU_Pct,CPU_MHz,GPU_Pct,PeakTemp_C,RAM_Used_GB,BatState,Bat_W,Bat_Pct,SSD_Temp_C,NetDown_Mbps,NetUp_Mbps\r\n", Encoding.UTF8);
                _recordingCount = 0;
                _isRecording = true;
                _btnRecord.Content = "Stop Recording";
                _txtRecStatus.Text = "Recording to " + _recordingPath;
                _txtRecStatus.Foreground = AccGreen;
            }
            else
            {
                _isRecording = false;
                _btnRecord.Content = "Start Recording";
                _txtRecStatus.Text = string.Format("Stopped ({0} samples saved to {1})", _recordingCount, _recordingPath);
                _txtRecStatus.Foreground = TextMuted;
            }
        }

        FrameworkElement BuildSummaryTab()
        {
            _summaryWrap = new WrapPanel();
            return _summaryWrap;
        }

        void ApplySummary(SystemSummary s)
        {
            if (s == null) return;
            _txtTopHardware.Text = string.Format("{0} {1}  •  {2}  •  {3:0.##} GB @ {4} MT/s",
                s.Manufacturer, string.IsNullOrEmpty(s.Family) ? s.Model : s.Family,
                s.CpuName.Replace("(R)", "").Replace("(TM)", ""), s.TotalRamGB, s.RamSpeedMTs);

            _ovCpuSub.Text = string.Format("{0} Cores / {1} Threads • Max {2} MHz", s.CpuCores, s.CpuThreads, s.CpuMaxMHz);
            _ovGpuSub.Text = s.GpuName;
            _ovMemBadge.Text = s.RamSpeedMTs > 0 ? s.RamSpeedMTs + " MT/s" : "RAM";

            _cpuTitle.Text = s.CpuName;
            _cpuSub.Text = string.Format("{0} Cores • L2 Cache {1:0} MB • Max {2} MHz", s.CpuCores, s.L2CacheKB / 1024.0, s.CpuMaxMHz);

            _summaryWrap.Children.Clear();
            AddSummaryCard("System & Firmware", new[]
            {
                Tuple.Create("Device", string.Format("{0} {1} ({2})", s.Manufacturer, s.Family, s.Model)),
                Tuple.Create("Hostname", s.Hostname),
                Tuple.Create("Motherboard", s.Board),
                Tuple.Create("BIOS", string.Format("{0} ({1})", s.BiosVersion, s.BiosDate)),
                Tuple.Create("OS", string.Format("{0} (Build {1})", s.OsName, s.OsBuild)),
                Tuple.Create("Architecture", s.OsArch)
            });
            AddSummaryCard("Processor & Memory", new[]
            {
                Tuple.Create("CPU", s.CpuName),
                Tuple.Create("Caption", s.CpuCaption),
                Tuple.Create("Cores / Threads", string.Format("{0} / {1}", s.CpuCores, s.CpuThreads)),
                Tuple.Create("Max Clock", s.CpuMaxMHz + " MHz"),
                Tuple.Create("L2 Cache", (s.L2CacheKB / 1024.0).ToString("0") + " MB"),
                Tuple.Create("RAM", string.Format("{0:0.##} GB @ {1} MT/s", s.TotalRamGB, s.RamSpeedMTs))
            });
            var gfxBatRows = new List<Tuple<string, string>>();
            if (s.Gpus.Count > 0)
            {
                for (int gi = 0; gi < s.Gpus.Count; gi++)
                {
                    var g = s.Gpus[gi];
                    string vramStr = g.TotalVramMB >= 1024 ? string.Format("{0:0.##} GB VRAM", g.TotalVramMB / 1024.0) : (g.TotalVramMB + " MB VRAM");
                    gfxBatRows.Add(Tuple.Create("GPU " + gi + (g.IsDedicated ? " (Dedicated)" : " (Integrated)"), string.Format("{0} • {1}", g.Name, vramStr)));
                    if (!string.IsNullOrEmpty(g.Driver)) gfxBatRows.Add(Tuple.Create("GPU " + gi + " Driver", g.Driver));
                }
            }
            else
            {
                gfxBatRows.Add(Tuple.Create("GPU", s.GpuName));
                gfxBatRows.Add(Tuple.Create("GPU Driver", s.GpuDriver));
            }
            gfxBatRows.Add(Tuple.Create("Display", s.DisplayMode));
            if (s.Npus.Count > 0)
            {
                for (int ni = 0; ni < s.Npus.Count; ni++)
                {
                    var np = s.Npus[ni];
                    string drvMeta = !string.IsNullOrEmpty(np.DriverVersion)
                        ? (np.DriverVersion + (!string.IsNullOrEmpty(np.DriverDate) ? (" (" + np.DriverDate + ")") : ""))
                        : np.Status;
                    gfxBatRows.Add(Tuple.Create("NPU " + ni + " (Neural)", np.Name));
                    gfxBatRows.Add(Tuple.Create("NPU " + ni + " Driver", string.Format("{0} • {1}", string.IsNullOrEmpty(np.Manufacturer) ? "ComputeAccelerator" : np.Manufacturer, drvMeta)));
                }
            }
            else
            {
                gfxBatRows.Add(Tuple.Create("NPU (Neural)", "Not detected on this system"));
            }
            if (s.HasBattery)
            {
                gfxBatRows.Add(Tuple.Create("Battery", s.BatteryName));
                gfxBatRows.Add(Tuple.Create("Design / Full Cap", string.Format("{0:0.##} Wh / {1:0.##} Wh", s.BatteryDesignWh, s.BatteryFullWh)));
                gfxBatRows.Add(Tuple.Create("Health / Cycles", string.Format("{0:0.#}% • {1} cycles", s.BatteryHealthPct, s.BatteryCycles)));
            }
            else
            {
                gfxBatRows.Add(Tuple.Create("Power Source", "Desktop AC (No System Battery)"));
            }
            AddSummaryCard("Graphics, NPU & Power", gfxBatRows.ToArray());

            var storageRows = new List<Tuple<string, string>>();
            foreach (var d in s.Drives) storageRows.Add(Tuple.Create("Drive", d));
            foreach (var v in s.Volumes) storageRows.Add(Tuple.Create(v.Drive + " (" + v.Label + ")", string.Format("{0:0.#} / {1:0.#} GB ({2:0.#}% used)", v.UsedGB, v.SizeGB, v.UsedPct)));
            foreach (var n in s.Networks) storageRows.Add(Tuple.Create("Network", n));
            AddSummaryCard("Storage & Network", storageRows.ToArray());
        }

        void AddSummaryCard(string title, Tuple<string, string>[] rows)
        {
            var card = MakeCard(16);
            card.Width = 460;
            card.Margin = new Thickness(0, 0, 14, 14);
            var st = new StackPanel();
            st.Children.Add(new TextBlock { Text = title, FontSize = 14.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10) });
            foreach (var r in rows)
            {
                var row = new Grid { Margin = new Thickness(0, 0, 0, 7) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var k = new TextBlock { Text = r.Item1, FontSize = 12, Foreground = TextMuted };
                var v = new TextBlock { Text = r.Item2, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Right, TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Cascadia Code, Consolas") };
                Grid.SetColumn(k, 0);
                Grid.SetColumn(v, 1);
                row.Children.Add(k);
                row.Children.Add(v);
                st.Children.Add(row);
            }
            card.Child = st;
            _summaryWrap.Children.Add(card);
        }

        async Task RefreshOnceAsync()
        {
            if (_paused || _isPolling) return;
            _isPolling = true;
            try
            {
                bool needPing = _settings.EnablePing && (_activeTab == "Network & Wi-Fi" || _activeTab == "Overview");
                bool needProcs = (_activeTab == "Processes");
                var snap = await Task.Run(() => _collector.Poll(needPing, needProcs));
                _latest = snap;
                RecordHealthHistoryIfNeeded(snap);
                RenderSnapshot(snap);
            }
            catch { }
            finally { _isPolling = false; }
        }

        void RecordSensor(string key, string group, string name, double val, string unit, string colorHex)
        {
            if (double.IsNaN(val) || double.IsInfinity(val)) return;
            SensorStat s;
            if (!_stats.TryGetValue(key, out s))
            {
                if (_stats.Count >= 512) return;
                s = new SensorStat { Key = key, Group = group, Name = name, Unit = unit, ColorHex = colorHex, Current = val, Min = val, Max = val, Sum = val, Count = 1 };
                s.Samples.Add(val);
                _stats[key] = s;
            }
            else
            {
                s.Current = val;
                if (val < s.Min) s.Min = val;
                if (val > s.Max) s.Max = val;
                s.Sum += val;
                s.Count++;
                s.Samples.Add(val);
                if (s.Samples.Count > 45) s.Samples.RemoveAt(0);
            }
        }

        static void PushHist(List<double> list, double val)
        {
            list.Add(val);
            if (list.Count > MaxHist) list.RemoveAt(0);
        }

        static void SetBarPct(Border bar, double pct)
        {
            var parent = bar.Parent as FrameworkElement;
            if (parent != null && parent.ActualWidth > 0)
                bar.Width = (parent.ActualWidth * Math.Max(0, Math.Min(100, pct))) / 100.0;
        }

        void RenderSnapshot(TelemetrySnapshot t)
        {
            // Tray & Power Mode
            _txtPowerModeBadge.Text = t.PowerMode;
            double ssd0Temp = t.DrivesSmart.Count > 0 && t.DrivesSmart[0].HasSmart ? t.DrivesSmart[0].TempC : 0;
            if (_trayIcon != null)
            {
                string trayTxt = string.Format("SysPulse | CPU {0}% | {1:0.0}°C | {2:0.0}W ({3}%)", t.CpuLoadPct, t.TempMaxC, t.BatWatts, t.BatPct);
                _trayIcon.Text = trayTxt.Length > 63 ? trayTxt.Substring(0, 63) : trayTxt;
            }

            if (_miniMode)
            {
                _miniCpu.Text = t.CpuLoadPct + "%";
                _miniTemp.Text = t.TempMaxC.ToString("0.0") + " °C";
                _miniPower.Text = (t.BatState == "CHARGING" ? "+" : (t.BatState == "DISCHARGING" ? "-" : "")) + t.BatWatts.ToString("0.0") + "W (" + t.BatPct + "%)";
                _miniSsd.Text = ssd0Temp > 0 ? ssd0Temp.ToString("0.0") + " °C" : "--";
                return;
            }

            _liveDot.Fill = AccGreen;
            _txtLiveStatus.Text = "LIVE • " + t.Timestamp.ToString("HH:mm:ss");
            _txtUptime.Text = t.Uptime;
            _txtPollMs.Text = t.PollMs.ToString("0") + " ms";

            PushHist(_histCpu, t.CpuLoadPct);
            PushHist(_histGpu, t.GpuLoadPct);
            PushHist(_histTemp, t.TempMaxC);
            PushHist(_histRam, t.MemUsedPct);
            PushHist(_histWatts, t.BatWatts);
            PushHist(_histNetDown, t.NetDownMbps);
            PushHist(_histNetUp, t.NetUpMbps);
            if (t.BatState == "CHARGING" && t.BatWatts > 0) _chargeCurve[t.BatPct] = t.BatWatts;

            string cpuGroup = (_collector.Summary != null && !string.IsNullOrEmpty(_collector.Summary.CpuName))
                ? "CPU (" + _collector.Summary.CpuName.Replace("(R)", "").Replace("(TM)", "").Trim() + ")" : "CPU";
            string gpuGroup = (_collector.Summary != null && !string.IsNullOrEmpty(_collector.Summary.GpuName))
                ? "GPU (" + _collector.Summary.GpuName.Replace("(R)", "").Replace("(TM)", "").Trim() + ")" : "GPU";

            RecordSensor("cpu.load", cpuGroup, "Total CPU Utilization", t.CpuLoadPct, "%", "#38BDF8");
            RecordSensor("cpu.freq", cpuGroup, "Average Clock", t.CpuFreqMHz, "MHz", "#38BDF8");
            for (int i = 0; i < t.Cores.Count; i++)
            {
                RecordSensor("cpu.c" + i + ".load", cpuGroup, "Core #" + i + " Load", t.Cores[i].LoadPct, "%", "#60A5FA");
                RecordSensor("cpu.c" + i + ".freq", cpuGroup, "Core #" + i + " Clock", t.Cores[i].FreqMHz, "MHz", "#818CF8");
            }
            for (int gi = 0; gi < t.Gpus.Count; gi++)
            {
                var g = t.Gpus[gi];
                string gGrp = "GPU #" + gi + " (" + g.Name.Replace("(R)", "").Replace("(TM)", "").Trim() + ")";
                RecordSensor("gpu" + gi + ".load", gGrp, "GPU Activity", g.LoadPct, "%", "#A78BFA");
                RecordSensor("gpu" + gi + ".3d", gGrp, "GPU 3D Engine", g.Engine3DPct, "%", "#A78BFA");
                RecordSensor("gpu" + gi + ".video", gGrp, "GPU Video Engine", g.EngineVideoPct, "%", "#C084FC");
                if (g.TotalVramMB > 256 || g.DedicatedUsedMB > 0)
                    RecordSensor("gpu" + gi + ".vram", gGrp, "Dedicated VRAM Used", g.DedicatedUsedMB, "MB", "#C084FC");
                RecordSensor("gpu" + gi + ".shared", gGrp, "Shared GPU Memory", g.SharedUsedMB, "MB", "#C084FC");
                if (g.HasNvml)
                {
                    if (g.TempC > 0) RecordSensor("gpu" + gi + ".temp", gGrp, "GPU Core Temperature", g.TempC, "°C", g.TempC > 80 ? "#F87171" : "#FBBF24");
                    if (g.CoreMHz > 0) RecordSensor("gpu" + gi + ".clock", gGrp, "GPU Core Clock", g.CoreMHz, "MHz", "#38BDF8");
                    if (g.MemMHz > 0) RecordSensor("gpu" + gi + ".memclk", gGrp, "VRAM Clock", g.MemMHz, "MHz", "#22D3EE");
                    if (g.PowerW > 0) RecordSensor("gpu" + gi + ".power", gGrp, "GPU Power Draw", g.PowerW, "W", "#4ADE80");
                    if (g.FanPct >= 0) RecordSensor("gpu" + gi + ".fan", gGrp, "GPU Fan Speed", g.FanPct, "%", "#94A3B8");
                }
            }
            if (t.Gpus.Count == 0)
            {
                RecordSensor("gpu.load", gpuGroup, "GPU Activity", t.GpuLoadPct, "%", "#A78BFA");
                RecordSensor("gpu.3d", gpuGroup, "GPU 3D Engine", t.Gpu3DPct, "%", "#A78BFA");
                RecordSensor("gpu.video", gpuGroup, "GPU Video Engine", t.GpuVideoPct, "%", "#C084FC");
                RecordSensor("gpu.mem", gpuGroup, "Shared GPU Memory", t.GpuSharedMB, "MB", "#C084FC");
            }
            for (int ni = 0; ni < t.Npus.Count; ni++)
            {
                var np = t.Npus[ni];
                string nGrp = "NPU #" + ni + " (" + np.Name.Replace("(R)", "").Replace("(TM)", "").Trim() + ")";
                RecordSensor("npu" + ni + ".load", nGrp, "NPU AI Compute Load", np.LoadPct, "%", "#22D3EE");
                RecordSensor("npu" + ni + ".mem", nGrp, "NPU Shared Memory", np.SharedUsedMB, "MB", "#22D3EE");
            }
            RecordSensor("mem.used", "Memory", "Physical Memory Used", t.MemUsedGB, "GB", "#22D3EE");
            RecordSensor("mem.pct", "Memory", "Memory Load", t.MemUsedPct, "%", "#22D3EE");
            RecordSensor("mem.commit", "Memory", "Committed Memory", t.MemCommitGB, "GB", "#67E8F9");
            RecordSensor("tz.max", "Thermal Zones (ACPI)", "Peak Thermal Zone", t.TempMaxC, "°C", "#FBBF24");
            foreach (var z in t.Thermals)
                RecordSensor("tz." + z.Name, "Thermal Zones (ACPI)", "Zone " + z.Name, z.TempC, "°C", z.TempC > 65 ? "#F87171" : "#FBBF24");
            RecordSensor("bat.watts", "Battery & Power", "Battery Charge/Discharge Power", t.BatWatts, "W", "#4ADE80");
            RecordSensor("bat.volts", "Battery & Power", "Battery Voltage", t.BatVolts, "V", "#4ADE80");
            RecordSensor("bat.amps", "Battery & Power", "Battery Current (est.)", t.BatAmps, "A", "#4ADE80");
            RecordSensor("bat.pct", "Battery & Power", "Charge Level", t.BatPct, "%", "#4ADE80");
            RecordSensor("bat.wh", "Battery & Power", "Remaining Energy", t.BatRemWh, "Wh", "#4ADE80");
            RecordSensor("disk.read", "Storage & Network", "Disk Read Speed", t.DiskReadMBs, "MB/s", "#38BDF8");
            RecordSensor("disk.write", "Storage & Network", "Disk Write Speed", t.DiskWriteMBs, "MB/s", "#38BDF8");
            for (int i = 0; i < t.DrivesSmart.Count; i++)
            {
                var d = t.DrivesSmart[i];
                if (!d.HasSmart) continue;
                string sg = "SSD (" + d.Model + ")";
                RecordSensor("ssd" + i + ".health", sg, "Health Remaining", d.HealthPct, "%", d.HealthPct >= 80 ? "#4ADE80" : "#FBBF24");
                RecordSensor("ssd" + i + ".temp", sg, "Drive Temperature", d.TempC, "°C", d.TempC > 65 ? "#F87171" : "#FBBF24");
                RecordSensor("ssd" + i + ".written", sg, "Total Data Written", d.DataWrittenGB, "GB", "#38BDF8");
                RecordSensor("ssd" + i + ".read", sg, "Total Data Read", d.DataReadGB, "GB", "#22D3EE");
                RecordSensor("ssd" + i + ".hours", sg, "Power-On Hours", d.PowerOnHours, "hrs", "#A78BFA");
                RecordSensor("ssd" + i + ".spare", sg, "Available Spare", d.AvailableSparePct, "%", "#4ADE80");
            }
            RecordSensor("net.down", "Storage & Network", "Network Download", t.NetDownMbps, "Mbps", "#22D3EE");
            RecordSensor("net.up", "Storage & Network", "Network Upload", t.NetUpMbps, "Mbps", "#22D3EE");
            if (t.Wifi.Connected && t.Wifi.SignalPct >= 0) RecordSensor("net.sig", "Storage & Network", "Wi-Fi Signal Quality", t.Wifi.SignalPct, "%", "#4ADE80");
            if (t.PingMs.HasValue) RecordSensor("net.ping", "Storage & Network", "Gateway Ping", t.PingMs.Value, "ms", "#38BDF8");

            // Session Recording
            if (_isRecording && !string.IsNullOrEmpty(_recordingPath))
            {
                try
                {
                    string line = string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3},{4:0.0},{5:0.00},{6},{7:0.00},{8},{9:0.0},{10:0.00},{11:0.00}\r\n",
                        SanitizeCsvCell(t.Timestamp.ToString("yyyy-MM-dd HH:mm:ss")), t.CpuLoadPct, t.CpuFreqMHz, t.GpuLoadPct, t.TempMaxC,
                        t.MemUsedGB, SanitizeCsvCell(t.BatState), t.BatWatts, t.BatPct, ssd0Temp, t.NetDownMbps, t.NetUpMbps);
                    File.AppendAllText(_recordingPath, line, Encoding.UTF8);
                    _recordingCount++;
                    _txtRecStatus.Text = string.Format("Recording ({0} samples) -> {1}", _recordingCount, _recordingPath);
                }
                catch { }
            }

            // Alerts Check
            CheckAlerts(t, ssd0Temp);

            // Overview KPIs
            _ovCpuVal.Text = t.CpuLoadPct + "%";
            _ovCpuBadge.Text = t.CpuFreqMHz + " MHz";
            SetBarPct(_ovCpuBar, t.CpuLoadPct);

            var primaryGpu = t.Gpus.Count > 0 ? t.Gpus[0] : null;
            _ovGpuVal.Text = t.GpuLoadPct + "%";
            if (primaryGpu != null && (primaryGpu.IsDedicated || primaryGpu.TotalVramMB > 256))
            {
                _ovGpuBadge.Text = string.Format("{0:0.0} / {1:0.0} GB", primaryGpu.DedicatedUsedMB / 1024.0, primaryGpu.TotalVramMB / 1024.0);
                _ovGpuSub.Text = primaryGpu.HasNvml
                    ? string.Format("{0} • {1:0}°C • {2:0.0}W", primaryGpu.Name, primaryGpu.TempC, primaryGpu.PowerW)
                    : primaryGpu.Name;
            }
            else
            {
                _ovGpuBadge.Text = "Shared " + t.GpuSharedMB + " MB";
            }
            SetBarPct(_ovGpuBar, t.GpuLoadPct);

            if (_ovNpuChipBorder != null)
            {
                if (t.Npus.Count > 0)
                {
                    var n0 = t.Npus[0];
                    string shortNpu = n0.Name.Replace("(R)", "").Replace("(TM)", "").Trim();
                    int dashIdx = shortNpu.LastIndexOf(" - ");
                    if (dashIdx >= 0 && dashIdx + 3 < shortNpu.Length) shortNpu = shortNpu.Substring(dashIdx + 3).Trim();
                    _ovNpuChipText.Text = string.Format("NPU ({0}): {1}% • {2} MB", shortNpu, n0.LoadPct, n0.SharedUsedMB);
                    _ovNpuChipBorder.Visibility = Visibility.Visible;
                }
                else
                {
                    _ovNpuChipBorder.Visibility = Visibility.Collapsed;
                }
            }

            _ovMemVal.Text = t.MemUsedPct.ToString("0.0") + "%";
            _ovMemSub.Text = string.Format("{0:0.##} / {1:0.##} GB ({2:0.##} GB free)", t.MemUsedGB, t.MemTotalGB, t.MemFreeGB);
            SetBarPct(_ovMemBar, t.MemUsedPct);
            _ovTempVal.Text = t.TempMaxC.ToString("0.0") + " °C";
            _ovTempBadge.Text = "Avg " + t.TempAvgC.ToString("0.0") + " °C";
            _ovTempSub.Text = t.Thermals.Count + " active ACPI zones";
            SetBarPct(_ovTempBar, t.TempMaxC);

            bool hasBattery = _collector.Summary == null || _collector.Summary.HasBattery;
            bool isChg = t.BatState == "CHARGING";
            bool isDis = t.BatState == "DISCHARGING";
            string prefix = isChg ? "+" : (isDis ? "-" : "");
            Brush batBrush = isChg ? AccGreen : (isDis ? AccAmber : AccBlue);

            if (hasBattery)
            {
                _ovBatTitle.Text = "BATTERY POWER";
                _ovBatVal.Text = prefix + t.BatWatts.ToString("0.00") + " W";
                _ovBatVal.Foreground = batBrush;
                _ovBatBadge.Text = t.BatState;
                _ovBatSub.Text = string.Format("{0}% • {1:0.00} V • {2:0.00} A", t.BatPct, t.BatVolts, t.BatAmps);
                SetBarPct(_ovBatBar, t.BatPct);
            }
            else if (primaryGpu != null && primaryGpu.TotalVramMB > 256)
            {
                double vPct = Math.Min(100.0, (primaryGpu.DedicatedUsedMB * 100.0) / Math.Max(1, primaryGpu.TotalVramMB));
                _ovBatTitle.Text = "DEDICATED VRAM";
                _ovBatVal.Text = string.Format("{0:0.00} GB", primaryGpu.DedicatedUsedMB / 1024.0);
                _ovBatVal.Foreground = AccPurple;
                _ovBatBadge.Text = string.Format("{0:0.#} GB MAX", primaryGpu.TotalVramMB / 1024.0);
                _ovBatSub.Text = primaryGpu.HasNvml
                    ? string.Format("{0:0}% • {1} MHz • Fan {2}%", vPct, primaryGpu.CoreMHz, primaryGpu.FanPct >= 0 ? primaryGpu.FanPct.ToString() : "--")
                    : string.Format("{0:0.#}% VRAM used (Desktop AC)", vPct);
                SetBarPct(_ovBatBar, vPct);
            }
            else
            {
                _ovBatTitle.Text = "DESKTOP AC POWER";
                _ovBatVal.Text = string.Format("{0:0.0} Mbps", t.NetDownMbps);
                _ovBatVal.Foreground = AccCyan;
                _ovBatBadge.Text = "AC ONLINE";
                _ovBatSub.Text = string.Format("Down {0:0.0} • Up {1:0.0} Mbps", t.NetDownMbps, t.NetUpMbps);
                SetBarPct(_ovBatBar, Math.Min(100, t.NetDownMbps));
            }

            if (_activeTab == "Overview")
            {
                _pinnedWrap.Children.Clear();
                foreach (var key in _settings.PinnedSensors)
                {
                    SensorStat st;
                    if (!_stats.TryGetValue(key, out st)) continue;
                    var pPill = new Border { Background = BgInner, BorderBrush = BorderCard, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 8, 6), Cursor = Cursors.Hand };
                    var sp = new StackPanel { Orientation = Orientation.Horizontal };
                    sp.Children.Add(new TextBlock { Text = "★ " + st.Name + ": ", FontSize = 11.5, Foreground = TextMuted });
                    sp.Children.Add(new TextBlock { Text = FmtSensor(st.Current, st.Unit), FontSize = 11.5, FontWeight = FontWeights.Bold, FontFamily = new FontFamily("Cascadia Code, Consolas"), Foreground = BrushHex(st.ColorHex) });
                    pPill.Child = sp;
                    string capKey = st.Key, capName = st.Name;
                    pPill.MouseLeftButtonUp += (s, e) => OpenSensorDetail(capKey, capName);
                    _pinnedWrap.Children.Add(pPill);
                }

                _thermalPills.Children.Clear();
                foreach (var z in t.Thermals)
                {
                    var pill = new Border { Background = BgInner, BorderBrush = BorderCard, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 8, 8) };
                    var p = new StackPanel { Orientation = Orientation.Horizontal };
                    p.Children.Add(new TextBlock { Text = z.Name + "  ", FontSize = 12, Foreground = TextMuted });
                    p.Children.Add(new TextBlock { Text = z.TempC.ToString("0.0") + "°C", FontSize = 12, FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("Cascadia Code, Consolas"), Foreground = z.TempC > 65 ? AccRed : (z.TempC > 52 ? AccAmber : AccGreen) });
                    pill.Child = p;
                    _thermalPills.Children.Add(pill);
                }

                _ovDiskRead.Text = t.DiskReadMBs.ToString("0.00") + " MB/s";
                _ovDiskWrite.Text = t.DiskWriteMBs.ToString("0.00") + " MB/s";
                _ovNetDown.Text = t.NetDownMbps.ToString("0.00") + " Mbps";
                _ovNetUp.Text = t.NetUpMbps.ToString("0.00") + " Mbps";
                RedrawCharts();
            }
            else if (_activeTab == "All Sensors") RenderSensorList();
            else if (_activeTab == "CPU, GPU & NPU") RenderCpuGpu(t);
            else if (_activeTab == "Processes") RenderProcesses(t);
            else if (_activeTab == "Battery & Power") RenderPowerTab(t, isChg, isDis, prefix, batBrush);
            else if (_activeTab == "Storage & SSD") RenderStorageTab(t);
            else if (_activeTab == "Network & Wi-Fi") RenderNetworkTab(t);
            else if (_activeTab == "Alerts & Logs") RenderHistoryList();
        }

        void CheckAlerts(TelemetrySnapshot t, double ssdTemp)
        {
            if (!_settings.EnableAlerts) { _alertBannerBorder.Visibility = Visibility.Collapsed; return; }
            var msgs = new List<string>();
            if (t.TempMaxC >= _settings.AlertTempC) msgs.Add(string.Format("High ACPI Temp: {0:0.0}°C (>= {1:0}°C)", t.TempMaxC, _settings.AlertTempC));
            if (t.GpuMaxTempC >= 85.0) msgs.Add(string.Format("High GPU Temp: {0:0.0}°C (>= 85°C)", t.GpuMaxTempC));
            if (ssdTemp > 0 && ssdTemp >= _settings.AlertSsdTempC) msgs.Add(string.Format("High SSD Temp: {0:0.0}°C (>= {1:0}°C)", ssdTemp, _settings.AlertSsdTempC));
            if ((_collector.Summary == null || _collector.Summary.HasBattery) && t.BatState == "CHARGING" && t.BatPct < 80 && t.BatWatts > 0 && t.BatWatts < _settings.AlertMinChargeW)
                msgs.Add(string.Format("Slow Charging: {0:0.1} W (< {1:0} W)", t.BatWatts, _settings.AlertMinChargeW));

            if (msgs.Count > 0)
            {
                string alertText = "⚠ ALERT: " + string.Join("   |   ", msgs);
                _txtAlertBanner.Text = alertText;
                _alertBannerBorder.Visibility = Visibility.Visible;
                if ((DateTime.Now - _lastAlertTime).TotalMinutes >= 2 && _trayIcon != null)
                {
                    _lastAlertTime = DateTime.Now;
                    _trayIcon.ShowBalloonTip(3000, "SysPulse Alert", string.Join("\n", msgs), System.Windows.Forms.ToolTipIcon.Warning);
                }
            }
            else
            {
                _alertBannerBorder.Visibility = Visibility.Collapsed;
            }
        }

        void RenderCpuGpu(TelemetrySnapshot t)
        {
            _cpuBadge.Text = string.Format("Total {0}% • {1} MHz", t.CpuLoadPct, t.CpuFreqMHz);
            _coresWrap.Children.Clear();
            for (int i = 0; i < t.Cores.Count; i++)
            {
                var c = t.Cores[i];
                var card = new Border { Width = 215, Background = BgInner, BorderBrush = BorderCard, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(12), Margin = new Thickness(0, 0, 10, 10) };
                var st = new StackPanel();
                var top = new Grid();
                top.Children.Add(new TextBlock { Text = "Core #" + i, FontSize = 12, FontWeight = FontWeights.SemiBold });
                top.Children.Add(new TextBlock { Text = string.Format("{0} MHz ({1}%)", c.FreqMHz, c.FreqPct), FontSize = 11.5, Foreground = TextMuted, HorizontalAlignment = HorizontalAlignment.Right });
                st.Children.Add(top);
                st.Children.Add(new TextBlock { Text = c.LoadPct + "%", FontSize = 20, FontWeight = FontWeights.Bold, FontFamily = new FontFamily("Cascadia Code, Consolas"), Margin = new Thickness(0, 6, 0, 6) });
                var tr = new Grid { Height = 6, Background = BgWindow };
                tr.Children.Add(new Border { Background = AccBlue, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(2, (189.0 * c.LoadPct) / 100.0) });
                st.Children.Add(tr);
                card.Child = st;
                _coresWrap.Children.Add(card);
            }
            _gpusStack.Children.Clear();
            var gpuList = t.Gpus.Count > 0 ? t.Gpus : new List<GpuLiveSnapshot> {
                new GpuLiveSnapshot { Name = _collector.Summary != null ? _collector.Summary.GpuName : "System GPU", SharedUsedMB = t.GpuSharedMB, LoadPct = t.GpuLoadPct, Engine3DPct = t.Gpu3DPct, EngineComputePct = t.GpuComputePct, EngineVideoPct = t.GpuVideoPct, EngineCopyPct = t.GpuCopyPct }
            };

            for (int gi = 0; gi < gpuList.Count; gi++)
            {
                var gpu = gpuList[gi];
                var gpuCard = MakeCard(16);
                gpuCard.Margin = new Thickness(0, 0, 0, 14);
                var gst = new StackPanel();
                var ghdr = new Grid { Margin = new Thickness(0, 0, 0, 12) };
                var gleft = new StackPanel();
                gleft.Children.Add(new TextBlock { Text = string.Format("GPU #{0}  •  {1}", gi, gpu.Name), FontSize = 15, FontWeight = FontWeights.SemiBold });
                string memLine = gpu.TotalVramMB > 256
                    ? string.Format("Dedicated VRAM: {0} / {1} MB  •  Shared: {2} MB", gpu.DedicatedUsedMB, gpu.TotalVramMB, gpu.SharedUsedMB)
                    : string.Format("Shared Memory: {0} MB (Unified/Integrated)", gpu.SharedUsedMB);
                gleft.Children.Add(new TextBlock { Text = memLine, FontSize = 12, Foreground = TextMuted });
                ghdr.Children.Add(gleft);

                TextBlock gBadgeTxt;
                var gb = MakeBadge(string.Format("{0}  •  {1}%", gpu.IsDedicated ? "DEDICATED" : "INTEGRATED", gpu.LoadPct), gpu.IsDedicated ? AccGreen : AccPurple, gpu.IsDedicated ? "#113823" : "#251842", out gBadgeTxt);
                gb.HorizontalAlignment = HorizontalAlignment.Right;
                gb.VerticalAlignment = VerticalAlignment.Center;
                ghdr.Children.Add(gb);
                gst.Children.Add(ghdr);

                if (gpu.HasNvml)
                {
                    var nvGrid = new UniformGrid { Columns = 4, Margin = new Thickness(0, 0, 0, 10) };
                    TextBlock tTemp, tClk, tPwr, tFan;
                    nvGrid.Children.Add(MakeIoBox("GPU Core Temp", out tTemp));
                    nvGrid.Children.Add(MakeIoBox("Core / VRAM Clock", out tClk));
                    nvGrid.Children.Add(MakeIoBox("GPU Power Draw", out tPwr));
                    nvGrid.Children.Add(MakeIoBox("Fan Speed", out tFan));
                    tTemp.Text = gpu.TempC.ToString("0.0") + " °C";
                    tTemp.Foreground = gpu.TempC > 80 ? AccRed : (gpu.TempC > 65 ? AccAmber : AccGreen);
                    tClk.Text = string.Format("{0} / {1} MHz", gpu.CoreMHz, gpu.MemMHz);
                    tPwr.Text = gpu.PowerLimitW > 0 ? string.Format("{0:0.0} / {1:0} W", gpu.PowerW, gpu.PowerLimitW) : (gpu.PowerW.ToString("0.0") + " W");
                    tFan.Text = gpu.FanPct >= 0 ? (gpu.FanPct + "%") : "N/A";
                    gst.Children.Add(nvGrid);
                }

                var engGrid = new UniformGrid { Columns = 4 };
                foreach (var eng in new[] { Tuple.Create("3D Engine", gpu.Engine3DPct), Tuple.Create("Compute", gpu.EngineComputePct), Tuple.Create("Video", gpu.EngineVideoPct), Tuple.Create("Copy", gpu.EngineCopyPct) })
                {
                    var card = new Border { Background = BgInner, BorderBrush = BorderCard, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(12), Margin = new Thickness(0, 0, 10, 0) };
                    var st = new StackPanel();
                    var g = new Grid { Margin = new Thickness(0, 0, 0, 8) };
                    g.Children.Add(new TextBlock { Text = eng.Item1, FontSize = 12, FontWeight = FontWeights.SemiBold });
                    g.Children.Add(new TextBlock { Text = eng.Item2 + "%", FontSize = 12, FontFamily = FontMono, HorizontalAlignment = HorizontalAlignment.Right });
                    st.Children.Add(g);
                    var tr = new Grid { Height = 6, Background = BgWindow };
                    tr.Children.Add(new Border { Background = gpu.IsDedicated ? AccGreen : AccPurple, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(2, eng.Item2 * 1.6) });
                    st.Children.Add(tr);
                    card.Child = st;
                    engGrid.Children.Add(card);
                }
                gst.Children.Add(engGrid);
                gpuCard.Child = gst;
                _gpusStack.Children.Add(gpuCard);
            }

            _npusStack.Children.Clear();
            if (t.Npus.Count > 0)
            {
                for (int ni = 0; ni < t.Npus.Count; ni++)
                {
                    var np = t.Npus[ni];
                    var npuCard = MakeCard(16);
                    npuCard.Margin = new Thickness(0, 0, 0, 14);
                    var nst = new StackPanel();
                    var nhdr = new Grid { Margin = new Thickness(0, 0, 0, 12) };
                    var nleft = new StackPanel();
                    nleft.Children.Add(new TextBlock { Text = string.Format("NPU #{0}  •  {1}", ni, np.Name), FontSize = 15, FontWeight = FontWeights.SemiBold });
                    string drvLine = string.Format("{0}  •  Driver: {1}{2}  •  Status: {3}",
                        string.IsNullOrEmpty(np.Manufacturer) ? "Windows ComputeAccelerator" : np.Manufacturer,
                        string.IsNullOrEmpty(np.DriverVersion) ? "N/A" : np.DriverVersion,
                        string.IsNullOrEmpty(np.DriverDate) ? "" : (" (" + np.DriverDate + ")"),
                        string.IsNullOrEmpty(np.Status) ? "OK" : np.Status);
                    nleft.Children.Add(new TextBlock { Text = drvLine, FontSize = 12, Foreground = TextMuted });
                    nhdr.Children.Add(nleft);

                    TextBlock nBadgeTxt;
                    var nb = MakeBadge(string.Format("NEURAL ENGINE  •  {0}%", np.LoadPct), AccCyan, "#0B3442", out nBadgeTxt);
                    nb.HorizontalAlignment = HorizontalAlignment.Right;
                    nb.VerticalAlignment = VerticalAlignment.Center;
                    nhdr.Children.Add(nb);
                    nst.Children.Add(nhdr);

                    var nGrid = new UniformGrid { Columns = 4, Margin = new Thickness(0, 0, 0, 10) };
                    TextBlock tNLoad, tNMem, tNTasks, tNCap;
                    nGrid.Children.Add(MakeIoBox("AI Compute Load", out tNLoad));
                    nGrid.Children.Add(MakeIoBox("NPU Shared Memory", out tNMem));
                    nGrid.Children.Add(MakeIoBox("Active NPU Tasks", out tNTasks));
                    nGrid.Children.Add(MakeIoBox("Shared Memory Budget", out tNCap));
                    tNLoad.Text = np.LoadPct + "%";
                    tNLoad.Foreground = AccCyan;
                    tNMem.Text = np.SharedUsedMB + " MB";
                    tNTasks.Text = np.ActiveTasks.ToString();
                    tNCap.Text = np.TotalSharedMB > 0 ? string.Format("{0:0.##} GB", np.TotalSharedMB / 1024.0) : "Dynamic (Unified)";
                    nst.Children.Add(nGrid);

                    var nBarBox = new Border { Background = BgInner, BorderBrush = BorderCard, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(12) };
                    var nBarStack = new StackPanel();
                    var nBarTop = new Grid { Margin = new Thickness(0, 0, 0, 6) };
                    nBarTop.Children.Add(new TextBlock { Text = "MCDM Compute Utilization (DXCore + WDDM Performance Counter)", FontSize = 12, Foreground = TextMuted });
                    nBarTop.Children.Add(new TextBlock { Text = np.LoadPct + "%", FontSize = 12, FontFamily = FontMono, HorizontalAlignment = HorizontalAlignment.Right });
                    nBarStack.Children.Add(nBarTop);
                    var nTrack = new Grid { Height = 7, Background = BgWindow };
                    nTrack.Children.Add(new Border { Background = AccCyan, CornerRadius = new CornerRadius(3.5), HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(3, np.LoadPct * 6.0) });
                    nBarStack.Children.Add(nTrack);
                    nBarBox.Child = nBarStack;
                    nst.Children.Add(nBarBox);

                    npuCard.Child = nst;
                    _npusStack.Children.Add(npuCard);
                }
            }
            else
            {
                var noNpuCard = MakeCard(14);
                var nst = new StackPanel { Orientation = Orientation.Horizontal };
                nst.Children.Add(new TextBlock { Text = "NPU (Neural Processing Unit):", FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 8, 0) });
                nst.Children.Add(new TextBlock { Text = "Not detected on this system (no Windows ComputeAccelerator / DXCore ML device present).", FontSize = 12.5, Foreground = TextMuted });
                noNpuCard.Child = nst;
                _npusStack.Children.Add(noNpuCard);
            }
        }

        void UpdateProcSortButtons()
        {
            if (_btnGroupProcs != null)
            {
                _btnGroupProcs.Content = _groupProcsByApp ? "✓ Grouped by App" : "Individual PIDs";
                _btnGroupProcs.Background = _groupProcsByApp ? BrushHex("#113823") : BrushHex("#1B253B");
                _btnGroupProcs.BorderBrush = _groupProcsByApp ? AccGreen : BorderCard;
                _btnGroupProcs.Foreground = _groupProcsByApp ? AccGreen : TextMuted;
            }
            foreach (var kv in _procSortBtns)
            {
                bool active = kv.Key == _procSortMode;
                kv.Value.Content = active ? ("Sort: " + kv.Key + " ▼") : ("Sort: " + kv.Key);
                kv.Value.Background = active ? BrushHex("#0E4A73") : BrushHex("#1B253B");
                kv.Value.BorderBrush = active ? AccBlue : BorderCard;
                kv.Value.BorderThickness = new Thickness(active ? 1.5 : 1);
                kv.Value.Foreground = active ? BrushHex("#E0F2FE") : TextMuted;
                kv.Value.FontWeight = active ? FontWeights.Bold : FontWeights.Normal;
            }
        }

        void RenderProcesses(TelemetrySnapshot t)
        {
            UpdateProcSortButtons();
            _procListHost.Children.Clear();

            var rows = new List<Tuple<string, string, double, double, int>>();
            if (_groupProcsByApp)
            {
                foreach (var g in t.Processes.GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase))
                {
                    int cnt = g.Count();
                    string pidCol = cnt > 1 ? (cnt + " procs") : g.First().Pid.ToString();
                    double cpu = Math.Min(100.0, Math.Round(g.Sum(x => x.CpuPct), 1));
                    double ram = Math.Round(g.Sum(x => x.RamMB), 1);
                    int gpu = Math.Min(100, g.Sum(x => x.GpuPct));
                    rows.Add(Tuple.Create(g.Key, pidCol, cpu, ram, gpu));
                }
            }
            else
            {
                foreach (var p in t.Processes)
                    rows.Add(Tuple.Create(p.Name, p.Pid.ToString(), p.CpuPct, p.RamMB, p.GpuPct));
            }

            IEnumerable<Tuple<string, string, double, double, int>> sorted = rows;
            if (_procSortMode == "RAM") sorted = sorted.OrderByDescending(r => r.Item4);
            else if (_procSortMode == "GPU") sorted = sorted.OrderByDescending(r => r.Item5).ThenByDescending(r => r.Item3);
            else sorted = sorted.OrderByDescending(r => r.Item3).ThenByDescending(r => r.Item4);

            var hdr = MakeProcGrid();
            hdr.Children.Add(MakeCell("PROCESS", 0, TextMuted, true));
            hdr.Children.Add(MakeCell(_groupProcsByApp ? "PID / PROCS" : "PID", 1, TextMuted, true));
            hdr.Children.Add(MakeCell(_procSortMode == "CPU" ? "CPU % ▼" : "CPU %", 2, _procSortMode == "CPU" ? AccBlue : TextMuted, true));
            hdr.Children.Add(MakeCell(_procSortMode == "RAM" ? "RAM ▼" : "RAM", 3, _procSortMode == "RAM" ? AccBlue : TextMuted, true));
            hdr.Children.Add(MakeCell(_procSortMode == "GPU" ? "GPU % ▼" : "GPU %", 4, _procSortMode == "GPU" ? AccBlue : TextMuted, true));
            _procListHost.Children.Add(new Border { BorderBrush = BorderCard, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(6, 4, 6, 6), Child = hdr });

            foreach (var r in sorted.Take(18))
            {
                var row = MakeProcGrid();
                row.Children.Add(MakeCell(r.Item1, 0, TextPrimary));
                row.Children.Add(MakeCell(r.Item2, 1, TextMuted));
                row.Children.Add(MakeCell(r.Item3.ToString("0.0") + "%", 2, r.Item3 > 15 ? AccAmber : AccBlue, true));
                row.Children.Add(MakeCell(r.Item4.ToString("0.0") + " MB", 3, AccCyan));
                row.Children.Add(MakeCell(r.Item5 + "%", 4, r.Item5 > 0 ? AccPurple : TextMuted));
                _procListHost.Children.Add(new Border { BorderBrush = BrushHex("#1B2438"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(6, 5, 6, 5), Child = row });
            }
        }

        static Grid MakeProcGrid()
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2.2, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) });
            return g;
        }

        void RenderPowerTab(TelemetrySnapshot t, bool isChg, bool isDis, string prefix, Brush batBrush)
        {
            if (_collector.Summary != null && !_collector.Summary.HasBattery)
            {
                _pwLabel.Text = "DESKTOP AC POWER";
                _pwWatts.Text = t.GpuTotalPowerW > 0 ? string.Format("GPU {0:0.0} W", t.GpuTotalPowerW) : "AC ONLINE";
                _pwWatts.Foreground = AccCyan;
                _pwSub.Text = string.Format("Desktop PC detected (no system battery) • Power Mode: {0}", t.PowerMode);
                _pwPct.Text = "AC";
                _pwEta.Text = t.PowerMode;
                _pwVolts.Text = "N/A";
                _pwAmps.Text = "N/A";
                _pwEnergy.Text = "No Battery";
                _pwHealth.Text = "Desktop AC";
                _pwPeakAvg.Text = t.GpuTotalPowerW > 0 ? string.Format("dGPU Power: {0:0.0} W", t.GpuTotalPowerW) : "AC Power Active";
                RedrawCharts();
                return;
            }
            _pwLabel.Text = isChg ? "NET CHARGING POWER" : (isDis ? "BATTERY DISCHARGE POWER" : "BATTERY POWER");
            _pwWatts.Text = prefix + t.BatWatts.ToString("0.00") + " W";
            _pwWatts.Foreground = batBrush;
            _pwSub.Text = isChg ? "Net power entering battery via USB-C/AC (total wall draw is higher)" : (isDis ? "Total power drawn from battery" : "AC connected — battery idle or charge limit reached");
            _pwPct.Text = t.BatPct + "%";
            _pwEta.Text = isChg ? "Full in ~" + FormatHours(t.BatEtaHours) : (isDis ? "Rem ~" + FormatHours(t.BatEtaHours) : "AC Power");
            _pwVolts.Text = t.BatVolts.ToString("0.00") + " V";
            _pwAmps.Text = t.BatAmps.ToString("0.00") + " A";
            _pwEnergy.Text = string.Format("{0:0.00} / {1:0.00} Wh", t.BatRemWh, t.BatFullWh);
            if (_collector.Summary != null)
                _pwHealth.Text = string.Format("{0:0.#}% • {1} cycles", _collector.Summary.BatteryHealthPct, _collector.Summary.BatteryCycles);
            SensorStat bsStat;
            if (_stats.TryGetValue("bat.watts", out bsStat))
                _pwPeakAvg.Text = string.Format("Peak: {0:0.00} W  •  Avg: {1:0.00} W", bsStat.Max, bsStat.Average);
            RedrawCharts();
        }

        void RenderStorageTab(TelemetrySnapshot t)
        {
            _storageHost.Children.Clear();
            foreach (var d in t.DrivesSmart)
            {
                var hero = MakeCard(18);
                hero.Margin = new Thickness(0, 0, 0, 12);
                var hg = new Grid();
                var left = new StackPanel();
                left.Children.Add(new TextBlock { Text = "PHYSICAL DRIVE  •  " + d.InterfaceType, FontSize = 11, FontWeight = FontWeights.Bold, Foreground = TextMuted });
                left.Children.Add(new TextBlock { Text = d.Model, FontSize = 20, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 4, 0, 4) });
                left.Children.Add(new TextBlock { Text = string.Format("{0:0.0} GB  •  Status: {1}", d.SizeGB, d.HealthStatus), FontSize = 12, Foreground = TextMuted });
                hg.Children.Add(left);

                var right = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                if (d.HasSmart)
                {
                    Brush hCol = d.HealthPct >= 80 ? AccGreen : (d.HealthPct >= 50 ? AccAmber : AccRed);
                    right.Children.Add(new TextBlock { Text = d.HealthPct + "% Health", FontSize = 28, FontWeight = FontWeights.Bold, FontFamily = new FontFamily("Cascadia Code, Consolas"), Foreground = hCol, HorizontalAlignment = HorizontalAlignment.Right });
                    right.Children.Add(new TextBlock { Text = string.Format("Temp: {0:0.0} °C  •  Wear Used: {1}%", d.TempC, d.PercentageUsed), FontSize = 12, Foreground = TextMuted, HorizontalAlignment = HorizontalAlignment.Right });
                }
                else
                {
                    right.Children.Add(new TextBlock { Text = d.HealthStatus, FontSize = 24, FontWeight = FontWeights.Bold, Foreground = AccGreen, HorizontalAlignment = HorizontalAlignment.Right });
                }
                hg.Children.Add(right);
                hero.Child = hg;
                _storageHost.Children.Add(hero);

                if (d.HasSmart)
                {
                    var grid = new UniformGrid { Columns = 4, Margin = new Thickness(0, 0, -10, 12) };
                    TextBlock tbW, tbR, tbH, tbC;
                    grid.Children.Add(MakePowerBox("TOTAL DATA WRITTEN", out tbW));
                    grid.Children.Add(MakePowerBox("TOTAL DATA READ", out tbR));
                    grid.Children.Add(MakePowerBox("POWER-ON TIME", out tbH));
                    grid.Children.Add(MakePowerBox("SPARE & CYCLES", out tbC));
                    tbW.Text = string.Format("{0:0.0} GB ({1:0.00} TB)", d.DataWrittenGB, d.DataWrittenGB / 1000.0);
                    tbW.Foreground = AccBlue;
                    tbR.Text = string.Format("{0:0.0} GB ({1:0.00} TB)", d.DataReadGB, d.DataReadGB / 1000.0);
                    tbR.Foreground = AccCyan;
                    tbH.Text = string.Format("{0:N0} hrs (~{1:0} d)", d.PowerOnHours, d.PowerOnHours / 24.0);
                    tbC.Text = string.Format("{0}% spare • {1} cycles", d.AvailableSparePct, d.PowerCycles);
                    _storageHost.Children.Add(grid);

                    var diagCard = MakeCard(14);
                    diagCard.Margin = new Thickness(0, 0, 0, 12);
                    var dg = new UniformGrid { Columns = 4 };
                    TextBlock t1, t2, t3, t4;
                    dg.Children.Add(MakeIoBox("Live Read Speed", out t1));
                    dg.Children.Add(MakeIoBox("Live Write Speed", out t2));
                    dg.Children.Add(MakeIoBox("Unsafe Shutdowns", out t3));
                    dg.Children.Add(MakeIoBox("Media Integrity Errors", out t4));
                    t1.Text = t.DiskReadMBs.ToString("0.00") + " MB/s";
                    t2.Text = t.DiskWriteMBs.ToString("0.00") + " MB/s";
                    t3.Text = d.UnsafeShutdowns.ToString();
                    t4.Text = d.MediaErrors.ToString();
                    t4.Foreground = d.MediaErrors == 0 ? AccGreen : AccRed;
                    diagCard.Child = dg;
                    _storageHost.Children.Add(diagCard);
                }
            }

            if (_collector.Summary != null && _collector.Summary.Volumes.Count > 0)
            {
                var volCard = MakeCard(16);
                var vst = new StackPanel();
                vst.Children.Add(new TextBlock { Text = "Mounted Volumes", FontSize = 14.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10) });
                var vwrap = new WrapPanel();
                foreach (var v in _collector.Summary.Volumes)
                {
                    var card = new Border { Width = 280, Background = BgInner, BorderBrush = BorderCard, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(12), Margin = new Thickness(0, 0, 10, 10) };
                    var st = new StackPanel();
                    var top = new Grid();
                    top.Children.Add(new TextBlock { Text = v.Drive + (string.IsNullOrEmpty(v.Label) ? "" : " (" + v.Label + ")"), FontSize = 13, FontWeight = FontWeights.SemiBold });
                    top.Children.Add(new TextBlock { Text = v.FileSystem, FontSize = 11.5, Foreground = TextMuted, HorizontalAlignment = HorizontalAlignment.Right });
                    st.Children.Add(top);
                    st.Children.Add(new TextBlock { Text = string.Format("{0:0.#} / {1:0.#} GB ({2:0.#}%)", v.UsedGB, v.SizeGB, v.UsedPct), FontSize = 14, FontWeight = FontWeights.Bold, FontFamily = new FontFamily("Cascadia Code, Consolas"), Margin = new Thickness(0, 6, 0, 6) });
                    var tr = new Grid { Height = 6, Background = BgWindow };
                    tr.Children.Add(new Border { Background = v.UsedPct > 85 ? AccAmber : AccBlue, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(2, (254.0 * v.UsedPct) / 100.0) });
                    st.Children.Add(tr);
                    st.Children.Add(new TextBlock { Text = string.Format("Free: {0:0.#} GB", v.FreeGB), FontSize = 11.5, Foreground = TextMuted, Margin = new Thickness(0, 6, 0, 0) });
                    card.Child = st;
                    vwrap.Children.Add(card);
                }
                vst.Children.Add(vwrap);
                volCard.Child = vst;
                _storageHost.Children.Add(volCard);
            }
        }

        void RenderNetworkTab(TelemetrySnapshot t)
        {
            _wfSsid.Text = t.Wifi.Connected ? t.Wifi.Ssid : "Disconnected / Ethernet";
            _wfBand.Text = t.Wifi.Connected
                ? (t.Wifi.Channel > 0 ? string.Format("{0} (Ch {1}) • {2}", t.Wifi.Band, t.Wifi.Channel, t.Wifi.Radio) : string.Format("{0} • {1}", t.Wifi.Band, t.Wifi.Radio))
                : "--";
            _wfLink.Text = t.Wifi.Connected ? string.Format("{0:0.0} / {1:0.0} Mbps", t.Wifi.RxMbps, t.Wifi.TxMbps) : "--";
            if (!t.Wifi.Connected)
            {
                _wfSignal.Text = "--";
                _wfSignal.Foreground = TextMuted;
            }
            else if (t.Wifi.SignalPct < 0)
            {
                _wfSignal.Text = "Hidden (Loc Off)";
                _wfSignal.Foreground = AccAmber;
            }
            else
            {
                _wfSignal.Text = t.Wifi.SignalPct + "%";
                _wfSignal.Foreground = t.Wifi.SignalPct >= 70 ? AccGreen : AccAmber;
            }
            _wfIp.Text = string.Format("{0} (GW: {1})", t.LocalIp, t.GatewayIp);
            _wfPing.Text = t.PingMs.HasValue ? t.PingMs.Value + " ms" : "--";
            _wfDown.Text = t.NetDownMbps.ToString("0.00") + " Mbps";
            _wfUp.Text = t.NetUpMbps.ToString("0.00") + " Mbps";
            RedrawCharts();
        }

        void RenderHistoryList()
        {
            _historyListHost.Children.Clear();
            foreach (var h in _healthHistory.AsEnumerable().Reverse().Take(20))
            {
                var row = new Grid { Margin = new Thickness(0, 0, 0, 4) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.Children.Add(MakeCell(h.Timestamp, 0, TextMuted));
                row.Children.Add(MakeCell(string.Format("Bat: {0:0.0}% ({1:0.##} Wh, {2} cyc)", h.BatteryHealthPct, h.BatteryFullWh, h.BatteryCycles), 1, AccGreen));
                row.Children.Add(MakeCell(string.Format("SSD: {0}% • W:{1:0.0}GB R:{2:0.0}GB ({3}h)", h.SsdHealthPct, h.SsdWrittenGB, h.SsdReadGB, h.SsdPowerOnHours), 2, AccBlue));
                _historyListHost.Children.Add(new Border { BorderBrush = BrushHex("#1B2438"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(4, 4, 4, 4), Child = row });
            }
        }

        static string FormatHours(double? hours)
        {
            if (!hours.HasValue || hours.Value <= 0 || double.IsNaN(hours.Value) || double.IsInfinity(hours.Value) || hours.Value > 48) return "--";
            int totalMin = (int)Math.Round(hours.Value * 60.0);
            int h = totalMin / 60, m = totalMin % 60;
            return h > 0 ? string.Format("{0}h {1}m", h, m) : (m + "m");
        }

        void RedrawCharts()
        {
            if (_activeTab == "Overview")
            {
                DrawChart(_chartCompute, new[] { Tuple.Create(_histCpu, AccBlue), Tuple.Create(_histGpu, AccPurple), Tuple.Create(_histTemp, AccAmber) }, 100);
                DrawChart(_chartPowerMem, new[] { Tuple.Create(_histWatts, AccGreen), Tuple.Create(_histRam, AccCyan) }, 100);
            }
            else if (_activeTab == "Battery & Power")
            {
                DrawChart(_chartBattery, new[] { Tuple.Create(_histWatts, AccGreen) }, null);
                DrawChargeCurveChart(_chartChargeCurve);
            }
            else if (_activeTab == "Network & Wi-Fi")
            {
                DrawChart(_chartNetwork, new[] { Tuple.Create(_histNetDown, AccCyan), Tuple.Create(_histNetUp, AccPurple) }, null);
            }
        }

        void DrawChargeCurveChart(Canvas canvas)
        {
            canvas.Children.Clear();
            double w = canvas.ActualWidth, h = canvas.ActualHeight;
            if (w < 20 || h < 20) return;
            if (_chargeCurve.Count < 2)
            {
                var msg = new TextBlock { Text = "Plug in charger to plot % vs Watts curve...", FontSize = 11.5, Foreground = TextMuted };
                Canvas.SetLeft(msg, 12); Canvas.SetTop(msg, h / 2 - 8);
                canvas.Children.Add(msg);
                return;
            }
            double maxY = Math.Max(20.0, Math.Ceiling(_chargeCurve.Values.Max() / 10.0) * 10.0);
            var pl = new Polyline { Stroke = AccGreen, StrokeThickness = 2.4 };
            var pts = new PointCollection();
            foreach (var kv in _chargeCurve)
            {
                double x = 8 + (kv.Key / 100.0) * (w - 16);
                double y = h - 12 - Math.Min(1.0, kv.Value / maxY) * (h - 24);
                pts.Add(new Point(x, y));
            }
            pl.Points = pts;
            canvas.Children.Add(pl);
        }

        static void DrawChart(Canvas canvas, Tuple<List<double>, Brush>[] series, double? fixedMax)
        {
            canvas.Children.Clear();
            double w = canvas.ActualWidth, h = canvas.ActualHeight;
            if (w < 20 || h < 20) return;

            double maxY = fixedMax.HasValue ? fixedMax.Value : 10.0;
            if (!fixedMax.HasValue)
            {
                foreach (var s in series) if (s.Item1.Count > 0) maxY = Math.Max(maxY, s.Item1.Max());
                maxY = Math.Ceiling(maxY / 10.0) * 10.0;
            }

            foreach (double frac in new[] { 0.25, 0.5, 0.75, 1.0 })
            {
                double y = h - 10 - frac * (h - 20);
                canvas.Children.Add(new Line { X1 = 0, X2 = w, Y1 = y, Y2 = y, Stroke = BrushHex("#1E293B"), StrokeThickness = 1 });
                var lbl = new TextBlock { Text = Math.Round(maxY * frac).ToString("0"), FontSize = 10, Foreground = BrushHex("#64748B"), FontFamily = FontMono };
                Canvas.SetLeft(lbl, 6); Canvas.SetTop(lbl, y - 13);
                canvas.Children.Add(lbl);
            }

            foreach (var s in series)
            {
                if (s.Item1.Count < 2) continue;
                var pl = new Polyline { Stroke = s.Item2, StrokeThickness = 2.1, StrokeLineJoin = PenLineJoin.Round };
                var pts = new PointCollection();
                for (int i = 0; i < s.Item1.Count; i++)
                {
                    double x = 6 + (i / (double)(MaxHist - 1)) * (w - 12);
                    double norm = Math.Max(0, Math.Min(1, s.Item1[i] / maxY));
                    double y = h - 10 - norm * (h - 20);
                    pts.Add(new Point(x, y));
                }
                pl.Points = pts;
                canvas.Children.Add(pl);
            }
        }

        static Grid MakeSensorRowGrid(bool isHeader = false)
        {
            var g = new Grid { Margin = new Thickness(0, isHeader ? 0 : 4, 0, isHeader ? 0 : 4) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2.2, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) });
            return g;
        }

        static TextBlock MakeCell(string text, int col, Brush fg, bool bold = false)
        {
            var tb = new TextBlock
            {
                Text = text, Foreground = fg, FontSize = bold ? 11 : 12.5,
                FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
                FontFamily = col <= 1 ? FontUi : FontMono,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(tb, col);
            return tb;
        }

        readonly Dictionary<string, SensorDetailWindow> _openDetails = new Dictionary<string, SensorDetailWindow>();

        void OpenSensorDetail(string key, string name)
        {
            SensorDetailWindow existing;
            if (_openDetails.TryGetValue(key, out existing) && existing.IsLoaded)
            {
                existing.Activate();
                return;
            }
            var win = new SensorDetailWindow(key, name, () => _stats);
            win.Owner = this;
            win.Closed += (s, e) => _openDetails.Remove(key);
            _openDetails[key] = win;
            win.Show();
        }

        void RenderSensorList()
        {
            _sensorsListHost.Children.Clear();
            string filter = (_txtSensorSearch.Text ?? "").Trim().ToLowerInvariant();
            var groups = _stats.Values
                .Where(s => string.IsNullOrEmpty(filter) || s.Name.ToLowerInvariant().Contains(filter) || s.Group.ToLowerInvariant().Contains(filter))
                .GroupBy(s => s.Group);

            foreach (var grp in groups)
            {
                var grpBar = new Border { Background = BrushHex("#1B253B"), CornerRadius = new CornerRadius(4), Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 8, 0, 4) };
                grpBar.Child = new TextBlock { Text = grp.Key.ToUpperInvariant(), FontSize = 11, FontWeight = FontWeights.Bold, Foreground = AccBlue };
                _sensorsListHost.Children.Add(grpBar);

                foreach (var s in grp)
                {
                    var row = MakeSensorRowGrid();
                    bool pinned = _settings.PinnedSensors.Contains(s.Key);
                    var pinBtn = new Button
                    {
                        Content = pinned ? "★" : "☆", Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                        Foreground = pinned ? AccAmber : TextMuted, FontSize = 13, Cursor = Cursors.Hand, Padding = new Thickness(0)
                    };
                    string capKey = s.Key, capName = s.Name;
                    pinBtn.Click += (bs, be) =>
                    {
                        if (_settings.PinnedSensors.Contains(capKey)) _settings.PinnedSensors.Remove(capKey);
                        else _settings.PinnedSensors.Add(capKey);
                        SaveSettings();
                        RenderSensorList();
                    };
                    Grid.SetColumn(pinBtn, 0);
                    row.Children.Add(pinBtn);

                    var nameCell = MakeCell(s.Name, 1, TextPrimary);
                    nameCell.Cursor = Cursors.Hand;
                    nameCell.ToolTip = "Click to open live graph";
                    nameCell.MouseLeftButtonUp += (ns, ne) => OpenSensorDetail(capKey, capName);
                    row.Children.Add(nameCell);

                    row.Children.Add(MakeCell(FmtSensor(s.Current, s.Unit), 2, BrushHex(s.ColorHex), true));
                    row.Children.Add(MakeCell(FmtSensor(s.Min, s.Unit), 3, TextMuted));
                    row.Children.Add(MakeCell(FmtSensor(s.Max, s.Unit), 4, TextMuted));
                    row.Children.Add(MakeCell(FmtSensor(s.Average, s.Unit), 5, TextMuted));

                    var spark = new Canvas { Width = 86, Height = 20, VerticalAlignment = VerticalAlignment.Center };
                    if (s.Samples.Count >= 2)
                    {
                        double min = s.Samples.Min(), max = s.Samples.Max();
                        if (Math.Abs(max - min) < 0.0001) max = min + 1;
                        var pl = new Polyline { Stroke = BrushHex(s.ColorHex), StrokeThickness = 1.6 };
                        var pts = new PointCollection();
                        for (int i = 0; i < s.Samples.Count; i++)
                        {
                            double x = (i / (double)(s.Samples.Count - 1)) * 84.0;
                            double y = 18.0 - ((s.Samples[i] - min) / (max - min)) * 16.0;
                            pts.Add(new Point(x, y));
                        }
                        pl.Points = pts;
                        spark.Children.Add(pl);
                    }
                    Grid.SetColumn(spark, 6);
                    row.Children.Add(spark);
                    _sensorsListHost.Children.Add(new Border { BorderBrush = BrushHex("#1B2438"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(4, 3, 4, 3), Child = row });
                }
            }
        }

        public static string FmtSensor(double v, string unit)
        {
            return (Math.Abs(v - Math.Round(v)) < 0.001 ? v.ToString("0") : v.ToString("0.00")) + " " + unit;
        }

        void ShowToast(string msg)
        {
            _txtToast.Text = msg;
            _txtToast.Visibility = Visibility.Visible;
        }

        static string SanitizeCsvCell(string val)
        {
            if (string.IsNullOrEmpty(val)) return "\"\"";
            string clean = val.Replace("\r", " ").Replace("\n", " ").Replace("\"", "\"\"");
            char c = clean[0];
            if (c == '=' || c == '+' || c == '-' || c == '@' || c == '\t')
                clean = "'" + clean;
            return "\"" + clean + "\"";
        }

        static string H(object val)
        {
            return WebUtility.HtmlEncode(val == null ? "" : val.ToString());
        }

        void ExportCsvToDDrive()
        {
            try
            {
                Directory.CreateDirectory(_exportsDir);
                string fullPath = System.IO.Path.Combine(_exportsDir, "syspulse-sensors-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".csv");
                var sb = new StringBuilder();
                sb.AppendLine("Group,Sensor,Unit,Current,Minimum,Maximum,Average");
                foreach (var s in _stats.Values)
                    sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3:0.###},{4:0.###},{5:0.###},{6:0.###}",
                        SanitizeCsvCell(s.Group), SanitizeCsvCell(s.Name), SanitizeCsvCell(s.Unit), s.Current, s.Min, s.Max, s.Average));
                File.WriteAllText(fullPath, sb.ToString(), Encoding.UTF8);
                ShowToast("Saved CSV: " + fullPath);
            }
            catch (Exception ex) { ShowToast("Export failed: " + ex.Message); }
        }

        void ExportHealthReport()
        {
            try
            {
                Directory.CreateDirectory(_exportsDir);
                string fullPath = System.IO.Path.Combine(_exportsDir, "syspulse-health-report-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".html");
                var s = _collector.Summary;
                var t = _latest;
                var d = (t != null && t.DrivesSmart.Count > 0) ? t.DrivesSmart[0] : null;
                string npuReport = (s != null && s.Npus.Count > 0)
                    ? string.Format("{0} (Driver {1})", s.Npus[0].Name, string.IsNullOrEmpty(s.Npus[0].DriverVersion) ? "N/A" : s.Npus[0].DriverVersion)
                    : "None detected";
                string html = string.Format(@"<!DOCTYPE html><html><head><meta charset='utf-8'>
<meta http-equiv='Content-Security-Policy' content=""default-src 'none'; style-src 'unsafe-inline';"">
<title>SysPulse Health Report</title>
<style>body{{font-family:Segoe UI,sans-serif;background:#0b0f19;color:#f8fafc;padding:32px;max-width:860px;margin:auto}}
.card{{background:#131b2e;border:1px solid #24314d;border-radius:12px;padding:18px;margin-bottom:16px}}
h1{{margin:0 0 6px}} h2{{margin:0 0 10px;font-size:16px;color:#38bdf8}}
.row{{display:flex;justify-content:space-between;padding:6px 0;border-bottom:1px solid #1e293b}}</style></head><body>
<h1>SysPulse System Health Report</h1><p style='color:#94a3b8'>Generated {0} • Build {1}</p>
<div class='card'><h2>System</h2>
<div class='row'><span>Device</span><span>{2} {3} ({4})</span></div>
<div class='row'><span>CPU</span><span>{5} ({6} Cores)</span></div>
<div class='row'><span>Memory</span><span>{7} GB @ {8} MT/s</span></div>
<div class='row'><span>GPU</span><span>{9}</span></div>
<div class='row'><span>NPU</span><span>{22}</span></div></div>
<div class='card'><h2>Battery Health</h2>
<div class='row'><span>Model</span><span>{10}</span></div>
<div class='row'><span>Health / Cycles</span><span>{11}% • {12} cycles</span></div>
<div class='row'><span>Design / Full Capacity</span><span>{13} Wh / {14} Wh</span></div></div>
<div class='card'><h2>SSD & Storage</h2>
<div class='row'><span>Drive</span><span>{15}</span></div>
<div class='row'><span>Health / Temp</span><span>{16}% • {17} °C</span></div>
<div class='row'><span>Data Written / Read</span><span>{18} GB / {19} GB</span></div>
<div class='row'><span>Power-On Hours / Cycles</span><span>{20} hrs • {21} cycles</span></div></div></body></html>",
                    H(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")), H(RuntimeInformation.ProcessArchitecture),
                    H(s != null ? s.Manufacturer : ""), H(s != null ? s.Family : ""), H(s != null ? s.Model : ""),
                    H(s != null ? s.CpuName : ""), s != null ? s.CpuCores : 0,
                    s != null ? s.TotalRamGB : 0, s != null ? s.RamSpeedMTs : 0, H(s != null ? s.GpuName : ""),
                    H(s != null ? s.BatteryName : ""), s != null ? s.BatteryHealthPct : 0, s != null ? s.BatteryCycles : 0,
                    s != null ? s.BatteryDesignWh : 0, s != null ? s.BatteryFullWh : 0,
                    H(d != null ? d.Model : "N/A"), d != null ? d.HealthPct : 0, d != null ? d.TempC : 0,
                    d != null ? d.DataWrittenGB : 0, d != null ? d.DataReadGB : 0,
                    d != null ? d.PowerOnHours : 0, d != null ? d.PowerCycles : 0,
                    H(npuReport));
                File.WriteAllText(fullPath, html, Encoding.UTF8);
                ShowToast("Saved Health Report: " + fullPath);
            }
            catch (Exception ex) { ShowToast("Report failed: " + ex.Message); }
        }
    }
    #endregion

    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            if (args != null && args.Contains("--headless-test"))
            {
                var c = new TelemetryCollector();
                var sum = c.LoadSummary();
                var snap = c.Poll(true, true);
                string ssdInfo = snap.DrivesSmart.Count > 0 && snap.DrivesSmart[0].HasSmart
                    ? string.Format("{0}%:{1:0.0}C:W={2:0.0}GB:R={3:0.0}GB", snap.DrivesSmart[0].HealthPct, snap.DrivesSmart[0].TempC, snap.DrivesSmart[0].DataWrittenGB, snap.DrivesSmart[0].DataReadGB)
                    : "none";
                string gpuInfo = snap.Gpus.Count > 0
                    ? string.Format("{0}({1}/{2}MB)", snap.Gpus.Count, snap.Gpus[0].DedicatedUsedMB, snap.Gpus[0].TotalVramMB)
                    : "0";
                string npuInfo = snap.Npus.Count > 0
                    ? string.Format("{0}({1}%:{2}MB)", snap.Npus.Count, snap.Npus[0].LoadPct, snap.Npus[0].SharedUsedMB)
                    : "none";
                Console.WriteLine(string.Format("HEADLESS_OK|Model={0}|PowerMode={1}|GPUs={2}|NPU={12}|Wifi={3}({4})|Ping={5}ms|Procs={6}|MaxTempC={7}|Bat={8}:{9}W:{10}%|SSD={11}",
                    sum.Family, snap.PowerMode, gpuInfo, snap.Wifi.Ssid, snap.Wifi.Band, snap.PingMs.HasValue ? snap.PingMs.Value.ToString() : "none",
                    snap.Processes.Count, snap.TempMaxC, snap.BatState, snap.BatWatts, snap.BatPct, ssdInfo, npuInfo));
                c.Dispose();
                return 0;
            }

            var app = new Application();
            RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
            app.Run(new SysPulseWindow());
            return 0;
        }
    }
}
