// Tests.exe rules            what can be checked without real programs
// Tests.exe wipe             deletes a made-up program that resists, in a folder and a registry key of its own
// Tests.exe hog              a program that fills the memory (how full the PC is, is only made up)
// Tests.exe traces [name]    what the uninstall page would list on this PC. Reads only
// Tests.exe room|cpu|ram|net|late|low|first|crash|clean|sensors    real limits, on Fake.exe only. They can run side by side, but cpu, first and crash measure best alone
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using SysTorming;
using Trace = SysTorming.Trace;

static partial class Tests
{
    static int bad, good;
    static readonly string Here = AppDomain.CurrentDomain.BaseDirectory, Fake = Path.Combine(Here, "Fake.exe"), Me = Process.GetCurrentProcess().MainModule.FileName;

    static void Ok(bool yes, string what) { if (yes) good++; else bad++; Console.WriteLine((yes ? "  ok    " : "  WRONG ") + what); }
    static void Near(double v, double low, double high, string what) { Ok(v >= low && v <= high, string.Format("{0}: {1:0.##} (expected {2:0.##} to {3:0.##})", what, v, low, high)); }

    static int Main(string[] a)
    {
        if (a.Length == 1 && a[0] == "--keeper") { Keeper.Run(Console.In); return 0; }
        if (a.Length == 3 && a[0] == "--remove") { Eraser.Patience = 4; return Helper.Serve(a[1], a[2]); }
        if (a.Length == 2 && a[0] == "--heat") return Read(a[1]);
        if (a.Length == 3 && a[0] == "die") return Die(int.Parse(a[1]), a[2]);
        Keeper.Program = Me;
        L.Greek = false;
        switch (a.Length == 0 ? "" : a[0])
        {
            case "rules": Names(); Limits(); Making(); Choosing(); Pressing(); Splitting(); Speed(); Watts(); Adding(); Cooperating(); Rooming(); Preferences(); Guarding(); Naming(); Saving(); Warming(); Asking(); break;
            case "wipe": Wipe(); break;
            case "hog": Hog(); break;
            case "room": MakeRoom(); break;
            case "cpu": Cpu(); break;
            case "ram": Ram(); break;
            case "net": Net(); break;
            case "late": Late(); break;
            case "low": Low(); break;
            case "first": First(); break;
            case "crash": Crash(); break;
            case "clean": Clean(); break;
            case "sensors": Sense(); break;
            case "setup": Placing(Path.GetFullPath(a.Length > 1 ? a[1] : "Sys-Torming-Setup.exe")); break;
            case "traces": Traced(a.Length > 1 ? a[1] : null); break;
            default: Console.WriteLine("rules, wipe, hog, room, cpu, ram, net, late, low, first, crash, clean, sensors, setup <Sys-Torming-Setup.exe>, traces"); return 2;
        }
        Console.WriteLine("{0}: {1} ok, {2} wrong", a[0], good, bad);
        return bad == 0 ? 0 : 1;
    }

    // ---------------------------------------------------------------- without real programs
    static Proc P(string path, string company = "", string product = "", bool game = false) { return new Proc { Pid = ++pids, Session = 1, Name = Path.GetFileName(path), Path = path, Company = company, Product = product, Game = game, Ram = 100 << 20, Created = 5 }; }
    static int pids = 1000;
    static string KeyOf(string path, string company = "", string product = "", bool game = false) { return Rules.Identify(P(path, company, product, game)).Key; }
    static AppGroup G(string key, bool game = false, string locked = null) { return new AppGroup { Id = new Identity { Key = key, Name = key, Game = game, Lock = game ? "game" : locked }, Procs = new List<Proc> { new Proc { Pid = ++pids, Ram = 200 << 20 } } }; }

    static void Names()
    {
        Console.WriteLine("Who is who (the same keys as in Ram-Ming)");
        Ok(KeyOf(@"C:\Users\x\AppData\Local\Discord\app-1.0\Discord.exe") == "discord", "Discord");
        Ok(KeyOf(@"C:\Program Files (x86)\Steam\steam.exe") == "steam", "Steam");
        Ok(KeyOf(@"C:\Program Files\Google\Chrome\Application\chrome.exe", "Google LLC", "Google Chrome") == @"dir:google\chrome", "Chrome");
        Ok(KeyOf(@"C:\Windows\System32\svchost.exe") == "windows", "a part of Windows");
        Identity bn = Rules.Identify(P(@"C:\Program Files (x86)\Battle.net\Battle.net.exe", "Blizzard", "Battle.net"));
        Ok(bn.Launcher && bn.Key == "dir:battle.net", "other launchers are launchers too, under the same key as in Ram-Ming");
        Ok(KeyOf("") == "windows", "a program that hides its path is left alone");
        Identity g = Rules.Identify(P(@"D:\SteamLibrary\steamapps\common\Some Game\game.exe"));
        Ok(g.Game && g.Lock != null, "a Steam game is a game, and locked");
        Ok(Rules.Identify(P(@"D:\Other\mygame.exe", "", "", true)).Game, "a game that Windows knows");
        Ok(!Rules.Identify(P(@"C:\Program Files\Google\Chrome\Application\chrome.exe", "", "", true)).Game, "a browser is never a game");
        Identity ac = Rules.Identify(P(@"D:\SteamLibrary\steamapps\common\Some Game\EasyAntiCheat\EasyAntiCheat.exe", "Epic", "Easy Anti-Cheat"));
        Ok(ac.Lock != null && !ac.Game, "anti-cheat inside a game folder is locked, and not the game");
        Ok(Rules.Identify(P(@"C:\Program Files\NordVPN\NordVPN.exe", "Nord", "NordVPN")).Lock != null, "a VPN is locked");
        Ok(Rules.Identify(P(@"C:\Users\x\AppData\Local\Programs\Ram-Ming\Ram-Ming.exe")).Lock != null, "Ram-Ming is locked");
        Ok(Rules.Identify(P(@"C:\Anything\Sys-Torming.exe")).Lock != null, "Sys-Torming does not limit itself");
        Ok(Rules.Identify(P(@"C:\Program Files\NVIDIA Corporation\NVIDIA App\x.exe", "NVIDIA Corporation")).Lock != null, "hardware software is locked");
        Proc web = P(@"C:\Program Files (x86)\Microsoft\EdgeWebView\Application\1\msedgewebview2.exe"), app = P(@"C:\Users\x\AppData\Local\Foo\foo.exe");
        web.Parent = app.Pid;
        Ok(Rules.Group(new[] { web, app }, 1).Count == 1, "a WebView belongs to the app that opened it");
        Proc other = P(@"C:\Program Files\Foo\foo.exe"); other.Session = 2;
        Ok(Rules.Group(new[] { other }, 1)[0].Id.Lock != null, "programs of another user are locked");
    }

