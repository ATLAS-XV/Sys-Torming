// The engine: looks, adds up, decides and acts, once a second or two. The window only shows what it finds.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace SysTorming
{
    public enum Kind { Info, Held, Free, Problem }

    public sealed class Happening
    {
        public Kind Kind;
        public string Title, Detail = "";
        public bool Loud; // to be told at once, whatever you are doing
        public bool Tell; // worth a word next to the clock
        public DateTime At = DateTime.Now;
    }

    public sealed class Row
    {
        public string Key, Name, Path, Status = "", Lock = "", Problem = "";
        public double Watts, Cpu, Gpu, Net;
        public long Ram;
        public bool Held, Running, Game, Window;
        public bool MayFirst; // it can be given priority
        public Limit Limit; // the user's own, or null
    }

    public sealed class Snapshot
    {
        public Power Power;
        public List<Row> Rows;
        public RamState Ram;
        public bool Gaming, ByHand;
        public string Key, For, Next, NextKey; // who has priority now; who you used last, so probably who should get it
        public int Calm; // how many make way
        public int Cap; // and the ceiling for the busy ones among them, percent of the processor. 0: none
        public double Today, Month, PerMonth;
        public RamMing RamMing;
        public List<Warm> Warm = new List<Warm>(); // the temperatures now
        public Reach Reach; // what is between us and the processor's
        public long Freed; // by the last round of making room in RAM, and when it was
        public DateTime FreedAt;
    }

    public sealed class Engine : IDisposable
    {
        public volatile Settings S;
        public readonly Book Book; // lock it while reading
        public readonly Climate Climate; // this too
        public Action<Happening> Say = delegate { };
        public Action<double> Learned = delegate { };

        readonly string folder;
        readonly Scanner scanner = new Scanner();
        readonly Sensors sensors = new Sensors();
        readonly Meter meter = new Meter();
        readonly Disks disks = new Disks();
        string game, gameName; // that is played now, until it is closed
        readonly Hands hands = new Hands();
        readonly Focus focus = new Focus();
        readonly Room room = new Room();
        readonly Rescue rescue = new Rescue();
        public readonly Probe Probe = new Probe();
        public Func<RamState> Memory = Native.Ram; // tests pretend that it is full
        long freed;
        DateTime freedAt, refused;
        bool freeNow;
        readonly Cards cards;
        readonly Dictionary<string, double> smooth = new Dictionary<string, double>();
        readonly Dictionary<string, string> told = new Dictionary<string, string>();
        readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        double last = -1, saved, lookedAtRamMing = -100;
        string lastFocus, lastFocusName;
        RamMing ramMing = new RamMing();
        DateTime ramMingFile;
        string candidate, candidateName;
        bool toldCap;

        static readonly string WindowsIcon = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "SystemSettingsBroker.exe");
        string EnergyFile { get { return Path.Combine(folder, "energy.txt"); } }
        string HeatFile { get { return Path.Combine(folder, "heat.txt"); } }

        public Engine(string folder, Settings s)
        {
            this.folder = folder;
            S = s;
            Book = Book.Load(EnergyFile);
            Climate = Climate.Load(HeatFile);
            cards = new Cards(Path.Combine(folder, "cards.txt"));
        }

        void LookAtRamMing()
        {
            double now = clock.Elapsed.TotalSeconds;
            if (now - lookedAtRamMing < 5) return;
            lookedAtRamMing = now;
            string f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Ram-Ming", "settings.txt");
            try
            {
                DateTime t = File.Exists(f) ? File.GetLastWriteTimeUtc(f) : default(DateTime);
                if (t != ramMingFile) { ramMing = t == default(DateTime) ? new RamMing() : RamMing.Parse(File.ReadAllLines(f)); ramMingFile = t; }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            EventWaitHandle e;
            try { ramMing.Running = EventWaitHandle.TryOpenExisting("Local\\Ram-Ming", System.Security.AccessControl.EventWaitHandleRights.Synchronize, out e); if (ramMing.Running) e.Dispose(); }
            catch (UnauthorizedAccessException) { ramMing.Running = true; }
            catch (IOException) { ramMing.Running = false; }
        }

        /// <summary>Starting it a second time opens its window. This does the same.</summary>
        public static bool OpenRamMing()
        {
            EventWaitHandle e;
            try
            {
                if (EventWaitHandle.TryOpenExisting("Local\\Ram-Ming", out e)) { using (e) e.Set(); return true; }
                string f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Ram-Ming", "Ram-Ming.exe");
                if (!File.Exists(f)) return false;
                using (System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(f) { UseShellExecute = false })) return true;
            }
            catch (Exception ex) { if (ex is UnauthorizedAccessException || ex is IOException || ex is System.ComponentModel.Win32Exception) return false; throw; }
        }

        public Snapshot Tick()
        {
            DateTime utc = DateTime.UtcNow, now = DateTime.Now;
            double at = clock.Elapsed.TotalSeconds, dt = last < 0 ? 0 : at - last;
            last = at;
            Settings s = S;
            List<AppGroup> groups = scanner.Scan(utc);
            Reading read = sensors.Read();
            Power power = meter.Step(read, groups, scanner.Busy, s, Math.Max(.001, dt));
            lock (Book) Book.Add(now, dt, power, groups);
            if (at - saved > 300) { saved = at; Save(); }
            if (meter.HasLearned && !s.RestByUser && Math.Abs(meter.Learned - s.Rest) > Math.Max(.7, s.Rest * .1)) Learned(Math.Round(meter.Learned, 1));

            LookAtRamMing();
            AppGroup front = groups.Where(g => g.LastFront != default(DateTime) && (g.Id.Lock == null || g.Id.Game)).OrderByDescending(g => g.LastFront).FirstOrDefault();
            candidate = front == null ? null : front.Key; candidateName = front == null ? null : front.Name;
            focus.Look(groups, s, utc);
            focus.Press(groups.Where(g => Wish.MakesWay(g, s, ramMing, focus, utc)).ToList(), scanner.Busy);
            Probe.Want(s.Welcomed && s.ReadCpu, focus.On, utc);
            List<Warm> warm = Warmth(read, groups, now, utc, dt);

            Dictionary<string, Wish> wishes = new Dictionary<string, Wish>();
            Rescue.Order o = null;
            if (s.Guard && s.Welcomed) o = rescue.Step(groups, Memory(), scanner.Busy, focus.Key, utc); else rescue.Off();
            foreach (AppGroup g in groups) wishes[g.Key] = rescue.Ease(g, Wish.For(g, s, ramMing, focus, hands.NetHeld(g.Key), utc));
            hands.Apply(groups, g => wishes[g.Key]);
            if (o != null) Save(o);
            if (s.Welcomed) StartOn(groups, s);
            MakeRoom(groups, wishes, s, utc);
            Tell(groups, wishes, s);

            Snapshot shot = new Snapshot { Power = power, Warm = warm, Reach = Probe.State, Ram = Native.Ram(), Gaming = focus.On, ByHand = focus.ByHand, Key = focus.Key, For = focus.Name, Cap = focus.Cap, NextKey = candidate, Next = candidateName, Calm = wishes.Values.Count(w => w.Calm), RamMing = ramMing, Freed = freed, FreedAt = freedAt, Rows = new List<Row>() };
            lock (Book) { shot.Today = Book.Today(now); shot.Month = Book.Month(now); shot.PerMonth = Book.PerMonth(now); }
            foreach (AppGroup g in groups)
            {
                double w;
                smooth.TryGetValue(g.Key, out w);
                smooth[g.Key] = w = w + (g.Watts - w) * (1 - Math.Exp(-Math.Max(.5, dt) / 3)); // calm enough to read
                Limit l;
                s.Limits.TryGetValue(g.Key, out l);
                if (g.Key == "self") continue;
                if (l == null && w < .3 && g.Key != focus.Key && g.Key != "windows" && (g.Id.Lock != null && !g.Id.Game || g.Ram < 25L << 20 && !g.HasWindow)) continue;
                shot.Rows.Add(new Row { Key = g.Key, Name = g.Name, Path = g.Key == "windows" ? WindowsIcon : g.MainPath, Watts = w, Cpu = g.CpuShare, Gpu = g.GpuShare, Net = g.NetPerSec, Ram = g.Ram, Running = true, Game = g.Id.Game || focus.Plays(g.Key), MayFirst = g.Id.Lock == null || g.Id.Game, Window = g.HasWindow, Lock = L.T(g.Id.Lock), Limit = l, Held = wishes[g.Key].Less, Problem = L.T(hands.Problem(g.Key)), Status = Status(g, wishes[g.Key], l) });
            }
            foreach (string k in smooth.Keys.Where(k => !wishes.ContainsKey(k)).ToList()) smooth.Remove(k);
            foreach (KeyValuePair<string, Limit> l in s.Limits.Where(l => !wishes.ContainsKey(l.Key)))
            {
                Known n;
                if (s.Names.TryGetValue(l.Key, out n)) shot.Rows.Add(new Row { Key = l.Key, Name = n.Name, Path = n.Path, Limit = l.Value, Status = L.T("Not running. The limits wait for it|Δεν τρέχει. Τα όρια την περιμένουν") });
            }
            return shot;
        }

        /// <summary>All temperatures of this moment, written into the history. When a game was closed, it says how warm things got.</summary>
        List<Warm> Warmth(Reading r, List<AppGroup> groups, DateTime now, DateTime utc, double dt)
        {
            List<Warm> all = r.Warm;
            Warm cpu = Probe.Read(utc) ?? CoreTemp.Read(CoreTemp.Shared);
            if (cpu != null) all.Add(cpu);
            all.AddRange(disks.Read(utc));
            all = all.OrderBy(w => w.Part).ToList();

            AppGroup g = groups.FirstOrDefault(x => x.Key == focus.Key && (x.Id.Game || focus.Plays(x.Key)));
            if (g != null) { game = g.Key; gameName = g.Name; }
            else if (game != null && groups.All(x => x.Key != game)) game = gameName = null;
            Session ended;
            string said = null;
            lock (Climate) { ended = Climate.Add(now, dt, all, game, gameName, now.AddMilliseconds(-Native.Uptime)); if (ended != null) said = Climate.Say(ended); }
            if (ended != null) { Say(new Happening { Kind = Kind.Info, Tell = true, Title = L.F("{0}: {1} of play|{0}: έπαιξες {1}", ended.Name, Fmt.Time(ended.End - ended.Start)), Detail = said }); Save(); }
            return all;
        }

        /// <summary>The PC goes before one program.</summary>
        void Save(Rescue.Order o)
        {
            if (o.Brake != null) Say(new Happening { Kind = Kind.Held, Title = L.F("{0} is filling the RAM: braked|Φρέναρα το {0}: γεμίζει τη RAM", o.Brake.Name), Detail = L.F("{0} left. If it goes on, I close it before the PC hangs|Έμειναν {0}. Αν συνεχίσει, το κλείνω πριν κολλήσει ο υπολογιστής", Fmt.Size(o.Left)) });
            if (o.Warn != null) Say(new Happening { Kind = Kind.Problem, Loud = true, Title = L.F("{0} is filling the RAM|Το {0} γεμίζει τη RAM", o.Warn.Name), Detail = L.F("It holds {0} and only {1} are left. I do not touch this one: save, and restart it|Κρατάει {0} και έμειναν μόνο {1}. Αυτό δεν το πειράζω: αποθήκευσε και άνοιξέ το ξανά", Fmt.Size(o.Held), Fmt.Size(o.Left)) });
            if (o.Close == null) return;
            int gone = (o.Piece != null ? new List<Proc> { o.Piece } : o.Close.Procs).Count(p => Act.End(p));
            if (gone == 0) { if ((DateTime.UtcNow - refused).TotalMinutes >= 5) { refused = DateTime.UtcNow; Say(new Happening { Kind = Kind.Problem, Loud = true, Title = L.F("{0} is filling the RAM|Το {0} γεμίζει τη RAM", o.Close.Name), Detail = L.F("It runs as administrator, so I cannot close it. Only {0} are left: close it yourself|Τρέχει ως διαχειριστής και δεν μπορώ να το κλείσω. Έμειναν μόνο {0}: κλείσε το εσύ", Fmt.Size(o.Left)) }); } }
            else Say(new Happening { Kind = Kind.Problem, Loud = true, Title = o.Piece != null ? L.F("Closed a part of {0}, so that the PC does not hang|Έκλεισα ένα κομμάτι του {0}, για να μην κολλήσει ο υπολογιστής", o.Close.Name) : L.F("Closed {0}, so that the PC does not hang|Έκλεισα το {0}, για να μην κολλήσει ο υπολογιστής", o.Close.Name), Detail = L.F("It held {0} and only {1} were left|Κρατούσε {0} και έμεναν μόνο {1}", Fmt.Size(o.Held), Fmt.Size(o.Left)) });
        }

        /// <summary>RAM from idle programs. Ram-Ming does this better: while it runs, this leaves it alone, also when its automatic is switched off.</summary>
        void MakeRoom(List<AppGroup> groups, Dictionary<string, Wish> wishes, Settings s, DateTime now)
        {
            bool byHand = freeNow;
            freeNow = false;
            if (!s.Welcomed) return;
            room.Count(groups, now);
            long bytes;
            string who;
            if (room.Result(out bytes, out who))
            {
                freed = bytes; freedAt = now;
                Say(new Happening { Kind = Kind.Free, Title = L.F("{0} of RAM made free|Ελευθερώθηκαν {0} RAM", Fmt.Size(bytes)), Detail = L.F("Idle: {0}|Αδρανείς: {0}", who) });
            }
            if (ramMing.Running || !s.FreeRam && !byHand) return;
            RamState r = Native.Ram();
            List<AppGroup> pick = room.Pick(groups, g => wishes[g.Key].Ram == 0 && !ramMing.Never(g.Key), 1 - (double)r.Available / Math.Max(1, r.Total), focus.On, byHand, now);
            foreach (AppGroup g in pick) if (g.Procs.Count(p => Act.Pack(p)) > 0) room.Packed(g, now);
            if (byHand && pick.Count == 0) { freed = 0; freedAt = now; }
        }

        string Status(AppGroup g, Wish w, Limit l)
        {
            string p = hands.Problem(g.Key);
            if (p != "") return L.T(p);
            if (g.Key == rescue.Key) return rescue.ForRam ? L.T("Braked: it is filling the RAM|Φρεναρισμένη: γεμίζει τη RAM") : L.T("Goes after the others: it fills the processor|Πίσω από τις άλλες: γεμίζει τον επεξεργαστή");
            if (g.Key == focus.Key) return focus.Own && l != null && (l.Cpu > 0 || l.Ram > 0 || l.Net != 0) ? L.T("Goes first, its limits wait|Πρώτη, τα όριά της περιμένουν") : L.T("Has priority|Έχει προτεραιότητα");
            if (g.Id.Lock != null) return L.T(g.Id.Lock);
            if (w.Calm) return focus.Pressed(g.Key) ? L.F("Makes way for {0}, up to {1}% CPU|Κάνει χώρο για: {0}, ως {1}% CPU", focus.Name, w.Cpu) : L.F("Makes way for {0}|Κάνει χώρο για: {0}", focus.Name);
            if (focus.On && g.Id.Records) return L.T("Records or streams, so it stays free|Για εγγραφή ή μετάδοση, μένει ελεύθερη");
            if (w.Holds) return w.Level == Level.High ? L.T("Goes first|Προηγείται") : L.T("Held to your limits|Μέσα στα όριά σου");
            if (l != null && l.Gaming) return L.T("Limits start with a game|Τα όρια ξεκινούν με παιχνίδι");
            if (S.First.ContainsKey(g.Key)) return L.T("Gets priority when you use it|Παίρνει προτεραιότητα όταν τη χρησιμοποιείς");
            if (g.Front) return L.T("In use|Σε χρήση");
            if (g.Audio) return L.T("Using sound|Χρησιμοποιεί ήχο");
            return g.HasWindow ? L.T("Open|Ανοιχτή") : L.T("In the background|Στο παρασκήνιο");
        }

        /// <summary>Which graphics card a program starts on.</summary>
        void StartOn(List<AppGroup> groups, Settings s)
        {
            try
            {
                foreach (AppGroup g in groups)
                {
                    Limit l;
                    if (g.Id.Lock == null && s.Limits.TryGetValue(g.Key, out l) && l.Card == Card.Saver) foreach (string p in g.Procs.Select(x => x.Path).Distinct()) cards.Save(p, g.Key);
                }
                cards.Restore(k => { Limit l; return !s.Limits.TryGetValue(k, out l) || l.Card != Card.Saver; });
            }
            catch (Exception ex) { if (!(ex is UnauthorizedAccessException || ex is System.Security.SecurityException || ex is IOException)) throw; }
        }

        void Tell(List<AppGroup> groups, Dictionary<string, Wish> wishes, Settings s)
        {
            if (focus.Key != lastFocus)
            {
                if (focus.On) Say(new Happening { Kind = Kind.Held, Title = L.F("{0} has priority|Προτεραιότητα: {0}", focus.Name), Detail = focus.ByHand ? L.T("You chose it. The apps in the background make way|Τη διάλεξες εσύ. Οι εφαρμογές στο παρασκήνιο κάνουν χώρο") : focus.Own ? L.T("By itself, because you chose it before|Αυτόματα, γιατί την είχες διαλέξει") : L.T("The apps in the background make way|Οι εφαρμογές στο παρασκήνιο κάνουν χώρο") });
                else Say(new Happening { Kind = Kind.Free, Title = L.F("{0}: priority is over|{0}: τέλος προτεραιότητας", lastFocusName), Detail = L.T("Everything runs as before|Όλα τρέχουν όπως πριν") });
                lastFocus = focus.Key; lastFocusName = focus.Name; toldCap = false;
            }
            if (focus.Cap > 0 && !toldCap)
            {
                toldCap = true;
                Say(new Happening { Kind = Kind.Held, Title = L.F("The processor was full, so {0} gets more of it|Γέμισε ο επεξεργαστής: περισσότερος για {0}", focus.Name), Detail = L.F("Held back for now: {0}|Κρατάω πίσω για λίγο: {0}", string.Join(", ", groups.Where(g => focus.Pressed(g.Key)).Select(g => g.Name))) });
            }
            foreach (AppGroup g in groups)
            {
                string p = hands.Problem(g.Key), before;
                told.TryGetValue(g.Key, out before);
                if (p != "" && p != before && s.Limits.ContainsKey(g.Key)) Say(new Happening { Kind = Kind.Problem, Title = g.Name, Detail = L.T(p) });
                if (p != "") told[g.Key] = p;
            }
        }

        /// <summary>By hand: priority for this program. Null ends it for whoever has it.</summary>
        public void Hold(string key) { focus.Hold(key); }

        /// <summary>By hand: make room in RAM now.</summary>
        public void Free() { freeNow = true; }

        public void Save()
        {
            if (!S.Welcomed) return;
            try { lock (Book) Book.Save(EnergyFile, DateTime.Now); lock (Climate) Climate.Save(HeatFile, DateTime.Now); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        /// <summary>Lets go of every program, whatever else goes wrong.</summary>
        public void LetGo() { hands.Release(); }

        public void Dispose() { LetGo(); Save(); Probe.Dispose(); sensors.Dispose(); }
    }
}
