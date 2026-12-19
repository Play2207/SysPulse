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
using System.Security.Principal;
using System.Text;
using System.Threading;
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
using Microsoft.Win32;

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

        [DllImport("powrprof.dll")]
        static extern uint PowerGetActualOverlayScheme(out Guid ActualOverlayPolicyGuid);

        [DllImport("powrprof.dll")]
        static extern uint PowerSetActiveOverlayScheme(ref Guid OverlaySchemeGuid);

        [StructLayout(LayoutKind.Sequential)]
        public struct SYSTEM_POWER_STATUS_NATIVE
        {
            public byte ACLineStatus;
            public byte BatteryFlag;
            public byte BatteryLifePercent;
            public byte SystemStatusFlag;
            public int BatteryLifeTime;
            public int BatteryFullLifeTime;
        }

        [DllImport("kernel32.dll")]
        static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS_NATIVE lpSystemPowerStatus);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern int FindPackagesByPackageFamily(string packageFamilyName, uint packageFilters, ref uint count, IntPtr packageFullNames, ref uint bufferLength, IntPtr buffer, IntPtr packageProperties);

        public static bool IsAppxPackageInstalled(string packageFamilyName)
        {
            try
            {
                uint c = 0, b = 0;
                int rc = FindPackagesByPackageFamily(packageFamilyName, 0x00000010u /* PACKAGE_FILTER_HEAD */, ref c, IntPtr.Zero, ref b, IntPtr.Zero, IntPtr.Zero);
                return (rc == 0 || rc == 122) && c > 0;
            }
            catch { return false; }
        }

        public static string ResolveShortcutTarget(string lnkPath)
        {
            try
            {
                Type t = Type.GetTypeFromProgID("WScript.Shell");
                if (t == null) return "";
                object sh = Activator.CreateInstance(t);
                if (sh == null) return "";
                try
                {
                    object sc = t.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, sh, new object[] { lnkPath });
                    if (sc == null) return "";
                    try
                    {
                        object tp = sc.GetType().InvokeMember("TargetPath", System.Reflection.BindingFlags.GetProperty, null, sc, null);
                        return Convert.ToString(tp) ?? "";
                    }
                    finally { if (Marshal.IsComObject(sc)) Marshal.ReleaseComObject(sc); }
                }
                finally { if (Marshal.IsComObject(sh)) Marshal.ReleaseComObject(sh); }
            }
            catch { return ""; }
        }

        static string OverlayGuidToName(Guid g)
        {
            string s = g.ToString("D").ToLowerInvariant();
            if (s == "961cc777-2547-4f9d-8174-7d86181b8a7a") return "Best Power Efficiency";
            if (s == "ded574b5-45a0-4f42-8737-46345c09c238") return "Best Performance";
            return "Balanced";
        }

        public static string GetPowerModeName()
        {
            try
            {
                Guid gAct = Guid.Empty, gEff = Guid.Empty;
                uint rcAct = PowerGetActualOverlayScheme(out gAct);
                uint rcEff = PowerGetEffectiveOverlayScheme(out gEff);

                // Prefer user-selected Windows Power Mode (ActualOverlayScheme), then AC/DC registry overlay
                if (rcAct == 0 && gAct != Guid.Empty)
                    return OverlayGuidToName(gAct);

                SYSTEM_POWER_STATUS_NATIVE sps;
                bool ac = GetSystemPowerStatus(out sps) && sps.ACLineStatus == 1;
                string valName = ac ? "ActiveOverlayAcPowerScheme" : "ActiveOverlayDcPowerScheme";
                using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Power\User\PowerSchemes", false))
                {
                    if (k != null)
                    {
                        Guid rg;
                        if (Guid.TryParse(Convert.ToString(k.GetValue(valName)) ?? "", out rg) && rg != Guid.Empty)
                            return OverlayGuidToName(rg);
                    }
                }
                if (rcEff == 0 && gEff != Guid.Empty)
                    return OverlayGuidToName(gEff);
                if (sps.SystemStatusFlag == 1) return "Best Power Efficiency";
            }
            catch { }
            return "Balanced";
        }

        public static bool SetPowerModeName(string mode)
        {
            try
            {
                Guid g = Guid.Empty;
                if (mode == "Best Power Efficiency") g = new Guid("961cc777-2547-4f9d-8174-7d86181b8a7a");
                else if (mode == "Best Performance") g = new Guid("ded574b5-45a0-4f42-8737-46345c09c238");
                return PowerSetActiveOverlayScheme(ref g) == 0;
            }
            catch { return false; }
        }

#if SYSPULSE_ARM64
        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
        static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
        static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        public static void ApplyOsdWindowStyles(IntPtr hwnd, bool clickThrough)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                const int GWL_EXSTYLE = -20;
                const long WS_EX_TRANSPARENT = 0x00000020L;
                const long WS_EX_TOOLWINDOW = 0x00000080L;
                const long WS_EX_NOACTIVATE = 0x08000000L;
                long ex = GetWindowLongPtr64(hwnd, GWL_EXSTYLE).ToInt64();
                ex |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
                if (clickThrough) ex |= WS_EX_TRANSPARENT;
                else ex &= ~WS_EX_TRANSPARENT;
                SetWindowLongPtr64(hwnd, GWL_EXSTYLE, new IntPtr(ex));
            }
            catch { }
        }