    static void Limits()
    {
        Console.WriteLine("Settings");
        string f = Path.Combine(Path.GetTempPath(), "sys-torming-test-" + Guid.NewGuid().ToString("N"), "settings.txt");
        Settings s = new Settings { Price = .1234, Money = "€", GameNet = 200, Rest = 11.5, RestByUser = true, Lang = "el", Welcomed = true };
        s.Set(@"dir:c:\a=b\c", "Name | with = signs", @"C:\a\x.exe", new Limit { Cpu = 10, Ram = 500, Net = 300, Level = Level.Low, Card = Card.Saver, Gaming = true });
        s.Set("discord", "Discord", @"C:\d.exe", new Limit { Net = Limit.Paused });
        s.Set("nothing", "Nothing", "", new Limit());
        s.Save(f); s.Save(f);
        Settings t = Settings.Load(f);
        Limit l = t.Limits[@"dir:c:\a=b\c"];
        Ok(l.Cpu == 10 && l.Ram == 500 && l.Net == 300 && l.Level == Level.Low && l.Card == Card.Saver && l.Gaming, "a limit comes back as it was, also with = in the folder");
        Ok(t.Limits["discord"].Net == Limit.Paused && t.Limits.Count == 2, "no internet comes back; no limit is not kept");
        Ok(t.Price == .1234 && t.Money == "€" && t.GameNet == 200 && t.Rest == 11.5 && t.RestByUser && t.Lang == "el" && t.Welcomed, "the rest comes back");
        s.First[@"dir:c:\a=b\c"] = new Known { Name = "A | b = c", Path = @"C:\a\x.exe" }; s.Remember = false; s.Save(f);
        Settings u = Settings.Load(f);
        Ok(u.First.Count == 1 && u.First[@"dir:c:\a=b\c"].Path == @"C:\a\x.exe" && !u.Remember && t.Remember, "who gets priority by itself comes back");
        Settings v = u.Copy(); v.First.Clear();
        Ok(u.First.Count == 1, "and a copy of it is a copy");
        Ok(t.Names["discord"].Name == "Discord" && t.Names["discord"].Path == @"C:\d.exe", "names come back");
        File.WriteAllLines(f, new[] { "app:x=cpu:-5,ram:3,net:1", "app:y=cpu:900", "price=abc", "rubbish", "=", "app:z=level:99", "gamenet=5" });
        t = Settings.Load(f);
        Ok(t.Limits["x"].Cpu == 0 && t.Limits["x"].Ram == Limit.MinRam && t.Limits["x"].Net == Limit.MinNet, "limits that would choke a program are raised");
        Ok(!t.Limits.ContainsKey("y") && !t.Limits.ContainsKey("z") && t.Price == .15 && t.GameNet == Limit.MinNet, "nonsense is ignored");
        Ok(!t.Welcomed, "no yes to the terms without a line that says so");
        Ok(Settings.Load(f + "-none").GameMode, "no file: the usual settings");
        Settings c = s.Copy(); c.Limits["discord"].Net = 5; c.Limits.Remove(@"dir:c:\a=b\c");
        Ok(s.Limits["discord"].Net == Limit.Paused && s.Limits.Count == 2, "a copy is a copy");
        Directory.Delete(Path.GetDirectoryName(f), true);
    }

    static void Making()
    {
        Console.WriteLine("Who makes way");
        DateTime t = new DateTime(2026, 1, 1, 12, 0, 0);
        Settings s = new Settings { Welcomed = true, GameNet = 500 };
        RamMing r = new RamMing();
        Focus f = new Focus();
        AppGroup game = G("game:x", true), chrome = G("chrome"), discord = G("discord"), win = G("windows", false, "Part of Windows");
        AppGroup[] all = { game, chrome, discord, win };
        f.Look(all, s, t);
        Ok(!f.On, "a game that was never in front does not count, e.g. a wallpaper from Steam");
        game.LastFront = t;
        f.Look(all, s, t);
        Ok(f.On && f.Key == "game:x", "a game in front counts");
        Wish w = Wish.For(chrome, s, r, f, false, t);
        Ok(w.Level == Level.Low && w.Calm && w.Net == 0, "the browser in the background goes low");
        Ok(!Wish.For(game, s, r, f, false, t).Any, "the game itself is not touched");
        AppGroup steam = G("steam"); steam.Id.Launcher = true;
        w = Wish.For(steam, s, r, new Focus(), false, t);
        Ok(w.Ready && !w.Holds, "a launcher gets its fence before the game starts, but no limit");
        Ok(!Wish.For(win, s, r, f, false, t).Any, "Windows is not touched");
        discord.Audio = true;
        Ok(!Wish.For(discord, s, r, f, false, t).Any, "a voice call is not touched");
        chrome.Procs[0].NetPerSec = 2e6;
        Ok(Wish.For(chrome, s, r, f, false, t).Net == 500, "a download in the background is held");
        chrome.Procs[0].NetPerSec = 0;
        Ok(Wish.For(chrome, s, r, f, true, t).Net == 500, "and stays held, or it would start again");
        chrome.Front = true; chrome.LastFront = t;
        Ok(!Wish.For(chrome, s, r, f, false, t).Any, "what you look at is free");
        chrome.Front = false;
        Ok(!Wish.For(chrome, s, r, f, false, t.AddSeconds(5)).Any && Wish.For(chrome, s, r, f, false, t.AddSeconds(11)).Any, "and for ten seconds more");
        f.Look(all, s, t.AddMinutes(4)); Ok(f.On, "four minutes away from the game: still on");
        f.Look(all, s, t.AddMinutes(6)); Ok(!f.On, "six minutes: off");
        game.LastFront = t; f.Look(all, s, t);
        s.Limits["chrome"] = new Limit { Cpu = 5, Gaming = true };
        w = Wish.For(chrome, s, r, f, false, t.AddMinutes(1));
        Ok(w.Cpu == 5 && w.Level == Level.Low, "a limit for games counts while one runs");
        Focus none = new Focus(); none.Look(new[] { chrome }, s, t);
        Ok(!Wish.For(chrome, s, r, none, false, t).Any, "and not otherwise");
        s.Limits["chrome"].Gaming = false;
        Ok(Wish.For(chrome, s, r, none, false, t).Cpu == 5, "a limit for always counts always");
        s.Welcomed = false;
        Ok(!Wish.For(chrome, s, r, f, false, t).Any, "nothing happens before the yes to the terms");
        s.Welcomed = true; s.GameMode = false; f.Look(all, s, t);
        Ok(!f.On, "game mode switched off");
        f.Hold("discord"); f.Look(all, s, t);
        Ok(f.On && f.ByHand && f.Key == "discord", "by hand it goes for any program");
        f.Look(new[] { chrome }, s, t);
        Ok(!f.On, "and ends when that is closed");
        s.GameMode = true; s.Limits["discord"] = new Limit { Level = Level.High }; discord.LastFront = t; f.Look(new[] { discord, chrome }, s, t);
        Ok(f.Key == "discord", "a program with priority counts like a game");
    }

    static void Choosing()
    {
        Console.WriteLine("Choosing who goes first");
        DateTime t = new DateTime(2026, 1, 1, 12, 0, 0);
        Settings s = new Settings { Welcomed = true };
        RamMing r = new RamMing();
        AppGroup game = G("game:x", true), editor = G("editor"), chrome = G("chrome"), obs = G("obs");
        Ok(Rules.Identify(P(@"C:\Program Files\obs-studio\bin\64bit\obs64.exe")).Records && !Rules.Identify(P(@"C:\Program Files\Foo\foo.exe")).Records, "knows what films the screen");
        obs.Id.Records = true;
        AppGroup[] all = { editor, chrome, obs };
        s.Limits["editor"] = new Limit { Cpu = 10, Ram = 500, Net = 200, Level = Level.Low };
        Focus f = new Focus();
        f.Hold("editor"); f.Look(all, s, t);
        Wish w = Wish.For(editor, s, r, f, false, t);
        Ok(f.Own && w.Level == Level.High && w.Cpu == 0 && w.Ram == 0 && w.Net == 0 && w.Ready && !w.Less, "the chosen one is raised, and its own limits wait");
        Ok(Wish.For(chrome, s, r, f, false, t).Calm && !Wish.For(obs, s, r, f, false, t).Any, "the rest makes way, but not what films the screen");
        f.Hold(null); f.Look(all, s, t);
        Ok(!f.On && Wish.For(editor, s, r, f, false, t).Cpu == 10, "ended: its limits are back");
        s.First["editor"] = new Known { Name = "Editor" };
        editor.LastFront = t; f.Look(all, s, t);
        Ok(!f.On, "ended means ended, also for one that gets it by itself, while it stays open");
        f.Look(new[] { chrome }, s, t); f.Look(all, s, t);
        Ok(f.Key == "editor" && !f.ByHand && f.Own, "opened again: it gets priority by itself, and is raised");
        s.GameMode = false; f.Look(all, s, t);
        Ok(f.Key == "editor", "also with game mode off: you chose this one yourself");
        s.GameMode = true;
        f.Look(all, s, t.AddMinutes(6));
        Ok(!f.On, "not while you do not use it");

        f = new Focus(); f.Hold("chrome"); f.Look(all, s, t);
        AppGroup[] more = { editor, chrome, obs, game };
        game.LastFront = t.AddMinutes(1); f.Look(more, s, t.AddMinutes(1));
        Ok(f.Key == "game:x" && !f.Own && !Wish.For(game, s, r, f, false, t).Any, "a game you start later goes before what you chose earlier, and is not touched");
        f.Look(more, s, t.AddMinutes(7));
        Ok(f.Key == "chrome" && f.ByHand, "after the game the earlier choice is back");
        game.LastFront = t.AddMinutes(8); f.Look(more, s, t.AddMinutes(8)); f.Hold("chrome"); f.Look(more, s, t.AddMinutes(8));
        Ok(f.Key == "chrome", "chosen during the game, it goes before the game");
        f.Hold("game:x"); f.Look(more, s, t.AddMinutes(8));
        Ok(f.Key == "game:x" && f.ByHand && !f.Own && !Wish.For(game, s, r, f, false, t).Any, "a game can be chosen too, and is still not touched");
        f.Hold(null); f.Look(more, s, t.AddMinutes(8));
        Ok(f.Key != "game:x", "and ended, although game mode is on");

        f = new Focus(); s = new Settings { Welcomed = true };
        AppGroup fresh = G("fresh"), film = G("film"); film.Procs[0].Name = "vlc.exe";
        foreach (AppGroup g in new[] { fresh, film }) { g.Front = g.Full = true; g.LastFront = t; g.Procs[0].GpuShare = .9; }
        for (int i = 0; i < 4; i++) f.Look(new[] { fresh, film, chrome }, s, t);
        Ok(!f.On, "a full screen for a moment is not a game");
        for (int i = 0; i < 2; i++) f.Look(new[] { fresh, film, chrome }, s, t);
        Ok(f.Key == "fresh" && f.Plays("fresh") && !f.Own && !f.Plays("film"), "a game that nobody knows is noticed after a while, a film is not a game");
        fresh.Front = fresh.Full = false; f.Hold("chrome"); f.Look(new[] { fresh, film, chrome }, s, t);
        Ok(!Wish.For(fresh, s, r, f, false, t.AddMinutes(1)).Any, "and from then on it is left alone like every game");
    }

