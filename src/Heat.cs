// Temperatures. What the disks and Core Temp say (the graphics cards are read in Energy.cs, the processor in Cpu.cs), and what was lowest and highest in each hour, day and session (Climate).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace SysTorming
{
    public enum Part { Processor, Graphics, Inside, Disk, Board } // Inside: graphics that are a part of the processor

    /// <summary>One sensor and what it says now.</summary>
    public sealed class Warm
    {
        public string Key = "", Label = "", Model = ""; // Label: what tells it from others of its kind, such as the letters of a disk
        public Part Part;
        public double Now; // degrees Celsius

        public string Name
        {
            get
            {
                string n = Part == Part.Processor ? L.T("Processor|Επεξεργαστής") : Part == Part.Graphics ? L.T("Graphics card|Κάρτα γραφικών") : Part == Part.Inside ? L.T("Graphics in the processor|Γραφικά επεξεργαστή") : Part == Part.Disk ? L.T("Disk|Δίσκος") : L.T("Board|Πλακέτα");
                return Label == "" ? n : n + " " + Label;
            }
        }

        /// <summary>Some sensors that do not exist answer with nothing, or with nonsense.</summary>
        public static bool Sane(double c) { return c > 0 && c < 130; }
    }

    /// <summary>Lowest, highest and average over some time.</summary>
    public sealed class Range
    {
        public double Min, Max, Sum, Seconds; // Sum: degrees times seconds
        public DateTime MinAt, MaxAt;
        public double Average { get { return Seconds > 0 ? Sum / Seconds : Min; } }
        bool Empty { get { return MinAt == default(DateTime); } }

        public void Add(double c, double dt, DateTime at)
        {
            if (Empty || c < Min) { Min = c; MinAt = at; }
            if (MaxAt == default(DateTime) || c > Max) { Max = c; MaxAt = at; }
            Sum += c * dt; Seconds += dt;
        }

        public void Add(Range r)
        {
            if (r.Empty) return;
            if (Empty || r.Min < Min) { Min = r.Min; MinAt = r.MinAt; }
            if (MaxAt == default(DateTime) || r.Max > Max) { Max = r.Max; MaxAt = r.MaxAt; }
            Sum += r.Sum; Seconds += r.Seconds;
        }
    }

    /// <summary>One bar of the picture. No range: nothing is known of that time.</summary>
    public sealed class Slot { public DateTime At; public Range Range; }

    /// <summary>From switching on until off or asleep, or from the start of a game until it is closed.</summary>
    public sealed class Session
    {
        public string Key = "", Name = ""; // of the game. Empty: the PC itself
        public DateTime Start, End;
        public bool Open;
        public readonly Dictionary<string, Range> Of = new Dictionary<string, Range>();
        public bool Worth { get { return Of.Count > 0 && (End - Start).TotalMinutes >= (Key == "" ? 5 : 2); } }
    }

    /// <summary>What was lowest and highest: by hour for two days, by day for about two years, and for the last sessions.</summary>
    public sealed class Climate
    {
        const string M = "yyyy-MM-ddTHH:mm", S = "yyyy-MM-ddTHH:mm:ss";
        const int KeepHours = 48, KeepDays = 800, KeepSessions = 200;
        const double Pause = 10; // minutes without a look: the PC slept, or was off
        static readonly CultureInfo C = CultureInfo.InvariantCulture;
        readonly Dictionary<string, SortedDictionary<DateTime, Range>> hours = new Dictionary<string, SortedDictionary<DateTime, Range>>(), days = new Dictionary<string, SortedDictionary<DateTime, Range>>();
        readonly Dictionary<string, Warm> names = new Dictionary<string, Warm>(); // the last thing each sensor said
        readonly List<Session> sessions = new List<Session>(); // the oldest first

        static DateTime Hour(DateTime t) { return new DateTime(t.Year, t.Month, t.Day, t.Hour, 0, 0); }

        static Range In(Dictionary<string, SortedDictionary<DateTime, Range>> all, string key, DateTime at)
        {
            SortedDictionary<DateTime, Range> of;
            Range r;
            if (!all.TryGetValue(key, out of)) all[key] = of = new SortedDictionary<DateTime, Range>();
            if (!of.TryGetValue(at, out r)) of[at] = r = new Range();
            return r;
        }

        /// <param name="game">the key of the game that is played, or null</param>
        /// <param name="boot">when the PC was switched on: a session does not go on after that</param>
        /// <returns>the session of a game that has just ended, or null</returns>
        public Session Add(DateTime now, double dt, IList<Warm> all, string game, string name, DateTime boot)
        {
            if (dt < 0 || dt > 15) dt = 0; // it slept
            foreach (Session s in sessions.Where(s => s.Open && ((now - s.End).TotalMinutes > Pause || s.End < boot.AddMinutes(-1) || s.Start > now)).ToList()) Shut(s);
            Session played = sessions.LastOrDefault(s => s.Open && s.Key != ""), ended = null;
            if (played != null && played.Key != (game ?? "")) { Shut(played); if (played.Worth) ended = played; }
            Go("", "", now);
            if (!string.IsNullOrEmpty(game)) Go(game, name, now);
            foreach (Warm w in all)
            {
                names[w.Key] = w;
                In(hours, w.Key, Hour(now)).Add(w.Now, dt, now);
                In(days, w.Key, now.Date).Add(w.Now, dt, now);
                foreach (Session s in sessions.Where(s => s.Open))
                {
                    Range r;
                    if (!s.Of.TryGetValue(w.Key, out r)) s.Of[w.Key] = r = new Range();
                    r.Add(w.Now, dt, now);
                }
            }
            return ended;
        }

        void Go(string key, string name, DateTime now)
        {
            Session s = sessions.LastOrDefault(x => x.Open && x.Key == key);
            if (s == null) sessions.Add(s = new Session { Key = key, Name = name ?? "", Start = now, Open = true });
            s.End = now;
        }

        void Shut(Session s) { s.Open = false; if (!s.Worth) sessions.Remove(s); }

        /// <summary>Every sensor known since then, those that speak now with what they say.</summary>
        public List<Warm> Sensors(DateTime from) { return names.Values.Where(n => Over(n.Key, from) != null).OrderBy(n => n.Part).ThenBy(n => n.Label, StringComparer.OrdinalIgnoreCase).ThenBy(n => n.Model).ToList(); }
        public string NameOf(string key) { Warm w; return names.TryGetValue(key, out w) ? w.Name : key; }
        /// <summary>The newest first.</summary>
        public List<Session> Sessions(int n) { return sessions.Where(s => s.Of.Count > 0).OrderByDescending(s => s.Start).Take(n).ToList(); }

        /// <summary>Lowest and highest since then, or null. Hours are known only for two days, so anything longer comes from the days.</summary>
        public Range Over(string key, DateTime from)
        {
            SortedDictionary<DateTime, Range> of;
            Range r = new Range();
            if (!((DateTime.Now - from).TotalHours <= KeepHours - 1 ? hours : days).TryGetValue(key, out of)) return null;
            foreach (KeyValuePair<DateTime, Range> x in of) if (x.Key >= from) r.Add(x.Value);
            return r.MaxAt == default(DateTime) ? null : r;
        }

        List<Slot> Slots(Dictionary<string, SortedDictionary<DateTime, Range>> all, string key, int n, Func<int, DateTime> start)
        {
            List<Slot> r = new List<Slot>();
            SortedDictionary<DateTime, Range> of;
            if (!all.TryGetValue(key, out of)) of = new SortedDictionary<DateTime, Range>();
            for (int i = n - 1; i >= 0; i--)
            {
                DateTime a = start(i), b = start(i - 1);
                Range sum = new Range();
                foreach (KeyValuePair<DateTime, Range> x in of) if (x.Key >= a && x.Key < b) sum.Add(x.Value);
                r.Add(new Slot { At = a, Range = sum.MaxAt == default(DateTime) ? null : sum });
            }
            return r;
        }
        public List<Slot> Hours(string key, DateTime now) { DateTime h = Hour(now); return Slots(hours, key, 24, i => h.AddHours(-i)); }
        public List<Slot> Days(string key, DateTime now) { return Slots(days, key, 30, i => now.Date.AddDays(-i)); }
        public List<Slot> Months(string key, DateTime now) { DateTime m = new DateTime(now.Year, now.Month, 1); return Slots(days, key, 12, i => m.AddMonths(-i)); }

        /// <summary>"Graphics card 44 to 78 °C, Disk C: 28 to 34 °C"</summary>
        public string Say(Session s)
        {
            return string.Join(", ", s.Of.OrderBy(x => { Warm w; return names.TryGetValue(x.Key, out w) ? (int)w.Part : 9; }).ThenBy(x => NameOf(x.Key), StringComparer.OrdinalIgnoreCase).Select(x => NameOf(x.Key) + " " + Fmt.Degrees(x.Value.Min, x.Value.Max)));
        }

        // ---- on the disk: one line for each hour, day, sensor and session
        static string Clean(string s) { return (s ?? "").Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' '); }
        static string Put(Range r) { return string.Join("\t", r.Min.ToString("0.#", C), r.MinAt.ToString(M, C), r.Max.ToString("0.#", C), r.MaxAt.ToString(M, C), r.Average.ToString("0.##", C), r.Seconds.ToString("0", C)); }
        static bool Time(string s, string form, out DateTime t) { return DateTime.TryParseExact(s, form, C, DateTimeStyles.None, out t); }
        static bool Number(string s, out double d) { return double.TryParse(s, NumberStyles.Float, C, out d) && d >= 0 && d < 1e8; }

        static Range Get(string[] f, int at)
        {
            Range r = new Range();
            double average;
            if (f.Length != at + 6 || !Number(f[at], out r.Min) || !Time(f[at + 1], M, out r.MinAt) || !Number(f[at + 2], out r.Max) || !Time(f[at + 3], M, out r.MaxAt) || !Number(f[at + 4], out average) || !Number(f[at + 5], out r.Seconds)) return null;
            if (!Warm.Sane(r.Min) || !Warm.Sane(r.Max) || r.Max < r.Min) return null;
            r.Sum = average * r.Seconds;
            return r;
        }

        public static Climate Load(string file)
        {
            try { return Parse(Files.Read(file)); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return new Climate();
        }

        public static Climate Parse(IEnumerable<string> lines)
        {
            Climate c = new Climate();
            Session s = null;
            foreach (string line in lines)
            {
                string[] f = line.Split('\t');
                DateTime a, b;
                Range r;
                Part part;
                if (f[0] == "h" && f.Length == 9 && Time(f[2], M, out a) && (r = Get(f, 3)) != null) In(c.hours, f[1], a).Add(r);
                if (f[0] == "d" && f.Length == 9 && Time(f[2], M, out a) && (r = Get(f, 3)) != null) In(c.days, f[1], a).Add(r);
                if (f[0] == "n" && f.Length == 5 && Enum.TryParse(f[2], out part) && Enum.IsDefined(typeof(Part), part)) c.names[f[1]] = new Warm { Key = f[1], Part = part, Label = f[3], Model = f[4] };
                if (f[0] == "s") { s = null; if (f.Length == 6 && Time(f[1], S, out a) && Time(f[2], S, out b) && b >= a) c.sessions.Add(s = new Session { Start = a, End = b, Open = f[3] == "1", Key = f[4], Name = f[5] }); }
                if (f[0] == "t" && f.Length == 8 && s != null && (r = Get(f, 2)) != null) s.Of[f[1]] = r;
            }
            return c;
        }

        public void Save(string file, DateTime now)
        {
            foreach (SortedDictionary<DateTime, Range> of in hours.Values) foreach (DateTime t in of.Keys.Where(k => k < now.AddHours(-KeepHours)).ToList()) of.Remove(t);
            foreach (SortedDictionary<DateTime, Range> of in days.Values) foreach (DateTime t in of.Keys.Where(k => k < now.AddDays(-KeepDays)).ToList()) of.Remove(t);
            if (sessions.Count > KeepSessions) sessions.RemoveRange(0, sessions.Count - KeepSessions);
            HashSet<string> used = new HashSet<string>(days.Where(d => d.Value.Count > 0).Select(d => d.Key).Concat(sessions.SelectMany(s => s.Of.Keys)));
            List<string> all = names.Values.Where(n => used.Contains(n.Key)).Select(n => string.Join("\t", "n", Clean(n.Key), n.Part.ToString(), Clean(n.Label), Clean(n.Model))).ToList();
            foreach (KeyValuePair<string, SortedDictionary<DateTime, Range>> k in hours) all.AddRange(k.Value.Select(x => string.Join("\t", "h", Clean(k.Key), x.Key.ToString(M, C), Put(x.Value))));
            foreach (KeyValuePair<string, SortedDictionary<DateTime, Range>> k in days) all.AddRange(k.Value.Select(x => string.Join("\t", "d", Clean(k.Key), x.Key.ToString(M, C), Put(x.Value))));
            foreach (Session s in sessions)
            {
                all.Add(string.Join("\t", "s", s.Start.ToString(S, C), s.End.ToString(S, C), s.Open ? "1" : "0", Clean(s.Key), Clean(s.Name)));
                all.AddRange(s.Of.Select(x => string.Join("\t", "t", Clean(x.Key), Put(x.Value))));
            }
            Files.Write(file, all);
        }
    }

    /// <summary>
    /// The disks inside the PC. Windows tells their temperature to every user, no administrator needed. A disk that spins is left alone when nothing has used it for a while,
    /// so that it may go to sleep, and disks on a USB cable are never asked: that could wake them.
    /// </summary>
    public sealed class Disks
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateFileW(string file, uint access, uint share, IntPtr sa, uint how, uint flags, IntPtr like);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(IntPtr h, uint code, byte[] i, int il, [Out] byte[] o, int ol, out int got, IntPtr later);
        [DllImport("kernel32.dll")] static extern bool GetDevicePowerState(IntPtr h, out bool on);

        const uint Ask = 0x2D1400, Failing = 0x2D1100, Number = 0x2D1080, Work = 0x70020;
        static readonly HashSet<int> Within = new HashSet<int> { 1, 3, 8, 10, 11, 17 }; // SCSI, ATA, RAID, SAS, SATA, NVMe
        static readonly TimeSpan Every = TimeSpan.FromMinutes(1), Busy = TimeSpan.FromMinutes(10);

        sealed class Used { public long Count = -1; public DateTime At; }
        readonly Dictionary<string, Used> used = new Dictionary<string, Used>();
        volatile List<Warm> last = new List<Warm>();
        DateTime next, seen;
        int looking;

        /// <summary>What is known now. It never waits: when it is time for a new look, that happens in the background.</summary>
        public List<Warm> Read(DateTime utc)
        {
            if (utc >= next && Interlocked.CompareExchange(ref looking, 1, 0) == 0)
            {
                next = utc + Every;
                ThreadPool.QueueUserWorkItem(delegate { try { last = Look(DateTime.UtcNow); } finally { looking = 0; } });
                seen = utc;
            }
            return utc - seen > Every + Every ? new List<Warm>() : last; // it hangs in there: what it said is old
        }

        static byte[] Get(IntPtr h, uint code, byte[] ask, int room)
        {
            byte[] o = new byte[room];
            int got;
            if (!DeviceIoControl(h, code, ask, ask == null ? 0 : ask.Length, o, room, out got, IntPtr.Zero)) return null;
            Array.Resize(ref o, Math.Min(room, Math.Max(0, got)));
            return o;
        }
        static byte[] Property(IntPtr h, int which) { byte[] q = new byte[12]; BitConverter.GetBytes(which).CopyTo(q, 0); return Get(h, Ask, q, 1024); }
        static IntPtr Open(string device) { return CreateFileW(device, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero); } // 0: may ask about it, neither read nor write

        static string Word(byte[] b, int at)
        {
            if (at <= 0 || at >= b.Length) return "";
            int end = Array.IndexOf(b, (byte)0, at);
            return Encoding.ASCII.GetString(b, at, (end < 0 ? b.Length : end) - at).Trim();
        }

        /// <summary>Which letters lie on which disk.</summary>
        static Dictionary<int, string> Letters()
        {
            Dictionary<int, string> r = new Dictionary<int, string>();
            foreach (DriveInfo d in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed))
            {
                string letter = d.Name.Substring(0, 2), had;
                IntPtr h = Open(@"\\.\" + letter);
                if (h == new IntPtr(-1)) continue;
                byte[] n = Get(h, Number, null, 12);
                Native.CloseHandle(h);
                if (n == null || n.Length < 8) continue;
                int disk = BitConverter.ToInt32(n, 4);
                r[disk] = r.TryGetValue(disk, out had) ? had + " " + letter : letter;
            }
            return r;
        }

        List<Warm> Look(DateTime utc)
        {
            List<Warm> all = new List<Warm>();
            Dictionary<int, string> letters = Letters();
            for (int n = 0; n < 32; n++)
            {
                IntPtr h = Open(@"\\.\PhysicalDrive" + n);
                if (h == new IntPtr(-1)) continue;
                try
                {
                    bool on;
                    byte[] about = Property(h, 0);
                    if (about == null || about.Length < 32 || !Within.Contains(BitConverter.ToInt32(about, 28))) continue;
                    string model = Word(about, BitConverter.ToInt32(about, 16)), key = "disk:" + (model == "" ? n.ToString(CultureInfo.InvariantCulture) : model.ToLowerInvariant()), letter;
                    for (int twin = 2; all.Any(w => w.Key == key); twin++) key = "disk:" + model.ToLowerInvariant() + "#" + twin;
                    if (GetDevicePowerState(h, out on) && !on || Rests(h, key, utc)) continue;
                    int bus = BitConverter.ToInt32(about, 28);
                    double c = Told(Property(h, 52));
                    if (!Warm.Sane(c) && bus != 17) c = Smart(Get(h, Failing, null, 516));
                    if (!Warm.Sane(c)) c = Told(Property(h, 51)); // some answer only for the controller on them
                    if (Warm.Sane(c)) all.Add(new Warm { Key = key, Part = Part.Disk, Label = letters.TryGetValue(n, out letter) ? letter : model, Model = model, Now = c });
                }
                finally { Native.CloseHandle(h); }
            }
            return all;
        }

        /// <summary>It spins, and nothing has read or written on it for a while.</summary>
        bool Rests(IntPtr h, string key, DateTime utc)
        {
            byte[] spins = Property(h, 7), work = Get(h, Work, null, 88);
            if (spins == null || spins.Length < 9 || spins[8] == 0 || work == null || work.Length < 48) return false;
            long count = (long)BitConverter.ToUInt32(work, 40) + BitConverter.ToUInt32(work, 44);
            Used u;
            if (!used.TryGetValue(key, out u)) used[key] = u = new Used();
            if (u.Count != count) { u.Count = count; u.At = utc; }
            return utc - u.At > Busy;
        }

        /// <summary>From Windows' own answer about the temperature of a device, or -1.</summary>
        public static double Told(byte[] b) { return b != null && b.Length >= 40 && BitConverter.ToUInt16(b, 12) > 0 ? BitConverter.ToInt16(b, 26) : -1; }

        /// <summary>From what a disk writes down about its own health (SMART): line 194, or else 190, or -1.</summary>
        public static double Smart(byte[] b)
        {
            double air = -1;
            for (int i = 0; b != null && i < 30 && 6 + i * 12 + 12 <= b.Length; i++)
            {
                int at = 6 + i * 12;
                if (b[at] == 194 && Warm.Sane(b[at + 5])) return b[at + 5];
                if (b[at] == 190 && Warm.Sane(b[at + 5])) air = b[at + 5];
            }
            return air;
        }
    }

    /// <summary>
    /// The processor, for whoever does not want our own helper (Cpu.cs). Windows does not tell its temperature to an ordinary program.
    /// Core Temp has one, and lets other programs read what it finds: https://www.alcpu.com/CoreTemp/developers.html
    /// </summary>
    public static class CoreTemp
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr OpenFileMappingW(uint access, bool inherit, string name);
        [DllImport("kernel32.dll")] static extern IntPtr MapViewOfFile(IntPtr map, uint access, uint high, uint low, UIntPtr size);
        [DllImport("kernel32.dll")] static extern bool UnmapViewOfFile(IntPtr at);

        public const string Shared = "CoreTempMappingObjectEx";
        public const int Size = 2686, AtMost = 1024, AtCores = 1536, AtNow = 1544, AtName = 2584, AtFahrenheit = 2684, AtBelow = 2685;

        /// <summary>Null when it does not run.</summary>
        public static Warm Read(string name)
        {
            IntPtr map = OpenFileMappingW(4, false, name);
            if (map == IntPtr.Zero) return null;
            IntPtr at = MapViewOfFile(map, 4, 0, 0, new UIntPtr(Size)); // fails when there is less than that
            byte[] b = null;
            if (at != IntPtr.Zero) { b = new byte[Size]; Marshal.Copy(at, b, 0, Size); UnmapViewOfFile(at); }
            Native.CloseHandle(map);
            return b == null ? null : Parse(b);
        }

        /// <summary>The hottest core.</summary>
        public static Warm Parse(byte[] b)
        {
            long cores = BitConverter.ToUInt32(b, AtCores), processors = Math.Max(1u, BitConverter.ToUInt32(b, AtCores + 4));
            double top = -1;
            if (cores < 1 || cores > 256 || processors > 128) return null;
            for (int i = 0; i < Math.Min(256, cores * processors); i++)
            {
                double c = BitConverter.ToSingle(b, AtNow + 4 * i);
                if (b[AtFahrenheit] != 0) c = b[AtBelow] != 0 ? c / 1.8 : (c - 32) / 1.8;
                if (b[AtBelow] != 0) c = BitConverter.ToUInt32(b, AtMost + 4 * (int)(i / cores)) - c; // it says how far below the limit it is
                if (Warm.Sane(c)) top = Math.Max(top, c);
            }
            int end = Array.IndexOf(b, (byte)0, AtName, 100);
            return top < 0 ? null : new Warm { Key = "cpu", Part = Part.Processor, Model = Encoding.ASCII.GetString(b, AtName, (end < 0 ? AtName + 100 : end) - AtName).Trim(), Now = top };
        }
    }
}