#endif

        public static bool IsRunningAsAdmin()
        {
            try
            {
                using (var id = WindowsIdentity.GetCurrent())
                    return id != null && new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch { return false; }
        }

#if SYSPULSE_ARM64
        [StructLayout(LayoutKind.Sequential)]
        struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        struct MONITORINFO { public uint cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }

        delegate bool EnumChildProc(IntPtr hwnd, IntPtr lParam);

        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr hWndParent, EnumChildProc lpEnumFunc, IntPtr lParam);

        static readonly int _selfPid = Process.GetCurrentProcess().Id;

        static int ResolveRealWindowPid(IntPtr hwnd, int ownerPid)
        {
            int chosenPid = ownerPid;
            try
            {
                using (var p = Process.GetProcessById(ownerPid))
                {
                    if (!string.Equals(p.ProcessName, "ApplicationFrameHost", StringComparison.OrdinalIgnoreCase))
                        return ownerPid;
                }
                int foundChildPid = 0;
                EnumChildWindows(hwnd, (child, lp) =>
                {
                    uint cp = 0;
                    GetWindowThreadProcessId(child, out cp);
                    if (cp > 4 && (int)cp != ownerPid && (int)cp != _selfPid)
                    {
                        foundChildPid = (int)cp;
                        return false;
                    }
                    return true;
                }, IntPtr.Zero);
                if (foundChildPid > 4) chosenPid = foundChildPid;
            }
            catch { }
            return chosenPid;
        }

        public static List<string> GetActiveAppNames()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var p in Process.GetProcesses())
                {
                    using (p)
                    {
                        try
                        {
                            if (p.Id <= 4 || p.Id == _selfPid) continue;
                            if (p.MainWindowHandle != IntPtr.Zero && !string.IsNullOrEmpty(p.ProcessName))
                            {
                                string nm = p.ProcessName;
                                if (string.Equals(nm, "ApplicationFrameHost", StringComparison.OrdinalIgnoreCase))
                                {
                                    int rpid = ResolveRealWindowPid(p.MainWindowHandle, p.Id);
                                    if (rpid != p.Id)
                                    {
                                        using (var rp = Process.GetProcessById(rpid))
                                            if (!string.IsNullOrEmpty(rp.ProcessName)) nm = rp.ProcessName;
                                    }
                                }
                                set.Add(nm);
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return set.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public static bool ResolveFpsTarget(string targetMode, out HashSet<int> pids, out string resolvedLabel)
        {
            pids = new HashSet<int>();
            resolvedLabel = "";
            try
            {
                bool autoFs = string.IsNullOrEmpty(targetMode) || targetMode == "Auto (Fullscreen)";
                bool autoFg = targetMode == "Auto (Foreground App)";
                if (autoFs || autoFg)
                {
                    IntPtr fg = GetForegroundWindow();
                    if (fg == IntPtr.Zero || IsIconic(fg)) return false;
                    uint uPid = 0;
                    GetWindowThreadProcessId(fg, out uPid);
                    int pid = (int)uPid;
                    if (pid <= 4 || pid == _selfPid) return false;

                    var cls = new StringBuilder(64);
                    GetClassName(fg, cls, cls.Capacity);
                    string clsStr = cls.ToString();
                    if (clsStr == "Progman" || clsStr == "WorkerW" || clsStr == "Shell_TrayWnd" || clsStr == "Shell_SecondaryTrayWnd")
                        return false;

                    if (autoFs)
                    {
                        RECT wr;
                        if (!GetWindowRect(fg, out wr)) return false;
                        IntPtr hm = MonitorFromWindow(fg, 2 /* MONITOR_DEFAULTTONEAREST */);
                        if (hm == IntPtr.Zero) return false;
                        var mi = new MONITORINFO { cbSize = (uint)Marshal.SizeOf(typeof(MONITORINFO)) };
                        if (!GetMonitorInfo(hm, ref mi)) return false;

                        bool isFs = wr.Left <= mi.rcMonitor.Left + 4 && wr.Top <= mi.rcMonitor.Top + 4
                            && wr.Right >= mi.rcMonitor.Right - 4 && wr.Bottom >= mi.rcMonitor.Bottom - 4;
                        if (!isFs) return false;
                    }

                    int realPid = ResolveRealWindowPid(fg, pid);
                    using (var p = Process.GetProcessById(realPid))
                        resolvedLabel = p.ProcessName;

                    // Include all sibling/GPU child PIDs for multi-process apps (browsers, Electron, CEF games)
                    if (!string.IsNullOrEmpty(resolvedLabel))
                    {
                        foreach (var gp in Process.GetProcessesByName(resolvedLabel))
                        {
                            using (gp) { pids.Add(gp.Id); }
                        }
                    }
                    pids.Add(realPid);
                    return pids.Count > 0;
                }
                else
                {
                    resolvedLabel = targetMode;
                    foreach (var p in Process.GetProcessesByName(targetMode))
                    {
                        using (p) { pids.Add(p.Id); }
                    }
                    return pids.Count > 0;
                }
            }
            catch { return false; }
        }

        public sealed class FpsEtwMonitor : IDisposable
        {
            [StructLayout(LayoutKind.Sequential)]
            struct EVENT_DESCRIPTOR
            {
                public ushort Id;
                public byte Version, Channel, Level, Opcode;
                public ushort Task;
                public ulong Keyword;
            }

            [StructLayout(LayoutKind.Sequential)]
            struct EVENT_HEADER
            {
                public ushort Size, HeaderType, Flags, EventProperty;
                public uint ThreadId, ProcessId;
                public long TimeStamp;
                public Guid ProviderId;
                public EVENT_DESCRIPTOR EventDescriptor;
                public ulong ProcessorTime;
                public Guid ActivityId;
            }

            [StructLayout(LayoutKind.Sequential, Pack = 8)]
            struct EVENT_RECORD
            {
                public EVENT_HEADER EventHeader;
                public uint BufferContext;
                public ushort ExtendedDataCount, UserDataLength;
                public IntPtr ExtendedData, UserData, UserContext;
            }

            [UnmanagedFunctionPointer(CallingConvention.StdCall)]
            delegate void EventRecordCallback(ref EVENT_RECORD record);

            [DllImport("advapi32.dll", CharSet = CharSet.Unicode, EntryPoint = "StartTraceW", ExactSpelling = true)]
            static extern uint StartTrace(out ulong sessionHandle, string sessionName, IntPtr properties);
            [DllImport("advapi32.dll", CharSet = CharSet.Unicode, EntryPoint = "ControlTraceW", ExactSpelling = true)]
            static extern uint ControlTrace(ulong sessionHandle, string sessionName, IntPtr properties, uint controlCode);
            [DllImport("advapi32.dll")]
            static extern uint EnableTraceEx2(ulong traceHandle, ref Guid providerId, uint controlCode, byte level, ulong matchAnyKeyword, ulong matchAllKeyword, uint timeout, IntPtr enableParameters);
            [DllImport("advapi32.dll", CharSet = CharSet.Unicode, EntryPoint = "OpenTraceW", ExactSpelling = true, SetLastError = true)]
            static extern ulong OpenTrace(IntPtr logFilePtr);
            [DllImport("advapi32.dll")]
            static extern uint ProcessTrace(ulong[] handleArray, uint handleCount, IntPtr startTime, IntPtr endTime);
            [DllImport("advapi32.dll")]
            static extern uint CloseTrace(ulong traceHandle);

            const string SessionName = "SysPulsePresentETW";
            // Exact 64-bit offsets in EVENT_TRACE_PROPERTIES (size 120 + LoggerName string)
            const int PROP_WNODE_SIZE = 0;
            const int PROP_WNODE_CLIENTCTX = 40;
            const int PROP_WNODE_FLAGS = 44;
            const int PROP_BUFFERSIZE = 48;
            const int PROP_MINBUFFERS = 52;
            const int PROP_MAXBUFFERS = 56;
            const int PROP_LOGFILEMODE = 64;
            const int PROP_FLUSHTIMER = 68;
            const int PROP_LOGFILENAME_OFF = 112;
            const int PROP_LOGGERNAME_OFF = 116;
            const int PROP_STRINGS_START = 120;

            static readonly Guid DxgiProvider = new Guid("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");
            static readonly Guid D3d9Provider = new Guid("783ACA0A-790E-4D7F-8451-AA850511C6B9");
            static readonly Guid DxgKrnlProvider = new Guid("802EC45A-1E99-4B83-9920-87C98277BA9D");
            static readonly Guid DcompProvider = new Guid("C44219D0-F344-11DF-A5E2-B307DFD72085");

            readonly object _sync = new object();
            readonly Stopwatch _clock = Stopwatch.StartNew();
            struct FrameMark { public double EvTsMs; public double ArrivalMs; }
            // Tiered streams prevent double-counting when multiple providers fire for the same frame:
            // 0=DXGI Present(42), 1=DXGI MPO(55), 2=DXGI SwapChain(178/854/882), 3=D3D9 Present(1),
            // 4=DxgKrnl Present(184), 5=DxgKrnl PresentHistory(171), 6=DxgKrnl PresentHistoryDetailed(215),
            // 7=DxgKrnl Flip/IFlip(168/252/266), 8=DComp FlipProduce/Consume(64/60), 9=DxgKrnl FlipTarget(530/518/259),
            // 10=DComp Commit(25), 11=DComp Token/Draw(4/10), 12=DxgKrnl Blit/PresentInfo(166/172), 13=DxgKrnl QueuePacket(469)
            readonly Dictionary<long, List<FrameMark>> _presentsMs = new Dictionary<long, List<FrameMark>>();
            readonly Dictionary<string, int> _targetHist = new Dictionary<string, int>();
            ulong _sessionHandle = 0;
            ulong _traceHandle = 0;
            bool _running = false;
            bool _failed = false;
            long _rawEvents = 0;
            long _matchedEvents = 0;
            int _lastMatchedPid = 0;
            int _lastMatchedEvId = 0;
            int _usedTier = -1;
            int _usedTierCount = 0;
            double _smoothedFps = 0;
            string _smoothedSig = "";
            string _lastTargetSeen = "";
            volatile HashSet<int> _watchPids = new HashSet<int>();
            int _dwmPid = ResolveDwmPid();
            double _lastDiagWriteMs = -10000;
            string _enableSummary = "";

            static int ResolveDwmPid()
            {
                try
                {
                    foreach (var p in Process.GetProcessesByName("dwm"))
                        using (p) { return p.Id; }
                }
                catch { }
                return -1;
            }
            public uint LastError { get; private set; }
            public bool IsRunning { get { return _running; } }
            Thread _worker;
            EventRecordCallback _pinnedCb;
            IntPtr _propsBuf = IntPtr.Zero;
            IntPtr _logBuf = IntPtr.Zero;
            IntPtr _namePtr = IntPtr.Zero;

            public void WriteDiagFile(string targetLabel, int pidCount, double fps)
            {
                try
                {
                    double now = _clock.Elapsed.TotalMilliseconds;
                    if (now - _lastDiagWriteMs < 2000.0) return;
                    _lastDiagWriteMs = now;
                    string dataDir = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data");
                    if (!Directory.Exists(dataDir)) Directory.CreateDirectory(dataDir);
                    string p = System.IO.Path.Combine(dataDir, "etw_diag.txt");
                    string histStr;
                    lock (_sync)
                    {
                        histStr = string.Join(",", _targetHist.OrderByDescending(k => k.Value).Take(6).Select(k => k.Key + "=" + k.Value));
                        _targetHist.Clear();
                    }
                    string line = string.Format(CultureInfo.InvariantCulture,
                        "{0:yyyy-MM-dd HH:mm:ss} | Admin={1} | {2} | Target={3}({4} pids) | UsedTier={5}(n={6}) | Hist=[{7}] | Fps={8:0.0}",
                        DateTime.Now, IsRunningAsAdmin(), GetDiagSummary(), targetLabel, pidCount, _usedTier, _usedTierCount,
                        histStr, fps);
                    var lines = File.Exists(p) ? File.ReadAllLines(p).ToList() : new List<string>();
                    lines.Add(line);
                    if (lines.Count > 10) lines.RemoveRange(0, lines.Count - 10);
                    File.WriteAllLines(p, lines, Encoding.UTF8);
                }
                catch { }
            }

            public string GetDiagSummary()
            {
                if (_failed) return string.Format("ETW Stopped (Err={0})", LastError);
                if (!_running) return "ETW Idle (Enable App FPS / Elevate)";
                return string.Format("ETW Live • Raw={0} • Frames={1}{2}{3}",
                    Interlocked.Read(ref _rawEvents),
                    Interlocked.Read(ref _matchedEvents),
                    _lastMatchedPid > 0 ? string.Format(" (Last PID {0} Id={1})", _lastMatchedPid, _lastMatchedEvId) : "",
                    string.IsNullOrEmpty(_enableSummary) ? "" : " • " + _enableSummary);
            }

            static void InitTraceProperties(IntPtr buf, int bufSize, byte[] nameBytes)
            {
                for (int i = 0; i < bufSize; i++) Marshal.WriteByte(buf, i, 0);
                Marshal.WriteInt32(buf, PROP_WNODE_SIZE, bufSize);
                Marshal.WriteInt32(buf, PROP_WNODE_CLIENTCTX, 1);        // QPC clock resolution
                Marshal.WriteInt32(buf, PROP_WNODE_FLAGS, 0x00020000);  // WNODE_FLAG_TRACED_GUID
                Marshal.WriteInt32(buf, PROP_BUFFERSIZE, 64);           // 64 KB buffer
                Marshal.WriteInt32(buf, PROP_MINBUFFERS, 4);
                Marshal.WriteInt32(buf, PROP_MAXBUFFERS, 32);
                Marshal.WriteInt32(buf, PROP_LOGFILEMODE, 0x00000100);  // EVENT_TRACE_REAL_TIME_MODE
                Marshal.WriteInt32(buf, PROP_FLUSHTIMER, 1);            // 1s real-time flush interval
                Marshal.WriteInt32(buf, PROP_LOGFILENAME_OFF, 0);       // Real-time only (no disk ETL file)
                Marshal.WriteInt32(buf, PROP_LOGGERNAME_OFF, PROP_STRINGS_START);
                Marshal.Copy(nameBytes, 0, new IntPtr(buf.ToInt64() + PROP_STRINGS_START), nameBytes.Length);
            }

            public bool EnsureStarted()
            {
                if (_running) return true;
                if (_failed) return false;
                if (!IsRunningAsAdmin()) { _failed = true; LastError = 5; return false; }
                try
                {
                    const int propsSz = 1024;
                    _propsBuf = Marshal.AllocHGlobal(propsSz);
                    byte[] nameBytes = Encoding.Unicode.GetBytes(SessionName + "\0");
                    InitTraceProperties(_propsBuf, propsSz, nameBytes);

                    // Stop any stale orphaned session from a crashed run
                    ControlTrace(0, SessionName, _propsBuf, 1 /* EVENT_TRACE_CONTROL_STOP */);

                    InitTraceProperties(_propsBuf, propsSz, nameBytes);
                    uint stRc = StartTrace(out _sessionHandle, SessionName, _propsBuf);
                    if (stRc == 183 /* ERROR_ALREADY_EXISTS */)
                    {
                        ControlTrace(0, SessionName, _propsBuf, 1);
                        InitTraceProperties(_propsBuf, propsSz, nameBytes);
                        stRc = StartTrace(out _sessionHandle, SessionName, _propsBuf);
                    }
                    if (stRc != 0)
                    {
                        LastError = stRc;
                        _failed = true; Dispose(); return false;
                    }

                    Guid dx = DxgiProvider, d9 = D3d9Provider, dxg = DxgKrnlProvider, dc = DcompProvider;
                    uint eDx = EnableTraceEx2(_sessionHandle, ref dx, 1, 0xFF, ulong.MaxValue, 0, 0, IntPtr.Zero);
                    uint eD9 = EnableTraceEx2(_sessionHandle, ref d9, 1, 0xFF, ulong.MaxValue, 0, 0, IntPtr.Zero);
                    // DxgKrnl keyword 0x08000000 ("Present") captures Vulkan, OpenGL, UWP & Composition flips without kernel bloat
                    uint eDxg = EnableTraceEx2(_sessionHandle, ref dxg, 1, 0xFF, 0x0000000008000000UL, 0, 0, IntPtr.Zero);
                    // DirectComposition commits/tokens cover Electron, Chromium, WinUI & modern desktop rendering
                    uint eDc = EnableTraceEx2(_sessionHandle, ref dc, 1, 0xFF, ulong.MaxValue, 0, 0, IntPtr.Zero);
                    _enableSummary = string.Format("En({0}/{1}/{2}/{3})", eDx, eD9, eDxg, eDc);

                    _logBuf = Marshal.AllocHGlobal(512);
                    for (int i = 0; i < 512; i++) Marshal.WriteByte(_logBuf, i, 0);
                    _namePtr = Marshal.StringToHGlobalUni(SessionName);
                    _pinnedCb = OnEvent;
                    Marshal.WriteIntPtr(_logBuf, 8, _namePtr);    // LoggerName
                    Marshal.WriteInt32(_logBuf, 28, 0x10000100);  // PROCESS_TRACE_MODE_REAL_TIME | PROCESS_TRACE_MODE_EVENT_RECORD
                    Marshal.WriteIntPtr(_logBuf, 424, Marshal.GetFunctionPointerForDelegate(_pinnedCb)); // EventRecordCallback

                    _traceHandle = OpenTrace(_logBuf);
                    if (_traceHandle == ulong.MaxValue || _traceHandle == 0)
                    {
                        LastError = (uint)Marshal.GetLastWin32Error();
                        if (LastError == 0) LastError = 87;
                        _failed = true; Dispose(); return false;
                    }

                    _running = true;
                    _worker = new Thread(() =>
                    {
                        try
                        {
                            uint ptRc = ProcessTrace(new[] { _traceHandle }, 1, IntPtr.Zero, IntPtr.Zero);
                            if (_running && ptRc != 0)
                            {
                                LastError = ptRc;
                                _running = false;
                            }
                        }
                        catch { }
                    }) { IsBackground = true, Name = "SysPulse-ETW-FPS" };
                    _worker.Start();
                    return true;
                }
                catch
                {
                    if (LastError == 0) LastError = 1;
                    _failed = true; Dispose(); return false;
                }
            }

            void OnEvent(ref EVENT_RECORD rec)
            {
                Interlocked.Increment(ref _rawEvents);
                int pid = (int)rec.EventHeader.ProcessId;
                if (pid <= 4 || pid == _selfPid) return;

                ushort id = rec.EventHeader.EventDescriptor.Id;
                Guid prov = rec.EventHeader.ProviderId;
                int tier = -1;
                string provTag = null;
                if (prov == DxgiProvider)
                {
                    provTag = "DXGI";
                    if (id == 42) tier = 0;
                    else if (id == 55) tier = 1;
                    else if (id == 178 || id == 854 || id == 882) tier = 2;
                }
                else if (prov == D3d9Provider)
                {
                    provTag = "D3D9";
                    if (id == 1) tier = 3;
                }
                else if (prov == DxgKrnlProvider)
                {
                    provTag = "DxgK";
                    if (id == 184) tier = 4;
                    else if (id == 171) tier = 5;
                    else if (id == 215) tier = 6;
                    else if (id == 168 || id == 252 || id == 266) tier = 7;
                    else if (id == 530 || id == 518 || id == 259) tier = 9;
                    else if (id == 166 || id == 172) tier = 12;
                    else if (id == 469) tier = 13;
                }
                else if (prov == DcompProvider)
                {
                    if (pid == _dwmPid) return;
                    provTag = "DComp";
                    if (id == 64 || id == 60) tier = 8;
                    else if (id == 25) tier = 10;
                    else if (id == 4 || id == 10) tier = 11;
                }

                var wp = _watchPids;
                bool watched = (provTag != null && wp != null && wp.Contains(pid));
                if (watched)
                    _lastTargetSeen = provTag + ":" + id + "(t" + tier + ")@" + pid;

                if (tier < 0 && !watched) return;

                // Record both kernel event timestamp (for sub-ms frame intervals across ETW flush bursts)
                // and local Stopwatch arrival time (immune to QPC / FILETIME clock drift across sleep)
                double evTsMs = rec.EventHeader.TimeStamp / 10000.0;
                double arrMs = _clock.Elapsed.TotalMilliseconds;
                lock (_sync)
                {
                    if (watched)
                    {
                        string hk = provTag + ":" + id;
                        int hc;
                        _targetHist.TryGetValue(hk, out hc);
                        if (_targetHist.Count < 48 || hc > 0) _targetHist[hk] = hc + 1;
                    }
                    if (tier < 0) return;

                    Interlocked.Increment(ref _matchedEvents);
                    _lastMatchedPid = pid;
                    _lastMatchedEvId = id;

                    long key = ((long)pid << 4) | (uint)tier;
                    List<FrameMark> q;
                    if (!_presentsMs.TryGetValue(key, out q))
                    {
                        if (_presentsMs.Count > 512) _presentsMs.Clear();
                        q = new List<FrameMark>(160);
                        _presentsMs[key] = q;
                    }
                    // Coalesce multi-packet GPU queues / Flip / compositor bursts inside the same frame window
                    double minGap = (tier >= 13) ? 7.5 : ((tier >= 7) ? 5.5 : ((tier == 2) ? 2.0 : 0.0));
                    if (minGap > 0 && q.Count > 0 && Math.Abs(evTsMs - q[q.Count - 1].EvTsMs) < minGap && Math.Abs(arrMs - q[q.Count - 1].ArrivalMs) < 25.0)
                        return;
                    q.Add(new FrameMark { EvTsMs = evTsMs, ArrivalMs = arrMs });
                    if (q.Count > 1200) q.RemoveRange(0, q.Count - 600);
                }
            }

            public void SampleFps(HashSet<int> targetPids, out double fps, out double frameMs)
            {
                fps = 0; frameMs = 0;
                _usedTier = -1; _usedTierCount = 0;
                if (targetPids != null) _watchPids = new HashSet<int>(targetPids);
                if (!_running || targetPids == null || targetPids.Count == 0) { _smoothedFps = 0; return; }
                double arrNow = _clock.Elapsed.TotalMilliseconds;
                double cutoffArr = arrNow - 1600.0;
                lock (_sync)
                {
                    List<FrameMark>[] byTier = new List<FrameMark>[14];
                    var dead = new List<long>();
                    foreach (var kv in _presentsMs)
                    {
                        kv.Value.RemoveAll(m => m.ArrivalMs < cutoffArr);
                        if (kv.Value.Count == 0) { dead.Add(kv.Key); continue; }
                        int pid = (int)(kv.Key >> 4);
                        int tier = (int)(kv.Key & 0xF);
                        if (tier >= 0 && tier < 14 && targetPids.Contains(pid))
                        {
                            if (byTier[tier] == null) byTier[tier] = new List<FrameMark>();
                            byTier[tier].AddRange(kv.Value);
                        }
                    }
                    foreach (long dk in dead) _presentsMs.Remove(dk);

                    List<FrameMark> best = null;
                    int bestTier = -1;
                    for (int t = 0; t < byTier.Length; t++)
                    {
                        var list = byTier[t];
                        if (list == null || list.Count < 4) continue;
                        list.Sort((a, b) => a.EvTsMs != b.EvTsMs ? a.EvTsMs.CompareTo(b.EvTsMs) : a.ArrivalMs.CompareTo(b.ArrivalMs));

                        // For UI compositor tiers (DComp Commit/Draw), yield immediately if stale > 1.15s while video QueuePacket continues
                        double maxArr = 0;
                        foreach (var fm in list) if (fm.ArrivalMs > maxArr) maxArr = fm.ArrivalMs;
                        if ((t == 10 || t == 11) && (arrNow - maxArr) > 1150.0) continue;

                        // Trim to crisp 1.2s kernel-timestamp window relative to newest event
                        double latestEv = list[list.Count - 1].EvTsMs;
                        if (latestEv > 1200.0)
                        {
                            int startIdx = list.FindIndex(m => m.EvTsMs >= latestEv - 1200.0);
                            if (startIdx > 0 && list.Count - startIdx >= 4)
                                list = list.GetRange(startIdx, list.Count - startIdx);
                        }

                        // Collapse multi-queue GPU packets / Flip / DComp bursts across child PIDs within the same frame
                        if (t >= 7)
                        {
                            double mergeGap = (t >= 13) ? 7.5 : 5.5;
                            var merged = new List<FrameMark>(list.Count);
                            foreach (var fm in list)
                            {
                                if (merged.Count == 0 || (fm.EvTsMs - merged[merged.Count - 1].EvTsMs) >= mergeGap)
                                    merged.Add(fm);
                            }
                            list = merged;
                        }
                        else if (targetPids.Count > 1)
                        {
                            var merged = new List<FrameMark>(list.Count);
                            foreach (var fm in list)
                            {
                                if (merged.Count == 0 || (fm.EvTsMs - merged[merged.Count - 1].EvTsMs) >= 1.5)
                                    merged.Add(fm);
                            }
                            list = merged;
                        }

                        if (list.Count < 4) continue;
                        double spanEv = list[list.Count - 1].EvTsMs - list[0].EvTsMs;
                        double spanArr = list[list.Count - 1].ArrivalMs - list[0].ArrivalMs;
                        if (spanEv >= 300.0 || spanArr >= 300.0)
                        {
                            best = list;
                            bestTier = t;
                            break;
                        }
                    }

                    if (best != null && best.Count >= 4)
                    {
                        _usedTier = bestTier;
                        _usedTierCount = best.Count;
                        double spanMs = best[best.Count - 1].EvTsMs - best[0].EvTsMs;
                        if (spanMs <= 100.0 || spanMs > 60000.0)
                            spanMs = best[best.Count - 1].ArrivalMs - best[0].ArrivalMs;
                        if (spanMs >= 250.0)
                        {
                            double rawFps = ((best.Count - 1) * 1000.0) / spanMs;
                            if (rawFps > 240.0) rawFps = 240.0;
                            string sig = bestTier + ":" + string.Join(",", targetPids.OrderBy(x => x).Take(3));
                            if (_smoothedFps > 0 && _smoothedSig == sig && Math.Abs(rawFps - _smoothedFps) < Math.Max(18.0, _smoothedFps * 0.5))
                                rawFps = (_smoothedFps * 0.45) + (rawFps * 0.55);
                            _smoothedFps = rawFps;
                            _smoothedSig = sig;
                            fps = Math.Round(rawFps, 1);
                            if (fps > 0) frameMs = Math.Round(1000.0 / fps, 1);
                            return;
                        }
                    }
                    _smoothedFps = 0;
                    _smoothedSig = "";
                }
            }

            public void Dispose()
            {
                _running = false;
                if (_sessionHandle != 0 && _propsBuf != IntPtr.Zero)
                {
                    try { ControlTrace(_sessionHandle, SessionName, _propsBuf, 1); } catch { }
                    _sessionHandle = 0;
                }
                if (_traceHandle != 0 && _traceHandle != ulong.MaxValue)
                {
                    try { CloseTrace(_traceHandle); } catch { }
                    _traceHandle = 0;
                }
                if (_worker != null && _worker.IsAlive) { try { _worker.Join(250); } catch { } _worker = null; }
                if (_namePtr != IntPtr.Zero) { Marshal.FreeHGlobal(_namePtr); _namePtr = IntPtr.Zero; }
                if (_logBuf != IntPtr.Zero) { Marshal.FreeHGlobal(_logBuf); _logBuf = IntPtr.Zero; }
                if (_propsBuf != IntPtr.Zero) { Marshal.FreeHGlobal(_propsBuf); _propsBuf = IntPtr.Zero; }
            }
        }
#endif

        [StructLayout(LayoutKind.Sequential)]
        public struct IO_COUNTERS
        {
            public ulong ReadOperationCount;
            public ulong WriteOperationCount;
            public ulong OtherOperationCount;
            public ulong ReadTransferCount;
            public ulong WriteTransferCount;
            public ulong OtherTransferCount;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetProcessIoCounters(IntPtr hProcess, out IO_COUNTERS lpIoCounters);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetLogicalProcessorInformationEx(int RelationshipType, IntPtr Buffer, ref uint ReturnedLength);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool IsWow64Process2(IntPtr hProcess, out ushort pProcessMachine, out ushort pNativeMachine);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool QueryFullProcessImageName(IntPtr hProcess, int dwFlags, StringBuilder lpExeName, ref int lpdwSize);

        public static Dictionary<int, string> GetCoreRoleMap()
        {
            var map = new Dictionary<int, string>();
            try
            {
                uint len = 0;
                GetLogicalProcessorInformationEx(0, IntPtr.Zero, ref len);
                if (len == 0 || len > 1048576) return map;
                IntPtr buf = Marshal.AllocHGlobal((int)len);
                try
                {
                    if (!GetLogicalProcessorInformationEx(0, buf, ref len)) return map;
                    var raw = new List<Tuple<byte, ulong>>();
                    int off = 0;
                    while (off + 44 <= len)
                    {
                        int rel = Marshal.ReadInt32(buf, off);
                        int sz = Marshal.ReadInt32(buf, off + 4);
                        if (sz <= 0 || off + sz > len) break;
                        if (rel == 0)
                        {
                            byte eff = Marshal.ReadByte(buf, off + 9);
                            ulong mask = (ulong)Marshal.ReadInt64(buf, off + 32);
                            raw.Add(Tuple.Create(eff, mask));
                        }
                        off += sz;
                    }
                    if (raw.Count == 0) return map;
                    byte minEff = raw.Min(r => r.Item1);
                    byte maxEff = raw.Max(r => r.Item1);
                    bool isUniformOryon = false;
                    try
                    {
                        using (var rk = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                        {
                            string pn = rk != null ? Convert.ToString(rk.GetValue("ProcessorNameString")) : "";
                            if (!string.IsNullOrEmpty(pn) && (pn.IndexOf("Oryon", StringComparison.OrdinalIgnoreCase) >= 0 || pn.IndexOf("Snapdragon", StringComparison.OrdinalIgnoreCase) >= 0))
                                isUniformOryon = true;
                        }
                    }
                    catch { }
                    foreach (var r in raw)
                    {
                        string role = isUniformOryon ? "P-Core" : "Core";
                        if (!isUniformOryon && maxEff > minEff) role = (r.Item1 == maxEff) ? "P-Core" : "E-Core";
                        for (int bit = 0; bit < 64; bit++)
                        {
                            if ((r.Item2 & (1UL << bit)) != 0) map[bit] = role;
                        }
                    }
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
            catch { }
            return map;
        }

        public static Tuple<string, string> GetProcessPathAndArch(int pid)
        {
            string path = "", arch = "Protected / Admin Req";
            try
            {
                if (pid <= 4) return Tuple.Create("", "System Kernel");
                IntPtr h = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
                if (h != IntPtr.Zero)
                {
                    try
                    {
                        var sb = new StringBuilder(1024);
                        int cap = sb.Capacity;
                        if (QueryFullProcessImageName(h, 0, sb, ref cap)) path = sb.ToString();
                        ushort pMach = 0, nMach = 0;
                        if (IsWow64Process2(h, out pMach, out nMach))
                        {
                            if (pMach == 0x014C || pMach == 0x01C4) arch = "x86 (32-bit)";
                            else if (pMach == 0 && nMach == 0xAA64) arch = "ARM64";
                            else if (pMach == 0 && nMach == 0x8664) arch = "x64";
                            else if (pMach == 0x8664) arch = "x64 (Emulated)";
                            else if (pMach == 0xA641) arch = "ARM64EC";
                            else arch = string.Format("Unknown (0x{0:X4})", pMach);
                        }
                        else if (!string.IsNullOrEmpty(path) && File.Exists(path))
                        {
                            using (var fs = File.OpenRead(path))
                            using (var br = new BinaryReader(fs))
                            {
                                if (fs.Length > 0x40)
                                {
                                    fs.Position = 0x3C;
                                    int pe = br.ReadInt32();
                                    if (pe > 0 && pe + 6 <= fs.Length)
                                    {
                                        fs.Position = pe + 4;
                                        ushort m = br.ReadUInt16();
                                        arch = m == 0x014C ? "x86 (32-bit)" : (m == 0x8664 ? "x64" : (m == 0xAA64 ? "ARM64" : "Unknown"));
                                    }
                                }
                            }
                        }
                    }
                    finally { CloseHandle(h); }
                }
            }
            catch { }
            return Tuple.Create(path, arch);
        }

        [DllImport("iphlpapi.dll")]
        static extern uint GetExtendedTcpTable(IntPtr pTcpTable, ref int dwOutBufLen, bool sort, int ipVersion, int tblClass, uint reserved);

        [DllImport("iphlpapi.dll")]
        static extern uint SetPerTcpConnectionEStats(ref MIB_TCPROW_LH Row, int EstatsType, IntPtr Rw, uint RwVersion, uint RwSize, uint Offset);

        [DllImport("iphlpapi.dll")]
        static extern uint GetPerTcpConnectionEStats(ref MIB_TCPROW_LH Row, int EstatsType, IntPtr Rw, uint RwVersion, uint RwSize, IntPtr Ros, uint RosVersion, uint RosSize, IntPtr Rod, uint RodVersion, uint RodSize);

        [StructLayout(LayoutKind.Sequential)]
        struct MIB_TCPROW_LH
        {
            public uint dwState;
            public uint dwLocalAddr;
            public uint dwLocalPort;
            public uint dwRemoteAddr;
            public uint dwRemotePort;
        }

        public static void PollTcpByPid(bool isAdmin, Dictionary<int, int> connsByPid, Dictionary<int, ulong> tcpBytesByPid, HashSet<string> enabledKeys)
        {
            try
            {
                int sz = 0;
                GetExtendedTcpTable(IntPtr.Zero, ref sz, false, 2 /* AF_INET */, 5 /* TCP_TABLE_OWNER_PID_ALL */, 0);
                if (sz <= 4 || sz > 8 * 1024 * 1024) return;
                IntPtr buf = Marshal.AllocHGlobal(sz);
                try
                {
                    if (GetExtendedTcpTable(buf, ref sz, false, 2, 5, 0) != 0) return;
                    int cnt = Marshal.ReadInt32(buf, 0);
                    int maxCnt = Math.Min(cnt, (sz - 4) / 24);
                    IntPtr rwBuf = isAdmin ? Marshal.AllocHGlobal(8) : IntPtr.Zero;
                    IntPtr rodBuf = isAdmin ? Marshal.AllocHGlobal(128) : IntPtr.Zero;
                    try
                    {
                        if (isAdmin && rwBuf != IntPtr.Zero) Marshal.WriteInt32(rwBuf, 0, 1); // EnableCollection = TRUE
                        for (int i = 0; i < maxCnt; i++)
                        {
                            int off = 4 + i * 24;
                            uint st = (uint)Marshal.ReadInt32(buf, off);
                            uint la = (uint)Marshal.ReadInt32(buf, off + 4);
                            uint lp = (uint)Marshal.ReadInt32(buf, off + 8);
                            uint ra = (uint)Marshal.ReadInt32(buf, off + 12);
                            uint rp = (uint)Marshal.ReadInt32(buf, off + 16);
                            int pid = Marshal.ReadInt32(buf, off + 20);
                            if (pid <= 0 || st == 2 /* LISTEN */) continue;

                            int curC;
                            connsByPid.TryGetValue(pid, out curC);
                            connsByPid[pid] = curC + 1;

                            if (isAdmin && st == 5 /* ESTABLISHED */ && rwBuf != IntPtr.Zero && rodBuf != IntPtr.Zero)
                            {
                                var row = new MIB_TCPROW_LH { dwState = st, dwLocalAddr = la, dwLocalPort = lp, dwRemoteAddr = ra, dwRemotePort = rp };
                                string key = string.Format("{0}:{1}-{2}:{3}", la, lp, ra, rp);
                                if (!enabledKeys.Contains(key))
                                {
                                    if (enabledKeys.Count > 2000) enabledKeys.Clear();
                                    if (SetPerTcpConnectionEStats(ref row, 1 /* Data */, rwBuf, 0, 4, 0) == 0)
                                        enabledKeys.Add(key);
                                }
                                if (GetPerTcpConnectionEStats(ref row, 1, IntPtr.Zero, 0, 0, IntPtr.Zero, 0, 0, rodBuf, 0, 128) == 0)
                                {
                                    ulong bOut = (ulong)Marshal.ReadInt64(rodBuf, 0);
                                    ulong bIn = (ulong)Marshal.ReadInt64(rodBuf, 8);
                                    ulong prev;
                                    tcpBytesByPid.TryGetValue(pid, out prev);
                                    tcpBytesByPid[pid] = prev + bOut + bIn;
                                }
                            }
                        }
                    }
                    finally
                    {
                        if (rwBuf != IntPtr.Zero) Marshal.FreeHGlobal(rwBuf);
                        if (rodBuf != IntPtr.Zero) Marshal.FreeHGlobal(rodBuf);
                    }
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
            catch { }
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool EnumDisplaySettingsEx(string lpszDeviceName, int iModeNum, ref DEVMODE lpDevMode, uint dwFlags);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public ushort dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
            public uint dmFields;
            public int dmPositionX, dmPositionY;
            public uint dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public ushort dmLogPixels;
            public uint dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
            public uint dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
        }

        public static List<Tuple<string, int, int, int, int, int>> EnumerateDisplaysBasic()
        {
            var res = new List<Tuple<string, int, int, int, int, int>>();
            try
            {
                int dpi = 96;
                try
                {
                    using (var g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero))
                        dpi = (int)Math.Round(g.DpiX);
                }
                catch { }
                int scalePct = (int)Math.Round((dpi / 96.0) * 100.0);
                foreach (var sc in System.Windows.Forms.Screen.AllScreens)
                {
                    var dm = new DEVMODE();
                    dm.dmSize = (ushort)Marshal.SizeOf(typeof(DEVMODE));
                    int w = sc.Bounds.Width, h = sc.Bounds.Height, hz = 0, bpp = 32;
                    if (EnumDisplaySettingsEx(sc.DeviceName, -1 /* ENUM_CURRENT_SETTINGS */, ref dm, 0))
                    {
                        if (dm.dmPelsWidth > 0) w = (int)dm.dmPelsWidth;
                        if (dm.dmPelsHeight > 0) h = (int)dm.dmPelsHeight;
                        hz = (int)dm.dmDisplayFrequency;
                        if (dm.dmBitsPerPel > 0) bpp = (int)dm.dmBitsPerPel;
                    }
                    string lbl = sc.DeviceName.Replace("\\\\.\\", "") + (sc.Primary ? " (Primary)" : "");
                    res.Add(Tuple.Create(lbl, w, h, hz, bpp, scalePct));
                }
            }
            catch { }
            return res;
        }

        public static string RunLastWakeOnce()
        {
            try
            {
                var psi = new ProcessStartInfo("powercfg.exe", "/lastwake")
                {
                    UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true
                };
                using (var p = Process.Start(psi))
                {
                    if (p == null) return "Unavailable";
                    string txt = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(2000);
                    var lines = (txt ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                        .Select(l => l.Trim()).Where(l => !string.IsNullOrEmpty(l)).Take(4).ToArray();
                    return lines.Length > 0 ? string.Join(" | ", lines) : "No wake info";
                }
            }
            catch { return "Unavailable"; }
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

#if SYSPULSE_X64
        // AMD Radeon ADL2 & Intel Arc IGCL Bridges (strictly x64-only, never compiled into ARM64)
        public sealed class AmdAdlBridge : IDisposable
        {
            [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate IntPtr AdlMallocDelegate(int iSize);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DAdl2Create(AdlMallocDelegate callback, int enumConnected, out IntPtr context);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DAdl2Destroy(IntPtr context);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DAdl2NumAdapters(IntPtr context, out int numAdapters);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DAdl2AdapterInfoGet(IntPtr context, IntPtr infoBuf, int bufSize);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DAdl2PmLogGet(IntPtr context, int adapterIndex, IntPtr pDataOut);

            [StructLayout(LayoutKind.Sequential)]
            struct ADLAdapterInfo
            {
                public int iSize;
                public int iAdapterIndex;
                [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strUDID;
                public int iBusNumber;
                public int iDeviceNumber;
                public int iFunctionNumber;
                public int iVendorID;
                [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strAdapterName;
                [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strDisplayName;
                public int iPresent;
                public int iExist;
                [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strDriverPath;
                [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strDriverPathExt;
                [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strPNPString;
                public int iOSDisplayIndex;
            }

            static readonly AdlMallocDelegate _allocDelegate = sz => Marshal.AllocHGlobal(sz);
            IntPtr _lib = IntPtr.Zero, _ctx = IntPtr.Zero;
            bool _inited = false;
            DAdl2Destroy _destroy;
            DAdl2NumAdapters _numAdapters;
            DAdl2AdapterInfoGet _infoGet;
            DAdl2PmLogGet _pmLogGet;
            readonly List<Tuple<int, string>> _amdAdapters = new List<Tuple<int, string>>();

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
                    string sys32 = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "atiadlxx.dll");
                    if (!File.Exists(sys32)) return false;
                    _lib = LoadLibraryEx(sys32, IntPtr.Zero, 0x00000800u);
                    if (_lib == IntPtr.Zero) return false;

                    var create = Bind<DAdl2Create>(_lib, "ADL2_Main_Control_Create");
                    _destroy = Bind<DAdl2Destroy>(_lib, "ADL2_Main_Control_Destroy");
                    _numAdapters = Bind<DAdl2NumAdapters>(_lib, "ADL2_Adapter_NumberOfAdapters_Get");
                    _infoGet = Bind<DAdl2AdapterInfoGet>(_lib, "ADL2_Adapter_AdapterInfo_Get");
                    _pmLogGet = Bind<DAdl2PmLogGet>(_lib, "ADL2_New_QueryPMLogData_Get");
                    if (create == null || _numAdapters == null || _infoGet == null || _pmLogGet == null) { Dispose(); return false; }
                    if (create(_allocDelegate, 1, out _ctx) != 0 || _ctx == IntPtr.Zero) { Dispose(); return false; }

                    int count = 0;
                    if (_numAdapters(_ctx, out count) == 0 && count > 0 && count <= 32)
                    {
                        int szOne = Marshal.SizeOf(typeof(ADLAdapterInfo));
                        int bufSz = szOne * count;
                        IntPtr buf = Marshal.AllocHGlobal(bufSz);
                        try
                        {
                            for (int k = 0; k < bufSz; k++) Marshal.WriteByte(buf, k, 0);
                            if (_infoGet(_ctx, buf, bufSz) == 0)
                            {
                                var seenBus = new HashSet<int>();
                                for (int i = 0; i < count; i++)
                                {
                                    var ad = (ADLAdapterInfo)Marshal.PtrToStructure(new IntPtr(buf.ToInt64() + i * szOne), typeof(ADLAdapterInfo));
                                    if (ad.iVendorID == 0x1002 && ad.iPresent != 0 && !seenBus.Contains(ad.iBusNumber))
                                    {
                                        seenBus.Add(ad.iBusNumber);
                                        _amdAdapters.Add(Tuple.Create(ad.iAdapterIndex, (ad.strAdapterName ?? "AMD Radeon GPU").Trim()));
                                    }
                                }
                            }
                        }
                        finally { Marshal.FreeHGlobal(buf); }
                    }
                    _inited = _amdAdapters.Count > 0;
                    if (!_inited) Dispose();
                    return _inited;
                }
                catch { Dispose(); return false; }
            }

            public List<NvmlLiveInfo> Poll()
            {
                var list = new List<NvmlLiveInfo>();
                if (!_inited || _ctx == IntPtr.Zero || _pmLogGet == null) return list;
                IntPtr pOut = Marshal.AllocHGlobal(4096);
                try
                {
                    foreach (var ad in _amdAdapters)
                    {
                        for (int k = 0; k < 2060; k++) Marshal.WriteByte(pOut, k, 0);
                        Marshal.WriteInt32(pOut, 0, 2052);
                        if (_pmLogGet(_ctx, ad.Item1, pOut) == 0)
                        {
                            var info = new NvmlLiveInfo { Name = ad.Item2 };
                            Func<int, int?> rd = sid =>
                            {
                                int off = 4 + sid * 8;
                                int sup = Marshal.ReadInt32(pOut, off);
                                return sup != 0 ? (int?)Marshal.ReadInt32(pOut, off + 4) : null;
                            };
                            var coreClk = rd(1);  // ADL_PMLOG_CLK_GFXCLK
                            var memClk = rd(2);   // ADL_PMLOG_CLK_MEMCLK
                            var temp = rd(8);     // ADL_PMLOG_TEMPERATURE_EDGE
                            var fan = rd(15);     // ADL_PMLOG_FAN_PERCENTAGE
                            var pwr = rd(23);     // ADL_PMLOG_ASIC_POWER
                            var hot = rd(27);     // ADL_PMLOG_TEMPERATURE_HOTSPOT
                            if (temp.HasValue && temp.Value > 0 && temp.Value < 150) info.TempC = temp.Value;
                            else if (hot.HasValue && hot.Value > 0 && hot.Value < 150) info.TempC = hot.Value;
                            if (coreClk.HasValue) info.CoreMHz = coreClk.Value;
                            if (memClk.HasValue) info.MemMHz = memClk.Value;
                            if (fan.HasValue) info.FanPct = fan.Value;
                            if (pwr.HasValue) info.PowerW = pwr.Value;
                            list.Add(info);
                        }
                    }
                }
                catch { }
                finally { Marshal.FreeHGlobal(pOut); }
                return list;
            }

            public void Dispose()
            {
                if (_ctx != IntPtr.Zero && _destroy != null) { try { _destroy(_ctx); } catch { } _ctx = IntPtr.Zero; }
                _inited = false;
                _amdAdapters.Clear();
                if (_lib != IntPtr.Zero) { FreeLibrary(_lib); _lib = IntPtr.Zero; }
            }
        }

        public sealed class IntelIgclBridge : IDisposable
        {
            [StructLayout(LayoutKind.Sequential)]
            struct CtlInitArgs
            {
                public uint Size;
                public byte Version;
                public uint AppVersion;
                public uint Flags;
                public uint SupportedVersion;
                public Guid ApplicationUID;
            }

            [StructLayout(LayoutKind.Sequential)]
            struct CtlPowerEnergyCounter
            {
                public uint Size;
                public byte Version;
                public ulong EnergyUj;
                public ulong TimestampUs;
            }

            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DCtlInit(ref CtlInitArgs args, out IntPtr apiHandle);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DCtlClose(IntPtr apiHandle);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DCtlEnumDevices(IntPtr apiHandle, ref uint count, IntPtr[] handles);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DCtlEnumHandles(IntPtr hDevice, ref uint count, IntPtr[] handles);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DCtlTempGetState(IntPtr hTemp, out double tempC);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DCtlPowerGetEnergy(IntPtr hPwr, ref CtlPowerEnergyCounter counter);

            IntPtr _lib = IntPtr.Zero, _api = IntPtr.Zero;
            bool _inited = false;
            DCtlClose _close;
            DCtlTempGetState _tempGet;
            DCtlPowerGetEnergy _pwrGet;
            readonly List<IntPtr> _tempHandles = new List<IntPtr>();
            readonly List<IntPtr> _pwrHandles = new List<IntPtr>();
            ulong _prevEnergyUj, _prevTsUs;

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
                    string sys32 = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "ControlLib.dll");
                    if (!File.Exists(sys32)) return false;
                    _lib = LoadLibraryEx(sys32, IntPtr.Zero, 0x00000800u);
                    if (_lib == IntPtr.Zero) return false;

                    var init = Bind<DCtlInit>(_lib, "ctlInit");
                    _close = Bind<DCtlClose>(_lib, "ctlClose");
                    var enumDev = Bind<DCtlEnumDevices>(_lib, "ctlEnumerateDevices");
                    var enumTemp = Bind<DCtlEnumHandles>(_lib, "ctlEnumTemperatureSensors");
                    var enumPwr = Bind<DCtlEnumHandles>(_lib, "ctlEnumPowerDomains");
                    _tempGet = Bind<DCtlTempGetState>(_lib, "ctlTemperatureGetState");
                    _pwrGet = Bind<DCtlPowerGetEnergy>(_lib, "ctlPowerGetEnergyCounter");
                    if (init == null || enumDev == null) { Dispose(); return false; }

                    var args = new CtlInitArgs { Size = (uint)Marshal.SizeOf(typeof(CtlInitArgs)), Version = 0, AppVersion = (1u << 16) };
                    if (init(ref args, out _api) != 0 || _api == IntPtr.Zero) { Dispose(); return false; }

                    uint dCnt = 0;
                    if (enumDev(_api, ref dCnt, null) == 0 && dCnt > 0 && dCnt <= 16)
                    {
                        var devs = new IntPtr[dCnt];
                        if (enumDev(_api, ref dCnt, devs) == 0)
                        {
                            for (int i = 0; i < dCnt; i++)
                            {
                                if (enumTemp != null)
                                {
                                    uint tc = 0;
                                    if (enumTemp(devs[i], ref tc, null) == 0 && tc > 0 && tc <= 16)
                                    {
                                        var th = new IntPtr[tc];
                                        if (enumTemp(devs[i], ref tc, th) == 0 && tc > 0) _tempHandles.Add(th[0]);
                                    }
                                }
                                if (enumPwr != null)
                                {
                                    uint pc = 0;
                                    if (enumPwr(devs[i], ref pc, null) == 0 && pc > 0 && pc <= 16)
                                    {
                                        var ph = new IntPtr[pc];
                                        if (enumPwr(devs[i], ref pc, ph) == 0 && pc > 0) _pwrHandles.Add(ph[0]);
                                    }
                                }
                            }
                        }
                    }
                    _inited = _tempHandles.Count > 0 || _pwrHandles.Count > 0;
                    if (!_inited) Dispose();
                    return _inited;
                }
                catch { Dispose(); return false; }
            }

            public NvmlLiveInfo PollFirst()
            {
                if (!_inited) return null;
                var info = new NvmlLiveInfo { Name = "Intel Graphics" };
                bool got = false;
                try
                {
                    if (_tempHandles.Count > 0 && _tempGet != null)
                    {
                        double tc;
                        if (_tempGet(_tempHandles[0], out tc) == 0 && tc > 0 && tc < 150) { info.TempC = Math.Round(tc, 1); got = true; }
                    }
                    if (_pwrHandles.Count > 0 && _pwrGet != null)
                    {
                        var ec = new CtlPowerEnergyCounter { Size = (uint)Marshal.SizeOf(typeof(CtlPowerEnergyCounter)), Version = 0 };
                        if (_pwrGet(_pwrHandles[0], ref ec) == 0)
                        {
                            if (_prevTsUs > 0 && ec.TimestampUs > _prevTsUs && ec.EnergyUj >= _prevEnergyUj)
                            {
                                double w = (double)(ec.EnergyUj - _prevEnergyUj) / (double)(ec.TimestampUs - _prevTsUs);
                                if (w >= 0 && w < 600) { info.PowerW = Math.Round(w, 1); got = true; }
                            }
                            _prevEnergyUj = ec.EnergyUj;
                            _prevTsUs = ec.TimestampUs;
                        }
                    }
                }
                catch { }
                return got ? info : null;
            }

            public void Dispose()
            {
                if (_api != IntPtr.Zero && _close != null) { try { _close(_api); } catch { } _api = IntPtr.Zero; }
                _inited = false;
                _tempHandles.Clear();
                _pwrHandles.Clear();
                if (_lib != IntPtr.Zero) { FreeLibrary(_lib); _lib = IntPtr.Zero; }
            }
        }
#endif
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

        // Studio OSD settings
        [DataMember] public int OsdConfigVersion = 1;
        [DataMember] public bool OsdEnabled = false;
        [DataMember] public string OsdLayout = "Horizontal";
        [DataMember] public string OsdPosition = "TopRight";
        [DataMember] public double OsdLeft = -1;
        [DataMember] public double OsdTop = -1;
        [DataMember] public bool OsdClickThrough = false;
        [DataMember] public double OsdOpacity = 0.88;
        [DataMember] public double OsdFontSize = 12.5;
        [DataMember] public string OsdAccentHex = "#38BDF8";
        [DataMember] public bool OsdShowBorder = true;
        [DataMember] public bool OsdCompact = false;
        [DataMember] public bool OsdShowCpu = true;
        [DataMember] public bool OsdShowGpu = true;
        [DataMember] public bool OsdShowNpu = true;
        [DataMember] public bool OsdShowTemp = true;
        [DataMember] public bool OsdShowRam = true;
        [DataMember] public bool OsdShowPower = true;
        [DataMember] public bool OsdShowSsd = false;
        [DataMember] public bool OsdShowNet = false;
        [DataMember] public bool OsdShowTime = false;
        [DataMember] public bool OsdShowFps = false;
        [DataMember] public string OsdFpsTarget = "Auto (Fullscreen)";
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

    [DataContract]
    public class ChargeSessionEntry
    {
        [DataMember] public string StartTime = "";
        [DataMember] public string EndTime = "";
        [DataMember] public int StartPct;
        [DataMember] public int EndPct;
        [DataMember] public double PeakWatts;
        [DataMember] public double AvgWatts;
        [DataMember] public int DurationMin;
    }

    [DataContract]
    public class SleepEventEntry
    {
        [DataMember] public string SleepTime = "";
        [DataMember] public string WakeTime = "";
        [DataMember] public int StartPct;
        [DataMember] public int EndPct;
        [DataMember] public double DurationMin;
        [DataMember] public double DrainPctPerHr;
        [DataMember] public string WakeSource = "";
    }

    [DataContract]
    public class BenchmarkEntry
    {
        [DataMember] public string Timestamp = "";
        [DataMember] public string CpuName = "";
        [DataMember] public double CpuScoreMops;
        [DataMember] public double MemBandwidthGBs;
        [DataMember] public double PeakTempC;
        [DataMember] public int PeakCpuMHz;
    }

    public class CoreSample
    {
        public string Id;
        public string Role = "Core";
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
        public double DiskMBs;
        public double NetKBps;
        public int TcpConns;
    }

    public class RamModuleInfo
    {
        public string Locator = "";
        public string Manufacturer = "";
        public string PartNumber = "";
        public string FormFactor = "";
        public string MemoryType = "";
        public double CapacityGB;
        public int SpeedMTs;
        public int VoltageMv;
    }

    public class DisplayInfo
    {
        public string DeviceName = "";
        public string FriendlyName = "";
        public string Manufacturer = "";
        public int Width;
        public int Height;
        public int RefreshHz;
        public int BitsPerPel;
        public int ScalingPct;
    }

    public class StartupAppItem
    {
        public string Name = "";
        public string Command = "";
        public string ResolvedPath = "";
        public string Scope = "";
        public string Status = "Enabled";
        public string RegValueName = "";
        public string ApprovedSubKey = "";
        public bool IsLocalMachine = false;
        public string PackageFamily = "";
        public string TaskId = "";
        public bool IsPolicyLocked = false;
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
        public string VendorSource = "";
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
        public string RamType = "";
        public List<RamModuleInfo> RamModules = new List<RamModuleInfo>();
        public List<DisplayInfo> Displays = new List<DisplayInfo>();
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
        public double MemCommitLimitGB;
        public double MemCachedGB;
        public double MemPagedPoolGB;
        public double MemNonPagedPoolGB;
        public int HandleCount;
        public int ThreadCount;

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
        public double? BatEta90Hours;

        public double DiskReadMBs;
        public double DiskWriteMBs;
        public int DiskBusyPct;
        public List<DriveSmartSnapshot> DrivesSmart = new List<DriveSmartSnapshot>();

        public double NetDownMbps;
        public double NetUpMbps;
        public NativeWin32.WifiLiveInfo Wifi = new NativeWin32.WifiLiveInfo();
        public string ActiveConnectionKind = "Offline";
        public string ActiveAdapterName = "--";
        public double ActiveLinkSpeedMbps;
        public string LocalIp = "--";
        public string GatewayIp = "--";
        public long? PingMs;
        public string PingTarget = "GW";

        public double TargetFps;
        public double TargetFrameMs;
        public string FpsTargetApp = "";
        public bool FpsActiveTarget;
        public bool FpsNeedsAdmin;
        public uint FpsEtwError;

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
#if SYSPULSE_X64
        readonly NativeWin32.AmdAdlBridge _adl = new NativeWin32.AmdAdlBridge();
        bool _adlTried = false;
        readonly NativeWin32.IntelIgclBridge _igcl = new NativeWin32.IntelIgclBridge();
        bool _igclTried = false;
#endif
        public readonly bool IsAdmin = NativeWin32.IsRunningAsAdmin();
#if SYSPULSE_ARM64
        readonly NativeWin32.FpsEtwMonitor _fpsMonitor = new NativeWin32.FpsEtwMonitor();
        public string FpsEtwDiag { get { return _fpsMonitor.GetDiagSummary(); } }
#endif
        readonly Dictionary<int, string> _coreRoleMap = NativeWin32.GetCoreRoleMap();
        bool _pdhPrimed = false;
        IntPtr _pdhBuf = IntPtr.Zero;
        int _pdhBufSize = 0;

        long[] _prevIdle, _prevKernel, _prevUser;
        long _prevNetRx = -1, _prevNetTx = -1;
        DateTime _prevNetTime = DateTime.MinValue;
        readonly Dictionary<int, TimeSpan> _prevProcCpu = new Dictionary<int, TimeSpan>();
        readonly Dictionary<int, ulong> _prevProcIo = new Dictionary<int, ulong>();
        readonly Dictionary<int, ulong> _prevProcTcpBytes = new Dictionary<int, ulong>();
        readonly HashSet<string> _tcpEstatsEnabled = new HashSet<string>();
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
#if SYSPULSE_ARM64
            _fpsMonitor.Dispose();
#endif
#if SYSPULSE_X64
            _adl.Dispose();
            _igcl.Dispose();
#endif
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
                using (var q = new ManagementObjectSearcher("SELECT DeviceLocator, BankLabel, Capacity, ConfiguredClockSpeed, Speed, MemoryType, SMBIOSMemoryType, Manufacturer, PartNumber, FormFactor, ConfiguredVoltage FROM Win32_PhysicalMemory"))
                using (var col = q.Get())
                {
                    foreach (ManagementObject o in col)
                    {
                        using (o)
                        {
                            int spd = SafeInt(o["ConfiguredClockSpeed"]);
                            if (spd <= 0) spd = SafeInt(o["Speed"]);
                            if (spd > 0 && s.RamSpeedMTs == 0) s.RamSpeedMTs = spd;
                            double capGb = Math.Round(SafeDbl(o["Capacity"]) / (1024.0 * 1024.0 * 1024.0), 2);
                            int ff = SafeInt(o["FormFactor"]);
                            string ffName = ff == 8 ? "DIMM" : (ff == 12 ? "SO-DIMM" : (ff == 24 ? "LPDDR/Soldered" : "RAM"));
                            int smbiosType = SafeInt(o["SMBIOSMemoryType"]);
                            int memType = SafeInt(o["MemoryType"]);
                            string mType = DecodeRamType(smbiosType, memType, spd, ff);
                            if (!string.IsNullOrEmpty(mType) && string.IsNullOrEmpty(s.RamType)) s.RamType = mType;
                            s.RamModules.Add(new RamModuleInfo
                            {
                                Locator = (SafeStr(o["DeviceLocator"]) + " " + SafeStr(o["BankLabel"])).Trim(),
                                Manufacturer = SafeStr(o["Manufacturer"]).Trim(),
                                PartNumber = SafeStr(o["PartNumber"]).Trim(),
                                FormFactor = ffName,
                                MemoryType = mType,
                                CapacityGB = capGb,
                                SpeedMTs = spd,
                                VoltageMv = SafeInt(o["ConfiguredVoltage"])
                            });
                        }
                    }
                }
            }
            catch { }

            s.Displays = CollectDisplays();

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
#if SYSPULSE_X64
            if (!_adlTried) { _adlTried = true; _adl.TryInit(); }
            if (!_igclTried) { _igclTried = true; _igcl.TryInit(); }
#endif
            GC.Collect();
            GC.WaitForPendingFinalizers();
            return s;
        }

        public static List<DisplayInfo> CollectDisplays()
        {
            var list = new List<DisplayInfo>();
            var wmiNames = new List<Tuple<string, string>>();
            try
            {
                using (var q = new ManagementObjectSearcher(@"root\wmi", "SELECT ManufacturerName, UserFriendlyName FROM WmiMonitorID"))
                using (var col = q.Get())
                {
                    foreach (ManagementObject o in col)
                    {
                        using (o)
                        {
                            Func<object, string> dec = obj =>
                            {
                                var arr = obj as ushort[];
                                if (arr == null) return "";
                                var chars = new List<char>();
                                foreach (ushort u in arr) { if (u == 0) break; chars.Add((char)u); }
                                return new string(chars.ToArray()).Trim();
                            };
                            wmiNames.Add(Tuple.Create(dec(o["ManufacturerName"]), dec(o["UserFriendlyName"])));
                        }
                    }
                }
            }
            catch { }

            var basics = NativeWin32.EnumerateDisplaysBasic();
            for (int i = 0; i < basics.Count; i++)
            {
                var b = basics[i];
                string mfg = i < wmiNames.Count ? wmiNames[i].Item1 : "";
                string fn = i < wmiNames.Count ? wmiNames[i].Item2 : "";
                list.Add(new DisplayInfo
                {
                    DeviceName = b.Item1,
                    Manufacturer = mfg,
                    FriendlyName = string.IsNullOrEmpty(fn) ? "Built-in / Standard Display" : fn,
                    Width = b.Item2,
                    Height = b.Item3,
                    RefreshHz = b.Item4,
                    BitsPerPel = b.Item5,
                    ScalingPct = b.Item6
                });
            }
            return list;
        }

        public TelemetrySnapshot Poll(bool includePing, bool includeProcesses, bool includeFps = false, string fpsTarget = "Auto (Fullscreen)")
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
                    double wh90 = t.BatFullWh * 0.90;
                    if (t.BatWatts > 0 && wh90 > t.BatRemWh) t.BatEta90Hours = (wh90 - t.BatRemWh) / t.BatWatts;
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
                t.MemCommitLimitGB = Math.Round((pi.CommitLimit.ToInt64() * page) / (1024.0 * 1024.0 * 1024.0), 2);
                t.MemCachedGB = Math.Round((pi.SystemCache.ToInt64() * page) / (1024.0 * 1024.0 * 1024.0), 2);
                t.MemPagedPoolGB = Math.Round((pi.KernelPaged.ToInt64() * page) / (1024.0 * 1024.0 * 1024.0), 2);
                t.MemNonPagedPoolGB = Math.Round((pi.KernelNonpaged.ToInt64() * page) / (1024.0 * 1024.0 * 1024.0), 2);
                t.HandleCount = pi.HandleCount;
                t.ThreadCount = pi.ThreadCount;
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
                        string role;
                        if (!_coreRoleMap.TryGetValue(i, out role)) role = "Core";
                        t.Cores.Add(new CoreSample
                        {
                            Id = "0," + i,
                            Role = role,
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

                    // Overlay NVML metrics (NVIDIA Core Temp, Clocks, Fan, Power W, Exact VRAM - x64 & N1X ARM64)
                    if (!_nvmlTried) { _nvmlTried = true; _nvml.TryInit(); }
                    var nvmlList = _nvml.Poll();
                    foreach (var nv in nvmlList)
                    {
                        var target = gpuMap.Values.FirstOrDefault(g =>
                            g.Name.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            (g.IsDedicated && (string.Equals(g.Name, nv.Name, StringComparison.OrdinalIgnoreCase) || g.Name.IndexOf(nv.Name, StringComparison.OrdinalIgnoreCase) >= 0)));
                        if (target == null)
                        {
                            target = new GpuLiveSnapshot { Name = nv.Name, IsDedicated = true, TotalVramMB = nv.VramTotalMB };
                            gpuMap["nvml_" + nv.Name] = target;
                        }
                        target.HasNvml = true;
                        target.VendorSource = "NVML";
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
#if SYSPULSE_X64
                    // Overlay AMD Radeon ADL2 metrics (strictly x64)
                    if (!_adlTried) { _adlTried = true; _adl.TryInit(); }
                    foreach (var am in _adl.Poll())
                    {
                        var target = gpuMap.Values.FirstOrDefault(g => !g.HasNvml && (g.Name.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0 || g.Name.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0));
                        if (target != null)
                        {
                            target.HasNvml = true;
                            target.VendorSource = "AMD ADL";
                            if (am.TempC > 0) target.TempC = am.TempC;
                            if (am.CoreMHz > 0) target.CoreMHz = am.CoreMHz;
                            if (am.MemMHz > 0) target.MemMHz = am.MemMHz;
                            if (am.FanPct >= 0) target.FanPct = am.FanPct;
                            if (am.PowerW > 0) target.PowerW = am.PowerW;
                        }
                    }
                    // Overlay Intel Arc / Core IGCL metrics (strictly x64)
                    if (!_igclTried) { _igclTried = true; _igcl.TryInit(); }
                    var ig = _igcl.PollFirst();
                    if (ig != null)
                    {
                        var target = gpuMap.Values.FirstOrDefault(g => !g.HasNvml && g.Name.IndexOf("Intel", StringComparison.OrdinalIgnoreCase) >= 0);
                        if (target != null)
                        {
                            target.HasNvml = true;
                            target.VendorSource = "Intel IGCL";
                            if (ig.TempC > 0) target.TempC = ig.TempC;
                            if (ig.PowerW > 0) target.PowerW = ig.PowerW;
                        }
                    }
#endif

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
                    .Where(n => n.OperationalStatus == OperationalStatus.Up
                        && n.NetworkInterfaceType != NetworkInterfaceType.Loopback
                        && n.Description.IndexOf("Hyper-V", StringComparison.OrdinalIgnoreCase) < 0
                        && n.Name.IndexOf("vEthernet", StringComparison.OrdinalIgnoreCase) < 0)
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
                    .ThenByDescending(n => n.Description.IndexOf("RNDIS", StringComparison.OrdinalIgnoreCase) >= 0 || n.Description.IndexOf("USB", StringComparison.OrdinalIgnoreCase) >= 0)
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
                        t.ActiveAdapterName = ni.Description;
                        t.ActiveLinkSpeedMbps = ni.Speed > 0 ? Math.Round(ni.Speed / 1000000.0, 1) : 0;
                        bool isUsb = ni.Description.IndexOf("RNDIS", StringComparison.OrdinalIgnoreCase) >= 0
                            || ni.Description.IndexOf("USB", StringComparison.OrdinalIgnoreCase) >= 0
                            || ni.Description.IndexOf("Android", StringComparison.OrdinalIgnoreCase) >= 0
                            || ni.Description.IndexOf("Mobile", StringComparison.OrdinalIgnoreCase) >= 0
                            || ni.Description.IndexOf("Apple", StringComparison.OrdinalIgnoreCase) >= 0;
                        if (t.Wifi.Connected && ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
                            t.ActiveConnectionKind = "Wi-Fi";
                        else if (isUsb)
                            t.ActiveConnectionKind = "USB Tethering";
                        else if (t.Wifi.Connected)
                            t.ActiveConnectionKind = "Wi-Fi";
                        else
                            t.ActiveConnectionKind = "Ethernet";
                        break;
                    }
                }
                if (t.ActiveConnectionKind == "Offline" && t.Wifi.Connected) t.ActiveConnectionKind = "Wi-Fi";

                if (includePing && (t.GatewayIp != "--" || t.LocalIp != "--"))
                {
                    using (var ping = new Ping())
                    {
                        if (t.GatewayIp != "--")
                        {
                            var reply = ping.Send(t.GatewayIp, 350);
                            if (reply != null && reply.Status == IPStatus.Success) { t.PingMs = reply.RoundtripTime; t.PingTarget = "GW"; }
                        }
                        if (!t.PingMs.HasValue)
                        {
                            // Fallback for carrier/USB RNDIS phone tethering gateways that drop local ICMP echo
                            var reply2 = ping.Send("1.1.1.1", 500);
                            if (reply2 != null && reply2.Status == IPStatus.Success) { t.PingMs = reply2.RoundtripTime; t.PingTarget = "1.1.1.1"; }
                        }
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

                    var connsByPid = new Dictionary<int, int>();
                    var tcpBytesByPid = new Dictionary<int, ulong>();
                    NativeWin32.PollTcpByPid(IsAdmin, connsByPid, tcpBytesByPid, _tcpEstatsEnabled);

                    DateTime pNow = DateTime.Now;
                    double elapsedMs = _prevProcTime != DateTime.MinValue ? Math.Max(100.0, (pNow - _prevProcTime).TotalMilliseconds) : 0;
                    double elapsedSec = elapsedMs / 1000.0;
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

                                double cpuPct = 0, diskMBs = 0, netKBps = 0;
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

                                    NativeWin32.IO_COUNTERS ioc;
                                    if (NativeWin32.GetProcessIoCounters(p.Handle, out ioc))
                                    {
                                        ulong curIo = ioc.ReadTransferCount + ioc.WriteTransferCount;
                                        ulong prevIo;
                                        if (elapsedSec > 0.1 && _prevProcIo.TryGetValue(pid, out prevIo) && curIo >= prevIo)
                                            diskMBs = Math.Round((curIo - prevIo) / (elapsedSec * 1024.0 * 1024.0), 2);
                                        _prevProcIo[pid] = curIo;
                                    }
                                }
                                catch { }

                                int tcpC;
                                connsByPid.TryGetValue(pid, out tcpC);
                                if (IsAdmin)
                                {
                                    ulong curTcp;
                                    if (tcpBytesByPid.TryGetValue(pid, out curTcp))
                                    {
                                        ulong prevTcp;
                                        if (elapsedSec > 0.1 && _prevProcTcpBytes.TryGetValue(pid, out prevTcp) && curTcp >= prevTcp)
                                            netKBps = Math.Round((curTcp - prevTcp) / (elapsedSec * 1024.0), 1);
                                        _prevProcTcpBytes[pid] = curTcp;
                                    }
                                }

                                double ramMb;
                                if (!wsPrivByPid.TryGetValue(pid, out ramMb))
                                {
                                    try { ramMb = Math.Round(p.WorkingSet64 / (1024.0 * 1024.0), 1); }
                                    catch { ramMb = 0; }
                                }
                                int gpuPct;
                                gpuByPid.TryGetValue(pid, out gpuPct);
                                t.Processes.Add(new ProcessSample { Pid = pid, Name = pname, CpuPct = cpuPct, RamMB = ramMb, GpuPct = gpuPct, DiskMBs = diskMBs, NetKBps = netKBps, TcpConns = tcpC });
                            }
                            catch { }
                        }
                    }
                    _prevProcTime = pNow;
                }
                catch { }
            }

            sw.Stop();
#if SYSPULSE_ARM64
            if (includeFps)
            {
                if (!IsAdmin)
                {
                    t.FpsNeedsAdmin = true;
                    t.FpsTargetApp = string.IsNullOrEmpty(fpsTarget) ? "Auto (Fullscreen)" : fpsTarget;
                }
                else
                {
                    if (!_fpsMonitor.EnsureStarted())
                    {
                        t.FpsEtwError = _fpsMonitor.LastError;
                    }
                    HashSet<int> pids;
                    string resolved;
                    t.FpsActiveTarget = NativeWin32.ResolveFpsTarget(fpsTarget, out pids, out resolved);
                    t.FpsTargetApp = resolved;
                    if (t.FpsActiveTarget && _fpsMonitor.IsRunning)
                    {
                        double fps, fms;
                        _fpsMonitor.SampleFps(pids, out fps, out fms);
                        t.TargetFps = fps;
                        t.TargetFrameMs = fms;
                    }
                    _fpsMonitor.WriteDiagFile(string.IsNullOrEmpty(resolved) ? fpsTarget : resolved, pids != null ? pids.Count : 0, t.TargetFps);
                }
            }
#endif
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

        static string DecodeRamType(int smbiosType, int memType, int speedMTs, int formFactor)
        {
            switch (smbiosType)
            {
                case 20: return "DDR";
                case 21: return "DDR2";
                case 24: return "DDR3";
                case 26: return "DDR4";
                case 27: return "LPDDR";
                case 28: return "LPDDR2";
                case 29: return "LPDDR3";
                case 30: return speedMTs >= 3733 ? "LPDDR4X" : "LPDDR4";
                case 34: return "DDR5";
                case 35: return speedMTs >= 7467 ? "LPDDR5X" : "LPDDR5";
            }
            if (memType == 24) return "DDR3";
            if (memType == 26) return "DDR4";
            if (memType == 34) return "DDR5";
            if (speedMTs >= 7467) return "LPDDR5X";
            if (speedMTs >= 6000 && formFactor == 24) return "LPDDR5";
            if (speedMTs >= 4800) return "DDR5";
            if (speedMTs >= 2133 && speedMTs <= 3600) return "DDR4";
            if (speedMTs >= 800 && speedMTs <= 2132) return "DDR3";
            return "";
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

    #region Studio OSD Overlay Window
#if SYSPULSE_ARM64
    public class OsdOverlayWindow : Window
    {
        readonly Border _rootCard;
        readonly StackPanel _itemsHost;
        readonly Action<double, double> _onMoved;
        readonly Action<string> _onQuickAction;
        AppSettings _cfg;

        public OsdOverlayWindow(AppSettings cfg, Action<double, double> onMoved, Action<string> onQuickAction)
        {
            _cfg = cfg;
            _onMoved = onMoved;
            _onQuickAction = onQuickAction;

            Title = "SysPulse OSD";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;

            _itemsHost = new StackPanel();
            _rootCard = new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 8, 12, 8),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.SizeAll,
                Child = _itemsHost
            };
            Content = _rootCard;

            SourceInitialized += (s, e) =>
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                NativeWin32.ApplyOsdWindowStyles(hwnd, _cfg != null && _cfg.OsdClickThrough);
            };

            MouseLeftButtonDown += (s, e) =>
            {
                if (_cfg != null && _cfg.OsdClickThrough) return;
                try
                {
                    DragMove();
                    if (_onMoved != null) _onMoved(Left, Top);
                }
                catch { }
            };

            var cm = new ContextMenu();
            var mLock = new MenuItem { Header = "Toggle Click-Through Lock (Ctrl+Shift+L)" };
            mLock.Click += (s, e) => { if (_onQuickAction != null) _onQuickAction("lock"); };
            var mLay = new MenuItem { Header = "Switch Horizontal / Vertical" };
            mLay.Click += (s, e) => { if (_onQuickAction != null) _onQuickAction("layout"); };
            var mHide = new MenuItem { Header = "Hide OSD (Ctrl+Shift+O)" };
            mHide.Click += (s, e) => { if (_onQuickAction != null) _onQuickAction("hide"); };
            cm.Items.Add(mLock);
            cm.Items.Add(mLay);
            cm.Items.Add(new Separator());
            cm.Items.Add(mHide);
            _rootCard.ContextMenu = cm;

            SizeChanged += (s, e) => SnapToCornerIfPreset();
        }

        public void ApplyConfigAndTelemetry(AppSettings cfg, TelemetrySnapshot t, SystemSummary sum)
        {
            _cfg = cfg;
            byte alpha = (byte)Math.Max(45, Math.Min(255, (int)Math.Round(cfg.OsdOpacity * 255.0)));
            var bg = Color.FromArgb(alpha, 11, 15, 25);
            _rootCard.Background = new SolidColorBrush(bg);
            var accBrush = SysPulseWindow.BrushHex(cfg.OsdAccentHex);
            _rootCard.BorderBrush = cfg.OsdShowBorder ? accBrush : Brushes.Transparent;
            _rootCard.BorderThickness = new Thickness(cfg.OsdShowBorder ? 1 : 0);
            _rootCard.Cursor = cfg.OsdClickThrough ? Cursors.Arrow : Cursors.SizeAll;

            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero) NativeWin32.ApplyOsdWindowStyles(hwnd, cfg.OsdClickThrough);

            SysPulseWindow.PopulateOsdItems(_itemsHost, cfg, t, sum);
            SnapToCornerIfPreset();
        }

        public void SnapToCornerIfPreset()
        {
            if (_cfg == null) return;
            var wa = SystemParameters.WorkArea;
            double w = ActualWidth > 10 ? ActualWidth : 280;
            double h = ActualHeight > 10 ? ActualHeight : 38;
            const double pad = 16;
            if (_cfg.OsdPosition == "Custom" && _cfg.OsdLeft >= wa.Left - 50 && _cfg.OsdTop >= wa.Top - 50 && _cfg.OsdLeft <= wa.Right - 40 && _cfg.OsdTop <= wa.Bottom - 20)
            {
                Left = _cfg.OsdLeft;
                Top = _cfg.OsdTop;
            }
            else if (_cfg.OsdPosition == "TopLeft") { Left = wa.Left + pad; Top = wa.Top + pad; }
            else if (_cfg.OsdPosition == "BottomLeft") { Left = wa.Left + pad; Top = Math.Max(wa.Top + pad, wa.Bottom - h - pad); }
            else if (_cfg.OsdPosition == "BottomRight") { Left = Math.Max(wa.Left + pad, wa.Right - w - pad); Top = Math.Max(wa.Top + pad, wa.Bottom - h - pad); }
            else { Left = Math.Max(wa.Left + pad, wa.Right - w - pad); Top = wa.Top + pad; }
        }
    }
#endif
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
        bool _procSortDesc = true;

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
        Canvas _chartBatTrend, _chartSsdTrend;
        WrapPanel _summaryWrap;

        // v1.3.0 New Tabs & Interactive Controls
        readonly string _chargeSessPath;
        readonly string _sleepLogPath;
        readonly string _benchPath;
        List<ChargeSessionEntry> _chargeSessions = new List<ChargeSessionEntry>();
        ChargeSessionEntry _activeCharge;
        double _activeChargeWattSum = 0;
        int _activeChargeSamples = 0;
        DateTime _activeChargeStart = DateTime.MinValue;
        List<SleepEventEntry> _sleepEvents = new List<SleepEventEntry>();
        DateTime _sleepStartTime = DateTime.MinValue;
        int _sleepStartPct = -1;
        List<BenchmarkEntry> _benchmarks = new List<BenchmarkEntry>();

        TextBox _txtProcSearch;
        string _procFilter = "";
        int _selectedProcPid = 0;
        string _selectedProcName = "";
        Button _btnAdminNet, _btnEndTask, _btnOpenLoc, _btnProcInfo;

        TextBlock _memUsedBox, _memCommitBox, _memCacheBox, _memPagedBox, _memNonPagedBox, _memHandlesBox;
        ColumnDefinition _colMemInUse, _colMemCache, _colMemKernel, _colMemFree;
        WrapPanel _ramModulesWrap, _displaysWrap;

        StackPanel _powerModesRow, _chargeSessHost, _sleepLogHost;
        TextBlock _txtLastWake;

        // Compact Sidebar / Half-Window Layout
        ColumnDefinition _sidebarCol;
        Border _sidebarBorder;
        StackPanel _brandText, _sidebarFootCard;
        Border _sidebarLogoBox;
        Grid _brandRow;
        Button _btnSidebarToggle;
        bool _sidebarCompact = false;
        bool _sidebarUserToggled = false;
        UniformGrid _ovKpiGrid, _netDiagGrid;

        // Internet Speed Test (Cloudflare HTTPS)
        Button _btnSpeedTest;
        ComboBox _cmbSpeedProfile;
        ProgressBar _speedBar;
        TextBlock _stStatus, _stPing, _stJitter, _stDown, _stUp;
        StackPanel _speedHistHost;
        CancellationTokenSource _speedCts;
        readonly List<string> _speedHistory = new List<string>();

        StackPanel _startupHost;
#if SYSPULSE_ARM64
        OsdOverlayWindow _osdWindow;
        StackPanel _osdPreviewHost;
        Border _osdPreviewCard;
        Button _btnOsdToggle, _btnOsdClickThrough, _btnOsdHoriz, _btnOsdVert;
        Slider _sldOsdOpacity, _sldOsdFont;
        TextBlock _lblOsdOpacity, _lblOsdFont, _lblOsdPosStatus;
        readonly Dictionary<string, Button> _osdPosBtns = new Dictionary<string, Button>();
        readonly Dictionary<string, Border> _osdAccentSwatches = new Dictionary<string, Border>();
        ComboBox _cmbOsdFpsTarget;
        Button _btnOsdFpsElevate;
        TextBlock _txtOsdEtwStatus;
#endif
        Button _btnRunBench;
        ProgressBar _benchBar;
        TextBlock _benchStatus, _benchCpuScore, _benchMemScore, _benchThermal, _benchClock;
        StackPanel _benchHistHost;
        CancellationTokenSource _benchCts;
        double _benchPeakTemp;
        int _benchPeakMHz;

        public SysPulseWindow()
        {
            _baseDir = AppDomain.CurrentDomain.BaseDirectory;
            _dataDir = System.IO.Path.Combine(_baseDir, "data");
            _exportsDir = System.IO.Path.Combine(_baseDir, "exports");
            _settingsPath = System.IO.Path.Combine(_dataDir, "settings.json");
            _historyPath = System.IO.Path.Combine(_dataDir, "history.json");
            _chargeSessPath = System.IO.Path.Combine(_dataDir, "charge_sessions.json");
            _sleepLogPath = System.IO.Path.Combine(_dataDir, "sleep_log.json");
            _benchPath = System.IO.Path.Combine(_dataDir, "benchmarks.json");
            Directory.CreateDirectory(_dataDir);
            Directory.CreateDirectory(_exportsDir);
            LoadSettings();
            LoadHealthHistory();
            _chargeSessions = LoadJsonList<ChargeSessionEntry>(_chargeSessPath, 50);
            _sleepEvents = LoadJsonList<SleepEventEntry>(_sleepLogPath, 30);
            _benchmarks = LoadJsonList<BenchmarkEntry>(_benchPath, 30);

            Title = "SysPulse — Modern Hardware & Sensor Monitor";
            Width = 1280;
            Height = 840;
            MinWidth = 540;
            MinHeight = 520;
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
            SizeChanged += (s, e) => ApplyResponsiveLayout();

            SourceInitialized += (s, e) =>
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                int dark = 1;
                NativeWin32.DwmSetWindowAttribute(hwnd, NativeWin32.DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
                var src = HwndSource.FromHwnd(hwnd);
                if (src != null) src.AddHook(WndProcHook);
#if SYSPULSE_ARM64
                NativeWin32.RegisterHotKey(hwnd, 9001, 0x0002u | 0x0004u, 0x4Fu); // Ctrl+Shift+O
                NativeWin32.RegisterHotKey(hwnd, 9002, 0x0002u | 0x0004u, 0x4Cu); // Ctrl+Shift+L
#endif
            };

            SystemEvents.PowerModeChanged += OnSystemPowerModeChanged;

            Loaded += async (s, e) =>
            {
                SelectTab("Overview");
                await Task.Run(() => _collector.LoadSummary());
                ApplySummary(_collector.Summary);
                await RefreshOnceAsync();
#if SYSPULSE_ARM64
                if (_settings.OsdEnabled) SetOsdEnabled(true);
#endif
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
                SystemEvents.PowerModeChanged -= OnSystemPowerModeChanged;
#if SYSPULSE_ARM64
                try
                {
                    var hwnd = new WindowInteropHelper(this).Handle;
                    if (hwnd != IntPtr.Zero)
                    {
                        NativeWin32.UnregisterHotKey(hwnd, 9001);
                        NativeWin32.UnregisterHotKey(hwnd, 9002);
                    }
                }
                catch { }
                if (_osdWindow != null) { try { _osdWindow.Close(); } catch { } _osdWindow = null; }
#endif
                if (_benchCts != null) _benchCts.Cancel();
                FinalizeActiveChargeSession();
                _timer.Stop();
                SaveSettings();
                _collector.Dispose();
                if (_trayIcon != null) { _trayIcon.Visible = false; _trayIcon.Dispose(); }
            };
        }

        List<T> LoadJsonList<T>(string path, int maxItems)
        {
            try
            {
                if (IsSafeLocalFile(path))
                {
                    using (var fs = File.OpenRead(path))
                    {
                        var ser = new DataContractJsonSerializer(typeof(List<T>));
                        var list = ser.ReadObject(fs) as List<T>;
                        if (list != null) return list.Take(maxItems).ToList();
                    }
                }
            }
            catch { }
            return new List<T>();
        }

        void SaveJsonList<T>(string path, List<T> list)
        {
            try
            {
                string tmp = path + ".tmp";
                using (var fs = File.Create(tmp))
                {
                    var ser = new DataContractJsonSerializer(typeof(List<T>));
                    ser.WriteObject(fs, list);
                }
                if (File.Exists(path)) File.Replace(tmp, path, null);
                else File.Move(tmp, path);
            }
            catch { }
        }

        void OnSystemPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Suspend)
            {
                _sleepStartTime = DateTime.Now;
                _sleepStartPct = _latest != null ? _latest.BatPct : -1;
            }
            else if (e.Mode == PowerModes.Resume && _sleepStartTime != DateTime.MinValue)
            {
                var wakeTime = DateTime.Now;
                double mins = Math.Max(0.1, (wakeTime - _sleepStartTime).TotalMinutes);
                int startPct = _sleepStartPct;
                DateTime startT = _sleepStartTime;
                _sleepStartTime = DateTime.MinValue;
                Task.Run(() =>
                {
                    string wakeSrc = NativeWin32.RunLastWakeOnce();
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        int endPct = _latest != null ? _latest.BatPct : startPct;
                        double loss = Math.Max(0, startPct >= 0 && endPct >= 0 ? (startPct - endPct) : 0);
                        double rate = mins >= 1.0 ? Math.Round(loss / (mins / 60.0), 2) : 0;
                        _sleepEvents.Add(new SleepEventEntry
                        {
                            SleepTime = startT.ToString("yyyy-MM-dd HH:mm"),
                            WakeTime = wakeTime.ToString("HH:mm"),
                            StartPct = startPct,
                            EndPct = endPct,
                            DurationMin = Math.Round(mins, 1),
                            DrainPctPerHr = rate,
                            WakeSource = wakeSrc
                        });
                        if (_sleepEvents.Count > 30) _sleepEvents.RemoveAt(0);
                        SaveJsonList(_sleepLogPath, _sleepEvents);
                        if (_txtLastWake != null) _txtLastWake.Text = "Last Wake: " + wakeSrc;
                    }));
                });
            }
        }

        void UpdateChargeSessionTracking(TelemetrySnapshot t)
        {
            if (_collector.Summary != null && !_collector.Summary.HasBattery) return;
            if (t.BatState == "CHARGING")
            {
                if (_activeCharge == null)
                {
                    _activeChargeStart = DateTime.Now;
                    _activeChargeWattSum = t.BatWatts;
                    _activeChargeSamples = 1;
                    _activeCharge = new ChargeSessionEntry
                    {
                        StartTime = _activeChargeStart.ToString("MM-dd HH:mm"),
                        EndTime = "Active",
                        StartPct = t.BatPct,
                        EndPct = t.BatPct,
                        PeakWatts = t.BatWatts,
                        AvgWatts = t.BatWatts,
                        DurationMin = 0
                    };
                }
                else
                {
                    _activeChargeWattSum += t.BatWatts;
                    _activeChargeSamples++;
                    _activeCharge.EndPct = t.BatPct;
                    if (t.BatWatts > _activeCharge.PeakWatts) _activeCharge.PeakWatts = t.BatWatts;
                    _activeCharge.AvgWatts = Math.Round(_activeChargeWattSum / Math.Max(1, _activeChargeSamples), 2);
                    _activeCharge.DurationMin = (int)Math.Max(0, Math.Round((DateTime.Now - _activeChargeStart).TotalMinutes));
                }
            }
            else if (_activeCharge != null)
            {
                FinalizeActiveChargeSession();
            }
        }

        void FinalizeActiveChargeSession()
        {
            if (_activeCharge == null) return;
            _activeCharge.EndTime = DateTime.Now.ToString("HH:mm");
            if (_activeCharge.DurationMin >= 1 || _activeCharge.PeakWatts > 1.0)
            {
                _chargeSessions.Add(_activeCharge);
                if (_chargeSessions.Count > 50) _chargeSessions.RemoveAt(0);
                SaveJsonList(_chargeSessPath, _chargeSessions);
            }
            _activeCharge = null;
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
#if SYSPULSE_ARM64
            menu.Items.Add("Toggle Studio OSD (Ctrl+Shift+O)", null, (s, e) => SetOsdEnabled(!_settings.OsdEnabled));
#endif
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

            if (_settings.OsdConfigVersion < 1)
            {
                _settings.OsdConfigVersion = 1;
                _settings.OsdLayout = "Horizontal";
                _settings.OsdPosition = "TopRight";
                _settings.OsdOpacity = 0.88;
                _settings.OsdFontSize = 12.5;
                _settings.OsdAccentHex = "#38BDF8";
                _settings.OsdShowBorder = true;
                _settings.OsdShowCpu = true;
                _settings.OsdShowGpu = true;
                _settings.OsdShowNpu = true;
                _settings.OsdShowTemp = true;
                _settings.OsdShowRam = true;
                _settings.OsdShowPower = true;
            }
            if (_settings.OsdLayout != "Horizontal" && _settings.OsdLayout != "Vertical") _settings.OsdLayout = "Horizontal";
            if (_settings.OsdPosition != "TopLeft" && _settings.OsdPosition != "TopRight" && _settings.OsdPosition != "BottomLeft" && _settings.OsdPosition != "BottomRight" && _settings.OsdPosition != "Custom")
                _settings.OsdPosition = "TopRight";
            if (double.IsNaN(_settings.OsdOpacity) || _settings.OsdOpacity < 0.25 || _settings.OsdOpacity > 1.0) _settings.OsdOpacity = 0.88;
            if (double.IsNaN(_settings.OsdFontSize) || _settings.OsdFontSize < 10.0 || _settings.OsdFontSize > 22.0) _settings.OsdFontSize = 12.5;
            if (string.IsNullOrEmpty(_settings.OsdAccentHex) || !_settings.OsdAccentHex.StartsWith("#") || _settings.OsdAccentHex.Length != 7) _settings.OsdAccentHex = "#38BDF8";
            if (string.IsNullOrWhiteSpace(_settings.OsdFpsTarget)) _settings.OsdFpsTarget = "Auto (Fullscreen)";
        }

        IntPtr WndProcHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
#if SYSPULSE_ARM64
            if (msg == 0x0312 /* WM_HOTKEY */)
            {
                int id = wParam.ToInt32();
                if (id == 9001) { SetOsdEnabled(!_settings.OsdEnabled); handled = true; }
                else if (id == 9002) { SetOsdClickThrough(!_settings.OsdClickThrough); handled = true; }
            }
#endif
            if (msg == 0x020E /* WM_MOUSEHWHEEL — Precision Touchpad 2-finger left/right swipe */)
            {
                int tilt = (short)((wParam.ToInt64() >> 16) & 0xFFFF);
                if (tilt != 0)
                {
                    var hit = Mouse.DirectlyOver as DependencyObject;
                    while (hit != null)
                    {
                        var sv = hit as ScrollViewer;
                        if (sv != null && sv.ScrollableWidth > 0)
                        {
                            double target = Math.Max(0, Math.Min(sv.ScrollableWidth, sv.HorizontalOffset + (tilt * 0.6)));
                            sv.ScrollToHorizontalOffset(target);
                            handled = true;
                            break;
                        }
                        if (hit is Visual || hit is System.Windows.Media.Media3D.Visual3D)
                            hit = VisualTreeHelper.GetParent(hit);
                        else
                            hit = LogicalTreeHelper.GetParent(hit);
                    }
                }
            }
            return IntPtr.Zero;
        }