    static void Pressing()
    {
        Console.WriteLine("When the processor is full");
        DateTime t = new DateTime(2026, 1, 1);
        Settings s = new Settings { Welcomed = true };
        AppGroup star = G("star"), hog = G("hog"), quiet = G("quiet");
        AppGroup[] others = { hog, quiet };
        Focus f = new Focus(); f.Hold("star"); f.Look(new[] { star, hog, quiet }, s, t);
        // a made-up processor: the hog takes all that is free, up to its ceiling
        Func<double, double, int, double> run = (mine, wants, looks) => { double busy = 0; for (int i = 0; i < looks; i++) { double h = Math.Min(wants, Math.Max(1 - mine, .02)); if (f.Pressed("hog")) h = Math.Min(h, f.Cap / 100.0); hog.Procs[0].CpuShare = h; busy = Math.Min(1, mine + h); f.Press(others, busy); } return busy; };
        run(.3, 1, 2);
        Ok(f.Cap == 0, "a short peak changes nothing");
        Near(run(.3, 1, 20), .6, .86, "then the busy one gets a ceiling, and the processor has room again");
        Wish w = Wish.For(hog, s, new RamMing(), f, false, t);
        Ok(f.Pressed("hog") && w.Cpu == f.Cap && w.Calm && !f.Pressed("quiet"), "only the busy one: " + f.Cap + "%");
        s.Limits["hog"] = new Limit { Cpu = 2 };
        Ok(Wish.For(hog, s, new RamMing(), f, false, t).Cpu == 2, "your own lower limit stays");
        s.Limits.Clear();
        int before = f.Cap, changes = 0, last = f.Cap;
        for (int i = 0; i < 60; i++) { run(.3, 1, 1); if (f.Cap != last) changes++; last = f.Cap; }
        Ok(changes <= 3, "it settles instead of going up and down: " + changes + " changes in 60 looks");
        Near(run(.05, 1, 60), .6, .86, "when the first one needs less, the other gets more");
        Ok(f.Cap > before, "from " + before + " to " + f.Cap + "%");
        before = f.Cap; run(.9, 1, 30);
        Ok(f.Cap == before, "not squeezed further when it is not the one that fills the processor");
        run(.1, .01, 12);
        Ok(f.Cap == 0, "nobody needs it any more: gone");
        run(.3, 1, 8); f.Hold(null); f.Look(new[] { star, hog, quiet }, s, t);
        Ok(f.Cap == 0 && !Wish.For(hog, s, new RamMing(), f, false, t).Any, "priority ended: gone at once");
    }

    /// <summary>One program that you chose, against one that takes everything it can get.</summary>
    static void First()
    {
        Console.WriteLine("Priority against a full processor, for real");
        using (Trial t = new Trial("burn 2", "burn " + Environment.ProcessorCount))
        {
            int star = t.All[0].Id;
            Scanner sc = new Scanner(); Focus f = new Focus(); Settings s = new Settings { Welcomed = true }; RamMing r = new RamMing();
            string path = "";
            Func<int, bool, double[]> run = (looks, act) =>
            {
                double a = 0, b = 0;
                for (int i = 0; i < looks; i++)
                {
                    Thread.Sleep(1000);
                    DateTime now = DateTime.UtcNow;
                    List<Proc> all = sc.Scan(now).SelectMany(x => x.Procs).ToList();
                    AppGroup first = new AppGroup { Id = new Identity { Key = "star", Name = "Star" }, Procs = all.Where(p => p.Pid == star).ToList() }, hog = new AppGroup { Id = new Identity { Key = "hog", Name = "Hog" }, Procs = all.Where(p => p.Pid == t.All[1].Id).ToList() };
                    AppGroup[] two = { first, hog };
                    if (act) { f.Look(two, s, now); f.Press(two.Where(g => Wish.MakesWay(g, s, r, f, now)).ToList(), sc.Busy); t.Hands.Apply(two, g => Wish.For(g, s, r, f, false, now)); }
                    a += first.CpuShare; b += hog.CpuShare;
                    if (act) path += string.Format(" {0:0}/{1:0}/{2}", sc.Busy * 100, hog.CpuShare * 100, f.Cap);
                }
                return new[] { a / looks * 100, b / looks * 100 };
            };
            run(1, false);
            double[] before = run(4, false);
            f.Hold("star"); run(8, true);
            double[] after = run(5, true);
            Console.WriteLine("        the chosen one {0:0.0}% -> {1:0.0}%, the other {2:0.0}% -> {3:0.0}%, ceiling {4}%", before[0], after[0], before[1], after[1], f.Cap);
            Console.WriteLine("        all/other/ceiling:" + path);
            Ok(after[0] >= before[0] * 1.03 || after[0] > 200.0 / Environment.ProcessorCount * .97, "the chosen one gets all it can use");
            Ok(f.Cap > 0 && after[1] < before[1] * .8, "the other makes room");
            t.All[0].Refresh(); t.All[1].Refresh();
            Ok(t.All[0].PriorityClass == ProcessPriorityClass.AboveNormal && t.All[1].PriorityClass == ProcessPriorityClass.BelowNormal, t.All[0].PriorityClass + " against " + t.All[1].PriorityClass);
            f.Hold(null); run(2, true);
            double[] end = run(3, true);
            t.All[0].Refresh(); t.All[1].Refresh();
            Ok(end[1] > after[1] * 1.15 && t.All[0].PriorityClass == ProcessPriorityClass.Normal && t.All[1].PriorityClass == ProcessPriorityClass.Normal, string.Format("ended: both as before, the other at {0:0.0}% again", end[1]));
        }
    }

    static void Splitting()
    {
        Console.WriteLine("Sharing one limit");
        foreach (double[] use in new[] { new double[] { 0 }, new double[] { 0, 0, 0 }, new double[] { .5, 0, 0, .1 }, Enumerable.Repeat(.01, 60).ToArray() })
            Near(Share.Split(.1, use, .002).Sum(), .0999999, .1000001, use.Length + " pieces get the whole and no more");
        double[] p = Share.Split(.1, Enumerable.Range(0, 30).Select(i => i == 0 ? .1 : 0).ToArray(), .002);
        Ok(p[0] > .04 && p.All(x => x > 0), "one busy piece of 30 gets most, nobody gets nothing");
        Ok(Share.Split(1, new double[0], 1).Length == 0, "no pieces");
    }

