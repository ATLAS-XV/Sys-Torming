// Made-up programs, for pictures and for trying the window without touching anything real.
using System;
using System.Collections.Generic;
using System.Linq;

namespace SysTorming
{
    static class Demo
    {
        public static Settings Now;
        static string hand;
        static bool ended;
        public static void Hold(string key) { if (key == null) { if (hand == null) ended = true; hand = null; } else { hand = key; ended = false; } }
        public static bool Alone;
        public static DateTime FreedAt;
        static readonly Random random = new Random(7);
        static double wave;

        sealed class Fake { public string Key, Name, Glyph; public double Watts, Cpu, Gpu, Net; public int Ram; public bool Game, Locked; }
        static readonly Fake[] Apps =
        {
            new Fake { Key = "game:demo", Name = "Racing game", Glyph = "\uE7FC", Watts = 46, Cpu = .34, Gpu = .93, Net = 60e3, Ram = 3100, Game = true },
            new Fake { Key = "browser", Name = "Web browser", Glyph = "\uE774", Watts = 4.6, Cpu = .05, Gpu = .04, Net = 30e3, Ram = 1240 },
            new Fake { Key = "video", Name = "Video export", Glyph = "\uE714", Watts = 7.8, Cpu = .083, Gpu = .02, Ram = 690 },
            new Fake { Key = "launcher", Name = "Game launcher", Glyph = "\uE896", Watts = 1.6, Cpu = .02, Net = 210e3, Ram = 410 },
            new Fake { Key = "chat", Name = "Voice chat", Glyph = "\uE8BD", Watts = 1.9, Cpu = .02, Net = 12e3, Ram = 330 },
            new Fake { Key = "sync", Name = "Cloud sync", Glyph = "\uE753", Watts = .9, Cpu = .01, Net = 480e3, Ram = 180 },
            new Fake { Key = "music", Name = "Music", Glyph = "\uE8D6", Watts = .8, Cpu = .01, Net = 40e3, Ram = 260 },
            new Fake { Key = "windows", Name = "Windows", Glyph = "\uE770", Watts = 2.7, Cpu = .03, Gpu = .03, Ram = 1500, Locked = true },
        };

        public static Settings Settings()
        {
            Settings s = new Settings { Welcomed = true, Rest = 11, Price = .18, ReadCpu = true };
            s.Set("video", "Video export", "glyph:\uE714", new Limit { Cpu = 10, Ram = 700, Level = Level.Low });
            s.Set("launcher", "Game launcher", "glyph:\uE896", new Limit { Net = 200, Gaming = true });
            s.Set("sync", "Cloud sync", "glyph:\uE753", new Limit { Net = 500, Level = Level.Low });
            return Now = s;
        }

        public static Snapshot Next()
        {
            wave += .21;
            Settings s = Now;
            string key = hand ?? (s.GameMode && !ended ? "game:demo" : null);
            Fake star = Apps.FirstOrDefault(a => a.Key == key);
            bool on = star != null;
            Snapshot shot = new Snapshot { Reach = Reach.On, Gaming = on, ByHand = hand != null, Key = key, For = on ? star.Name : null, NextKey = "game:demo", Next = "Racing game", Ram = new RamState { Total = 16L << 30, Available = 6L << 30 }, RamMing = new RamMing { Installed = !Alone, Running = !Alone, Auto = !Alone }, Freed = 1340L << 20, FreedAt = FreedAt, Rows = new List<Row>(), Today = 512, Month = 13840, PerMonth = 16200 };
            shot.RamMing.Modes["launcher"] = "Close";
            foreach (Fake f in Apps)
            {
                double w = 1 + .12 * Math.Sin(wave + f.Name.Length) + random.NextDouble() * .05;
                Limit l;
                s.Limits.TryGetValue(f.Key, out l);
                bool free = f.Game || f.Locked || f.Key == "chat" || f.Key == "music", first = f.Key == key, calm = on && !first && !free && (l == null || !l.Any), held = !first && (l != null && (!l.Gaming || on) || calm);
                if (calm) shot.Calm++;
                shot.Rows.Add(new Row { Key = f.Key, Name = f.Name, Path = "glyph:" + f.Glyph, Watts = f.Watts * w, Cpu = f.Cpu * w, Gpu = f.Gpu * Math.Min(1.05, w), Net = f.Net * w, Ram = (long)f.Ram << 20, Running = true, Game = f.Game, MayFirst = !f.Locked, Window = !f.Locked, Lock = f.Game || f.Locked ? "x" : "", Limit = l, Held = held,
                    Status = first ? (l != null && l.Any ? L.T("Goes first, its limits wait|Πρώτη, τα όριά της περιμένουν") : L.T("Has priority|Έχει προτεραιότητα")) : f.Game ? (L.T("Game: never held back|Παιχνίδι: δεν το περιορίζω")) : f.Locked ? L.T("Part of Windows|Μέρος των Windows") : calm ? L.F("Makes way for {0}|Κάνει χώρο για: {0}", star.Name) : held ? L.T("Held to your limits|Μέσα στα όριά σου") : L.T("Using sound|Χρησιμοποιεί ήχο") });
            }
            double cpu = 31 + 3 * Math.Sin(wave), card = 38 + 2 * Math.Sin(wave * 1.3), rest = 11, ram = 2.1, inside = cpu + card + rest + ram;
            shot.Power = new Power { Cpu = cpu, Card = card, HasCard = true, Ram = ram, Rest = rest, RestKnown = true, CpuMeasured = true, CardMeasured = true, Loss = inside / .88 - inside, Total = inside / .88 };
            for (int i = 0; i < Sensors.Length; i++) shot.Warm.Add(new Warm { Key = Sensors[i].Key, Part = Sensors[i].Part, Label = Sensors[i].Label, Model = Sensors[i].Model, Now = (Sensors[i].Now + (on ? 1.5 : -12)) + 1.5 * Math.Sin(wave * .3 + i) });
            return shot;
        }

