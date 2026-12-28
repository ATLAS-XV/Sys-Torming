// Holding programs back, and letting them go again exactly as they were.
// Everything here uses what Windows offers to every user: no driver, no administrator, nothing put into other programs.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace SysTorming
{
    /// <summary>The single things that can be done to a program, each with its way back.</summary>
    public static class Act
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateJobObjectW(IntPtr sa, string name);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr OpenJobObjectW(uint access, bool inherit, string name);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr proc);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetInformationJobObject(IntPtr job, int cls, byte[] info, int len);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetProcessWorkingSetSizeEx(IntPtr h, IntPtr min, IntPtr max, uint flags);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetProcessWorkingSetSizeEx(IntPtr h, out IntPtr min, out IntPtr max, out uint flags);
        [DllImport("kernel32.dll")] static extern uint GetPriorityClass(IntPtr h);
        [DllImport("kernel32.dll")] static extern bool SetPriorityClass(IntPtr h, uint cls);
        [DllImport("kernel32.dll")] static extern bool SetProcessInformation(IntPtr h, int cls, uint[] info, int len);
        [DllImport("kernel32.dll")] static extern bool GetProcessInformation(IntPtr h, int cls, [Out] uint[] info, int len);
        [DllImport("ntdll.dll")] static extern int NtSetInformationProcess(IntPtr h, int cls, ref int v, int len);
        [DllImport("ntdll.dll")] static extern int NtQueryInformationProcess(IntPtr h, int cls, ref int v, int len, IntPtr need);
        [DllImport("ntdll.dll")] static extern int NtQueryInformationProcess(IntPtr h, int cls, [In, Out] uint[] v, int len, IntPtr need);
        [DllImport("gdi32.dll")] static extern int D3DKMTSetProcessSchedulingPriorityClass(IntPtr h, int cls);
        [DllImport("gdi32.dll")] static extern int D3DKMTGetProcessSchedulingPriorityClass(IntPtr h, out int cls);

        // ---- a job: a fence that Windows puts around programs
        public static IntPtr NewJob(string name)
        {
            IntPtr j = CreateJobObjectW(IntPtr.Zero, name);
            if (j == IntPtr.Zero) return j;
            byte[] b = new byte[144];
            BitConverter.GetBytes(0x1000u).CopyTo(b, 16); // what a program starts is free: a game must not get the limits of its launcher
            if (SetInformationJobObject(j, 9, b, b.Length)) return j;
            Native.CloseHandle(j);
            return IntPtr.Zero;
        }
        public static IntPtr OpenJob(string name) { return OpenJobObjectW(0x1F001F, false, name); }
        public static bool Put(IntPtr job, IntPtr process) { return AssignProcessToJobObject(job, process); }

        /// <summary>Share of the whole processor, 0 to 1. 0 takes the limit away.</summary>
        public static bool Cpu(IntPtr job, double share)
        {
            byte[] b = new byte[8];
            if (share > 0) { BitConverter.GetBytes(5u).CopyTo(b, 0); BitConverter.GetBytes((uint)Math.Max(1, Math.Min(10000, Math.Round(share * 10000)))).CopyTo(b, 4); }
            return SetInformationJobObject(job, 15, b, 8);
        }

        /// <summary>Bytes a second that may be sent. 0 takes the limit away.</summary>
        public static bool Net(IntPtr job, double bytes)
        {
            byte[] b = new byte[16];
            if (bytes > 0) { BitConverter.GetBytes((ulong)Math.Max(1, bytes)).CopyTo(b, 0); BitConverter.GetBytes(3u).CopyTo(b, 8); }
            return SetInformationJobObject(job, 32, b, 16);
        }

        // ---- RAM: how much of a program may be in memory at once. The rest is packed or on disk, never lost
        public static bool ReadSet(IntPtr h, out long min, out long max, out uint flags)
        {
            IntPtr a, b;
            bool ok = GetProcessWorkingSetSizeEx(h, out a, out b, out flags);
            min = a.ToInt64(); max = b.ToInt64();
            return ok;
        }
        public static bool HoldSet(IntPtr h, long max) { return SetProcessWorkingSetSizeEx(h, new IntPtr(200 << 10), new IntPtr(max), 2 | 4); }
        public static bool FreeSet(IntPtr h, long min, long max, uint flags) { return SetProcessWorkingSetSizeEx(h, new IntPtr(min), new IntPtr(max), ((flags & 1) != 0 ? 1u : 2u) | ((flags & 4) != 0 ? 4u : 8u)); }

        /// <summary>Asks Windows to take out of RAM what the program is not using. It comes back by itself when needed.</summary>
        public static bool Pack(Proc p)
        {
            IntPtr h = Native.OpenProcess(0x1100, false, p.Pid);
            if (h == IntPtr.Zero) return false;
            try { return Native.Same(h, p.Created) && SetProcessWorkingSetSizeEx(h, new IntPtr(-1), new IntPtr(-1), 0); }
            finally { Native.CloseHandle(h); }
        }

        [DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr h, uint code);
        /// <summary>Ends it at once, as Task Manager does. There is no way back from this one: what it had not saved is lost.</summary>
        public static bool End(Proc p)
        {
            IntPtr h = Native.OpenProcess(0x1001, false, p.Pid);
            if (h == IntPtr.Zero) return false;
            try { return Native.Same(h, p.Created) && TerminateProcess(h, 1); }
            finally { Native.CloseHandle(h); }
        }

        // ---- who goes first: processor, disk, memory, graphics, and running at an economical speed
        public const int Knobs = 5, KnobCpu = 0, KnobDisk = 1, KnobMemory = 2, KnobGraphics = 3, KnobEco = 4;
        public static readonly int[] Usual = { 2, 2, 5, 2, 1 }; // where every program starts
        static readonly uint[] Classes = { 0x40, 0x4000, 0x20, 0x8000, 0x80, 0x100 }; // from idle to realtime

        /// <summary>-1 when Windows will not say. Higher always means more for the program.</summary>
        public static int Get(IntPtr h, int knob)
        {
            int v = 0;
            switch (knob)
            {
                case KnobCpu: return Array.IndexOf(Classes, GetPriorityClass(h));
                case KnobDisk: return NtQueryInformationProcess(h, 33, ref v, 4, IntPtr.Zero) == 0 ? v : -1;
                case KnobMemory: return NtQueryInformationProcess(h, 39, ref v, 4, IntPtr.Zero) == 0 ? v : -1;
                case KnobGraphics: return D3DKMTGetProcessSchedulingPriorityClass(h, out v) == 0 ? v : -1;
                default:
                    uint[] e = { 1, 0, 0 };
                    bool said = GetProcessInformation(h, 4, e, 12) || NtQueryInformationProcess(h, 77, e, 12, IntPtr.Zero) == 0; // Windows 10 answers only the second
                    return !said ? -1 : (e[1] & 1) == 0 ? 1 : (e[2] & 1) != 0 ? 0 : 2; // economical, Windows decides, full speed
            }
        }

        public static bool Set(IntPtr h, int knob, int v)
        {
            switch (knob)
            {
                case KnobCpu: return v >= 0 && v < Classes.Length && SetPriorityClass(h, Classes[v]);
                case KnobDisk: return NtSetInformationProcess(h, 33, ref v, 4) == 0;
                case KnobMemory: return NtSetInformationProcess(h, 39, ref v, 4) == 0;
                case KnobGraphics: return D3DKMTSetProcessSchedulingPriorityClass(h, v) == 0;
                default: return SetProcessInformation(h, 4, v == 0 ? new uint[] { 1, 1, 1 } : v == 2 ? new uint[] { 1, 1, 0 } : new uint[] { 1, 0, 0 }, 12);
            }
        }
    }

    /// <summary>
    /// A second, tiny process that knows how everything was. Limits would outlive this program if it crashed:
    /// then the keeper lifts them. It hears of every change through a pipe, and acts when the pipe breaks.
    /// </summary>
    public sealed class Keeper
    {
        public static string Program; // Sys-Torming.exe
        readonly Dictionary<string, string> open = new Dictionary<string, string>();
        Process p;
        DateTime tried;

        public int Open { get { return open.Count; } }

        void Send(string line)
        {
            if (Program == null) return;
            try
            {
                if (p == null || p.HasExited)
                {
                    if (p != null) p.Dispose();
                    p = null;
                    if (open.Count == 0 || (DateTime.UtcNow - tried).Duration().TotalSeconds < 5) return;
                    tried = DateTime.UtcNow;
                    p = Process.Start(new ProcessStartInfo(Program, "--keeper") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, WorkingDirectory = Path.GetDirectoryName(Program) });
                    foreach (KeyValuePair<string, string> o in open) p.StandardInput.WriteLine("+" + o.Key + "\t" + o.Value);
                }
                else if (line != null) p.StandardInput.WriteLine(line);
                p.StandardInput.Flush();
            }
            catch (Exception ex) { if (!(ex is IOException || ex is InvalidOperationException || ex is System.ComponentModel.Win32Exception)) throw; }
        }

        /// <summary>Call before the change is made.</summary>
        public void Note(string key, string undo) { open[key] = undo; Send("+" + key + "\t" + undo); }
        public void Forget(string key) { if (open.Remove(key)) Send("-" + key); }
        /// <summary>Starts it again if somebody ended it.</summary>
        public void Check() { if (open.Count > 0) Send(null); }

        /// <summary>Everything is as it was: the keeper has nothing to do and leaves.</summary>
        public void Done()
        {
            if (p == null) return;
            try { p.StandardInput.Close(); } catch (IOException) { }
            p.Dispose();
            p = null;
        }

        /// <summary>The keeper's own life. Returns how many things it had to undo.</summary>
        public static int Run(TextReader pipe)
        {
            Dictionary<string, string> todo = new Dictionary<string, string>();
            Dictionary<string, IntPtr> jobs = new Dictionary<string, IntPtr>();
            string line;
            while ((line = Next(pipe)) != null)
            {
                if (line.Length < 2) continue;
                int t = line.IndexOf('\t');
                if (line[0] == '-')
                {
                    string k = line.Substring(1);
                    IntPtr j;
                    todo.Remove(k);
                    if (jobs.TryGetValue(k, out j)) { Native.CloseHandle(j); jobs.Remove(k); }
                }
                else if (line[0] == '+' && t > 0)
                {
                    string k = line.Substring(1, t - 1), what = line.Substring(t + 1);
                    todo[k] = what;
                    if (what.StartsWith("job ") && !jobs.ContainsKey(k)) { IntPtr j = Act.OpenJob(what.Substring(4)); if (j != IntPtr.Zero) jobs[k] = j; } // its name is gone once Sys-Torming is
                }
            }
            foreach (KeyValuePair<string, string> x in todo)
            {
                IntPtr j;
                if (jobs.TryGetValue(x.Key, out j)) { Act.Cpu(j, 0); Act.Net(j, 0); Native.CloseHandle(j); }
                else Undo(x.Value);
            }
            return todo.Count;
        }

        static string Next(TextReader r) { try { return r.ReadLine(); } catch (IOException) { return null; } }

        /// <summary>"set pid created min max flags" or "knob pid created which ours before"</summary>
        static void Undo(string what)
        {
            string[] f = what.Split(' ');
            long[] n = new long[f.Length];
            for (int i = 1; i < f.Length; i++) if (!long.TryParse(f[i], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out n[i])) return;
            if (f.Length != 6) return;
            IntPtr h = Native.OpenProcess(0x1700, false, (int)n[1]);
            if (h == IntPtr.Zero) return;
            try
            {
                if (!Native.Same(h, n[2])) return;
                if (f[0] == "set") Act.FreeSet(h, n[3], n[4], (uint)n[5]);
                if (f[0] == "knob" && Act.Get(h, (int)n[3]) == n[4]) Act.Set(h, (int)n[3], (int)n[5]);
            }
            finally { Native.CloseHandle(h); }
        }
    }

    /// <summary>Which graphics card a program starts on. It is Windows' own setting: Settings, Display, Graphics.</summary>
    public sealed class Cards
    {
        public static string Key = @"Software\Microsoft\DirectX\UserGpuPreferences"; // tests have their own
        const string Name = "GpuPreference=", Saver = Name + "1;";
        readonly string file;
        sealed class Was { public string Key, Old; } // Old: "" when there was nothing
        readonly Dictionary<string, Was> before = new Dictionary<string, Was>(StringComparer.OrdinalIgnoreCase);

        public Cards(string file)
        {
            this.file = file;
            try { foreach (string l in Files.Read(file)) { string[] f = l.Split('\t'); if (f.Length == 3) before[f[0]] = new Was { Key = f[1], Old = f[2] }; } }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        /// <summary>Not for Store apps, which Windows lists differently, nor for a part that many programs share.</summary>
        public static bool Can(string path) { return path.Length > 3 && path[1] == ':' && path.IndexOf("\\windowsapps\\", StringComparison.OrdinalIgnoreCase) < 0 && path.IndexOf("\\edgewebview\\", StringComparison.OrdinalIgnoreCase) < 0; }

        /// <summary>Other things in the same line stay as they are.</summary>
        public static string With(string old, string ours)
        {
            return string.Concat((old ?? "").Split(';').Where(p => p.Trim() != "" && !p.StartsWith(Name)).Select(p => p + ";")) + ours;
        }

        void Write() { Files.Write(file, before.Select(b => b.Key + "\t" + b.Value.Key + "\t" + b.Value.Old).ToList()); }

        /// <summary>The power-saving card for this file, which belongs to the program with this key.</summary>
        public void Save(string path, string key)
        {
            if (before.ContainsKey(path) || !Can(path)) return;
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Key))
            {
                string old = k.GetValue(path) as string ?? "";
                before[path] = new Was { Key = key, Old = old };
                try { Write(); } // first remember, then change
                catch (Exception) { before.Remove(path); throw; }
                k.SetValue(path, With(old, Saver));
            }
        }

        /// <summary>As it was, for the programs with these keys.</summary>
        public void Restore(Func<string, bool> which)
        {
            List<string> mine = before.Keys.Where(p => which(before[p].Key)).ToList();
            if (mine.Count == 0) return;
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Key))
                foreach (string path in mine)
                {
                    string old = before[path].Old, now = k.GetValue(path) as string;
                    if (now == With(old, Saver)) { if (old == "") k.DeleteValue(path, false); else k.SetValue(path, old); } // changed since by somebody else: theirs counts
                    before.Remove(path);
                }
            Write();
        }
    }

    /// <summary>Does to programs what the rules say, and undoes it when they no longer say so.</summary>
    public sealed class Hands
    {
        sealed class Grip
        {
            public Proc P;
            public IntPtr H;
            public Fence Fence;
            public long Min, Max, Held; // RAM as it was, and our ceiling (0: none)
            public uint Flags;
            public readonly List<long> Turns = new List<long>(); // when its internet came into our hands, when it was let go, and so on
            public readonly int[] Before = { -1, -1, -1, -1, -1 }, Ours = { -1, -1, -1, -1, -1 }; // -1: not touched
        }
        sealed class Fence { public IntPtr Job; public string Key; public double Cpu, Net; public readonly List<Grip> In = new List<Grip>(); }
        sealed class Hold
        {
            public readonly Dictionary<string, Grip> Grips = new Dictionary<string, Grip>();
            public readonly List<Fence> Fences = new List<Fence>();
            public readonly Throttle Throttle = new Throttle();
            public string Problem = "";
            public bool Net;
        }

        readonly Dictionary<string, Hold> holds = new Dictionary<string, Hold>();
        public readonly Keeper Keeper = new Keeper();
        List<KeyValuePair<int, long>> open; // connections, looked up at most once a round
        readonly string tag = Guid.NewGuid().ToString("N").Substring(0, 12);
        int number;

        public bool NetHeld(string key) { Hold h; return holds.TryGetValue(key, out h) && h.Net; }
        /// <summary>Why a limit does not work for this program, or "".</summary>
        public string Problem(string key) { Hold h; return holds.TryGetValue(key, out h) ? h.Problem : ""; }
        public int Count { get { return holds.Values.Count(h => h.Grips.Count > 0); } }

        const int Inherited = Act.KnobMemory; // the first three pass from a program to what it starts

        static int[] Wanted(Wish w, bool launcher)
        {
            int[] k = { -1, -1, -1, -1, -1 };
            if (w.Level == Level.Low) { k[Act.KnobGraphics] = 1; k[Act.KnobEco] = 0; }
            if (w.Level == Level.Low && !launcher) { k[Act.KnobCpu] = 1; k[Act.KnobDisk] = 1; k[Act.KnobMemory] = 2; } // a game must not be born slow because its launcher is
            if (w.Behind && k[Act.KnobCpu] < 0) k[Act.KnobCpu] = 1;
            if (w.Level == Level.High) { k[Act.KnobCpu] = 3; k[Act.KnobGraphics] = 3; k[Act.KnobEco] = 2; } // a laptop slows down what is not in front: not this one
            if (w.Card == Card.Last) k[Act.KnobGraphics] = 0;
            return k;
        }

        sealed class Low { public long Created; public DateTime Seen; public int[] Before = { -1, -1, -1 }, Ours = { -1, -1, -1 }; }
        readonly Dictionary<int, Low> lows = new Dictionary<int, Low>(); // programs held low now, or a moment ago
        HashSet<string> seen = new HashSet<string>();

        /// <summary>What a program starts while it is held low is born low. Nobody asked for that, so it gets the ordinary values back.</summary>
        void Heal(IList<AppGroup> groups)
        {
            DateTime now = DateTime.UtcNow;
            foreach (Hold hold in holds.Values)
                foreach (Grip x in hold.Grips.Values)
                {
                    Low l = null;
                    for (int k = 0; k <= Inherited; k++)
                    {
                        if (x.Before[k] <= x.Ours[k]) continue; // not held, or not lower than before
                        if (l == null && (!lows.TryGetValue(x.P.Pid, out l) || l.Created != x.P.Created)) lows[x.P.Pid] = l = new Low { Created = x.P.Created };
                        l.Before[k] = x.Before[k]; l.Ours[k] = x.Ours[k]; l.Seen = now;
                    }
                }
            foreach (int pid in lows.Keys.Where(p => now - lows[p].Seen > TimeSpan.FromMinutes(1)).ToList()) lows.Remove(pid);
            HashSet<string> next = new HashSet<string>();
            foreach (AppGroup g in groups)
                foreach (Proc p in g.Procs)
                {
                    next.Add(p.Id);
                    Low up;
                    if (g.Id.Lock != null || seen.Contains(p.Id) || !lows.TryGetValue(p.Parent, out up) || up.Created > p.Created) continue;
                    IntPtr h = Native.OpenProcess(0x1700, false, p.Pid);
                    if (h == IntPtr.Zero) continue;
                    if (Native.Same(h, p.Created)) for (int k = 0; k <= Inherited; k++) if (up.Before[k] >= 0 && Act.Get(h, k) == up.Ours[k]) Act.Set(h, k, up.Before[k]);
                    Native.CloseHandle(h);
                }
            seen = next;
        }

        public void Apply(IList<AppGroup> groups, Func<AppGroup, Wish> wish)
        {
            Heal(groups);
            open = null;
            HashSet<string> live = new HashSet<string>();
            foreach (AppGroup g in groups)
            {
                live.Add(g.Key);
                if (g.Id.Lock != null) continue; // second safety: what is locked is never even opened
                One(g, wish(g));
            }
            foreach (string k in holds.Keys.Where(k => !live.Contains(k)).ToList()) { foreach (Grip x in holds[k].Grips.Values.ToList()) Gone(holds[k], x); holds.Remove(k); }
            Keeper.Check();
        }

        void One(AppGroup g, Wish w)
        {
            Hold hold;
            if (!holds.TryGetValue(g.Key, out hold))
            {
                if (!w.Any) return;
                holds[g.Key] = hold = new Hold();
            }
            Dictionary<string, Proc> now = g.Procs.ToDictionary(p => p.Id);
            foreach (Grip x in hold.Grips.Values.Where(x => !now.ContainsKey(x.P.Id)).ToList()) Gone(hold, x);
            hold.Problem = "";
            int denied = 0;
            foreach (Proc p in g.Procs)
            {
                Grip x;
                if (hold.Grips.TryGetValue(p.Id, out x)) { x.P = p; continue; }
                if (!w.Any) continue;
                IntPtr h = Native.OpenProcess(0x1701, false, p.Pid); // query, set information, set quota, and what a job asks for
                if (h == IntPtr.Zero) { denied++; continue; }
                if (!Native.Same(h, p.Created)) { Native.CloseHandle(h); continue; }
                hold.Grips[p.Id] = new Grip { P = p, H = h };
            }
            if (denied > 0 && hold.Grips.Count == 0) { hold.Problem = "Windows does not allow it: this app runs as administrator|Δεν το επιτρέπουν τα Windows: η εφαρμογή τρέχει ως διαχειριστής"; return; }

            List<Grip> all = hold.Grips.Values.ToList();
            Priorities(all, Wanted(w, g.Id.Launcher));
            Ram(all, w.Ram);
            Fences(hold, all, w);
            hold.Net = w.Net != 0;
        }

        // ---- who goes first
        void Priorities(List<Grip> all, int[] want)
        {
            foreach (Grip x in all)
                for (int k = 0; k < Act.Knobs; k++)
                {
                    if (x.Ours[k] == want[k]) continue; // if the program changed it since, we do not fight over it
                    Loose(x, k);
                    if (want[k] < 0) continue;
                    int now = Act.Get(x.H, k);
                    x.Ours[k] = want[k];
                    if (now < 0 || (want[k] < Act.Usual[k] ? now < want[k] : now != Act.Usual[k])) continue; // it already asks for less by itself; and what chose its own place, like the hidden tabs of a browser, is not raised
                    Keeper.Note("k" + k + ":" + x.P.Id, string.Format(CultureInfo.InvariantCulture, "knob {0} {1} {2} {3} {4}", x.P.Pid, x.P.Created, k, want[k], now));
                    if (Act.Set(x.H, k, want[k])) x.Before[k] = now; else Keeper.Forget("k" + k + ":" + x.P.Id);
                }
        }

        void Loose(Grip x, int k)
        {
            if (x.Before[k] >= 0)
            {
                if (Act.Get(x.H, k) == x.Ours[k]) Act.Set(x.H, k, x.Before[k]);
                Keeper.Forget("k" + k + ":" + x.P.Id);
            }
            x.Before[k] = x.Ours[k] = -1;
        }

        // ---- RAM
        void Ram(List<Grip> all, int mb)
        {
            if (mb <= 0) { foreach (Grip x in all) LooseRam(x); return; }
            // who has asked Windows for more memory gets more of the room
            double[] part = Share.Split((double)mb * 1048576, all.Select(x => (double)Math.Max(x.P.Want, x.P.Ram)).ToList(), 12 << 20);
            for (int i = 0; i < all.Count; i++)
            {
                Grip x = all[i];
                // the ceiling also counts what programs share with each other, and that is not what the user means by their RAM
                long max = (long)part[i] + Math.Min(96L << 20, Math.Max(4L << 20, x.P.Set - x.P.Ram));
                if (x.Held > 0 && Math.Abs(max - x.Held) < x.Held * .07) continue;
                if (x.Held == 0)
                {
                    if (!Act.ReadSet(x.H, out x.Min, out x.Max, out x.Flags)) continue;
                    Keeper.Note("s:" + x.P.Id, string.Format(CultureInfo.InvariantCulture, "set {0} {1} {2} {3} {4}", x.P.Pid, x.P.Created, x.Min, x.Max, x.Flags));
                }
                if (Act.HoldSet(x.H, max)) x.Held = max; else if (x.Held == 0) Keeper.Forget("s:" + x.P.Id);
            }
        }

        void LooseRam(Grip x)
        {
            if (x.Held == 0) return;
            Act.FreeSet(x.H, x.Min, x.Max, x.Flags);
            x.Held = 0;
            Keeper.Forget("s:" + x.P.Id);
        }

        // ---- processor and internet
        // Bytes a second: as good as open, and as good as shut. Every answer that a download still sends calls for more, up to a MB at once: at 20 that
        // happened in every other try, at 8 in none. At 1 the connections did not come back afterwards
        const double Wide = 1e9, Drop = 8;
        void Fences(Hold hold, List<Grip> all, Wish w)
        {
            if (w.Cpu <= 0 && w.Net == 0 && !w.Ready)
            {
                foreach (Fence f in hold.Fences) Open(f);
                return;
            }
            int refused = 0;
            foreach (Grip x in all.Where(x => x.Fence == null))
            {
                // One fence for all is best. A piece that already sits in a fence of its own, as in a browser, only fits into a new one.
                Fence f = hold.Fences.FirstOrDefault();
                if (f != null && Act.Put(f.Job, x.H)) { f.In.Add(x); x.Fence = f; continue; }
                string name = "Local\\Sys-Torming-" + tag + "-" + ++number;
                Fence own = new Fence { Key = "j:" + number, Job = Act.NewJob(name) };
                if (own.Job == IntPtr.Zero) { refused++; continue; }
                Keeper.Note(own.Key, "job " + name);
                if (!Act.Put(own.Job, x.H)) { Native.CloseHandle(own.Job); Keeper.Forget(own.Key); refused++; continue; }
                own.In.Add(x); x.Fence = own;
                hold.Fences.Add(own);
            }
            if (refused > 0 && hold.Fences.Count == 0) { hold.Problem = "Windows does not allow it for this app|Δεν το επιτρέπουν τα Windows για αυτή την εφαρμογή"; return; }

            double[] part = w.Cpu > 0 ? Share.Split(w.Cpu / 100.0, hold.Fences.Select(f => f.In.Sum(x => x.P.CpuShare)).ToList(), .002) : null;
            double rate = all.Sum(x => x.P.NetPerSec), up = w.Net == Limit.Paused ? Drop : w.Net > 0 ? hold.Throttle.Step(rate, w.Net * 1024.0) : w.Ready ? Wide : 0;
            if (w.Net == Limit.Paused) hold.Throttle.Shut(rate); else if (w.Net <= 0) hold.Throttle.Rest();
            for (int i = 0; i < hold.Fences.Count; i++)
            {
                Fence f = hold.Fences[i];
                double cpu = part == null ? 0 : part[i];
                // Windows makes a program pay back what it used before: from full speed straight to a low limit, it would stand still for some seconds. So it comes down in steps, except when there is danger
                if (cpu > 0 && !w.Behind) cpu = Math.Max(cpu, Math.Min(1, f.In.Sum(x => x.P.CpuShare) / 3));
                if (cpu != f.Cpu && (cpu == 0 || f.Cpu == 0 || Math.Abs(cpu - f.Cpu) > f.Cpu * .04) && Act.Cpu(f.Job, cpu)) f.Cpu = cpu;
                if (up != f.Net && Act.Net(f.Job, up)) f.Net = up;
                Mark(f);
                if (up > 0 && f.Net == 0) hold.Problem = "This Windows cannot limit internet|Αυτά τα Windows δεν μπορούν να περιορίσουν το internet";
            }
            if (w.Net > 0 && hold.Throttle.Failing) hold.Problem = "Connections from before the limit are still free. Restart the app to hold them too|Οι συνδέσεις που ήταν ήδη ανοιχτές μένουν ελεύθερες. Κάνε επανεκκίνηση στην εφαρμογή για να τις πιάσει"; // a VPN can cause the same
            if (w.Net == Limit.Paused && hold.Problem == "" && (hold.Throttle.Failing || Stays(all))) hold.Problem = "Connections from before are still open. Restart the app to cut them off too|Οι συνδέσεις που ήταν ήδη ανοιχτές δεν κόπηκαν. Κάνε επανεκκίνηση στην εφαρμογή για να κοπούν";
        }

        /// <summary>Is there a connection from before we held it? Windows leaves those free, and only an administrator could close them.</summary>
        bool Stays(List<Grip> all)
        {
            if (open == null) open = Native.Connections();
            return all.Any(x => open.Any(c => c.Key == x.P.Pid && c.Value >= x.P.Created && !Throttle.Ours(x.Turns, c.Value)));
        }

        static void Mark(Fence f) { foreach (Grip x in f.In) if (f.Net > 0 == (x.Turns.Count % 2 == 0)) x.Turns.Add(DateTime.UtcNow.ToFileTimeUtc()); }

        static void Open(Fence f)
        {
            if (f.Cpu > 0 && Act.Cpu(f.Job, 0)) f.Cpu = 0;
            if (f.Net > 0 && Act.Net(f.Job, 0)) f.Net = 0;
            Mark(f);
        }

        /// <summary>The process ended.</summary>
        void Gone(Hold hold, Grip x)
        {
            for (int k = 0; k < Act.Knobs; k++) if (x.Before[k] >= 0) Keeper.Forget("k" + k + ":" + x.P.Id);
            if (x.Held > 0) Keeper.Forget("s:" + x.P.Id);
            if (x.Fence != null)
            {
                x.Fence.In.Remove(x);
                if (x.Fence.In.Count == 0) { hold.Fences.Remove(x.Fence); Open(x.Fence); Native.CloseHandle(x.Fence.Job); Keeper.Forget(x.Fence.Key); }
            }
            Native.CloseHandle(x.H);
            hold.Grips.Remove(x.P.Id);
        }

        /// <summary>Everything as it was before.</summary>
        public void Release()
        {
            foreach (Hold hold in holds.Values)
                foreach (Grip x in hold.Grips.Values.ToList())
                {
                    for (int k = 0; k < Act.Knobs; k++) Loose(x, k);
                    LooseRam(x);
                    Gone(hold, x);
                }
            holds.Clear();
            Keeper.Done();
        }
    }
}