    /// <summary>A made-up line: what comes in is about 50 times what may go out, up to its full speed.</summary>
    static double Line(Throttle t, double limit, double ratio, double full, int steps, out double peak)
    {
        double rate = full, sum = 0; peak = 0;
        for (int i = 0; i < steps; i++)
        {
            double up = t.Step(rate, limit);
            rate = Math.Min(full, up * ratio);
            if (i > 12) { sum += rate; peak = Math.Max(peak, rate); }
        }
        return sum / (steps - 13);
    }

    static void Speed()
    {
        Console.WriteLine("Holding a speed");
        foreach (double ratio in new double[] { 20, 50, 150, 500 })
            foreach (double kb in new double[] { 200, 500, 3000 })
            {
                double peak, avg = Line(new Throttle(), kb * 1024, ratio, 12e6, 60, out peak) / 1024;
                double floor = 1500 * ratio / 1024; // some lines need so few answers that the lowest setting still lets more through
                Near(avg, kb * .8, Math.Max(kb, floor) * 1.1, "download x" + ratio + " held to " + kb + " KB/s");
            }
        double p2;
        Near(Line(new Throttle(), 500 * 1024, 1, 5e6, 60, out p2) / 1024, 400, 550, "upload held to 500 KB/s");
        Throttle t = new Throttle();
        for (int i = 0; i < 100; i++) t.Step(100, 500 * 1024);
        Ok(t.Up < 500 * 1024 / 20, "a quiet program does not save up for a burst");
        for (int i = 0; i < 100; i++) t.Step(9e6, 500 * 1024);
        Ok(t.Failing, "it notices when the limit has no effect");
        t.Shut(0);
        Ok(!t.Failing, "cut off, and nothing moves: fine");
        for (int i = 0; i < 30; i++) t.Shut(i % 5 == 0 ? 2e6 : 1400);
        Ok(!t.Failing, "a few last drops are no failure");
        for (int i = 0; i < 12; i++) t.Shut(3e5);
        Ok(t.Failing, "cut off, and it still goes on: it notices");
        long[] turns = { 100, 200, 300 };
        Ok(!Throttle.Ours(new long[0], 5) && !Throttle.Ours(turns, 99) && Throttle.Ours(turns, 100) && Throttle.Ours(turns, 199) && !Throttle.Ours(turns, 250) && Throttle.Ours(turns, 900), "it knows which connections are from before");
    }

    static void Watts()
    {
        Console.WriteLine("Watts");
        Settings s = new Settings { Rest = 10 };
        AppGroup a = G("a"), b = G("b");
        a.Procs[0].CpuShare = .3; b.Procs[0].CpuShare = .1;
        Meter m = new Meter();
        for (int i = 0; i < 600; i++) m.Step(new Reading { Cpu = 5, Dram = 1, Laptop = true }, new[] { G("x") }, 0, s, 1); // idling teaches it 5 W
        Power p = m.Step(new Reading { Cpu = 45, Dram = 1, Laptop = true }, new[] { a, b }, .4, s, 1);
        Near(p.Total, 56 / .88 - .01, 56 / .88 + .01, "56 W inside is 63.6 W at the wall");
        Near(a.Watts, 29, 30.1, "three quarters of the work, three quarters of the watts");
        Near(a.Watts + b.Watts + p.Base, p.Total - .001, p.Total + .001, "everything adds up to the whole");
        Reading r = new Reading { Cpu = 45, Dram = 1, Card = 40, HasCard = true, Laptop = true };
        r.Gpu[a.Procs[0].Pid] = new[] { 0, .9, .9 };
        for (int i = 0; i < 2; i++) p = m.Step(r, new[] { a, b }, .4, s, 1);
        Ok(a.GpuShare > .89 && p.Card == 40, "the card's share reaches the program");
        Meter late = new Meter();
        r.CardUse = .9;
        p = late.Step(r, new[] { a, b }, .4, s, 1);
        Near(a.Watts, 66, 67, "started in the middle of a game, the game pays from the first second");
        for (int i = 0; i < 7200; i++) late.Step(r, new[] { a, b }, .4, s, 1);
        Near(a.Watts, 66, 67, "and still after two hours");
        s = new Settings();
        for (int i = 0; i < 400; i++) p = m.Step(new Reading { Cpu = 8, Dram = 1, Laptop = true, HasBattery = true, OnBattery = true, Drain = 21 }, new[] { a }, .1, s, 1);
        Near(p.Total, 20.5, 21.5, "on battery the whole is what the battery says");
        Ok(p.FromBattery && m.HasLearned && Math.Abs(m.Learned - 12) < .5, "and it teaches what screen and board use: 12 W");
        s.Rest = m.Learned; p = m.Step(new Reading { Cpu = 8, Dram = 1, Laptop = true }, new[] { a }, .1, s, 1);
        Near(p.Total, 23.4, 24.3, "back on the charger that is remembered");
        Power q = new Power { Cpu = 20, Ram = 2, Card = 30 };
        Near(Meter.RestFrom(80, q), 18.3, 18.5, "a meter at the wall that shows 80 W");
        p = m.Step(new Reading { Laptop = false }, new[] { a }, .5, new Settings(), 1);
        Ok(!p.CpuMeasured && p.Cpu > 30 && p.Total > 60, "a PC without meters gets an estimate, marked as one");
        Reading z = new Reading();
        Sensors.Processor(z, new Dictionary<string, double> { { "RAPL_Package0_PKG", 40000 }, { "RAPL_Package1_PKG", 20000 }, { "RAPL_Package0_DRAM", 1500 }, { "RAPL_Package0_PP0", 30000 }, { "RAPL_Package0_PP1", 2000 }, { "_Total", 9 } }.ToList());
        Ok(z.Cpu == 60 && z.Dram == 1.5 && z.Graphics == 2, "two processors add up");
        Sensors.Graphics(z, new Dictionary<string, double> { { "pid_7_luid_0x00000000_0x0000E487_phys_0_eng_0_engtype_3D", 60 }, { "pid_7_luid_0x00000000_0x0000E174_phys_0_eng_0_engtype_3D", 5 }, { "pid_8_luid_0x00000000_0x0000E487_phys_0_eng_0_engtype_3D", 30 }, { "strange", 4 } }.ToList(), new[] { "0x00000000_0x0000E487" });
        Ok(Math.Abs(z.CardUse - .9) < .001 && z.Gpu[7][1] == .6 && z.Gpu[7][0] == .05, "the two graphics cards are told apart");

        p = new Meter().Step(new Reading { Card = 40, HasCard = true, CardChip = true }, new[] { a }, .5, new Settings(), 1);
        Ok(!p.CpuMeasured && p.CardMeasured && p.CardChip && p.Card == 40, "a card with a meter counts, also when the processor has none");
        Ok(!new Meter().Step(new Reading { HasCard = true, CardChip = true }, new[] { a }, .5, new Settings(), 1).CardChip, "and an estimate is never called a chip");
        byte[] list = new byte[4 * Amd.Entry]; // two outputs of one card, a second card, and one inside the processor
        string[] ids = { "PCI_VEN_1002&DEV_67DF&SUBSYS_1", "PCI_VEN_1002&DEV_67DF&SUBSYS_1", "pci_ven_1002&dev_67df&subsys_1", "PCI_VEN_1002&DEV_1638&SUBSYS_2" };
        int[] bus = { 6, 6, 9, 12 };
        for (int i = 0; i < 4; i++) { BitConverter.GetBytes(i + 3).CopyTo(list, i * Amd.Entry + 4); BitConverter.GetBytes(bus[i]).CopyTo(list, i * Amd.Entry + Amd.AtBus); System.Text.Encoding.ASCII.GetBytes(ids[i]).CopyTo(list, i * Amd.Entry + Amd.AtId); }
        Ok(string.Join(" ", Amd.Mine(list, new[] { "VEN_1002&DEV_67DF" })) == "3 5", "AMD: each card once, and only the separate ones");
        int[] log = new int[1024];
        bool chip;
        Ok(Amd.FromLog(log, out chip) == -1, "AMD: a log that says nothing is no zero");
        log[1 + 2 * 23] = 1; log[2 + 2 * 23] = 120;
        Ok(Amd.FromLog(log, out chip) == 120 && chip, "AMD: the chip");
        log[1 + 2 * 73] = 1; log[2 + 2 * 73] = 160;
        Ok(Amd.FromLog(log, out chip) == 160 && !chip, "AMD: the whole card, when it knows that");
        Amd none = new Amd(new[] { @"C:\no such folder\atiadlxx.dll" }, new[] { "VEN_1002&DEV_67DF" });
        Ok(none.Read() == -1 && none.Never && none.Read() == -1, "AMD: without its library it stays an estimate");
        none.Close();
    }