        // ---- made-up temperatures
        static readonly Warm[] Sensors =
        {
            new Warm { Key = "cpu", Part = Part.Processor, Model = "Example processor", Now = 64 }, new Warm { Key = "gpu", Part = Part.Graphics, Model = "Example card", Now = 71 },
            new Warm { Key = "disk:c", Part = Part.Disk, Label = "C:", Model = "Example SSD", Now = 41 }, new Warm { Key = "disk:d", Part = Part.Disk, Label = "D:", Model = "Example hard disk", Now = 34 },
        };
        static string Between(double low, double high, DateTime from, double hours)
        {
            System.Globalization.CultureInfo c = System.Globalization.CultureInfo.InvariantCulture;
            Func<double, string> at = part => from.AddHours(hours * part).ToString("yyyy-MM-ddTHH:mm", c);
            return string.Join("\t", low.ToString("0.#", c), at(.1), high.ToString("0.#", c), at(.7), (low + (high - low) * .6).ToString("0.#", c), (hours * 3600).ToString("0", c));
        }
        public static Climate Climate()
        {
            List<string> all = new List<string>();
            System.Globalization.CultureInfo c = System.Globalization.CultureInfo.InvariantCulture;
            DateTime now = DateTime.Now, hour = new DateTime(now.Year, now.Month, now.Day, now.Hour, 0, 0);
            Random dice = new Random(5);
            foreach (Warm w in Sensors)
            {
                double swing = w.Part == Part.Disk ? .35 : 1; // a disk warms up slowly
                all.Add(string.Join("\t", "n", w.Key, w.Part, w.Label, w.Model));
                for (int i = 330; i >= 0; i--) { DateTime d = now.Date.AddDays(-i); double summer = 5 * Math.Cos((d.DayOfYear - 200) / 58.0); if (i == 0 || dice.NextDouble() > .08) all.Add("d\t" + w.Key + "\t" + d.ToString("yyyy-MM-ddTHH:mm", c) + "\t" + Between(w.Now - 33 * swing + summer + dice.NextDouble() * 3, w.Now + 4 * swing + summer + dice.NextDouble() * 5 * swing, d.AddHours(9), 13)); }
                for (int i = 23; i >= 0; i--) if (i < 9 || i > 19) { bool played = i < 2 || i > 20; double low = w.Now - (played ? 14 : 31) * swing + dice.NextDouble() * 3; all.Add("h\t" + w.Key + "\t" + hour.AddHours(-i).ToString("yyyy-MM-ddTHH:mm", c) + "\t" + Between(low, low + (played ? 18 : 9) * swing + dice.NextDouble() * 3, hour.AddHours(-i), 1)); }
            }
            Action<string, string, double, double, bool, double> run = (key, name, ago, hours, open, top) =>
            {
                DateTime start = now.AddHours(-ago);
                all.Add(string.Join("\t", "s", start.ToString("yyyy-MM-ddTHH:mm:ss", c), start.AddHours(hours).ToString("yyyy-MM-ddTHH:mm:ss", c), open ? "1" : "0", key, name));
                foreach (Warm w in Sensors) { double swing = w.Part == Part.Disk ? .35 : 1; all.Add("t\t" + w.Key + "\t" + Between(w.Now - 27 * swing, w.Now + top * swing, start, hours)); }
            };
            run("game:demo", "Racing game", 99, 1.4, false, 6); run("", "", 100, 5, false, 6); run("game:demo", "Racing game", 28, 2.2, false, 4); run("", "", 30, 6.5, false, 4); run("", "", 8.5, 8.5, true, 3); run("game:demo", "Racing game", .63, .63, true, 3);
            return SysTorming.Climate.Parse(all);
        }