#if SYSPULSE_ARM64
        void SetOsdEnabled(bool enabled)
        {
            _settings.OsdEnabled = enabled;
            SaveSettings();
            if (enabled)
            {
                if (_osdWindow == null)
                {
                    _osdWindow = new OsdOverlayWindow(_settings,
                        (lx, ty) =>
                        {
                            _settings.OsdLeft = lx;
                            _settings.OsdTop = ty;
                            _settings.OsdPosition = "Custom";
                            SaveSettings();
                            UpdateOsdControlsState();
                        },
                        act =>
                        {
                            if (act == "lock") SetOsdClickThrough(!_settings.OsdClickThrough);
                            else if (act == "layout")
                            {
                                _settings.OsdLayout = _settings.OsdLayout == "Horizontal" ? "Vertical" : "Horizontal";
                                SaveSettings(); RefreshOsd(); UpdateOsdControlsState();
                            }
                            else if (act == "hide") SetOsdEnabled(false);
                        });
                }
                RefreshOsd();
                _osdWindow.Show();
                _osdWindow.SnapToCornerIfPreset();
            }
            else if (_osdWindow != null)
            {
                _osdWindow.Hide();
            }
            UpdateOsdControlsState();
        }

        void SetOsdClickThrough(bool locked)
        {
            _settings.OsdClickThrough = locked;
            SaveSettings();
            RefreshOsd();
            UpdateOsdControlsState();
            ShowToast(locked ? "OSD Click-Through Locked (press Ctrl+Shift+L to unlock)" : "OSD Unlocked — drag anywhere to move");
        }

        void RefreshOsd()
        {
            if (_osdWindow != null && _settings.OsdEnabled)
                _osdWindow.ApplyConfigAndTelemetry(_settings, _latest, _collector.Summary);
            if (_osdPreviewCard != null && _osdPreviewHost != null)
            {
                byte alpha = (byte)Math.Max(45, Math.Min(255, (int)Math.Round(_settings.OsdOpacity * 255.0)));
                _osdPreviewCard.Background = new SolidColorBrush(Color.FromArgb(alpha, 11, 15, 25));
                _osdPreviewCard.BorderBrush = _settings.OsdShowBorder ? BrushHex(_settings.OsdAccentHex) : BorderCard;
                PopulateOsdItems(_osdPreviewHost, _settings, _latest, _collector.Summary);
            }
            if (_txtOsdEtwStatus != null)
            {
                if (!_collector.IsAdmin)
                    _txtOsdEtwStatus.Text = "ETW Status: Administrator required (click Elevate for Live FPS)";
                else
                    _txtOsdEtwStatus.Text = _collector.FpsEtwDiag;
            }
        }

        public static void PopulateOsdItems(StackPanel host, AppSettings cfg, TelemetrySnapshot t, SystemSummary sum)
        {
            if (host == null || cfg == null) return;
            host.Children.Clear();
            bool horiz = cfg.OsdLayout == "Horizontal";
            host.Orientation = horiz ? Orientation.Horizontal : Orientation.Vertical;

            var entries = new List<Tuple<string, string, Brush>>();
            Brush acc = BrushHex(cfg.OsdAccentHex);

            if (cfg.OsdShowCpu)
                entries.Add(Tuple.Create("CPU", t != null ? string.Format(CultureInfo.InvariantCulture, "{0}% • {1} MHz", t.CpuLoadPct, t.CpuFreqMHz) : "24% • 3400 MHz", acc));
            if (cfg.OsdShowFps)
            {
                string fVal;
                Brush fCol = AccGreen;
                if (t == null) fVal = "120.0 (Auto Fullscreen)";
                else if (t.FpsNeedsAdmin) { fVal = "Admin Req"; fCol = AccAmber; }
                else if (t.FpsEtwError != 0) { fVal = string.Format("ETW Err {0}", t.FpsEtwError); fCol = AccRed; }
                else if (!t.FpsActiveTarget)
                {
                    if (cfg.OsdFpsTarget == "Auto (Fullscreen)" || string.IsNullOrEmpty(cfg.OsdFpsTarget))
                        fVal = "Idle (No Fullscreen)";
                    else if (cfg.OsdFpsTarget == "Auto (Foreground App)")
                        fVal = "Idle (Desktop)";
                    else
                        fVal = string.Format("Not Running ({0})", cfg.OsdFpsTarget);
                    fCol = TextMuted;
                }
                else if (t.TargetFps > 0)
                {
                    fVal = string.Format(CultureInfo.InvariantCulture, "{0:0.0} ({1:0.0} ms • {2})", t.TargetFps, t.TargetFrameMs, t.FpsTargetApp);
                }
                else
                {
                    fVal = string.Format("0.0 ({0} idle)", t.FpsTargetApp);
                    fCol = TextMuted;
                }
                entries.Add(Tuple.Create("FPS", fVal, fCol));
            }
            if (cfg.OsdShowGpu)
            {
                var pg = (t != null && t.Gpus.Count > 0) ? t.Gpus[0] : null;
                string gVal = "--";
                if (t != null)
                {
                    if (pg != null && pg.HasNvml && pg.TempC > 0)
                        gVal = string.Format(CultureInfo.InvariantCulture, "{0}% • {1:0.0} °C • {2:0.0} W", pg.LoadPct, pg.TempC, pg.PowerW);
                    else
                        gVal = string.Format(CultureInfo.InvariantCulture, "{0}% • {1} MB", t.GpuLoadPct, (pg != null && pg.TotalVramMB > 256) ? pg.DedicatedUsedMB : t.GpuSharedMB);
                }
                else gVal = "12% • 512 MB";
                entries.Add(Tuple.Create("GPU", gVal, AccPurple));
            }
            if (cfg.OsdShowNpu && (sum == null || sum.Npus.Count > 0))
                entries.Add(Tuple.Create("NPU", t != null ? string.Format(CultureInfo.InvariantCulture, "{0}% • {1} MB", t.NpuLoadPct, t.NpuSharedMB) : "0% • 450 MB", AccCyan));
            if (cfg.OsdShowTemp)
                entries.Add(Tuple.Create(cfg.OsdCompact ? "TMP" : "TEMP", t != null ? (t.TempMaxC.ToString("0.0", CultureInfo.InvariantCulture) + " °C") : "46.0 °C", (t != null && t.TempMaxC > 75) ? AccRed : AccAmber));
            if (cfg.OsdShowRam)
                entries.Add(Tuple.Create("RAM", t != null ? string.Format(CultureInfo.InvariantCulture, "{0:0.00} GB ({1:0.#}%)", t.MemUsedGB, t.MemUsedPct) : "8.40 GB (52%)", AccCyan));
            if (cfg.OsdShowPower)
            {
                bool hasBat = sum == null || sum.HasBattery;
                string pVal = "--";
                Brush pCol = AccGreen;
                if (t != null)
                {
                    if (hasBat)
                    {
                        string sign = t.BatState == "CHARGING" ? "+" : (t.BatState == "DISCHARGING" ? "-" : "");
                        pVal = string.Format(CultureInfo.InvariantCulture, "{0}{1:0.00} W ({2}%)", sign, t.BatWatts, t.BatPct);
                        pCol = t.BatState == "CHARGING" ? AccGreen : (t.BatState == "DISCHARGING" ? AccAmber : AccBlue);
                    }
                    else
                    {
                        pVal = t.GpuTotalPowerW > 0 ? string.Format(CultureInfo.InvariantCulture, "GPU {0:0.00} W", t.GpuTotalPowerW) : t.PowerMode;
                    }
                }
                else pVal = "-4.08 W (85%)";
                entries.Add(Tuple.Create(cfg.OsdCompact ? "PWR" : "POWER", pVal, pCol));
            }
            if (cfg.OsdShowSsd)
            {
                var d0 = t != null ? t.DrivesSmart.FirstOrDefault(x => x.HasSmart) : null;
                entries.Add(Tuple.Create("SSD", d0 != null ? string.Format(CultureInfo.InvariantCulture, "{0:0.0} °C ({1}%)", d0.TempC, d0.HealthPct) : "38.0 °C (96%)", AccBlue));
            }
            if (cfg.OsdShowNet)
                entries.Add(Tuple.Create("NET", t != null ? string.Format(CultureInfo.InvariantCulture, "↓{0:0.0} ↑{1:0.0} Mbps", t.NetDownMbps, t.NetUpMbps) : "↓42.1 ↑8.5 Mbps", AccGreen));
            if (cfg.OsdShowTime)
                entries.Add(Tuple.Create("TIME", DateTime.Now.ToString("HH:mm:ss"), TextMuted));

            if (entries.Count == 0)
            {
                host.Children.Add(new TextBlock { Text = "Select at least one OSD metric below", FontSize = cfg.OsdFontSize, Foreground = TextMuted });
                return;
            }

            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = horiz ? new Thickness(0, 0, i < entries.Count - 1 ? 14 : 0, 0) : new Thickness(0, 0, 0, i < entries.Count - 1 ? 4 : 0) };
                row.Children.Add(new TextBlock { Text = e.Item1 + " ", FontSize = Math.Max(9.5, cfg.OsdFontSize - 1.5), FontWeight = FontWeights.Bold, Foreground = TextMuted, VerticalAlignment = VerticalAlignment.Center });
                row.Children.Add(new TextBlock { Text = e.Item2, FontSize = cfg.OsdFontSize, FontWeight = FontWeights.SemiBold, FontFamily = FontUi, Foreground = e.Item3, VerticalAlignment = VerticalAlignment.Center });
                host.Children.Add(row);
            }
        }