    static void Warming()
    {
        Console.WriteLine("Temperatures");
        DateTime now = DateTime.Now, t = now.AddMinutes(-30), boot = now.AddDays(-1);
        Func<string, double, Warm> warm = (key, now1) => new Warm { Key = key, Part = key == "gpu" ? Part.Graphics : Part.Disk, Label = key == "gpu" ? "" : "C:", Model = "m", Now = now1 };
        Climate m = new Climate();
        Session ended = null;
        for (int i = 0; i <= 600; i++) // twenty minutes, ten of them in a game
        {
            bool play = i >= 100 && i < 400;
            Session e = m.Add(t.AddSeconds(2 * i), 2, new[] { warm("gpu", play ? 70 + i % 5 : 40), warm("disk", 30) }, play ? "game:x" : null, play ? "Game X" : null, boot);
            if (e != null) ended = e;
        }
        Range r = m.Over("gpu", now.AddHours(-23));
        Ok(r.Min == 40 && r.Max == 74 && Math.Abs(r.Average - 56) < .5, "lowest, highest and average: " + r.Min + " " + r.Max + " " + r.Average.ToString("0.0"));
        Ok(ended != null && ended.Name == "Game X" && ended.Of["gpu"].Min == 70 && ended.Of["gpu"].Max == 74 && Math.Abs((ended.End - ended.Start).TotalMinutes - 10) < .2, "a game that ends says how warm it got, without the time before and after it");
        Ok(m.Say(ended) == "Graphics card 70 to 74 °C, Disk C: 30 °C", m.Say(ended));
        Ok(m.Sessions(9).Count == 2 && m.Sessions(9).Count(s => s.Key == "" && s.Open) == 1, "the session of the PC goes on");
        Ok(m.Hours("gpu", now).Count == 24 && m.Hours("gpu", now).Any(s => s.Range != null && s.Range.Max == 74) && m.Days("gpu", now).Count == 30 && m.Months("gpu", now).Count(s => s.Range != null) >= 1 && m.Hours("none", now).All(s => s.Range == null), "hours, days and months, empty where nothing is known");
        string f = Path.Combine(Path.GetTempPath(), "sys-torming-test-" + Guid.NewGuid().ToString("N"), "heat.txt");
        m.Save(f, now); m.Save(f, now);
        Climate n = Climate.Load(f);
        Range q = n.Over("gpu", now.AddDays(-20));
        Ok(q.Min == 40 && q.Max == 74 && Math.Abs(q.Average - r.Average) < .1 && n.Sessions(9).Count == 2 && n.Say(n.Sessions(9).First(s => s.Key != "")) == m.Say(ended) && n.Sensors(now.AddDays(-2)).Count == 2, "it all comes back from the disk");
        n.Add(t.AddMinutes(24), 2, new[] { warm("gpu", 41) }, null, null, boot);
        Ok(n.Sessions(9).Count(s => s.Key == "") == 1, "closed and opened again within minutes: the same session");
        n.Add(t.AddMinutes(25), 2, new[] { warm("gpu", 41) }, null, null, t.AddMinutes(24.9).AddMinutes(1));
        Ok(n.Sessions(9).Count(s => s.Key == "") == 2, "but not when the PC was switched off in between");
        n.Add(t.AddMinutes(60), 2, new[] { warm("gpu", 41) }, null, null, boot);
        Ok(n.Sessions(9).Count(s => s.Key == "") == 2 && n.Sessions(9).Count(s => s.Key == "" && s.Open) == 1, "after sleep a new one starts, and one of a few seconds is forgotten");
        Ok(Climate.Parse(new[] { "", "h", "d\tgpu\tx\t1\t2", "s\tnever", "t\tgpu\t1", "n\tgpu\tNothing\t\t", "d\tgpu\t2026-01-01T00:00\t90\t2026-01-01T00:00\t20\t2026-01-01T00:00\t30\t5" }).Sessions(9).Count == 0, "nonsense is ignored");
        Directory.Delete(Path.GetDirectoryName(f), true);
        Ok(!Warm.Sane(0) && !Warm.Sane(-40) && !Warm.Sane(255) && Warm.Sane(28), "what no part can have is no temperature");

        byte[] b = new byte[40]; b[12] = 1; b[26] = 33;
        Ok(Disks.Told(b) == 33 && Disks.Told(new byte[40]) == -1 && Disks.Told(null) == -1, "a disk, as Windows tells it");
        b = new byte[516]; b[6] = 190; b[11] = 29; b[18] = 194; b[23] = 31;
        Ok(Disks.Smart(b) == 31 && Disks.Smart(new byte[516]) == -1 && Disks.Smart(null) == -1, "a disk, from its own notes");
        b[18] = 5;
        Ok(Disks.Smart(b) == 29, "or the air around it");

        byte[] c = new byte[CoreTemp.Size];
        Action<int, float> put = (at, v) => BitConverter.GetBytes(v).CopyTo(c, at);
        BitConverter.GetBytes(4).CopyTo(c, CoreTemp.AtCores); BitConverter.GetBytes(1).CopyTo(c, CoreTemp.AtCores + 4); BitConverter.GetBytes(95).CopyTo(c, CoreTemp.AtMost);
        for (int i = 0; i < 4; i++) put(CoreTemp.AtNow + 4 * i, 50 + i);
        System.Text.Encoding.ASCII.GetBytes("Some CPU").CopyTo(c, CoreTemp.AtName);
        Ok(CoreTemp.Parse(c).Now == 53 && CoreTemp.Parse(c).Model == "Some CPU", "Core Temp: the hottest core");
        c[CoreTemp.AtBelow] = 1;
        Ok(CoreTemp.Parse(c).Now == 45, "Core Temp: when it says how far it is from the limit");
        c[CoreTemp.AtBelow] = 0; c[CoreTemp.AtFahrenheit] = 1; for (int i = 0; i < 4; i++) put(CoreTemp.AtNow + 4 * i, 122);
        Ok(Math.Abs(CoreTemp.Parse(c).Now - 50) < .01 && CoreTemp.Parse(new byte[CoreTemp.Size]) == null, "Core Temp: Fahrenheit, and nothing at all");
        string shared = "Sys-Torming-test-" + Guid.NewGuid().ToString("N");
        using (System.IO.MemoryMappedFiles.MemoryMappedFile map = System.IO.MemoryMappedFiles.MemoryMappedFile.CreateNew(shared, 8192))
        {
            using (System.IO.MemoryMappedFiles.MemoryMappedViewAccessor v = map.CreateViewAccessor()) v.WriteArray(0, c, 0, c.Length);
            Ok(CoreTemp.Read(shared) != null && Math.Abs(CoreTemp.Read(shared).Now - 50) < .01, "Core Temp: read the way it shares it");
        }
        Ok(CoreTemp.Read(shared) == null, "and nothing when it does not run");
    }