        // ---- made-up programs for the uninstall page
        static readonly HashSet<string> wiped = new HashSet<string>();
        static Installed In(string name, string by, string version, string glyph, int mb, Way way = Way.Full, string why = "") { return new Installed { Id = name, Name = name, Publisher = by, Version = version, Icon = "glyph:" + glyph, Size = (long)mb << 20, Way = way, Why = why }; }
        public static List<Installed> Installed()
        {
            return new List<Installed>
            {
                In("Antivirus", "Example Security", "9.1", "\uE83D", 640, Way.Own, "Security|Ασφάλεια"), In("Chat", "Example", "4.2.1", "\uE8BD", 512), In("Cloud sync", "Example Cloud", "24.8", "\uE753", 310), In("Game launcher", "Example Games", "3.0", "\uE896", 1430, Way.Own, "Holds 2 of your games. Delete those first|Μέσα της έχεις παιχνίδια: 2. Διάγραψε πρώτα αυτά"),
                In("Music", "Example", "12.5", "\uE8D6", 280), In("Shared runtime", "Example", "14.4", "\uE74C", 22, Way.Never, "Windows or other apps need it|Το χρειάζονται τα Windows ή άλλες εφαρμογές"), In("Video export", "Example Studio", "7.3.0", "\uE714", 2210), In("Web browser", "Example", "131.0", "\uE774", 1190)
            }.Where(p => !wiped.Contains(p.Name)).ToList();
        }
        public static List<Trace> Traces(Installed p)
        {
            System.Threading.Thread.Sleep(700);
            string by = p.Publisher, n = p.Name;
            return new List<Trace>
            {
                new Trace { Sort = Sort.Folder, Where = @"C:\Program Files\" + by + "\\" + n, Size = p.Size * 7 / 10 }, new Trace { Sort = Sort.Folder, Where = @"C:\Users\you\AppData\Roaming\" + n, Size = p.Size * 3 / 10, Data = true },
                new Trace { Sort = Sort.File, Where = @"C:\Users\you\Desktop\" + n + ".lnk" }, new Trace { Sort = Sort.Service, Name = n.Replace(" ", "") + "Updater", Where = "" }, new Trace { Sort = Sort.Task, Where = "\\" + n + " update" },
                new Trace { Sort = Sort.Key, Where = @"HKLM64\Software\Microsoft\Windows\CurrentVersion\Uninstall\" + n }, new Trace { Sort = Sort.Key, Where = @"HKCU\Software\" + by + "\\" + n, Data = true }, new Trace { Sort = Sort.Value, Where = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Run", Name = n }
            };
        }
        public static Outcome Wipe(Installed p, List<Trace> went, Action<string> say)
        {
            foreach (string step in new[] { "Closing it, and what starts it again|Την κλείνω, μαζί με ό,τι την ξαναανοίγει", "Its own uninstaller goes first, without questions|Πρώτα ο δικός της απεγκαταστάτης, χωρίς ερωτήσεις", "Deleting files|Σβήνω τα αρχεία" }) { say(L.T(step)); System.Threading.Thread.Sleep(700); }
            lock (wiped) wiped.Add(p.Name);
            return new Outcome { Done = went.Count, Freed = went.Sum(t => t.Size) };
        }

        public static IList<Sample> Past()
        {
            List<Sample> r = new List<Sample>();
            DateTime now = DateTime.Now;
            for (int i = 360; i > 0; i--)
            {
                double m = i / 6.0, w = m > 38 ? 31 + 4 * Math.Sin(i / 9.0) : m > 35 ? 31 + (38 - m) * 19 : 91 + 5 * Math.Sin(i / 13.0) + 3 * Math.Sin(i / 3.1);
                r.Add(new Sample { At = now.AddSeconds(-i * 10), Watts = w });
            }
            return r;
        }

        public static IList<Happening> Log()
        {
            DateTime now = DateTime.Now;
            return new List<Happening>
            {
                new Happening { At = now.AddMinutes(-38), Kind = Kind.Held, Title = L.F("{0} has priority|Προτεραιότητα: {0}", "Racing game"), Detail = L.T("The apps in the background make way|Οι εφαρμογές στο παρασκήνιο κάνουν χώρο") },
                new Happening { At = now.AddMinutes(-96), Kind = Kind.Free, Title = L.F("{0}: priority is over|{0}: τέλος προτεραιότητας", "Racing game"), Detail = L.T("Everything runs as before|Όλα τρέχουν όπως πριν") },
            };
        }

        public static Book Book()
        {
            Book b = new Book();
            DateTime now = DateTime.Now, first = now.Date.AddDays(-330);
            Identity[] ids = Apps.Select(a => new Identity { Key = a.Key, Name = a.Name, Game = a.Game }).ToArray();
            for (DateTime t = first; t < now; t = t.AddHours(1))
            {
                bool late = t.Hour >= 17 && t.Hour <= 23, day = t.Hour >= 9 && t.Hour < 17 && t.DayOfWeek != DayOfWeek.Sunday;
                if (!late && !day || random.NextDouble() < .12) continue;
                double w = late ? 62 + random.NextDouble() * 38 : 26 + random.NextDouble() * 14;
                List<AppGroup> g = ids.Select((d, i) => new AppGroup { Id = d, Watts = d.Game && !late ? 0 : Apps[i].Watts * (.6 + random.NextDouble() * .5) }).ToList();
                for (int k = 0; k < 24; k++) b.Add(t.AddSeconds(k), 15, new Power { Total = w * 10 }, g.Select(x => new AppGroup { Id = x.Id, Watts = x.Watts * 10 }).ToList());
            }
            return b;
        }
    }
}
