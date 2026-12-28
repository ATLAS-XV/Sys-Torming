// Electricity: what the parts of the PC use (Sensors), what that means for the whole and for each program (Meter),
// and what it adds up to over hours, days and months (Book).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace SysTorming
{
    /// <summary>What the PC itself says at one moment. -1: it does not say.</summary>
    public sealed class Reading
    {
        public double Cpu = -1, Graphics = -1, Dram = -1; // watts. Cpu includes the graphics built into it, which is also given apart
        public double Card = -1; // the separate graphics card
        public bool CardChip;    // its watts are those of the chip alone, without the memory and the fans on the card
        public double CardUse;   // 0 to 1
        public bool HasCard, HasBattery, OnBattery, Laptop;
        public double Drain = -1, Charge; // watts out of and into the battery
        public Dictionary<int, double[]> Gpu = new Dictionary<int, double[]>(); // per process: share of the built-in one, of the card, and what Task Manager would show
        public List<Warm> Warm = new List<Warm>(); // the temperatures it gives
    }

    public sealed class Power
    {
        public double Total, Cpu, Ram, Card, Rest, Loss, Charging;
        public double Base; // what no program causes: an idle processor, screen, board, losses
        public bool CpuMeasured, CardMeasured, CardChip, HasCard, RestKnown, FromBattery, OnBattery;
    }

    /// <summary>From readings to watts for the PC and for each program.</summary>
    public sealed class Meter
    {
        const double Charger = 0.88; // what a power supply passes on; the rest becomes heat
        double idleCpu = -1, idleCard = -1, drain = -1, learning;
        public double Learned; // watts of everything without a meter, found while on battery
        public bool HasLearned;

        /// <summary>The user's own value counts first, then what the battery taught, then a usual one.</summary>
        public static double RestOf(Settings s, bool laptop) { return s.Rest > 0 ? s.Rest : laptop ? 9 : 35; }

        /// <summary>From what a meter at the wall socket shows to the part we cannot read.</summary>
        public static double RestFrom(double wall, Power p) { return Math.Max(1, Math.Min(500, wall * Charger - p.Cpu - p.Ram - p.Card - p.Charging)); }

        public Power Step(Reading r, IList<AppGroup> groups, double busy, Settings s, double dt)
        {
            Power p = new Power { HasCard = r.HasCard, OnBattery = r.OnBattery, Charging = r.Charge, CpuMeasured = r.Cpu >= 0, CardMeasured = r.Card >= 0, CardChip = r.Card >= 0 && r.CardChip };
            // without a meter in the processor: from how busy it is. A guess, and shown as one
            p.Cpu = r.Cpu >= 0 ? r.Cpu : r.Laptop ? 3 + 30 * Math.Pow(busy, .8) : 12 + 70 * Math.Pow(busy, .8);
            p.Ram = r.Dram >= 0 ? r.Dram : 2;
            p.Card = !r.HasCard ? 0 : r.Card >= 0 ? r.Card : r.Laptop ? 60 * r.CardUse : 12 + 150 * r.CardUse;
            double known = p.Cpu + p.Ram + p.Card, rest = RestOf(s, r.Laptop);

            if (r.OnBattery && r.Drain > 0)
            {
                // The battery knows the whole. It reports slowly, so it corrects the part we cannot read instead of being shown raw.
                double now = Math.Max(1, r.Drain - known);
                drain = drain < 0 ? now : drain + (now - drain) * (1 - Math.Exp(-dt / 45));
                rest = drain;
                p.FromBattery = true;
                learning += dt;
                if (r.Cpu >= 0 && learning > 180 && drain < 80) { Learned = drain; HasLearned = true; }
            }
            else { drain = -1; learning = 0; }

            p.Rest = rest;
            p.RestKnown = p.FromBattery || s.Rest > 0;
            double inside = known + rest;
            p.Loss = r.OnBattery ? 0 : inside / Charger - inside;
            p.Total = inside + p.Loss;

            // Each program pays for what the processor and the card use above idling, by its part of the work.
            double cpu = Math.Max(0, p.Cpu - Math.Max(0, r.Graphics));
            idleCpu = Idle(idleCpu, cpu, r.Laptop ? 3 : 12, busy < .06, cpu * (1 - 6 * busy), dt);
            idleCard = Idle(idleCard, p.Card, r.Laptop ? 5 : 12, r.CardUse < .02, p.Card, dt);
            double workCpu = Math.Max(0, cpu - idleCpu), workCard = Math.Max(0, p.Card - idleCard), workGraphics = Math.Max(0, r.Graphics);
            double sumCpu = groups.Sum(g => g.CpuShare), sumIn = r.Gpu.Values.Sum(v => v[0]), sumCard = r.Gpu.Values.Sum(v => v[1]);
            double given = 0;
            foreach (AppGroup g in groups)
            {
                double w = sumCpu > .0005 ? workCpu * g.CpuShare / sumCpu : 0;
                foreach (Proc q in g.Procs)
                {
                    double[] v;
                    if (!r.Gpu.TryGetValue(q.Pid, out v)) continue;
                    q.GpuShare = v[2];
                    if (sumIn > .001) w += workGraphics * v[0] / sumIn;
                    if (sumCard > .001) w += workCard * v[1] / sumCard;
                }
                g.Watts = w;
                given += w;
            }
            p.Base = Math.Max(0, p.Total - given);
            return p;
        }

        /// <summary>What it uses while doing nothing. A usual value first, then learned, but only in quiet moments: after hours of play the game must still pay for its own watts.</summary>
        static double Idle(double idle, double now, double usual, bool quiet, double seen, double dt)
        {
            if (idle < 0) return Math.Min(usual, now);
            return Math.Min(now, quiet ? idle + (seen - idle) * (1 - Math.Exp(-dt / 60)) : idle);
        }
    }

    public sealed class Bar { public DateTime At; public double Wh, Hours; }

    /// <summary>What was used, hour by hour, and by which program each day.</summary>
    public sealed class Book
    {
        const string H = "yyyy-MM-ddTHH", D = "yyyy-MM-dd";
        const int KeepDays = 800, KeepAppDays = 62, KeepApps = 25;
        static readonly CultureInfo C = CultureInfo.InvariantCulture;
        readonly SortedDictionary<DateTime, double[]> hours = new SortedDictionary<DateTime, double[]>(); // Wh, seconds the PC was on
        readonly SortedDictionary<DateTime, Dictionary<string, double>> apps = new SortedDictionary<DateTime, Dictionary<string, double>>();
        readonly Dictionary<string, string> names = new Dictionary<string, string>();

        static DateTime Hour(DateTime t) { return new DateTime(t.Year, t.Month, t.Day, t.Hour, 0, 0); }

        /// <summary>A long gap means that the PC slept, and is not counted.</summary>
        public void Add(DateTime now, double dt, Power p, IList<AppGroup> groups)
        {
            if (dt <= 0 || dt > 15) return;
            double[] h;
            DateTime t = Hour(now);
            if (!hours.TryGetValue(t, out h)) hours[t] = h = new double[2];
            h[0] += p.Total * dt / 3600; h[1] += dt;
            Dictionary<string, double> day;
            if (!apps.TryGetValue(now.Date, out day)) apps[now.Date] = day = new Dictionary<string, double>();
            foreach (AppGroup g in groups)
            {
                if (g.Watts < .02 || g.Id.Lock != null && !g.Id.Game && g.Key != "windows") continue;
                double w;
                day.TryGetValue(g.Key, out w);
                day[g.Key] = w + g.Watts * dt / 3600;
                names[g.Key] = g.Name;
            }
        }

        double Sum(DateTime from, DateTime to) { return hours.Where(h => h.Key >= from && h.Key < to).Sum(h => h.Value[0]); }
        public double Today(DateTime now) { return Sum(now.Date, now.Date.AddDays(1)); }
        public double Month(DateTime now) { DateTime m = new DateTime(now.Year, now.Month, 1); return Sum(m, m.AddMonths(1)); }
        public DateTime First { get { return hours.Count == 0 ? DateTime.Now : hours.Keys.First(); } }

        /// <summary>A month at the pace of the last days, or -1 while there is too little to say.</summary>
        public double PerMonth(DateTime now)
        {
            List<double> d = Enumerable.Range(1, 14).Select(i => Sum(now.Date.AddDays(-i), now.Date.AddDays(1 - i))).ToList();
            int span = hours.Count == 0 ? 0 : Math.Min(14, (int)(now.Date - First.Date).TotalDays);
            return span < 3 ? -1 : d.Take(span).Sum() / span * 30.4;
        }

        List<Bar> Bars(int n, Func<int, DateTime> start)
        {
            List<Bar> r = new List<Bar>();
            for (int i = n - 1; i >= 0; i--)
            {
                DateTime a = start(i), b = start(i - 1);
                List<double[]> x = hours.Where(h => h.Key >= a && h.Key < b).Select(h => h.Value).ToList();
                r.Add(new Bar { At = a, Wh = x.Sum(v => v[0]), Hours = x.Sum(v => v[1]) / 3600 });
            }
            return r;
        }
        public List<Bar> Hours(DateTime now) { DateTime h = Hour(now); return Bars(24, i => h.AddHours(-i)); }
        public List<Bar> Days(DateTime now) { return Bars(30, i => now.Date.AddDays(-i)); }
        public List<Bar> Months(DateTime now) { DateTime m = new DateTime(now.Year, now.Month, 1); return Bars(12, i => m.AddMonths(-i)); }

        /// <summary>The programs that used most since a day.</summary>
        public List<KeyValuePair<string, double>> Top(DateTime from, int n)
        {
            return apps.Where(a => a.Key >= from.Date).SelectMany(a => a.Value).GroupBy(a => a.Key).Select(g => new KeyValuePair<string, double>(NameOf(g.Key), g.Sum(x => x.Value))).OrderByDescending(x => x.Value).Take(n).ToList();
        }
        string NameOf(string key) { string s; return names.TryGetValue(key, out s) ? s : key; }

        public void Clear() { hours.Clear(); apps.Clear(); names.Clear(); }

        public static Book Load(string file)
        {
            Book b = new Book();
            try
            {
                foreach (string line in Files.Read(file))
                {
                    string[] f = line.Split('\t');
                    DateTime t;
                    double a, s;
                    if (f[0] == "h" && f.Length == 4 && DateTime.TryParseExact(f[1], H, C, DateTimeStyles.None, out t) && Read(f[2], out a) && Read(f[3], out s)) b.hours[t] = new[] { a, Math.Min(3700, s) };
                    if (f[0] == "a" && f.Length == 4 && DateTime.TryParseExact(f[1], D, C, DateTimeStyles.None, out t) && Read(f[2], out a))
                    {
                        if (!b.apps.ContainsKey(t)) b.apps[t] = new Dictionary<string, double>();
                        b.apps[t][f[3]] = a;
                    }
                    if (f[0] == "n" && f.Length == 3) b.names[f[1]] = f[2];
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return b;
        }

        static bool Read(string s, out double d) { return double.TryParse(s, NumberStyles.Float, C, out d) && d >= 0 && d < 1e7; }
        static string Clean(string s) { return s.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' '); }

        public void Save(string file, DateTime now)
        {
            foreach (DateTime t in hours.Keys.Where(k => k < now.AddDays(-KeepDays)).ToList()) hours.Remove(t);
            foreach (DateTime t in apps.Keys.Where(k => k < now.AddDays(-KeepAppDays)).ToList()) apps.Remove(t);
            foreach (DateTime t in apps.Keys.Where(k => k < now.Date && apps[k].Count > KeepApps).ToList()) apps[t] = apps[t].OrderByDescending(a => a.Value).Take(KeepApps).ToDictionary(a => a.Key, a => a.Value);
            HashSet<string> used = new HashSet<string>(apps.Values.SelectMany(a => a.Keys));
            Files.Write(file, hours.Select(h => "h\t" + h.Key.ToString(H, C) + "\t" + h.Value[0].ToString("0.###", C) + "\t" + h.Value[1].ToString("0", C))
                .Concat(apps.SelectMany(d => d.Value.Select(a => "a\t" + d.Key.ToString(D, C) + "\t" + a.Value.ToString("0.####", C) + "\t" + Clean(a.Key))))
                .Concat(names.Where(n => used.Contains(n.Key)).Select(n => "n\t" + Clean(n.Key) + "\t" + Clean(n.Value))).ToList());
        }

        /// <summary>For a spreadsheet.</summary>
        public void Export(string file, Settings s)
        {
            string sep = L.Culture.NumberFormat.NumberDecimalSeparator == "," ? ";" : ",";
            File.WriteAllLines(file, new[] { string.Join(sep, L.T("Hour|Ώρα"), "kWh", L.T("Minutes on|Λεπτά σε λειτουργία"), L.T("Cost|Κόστος") + " (" + s.Money + ")") }
                .Concat(hours.Select(h => string.Join(sep, h.Key.ToString("yyyy-MM-dd HH:mm", C), (h.Value[0] / 1000).ToString("0.0000", L.Culture), (h.Value[1] / 60).ToString("0", L.Culture), (h.Value[0] / 1000 * s.Price).ToString("0.0000", L.Culture)))), new UTF8Encoding(true));
        }
    }

    /// <summary>
    /// The watts of separate AMD cards, from the library that comes with AMD's driver. It only reads, and needs no administrator.
    /// The copy in System32 can be left over from another version of the driver. Then it knows the card but not its watts, so the one next to the driver that runs is asked first.
    /// </summary>
    public sealed class Amd
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadLibraryExW(string file, IntPtr none, uint flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, BestFitMapping = false)] static extern IntPtr GetProcAddress(IntPtr lib, string name);

        delegate IntPtr RoomCall(int bytes);
        delegate int OpenCall(RoomCall room, int connected, out IntPtr adl);
        delegate int CloseCall(IntPtr adl);
        delegate int CountCall(IntPtr adl, out int n);
        delegate int ListCall(IntPtr adl, [Out] byte[] list, int size);
        delegate int KindCall(IntPtr adl, int card, out int kind, out int valid);
        delegate int LogCall(IntPtr adl, int card, [In, Out] int[] log);
        delegate int PowerCall(IntPtr adl, int card, int which, out int value);

        static readonly RoomCall Room = delegate(int bytes) { return Marshal.AllocCoTaskMem(bytes); }; // the library keeps it, so it must stay alive

        public const int Entry = 1572, AtBus = 264, AtId = 1312; // one line of its list of cards, and where in it the place of the card and its name in Windows are
        const int Chip = 23, Board = 73; // sensors in the log

        readonly List<string> files; // the libraries to try
        readonly ICollection<string> kinds; // "VEN_1002&DEV_67DF" of each separate card
        int at;
        bool answered;
        IntPtr adl;
        CloseCall close;
        LogCall log;
        PowerCall power;
        List<int> mine;

        /// <summary>No library here says anything about a separate card, and none ever will.</summary>
        public bool Never { get { return at >= files.Count; } }
        /// <summary>What it gave last was the chip alone, not the whole card.</summary>
        public bool ChipOnly { get; private set; }

        public Amd(IEnumerable<string> files, ICollection<string> kinds) { this.files = files.Distinct(StringComparer.OrdinalIgnoreCase).ToList(); this.kinds = kinds; }

        /// <summary>Watts of all of them together, or -1.</summary>
        public double Read()
        {
            for (; at < files.Count; at++)
            {
                double w = adl != IntPtr.Zero || Open(files[at]) ? Ask() : -1;
                if (w > 0) { answered = true; return w; }
                Close();
                if (answered) return -1; // it worked before: perhaps the driver starts again, so this one is asked again later
            }
            return -1;
        }

        static T Call<T>(IntPtr lib, string name) where T : class
        {
            IntPtr p = GetProcAddress(lib, name);
            return p == IntPtr.Zero ? null : (T)(object)Marshal.GetDelegateForFunctionPointer(p, typeof(T));
        }

        bool Open(string file)
        {
            IntPtr lib = LoadLibraryExW(file, IntPtr.Zero, 0x900); // what it needs itself comes only from its own folder and from System32
            if (lib == IntPtr.Zero) return false;
            OpenCall open = Call<OpenCall>(lib, "ADL2_Main_Control_Create");
            CountCall count = Call<CountCall>(lib, "ADL2_Adapter_NumberOfAdapters_Get");
            ListCall list = Call<ListCall>(lib, "ADL2_Adapter_AdapterInfo_Get");
            KindCall kind = Call<KindCall>(lib, "ADL2_Adapter_ASICFamilyType_Get");
            close = Call<CloseCall>(lib, "ADL2_Main_Control_Destroy");
            log = Call<LogCall>(lib, "ADL2_New_QueryPMLogData_Get"); // newer cards
            power = Call<PowerCall>(lib, "ADL2_Overdrive6_CurrentPower_Get"); // older ones
            if (open == null || close == null || count == null || list == null || log == null && power == null) return false;
            if (open(Room, 1, out adl) != 0) { adl = IntPtr.Zero; return false; }
            int n;
            if (count(adl, out n) != 0 || n <= 0 || n > 1000) return false;
            byte[] all = new byte[n * Entry];
            if (list(adl, all, all.Length) != 0) return false;
            mine = Mine(all, kinds).Where(c => { int k, valid; return kind == null || kind(adl, c, out k, out valid) != 0 || (k & valid & 1) != 0; }).ToList(); // 1: a card of its own, not a part of the processor
            return mine.Count > 0;
        }

        /// <summary>The list has a line for each output of a card. This takes one for each card.</summary>
        public static List<int> Mine(byte[] all, ICollection<string> kinds)
        {
            Dictionary<string, int> r = new Dictionary<string, int>();
            for (int i = 0; i + Entry <= all.Length; i += Entry)
            {
                string id = Encoding.ASCII.GetString(all, i + AtId, 256).Split('\0')[0], place = BitConverter.ToString(all, i + AtBus, 12); // bus, device, function
                if (!r.ContainsKey(place) && kinds.Any(k => id.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0)) r[place] = BitConverter.ToInt32(all, i + 4);
            }
            return r.Values.ToList();
        }

        /// <summary>Watts in a log of sensors: its length, and then for each sensor whether it is there and what it says. The whole card if it knows that, or else the chip.</summary>
        public static double FromLog(int[] log, out bool chip)
        {
            chip = false;
            if (log[1 + 2 * Board] != 0 && log[2 + 2 * Board] > 0) return log[2 + 2 * Board];
            chip = true;
            return log[1 + 2 * Chip] != 0 && log[2 + 2 * Chip] > 0 ? log[2 + 2 * Chip] : -1;
        }

        double Ask()
        {
            double sum = 0;
            ChipOnly = false;
            foreach (int c in mine)
            {
                int[] all = new int[1024]; // twice what it fills today
                bool chip = true;
                double w = log != null && log(adl, c, all) == 0 ? FromLog(all, out chip) : -1;
                int v;
                if (w < 0 && power != null && power(adl, c, 0, out v) == 0) { chip = true; w = v / 256.0; }
                if (w < 0 || w > 2000) return -1;
                sum += w;
                ChipOnly |= chip;
            }
            return sum;
        }

        /// <summary>Lets go of the card, so that it may sleep. The next question opens it again.</summary>
        public void Close() { if (adl != IntPtr.Zero) { close(adl); adl = IntPtr.Zero; } }
    }

    /// <summary>Asks Windows and the graphics driver. Everything here may be missing on another PC, and then it says -1.</summary>
    public sealed class Sensors : IDisposable
    {
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhOpenQueryW(string src, IntPtr user, out IntPtr q);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhAddEnglishCounterW(IntPtr q, string path, IntPtr user, out IntPtr c);
        [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(IntPtr q);
        [DllImport("pdh.dll")] static extern uint PdhCloseQuery(IntPtr q);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhGetFormattedCounterArrayW(IntPtr c, uint fmt, ref uint size, out uint count, IntPtr buf);

        [DllImport("nvml.dll")] static extern int nvmlInit_v2();
        [DllImport("nvml.dll")] static extern int nvmlShutdown();
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetCount_v2(out uint n);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetHandleByIndex_v2(uint i, out IntPtr d);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetPowerUsage(IntPtr d, out uint mw);

        [StructLayout(LayoutKind.Sequential)] struct BatteryState { public byte Ac, Present, Charging, Discharging, S1, S2, S3, Tag; public uint Max, Remaining; public int Rate; public uint Estimated, Alert1, Alert2; }
        [DllImport("powrprof.dll")] static extern int CallNtPowerInformation(int level, IntPtr i, int il, out BatteryState o, int ol);

        [StructLayout(LayoutKind.Sequential)] struct PropKey { public Guid Fmt; public uint Pid; }
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_ID_List_SizeW(out uint len, string filter, uint flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_ID_ListW(string filter, [Out] char[] buf, uint len, uint flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Locate_DevNodeW(out uint inst, string id, uint flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_DevNode_PropertyW(uint inst, ref PropKey key, out uint type, [Out] byte[] buf, ref uint size, uint flags);

        [StructLayout(LayoutKind.Sequential)] struct OpenLuid { public uint Low; public int High; public uint Adapter; }
        [StructLayout(LayoutKind.Sequential)] struct Query { public uint Adapter, Type; public IntPtr Data; public uint Size; }
        [DllImport("gdi32.dll")] static extern int D3DKMTOpenAdapterFromLuid(ref OpenLuid o);
        [DllImport("gdi32.dll")] static extern int D3DKMTQueryAdapterInfo(ref Query q);
        [DllImport("gdi32.dll")] static extern int D3DKMTCloseAdapter(ref uint adapter);

        /// <summary>Graphics that may know how warm they are.</summary>
        sealed class Chip
        {
            public long Luid;
            public string Id, Name; // "VEN_1002&DEV_67DF"
            public bool Own; // a card of its own, not a part of the processor
            public readonly List<uint> At = new List<uint>(); // where Windows says whether it sleeps
            public double Now = -1, Asked = -100;
            public int Silent; // how often it said nothing. -1: it has answered before
        }

        const long Big = 1L << 30;
        IntPtr query, power, engines, zones;
        readonly List<Chip> chips = new List<Chip>();
        readonly Dictionary<string, double> zoneFirst = new Dictionary<string, double>();
        readonly HashSet<string> zoneLives = new HashSet<string>();
        readonly HashSet<string> cards = new HashSet<string>(StringComparer.OrdinalIgnoreCase); // "0x00000000_0x0000E487" of each separate card
        readonly List<uint> nvidiaAt = new List<uint>(), radeonAt = new List<uint>(); // where Windows says whether the card sleeps
        readonly HashSet<string> radeons = new HashSet<string>(); // "VEN_1002&DEV_67DF" of each separate card from AMD
        bool nvml, nvmlOpen; // there is a card from NVIDIA, and its library answers
        Amd amd; // the same for AMD, or null
        readonly bool laptop;
        double cardWatts = -1;
        readonly Stopwatch clock = Stopwatch.StartNew();
        double cardRead = -100, cardBusy = -100;

        public string CardName { get; private set; }

        public Sensors()
        {
            if (PdhOpenQueryW(null, IntPtr.Zero, out query) == 0)
            {
                if (PdhAddEnglishCounterW(query, @"\Energy Meter(*)\Power", IntPtr.Zero, out power) != 0) power = IntPtr.Zero;
                if (PdhAddEnglishCounterW(query, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out engines) != 0) engines = IntPtr.Zero;
                if (PdhAddEnglishCounterW(query, @"\Thermal Zone Information(*)\High Precision Temperature", IntPtr.Zero, out zones) != 0) zones = IntPtr.Zero;
                PdhCollectQueryData(query);
            }
            BatteryState b;
            laptop = CallNtPowerInformation(5, IntPtr.Zero, 0, out b, Marshal.SizeOf(typeof(BatteryState))) == 0 && b.Present != 0;
            try { FindCards(); } catch (Exception ex) { if (!(ex is System.Security.SecurityException || ex is UnauthorizedAccessException || ex is IOException || ex is InvalidCastException)) throw; }
            try { FindPlaces(); } catch (Exception ex) { if (!(ex is System.Security.SecurityException || ex is UnauthorizedAccessException || ex is IOException || ex is ArgumentException)) throw; }
        }

        /// <summary>The list that DirectX keeps. Reading it does not wake a sleeping card.</summary>
        void FindCards()
        {
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\DirectX"))
                foreach (string n in k == null ? new string[0] : k.GetSubKeyNames())
                    using (RegistryKey a = k.OpenSubKey(n))
                    {
                        object luid = a.GetValue("AdapterLuid"), vendor = a.GetValue("VendorId"), device = a.GetValue("DeviceId"), ram = a.GetValue("DedicatedVideoMemory");
                        if (luid == null || vendor == null) continue;
                        long l = Convert.ToInt64(luid, CultureInfo.InvariantCulture), v = Convert.ToInt64(vendor, CultureInfo.InvariantCulture), m = ram == null ? 0 : Convert.ToInt64(ram, CultureInfo.InvariantCulture);
                        bool own = v == 0x10DE || v == 0x1002 && m > 3 * Big || v == 0x8086 && m > 3 * Big;
                        if (device != null && l != 0 && (own || v == 0x1002 || v == 0x8086)) chips.Add(new Chip { Luid = l, Own = own, Name = a.GetValue("Description") as string ?? "", Id = string.Format(CultureInfo.InvariantCulture, "VEN_{0:X4}&DEV_{1:X4}", v, Convert.ToInt64(device, CultureInfo.InvariantCulture)) });
                        if (!own) continue; // the others are part of the processor
                        cards.Add(string.Format(CultureInfo.InvariantCulture, "0x{0:X8}_0x{1:X8}", (l >> 32) & 0xFFFFFFFF, l & 0xFFFFFFFF));
                        CardName = a.GetValue("Description") as string ?? CardName;
                        if (v == 0x10DE) nvml = true;
                        if (v == 0x1002 && device != null) radeons.Add(string.Format(CultureInfo.InvariantCulture, "VEN_1002&DEV_{0:X4}", Convert.ToInt64(device, CultureInfo.InvariantCulture)));
                    }
        }

        void FindPlaces()
        {
            List<string> libraries = new List<string>();
            const string display = "{4d36e968-e325-11ce-bfc1-08002be10318}";
            uint len;
            if (CM_Get_Device_ID_List_SizeW(out len, display, 0x300) != 0 || len == 0) return;
            char[] buf = new char[len];
            if (CM_Get_Device_ID_ListW(display, buf, len, 0x300) != 0) return;
            foreach (string id in new string(buf).Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries))
            {
                uint inst;
                bool radeon = radeons.Any(r => id.IndexOf(r, StringComparison.OrdinalIgnoreCase) >= 0);
                if (CM_Locate_DevNodeW(out inst, id, 0) != 0) continue;
                if (radeon || id.IndexOf("VEN_10DE", StringComparison.OrdinalIgnoreCase) >= 0) (radeon ? radeonAt : nvidiaAt).Add(inst);
                foreach (Chip c in chips.Where(c => id.IndexOf(c.Id, StringComparison.OrdinalIgnoreCase) >= 0)) c.At.Add(inst);
                if (radeon) libraries.AddRange(NextToDriver(id));
            }
            if (radeons.Count > 0) amd = new Amd(libraries.Concat(new[] { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), Library) }), radeons);
        }

        const string Library = "atiadlxx.dll";

        /// <summary>AMD's library in the folder of the driver that runs this card.</summary>
        static IEnumerable<string> NextToDriver(string id)
        {
            string driver;
            object files;
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\" + id)) driver = k == null ? null : k.GetValue("Driver") as string;
            if (string.IsNullOrEmpty(driver)) return new string[0];
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\" + driver)) files = k == null ? null : k.GetValue("UserModeDriverName");
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\";
            return (files as string[] ?? (files as string ?? "").Split(',')).Select(f => f.Trim()).Where(f => f.StartsWith(win, StringComparison.OrdinalIgnoreCase)).Select(f => Path.Combine(Path.GetDirectoryName(f), Library)).Where(File.Exists).ToList();
        }

        /// <summary>True when Windows says that every separate card is switched off. Asking this does not wake it.</summary>
        bool Asleep() { return Asleep((nvml ? nvidiaAt : new List<uint>()).Concat(amd != null ? radeonAt : new List<uint>()).ToList()); }
        static bool Asleep(List<uint> places)
        {
            if (places.Count == 0) return false;
            PropKey k = new PropKey { Fmt = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), Pid = 32 }; // Device_PowerData
            foreach (uint n in places)
            {
                byte[] b = new byte[256];
                uint size = (uint)b.Length, type;
                if (CM_Get_DevNode_PropertyW(n, ref k, out type, b, ref size, 0) != 0 || size < 8 || BitConverter.ToInt32(b, 4) != 4) return false; // 4: D3, off
            }
            return true;
        }

        double Nvidia()
        {
            uint n;
            double sum = 0;
            bool any = false;
            if (!nvmlOpen) { if (nvmlInit_v2() != 0) { nvml = false; return -1; } nvmlOpen = true; }
            if (nvmlDeviceGetCount_v2(out n) != 0) return -1;
            for (uint i = 0; i < n; i++)
            {
                IntPtr d;
                uint mw;
                if (nvmlDeviceGetHandleByIndex_v2(i, out d) == 0 && nvmlDeviceGetPowerUsage(d, out mw) == 0) { sum += mw / 1000.0; any = true; }
            }
            return any ? sum : -1;
        }

        void LetGo()
        {
            if (nvmlOpen) { nvmlOpen = false; nvmlShutdown(); }
            if (amd != null) amd.Close();
        }

        /// <summary>
        /// Asking a graphics card for its watts keeps it awake, which alone costs a laptop several watts.
        /// So it is asked all the time only while something uses it, and otherwise once in a while.
        /// </summary>
        double CardPower(double use)
        {
            double now = clock.Elapsed.TotalSeconds;
            if (use > .01) cardBusy = now;
            bool busy = now - cardBusy < 10;
            if (!nvml && amd == null || cards.Count == 0) return -1;
            try
            {
                if (!busy && Asleep()) { LetGo(); return cardWatts = 0; }
                if (!busy && cardWatts >= 0 && now - cardRead < 45) { LetGo(); return cardWatts; }
                cardRead = now;
                double a = nvml ? Nvidia() : 0, b = amd != null ? amd.Read() : 0;
                if (b < 0 && amd.Never) { amd = null; if (nvml) b = 0; } // graphics inside the processor can look like a card of their own when they were given much memory
                if (a < 0 && !nvml) amd = null; // without the card from NVIDIA the sum would be too small, so it stays an estimate
                return cardWatts = a < 0 || b < 0 ? -1 : a + b;
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            catch (BadImageFormatException) { }
            LetGo();
            nvml = false; amd = null;
            return cardWatts = -1;
        }

        /// <summary>What Task Manager shows too: the driver tells it to Windows, whoever made the card. As with the watts, a card that sleeps or has nothing to do is hardly ever asked.</summary>
        void Warmth(List<Warm> all)
        {
            double now = clock.Elapsed.TotalSeconds;
            foreach (Chip c in chips)
            {
                if (c.Silent >= 5) continue;
                if (Asleep(c.At)) { c.Now = -1; continue; }
                if (now - c.Asked >= (!c.Own ? 5 : now - cardBusy < 10 ? 0 : laptop ? 45 : 5))
                {
                    c.Asked = now;
                    c.Now = Degrees(c.Luid);
                    if (SysTorming.Warm.Sane(c.Now)) c.Silent = -1; else { c.Now = -1; if (c.Silent >= 0) c.Silent++; }
                }
                if (c.Now < 0) continue;
                string key = "gpu:" + c.Id.ToLowerInvariant(), first = key;
                for (int twin = 2; all.Any(w => w.Key == key); twin++) key = first + "#" + twin;
                all.Add(new Warm { Key = key, Part = c.Own ? Part.Graphics : Part.Inside, Model = c.Name, Label = chips.Count(x => x.Own == c.Own && x.Now > 0) > 1 ? c.Name : "", Now = c.Now });
            }
        }

        static double Degrees(long luid)
        {
            OpenLuid o = new OpenLuid { Low = (uint)luid, High = (int)(luid >> 32) };
            if (D3DKMTOpenAdapterFromLuid(ref o) != 0) return -1;
            IntPtr b = Marshal.AllocHGlobal(64);
            try
            {
                for (int i = 0; i < 64; i += 8) Marshal.WriteInt64(b, i, 0);
                Query q = new Query { Adapter = o.Adapter, Type = 62, Data = b, Size = 64 }; // KMTQAITYPE_ADAPTERPERFDATA
                return D3DKMTQueryAdapterInfo(ref q) == 0 ? Marshal.ReadInt32(b, 56) / 10.0 : -1;
            }
            finally { Marshal.FreeHGlobal(b); D3DKMTCloseAdapter(ref o.Adapter); }
        }

        /// <summary>Sensors on the board that Windows itself knows, in tenths of a degree above absolute zero. Many boards give a number that never moves: only one that has moved is a sensor.</summary>
        void Board(List<Warm> all)
        {
            foreach (KeyValuePair<string, double> z in Values(zones))
            {
                double c = z.Value / 10 - 273.15, first;
                if (!SysTorming.Warm.Sane(c)) continue;
                if (!zoneFirst.TryGetValue(z.Key, out first)) zoneFirst[z.Key] = first = c;
                if (Math.Abs(c - first) >= 1) zoneLives.Add(z.Key);
                if (!zoneLives.Contains(z.Key)) continue;
                string name = z.Key.Substring(z.Key.LastIndexOf('.') + 1).ToUpperInvariant();
                if (all.All(w => w.Key != "zone:" + name)) all.Add(new Warm { Key = "zone:" + name, Part = Part.Board, Label = name, Model = z.Key, Now = c });
            }
        }

        static List<KeyValuePair<string, double>> Values(IntPtr counter)
        {
            List<KeyValuePair<string, double>> r = new List<KeyValuePair<string, double>>();
            uint size = 0, n;
            if (counter == IntPtr.Zero) return r;
            PdhGetFormattedCounterArrayW(counter, 0x8200, ref size, out n, IntPtr.Zero); // as double, not cut off at 100
            if (size == 0) return r;
            IntPtr buf = Marshal.AllocHGlobal((int)size);
            try
            {
                if (PdhGetFormattedCounterArrayW(counter, 0x8200, ref size, out n, buf) != 0) return r;
                for (int i = 0; i < n; i++)
                {
                    IntPtr p = IntPtr.Add(buf, i * 24);
                    if ((uint)Marshal.ReadInt32(p, 8) > 1) continue; // no value this time
                    double v = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(p, 16));
                    if (!double.IsNaN(v) && !double.IsInfinity(v)) r.Add(new KeyValuePair<string, double>(Marshal.PtrToStringUni(Marshal.ReadIntPtr(p)), v));
                }
                return r;
            }
            finally { Marshal.FreeHGlobal(buf); }
        }

        /// <summary>Milliwatts from the meters inside the processor. The names differ a little between makers.</summary>
        public static void Processor(Reading r, IList<KeyValuePair<string, double>> meters)
        {
            double pkg = 0, ram = 0, gfx = 0;
            bool p = false, d = false, g = false;
            foreach (KeyValuePair<string, double> m in meters)
            {
                string n = m.Key.ToUpperInvariant();
                double w = m.Value / 1000;
                if (w < 0 || w > 2000) continue; // a counter that just started over
                if (n.EndsWith("_PKG")) { pkg += w; p = true; }
                else if (n.EndsWith("_DRAM")) { ram += w; d = true; }
                else if (n.EndsWith("_PP1")) { gfx += w; g = true; }
            }
            if (p && pkg > 0) r.Cpu = pkg;
            if (d && ram > 0) r.Dram = ram;
            if (g && r.Cpu >= 0) r.Graphics = Math.Min(gfx, r.Cpu);
        }

        /// <summary>Which process uses which graphics engine. pid_19760_luid_0x00000000_0x0000E174_phys_0_eng_0_engtype_3D</summary>
        public static void Graphics(Reading r, IList<KeyValuePair<string, double>> all, ICollection<string> cards)
        {
            Dictionary<string, double> engine = new Dictionary<string, double>();
            foreach (KeyValuePair<string, double> e in all)
            {
                string[] f = e.Key.Split('_');
                int pid;
                if (e.Value <= 0 || f.Length < 9 || f[0] != "pid" || !int.TryParse(f[1], out pid)) continue;
                bool card = cards.Contains(f[3] + "_" + f[4]);
                double v = Math.Min(1, e.Value / 100), sum;
                double[] mine;
                if (!r.Gpu.TryGetValue(pid, out mine)) r.Gpu[pid] = mine = new double[3];
                mine[card ? 1 : 0] += v;
                mine[2] = Math.Max(mine[2], v);
                if (!card) continue;
                string id = f[4] + f[6] + "_" + f[8];
                engine.TryGetValue(id, out sum);
                engine[id] = sum + v;
            }
            r.CardUse = engine.Count == 0 ? 0 : Math.Min(1, engine.Values.Max());
        }

        public Reading Read()
        {
            Reading r = new Reading { Laptop = laptop, HasCard = cards.Count > 0 };
            if (query != IntPtr.Zero && PdhCollectQueryData(query) == 0)
            {
                Processor(r, Values(power));
                Graphics(r, Values(engines), cards);
                Board(r.Warm);
            }
            r.Card = CardPower(r.CardUse);
            r.CardChip = r.Card > 0 && amd != null && amd.ChipOnly;
            Warmth(r.Warm);
            BatteryState b;
            if (CallNtPowerInformation(5, IntPtr.Zero, 0, out b, Marshal.SizeOf(typeof(BatteryState))) == 0 && b.Present != 0)
            {
                r.HasBattery = true;
                r.OnBattery = b.Ac == 0;
                double w = b.Rate == int.MinValue ? 0 : Math.Abs((double)b.Rate) / 1000; // the lowest number means "not known"
                if (w > 300) w = 0;
                if (r.OnBattery && w > 0) r.Drain = w;
                if (!r.OnBattery && b.Charging != 0) r.Charge = w;
            }
            return r;
        }

        public void Dispose()
        {
            if (query != IntPtr.Zero) { PdhCloseQuery(query); query = IntPtr.Zero; }
            LetGo();
        }
    }
}