    static void Adding()
    {
        Console.WriteLine("Hours, days, months");
        Book b = new Book();
        DateTime t = new DateTime(2026, 3, 1, 0, 0, 0);
        AppGroup g = G("a"); g.Watts = 30;
        Power p = new Power { Total = 100 };
        for (int i = 0; i < 360 * 24; i++) b.Add(t.AddSeconds(i * 10), 10, p, new[] { g });
        Near(b.Today(t), 2399.9, 2400.1, "100 W for a day is 2.4 kWh");
        Near(b.Top(t, 5)[0].Value, 719.9, 720.1, "30 W of it was one program");
        b.Add(t.AddDays(1), 3600, p, new[] { g });
        Near(b.Today(t.AddDays(1)), 0, .0001, "an hour asleep is not counted");
        Near(b.Month(t.AddDays(20)), 2399.9, 2400.1, "the month");
        Ok(b.PerMonth(t.AddDays(1)) < 0, "no forecast from one day");
        string f = Path.Combine(Path.GetTempPath(), "sys-torming-test-" + Guid.NewGuid().ToString("N"), "energy.txt");
        b.Save(f, t.AddDays(1));
        Book c = Book.Load(f);
        Near(c.Today(t), 2399, 2401, "comes back from the file");
        Ok(c.Top(t, 1)[0].Key == "a" && c.Hours(t.AddHours(23)).Count == 24 && c.Days(t).Count == 30 && c.Months(t).Count == 12, "with names and bars");
        L.Greek = true;
        c.Export(Path.Combine(Path.GetDirectoryName(f), "x.csv"), new Settings());
        Ok(File.ReadAllLines(Path.Combine(Path.GetDirectoryName(f), "x.csv"))[1].Contains(";0,1000;"), "a Greek spreadsheet gets commas for decimals");
        L.Greek = false;
        File.AppendAllText(f, "h\tnonsense\t1\t1\nh\t2026-03-01T05\t-4\t1\n\n\t\n");
        Near(Book.Load(f).Today(t), 2399, 2401, "nonsense in the file is ignored");
        Directory.Delete(Path.GetDirectoryName(f), true);
    }

    static void Cooperating()
    {
        Console.WriteLine("With Ram-Ming");
        RamMing r = RamMing.Parse(new[] { "pace=Balanced", "auto=1", "app:discord=Close", @"dir:x", @"app:dir:c:\a=b=Never" });
        r.Running = true;
        Ok(r.Auto && r.MayClose("discord") && !r.MayClose("steam"), "knows what Ram-Ming may close");
        Ok(r.Never(@"dir:c:\a=b"), "knows what Ram-Ming never touches");
        DateTime t = DateTime.UtcNow;
        Focus f = new Focus(); AppGroup game = G("game:x", true), no = G(@"dir:c:\a=b"); game.LastFront = t;
        Settings s = new Settings { Welcomed = true };
        f.Look(new[] { game, no }, s, t);
        Ok(!Wish.For(no, s, r, f, false, t).Any, "game mode leaves those alone too");
        r.Running = false;
        Ok(!r.MayClose("discord"), "closed Ram-Ming closes nothing");
    }

    static void Rooming()
    {
        Console.WriteLine("Making room in RAM without Ram-Ming");
        Room r = new Room();
        DateTime t = new DateTime(2026, 1, 1);
        AppGroup idle = G("idle"), busy = G("busy"), loud = G("loud"), front = G("front"), small = G("small"), game = G("game:x", true), safe = G("safe", false, "Security"), bigger = G("bigger");
        busy.Procs[0].CpuShare = .1; loud.Audio = true; front.Front = true; small.Procs[0].Ram = 20 << 20; bigger.Procs[0].Ram = 300 << 20;
        AppGroup[] all = { idle, busy, loud, front, small, game, safe, bigger };
        Func<double, bool, bool, int, string> pick = (used, focus, hand, minutes) => string.Join(",", r.Pick(all, g => true, used, focus, hand, t.AddMinutes(minutes)).Select(g => g.Key));
        Ok(pick(.7, false, false, 0) == "", "nobody is idle at the first look");
        Ok(pick(.7, false, false, 4) == "" && pick(.7, false, false, 6) == "bigger", "after five quiet minutes the biggest idle one, one at a time");
        Ok(pick(.5, true, false, 7) == "", "with room enough nobody is disturbed");
        r.Packed(bigger, t.AddMinutes(7)); bigger.Procs[0].Ram = 90 << 20; r.Count(all, t.AddMinutes(7.1));
        long bytes; string who;
        Ok(r.Result(out bytes, out who) && bytes == 210 << 20 && who == "bigger", "it tells what came free: 210 MB");
        Ok(!r.Result(out bytes, out who), "and tells it once");
        Ok(pick(.7, false, false, 8) == "idle", "then the next one");
        r.Packed(idle, t.AddMinutes(8)); idle.Procs[0].Ram = 195 << 20; r.Count(all, t.AddMinutes(8.1));
        Ok(pick(.9, false, false, 30) == "", "not again and again when it only takes the same back");
        bigger.Procs[0].Ram = 280 << 20;
        Ok(pick(.7, false, false, 31) == "bigger", "but again when it has grown");
        Ok(pick(.3, false, true, 32) == "bigger,idle", "by hand: all that do nothing, never games, security, sound or what you look at");
        bigger.Procs[0].CpuShare = .2;
        Ok(pick(.9, false, false, 33) == "" && pick(.9, false, true, 33) == "idle", "one that started to work is left alone");
        Ok(r.Pick(all, g => false, .9, false, true, t.AddMinutes(34)).Count == 0, "nor one with a RAM limit, or that Ram-Ming must never touch");
        Ok(Room.Patience(.7, true) == TimeSpan.FromMinutes(1) && Room.Patience(.9, false) == TimeSpan.FromMinutes(1), "sooner in a game or when RAM is nearly full");
    }

    static void MakeRoom()
    {
        Console.WriteLine("Making room in RAM, for real");
        using (Trial t = new Trial("store 300 14000"))
        {
            Room r = new Room();
            AppGroup g = t.Look();
            for (int i = 0; i < 3; i++) { Thread.Sleep(1000); g = t.Look(); }
            Near(g.Ram >> 20, 290, 340, "before: MB");
            List<AppGroup> pick = r.Pick(new[] { g }, x => true, .5, false, true, DateTime.UtcNow);
            Ok(pick.Count == 1 && Act.Pack(g.Procs[0]), "it is idle, and Windows packs it");
            r.Packed(g, DateTime.UtcNow);
            Thread.Sleep(2000); g = t.Look(); r.Count(new[] { g }, DateTime.UtcNow);
            long bytes; string who;
            Ok(r.Result(out bytes, out who), "there is something to tell");
            Near(bytes >> 20, 250, 340, "made free: MB");
            t.All[0].WaitForExit(20000);
            Ok(t.All[0].HasExited && t.All[0].ExitCode == 0, "it goes on afterwards and has lost nothing");
        }
    }