#endif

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
            // Always start with floating OSD overlay off when app launches/restarts
            _settings.OsdEnabled = false;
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
            var btn = new Button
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
            var tpl = new ControlTemplate(typeof(Button));
            var bdr = new FrameworkElementFactory(typeof(Border), "bd");
            bdr.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            bdr.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            bdr.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding("BorderThickness") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            bdr.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
            bdr.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bdr.AppendChild(cp);
            tpl.VisualTree = bdr;

            var tDis = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            tDis.Setters.Add(new Setter(UIElement.OpacityProperty, 0.38));
            tDis.Setters.Add(new Setter(Control.ForegroundProperty, TextMuted));
            tDis.Setters.Add(new Setter(Control.BackgroundProperty, BgInner));
            tpl.Triggers.Add(tDis);

            var tHov = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            tHov.Setters.Add(new Setter(Border.BorderBrushProperty, AccBlue, "bd"));
            tpl.Triggers.Add(tHov);

            btn.Template = tpl;
            return btn;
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
            _sidebarCol = new ColumnDefinition { Width = new GridLength(220) };
            root.ColumnDefinitions.Add(_sidebarCol);
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _sidebarBorder = new Border { Background = BgSidebar, BorderBrush = BorderCard, BorderThickness = new Thickness(0, 0, 1, 0), Padding = new Thickness(12, 16, 12, 14) };
            var sideGrid = new Grid();
            sideGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            sideGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            sideGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            _brandRow = new Grid { Margin = new Thickness(2, 0, 0, 14) };
            _brandRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _brandRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _brandRow.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _brandRow.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var brandPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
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

            _sidebarLogoBox = new Border
            {
                Width = 34, Height = 34, CornerRadius = new CornerRadius(9),
                Background = BgInner,
                BorderBrush = AccBlue,
                BorderThickness = new Thickness(1.2),
                Margin = new Thickness(0, 0, 10, 0),
                Child = logoCanvas
            };
            _brandText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _brandText.Children.Add(new TextBlock { Text = "SysPulse", FontSize = 16.5, FontWeight = FontWeights.Bold });
            _brandText.Children.Add(new TextBlock { Text = "Hardware & Sensors", FontSize = 10.5, Foreground = TextMuted });
            brandPanel.Children.Add(_sidebarLogoBox);
            brandPanel.Children.Add(_brandText);
            Grid.SetRow(brandPanel, 0);
            Grid.SetColumn(brandPanel, 0);
            _brandRow.Children.Add(brandPanel);

            _btnSidebarToggle = new Button
            {
                Content = "☰",
                ToolTip = "Toggle Compact Icon Sidebar",
                Width = 28, Height = 28,
                FontSize = 13,
                Background = Brushes.Transparent,
                BorderBrush = BorderCard,
                BorderThickness = new Thickness(1),
                Foreground = TextMuted,
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            _btnSidebarToggle.Click += (s, e) => { _sidebarUserToggled = true; SetSidebarCompact(!_sidebarCompact); };
            Grid.SetRow(_btnSidebarToggle, 0);
            Grid.SetColumn(_btnSidebarToggle, 1);
            _brandRow.Children.Add(_btnSidebarToggle);

            Grid.SetRow(_brandRow, 0);
            sideGrid.Children.Add(_brandRow);

            var navItems = new[]
            {
                Tuple.Create("Overview", "⌂"),
                Tuple.Create("All Sensors", "≡"),
                Tuple.Create("CPU, GPU & NPU", "▦"),
                Tuple.Create("Memory & Display", "▤"),
                Tuple.Create("Processes", "⚙"),
                Tuple.Create("Battery & Power", "⚡"),
                Tuple.Create("Storage & SSD", "▣"),
                Tuple.Create("Network & Wi-Fi", "◉"),
                Tuple.Create("Startup Apps", "↻"),
                Tuple.Create("Benchmark", "⏱"),
                Tuple.Create("Alerts & Logs", "⚠"),
#if SYSPULSE_ARM64
                Tuple.Create("OSD", "◩"),
#endif
                Tuple.Create("System Summary", "ℹ")
            };

            var navStack = new StackPanel { Margin = new Thickness(0, 2, 0, 0) };
            foreach (var ni in navItems)
            {
                string tabName = ni.Item1;
                string glyph = ni.Item2;
                var btn = new Button
                {
                    Content = glyph + "   " + tabName,
                    Tag = glyph,
                    ToolTip = tabName,
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    Padding = new Thickness(10, 6, 10, 6),
                    Margin = new Thickness(0, 0, 0, 2),
                    FontSize = 12,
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

            _sidebarFootCard = new StackPanel();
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
            _sidebarFootCard.Children.Add(footCard);
            Grid.SetRow(_sidebarFootCard, 2);
            sideGrid.Children.Add(_sidebarFootCard);

            _sidebarBorder.Child = sideGrid;
            Grid.SetColumn(_sidebarBorder, 0);
            root.Children.Add(_sidebarBorder);

            var mainGrid = new Grid();
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var topBar = new Border { Background = BrushHex("#0D1322"), BorderBrush = BorderCard, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(14, 9, 14, 9) };
            var topStack = new StackPanel();
            var hwRow = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            hwRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hwRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _txtTopHardware = new TextBlock { Text = "Detecting hardware...", FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            Grid.SetColumn(_txtTopHardware, 0);
            var pmBadge = MakeBadge("Balanced", AccCyan, "#0D303A", out _txtPowerModeBadge);
            pmBadge.Margin = new Thickness(10, 0, 0, 0);
            Grid.SetColumn(pmBadge, 1);
            hwRow.Children.Add(_txtTopHardware);
            hwRow.Children.Add(pmBadge);
            _txtToast = new TextBlock { Text = "", FontSize = 11, Foreground = AccGreen, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 2, 0, 0) };
            topStack.Children.Add(hwRow);

            var topControls = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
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

            topStack.Children.Add(topControls);
            topStack.Children.Add(_txtToast);
            topBar.Child = topStack;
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
#if SYSPULSE_ARM64
            _tabPanels["OSD"] = BuildOsdTab();
#endif
            _tabPanels["CPU, GPU & NPU"] = BuildCpuTab();
            _tabPanels["Memory & Display"] = BuildMemoryDisplayTab();
            _tabPanels["Processes"] = BuildProcessesTab();
            _tabPanels["Battery & Power"] = BuildPowerTab();
            _tabPanels["Storage & SSD"] = BuildStorageTab();
            _tabPanels["Network & Wi-Fi"] = BuildNetworkTab();
            _tabPanels["Startup Apps"] = BuildStartupTab();
            _tabPanels["Benchmark"] = BuildBenchmarkTab();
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
            if (tabName == "Startup Apps") RenderStartupApps();
            if (tabName == "Benchmark") RenderBenchmarkHistory();
#if SYSPULSE_ARM64
            if (tabName == "OSD") { RefreshOsd(); UpdateOsdControlsState(); }
#endif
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
            _ovKpiGrid = kpiGrid;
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
            pinHdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            pinHdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var pinLbl = new TextBlock { Text = "Pinned Favorite Sensors (pin/unpin in All Sensors)", FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = TextMuted, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 8, 0) };
            Grid.SetColumn(pinLbl, 0);
            pinHdr.Children.Add(pinLbl);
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
            Grid.SetColumn(_ovNpuChipBorder, 1);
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
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var titleStack = new StackPanel { Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            titleStack.Children.Add(new TextBlock { Text = "All Sensors (HWiNFO View)", FontSize = 15, FontWeight = FontWeights.SemiBold });
            titleStack.Children.Add(new TextBlock { Text = "Click ☆ to pin to Overview  •  Click any sensor name to open full live graph", FontSize = 11.5, Foreground = TextMuted, TextWrapping = TextWrapping.Wrap });
            Grid.SetColumn(titleStack, 0);
            hdr.Children.Add(titleStack);
            _txtSensorSearch = new TextBox { Width = 200, Height = 28, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Background = BgInner, Foreground = TextPrimary, CaretBrush = AccCyan, BorderBrush = BorderCard, Padding = new Thickness(8, 4, 8, 4) };
            _txtSensorSearch.TextChanged += (s, e) => RenderSensorList();
            Grid.SetColumn(_txtSensorSearch, 1);
            hdr.Children.Add(_txtSensorSearch);
            st.Children.Add(hdr);

            var sensorTable = new StackPanel { MinWidth = 680 };
            var colHdr = MakeSensorRowGrid(true);
            colHdr.Children.Add(MakeCell("PIN", 0, TextMuted, true));
            colHdr.Children.Add(MakeCell("SENSOR", 1, TextMuted, true));
            colHdr.Children.Add(MakeCell("CURRENT", 2, TextMuted, true));
            colHdr.Children.Add(MakeCell("MINIMUM", 3, TextMuted, true));
            colHdr.Children.Add(MakeCell("MAXIMUM", 4, TextMuted, true));
            colHdr.Children.Add(MakeCell("AVERAGE", 5, TextMuted, true));
            colHdr.Children.Add(MakeCell("TREND", 6, TextMuted, true));
            sensorTable.Children.Add(new Border { BorderBrush = BorderCard, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 0, 0, 6), Child = colHdr });

            _sensorsListHost = new StackPanel();
            sensorTable.Children.Add(_sensorsListHost);
            st.Children.Add(new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = sensorTable });
            card.Child = st;
            return card;
        }

        FrameworkElement BuildCpuTab()
        {
            var root = new StackPanel();
            var cpuCard = MakeCard(16);
            var st = new StackPanel();
            var hdr = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var left = new StackPanel { Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            _cpuTitle = new TextBlock { Text = "Processor Cores", FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
            _cpuSub = new TextBlock { Text = "--", FontSize = 12, Foreground = TextMuted, TextWrapping = TextWrapping.Wrap };
            left.Children.Add(_cpuTitle);
            left.Children.Add(_cpuSub);
            Grid.SetColumn(left, 0);
            hdr.Children.Add(left);
            var b = MakeBadge("Total --%", AccBlue, "#102A43", out _cpuBadge);
            b.HorizontalAlignment = HorizontalAlignment.Right;
            b.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(b, 1);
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
            var hdr = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            hdr.Children.Add(new TextBlock { Text = "Top Resource Consumers", FontSize = 15, FontWeight = FontWeights.SemiBold });
            string netDesc = _collector.IsAdmin ? "Admin Net Mbps Active" : "TCP Conns (click Admin Net for Mbps)";
            hdr.Children.Add(new TextBlock { Text = "CPU %, Private RAM, GPU %, Disk MB/s & " + netDesc + "  •  Click any row to manage", FontSize = 11.5, Foreground = TextMuted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 8) });

            var rightCtrl = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            _btnGroupProcs = MakeToolbarBtn("Group by App");
            _btnGroupProcs.Margin = new Thickness(0, 0, 6, 0);
            _btnGroupProcs.Click += (s, e) => { _groupProcsByApp = !_groupProcsByApp; UpdateProcSortButtons(); if (_latest != null) RenderProcesses(_latest); };
            rightCtrl.Children.Add(_btnGroupProcs);

            _procSortBtns.Clear();
            foreach (var mode in new[] { "CPU", "RAM", "GPU", "Disk", "Net" })
            {
                string m = mode;
                var b = MakeToolbarBtn("Sort: " + m);
                b.Click += (s, e) =>
                {
                    if (_procSortMode == m) _procSortDesc = !_procSortDesc;
                    else { _procSortMode = m; _procSortDesc = true; }
                    UpdateProcSortButtons();
                    if (_latest != null) RenderProcesses(_latest);
                };
                _procSortBtns[m] = b;
                rightCtrl.Children.Add(b);
            }
            UpdateProcSortButtons();
            hdr.Children.Add(rightCtrl);
            st.Children.Add(hdr);

            // Interactive action bar + Search box (wraps cleanly at half-window width)
            var actBar = new WrapPanel { Margin = new Thickness(0, 0, 0, 10), VerticalAlignment = VerticalAlignment.Center };
            _btnEndTask = MakeToolbarBtn("End Task");
            _btnEndTask.Margin = new Thickness(0, 0, 6, 4);
            _btnEndTask.IsEnabled = false;
            _btnEndTask.Click += (s, e) => EndSelectedProcess();
            actBar.Children.Add(_btnEndTask);

            _btnOpenLoc = MakeToolbarBtn("Open Location");
            _btnOpenLoc.Margin = new Thickness(0, 0, 6, 4);
            _btnOpenLoc.IsEnabled = false;
            _btnOpenLoc.Click += (s, e) => OpenSelectedProcessLocation();
            actBar.Children.Add(_btnOpenLoc);

            _btnProcInfo = MakeToolbarBtn("Details");
            _btnProcInfo.Margin = new Thickness(0, 0, 6, 4);
            _btnProcInfo.IsEnabled = false;
            _btnProcInfo.Click += (s, e) => ShowSelectedProcessDetails();
            actBar.Children.Add(_btnProcInfo);

            _btnAdminNet = MakeToolbarBtn(_collector.IsAdmin ? "✓ Admin Net Active" : "🛡 Elevate for Net Mbps", !_collector.IsAdmin);
            _btnAdminNet.Margin = new Thickness(0, 0, 12, 4);
            if (_collector.IsAdmin) { _btnAdminNet.Background = BrushHex("#113823"); _btnAdminNet.BorderBrush = AccGreen; _btnAdminNet.Foreground = AccGreen; }
            _btnAdminNet.Click += (s, e) =>
            {
                if (_collector.IsAdmin) { ShowToast("Per-process TCP Net Mbps tracking is already active (Admin mode)."); return; }
                try
                {
                    var exe = Process.GetCurrentProcess().MainModule.FileName;
                    Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, Verb = "runas" });
                    _forceExit = true;
                    Close();
                }
                catch { ShowToast("Elevation canceled — continuing in standard zero-admin mode."); }
            };
            actBar.Children.Add(_btnAdminNet);

            var searchWrap = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 4) };
            searchWrap.Children.Add(new TextBlock { Text = "Search:", FontSize = 11.5, Foreground = TextMuted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
            _txtProcSearch = new TextBox { Width = 175, Height = 26, Background = BgInner, Foreground = TextPrimary, CaretBrush = AccCyan, BorderBrush = BorderCard, Padding = new Thickness(8, 3, 8, 3), VerticalContentAlignment = VerticalAlignment.Center };
            _txtProcSearch.TextChanged += (s, e) => { _procFilter = (_txtProcSearch.Text ?? "").Trim(); if (_latest != null) RenderProcesses(_latest); };
            searchWrap.Children.Add(_txtProcSearch);
            actBar.Children.Add(searchWrap);

            st.Children.Add(actBar);

            _procListHost = new StackPanel();
            st.Children.Add(new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = _procListHost });
            card.Child = st;
            return card;
        }

        FrameworkElement BuildMemoryDisplayTab()
        {
            var root = new StackPanel();

            // Live Memory Breakdown
            var memCard = MakeCard(16);
            memCard.Margin = new Thickness(0, 0, 0, 12);
            var mst = new StackPanel();
            mst.Children.Add(new TextBlock { Text = "Live Memory Architecture & Pools", FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10) });

            var mGrid = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, -10, 10) };
            mGrid.Children.Add(MakeIoBox("Physical In-Use", out _memUsedBox));
            mGrid.Children.Add(MakeIoBox("Committed / Limit", out _memCommitBox));
            mGrid.Children.Add(MakeIoBox("System Cache / Standby", out _memCacheBox));
            mGrid.Children.Add(MakeIoBox("Kernel Paged Pool", out _memPagedBox));
            mGrid.Children.Add(MakeIoBox("Kernel Non-Paged Pool", out _memNonPagedBox));
            mGrid.Children.Add(MakeIoBox("System Handles / Threads", out _memHandlesBox));
            mst.Children.Add(mGrid);

            var barGrid = new Grid { Height = 14, Background = BgWindow };
            _colMemInUse = new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) };
            _colMemCache = new ColumnDefinition { Width = new GridLength(0, GridUnitType.Star) };
            _colMemKernel = new ColumnDefinition { Width = new GridLength(0, GridUnitType.Star) };
            _colMemFree = new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) };
            barGrid.ColumnDefinitions.Add(_colMemInUse);
            barGrid.ColumnDefinitions.Add(_colMemCache);
            barGrid.ColumnDefinitions.Add(_colMemKernel);
            barGrid.ColumnDefinitions.Add(_colMemFree);

            var bUse = new Border { Background = AccCyan, ToolTip = "Active In-Use RAM" }; Grid.SetColumn(bUse, 0);
            var bCache = new Border { Background = AccBlue, ToolTip = "System Cache / Standby" }; Grid.SetColumn(bCache, 1);
            var bKern = new Border { Background = AccPurple, ToolTip = "Kernel Paged + Non-Paged Pools" }; Grid.SetColumn(bKern, 2);
            barGrid.Children.Add(bUse);
            barGrid.Children.Add(bCache);
            barGrid.Children.Add(bKern);
            mst.Children.Add(new Border { BorderBrush = BorderCard, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), ClipToBounds = true, Child = barGrid });
            mst.Children.Add(new TextBlock { Text = "Cyan: Active In-Use   •   Blue: System Cache   •   Purple: Kernel Pools   •   Dark: Free Available", FontSize = 11, Foreground = TextMuted, Margin = new Thickness(0, 6, 0, 0) });
            memCard.Child = mst;
            root.Children.Add(memCard);

            // Physical RAM Slots
            var slotsCard = MakeCard(16);
            slotsCard.Margin = new Thickness(0, 0, 0, 12);
            var sst = new StackPanel();
            sst.Children.Add(new TextBlock { Text = "Installed Physical RAM Modules / Channels", FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10) });
            _ramModulesWrap = new WrapPanel();
            sst.Children.Add(_ramModulesWrap);
            slotsCard.Child = sst;
            root.Children.Add(slotsCard);

            // Displays & Monitor EDID
            var dispCard = MakeCard(16);
            var dst = new StackPanel();
            var dhdr = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            dhdr.Children.Add(new TextBlock { Text = "Connected Displays & Panel Info", FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            var btnRefDisp = MakeToolbarBtn("Refresh Displays");
            btnRefDisp.HorizontalAlignment = HorizontalAlignment.Right;
            btnRefDisp.Click += async (s, e) =>
            {
                var dlist = await Task.Run(() => TelemetryCollector.CollectDisplays());
                if (_collector.Summary != null) _collector.Summary.Displays = dlist;
                RenderDisplaysWrap();
                ShowToast("Display list refreshed (" + dlist.Count + " detected)");
            };
            dhdr.Children.Add(btnRefDisp);
            dst.Children.Add(dhdr);
            _displaysWrap = new WrapPanel();
            dst.Children.Add(_displaysWrap);
            dispCard.Child = dst;
            root.Children.Add(dispCard);

            return root;
        }

#if SYSPULSE_ARM64
        FrameworkElement BuildOsdTab()
        {
            var root = new StackPanel();

            // 1. Master Toggle + Hotkey Bar + Live Preview
            var hero = MakeCard(16);
            hero.Margin = new Thickness(0, 0, 0, 12);
            var hst = new StackPanel();
            var hdr = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var left = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
            left.Children.Add(new TextBlock { Text = "Studio On-Screen Display (OSD)", FontSize = 15, FontWeight = FontWeights.SemiBold });
            left.Children.Add(new TextBlock { Text = "Always-on-top translucent HUD overlay • Global Hotkeys: Ctrl+Shift+O (Show/Hide) • Ctrl+Shift+L (Click-Through)", FontSize = 11.5, Foreground = TextMuted });
            Grid.SetColumn(left, 0);
            hdr.Children.Add(left);

            var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _btnOsdToggle = MakeToolbarBtn("Enable OSD Overlay", true);
            _btnOsdToggle.Margin = new Thickness(0, 0, 0, 0);
            _btnOsdToggle.Click += (s, e) => SetOsdEnabled(!_settings.OsdEnabled);
            btns.Children.Add(_btnOsdToggle);

            _btnOsdClickThrough = MakeToolbarBtn("Click-Through: OFF");
            _btnOsdClickThrough.Click += (s, e) => SetOsdClickThrough(!_settings.OsdClickThrough);
            btns.Children.Add(_btnOsdClickThrough);

            var btnResetPos = MakeToolbarBtn("Reset Position");
            btnResetPos.Click += (s, e) =>
            {
                _settings.OsdPosition = "TopRight";
                _settings.OsdLeft = -1; _settings.OsdTop = -1;
                SaveSettings(); RefreshOsd(); UpdateOsdControlsState();
                ShowToast("OSD snapped back to Top-Right.");
            };
            btns.Children.Add(btnResetPos);
            Grid.SetColumn(btns, 1);
            hdr.Children.Add(btns);
            hst.Children.Add(hdr);

            // Live Preview Stage
            var stage = new Border
            {
                Background = BgInner,
                BorderBrush = BorderCard,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(16),
                MinHeight = 76
            };
            var stageSt = new StackPanel();
            stageSt.Children.Add(new TextBlock { Text = "LIVE OSD PREVIEW (drag the real overlay anywhere on screen when unlocked)", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = TextMuted, Margin = new Thickness(0, 0, 0, 10) });
            _osdPreviewHost = new StackPanel();
            _osdPreviewCard = new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 8, 12, 8),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Left,
                Child = _osdPreviewHost
            };
            stageSt.Children.Add(_osdPreviewCard);
            stage.Child = stageSt;
            hst.Children.Add(stage);
            hero.Child = hst;
            root.Children.Add(hero);

            // 2. Layout, Position, Sliders & Accent Swatches
            var cfgCard = MakeCard(16);
            cfgCard.Margin = new Thickness(0, 0, 0, 12);
            var cst = new StackPanel();
            cst.Children.Add(new TextBlock { Text = "Appearance, Layout & Position", FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 12) });

            var row1 = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, 0, 12) };
            // Left: Layout + Corners
            var colL = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
            colL.Children.Add(new TextBlock { Text = "HUD ORIENTATION", FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = TextMuted, Margin = new Thickness(0, 0, 0, 6) });
            var layRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
            _btnOsdHoriz = MakeToolbarBtn("Horizontal Bar");
            _btnOsdHoriz.Margin = new Thickness(0, 0, 0, 0);
            _btnOsdHoriz.Click += (s, e) => { _settings.OsdLayout = "Horizontal"; SaveSettings(); RefreshOsd(); UpdateOsdControlsState(); };
            _btnOsdVert = MakeToolbarBtn("Vertical HUD");
            _btnOsdVert.Click += (s, e) => { _settings.OsdLayout = "Vertical"; SaveSettings(); RefreshOsd(); UpdateOsdControlsState(); };
            layRow.Children.Add(_btnOsdHoriz);
            layRow.Children.Add(_btnOsdVert);
            colL.Children.Add(layRow);

            colL.Children.Add(new TextBlock { Text = "SCREEN CORNER SNAP", FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = TextMuted, Margin = new Thickness(0, 0, 0, 6) });
            var posRow = new WrapPanel();
            _osdPosBtns.Clear();
            foreach (var p in new[] { Tuple.Create("TopLeft", "Top Left"), Tuple.Create("TopRight", "Top Right"), Tuple.Create("BottomLeft", "Bottom Left"), Tuple.Create("BottomRight", "Bottom Right") })
            {
                string capKey = p.Item1;
                var pb = MakeToolbarBtn(p.Item2);
                pb.Margin = new Thickness(0, 0, 6, 6);
                pb.Click += (s, e) => { _settings.OsdPosition = capKey; SaveSettings(); RefreshOsd(); UpdateOsdControlsState(); };
                _osdPosBtns[capKey] = pb;
                posRow.Children.Add(pb);
            }
            colL.Children.Add(posRow);
            _lblOsdPosStatus = new TextBlock { Text = "", FontSize = 11, Foreground = TextMuted, Margin = new Thickness(0, 2, 0, 0) };
            colL.Children.Add(_lblOsdPosStatus);
            row1.Children.Add(colL);

            // Right: Opacity, Font Size, Theme & Borders
            var colR = new StackPanel { Margin = new Thickness(12, 0, 0, 0) };
            var opHdr = new Grid();
            opHdr.Children.Add(new TextBlock { Text = "BACKGROUND OPACITY", FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = TextMuted });
            _lblOsdOpacity = new TextBlock { Text = "88%", FontSize = 11, FontFamily = FontMono, Foreground = AccCyan, HorizontalAlignment = HorizontalAlignment.Right };
            opHdr.Children.Add(_lblOsdOpacity);
            colR.Children.Add(opHdr);
            _sldOsdOpacity = new Slider { Minimum = 0.25, Maximum = 1.0, Value = _settings.OsdOpacity, TickFrequency = 0.05, Margin = new Thickness(0, 4, 0, 10) };
            _sldOsdOpacity.ValueChanged += (s, e) =>
            {
                _settings.OsdOpacity = Math.Round(_sldOsdOpacity.Value, 2);
                if (_lblOsdOpacity != null) _lblOsdOpacity.Text = Math.Round(_settings.OsdOpacity * 100) + "%";
                SaveSettings(); RefreshOsd();
            };
            colR.Children.Add(_sldOsdOpacity);

            var fHdr = new Grid();
            fHdr.Children.Add(new TextBlock { Text = "HUD FONT SIZE", FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = TextMuted });
            _lblOsdFont = new TextBlock { Text = "12.5 px", FontSize = 11, FontFamily = FontMono, Foreground = AccCyan, HorizontalAlignment = HorizontalAlignment.Right };
            fHdr.Children.Add(_lblOsdFont);
            colR.Children.Add(fHdr);
            _sldOsdFont = new Slider { Minimum = 10.0, Maximum = 22.0, Value = _settings.OsdFontSize, TickFrequency = 0.5, IsSnapToTickEnabled = true, Margin = new Thickness(0, 4, 0, 10) };
            _sldOsdFont.ValueChanged += (s, e) =>
            {
                _settings.OsdFontSize = _sldOsdFont.Value;
                if (_lblOsdFont != null) _lblOsdFont.Text = _settings.OsdFontSize.ToString("0.0") + " px";
                SaveSettings(); RefreshOsd();
            };
            colR.Children.Add(_sldOsdFont);

            colR.Children.Add(new TextBlock { Text = "ACCENT COLOR & STYLE", FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = TextMuted, Margin = new Thickness(0, 0, 0, 6) });
            var swRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            _osdAccentSwatches.Clear();
            foreach (var hex in new[] { "#38BDF8", "#4ADE80", "#A78BFA", "#FBBF24", "#F8FAFC" })
            {
                string capHex = hex;
                var sw = new Border
                {
                    Width = 22, Height = 22, CornerRadius = new CornerRadius(11),
                    Background = BrushHex(capHex), BorderThickness = new Thickness(2),
                    BorderBrush = Brushes.Transparent, Margin = new Thickness(0, 0, 8, 0),
                    Cursor = Cursors.Hand
                };
                sw.MouseLeftButtonUp += (s, e) => { _settings.OsdAccentHex = capHex; SaveSettings(); RefreshOsd(); UpdateOsdControlsState(); };
                _osdAccentSwatches[capHex] = sw;
                swRow.Children.Add(sw);
            }
            var chkBorder = new CheckBox { Content = "Border", IsChecked = _settings.OsdShowBorder, Foreground = TextPrimary, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 10, 0) };
            chkBorder.Checked += (s, e) => { _settings.OsdShowBorder = true; SaveSettings(); RefreshOsd(); };
            chkBorder.Unchecked += (s, e) => { _settings.OsdShowBorder = false; SaveSettings(); RefreshOsd(); };
            var chkCompact = new CheckBox { Content = "Compact", IsChecked = _settings.OsdCompact, Foreground = TextPrimary, VerticalAlignment = VerticalAlignment.Center };
            chkCompact.Checked += (s, e) => { _settings.OsdCompact = true; SaveSettings(); RefreshOsd(); };
            chkCompact.Unchecked += (s, e) => { _settings.OsdCompact = false; SaveSettings(); RefreshOsd(); };
            swRow.Children.Add(chkBorder);
            swRow.Children.Add(chkCompact);
            colR.Children.Add(swRow);
            row1.Children.Add(colR);

            cst.Children.Add(row1);
            cfgCard.Child = cst;
            root.Children.Add(cfgCard);

            // 3. Per-Metric Selection Checkboxes
            var metCard = MakeCard(16);
            var mst = new StackPanel();
            mst.Children.Add(new TextBlock { Text = "Displayed Telemetry Metrics", FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
            mst.Children.Add(new TextBlock { Text = "Choose which live hardware sensors appear on your floating OSD overlay", FontSize = 12, Foreground = TextMuted, Margin = new Thickness(0, 0, 0, 12) });

            var metGrid = new UniformGrid { Columns = 3 };
            Action<string, bool, Action<bool>> addMetric = (lbl, val, setter) =>
            {
                var cb = new CheckBox { Content = lbl, IsChecked = val, Foreground = TextPrimary, FontSize = 12.5, Margin = new Thickness(0, 0, 10, 10) };
                cb.Checked += (s, e) => { setter(true); SaveSettings(); RefreshOsd(); };
                cb.Unchecked += (s, e) => { setter(false); SaveSettings(); RefreshOsd(); };
                metGrid.Children.Add(cb);
            };
            addMetric("CPU Utilization & Clock", _settings.OsdShowCpu, v => _settings.OsdShowCpu = v);
            addMetric("App FPS (Fullscreen / Chosen)", _settings.OsdShowFps, v => { _settings.OsdShowFps = v; UpdateOsdControlsState(); });
            addMetric("GPU Load (+ Temp / Watts)", _settings.OsdShowGpu, v => _settings.OsdShowGpu = v);
            addMetric("NPU AI Compute & Memory", _settings.OsdShowNpu, v => _settings.OsdShowNpu = v);
            addMetric("Peak ACPI Thermal (°C)", _settings.OsdShowTemp, v => _settings.OsdShowTemp = v);
            addMetric("RAM Used (GB & %)", _settings.OsdShowRam, v => _settings.OsdShowRam = v);
            addMetric("Battery Power / dGPU Watts", _settings.OsdShowPower, v => _settings.OsdShowPower = v);
            addMetric("SSD Temp & Health %", _settings.OsdShowSsd, v => _settings.OsdShowSsd = v);
            addMetric("Network Speed (Down / Up)", _settings.OsdShowNet, v => _settings.OsdShowNet = v);
            addMetric("System Clock (HH:mm:ss)", _settings.OsdShowTime, v => _settings.OsdShowTime = v);
            mst.Children.Add(metGrid);

            // FPS Target Selector Bar
            var fpsBar = new Border { Background = BgInner, BorderBrush = BorderCard, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(12), Margin = new Thickness(0, 6, 0, 0) };
            var fpsGrid = new Grid();
            fpsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            fpsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var fLeft = new StackPanel();
            fLeft.Children.Add(new TextBlock { Text = "FPS TARGET APP (DXGI / D3D9 / DxgKrnl Present ETW)", FontSize = 11, FontWeight = FontWeights.Bold, Foreground = TextMuted });
            fLeft.Children.Add(new TextBlock { Text = "Tracks fullscreen apps by default, foreground windowed apps, or a specific app", FontSize = 11.5, Foreground = TextMuted, Margin = new Thickness(0, 2, 0, 0) });
            _txtOsdEtwStatus = new TextBlock { Text = "ETW Ready", FontSize = 11, Foreground = AccBlue, Margin = new Thickness(0, 4, 0, 0) };
            fLeft.Children.Add(_txtOsdEtwStatus);
            Grid.SetColumn(fLeft, 0);
            fpsGrid.Children.Add(fLeft);

            var fRight = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _cmbOsdFpsTarget = new ComboBox { Width = 200, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            _cmbOsdFpsTarget.SelectionChanged += (s, e) =>
            {
                string sel = _cmbOsdFpsTarget.SelectedItem as string;
                if (!string.IsNullOrEmpty(sel)) { _settings.OsdFpsTarget = sel; SaveSettings(); RefreshOsd(); }
            };
            PopulateFpsAppChoices();
            fRight.Children.Add(_cmbOsdFpsTarget);

            var btnRefApps = MakeToolbarBtn("Refresh Apps");
            btnRefApps.Click += (s, e) => { PopulateFpsAppChoices(); ShowToast("Running apps list refreshed."); };
            fRight.Children.Add(btnRefApps);

            _btnOsdFpsElevate = MakeToolbarBtn(_collector.IsAdmin ? "✓ Admin ETW FPS Active" : "🛡 Elevate for Live FPS", !_collector.IsAdmin);
            if (_collector.IsAdmin) { _btnOsdFpsElevate.Background = BrushHex("#113823"); _btnOsdFpsElevate.BorderBrush = AccGreen; _btnOsdFpsElevate.Foreground = AccGreen; }
            _btnOsdFpsElevate.Click += (s, e) =>
            {
                if (_collector.IsAdmin) { ShowToast("Admin DXGI/D3D9 ETW FPS monitoring is already active."); return; }
                try
                {
                    var exe = Process.GetCurrentProcess().MainModule.FileName;
                    Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, Verb = "runas" });
                    _forceExit = true;
                    Close();
                }
                catch { ShowToast("Elevation canceled — FPS tracking requires Administrator privileges."); }
            };
            fRight.Children.Add(_btnOsdFpsElevate);
            Grid.SetColumn(fRight, 1);
            fpsGrid.Children.Add(fRight);
            fpsBar.Child = fpsGrid;
            mst.Children.Add(fpsBar);

            metCard.Child = mst;
            root.Children.Add(metCard);

            UpdateOsdControlsState();
            return root;
        }

        void PopulateFpsAppChoices()
        {
            if (_cmbOsdFpsTarget == null) return;
            string cur = string.IsNullOrWhiteSpace(_settings.OsdFpsTarget) ? "Auto (Fullscreen)" : _settings.OsdFpsTarget;
            _cmbOsdFpsTarget.Items.Clear();
            _cmbOsdFpsTarget.Items.Add("Auto (Fullscreen)");
            _cmbOsdFpsTarget.Items.Add("Auto (Foreground App)");
            var apps = NativeWin32.GetActiveAppNames();
            foreach (var a in apps) _cmbOsdFpsTarget.Items.Add(a);
            if (cur != "Auto (Fullscreen)" && cur != "Auto (Foreground App)" && !apps.Any(a => string.Equals(a, cur, StringComparison.OrdinalIgnoreCase)))
                _cmbOsdFpsTarget.Items.Add(cur);
            _cmbOsdFpsTarget.SelectedItem = cur;
            if (_cmbOsdFpsTarget.SelectedIndex < 0) _cmbOsdFpsTarget.SelectedIndex = 0;
        }

        void UpdateOsdControlsState()
        {
            if (_btnOsdToggle == null) return;
            _btnOsdToggle.Content = _settings.OsdEnabled ? "✓ OSD Active (Hide)" : "Enable OSD Overlay";
            _btnOsdToggle.Background = _settings.OsdEnabled ? BrushHex("#113823") : BrushHex("#123552");
            _btnOsdToggle.BorderBrush = _settings.OsdEnabled ? AccGreen : AccBlue;
            _btnOsdToggle.Foreground = _settings.OsdEnabled ? AccGreen : BrushHex("#BAE6FD");

            if (_btnOsdClickThrough != null)
            {
                _btnOsdClickThrough.Content = _settings.OsdClickThrough ? "Click-Through: LOCKED" : "Click-Through: OFF";
                _btnOsdClickThrough.Background = _settings.OsdClickThrough ? BrushHex("#3B2B0B") : BrushHex("#1B253B");
                _btnOsdClickThrough.BorderBrush = _settings.OsdClickThrough ? AccAmber : BorderCard;
                _btnOsdClickThrough.Foreground = _settings.OsdClickThrough ? AccAmber : TextPrimary;
            }
            Action<Button, bool> styleBtn = (b, act) =>
            {
                if (b == null) return;
                b.Background = act ? BrushHex("#0E4A73") : BrushHex("#1B253B");
                b.BorderBrush = act ? AccBlue : BorderCard;
                b.Foreground = act ? BrushHex("#E0F2FE") : TextMuted;
            };
            styleBtn(_btnOsdHoriz, _settings.OsdLayout == "Horizontal");
            styleBtn(_btnOsdVert, _settings.OsdLayout == "Vertical");
            foreach (var kv in _osdPosBtns) styleBtn(kv.Value, _settings.OsdPosition == kv.Key);
            foreach (var kv in _osdAccentSwatches)
                kv.Value.BorderBrush = string.Equals(kv.Key, _settings.OsdAccentHex, StringComparison.OrdinalIgnoreCase) ? TextPrimary : Brushes.Transparent;

            if (_lblOsdOpacity != null) _lblOsdOpacity.Text = Math.Round(_settings.OsdOpacity * 100) + "%";
            if (_lblOsdFont != null) _lblOsdFont.Text = _settings.OsdFontSize.ToString("0.0") + " px";
            if (_lblOsdPosStatus != null)
                _lblOsdPosStatus.Text = _settings.OsdPosition == "Custom"
                    ? string.Format("Position: Custom ({0:0}, {1:0}) — Dragged manually", _settings.OsdLeft, _settings.OsdTop)
                    : ("Position: Snap to " + _settings.OsdPosition);
        }
