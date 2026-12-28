// Everything we read from Windows about programs: what runs, what is in front, what plays sound. Reading only.
// Most of it comes from Ram-Ming (MIT, ATLAS-XV).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using Microsoft.Win32;

// Only Windows' own libraries, never one that somebody put next to Sys-Torming.exe.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace SysTorming
{
    public struct RamState { public long Total, Available, CommitTotal, CommitFree; } // Commit: what Windows can promise to programs, RAM and page file together. At nothing left, programs fall over

    public static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        struct MemStatus
        {
            public uint Length, Load;
            public ulong TotalPhys, AvailPhys, TotalPage, AvailPage, TotalVirt, AvailVirt, AvailExt;
        }

        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MemStatus m);
        [DllImport("ntdll.dll")] static extern int NtQueryInformationProcess(IntPtr h, int cls, [Out] long[] buf, int len, IntPtr need);
        [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int cls, IntPtr buf, int len, out int need);
        [DllImport("kernel32.dll", SetLastError = true)] public static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr h, out long c, out long e, out long k, out long u);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageNameW(IntPtr h, int flags, StringBuilder sb, ref int size);

        delegate bool EnumProc(IntPtr hwnd, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, EnumProc cb, IntPtr l);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(IntPtr h, StringBuilder sb, int n);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int val, int size);
        [DllImport("advapi32.dll")] static extern bool GetTokenInformation(IntPtr token, int what, out int value, int size, out int need);

        [DllImport("kernel32.dll")] static extern ulong GetTickCount64();
        /// <summary>Milliseconds since the PC was switched on.</summary>
        public static double Uptime { get { return GetTickCount64(); } }

        public static RamState Ram()
        {
            MemStatus m = new MemStatus();
            m.Length = (uint)Marshal.SizeOf(typeof(MemStatus));
            GlobalMemoryStatusEx(ref m);
            return new RamState { Total = (long)m.TotalPhys, Available = (long)m.AvailPhys, CommitTotal = (long)m.TotalPage, CommitFree = (long)m.AvailPage };
        }

        /// <summary>1 ordinary, 2 started with "Run as administrator", 3 the everyday half of an administrator.</summary>
        public static int ElevationType()
        {
            int type, need;
            using (WindowsIdentity me = WindowsIdentity.GetCurrent()) return GetTokenInformation(me.Token, 18, out type, 4, out need) ? type : 1;
        }

        /// <summary>Still the same program? Windows reuses process numbers.</summary>
        public static bool Same(IntPtr h, long created)
        {
            long c, e, k, u;
            return GetProcessTimes(h, out c, out e, out k, out u) && c == created;
        }

        // Path and company of each program: read once, then remembered.
        static readonly Dictionary<string, string> paths = new Dictionary<string, string>();
        static readonly Dictionary<string, string[]> about = new Dictionary<string, string[]>();

        public static string PathOf(int pid)
        {
            IntPtr h = OpenProcess(0x1000, false, pid); // QUERY_LIMITED_INFORMATION
            if (h == IntPtr.Zero) return "";
            try
            {
                StringBuilder sb = new StringBuilder(1024);
                int n = sb.Capacity;
                return QueryFullProcessImageNameW(h, 0, sb, ref n) ? sb.ToString() : "";
            }
            finally { CloseHandle(h); }
        }

        static readonly long[] energy = new long[54]; // ProcessEnergyValues; number 11 is the network bytes
        /// <summary>Network bytes a program has moved, or -1 when Windows will not say.</summary>
        static long NetOf(int pid)
        {
            IntPtr h = OpenProcess(0x1000, false, pid);
            if (h == IntPtr.Zero) return -1;
            try { return NtQueryInformationProcess(h, 76, energy, energy.Length * 8, IntPtr.Zero) == 0 ? energy[11] : -1; }
            finally { CloseHandle(h); }
        }

        [DllImport("iphlpapi.dll")] static extern uint GetExtendedTcpTable(IntPtr table, ref int size, bool order, int family, int cls, uint zero);

        /// <summary>The open connections to other computers: which program has one, and since when. Not where to.</summary>
        public static List<KeyValuePair<int, long>> Connections()
        {
            List<KeyValuePair<int, long>> all = new List<KeyValuePair<int, long>>();
            foreach (bool six in new[] { false, true })
            {
                int size = 0, row = six ? 192 : 160, family = six ? 23 : 2;
                GetExtendedTcpTable(IntPtr.Zero, ref size, false, family, 7, 0); // 7: the connections, with their time
                IntPtr table = Marshal.AllocHGlobal(size += 16 * row); // more may come in between
                try
                {
                    if (GetExtendedTcpTable(table, ref size, false, family, 7, 0) != 0) continue;
                    byte[] far = new byte[six ? 16 : 4];
                    for (int i = 0, n = Marshal.ReadInt32(table); i < n; i++)
                    {
                        IntPtr p = IntPtr.Add(table, 8 + i * row);
                        if (Marshal.ReadInt32(p, six ? 48 : 0) != 5) continue; // 5: open
                        Marshal.Copy(IntPtr.Add(p, six ? 24 : 12), far, 0, far.Length);
                        IPAddress to = new IPAddress(far);
                        if (!IPAddress.IsLoopback(to.IsIPv4MappedToIPv6 ? to.MapToIPv4() : to)) all.Add(new KeyValuePair<int, long>(Marshal.ReadInt32(p, six ? 52 : 20), Marshal.ReadInt64(p, six ? 56 : 24)));
                    }
                }
                finally { Marshal.FreeHGlobal(table); }
            }
            return all;
        }

        /// <summary>All programs, with a single question to Windows. Not for two threads at once.</summary>
        public static List<Proc> Processes(int mySession)
        {
            int len = 1 << 20, need;
            IntPtr buf = Marshal.AllocHGlobal(len);
            try
            {
                int st;
                while ((st = NtQuerySystemInformation(5, buf, len, out need)) == unchecked((int)0xC0000004))
                {
                    Marshal.FreeHGlobal(buf);
                    buf = IntPtr.Zero; // freed only once, also when the next line fails
                    len = Math.Max(len * 2, need + 65536);
                    buf = Marshal.AllocHGlobal(len);
                }
                if (st < 0) throw new InvalidOperationException("Windows did not give the list of programs.");
                List<Proc> list = new List<Proc>();
                HashSet<string> alive = new HashSet<string>();
                IntPtr p = buf;
                while (true)
                {
                    Proc x = new Proc();
                    x.Ram = Marshal.ReadInt64(p, 8);
                    x.Created = Marshal.ReadInt64(p, 32);
                    x.Cpu = Marshal.ReadInt64(p, 40) + Marshal.ReadInt64(p, 48);
                    int chars = (ushort)Marshal.ReadInt16(p, 56) / 2;
                    IntPtr name = Marshal.ReadIntPtr(p, 64);
                    x.Name = name == IntPtr.Zero ? "" : Marshal.PtrToStringUni(name, chars);
                    x.Pid = (int)Marshal.ReadInt64(p, 80);
                    x.Parent = (int)Marshal.ReadInt64(p, 88);
                    x.Session = Marshal.ReadInt32(p, 100);
                    x.Set = Marshal.ReadInt64(p, 144);
                    x.Want = Marshal.ReadInt64(p, 200);
                    if (x.Session == mySession && x.Pid > 4)
                    {
                        string id = x.Id, path;
                        alive.Add(id);
                        if (!paths.TryGetValue(id, out path)) paths[id] = path = PathOf(x.Pid);
                        x.Path = path;
                        if (path != "") x.Net = NetOf(x.Pid);
                        string[] a = About(path);
                        x.Company = a[0];
                        x.Product = a[1];
                        x.Game = Games.Is(path);
                    }
                    list.Add(x);
                    int next = Marshal.ReadInt32(p, 0);
                    if (next == 0) break;
                    p = IntPtr.Add(p, next);
                }
                foreach (string k in paths.Keys.Where(k => !alive.Contains(k)).ToList()) paths.Remove(k);
                return list;
            }
            finally { if (buf != IntPtr.Zero) Marshal.FreeHGlobal(buf); }
        }

        /// <summary>The maker and the product of a program.</summary>
        static string[] About(string path)
        {
            string[] a;
            if (path == "") return new[] { "", "" };
            if (about.TryGetValue(path, out a)) return a;
            try
            {
                FileVersionInfo v = FileVersionInfo.GetVersionInfo(path);
                a = new[] { v.CompanyName ?? "", string.IsNullOrWhiteSpace(v.ProductName) ? v.FileDescription ?? "" : v.ProductName };
            }
            catch (Exception) { a = new[] { "", "" }; }
            return about[path] = a;
        }

        static int Owner(IntPtr h)
        {
            int pid;
            GetWindowThreadProcessId(h, out pid);
            StringBuilder c = new StringBuilder(64);
            GetClassNameW(h, c, 64);
            if (c.ToString() != "ApplicationFrameWindow") return pid;
            // Store apps live inside a shared Windows frame: find the real one.
            int real = pid;
            EnumChildWindows(h, delegate(IntPtr ch, IntPtr l)
            {
                int q;
                GetWindowThreadProcessId(ch, out q);
                if (q != pid) { real = q; return false; }
                return true;
            }, IntPtr.Zero);
            return real;
        }

        /// <summary>Programs with a window you can see, even a minimised one.</summary>
        public static HashSet<int> WithWindow()
        {
            HashSet<int> r = new HashSet<int>();
            EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                int cloak;
                if (IsWindowVisible(h) && !(DwmGetWindowAttribute(h, 14, out cloak, 4) == 0 && cloak == 1)) r.Add(Owner(h));
                return true;
            }, IntPtr.Zero);
            return r;
        }

        /// <summary>The program you are using now.</summary>
        public static int Foreground() { IntPtr h = GetForegroundWindow(); return h == IntPtr.Zero ? 0 : Owner(h); }

        struct Box { public int L, T, R, B; }
        struct Screen { public int Size; public Box All, Work; public uint Flags; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Box r);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint near);
        [DllImport("user32.dll")] static extern bool GetMonitorInfoW(IntPtr m, ref Screen s);

        /// <summary>The window in front covers its whole screen, as a game does.</summary>
        public static bool FrontFills()
        {
            IntPtr h = GetForegroundWindow();
            Box b;
            Screen s = new Screen { Size = 40 };
            return h != IntPtr.Zero && GetWindowRect(h, out b) && GetMonitorInfoW(MonitorFromWindow(h, 2), ref s) && b.L <= s.All.L && b.T <= s.All.T && b.R >= s.All.R && b.B >= s.All.B;
        }

        // ---- sound: who is playing or listening now, e.g. a call
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class DeviceEnumerator { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDeviceEnumerator { [PreserveSig] int EnumAudioEndpoints(int flow, int state, out IDevices d); }

        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevices { [PreserveSig] int GetCount(out int n); [PreserveSig] int Item(int i, out IDevice d); }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevice { [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); }

        [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISessionManager2
        {
            [PreserveSig] int GetAudioSessionControl(IntPtr a, int b, out IntPtr c);
            [PreserveSig] int GetSimpleAudioVolume(IntPtr a, int b, out IntPtr c);
            [PreserveSig] int GetSessionEnumerator(out ISessions s);
        }

        [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISessions { [PreserveSig] int GetCount(out int n); [PreserveSig] int GetSession(int i, out ISession2 s); }

        [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISession2
        {
            [PreserveSig] int GetState(out int s);
            [PreserveSig] int GetDisplayName(out IntPtr s);
            [PreserveSig] int SetDisplayName(IntPtr s, IntPtr c);
            [PreserveSig] int GetIconPath(out IntPtr s);
            [PreserveSig] int SetIconPath(IntPtr s, IntPtr c);
            [PreserveSig] int GetGroupingParam(out Guid g);
            [PreserveSig] int SetGroupingParam(ref Guid g, IntPtr c);
            [PreserveSig] int Register(IntPtr n);
            [PreserveSig] int Unregister(IntPtr n);
            [PreserveSig] int GetSessionIdentifier(out IntPtr s);
            [PreserveSig] int GetSessionInstanceIdentifier(out IntPtr s);
            [PreserveSig] int GetProcessId(out int pid);
        }

        /// <summary>null when we could not find out: then everyone may be using sound.</summary>
        public static HashSet<int> WithAudio()
        {
            HashSet<int> r = new HashSet<int>();
            List<object> com = new List<object>();
            try
            {
                object e = new DeviceEnumerator();
                com.Add(e);
                IDevices ds;
                if (((IDeviceEnumerator)e).EnumAudioEndpoints(2, 1, out ds) != 0) return null; // speakers and microphones
                com.Add(ds);
                int n;
                ds.GetCount(out n);
                for (int i = 0; i < n; i++)
                {
                    IDevice d;
                    object o;
                    ISessions ss;
                    Guid iid = typeof(ISessionManager2).GUID;
                    if (ds.Item(i, out d) != 0) continue;
                    com.Add(d);
                    if (d.Activate(ref iid, 23, IntPtr.Zero, out o) != 0) continue;
                    com.Add(o);
                    if (((ISessionManager2)o).GetSessionEnumerator(out ss) != 0) continue;
                    com.Add(ss);
                    int k;
                    ss.GetCount(out k);
                    for (int j = 0; j < k; j++)
                    {
                        ISession2 s;
                        int state, pid;
                        if (ss.GetSession(j, out s) != 0) continue;
                        com.Add(s);
                        if (s.GetState(out state) == 0 && state == 1 && s.GetProcessId(out pid) >= 0) r.Add(pid);
                    }
                }
                return r;
            }
            catch (Exception) { return null; }
            finally { foreach (object o in com) Marshal.ReleaseComObject(o); }
        }
    }

    /// <summary>Games that are in no known place. Windows keeps a list of those it has recognised, and most carry a file that says so.</summary>
    public static class Games
    {
        static readonly string[] Beside = { "steam_api64.dll", "steam_api.dll", "EOSSDK-Win64-Shipping.dll", "Galaxy64.dll", "UnityPlayer.dll" }, Top = { "game_info.xml", ".build.info", "MicrosoftGame.config" };
        static readonly string[] Not = { "\\battle.net\\", "\\gog galaxy\\", "\\ea desktop\\", "\\ubisoft game launcher\\", "\\riot client\\", "\\rockstar games\\launcher\\", "\\social club\\", "\\epic games\\launcher\\", "\\epic online services\\", "\\wargaming.net\\gamecenter\\", "\\engine\\binaries\\" };
        static readonly string Windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\";
        static readonly Dictionary<string, bool> marked = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        static HashSet<string> listed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static DateTime read;

        public static bool Is(string path)
        {
            if (path.Length < 4 || path[1] != ':' || path.StartsWith(Windows, StringComparison.OrdinalIgnoreCase)) return false;
            if (Not.Any(n => path.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0)) return false;
            if ((DateTime.UtcNow - read).Duration().TotalMinutes > 1) { read = DateTime.UtcNow; listed = List(); }
            if (listed.Contains(path)) return true;
            bool yes;
            if (!marked.TryGetValue(path, out yes)) marked[path] = yes = Marked(path);
            return yes;
        }

        static HashSet<string> List()
        {
            HashSet<string> all = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore\Children"))
                    foreach (string n in k == null ? new string[0] : k.GetSubKeyNames())
                        using (RegistryKey g = k.OpenSubKey(n))
                        {
                            string f = g == null ? null : g.GetValue("MatchedExeFullPath") as string;
                            if (!string.IsNullOrEmpty(f)) all.Add(f);
                        }
            }
            catch (Exception ex) { if (!(ex is System.Security.SecurityException || ex is UnauthorizedAccessException || ex is IOException)) throw; }
            return all;
        }

        static bool Marked(string path)
        {
            if (path.EndsWith("-Shipping.exe", StringComparison.OrdinalIgnoreCase)) return true; // how the Unreal engine names a finished game
            try
            {
                string d = Path.GetDirectoryName(path);
                if (Beside.Any(f => File.Exists(Path.Combine(d, f)))) return true;
                for (int up = 0; up < 4 && d != null && d.Length > 3; up++, d = Path.GetDirectoryName(d))
                    if (Top.Any(f => File.Exists(Path.Combine(d, f)))) return true;
            }
            catch (ArgumentException) { } // a path that makes no sense
            return false;
        }
    }

    /// <summary>One picture of the situation, compared with the previous one.</summary>
    public sealed class Scanner
    {
        readonly int session = Process.GetCurrentProcess().SessionId;
        Dictionary<string, long[]> before = new Dictionary<string, long[]>();
        readonly Dictionary<string, DateTime> fronts = new Dictionary<string, DateTime>();
        readonly Stopwatch clock = Stopwatch.StartNew();
        HashSet<int> windows = new HashSet<int>(), sound = new HashSet<int>();
        double last = -1;
        int turn;

        /// <summary>Share of the whole processor that all programs used since the last look.</summary>
        public double Busy { get; private set; }

        public List<AppGroup> Scan(DateTime now)
        {
            List<Proc> all = Native.Processes(session);
            double at = clock.Elapsed.TotalSeconds, dt = last < 0 ? 0 : at - last;
            last = at;
            Dictionary<string, long[]> next = new Dictionary<string, long[]>();
            double busy = 0;
            foreach (Proc p in all)
            {
                long[] b;
                next[p.Id] = new[] { p.Cpu, p.Net };
                if (p.Pid == 0 || dt < .05 || !before.TryGetValue(p.Id, out b)) continue;
                p.CpuShare = Math.Min(1, Math.Max(0, (p.Cpu - b[0]) / 1e7 / dt / Environment.ProcessorCount));
                if (p.Net >= 0 && b[1] >= 0) p.NetPerSec = Math.Max(0, (p.Net - b[1]) / dt);
                busy += p.CpuShare;
            }
            before = next;
            Busy = Math.Min(1, busy);

            List<AppGroup> groups = Rules.Group(all, session);
            if (turn++ % 3 == 0) { windows = Native.WithWindow(); sound = Native.WithAudio(); } // these cost more and change less
            int front = Native.Foreground();
            bool fills = Native.FrontFills();
            foreach (AppGroup g in groups)
            {
                foreach (Proc p in g.Procs)
                {
                    if (windows.Contains(p.Pid)) g.HasWindow = true;
                    if (sound == null || sound.Contains(p.Pid)) g.Audio = true;
                    if (p.Pid == front) g.Front = true;
                }
                DateTime f;
                g.Full = g.Front && fills;
                if (g.Front) fronts[g.Key] = now;
                g.LastFront = fronts.TryGetValue(g.Key, out f) ? f : default(DateTime);
            }
            foreach (string k in fronts.Keys.Where(k => groups.All(g => g.Key != k)).ToList()) fronts.Remove(k);
            return groups;
        }
    }
}