    static void Preferences()
    {
        Console.WriteLine("Choosing a graphics card");
        Ok(Cards.With("SwapEffectUpgradeEnable=1;GpuPreference=2;", "GpuPreference=1;") == "SwapEffectUpgradeEnable=1;GpuPreference=1;", "other choices in the same line stay");
        string dir = Path.Combine(Path.GetTempPath(), "sys-torming-test-" + Guid.NewGuid().ToString("N"));
        Cards.Key = @"Software\Sys-Torming-test";
        using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Cards.Key))
        {
            k.SetValue(@"C:\had.exe", "GpuPreference=2;"); k.SetValue(@"C:\theirs.exe", "");
            Cards c = new Cards(Path.Combine(dir, "cards.txt"));
            foreach (string p in new[] { @"C:\had.exe", @"C:\new.exe", @"C:\theirs.exe" }) c.Save(p, p == @"C:\had.exe" ? "a" : "b");
            c.Save(@"C:\Program Files\WindowsApps\x\y.exe", "a");
            Ok((string)k.GetValue(@"C:\new.exe") == "GpuPreference=1;" && k.ValueCount == 3, "set for programs, not for Store apps");
            k.SetValue(@"C:\theirs.exe", "GpuPreference=2;");
            c = new Cards(Path.Combine(dir, "cards.txt")); // as after a restart
            c.Restore(p => p == "b");
            Ok((string)k.GetValue(@"C:\had.exe") == "GpuPreference=1;", "only for the program that was changed");
            c.Restore(p => true);
            Ok((string)k.GetValue(@"C:\had.exe") == "GpuPreference=2;" && k.GetValue(@"C:\new.exe") == null, "back as it was");
            Ok((string)k.GetValue(@"C:\theirs.exe") == "GpuPreference=2;", "what you changed yourself since stays");
        }
        Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(Cards.Key, false);
        Directory.Delete(dir, true);
    }

    // ---------------------------------------------------------------- with real, but fake programs
    sealed class Trial : IDisposable
    {
        public readonly List<Process> All = new List<Process>();
        readonly Scanner scanner = new Scanner();
        public readonly Hands Hands = new Hands();
        public Trial(params string[] fakes) { foreach (string f in fakes) All.Add(Start(f)); Thread.Sleep(700); Look(); }
        public static Process Start(string args) { return Process.Start(new ProcessStartInfo(Fake, args) { UseShellExecute = false, CreateNoWindow = true }); }

        /// <summary>Only the programs of this test, also when others run beside it.</summary>
        public AppGroup Look()
        {
            HashSet<int> mine = new HashSet<int>(All.Select(p => p.Id));
            List<Proc> p2 = scanner.Scan(DateTime.UtcNow).SelectMany(g => g.Procs).ToList();
            for (int again = 0; again < 3; again++) foreach (Proc p in p2) if (mine.Contains(p.Parent) && p.Name == "Fake.exe") mine.Add(p.Pid);
            return new AppGroup { Id = new Identity { Key = "fake", Name = "Fake" }, Procs = p2.Where(p => mine.Contains(p.Pid)).ToList() };
        }

        public AppGroup Run(Wish w, int seconds)
        {
            AppGroup g = null;
            for (int i = 0; i < seconds; i++) { Thread.Sleep(1000); g = Look(); Hands.Apply(new[] { g }, x => w); }
            return g;
        }

        public double Average(Wish w, int seconds, Func<AppGroup, double> what) { double s = 0; for (int i = 0; i < seconds; i++) s += what(Run(w, 1)); return s / seconds; }

        public void Dispose()
        {
            Hands.Release();
            foreach (Proc p in Look().Procs) try { using (Process q = Process.GetProcessById(p.Pid)) if (q.ProcessName == "Fake") q.Kill(); } catch (Exception) { }
        }
    }

    static void Cpu()
    {
        Console.WriteLine("Processor");
        Wish w = new Wish { Cpu = 12 };
        using (Trial t = new Trial("burn 3", "boxed 2", "parent 4000"))
        {
            Near(t.Average(new Wish(), 2, g => g.CpuShare * 100), 25, 100, "free: percent of the processor");
            t.Run(w, 4);
            Near(t.Average(w, 5, g => g.CpuShare * 100), 7, 14, "held to 12%, with one piece already in a fence and one born later");
            Ok(t.Look().Procs.Count == 4 && t.Hands.Problem("fake") == "", "all four pieces were found and held");
            t.Run(new Wish(), 1);
            Near(t.Average(new Wish(), 2, g => g.CpuShare * 100), 25, 100, "free again");
            double low = 1; for (int i = 0; i < 4; i++) low = Math.Min(low, t.Run(new Wish { Cpu = 5 }, 1).CpuShare);
            Near(low * 100, 2, 6.5, "it comes down without standing still: its worst second");
            Near(t.Average(new Wish { Cpu = 5 }, 4, g => g.CpuShare * 100), 2, 6.5, "held a second time, to 5%");
        }
        // a launcher that is held must not pass its limit on to the game it starts
        using (Trial t = new Trial("parent 3000"))
        {
            Process launcher = t.All[0];
            Func<AppGroup> only = () => { AppGroup g = t.Look(); g.Procs = g.Procs.Where(p => p.Pid == launcher.Id).ToList(); return g; };
            for (int i = 0; i < 4; i++) { t.Hands.Apply(new[] { only() }, x => new Wish { Cpu = 2 }); Thread.Sleep(1000); }
            t.Look(); Thread.Sleep(2000);
            Near(t.Look().Procs.Where(p => p.Pid != launcher.Id).Sum(p => p.CpuShare) * 100, 12, 100, "what a held launcher starts is free");
        }
    }

    static void Ram()
    {
        Console.WriteLine("RAM");
        using (Trial t = new Trial("ram 300", "ram 100"))
        {
            Near(t.Run(new Wish(), 1).Ram >> 20, 380, 460, "free: MB");
            Wish w = new Wish { Ram = 150 };
            AppGroup g = t.Run(w, 6);
            Near(g.Ram >> 20, 90, 175, "held to 150 MB together");
            Ok(t.All.All(p => !p.HasExited), "both still run");
            foreach (Process p in t.All) Squeeze(p); // what Ram-Ming does to idle programs
            Near(t.Run(w, 3).Ram >> 20, 60, 175, "after Ram-Ming squeezed them the limit still holds");
            Near(t.Run(new Wish(), 3).Ram >> 20, 380, 460, "free again: everything comes back");
        }
    }
    [System.Runtime.InteropServices.DllImport("psapi.dll")] static extern bool EmptyWorkingSet(IntPtr h);
    static void Squeeze(Process p) { EmptyWorkingSet(p.Handle); }

    static void Net()
    {
        Console.WriteLine("Internet (needs a connection)");
        Wish ready = new Wish { Ready = true }, w = new Wish { Net = 300, Ready = true }, no = new Wish { Net = Limit.Paused, Ready = true };
        Func<AppGroup, double> kb = g => g.NetPerSec / 1024;
        using (Trial t = new Trial("get 2500"))
        {
            t.Run(ready, 5);
            double free = t.Average(ready, 3, kb);
            if (free < 600) { Console.WriteLine("  skipped: this line gives only {0:0} KB/s now", free); return; }
            t.Run(w, 7);
            Near(t.Average(w, 7, kb), 180, 390, "a download at " + free.ToString("0") + " KB/s, held to 300");
            Ok(t.Hands.Problem("fake") == "", "no problem reported");
            t.Run(no, 3); // what is already on its way still comes in
            Near(t.Average(no, 12, kb), 0, 25, "no internet: KB/s");
            Ok(t.Hands.Problem("fake") == "", "no connection from before");
            double back = 0;
            int wait = 0;
            for (; wait < 40 && back < 450; wait++) back = t.Average(ready, 1, kb); // the other side tries again after longer and longer pauses
            Near(back, 450, 1e6, "free again, after " + wait + " s: KB/s");
        }
    }

    static void Late()
    {
        Console.WriteLine("Internet, when the download was there first");
        using (Trial t = new Trial("get 0"))
        {
            t.Run(new Wish(), 3);
            string said = "";
            double fastest = 0;
            for (int i = 0; i < 24 && said == ""; i++) { fastest = Math.Max(fastest, t.Run(new Wish { Net = 300 }, 1).NetPerSec / 1024); said = t.Hands.Problem("fake"); }
            if (said == "" && fastest < 600) { Console.WriteLine("  skipped: this line gives only {0:0} KB/s now", fastest); return; }
            Ok(said.StartsWith("Connections from before"), "it says that open connections are still free (" + fastest.ToString("0") + " KB/s)");
        }
        using (Trial t = new Trial("get 0"))
        {
            t.Run(new Wish(), 2);
            t.Run(new Wish { Net = Limit.Paused, Ready = true }, 1);
            Ok(t.Hands.Problem("fake").StartsWith("Connections from before are still open"), "cut off: it says at once that they stay open");
        }
    }

    static void Low()
    {
        Console.WriteLine("Who goes first");
        Func<Process, string> state = p => { IntPtr h = Native.OpenProcess(0x1700, false, p.Id); string s = string.Join(" ", Enumerable.Range(0, Act.Knobs).Select(k => Act.Get(h, k))); Native.CloseHandle(h); return s; };
        using (Trial t = new Trial("idle", "parent 2500"))
        {
            string before = state(t.All[0]);
            Ok(before == "2 2 5 2 1", "a fresh program is ordinary everywhere: " + before);
            t.Run(new Wish { Level = Level.Low }, 5);
            Ok(state(t.All[0]) == "1 1 2 1 0", "low: " + state(t.All[0]));
            Process child = t.Look().Procs.Where(p => t.All.All(x => x.Id != p.Pid)).Select(p => Process.GetProcessById(p.Pid)).First();
            t.Run(new Wish { Level = Level.High }, 1);
            Ok(state(t.All[0]) == "3 2 5 3 2", "priority: " + state(t.All[0]));
            t.Run(new Wish { Level = Level.Low, Card = Card.Last }, 1);
            Ok(state(t.All[0]).Split(' ')[3] == "0", "graphics after all others");
            t.All[0].PriorityClass = ProcessPriorityClass.Idle; // the program changes something itself
            t.Run(new Wish(), 1);
            Ok(state(t.All[0]) == "0 2 5 2 1", "back as before, and its own change stays: " + state(t.All[0]));
            Ok(state(child) == "2 2 5 2 1", "a helper born while held is ordinary afterwards: " + state(child));
        }
        using (Trial t = new Trial("parent 2500")) // a launcher that is held, and the game it starts, which nobody may touch
        {
            Process launcher = t.All[0];
            for (int i = 0; i < 5; i++)
            {
                AppGroup all = t.Look(), a = new AppGroup { Id = new Identity { Key = "launcher", Name = "Launcher", Launcher = true }, Procs = all.Procs.Where(p => p.Pid == launcher.Id).ToList() }, b = new AppGroup { Id = new Identity { Key = "game:x", Name = "Game", Game = true, Lock = "game" }, Procs = all.Procs.Where(p => p.Pid != launcher.Id).ToList() };
                t.Hands.Apply(new[] { a, b }, x => new Wish { Level = Level.Low, Cpu = 3 });
                Thread.Sleep(900);
            }
            Process game = t.Look().Procs.Where(p => p.Pid != launcher.Id).Select(p => Process.GetProcessById(p.Pid)).First();
            Ok(state(launcher) == "2 2 5 1 0", "a held launcher gives way without passing it on: " + state(launcher));
            Ok(state(game) == "2 2 5 2 1", "the game it started is ordinary, and was never touched: " + state(game));
        }
    }

    /// <summary>Holds a program and then falls over without a word.</summary>
    static int Die(int pid, string how)
    {
        Keeper.Program = Me;
        Scanner s = new Scanner();
        Hands h = new Hands();
        for (int i = 0; i < 3; i++)
        {
            AppGroup g = new AppGroup { Id = new Identity { Key = "fake", Name = "Fake" }, Procs = s.Scan(DateTime.UtcNow).SelectMany(x => x.Procs).Where(p => p.Pid == pid).ToList() };
            h.Apply(new[] { g }, x => new Wish { Cpu = 2, Ram = 100, Level = Level.Low });
            Thread.Sleep(1000);
        }
        if (how == "politely") h.Release(); else { Thread.Sleep(1500); Process.GetCurrentProcess().Kill(); }
        return 0;
    }

    static void Fall(string how)
    {
        using (Process f = Trial.Start("ram 250"))
            try
            {
                Thread.Sleep(1200); f.Refresh();
                long before = f.WorkingSet64 >> 20;
                int dead;
                using (Process d = Process.Start(new ProcessStartInfo(Me, "die " + f.Id + " " + how) { UseShellExecute = false, CreateNoWindow = true }))
                {
                    dead = d.Id;
                    if (how != "politely") { Thread.Sleep(3800); Ok(Children(dead) == 1, "one keeper is watching"); f.Refresh(); Ok(f.WorkingSet64 >> 20 < 130 && f.PriorityClass == ProcessPriorityClass.BelowNormal, "held: " + (f.WorkingSet64 >> 20) + " of " + before + " MB, " + f.PriorityClass); }
                    d.WaitForExit(20000);
                }
                Thread.Sleep(4000); f.Refresh();
                Near(f.WorkingSet64 >> 20, before - 15, before + 15, "RAM is free again: MB");
                Ok(Children(dead) == 0, "the keeper left too");
                Ok(f.PriorityClass == ProcessPriorityClass.Normal, "priority is back: " + f.PriorityClass);
                TimeSpan c = f.TotalProcessorTime; Stopwatch w = Stopwatch.StartNew();
                Thread.Sleep(1500); f.Refresh();
                Console.WriteLine("        it uses {0:0.0}% of the processor", (f.TotalProcessorTime - c).TotalMilliseconds / w.ElapsedMilliseconds / Environment.ProcessorCount * 100);
            }
            finally { f.Kill(); }
    }
    static int Children(int pid) { return Native.Processes(Process.GetCurrentProcess().SessionId).Count(p => p.Parent == pid && p.Name == "Tests.exe"); }

    static void Crash() { Console.WriteLine("Sys-Torming falls over: the keeper lifts everything"); Fall("suddenly"); }
    static void Clean() { Console.WriteLine("Sys-Torming quits normally"); Fall("politely"); }

    /// <summary>What the uninstall page would show on this PC. Reads only, deletes nothing.</summary>
    static void Traced(string only)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        Places at = Places.Real();
        Stopwatch w = Stopwatch.StartNew();
        List<Installed> all = Installs.All(at);
        Console.WriteLine("{0} programs in {1} ms", all.Count, w.ElapsedMilliseconds);
        foreach (Installed p in all.Where(p => only == null || p.Name.IndexOf(only, StringComparison.OrdinalIgnoreCase) >= 0))
        {
            Console.WriteLine("== {0} | {1} | {2}{3}", p.Name, p.Publisher, p.Way, p.Why == "" ? "" : ": " + L.T(p.Why));
            if (p.Way != Way.Full || p.Package != null) continue;
            w.Restart();
            List<Trace> t = Traces.Find(p, all, at);
            Console.WriteLine("   names {0} | own: {1} | {2} ms", string.Join(",", p.Names), Installs.Silent(p), w.ElapsedMilliseconds);
            foreach (Trace x in t) Console.WriteLine("   {0}{1} {2,-8} {3} {4}", x.Admin ? "A" : " ", x.Data ? "D" : " ", x.Sort, x.Say(), x.Size > 0 ? Fmt.Size(x.Size) : "");
        }
        good++;
    }

    static void Sense()
    {
        Console.WriteLine("Sensors of this PC (what is missing is estimated)");
        using (Sensors s = new Sensors())
        {
            Scanner sc = new Scanner(); Meter m = new Meter(); Settings set = new Settings();
            Power p = null; List<AppGroup> g = null; Reading r = null;
            Stopwatch w = new Stopwatch();
            sc.Scan(DateTime.UtcNow);
            for (int i = 0; i < 6; i++) { Thread.Sleep(1000); w.Start(); g = sc.Scan(DateTime.UtcNow); r = s.Read(); p = m.Step(r, g, sc.Busy, set, 1); w.Stop(); }
            Console.WriteLine("  total {0:0.0} W = cpu {1:0.0} + ram {2:0.0} + card {3:0.0} + rest {4:0.0} + losses {5:0.0}", p.Total, p.Cpu, p.Ram, p.Card, p.Rest, p.Loss);
            Console.WriteLine("  measured: cpu {0}, card {1} ({2}); laptop {3}, on battery {4}; one look takes {5} ms", p.CpuMeasured, p.CardChip ? "chip only" : p.CardMeasured.ToString(), s.CardName, r.Laptop, r.OnBattery, w.ElapsedMilliseconds / 6);
            Disks d = new Disks();
            d.Read(DateTime.UtcNow); Thread.Sleep(1500);
            foreach (Warm t in r.Warm.Concat(d.Read(DateTime.UtcNow))) Console.WriteLine("  {0,-14} {1,3:0} C  {2}", t.Name, t.Now, t.Model);
            foreach (AppGroup x in g.OrderByDescending(x => x.Watts).Take(6)) Console.WriteLine("    {0,-26} {1,6:0.00} W  cpu {2,5:0.0}%  ram {3,5} MB  net {4,6:0} KB/s  gpu {5,4:0}%  {6}", x.Name, x.Watts, x.CpuShare * 100, x.Ram >> 20, x.NetPerSec / 1024, x.GpuShare * 100, x.Id.Lock == null ? "" : "locked");
            Ok(p.Total > 5 && p.Total < 1500, "a believable total");
            Near(g.Sum(x => x.Watts) + p.Base, p.Total - .01, p.Total + .01, "programs and the rest add up");
        }
    }
}