#endif

        FrameworkElement BuildStartupTab()
        {
            var card = MakeCard(16);
            var st = new StackPanel();
            var hdr = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            var left = new StackPanel();
            left.Children.Add(new TextBlock { Text = "Windows Startup Programs", FontSize = 15, FontWeight = FontWeights.SemiBold });
            left.Children.Add(new TextBlock { Text = "Entries configured in HKCU / HKLM Run keys and Windows Startup folders", FontSize = 12, Foreground = TextMuted });
            hdr.Children.Add(left);
            var btnRef = MakeToolbarBtn("Refresh Startup Apps", true);
            btnRef.HorizontalAlignment = HorizontalAlignment.Right;
            btnRef.VerticalAlignment = VerticalAlignment.Center;
            btnRef.Click += (s, e) => RenderStartupApps();
            hdr.Children.Add(btnRef);
            st.Children.Add(hdr);
            _startupHost = new StackPanel();
            st.Children.Add(_startupHost);
            card.Child = st;
            return card;
        }

        FrameworkElement BuildBenchmarkTab()
        {
            var root = new StackPanel();
            var hero = MakeCard(16);
            hero.Margin = new Thickness(0, 0, 0, 12);
            var hst = new StackPanel();
            var hdr = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var left = new StackPanel { Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            left.Children.Add(new TextBlock { Text = "Quick CPU & Memory Benchmark (15s Safe Stress)", FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            _benchStatus = new TextBlock { Text = "Tests multi-core integer/FP math & sequential RAM copy bandwidth while monitoring thermals.", FontSize = 12, Foreground = TextMuted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
            left.Children.Add(_benchStatus);
            Grid.SetColumn(left, 0);
            hdr.Children.Add(left);

            _btnRunBench = MakeToolbarBtn("Run 15s Benchmark", true);
            _btnRunBench.HorizontalAlignment = HorizontalAlignment.Right;
            _btnRunBench.VerticalAlignment = VerticalAlignment.Center;
            _btnRunBench.Click += async (s, e) => await ToggleBenchmarkAsync();
            Grid.SetColumn(_btnRunBench, 1);
            hdr.Children.Add(_btnRunBench);
            hst.Children.Add(hdr);

            _benchBar = new ProgressBar { Height = 8, Minimum = 0, Maximum = 100, Value = 0, Foreground = AccCyan, Background = BgInner, BorderBrush = BorderCard, Margin = new Thickness(0, 0, 0, 12) };
            hst.Children.Add(_benchBar);

            var resGrid = new UniformGrid { Columns = 4 };
            resGrid.Children.Add(MakeIoBox("Multi-Core CPU Score", out _benchCpuScore));
            resGrid.Children.Add(MakeIoBox("Memory Copy Bandwidth", out _benchMemScore));
            resGrid.Children.Add(MakeIoBox("Peak Temp During Run", out _benchThermal));
            resGrid.Children.Add(MakeIoBox("Peak CPU Clock", out _benchClock));
            hst.Children.Add(resGrid);
            hero.Child = hst;
            root.Children.Add(hero);

            var bHist = MakeCard(16);
            var bhst = new StackPanel();
            bhst.Children.Add(new TextBlock { Text = "Saved Benchmark History (benchmarks.json)", FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
            _benchHistHost = new StackPanel();
            bhst.Children.Add(_benchHistHost);
            bHist.Child = bhst;
            root.Children.Add(bHist);
            return root;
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
            var chHdr = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            chHdr.Children.Add(new TextBlock { Text = "Live Wattage Timeline (W)", FontSize = 13.5, FontWeight = FontWeights.SemiBold });
            _pwPeakAvg = new TextBlock { Text = "Peak: -- W  •  Avg: -- W", FontSize = 11.5, Foreground = TextMuted, FontFamily = new FontFamily("Cascadia Code, Consolas"), Margin = new Thickness(0, 2, 0, 0) };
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

            // Power Mode Switcher
            var pmCard = MakeCard(14);
            pmCard.Margin = new Thickness(0, 12, 0, 12);
            var pmSt = new StackPanel();
            pmSt.Children.Add(new TextBlock { Text = "Windows Power Mode", FontSize = 14, FontWeight = FontWeights.SemiBold });
            pmSt.Children.Add(new TextBlock { Text = "Switch active Windows power overlay profile directly from SysPulse", FontSize = 11.5, Foreground = TextMuted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 8) });
            var pmWrap = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            _powerModesRow = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var pm in new[] { "Best Power Efficiency", "Balanced", "Best Performance" })
            {
                string capPm = pm;
                var pb = MakeToolbarBtn(pm);
                pb.Margin = new Thickness(0, 0, 6, 4);
                pb.Click += async (s, e) =>
                {
                    if (NativeWin32.SetPowerModeName(capPm))
                    {
                        ShowToast("Power Mode switched to: " + capPm);
                        await RefreshOnceAsync();
                    }
                    else ShowToast("Power Mode switch not supported by current power plan.");
                };
                _powerModesRow.Children.Add(pb);
            }
            pmWrap.Children.Add(_powerModesRow);
            pmSt.Children.Add(new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = pmWrap });
            pmCard.Child = pmSt;
            root.Children.Add(pmCard);

            // Charging Sessions + Sleep/Wake Drain Logs
            var logsRow = new Grid();
            logsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            logsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            logsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var csCard = MakeCard(14);
            var csSt = new StackPanel();
            csSt.Children.Add(new TextBlock { Text = "USB-C / AC Charging Sessions", FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
            _chargeSessHost = new StackPanel();
            csSt.Children.Add(new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = _chargeSessHost });
            csCard.Child = csSt;
            Grid.SetColumn(csCard, 0);
            logsRow.Children.Add(csCard);

            var slCard = MakeCard(14);
            var slSt = new StackPanel();
            var slHdr = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            slHdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            slHdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var slTitle = new TextBlock { Text = "Sleep Drain & Last Wake", FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 8, 0) };
            Grid.SetColumn(slTitle, 0);
            slHdr.Children.Add(slTitle);
            var btnWake = MakeToolbarBtn("Check Last Wake");
            btnWake.HorizontalAlignment = HorizontalAlignment.Right;
            btnWake.Click += async (s, e) =>
            {
                _txtLastWake.Text = "Checking powercfg /lastwake...";
                string w = await Task.Run(() => NativeWin32.RunLastWakeOnce());
                _txtLastWake.Text = "Last Wake: " + w;
            };
            Grid.SetColumn(btnWake, 1);
            slHdr.Children.Add(btnWake);
            slSt.Children.Add(slHdr);
            _txtLastWake = new TextBlock { Text = "Last Wake: Click 'Check Last Wake' to query Windows", FontSize = 11.5, Foreground = AccCyan, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
            slSt.Children.Add(_txtLastWake);
            _sleepLogHost = new StackPanel();
            slSt.Children.Add(_sleepLogHost);
            slCard.Child = slSt;
            Grid.SetColumn(slCard, 2);
            logsRow.Children.Add(slCard);
            root.Children.Add(logsRow);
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

        void SetSidebarCompact(bool compact)
        {
            _sidebarCompact = compact;
            if (_sidebarCol != null) _sidebarCol.Width = new GridLength(compact ? 58 : 220);
            if (_sidebarBorder != null) _sidebarBorder.Padding = new Thickness(compact ? 7 : 12, 16, compact ? 7 : 12, 14);
            if (_brandText != null) _brandText.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            if (_sidebarLogoBox != null)
            {
                _sidebarLogoBox.Margin = compact ? new Thickness(0, 0, 0, 8) : new Thickness(0, 0, 10, 0);
                _sidebarLogoBox.HorizontalAlignment = HorizontalAlignment.Center;
            }
            if (_btnSidebarToggle != null)
            {
                _btnSidebarToggle.Content = compact ? "▸" : "☰";
                Grid.SetRow(_btnSidebarToggle, compact ? 1 : 0);
                Grid.SetColumn(_btnSidebarToggle, compact ? 0 : 1);
            }
            if (_brandRow != null && _brandRow.Children.Count > 0)
            {
                var bp = _brandRow.Children[0] as FrameworkElement;
                if (bp != null) bp.HorizontalAlignment = compact ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            }
            if (_sidebarFootCard != null) _sidebarFootCard.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            foreach (var kv in _navButtons)
            {
                string glyph = Convert.ToString(kv.Value.Tag);
                kv.Value.Content = compact ? glyph : (glyph + "   " + kv.Key);
                kv.Value.HorizontalContentAlignment = compact ? HorizontalAlignment.Center : HorizontalAlignment.Left;
                kv.Value.Padding = new Thickness(compact ? 4 : 10, 6, compact ? 4 : 10, 6);
                kv.Value.FontSize = compact ? 14 : 12;
            }
        }

        void ApplyResponsiveLayout()
        {
            bool narrow = ActualWidth > 0 && ActualWidth < 920;
            if (!_sidebarUserToggled && narrow != _sidebarCompact)
                SetSidebarCompact(narrow);
            if (_ovKpiGrid != null) _ovKpiGrid.Columns = narrow ? 2 : 5;
            if (_netDiagGrid != null) _netDiagGrid.Columns = narrow ? 2 : 4;
        }

        FrameworkElement BuildNetworkTab()
        {
            var root = new StackPanel();
            var wifiHero = MakeCard(16);
            wifiHero.Margin = new Thickness(0, 0, 0, 12);
            var st = new StackPanel();
            st.Children.Add(new TextBlock { Text = "Wi-Fi & Network Diagnostics", FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10) });
            var grid = new UniformGrid { Columns = 4 };
            _netDiagGrid = grid;
            grid.Children.Add(MakeIoBox("CONNECTION / SSID", out _wfSsid));
            grid.Children.Add(MakeIoBox("INTERFACE / BAND", out _wfBand));
            grid.Children.Add(MakeIoBox("LINK SPEED (RX / TX)", out _wfLink));
            grid.Children.Add(MakeIoBox("STATUS / SIGNAL", out _wfSignal));
            grid.Children.Add(MakeIoBox("LOCAL / GATEWAY IP", out _wfIp));
            grid.Children.Add(MakeIoBox("PING LATENCY", out _wfPing));
            grid.Children.Add(MakeIoBox("DOWNLOAD", out _wfDown));
            grid.Children.Add(MakeIoBox("UPLOAD", out _wfUp));
            _wfSsid.FontSize = 14; _wfSsid.TextTrimming = TextTrimming.CharacterEllipsis;
            _wfBand.FontSize = 14; _wfBand.TextTrimming = TextTrimming.CharacterEllipsis;
            _wfIp.FontSize = 13; _wfIp.TextWrapping = TextWrapping.Wrap;
            st.Children.Add(grid);
            wifiHero.Child = st;
            root.Children.Add(wifiHero);

            // Internet Speed Test (Cloudflare HTTPS)
            var stCard = MakeCard(16);
            stCard.Margin = new Thickness(0, 0, 0, 12);
            var sst = new StackPanel();
            var stHdr = new WrapPanel { Margin = new Thickness(0, 0, 0, 8), VerticalAlignment = VerticalAlignment.Center };
            stHdr.Children.Add(new TextBlock { Text = "Internet Speed Test (Cloudflare HTTPS)", FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 4) });
            _cmbSpeedProfile = new ComboBox { Width = 175, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 4) };
            _cmbSpeedProfile.Items.Add("Quick (10 MB / 2 MB)");
            _cmbSpeedProfile.Items.Add("Standard (25 MB / 5 MB)");
            _cmbSpeedProfile.SelectedIndex = 0;
            stHdr.Children.Add(_cmbSpeedProfile);
            _btnSpeedTest = MakeToolbarBtn("Run Speed Test", true);
            _btnSpeedTest.Margin = new Thickness(0, 0, 0, 4);
            _btnSpeedTest.Click += async (s, e) => await ToggleSpeedTestAsync();
            stHdr.Children.Add(_btnSpeedTest);
            sst.Children.Add(stHdr);

            _stStatus = new TextBlock { Text = "Measures Ping, Jitter, Download & Upload via speed.cloudflare.com.", FontSize = 11.5, Foreground = TextMuted, Margin = new Thickness(0, 0, 0, 6) };
            sst.Children.Add(_stStatus);
            _speedBar = new ProgressBar { Height = 7, Minimum = 0, Maximum = 100, Value = 0, Foreground = AccCyan, Background = BgInner, BorderBrush = BorderCard, Margin = new Thickness(0, 0, 0, 10) };
            sst.Children.Add(_speedBar);

            var stGrid = new UniformGrid { Columns = 4 };
            stGrid.Children.Add(MakeIoBox("PING", out _stPing));
            stGrid.Children.Add(MakeIoBox("JITTER", out _stJitter));
            stGrid.Children.Add(MakeIoBox("DOWNLOAD", out _stDown));
            stGrid.Children.Add(MakeIoBox("UPLOAD", out _stUp));
            sst.Children.Add(stGrid);

            _speedHistHost = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            sst.Children.Add(new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = _speedHistHost });
            stCard.Child = sst;
            root.Children.Add(stCard);

            root.Children.Add(MakeChartCard("Network Throughput (Mbps)", "Download (Cyan)  •  Upload (Purple)", out _chartNetwork, 220));
            return root;
        }

        async Task ToggleSpeedTestAsync()
        {
            if (_speedCts != null)
            {
                _speedCts.Cancel();
                return;
            }
            bool standard = _cmbSpeedProfile != null && _cmbSpeedProfile.SelectedIndex == 1;
            long downBytes = standard ? 26214400L : 10485760L;
            int upBytes = standard ? 5242880 : 2097152;
            _speedCts = new CancellationTokenSource();
            var ct = _speedCts.Token;
            _btnSpeedTest.Content = "Cancel";
            _stPing.Text = "--"; _stJitter.Text = "--"; _stDown.Text = "--"; _stUp.Text = "--";
            _speedBar.Value = 5;
            try
            {
                System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
                double pingMs = 0, jitterMs = 0, downMbps = 0, upMbps = 0;

                // 1. Ping & Jitter
                _stStatus.Text = "Measuring ping & jitter...";
                var rtts = new List<double>();
                for (int i = 0; i < 5; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    var swP = Stopwatch.StartNew();
                    var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create("https://speed.cloudflare.com/__down?bytes=0&t=" + i);
                    req.Method = "GET";
                    req.Timeout = 6000;
                    req.AllowAutoRedirect = true;
                    using (var resp = await Task.Run(() => req.GetResponse(), ct))
                    using (var rs = resp.GetResponseStream())
                    {
                        if (rs != null) await rs.CopyToAsync(Stream.Null);
                    }
                    swP.Stop();
                    if (i > 0) rtts.Add(swP.Elapsed.TotalMilliseconds);
                    _speedBar.Value = 5 + (i + 1) * 4;
                }
                if (rtts.Count > 0)
                {
                    pingMs = rtts.Average();
                    double jSum = 0;
                    for (int i = 1; i < rtts.Count; i++) jSum += Math.Abs(rtts[i] - rtts[i - 1]);
                    jitterMs = rtts.Count > 1 ? jSum / (rtts.Count - 1) : 0;
                    _stPing.Text = pingMs.ToString("0.0") + " ms";
                    _stJitter.Text = jitterMs.ToString("0.0") + " ms";
                }

                // 2. Download
                _stStatus.Text = string.Format("Testing download ({0} MB)...", downBytes / (1024 * 1024));
                var dlRes = await Task.Run(() =>
                {
                    var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create("https://speed.cloudflare.com/__down?bytes=" + downBytes);
                    req.Method = "GET";
                    req.Timeout = 20000;
                    req.ReadWriteTimeout = 20000;
                    var swD = Stopwatch.StartNew();
                    long total = 0;
                    byte[] buf = new byte[65536];
                    using (var resp = req.GetResponse())
                    using (var rs = resp.GetResponseStream())
                    {
                        int n;
                        while ((n = rs.Read(buf, 0, buf.Length)) > 0)
                        {
                            ct.ThrowIfCancellationRequested();
                            total += n;
                            if (total % (524288) < 65536)
                            {
                                double pct = 25.0 + (45.0 * Math.Min(1.0, (double)total / downBytes));
                                double curMbps = swD.Elapsed.TotalSeconds > 0.05 ? (total * 8.0) / (swD.Elapsed.TotalSeconds * 1000000.0) : 0;
                                Dispatcher.BeginInvoke(new Action(() =>
                                {
                                    _speedBar.Value = pct;
                                    _stDown.Text = curMbps.ToString("0.00") + " Mbps";
                                }));
                            }
                        }
                    }
                    swD.Stop();
                    return swD.Elapsed.TotalSeconds > 0.01 ? (total * 8.0) / (swD.Elapsed.TotalSeconds * 1000000.0) : 0;
                }, ct);
                downMbps = dlRes;
                _stDown.Text = downMbps.ToString("0.00") + " Mbps";
                _speedBar.Value = 72;

                // 3. Upload
                _stStatus.Text = string.Format("Testing upload ({0} MB)...", upBytes / (1024 * 1024));
                upMbps = await Task.Run(() =>
                {
                    byte[] payload = new byte[upBytes];
                    var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create("https://speed.cloudflare.com/__up");
                    req.Method = "POST";
                    req.ContentType = "application/octet-stream";
                    req.ContentLength = payload.Length;
                    req.Timeout = 20000;
                    req.ReadWriteTimeout = 20000;
                    var swU = Stopwatch.StartNew();
                    using (var qs = req.GetRequestStream())
                    {
                        int off = 0, chunk = 65536;
                        while (off < payload.Length)
                        {
                            ct.ThrowIfCancellationRequested();
                            int len = Math.Min(chunk, payload.Length - off);
                            qs.Write(payload, off, len);
                            off += len;
                        }
                    }
                    using (var resp = req.GetResponse()) { }
                    swU.Stop();
                    return swU.Elapsed.TotalSeconds > 0.01 ? (payload.Length * 8.0) / (swU.Elapsed.TotalSeconds * 1000000.0) : 0;
                }, ct);
                _stUp.Text = upMbps.ToString("0.00") + " Mbps";
                _speedBar.Value = 100;
                _stStatus.Text = "Speed test complete.";

                string entry = string.Format(CultureInfo.InvariantCulture, "{0:HH:mm:ss}  |  Ping {1:0.0} ms  •  Jitter {2:0.0} ms  •  ↓ {3:0.00} Mbps  •  ↑ {4:0.00} Mbps",
                    DateTime.Now, pingMs, jitterMs, downMbps, upMbps);
                _speedHistory.Insert(0, entry);
                if (_speedHistory.Count > 3) _speedHistory.RemoveRange(3, _speedHistory.Count - 3);
                if (_speedHistHost != null)
                {
                    _speedHistHost.Children.Clear();
                    foreach (var h in _speedHistory)
                        _speedHistHost.Children.Add(new TextBlock { Text = h, FontSize = 11.5, Foreground = TextMuted, FontFamily = FontMono, Margin = new Thickness(0, 2, 0, 0) });
                }
            }
            catch (OperationCanceledException)
            {
                _stStatus.Text = "Speed test canceled.";
                _speedBar.Value = 0;
            }
            catch (Exception ex)
            {
                _stStatus.Text = "Speed test failed: " + ex.Message;
                _speedBar.Value = 0;
            }
            finally
            {
                _speedCts.Dispose();
                _speedCts = null;
                _btnSpeedTest.Content = "Run Speed Test";
            }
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

            // Long-term Health History & Degradation Trend Charts
            var histCard = MakeCard(16);
            var hst = new StackPanel();
            hst.Children.Add(new TextBlock { Text = "Long-Term Battery & SSD Degradation Trends (history.json)", FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10) });

            var trendGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            trendGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            trendGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            trendGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var bc = MakeChartCard("Battery Health Trend (%)", "Tracked across charge & reboot sessions", out _chartBatTrend, 145);
            Grid.SetColumn(bc, 0);
            trendGrid.Children.Add(bc);
            var sc = MakeChartCard("SSD Health Remaining (%)", "Tracked NVMe wear remaining over time", out _chartSsdTrend, 145);
            Grid.SetColumn(sc, 2);
            trendGrid.Children.Add(sc);
            hst.Children.Add(trendGrid);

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
            string ramBadge = !string.IsNullOrEmpty(s.RamType)
                ? (s.RamSpeedMTs > 0 ? (s.RamType + "-" + s.RamSpeedMTs) : s.RamType)
                : (s.RamSpeedMTs > 0 ? s.RamSpeedMTs + " MT/s" : "RAM");
            _txtTopHardware.Text = string.Format("{0} {1}  •  {2}  •  {3:0.##} GB {4}",
                s.Manufacturer, string.IsNullOrEmpty(s.Family) ? s.Model : s.Family,
                s.CpuName.Replace("(R)", "").Replace("(TM)", ""), s.TotalRamGB, ramBadge);

            _ovCpuSub.Text = string.Format("{0} Cores / {1} Threads • Max {2} MHz", s.CpuCores, s.CpuThreads, s.CpuMaxMHz);
            _ovGpuSub.Text = s.GpuName;
            _ovMemBadge.Text = ramBadge;

            _cpuTitle.Text = s.CpuName;
            _cpuSub.Text = string.Format("{0} Cores • L2 Cache {1:0} MB • Max {2} MHz", s.CpuCores, s.L2CacheKB / 1024.0, s.CpuMaxMHz);

            RenderRamModulesWrap();
            RenderDisplaysWrap();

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
                Tuple.Create("RAM", string.Format("{0:0.##} GB {1}", s.TotalRamGB, ramBadge))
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
#if SYSPULSE_ARM64
                bool needFps = _settings.OsdShowFps && (_settings.OsdEnabled || _activeTab == "OSD");
                string fpsTarget = _settings.OsdFpsTarget;
#else
                bool needFps = false;
                string fpsTarget = "";
#endif
                var snap = await Task.Run(() => _collector.Poll(needPing, needProcs, needFps, fpsTarget));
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
            UpdateChargeSessionTracking(t);
            if (_benchCts != null)
            {
                if (t.TempMaxC > _benchPeakTemp) _benchPeakTemp = t.TempMaxC;
                if (t.CpuFreqMHz > _benchPeakMHz) _benchPeakMHz = t.CpuFreqMHz;
                if (_benchThermal != null) _benchThermal.Text = _benchPeakTemp.ToString("0.0") + " °C";
                if (_benchClock != null) _benchClock.Text = _benchPeakMHz + " MHz";
            }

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
            RecordSensor("mem.paged", "Memory", "Kernel Paged Pool", t.MemPagedPoolGB, "GB", "#A78BFA");
            RecordSensor("mem.nonpaged", "Memory", "Kernel Non-Paged Pool", t.MemNonPagedPoolGB, "GB", "#C084FC");
            RecordSensor("sys.handles", "Memory", "Open OS Handles", t.HandleCount, "", "#94A3B8");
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
            else if (_activeTab == "Memory & Display") RenderMemoryDisplay(t);
            else if (_activeTab == "Processes") RenderProcesses(t);
            else if (_activeTab == "Battery & Power") RenderPowerTab(t, isChg, isDis, prefix, batBrush);
            else if (_activeTab == "Storage & SSD") RenderStorageTab(t);
            else if (_activeTab == "Network & Wi-Fi") RenderNetworkTab(t);
            else if (_activeTab == "Startup Apps") RenderStartupApps();
            else if (_activeTab == "Benchmark") RenderBenchmarkHistory();
            else if (_activeTab == "Alerts & Logs") RenderHistoryList();
#if SYSPULSE_ARM64
            else if (_activeTab == "OSD") RefreshOsd();
            if (_settings.OsdEnabled && _osdWindow != null) RefreshOsd();
#endif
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
                string coreLbl = (c.Role == "P-Core" || c.Role == "E-Core") ? string.Format("Core #{0} ({1})", i, c.Role) : ("Core #" + i);
                top.Children.Add(new TextBlock { Text = coreLbl, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = c.Role == "P-Core" ? AccBlue : (c.Role == "E-Core" ? AccCyan : TextPrimary) });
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
                string gpuTypeTag = gpu.IsDedicated ? "DEDICATED" : "INTEGRATED";
                if (!string.IsNullOrEmpty(gpu.VendorSource)) gpuTypeTag += " (" + gpu.VendorSource + ")";
                var gb = MakeBadge(string.Format("{0}  •  {1}%", gpuTypeTag, gpu.LoadPct), gpu.IsDedicated ? AccGreen : AccPurple, gpu.IsDedicated ? "#113823" : "#251842", out gBadgeTxt);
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
                    nhdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    nhdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    var nleft = new StackPanel { Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
                    nleft.Children.Add(new TextBlock { Text = string.Format("NPU #{0}  •  {1}", ni, np.Name), FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
                    string drvLine = string.Format("{0}  •  Driver: {1}{2}  •  Status: {3}",
                        string.IsNullOrEmpty(np.Manufacturer) ? "Windows ComputeAccelerator" : np.Manufacturer,
                        string.IsNullOrEmpty(np.DriverVersion) ? "N/A" : np.DriverVersion,
                        string.IsNullOrEmpty(np.DriverDate) ? "" : (" (" + np.DriverDate + ")"),
                        string.IsNullOrEmpty(np.Status) ? "OK" : np.Status);
                    nleft.Children.Add(new TextBlock { Text = drvLine, FontSize = 12, Foreground = TextMuted, TextWrapping = TextWrapping.Wrap });
                    Grid.SetColumn(nleft, 0);
                    nhdr.Children.Add(nleft);

                    TextBlock nBadgeTxt;
                    var nb = MakeBadge(string.Format("NEURAL ENGINE  •  {0}%", np.LoadPct), AccCyan, "#0B3442", out nBadgeTxt);
                    nb.HorizontalAlignment = HorizontalAlignment.Right;
                    nb.VerticalAlignment = VerticalAlignment.Center;
                    Grid.SetColumn(nb, 1);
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
            string arrow = _procSortDesc ? " ▼" : " ▲";
            foreach (var kv in _procSortBtns)
            {
                bool active = kv.Key == _procSortMode;
                kv.Value.Content = active ? ("Sort: " + kv.Key + arrow) : ("Sort: " + kv.Key);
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

            IEnumerable<ProcessSample> baseProcs = t.Processes;
            if (!string.IsNullOrEmpty(_procFilter))
                baseProcs = baseProcs.Where(p => p.Name.IndexOf(_procFilter, StringComparison.OrdinalIgnoreCase) >= 0);

            var rows = new List<ProcessSample>();
            var pidLabelByName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (_groupProcsByApp)
            {
                foreach (var g in baseProcs.GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase))
                {
                    int cnt = g.Count();
                    var first = g.OrderByDescending(x => x.RamMB).First();
                    pidLabelByName[g.Key] = cnt > 1 ? (cnt + " procs") : first.Pid.ToString();
                    rows.Add(new ProcessSample
                    {
                        Pid = first.Pid,
                        Name = g.Key,
                        CpuPct = Math.Min(100.0, Math.Round(g.Sum(x => x.CpuPct), 1)),
                        RamMB = Math.Round(g.Sum(x => x.RamMB), 1),
                        GpuPct = Math.Min(100, g.Sum(x => x.GpuPct)),
                        DiskMBs = Math.Round(g.Sum(x => x.DiskMBs), 2),
                        NetKBps = Math.Round(g.Sum(x => x.NetKBps), 1),
                        TcpConns = g.Sum(x => x.TcpConns)
                    });
                }
            }
            else
            {
                foreach (var p in baseProcs) rows.Add(p);
            }

            IEnumerable<ProcessSample> sorted = rows;
            if (_procSortMode == "RAM") sorted = _procSortDesc ? sorted.OrderByDescending(r => r.RamMB) : sorted.OrderBy(r => r.RamMB);
            else if (_procSortMode == "GPU") sorted = _procSortDesc ? sorted.OrderByDescending(r => r.GpuPct).ThenByDescending(r => r.CpuPct) : sorted.OrderBy(r => r.GpuPct).ThenBy(r => r.CpuPct);
            else if (_procSortMode == "Disk") sorted = _procSortDesc ? sorted.OrderByDescending(r => r.DiskMBs).ThenByDescending(r => r.CpuPct) : sorted.OrderBy(r => r.DiskMBs).ThenBy(r => r.CpuPct);
            else if (_procSortMode == "Net") sorted = _collector.IsAdmin
                ? (_procSortDesc ? sorted.OrderByDescending(r => r.NetKBps).ThenByDescending(r => r.TcpConns) : sorted.OrderBy(r => r.NetKBps).ThenBy(r => r.TcpConns))
                : (_procSortDesc ? sorted.OrderByDescending(r => r.TcpConns).ThenByDescending(r => r.RamMB) : sorted.OrderBy(r => r.TcpConns).ThenBy(r => r.RamMB));
            else sorted = _procSortDesc ? sorted.OrderByDescending(r => r.CpuPct).ThenByDescending(r => r.RamMB) : sorted.OrderBy(r => r.CpuPct).ThenBy(r => r.RamMB);

            string sArrow = _procSortDesc ? " ▼" : " ▲";
            var hdr = MakeProcGrid();
            hdr.Children.Add(MakeCell("PROCESS", 0, TextMuted, true));
            hdr.Children.Add(MakeCell(_groupProcsByApp ? "PID / PROCS" : "PID", 1, TextMuted, true));
            hdr.Children.Add(MakeCell(_procSortMode == "CPU" ? ("CPU %" + sArrow) : "CPU %", 2, _procSortMode == "CPU" ? AccBlue : TextMuted, true));
            hdr.Children.Add(MakeCell(_procSortMode == "RAM" ? ("RAM" + sArrow) : "RAM", 3, _procSortMode == "RAM" ? AccBlue : TextMuted, true));
            hdr.Children.Add(MakeCell(_procSortMode == "GPU" ? ("GPU %" + sArrow) : "GPU %", 4, _procSortMode == "GPU" ? AccBlue : TextMuted, true));
            hdr.Children.Add(MakeCell(_procSortMode == "Disk" ? ("DISK" + sArrow) : "DISK", 5, _procSortMode == "Disk" ? AccBlue : TextMuted, true));
            string netHdr = _collector.IsAdmin ? (_procSortMode == "Net" ? ("NET KB/s" + sArrow) : "NET KB/s") : (_procSortMode == "Net" ? ("TCP CONNS" + sArrow) : "TCP CONNS");
            hdr.Children.Add(MakeCell(netHdr, 6, _procSortMode == "Net" ? AccBlue : TextMuted, true));
            _procListHost.Children.Add(new Border { BorderBrush = BorderCard, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(6, 4, 6, 6), Child = hdr });

            foreach (var r in sorted.Take(20))
            {
                var row = MakeProcGrid();
                string pidStr = _groupProcsByApp && pidLabelByName.ContainsKey(r.Name) ? pidLabelByName[r.Name] : r.Pid.ToString();
                row.Children.Add(MakeCell(r.Name, 0, TextPrimary));
                row.Children.Add(MakeCell(pidStr, 1, TextMuted));
                row.Children.Add(MakeCell(r.CpuPct.ToString("0.0") + "%", 2, r.CpuPct > 15 ? AccAmber : AccBlue, true));
                row.Children.Add(MakeCell(r.RamMB.ToString("0.0") + " MB", 3, AccCyan));
                row.Children.Add(MakeCell(r.GpuPct + "%", 4, r.GpuPct > 0 ? AccPurple : TextMuted));
                row.Children.Add(MakeCell(r.DiskMBs > 0.01 ? r.DiskMBs.ToString("0.00") + " MB/s" : "0 MB/s", 5, r.DiskMBs > 1 ? AccAmber : TextMuted));
                string netStr = _collector.IsAdmin
                    ? (r.NetKBps >= 1024 ? string.Format("{0:0.0} Mbps", (r.NetKBps * 8.0) / 1024.0) : (r.NetKBps.ToString("0.0") + " KB/s"))
                    : (r.TcpConns > 0 ? (r.TcpConns + " tcp") : "0");
                row.Children.Add(MakeCell(netStr, 6, (_collector.IsAdmin ? r.NetKBps > 0 : r.TcpConns > 0) ? AccGreen : TextMuted));

                bool sel = (_selectedProcPid == r.Pid && _selectedProcPid > 0) || (_groupProcsByApp && string.Equals(_selectedProcName, r.Name, StringComparison.OrdinalIgnoreCase));
                var b = new Border
                {
                    Background = sel ? BrushHex("#152B47") : Brushes.Transparent,
                    BorderBrush = sel ? AccBlue : BrushHex("#1B2438"),
                    BorderThickness = new Thickness(sel ? 1 : 0, sel ? 1 : 0, sel ? 1 : 0, 1),
                    Padding = new Thickness(6, 5, 6, 5),
                    Cursor = Cursors.Hand,
                    Child = row
                };
                int capPid = r.Pid;
                string capName = r.Name;
                b.MouseLeftButtonUp += (s, e) =>
                {
                    _selectedProcPid = capPid;
                    _selectedProcName = capName;
                    _btnEndTask.IsEnabled = capPid > 4;
                    _btnOpenLoc.IsEnabled = capPid > 4;
                    _btnProcInfo.IsEnabled = capPid > 4;
                    RenderProcesses(t);
                };
                _procListHost.Children.Add(b);
            }
        }

        void EndSelectedProcess()
        {
            if (_selectedProcPid <= 4) return;
            var res = MessageBox.Show(
                string.Format("Terminate '{0}' (PID {1})?\nUnsaved data in that app may be lost.", _selectedProcName, _selectedProcPid),
                "Confirm End Task", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (res != MessageBoxResult.Yes) return;
            try
            {
                using (var p = Process.GetProcessById(_selectedProcPid))
                    p.Kill();
                ShowToast("Ended process " + _selectedProcName + " (PID " + _selectedProcPid + ")");
                _selectedProcPid = 0; _selectedProcName = "";
                _btnEndTask.IsEnabled = _btnOpenLoc.IsEnabled = _btnProcInfo.IsEnabled = false;
            }
            catch (Exception ex) { ShowToast("End Task failed: " + ex.Message); }
        }

        void OpenSelectedProcessLocation()
        {
            if (_selectedProcPid <= 4) return;
            var info = NativeWin32.GetProcessPathAndArch(_selectedProcPid);
            if (string.IsNullOrEmpty(info.Item1) || !File.Exists(info.Item1))
            {
                ShowToast("Protected or system process — executable path unavailable without elevated rights.");
                return;
            }
            try { Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + info.Item1 + "\"") { UseShellExecute = true }); }
            catch (Exception ex) { ShowToast("Open location failed: " + ex.Message); }
        }

        void ShowSelectedProcessDetails()
        {
            if (_selectedProcPid <= 4) return;
            var info = NativeWin32.GetProcessPathAndArch(_selectedProcPid);
            string path = string.IsNullOrEmpty(info.Item1) ? "(Protected / System)" : info.Item1;
            MessageBox.Show(
                string.Format("Process: {0}\nPID: {1}\nArchitecture: {2}\nExecutable Path:\n{3}", _selectedProcName, _selectedProcPid, info.Item2, path),
                "Process Details — SysPulse", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        static Grid MakeProcGrid()
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2.0, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(82) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(82) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(105) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(98) });
            return g;
        }

        void RenderMemoryDisplay(TelemetrySnapshot t)
        {
            if (_memUsedBox == null) return;
            _memUsedBox.Text = string.Format("{0:0.00} / {1:0.00} GB ({2:0.#}%)", t.MemUsedGB, t.MemTotalGB, t.MemUsedPct);
            _memCommitBox.Text = string.Format("{0:0.00} / {1:0.00} GB", t.MemCommitGB, t.MemCommitLimitGB);
            _memCacheBox.Text = t.MemCachedGB.ToString("0.00") + " GB";
            _memPagedBox.Text = t.MemPagedPoolGB.ToString("0.00") + " GB";
            _memNonPagedBox.Text = t.MemNonPagedPoolGB.ToString("0.00") + " GB";
            _memHandlesBox.Text = string.Format("{0:N0} handles • {1:N0} threads", t.HandleCount, t.ThreadCount);

            if (t.MemTotalGB > 0 && _colMemInUse != null)
            {
                double kernelGb = Math.Max(0, t.MemPagedPoolGB + t.MemNonPagedPoolGB);
                double activeGb = Math.Max(0, t.MemUsedGB - kernelGb);
                double availGb = Math.Max(0, t.MemTotalGB - t.MemUsedGB);
                double cacheGb = Math.Min(availGb, Math.Max(0, t.MemCachedGB));
                double freeGb = Math.Max(0, availGb - cacheGb);
                _colMemInUse.Width = new GridLength(Math.Max(0.01, activeGb), GridUnitType.Star);
                _colMemCache.Width = new GridLength(Math.Max(0.0, cacheGb), GridUnitType.Star);
                _colMemKernel.Width = new GridLength(Math.Max(0.0, kernelGb), GridUnitType.Star);
                _colMemFree.Width = new GridLength(Math.Max(0.01, freeGb), GridUnitType.Star);
            }
        }

        void RenderRamModulesWrap()
        {
            if (_ramModulesWrap == null || _collector.Summary == null) return;
            _ramModulesWrap.Children.Clear();
            if (_collector.Summary.RamModules.Count == 0)
            {
                _ramModulesWrap.Children.Add(new TextBlock { Text = string.Format("Total Memory: {0:0.##} GB (detailed SMBIOS slots hidden by firmware)", _collector.Summary.TotalRamGB), FontSize = 12.5, Foreground = TextMuted });
                return;
            }
            for (int i = 0; i < _collector.Summary.RamModules.Count; i++)
            {
                var m = _collector.Summary.RamModules[i];
                var c = new Border { Width = 285, Background = BgInner, BorderBrush = BorderCard, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(12), Margin = new Thickness(0, 0, 10, 10) };
                var st = new StackPanel();
                st.Children.Add(new TextBlock { Text = string.Format("Slot #{0}: {1}", i, string.IsNullOrEmpty(m.Locator) ? m.FormFactor : m.Locator), FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = AccCyan });
                string typeLbl = !string.IsNullOrEmpty(m.MemoryType) ? (m.MemoryType + "  •  ") : "";
                st.Children.Add(new TextBlock { Text = string.Format("{0:0.##} GB  •  {1}{2} MT/s  •  {3}", m.CapacityGB, typeLbl, m.SpeedMTs, m.FormFactor), FontSize = 14, FontWeight = FontWeights.Bold, FontFamily = FontMono, Margin = new Thickness(0, 4, 0, 4) });
                string meta = string.Format("{0}  •  {1}{2}",
                    string.IsNullOrEmpty(m.Manufacturer) ? "Unknown Mfg" : m.Manufacturer,
                    string.IsNullOrEmpty(m.PartNumber) ? "Memory Module" : m.PartNumber,
                    m.VoltageMv > 0 ? string.Format(" • {0:0.##}V", m.VoltageMv / 1000.0) : "");
                st.Children.Add(new TextBlock { Text = meta, FontSize = 11.5, Foreground = TextMuted, TextTrimming = TextTrimming.CharacterEllipsis });
                c.Child = st;
                _ramModulesWrap.Children.Add(c);
            }
        }

        void RenderDisplaysWrap()
        {
            if (_displaysWrap == null || _collector.Summary == null) return;
            _displaysWrap.Children.Clear();
            if (_collector.Summary.Displays.Count == 0)
            {
                _displaysWrap.Children.Add(new TextBlock { Text = "No active display metadata returned.", FontSize = 12.5, Foreground = TextMuted });
                return;
            }
            foreach (var d in _collector.Summary.Displays)
            {
                var c = new Border { Width = 310, Background = BgInner, BorderBrush = BorderCard, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(12), Margin = new Thickness(0, 0, 10, 10) };
                var st = new StackPanel();
                st.Children.Add(new TextBlock { Text = d.DeviceName, FontSize = 11.5, Foreground = AccBlue, FontWeight = FontWeights.SemiBold });
                st.Children.Add(new TextBlock { Text = string.IsNullOrEmpty(d.Manufacturer) ? d.FriendlyName : (d.Manufacturer + " " + d.FriendlyName), FontSize = 14, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 3, 0, 4) });
                st.Children.Add(new TextBlock { Text = string.Format("{0} × {1} @ {2} Hz  •  {3}-bit  •  {4}% DPI", d.Width, d.Height, d.RefreshHz, d.BitsPerPel, d.ScalingPct), FontSize = 12, Foreground = TextMuted, FontFamily = FontMono });
                c.Child = st;
                _displaysWrap.Children.Add(c);
            }
        }

        static string ExtractStartupExePath(string cmd)
        {
            if (string.IsNullOrWhiteSpace(cmd)) return "";
            cmd = cmd.Trim();
            if (cmd.StartsWith("\""))
            {
                int q2 = cmd.IndexOf('"', 1);
                if (q2 > 1) return Environment.ExpandEnvironmentVariables(cmd.Substring(1, q2 - 1));
            }
            int exeIdx = cmd.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (exeIdx > 0) return Environment.ExpandEnvironmentVariables(cmd.Substring(0, exeIdx + 4));
            int sp = cmd.IndexOf(' ');
            return Environment.ExpandEnvironmentVariables(sp > 0 ? cmd.Substring(0, sp) : cmd);
        }

        static string FormatAppxDisplayName(string pkgFamily, string taskId)
        {
            int us = pkgFamily.IndexOf('_');
            string core = us > 0 ? pkgFamily.Substring(0, us) : pkgFamily;
            int dot = core.IndexOf('.');
            if (dot > 0 && dot + 1 < core.Length) core = core.Substring(dot + 1);
            var sb = new StringBuilder();
            for (int i = 0; i < core.Length; i++)
            {
                char ch = core[i];
                if (i > 0 && char.IsUpper(ch) && char.IsLower(core[i - 1])) sb.Append(' ');
                sb.Append(ch);
            }
            string pretty = sb.ToString().Trim();
            if (string.IsNullOrEmpty(pretty)) pretty = taskId;
            return pretty;
        }

        void RenderStartupApps()
        {
            if (_startupHost == null) return;
            _startupHost.Children.Clear();
            var items = new List<StartupAppItem>();
            Action<RegistryKey, string, string, string, bool> readRun = (root, sub, approvedSub, scope, isLm) =>
            {
                try
                {
                    var disabled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    using (var ak = root.OpenSubKey(approvedSub, false))
                    {
                        if (ak != null)
                        {
                            foreach (var an in ak.GetValueNames())
                            {
                                var bytes = ak.GetValue(an) as byte[];
                                if (bytes != null && bytes.Length >= 1 && bytes[0] != 2 && bytes[0] != 6)
                                    disabled.Add(an);
                            }
                        }
                    }
                    using (var rk = root.OpenSubKey(sub, false))
                    {
                        if (rk == null) return;
                        foreach (var vn in rk.GetValueNames())
                        {
                            string cmd = Convert.ToString(rk.GetValue(vn)) ?? "";
                            if (string.IsNullOrWhiteSpace(cmd)) continue;
                            string resolved = ExtractStartupExePath(cmd);
                            if (string.IsNullOrEmpty(resolved) || !File.Exists(resolved)) continue; // filter orphaned/uninstalled entries
                            items.Add(new StartupAppItem
                            {
                                Name = vn, Command = cmd, ResolvedPath = resolved, Scope = scope,
                                Status = disabled.Contains(vn) ? "Disabled" : "Enabled",
                                RegValueName = vn, ApprovedSubKey = approvedSub, IsLocalMachine = isLm
                            });
                        }
                    }
                }
                catch { }
            };
            readRun(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Run", @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", "HKCU Run", false);
            readRun(Registry.LocalMachine, @"Software\Microsoft\Windows\CurrentVersion\Run", @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", "HKLM Run", true);
            readRun(Registry.LocalMachine, @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32", "HKLM Run (32-bit)", true);

            // Startup Folder shortcuts (resolve .lnk target & filter broken/uninstalled apps like stale WhisperFlow)
            var folderApprovedDis = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var ak = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder", false))
                {
                    if (ak != null)
                    {
                        foreach (var an in ak.GetValueNames())
                        {
                            var bytes = ak.GetValue(an) as byte[];
                            if (bytes != null && bytes.Length >= 1 && bytes[0] != 2 && bytes[0] != 6)
                                folderApprovedDis.Add(an);
                        }
                    }
                }
            }
            catch { }

            foreach (var fPair in new[] { Tuple.Create(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "Startup Folder", false), Tuple.Create(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), "Common Startup", true) })
            {
                try
                {
                    if (!Directory.Exists(fPair.Item1)) continue;
                    foreach (var f in Directory.GetFiles(fPair.Item1))
                    {
                        string fn = System.IO.Path.GetFileName(f);
                        if (fn.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                        string target = f;
                        if (fn.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                        {
                            string tPath = NativeWin32.ResolveShortcutTarget(f);
                            if (string.IsNullOrEmpty(tPath) || !File.Exists(tPath)) continue; // filter uninstalled broken shortcuts
                            target = tPath;
                        }
                        string disp = fn.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? fn.Substring(0, fn.Length - 4) : fn;
                        items.Add(new StartupAppItem
                        {
                            Name = disp, Command = target, ResolvedPath = target, Scope = fPair.Item2,
                            Status = folderApprovedDis.Contains(fn) ? "Disabled" : "Enabled",
                            RegValueName = fn, ApprovedSubKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder",
                            IsLocalMachine = fPair.Item3
                        });
                    }
                }
                catch { }
            }

            // Microsoft Store / MSIX Startup Tasks (Phone Link, Spotify, Telegram, Windows Terminal, WhatsApp, etc.)
            try
            {
                using (var appModel = Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData", false))
                {
                    if (appModel != null)
                    {
                        foreach (var pkgFam in appModel.GetSubKeyNames())
                        {
                            if (!NativeWin32.IsAppxPackageInstalled(pkgFam)) continue;
                            using (var pk = appModel.OpenSubKey(pkgFam, false))
                            {
                                if (pk == null) continue;
                                foreach (var taskId in pk.GetSubKeyNames())
                                {
                                    using (var tk = pk.OpenSubKey(taskId, false))
                                    {
                                        if (tk == null || tk.GetValue("State") == null) continue;
                                        int stVal = Convert.ToInt32(tk.GetValue("State"));
                                        string stStr = (stVal == 2 || stVal == 6) ? "Enabled" : (stVal == 1 ? "Disabled (Policy)" : "Disabled");
                                        items.Add(new StartupAppItem
                                        {
                                            Name = FormatAppxDisplayName(pkgFam, taskId),
                                            Command = "MSIX Task: " + pkgFam + " (" + taskId + ")",
                                            Scope = "Store / MSIX",
                                            Status = stStr,
                                            PackageFamily = pkgFam,
                                            TaskId = taskId,
                                            IsPolicyLocked = (stVal == 1)
                                        });
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch { }

            if (items.Count == 0)
            {
                _startupHost.Children.Add(new TextBlock { Text = "No installed startup programs detected.", FontSize = 12.5, Foreground = TextMuted });
                return;
            }
            foreach (var it in items.OrderByDescending(x => x.Status == "Enabled").ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
            {
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(115) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(125) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                row.Children.Add(MakeCell(it.Name, 0, TextPrimary, true));
                row.Children.Add(MakeCell(it.Status, 1, it.Status == "Enabled" ? AccGreen : (it.IsPolicyLocked ? AccAmber : TextMuted)));
                row.Children.Add(MakeCell(it.Scope, 2, AccBlue));
                row.Children.Add(MakeCell(it.Command, 3, TextMuted));

                var btns = new StackPanel { Orientation = Orientation.Horizontal };
                bool isEn = it.Status == "Enabled";
                var btnToggle = MakeToolbarBtn(isEn ? "Disable" : "Enable", !isEn && !it.IsPolicyLocked);
                btnToggle.IsEnabled = !it.IsPolicyLocked;
                var capIt = it;
                btnToggle.Click += (s, e) => ToggleStartupApp(capIt);
                btns.Children.Add(btnToggle);

                if (!string.IsNullOrEmpty(it.ResolvedPath))
                {
                    var btnLoc = MakeToolbarBtn("Folder");
                    string capPath = it.ResolvedPath;
                    btnLoc.Click += (s, e) =>
                    {
                        if (File.Exists(capPath))
                            try { Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + capPath + "\"") { UseShellExecute = true }); } catch { }
                        else ShowToast("File not found on disk: " + capPath);
                    };
                    btns.Children.Add(btnLoc);
                }
                Grid.SetColumn(btns, 4);
                row.Children.Add(btns);
                _startupHost.Children.Add(new Border { BorderBrush = BrushHex("#1B2438"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(4, 5, 4, 5), Child = row });
            }
        }

        void ToggleStartupApp(StartupAppItem it)
        {
            bool targetEnable = it.Status != "Enabled";
            try
            {
                if (!string.IsNullOrEmpty(it.PackageFamily))
                {
                    string sub = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData\" + it.PackageFamily + "\\" + it.TaskId;
                    using (var tk = Registry.CurrentUser.OpenSubKey(sub, true))
                    {
                        if (tk == null) { ShowToast("Unable to open MSIX startup key."); return; }
                        tk.SetValue("State", targetEnable ? 2 : 0, RegistryValueKind.DWord);
                    }
                    ShowToast((targetEnable ? "Enabled " : "Disabled ") + it.Name + " startup task.");
                    RenderStartupApps();
                    return;
                }

                RegistryKey root = it.IsLocalMachine ? Registry.LocalMachine : Registry.CurrentUser;
                if (it.IsLocalMachine && !_collector.IsAdmin)
                {
                    ShowToast("Run as Administrator (or use Elevate in Processes) to change All-Users startup app: " + it.Name);
                    return;
                }
                using (var ak = root.CreateSubKey(it.ApprovedSubKey))
                {
                    if (ak == null) { ShowToast("Unable to write StartupApproved key."); return; }
                    byte[] val = new byte[12];
                    val[0] = (byte)(targetEnable ? 2 : 3);
                    if (!targetEnable)
                    {
                        byte[] ft = BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc());
                        Buffer.BlockCopy(ft, 0, val, 4, 8);
                    }
                    ak.SetValue(it.RegValueName, val, RegistryValueKind.Binary);
                }
                ShowToast((targetEnable ? "Enabled " : "Disabled ") + it.Name + " on Windows startup.");
                RenderStartupApps();
            }
            catch (Exception ex) { ShowToast("Could not change startup state: " + ex.Message); }
        }

        async Task ToggleBenchmarkAsync()
        {
            if (_benchCts != null)
            {
                _benchCts.Cancel();
                _benchStatus.Text = "Benchmark stopped by user.";
                return;
            }
            _benchCts = new CancellationTokenSource();
            var ct = _benchCts.Token;
            _btnRunBench.Content = "Stop Benchmark";
            _benchBar.Value = 0;
            _benchPeakTemp = _latest != null ? _latest.TempMaxC : 0;
            _benchPeakMHz = _latest != null ? _latest.CpuFreqMHz : 0;
            _benchCpuScore.Text = "Running...";
            _benchMemScore.Text = "Testing...";

            try
            {
                int threads = Math.Max(1, Environment.ProcessorCount);
                _benchStatus.Text = "Phase 1/2: Multi-core CPU compute load (" + threads + " threads)...";
                long totalOps = 0;
                var swCpu = Stopwatch.StartNew();
                var cpuTask = Task.Run(() =>
                {
                    Parallel.For(0, threads, t =>
                    {
                        long ops = 0;
                        double acc = 1.0001 + t;
                        while (!ct.IsCancellationRequested && swCpu.ElapsedMilliseconds < 7500)
                        {
                            for (int i = 0; i < 50000; i++)
                                acc = (acc * 1.00000017) + Math.Sqrt((double)(i + 3));
                            if (acc > 1e12) acc = 1.0001;
                            ops += 50000;
                        }
                        Interlocked.Add(ref totalOps, ops);
                    });
                }, ct);

                while (!cpuTask.IsCompleted && !ct.IsCancellationRequested)
                {
                    _benchBar.Value = Math.Min(50, (swCpu.ElapsedMilliseconds / 7500.0) * 50.0);
                    await Task.Delay(150);
                }
                await cpuTask;
                swCpu.Stop();
                if (ct.IsCancellationRequested) return;

                double mops = Math.Round((totalOps / 1e6) / Math.Max(0.1, swCpu.Elapsed.TotalSeconds), 2);
                _benchCpuScore.Text = mops.ToString("0.00") + " MOps/s";
                _benchStatus.Text = "Phase 2/2: Sequential memory copy bandwidth check...";

                var swMem = Stopwatch.StartNew();
                long totalMemBytes = 0;
                var memTask = Task.Run(() =>
                {
                    const int bufBytes = 32 * 1024 * 1024;
                    byte[] src = new byte[bufBytes];
                    byte[] dst = new byte[bufBytes];
                    for (int i = 0; i < bufBytes; i += 4096) src[i] = (byte)(i & 0xFF);
                    while (!ct.IsCancellationRequested && swMem.ElapsedMilliseconds < 7500)
                    {
                        Buffer.BlockCopy(src, 0, dst, 0, bufBytes);
                        totalMemBytes += bufBytes * 2L; // read + write
                    }
                }, ct);

                while (!memTask.IsCompleted && !ct.IsCancellationRequested)
                {
                    _benchBar.Value = 50 + Math.Min(50, (swMem.ElapsedMilliseconds / 7500.0) * 50.0);
                    await Task.Delay(150);
                }
                await memTask;
                swMem.Stop();
                if (ct.IsCancellationRequested) return;

                double gbs = Math.Round((totalMemBytes / (1024.0 * 1024.0 * 1024.0)) / Math.Max(0.1, swMem.Elapsed.TotalSeconds), 2);
                _benchMemScore.Text = gbs.ToString("0.00") + " GB/s";
                _benchBar.Value = 100;
                _benchStatus.Text = string.Format("Completed! CPU: {0:0.00} MOps/s • Memory: {1:0.00} GB/s • Peak Temp: {2:0.0}°C", mops, gbs, _benchPeakTemp);

                _benchmarks.Add(new BenchmarkEntry
                {
                    Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                    CpuName = _collector.Summary != null ? _collector.Summary.CpuName : RuntimeInformation.ProcessArchitecture.ToString(),
                    CpuScoreMops = mops,
                    MemBandwidthGBs = gbs,
                    PeakTempC = _benchPeakTemp,
                    PeakCpuMHz = _benchPeakMHz
                });
                if (_benchmarks.Count > 30) _benchmarks.RemoveAt(0);
                SaveJsonList(_benchPath, _benchmarks);
                RenderBenchmarkHistory();
            }
            catch { }
            finally
            {
                if (_benchCts != null) { _benchCts.Dispose(); _benchCts = null; }
                _btnRunBench.Content = "Run 15s Benchmark";
            }
        }

        void RenderBenchmarkHistory()
        {
            if (_benchHistHost == null) return;
            _benchHistHost.Children.Clear();
            if (_benchmarks.Count == 0)
            {
                _benchHistHost.Children.Add(new TextBlock { Text = "No benchmark runs recorded yet.", FontSize = 12.5, Foreground = TextMuted });
                return;
            }
            foreach (var b in _benchmarks.AsEnumerable().Reverse().Take(15))
            {
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(135) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(135) });
                row.Children.Add(MakeCell(b.Timestamp, 0, TextMuted));
                row.Children.Add(MakeCell(b.CpuName, 1, TextPrimary));
                row.Children.Add(MakeCell(b.CpuScoreMops.ToString("0.00") + " MOps/s", 2, AccCyan, true));
                row.Children.Add(MakeCell(b.MemBandwidthGBs.ToString("0.00") + " GB/s", 3, AccGreen, true));
                row.Children.Add(MakeCell(string.Format("{0:0.0}°C • {1} MHz", b.PeakTempC, b.PeakCpuMHz), 4, AccAmber));
                _benchHistHost.Children.Add(new Border { BorderBrush = BrushHex("#1B2438"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(4, 5, 4, 5), Child = row });
            }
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
            if (isChg)
            {
                if (t.BatPct < 90 && t.BatEta90Hours.HasValue)
                    _pwEta.Text = "90% in ~" + FormatHours(t.BatEta90Hours);
                else
                    _pwEta.Text = "90%+ • Full in ~" + FormatHours(t.BatEtaHours);
            }
            else if (isDis)
                _pwEta.Text = "Rem ~" + FormatHours(t.BatEtaHours);
            else
                _pwEta.Text = "AC Power";
            _pwVolts.Text = t.BatVolts.ToString("0.00") + " V";
            _pwAmps.Text = t.BatAmps.ToString("0.00") + " A";
            _pwEnergy.Text = string.Format("{0:0.00} / {1:0.00} Wh", t.BatRemWh, t.BatFullWh);
            if (_collector.Summary != null)
                _pwHealth.Text = string.Format("{0:0.#}% • {1} cycles", _collector.Summary.BatteryHealthPct, _collector.Summary.BatteryCycles);
            SensorStat bsStat;
            if (_stats.TryGetValue("bat.watts", out bsStat))
                _pwPeakAvg.Text = string.Format("Peak: {0:0.00} W  •  Avg: {1:0.00} W", bsStat.Max, bsStat.Average);

            if (_powerModesRow != null)
            {
                foreach (var child in _powerModesRow.Children.OfType<Button>())
                {
                    bool act = string.Equals(Convert.ToString(child.Content), t.PowerMode, StringComparison.OrdinalIgnoreCase);
                    child.Background = act ? BrushHex("#0E4A73") : BrushHex("#1B253B");
                    child.BorderBrush = act ? AccBlue : BorderCard;
                    child.Foreground = act ? BrushHex("#E0F2FE") : TextMuted;
                }
            }
            if (_chargeSessHost != null)
            {
                _chargeSessHost.Children.Clear();
                var list = new List<ChargeSessionEntry>(_chargeSessions);
                if (_activeCharge != null) list.Add(_activeCharge);
                if (list.Count == 0)
                    _chargeSessHost.Children.Add(new TextBlock { Text = "Plug in AC/USB-C charger to log session peak wattage & charge speed.", FontSize = 11.5, Foreground = TextMuted });
                else
                {
                    foreach (var cs in list.AsEnumerable().Reverse().Take(8))
                    {
                        var r = new TextBlock
                        {
                            Text = string.Format(CultureInfo.InvariantCulture, "{0} → {1}  |  {2}% → {3}% ({4}m)  |  Peak: {5:0.00} W • Avg: {6:0.00} W", cs.StartTime, cs.EndTime, cs.StartPct, cs.EndPct, cs.DurationMin, cs.PeakWatts, cs.AvgWatts),
                            FontSize = 12, FontFamily = FontUi, Foreground = cs.EndTime == "Active" ? AccGreen : TextPrimary, Margin = new Thickness(0, 0, 0, 5)
                        };
                        _chargeSessHost.Children.Add(r);
                    }
                }
            }
            if (_sleepLogHost != null)
            {
                _sleepLogHost.Children.Clear();
                if (_sleepEvents.Count == 0)
                    _sleepLogHost.Children.Add(new TextBlock { Text = "Sleep/Resume cycles while SysPulse runs will appear here with %/hr drain.", FontSize = 11.5, Foreground = TextMuted });
                else
                {
                    foreach (var se in _sleepEvents.AsEnumerable().Reverse().Take(6))
                    {
                        _sleepLogHost.Children.Add(new TextBlock
                        {
                            Text = string.Format("{0}→{1} ({2:0}m): {3}%→{4}% ({5:0.0}%/hr)", se.SleepTime, se.WakeTime, se.DurationMin, se.StartPct, se.EndPct, se.DrainPctPerHr),
                            FontSize = 11.5, FontFamily = FontMono, Foreground = se.DrainPctPerHr > 2.0 ? AccAmber : AccCyan, Margin = new Thickness(0, 0, 0, 4)
                        });
                    }
                }
            }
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
                hg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                hg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var left = new StackPanel { Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
                left.Children.Add(new TextBlock { Text = "PHYSICAL DRIVE  •  " + d.InterfaceType, FontSize = 11, FontWeight = FontWeights.Bold, Foreground = TextMuted });
                left.Children.Add(new TextBlock { Text = d.Model, FontSize = 17, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 4) });
                left.Children.Add(new TextBlock { Text = string.Format("{0:0.0} GB  •  Status: {1}", d.SizeGB, d.HealthStatus), FontSize = 12, Foreground = TextMuted });
                Grid.SetColumn(left, 0);
                hg.Children.Add(left);

                var right = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                if (d.HasSmart)
                {
                    Brush hCol = d.HealthPct >= 80 ? AccGreen : (d.HealthPct >= 50 ? AccAmber : AccRed);
                    right.Children.Add(new TextBlock { Text = d.HealthPct + "% Health", FontSize = 24, FontWeight = FontWeights.Bold, FontFamily = new FontFamily("Cascadia Code, Consolas"), Foreground = hCol, HorizontalAlignment = HorizontalAlignment.Right });
                    right.Children.Add(new TextBlock { Text = string.Format("Temp: {0:0.0} °C  •  Wear Used: {1}%", d.TempC, d.PercentageUsed), FontSize = 11.5, Foreground = TextMuted, HorizontalAlignment = HorizontalAlignment.Right });
                }
                else
                {
                    right.Children.Add(new TextBlock { Text = d.HealthStatus, FontSize = 22, FontWeight = FontWeights.Bold, Foreground = AccGreen, HorizontalAlignment = HorizontalAlignment.Right });
                }
                Grid.SetColumn(right, 1);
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
            if (t.ActiveConnectionKind == "USB Tethering")
            {
                _wfSsid.Text = "USB Tethering";
                _wfSsid.ToolTip = t.ActiveAdapterName;
                string shortDev = t.ActiveAdapterName.Replace("Remote NDIS Network Device", "RNDIS").Replace("Mobile USB ", "USB ").Trim();
                _wfBand.Text = shortDev;
                _wfBand.ToolTip = t.ActiveAdapterName;
                _wfLink.Text = t.ActiveLinkSpeedMbps > 0 ? string.Format("{0:0.0} Mbps (USB)", t.ActiveLinkSpeedMbps) : "USB Link Up";
                _wfSignal.Text = "USB Connected";
                _wfSignal.Foreground = AccGreen;
            }
            else if (t.Wifi.Connected)
            {
                _wfSsid.Text = t.Wifi.Ssid;
                _wfSsid.ToolTip = t.ActiveAdapterName;
                _wfBand.Text = t.Wifi.Channel > 0 ? string.Format("{0} (Ch {1}) • {2}", t.Wifi.Band, t.Wifi.Channel, t.Wifi.Radio) : string.Format("{0} • {1}", t.Wifi.Band, t.Wifi.Radio);
                _wfLink.Text = string.Format("{0:0.0} / {1:0.0} Mbps", t.Wifi.RxMbps, t.Wifi.TxMbps);
                if (t.Wifi.SignalPct < 0)
                {
                    _wfSignal.Text = "Hidden (Loc Off)";
                    _wfSignal.Foreground = AccAmber;
                }
                else
                {
                    _wfSignal.Text = t.Wifi.SignalPct + "%";
                    _wfSignal.Foreground = t.Wifi.SignalPct >= 70 ? AccGreen : AccAmber;
                }
            }
            else if (t.ActiveConnectionKind == "Ethernet")
            {
                _wfSsid.Text = "Wired Ethernet";
                _wfSsid.ToolTip = t.ActiveAdapterName;
                _wfBand.Text = t.ActiveAdapterName;
                _wfLink.Text = t.ActiveLinkSpeedMbps > 0 ? string.Format("{0:0.0} Mbps", t.ActiveLinkSpeedMbps) : "Link Up";
                _wfSignal.Text = "Wired Link Up";
                _wfSignal.Foreground = AccGreen;
            }
            else
            {
                _wfSsid.Text = "Disconnected";
                _wfBand.Text = "--";
                _wfLink.Text = "--";
                _wfSignal.Text = "Offline";
                _wfSignal.Foreground = TextMuted;
            }

            _wfIp.Text = t.GatewayIp != "--" ? string.Format("IP: {0}\nGW: {1}", t.LocalIp, t.GatewayIp) : t.LocalIp;
            _wfIp.ToolTip = string.Format("IP: {0} | Gateway: {1}", t.LocalIp, t.GatewayIp);
            _wfPing.Text = t.PingMs.HasValue ? (t.PingTarget == "1.1.1.1" ? string.Format("{0} ms (1.1.1.1)", t.PingMs.Value) : (t.PingMs.Value + " ms (GW)")) : "--";
            _wfDown.Text = t.NetDownMbps.ToString("0.00") + " Mbps";
            _wfUp.Text = t.NetUpMbps.ToString("0.00") + " Mbps";
            RedrawCharts();
        }

        void RenderHistoryList()
        {
            var batSeries = _healthHistory.Where(h => h.BatteryHealthPct > 0).Select(h => h.BatteryHealthPct).ToList();
            var ssdSeries = _healthHistory.Where(h => h.SsdHealthPct > 0).Select(h => (double)h.SsdHealthPct).ToList();
            if (_chartBatTrend != null)
            {
                if (batSeries.Count >= 2) DrawChart(_chartBatTrend, new[] { Tuple.Create(batSeries, AccGreen) }, 100);
                else { _chartBatTrend.Children.Clear(); var msg = new TextBlock { Text = batSeries.Count == 1 ? string.Format("Current Battery Health: {0:0.0}% (multi-day trend builds automatically)", batSeries[0]) : "No battery history yet", FontSize = 11.5, Foreground = TextMuted, Margin = new Thickness(10, 58, 10, 0) }; _chartBatTrend.Children.Add(msg); }
            }
            if (_chartSsdTrend != null)
            {
                if (ssdSeries.Count >= 2) DrawChart(_chartSsdTrend, new[] { Tuple.Create(ssdSeries, AccBlue) }, 100);
                else { _chartSsdTrend.Children.Clear(); var msg = new TextBlock { Text = ssdSeries.Count == 1 ? string.Format("Current SSD Health: {0:0}% (multi-day trend builds automatically)", ssdSeries[0]) : "No SSD history yet", FontSize = 11.5, Foreground = TextMuted, Margin = new Thickness(10, 58, 10, 0) }; _chartSsdTrend.Children.Add(msg); }
            }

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
            else if (_activeTab == "Alerts & Logs")
            {
                var batSeries = _healthHistory.Where(h => h.BatteryHealthPct > 0).Select(h => h.BatteryHealthPct).ToList();
                var ssdSeries = _healthHistory.Where(h => h.SsdHealthPct > 0).Select(h => (double)h.SsdHealthPct).ToList();
                if (_chartBatTrend != null) DrawChart(_chartBatTrend, new[] { Tuple.Create(batSeries, AccGreen) }, 100);
                if (_chartSsdTrend != null) DrawChart(_chartSsdTrend, new[] { Tuple.Create(ssdSeries, AccBlue) }, 100);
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
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2.0, GridUnitType.Star), MinWidth = 175 });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 86 });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 86 });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 88 });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 96 });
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
                string netInfo = snap.Wifi.Connected
                    ? string.Format("{0}({1})", snap.Wifi.Ssid, snap.Wifi.Band)
                    : string.Format("{0}({1:0}Mbps)", snap.ActiveConnectionKind, snap.ActiveLinkSpeedMbps);
                Console.WriteLine(string.Format("HEADLESS_OK|Arch={12}|Model={0}|PowerMode={1}|GPUs={2}|NPU={11}|RAM_Slots={13}|Displays={14}|Net={3}|Ping={4}ms({15})|Procs={5}|MaxTempC={6}|Bat={7}:{8}W:{9}%|SSD={10}",
                    sum.Family, snap.PowerMode, gpuInfo, netInfo, snap.PingMs.HasValue ? snap.PingMs.Value.ToString() : "none",
                    snap.Processes.Count, snap.TempMaxC, snap.BatState, snap.BatWatts, snap.BatPct, ssdInfo, npuInfo,
                    RuntimeInformation.ProcessArchitecture, sum.RamModules.Count, sum.Displays.Count, snap.PingTarget));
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
