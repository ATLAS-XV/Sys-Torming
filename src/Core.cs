// The rules: what each program is, what the user wants for it, and what follows from that.
// Never touches Windows itself, so it can be tested on its own.
// The part that recognises programs comes from Ram-Ming (MIT, ATLAS-XV): both must call the same program by the same key.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace SysTorming
{
    /// <summary>Two languages. Every text is written once, as "English|Greek".</summary>
    public static class L
    {
        public static bool Greek;
        static readonly CultureInfo El = CultureInfo.GetCultureInfo("el-GR"), En = CultureInfo.InvariantCulture;
        public static CultureInfo Culture { get { return Greek ? El : En; } }
        public static string T(string both)
        {
            if (string.IsNullOrEmpty(both)) return "";
            int i = both.IndexOf('|');
            return i < 0 ? both : Greek ? both.Substring(i + 1) : both.Substring(0, i);
        }
        public static string F(string both, params object[] a) { return string.Format(Culture, T(both), a); }
        /// <summary>auto follows Windows: its language, or else the region it is set to.</summary>
        public static void Choose(string setting)
        {
            Greek = setting == "el" || (setting != "en" && (CultureInfo.InstalledUICulture.TwoLetterISOLanguageName == "el" || CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "el" || CultureInfo.CurrentCulture.TwoLetterISOLanguageName == "el"));
        }
    }

    public sealed class Proc
    {
        public int Pid, Parent, Session;
        public string Name = "", Path = "", Company = "", Product = "";
        public long Created, Ram, Set, Want, Cpu, Net = -1; // Ram: its own; Set: with what it shares; Want: what it asked for. Net: -1 when Windows will not say
        public bool Game;
        public double CpuShare, NetPerSec, GpuShare; // since the last look. CpuShare: of the whole processor, 0 to 1
        public string Id { get { return Pid + ":" + Created; } }
    }

    /// <summary>What a program is.</summary>
    public sealed class Identity
    {
        public string Key, Name, Lock; // Lock: the reason to leave it alone completely
        public bool Game, Launcher, Records; // Records: films or streams the screen, so it goes with the game
    }

    /// <summary>All the pieces of one program together, e.g. the 15 processes of a browser.</summary>
    public sealed class AppGroup
    {
        public Identity Id;
        public List<Proc> Procs = new List<Proc>();
        public bool HasWindow, Front, Full, Audio; // Full: in front, and it fills the screen
        public DateTime LastFront;
        public double Watts;

        public string Key { get { return Id.Key; } }
        public string Name { get { return Id.Name; } }
        public long Ram { get { return Procs.Sum(p => p.Ram); } }
        public double CpuShare { get { return Procs.Sum(p => p.CpuShare); } }
        public double NetPerSec { get { return Procs.Sum(p => p.NetPerSec); } }
        public double GpuShare { get { return Math.Min(1, Procs.Sum(p => p.GpuShare)); } }

        public string MainPath
        {
            get
            {
                HashSet<int> mine = new HashSet<int>(Procs.Select(p => p.Pid));
                Proc top = Procs.Where(p => !mine.Contains(p.Parent)).OrderByDescending(p => p.Ram).FirstOrDefault() ?? Procs.First();
                return top.Path;
            }
        }
    }

    public static class Rules
    {
        static readonly string Win = Environment.GetFolderPath(Environment.SpecialFolder.Windows).ToLowerInvariant() + "\\";
        static readonly Regex Hardware = new Regex(@"nvidia|intel|realtek|advanced micro|\bamd\b|mediatek|asus|micro-star|\bmsi\b|lenovo|hewlett|\bhp\b|\bdell\b|acer|synaptics|\belan\b|logitech|razer|corsair|dolby|nahimic|qualcomm", RegexOptions.IgnoreCase);
        static readonly Regex Security = new Regex(@"nordvpn|nordsec|nord security|protonvpn|proton vpn|expressvpn|surfshark|mullvad|wireguard|openvpn|defender|malwarebytes|\beset\b|kaspersky|bitdefender|avast|\bavg\b|norton|mcafee|sophos|f-secure|withsecure|trend micro|webroot|panda security|comodo|g data|avira|crowdstrike|cisco|tailscale|zerotier|fortinet|forticlient|globalprotect|palo alto|sentinelone|cylance|\bvpn\b|bitwarden|keepass|1password|proton pass|lastpass|dashlane|keeper security|roboform|enpass|authenticator", RegexOptions.IgnoreCase);
        // Touching anti-cheat can cost someone their game account, and a screen reader that slows down leaves its user alone.
        static readonly Regex Care = new Regex(@"anti-?\s?cheat|battleye|\bbeservice|\bvanguard\b|\bvgtray|faceit|punkbuster|xigncode|nprotect|\bnvda\b|nv access|freedom scientific|\bjaws\b|zoomtext|vispero|dolphin computer access|tobii", RegexOptions.IgnoreCase);
        static readonly Regex Viewer = new Regex(@"^(brave|chrome|msedge|firefox|opera|vivaldi|vlc|mpc-hc64|mpc-be64|potplayermini64|netflix|microsoft\.media\.player)\.exe$", RegexOptions.IgnoreCase);
        static readonly string[] Vendors = { "common files", "microsoft", "google", "programs", "packages", "epic games", "electronic arts", "ubisoft" };

        /// <summary>The folder this program runs from: it never limits itself.</summary>
        public static string Own = "";
        /// <summary>For trials: every program outside this folder is left alone.</summary>
        public static string Only;

        static Identity Make(string key, string name) { return new Identity { Key = key, Name = name }; }
        static Identity Launcher(string key, string name) { return new Identity { Key = key, Name = name, Launcher = true }; }
        static Identity Locked(string key, string name, string why) { return new Identity { Key = key, Name = name, Lock = why }; }
        static Identity System() { return Locked("windows", "Windows", "Part of Windows|Μέρος των Windows"); }
        static Identity Playing(Proc p, string path) { Identity i = Locked("game:" + global::System.IO.Path.GetDirectoryName(path), Best(p, "Game"), "Game: never held back, the others make way|Παιχνίδι: δεν το περιορίζω, τα άλλα κάνουν χώρο"); i.Game = true; return i; }

        // Other places that start games. Their names and keys stay as in Ram-Ming.
        static readonly Regex Starts = new Regex(@"\\battle\.net\\|\\gog galaxy\\|\\ea desktop\\|\\ubisoft game launcher\\|\\riot client\\|\\rockstar games\\launcher\\|\\amazon games\\|\\playnite\\|\\heroic\\|\\itch\\|\\minecraft launcher\\|\\origin\\|\\gamingservices", RegexOptions.IgnoreCase);

        static readonly Regex Recorder = new Regex(@"\\(obs-studio|streamlabs[^\\]*|xsplit[^\\]*|medal[^\\]*|bandicam|fraps|dxtory[^\\]*|mirillis)\\", RegexOptions.IgnoreCase);

        static readonly Regex Parts = new Regex(@"\b(nvidia|intel|realtek|advanced micro|amd|mediatek|asus|asustek|micro-star|msi|lenovo|hewlett|hp|dell|acer|synaptics|elan|logitech|razer|corsair|dolby|nahimic|dts|qualcomm)\b|\bdrivers?\b", RegexOptions.IgnoreCase);
        /// <summary>Programs that only their own uninstaller may take away: force could leave the PC without protection, without a driver, or unable to start. Null for all others.</summary>
        public static string Delicate(string who) { return Care.IsMatch(who) || Security.IsMatch(who) ? "Security|Ασφάλεια" : Parts.IsMatch(who) ? "Runs your hardware|Δουλεύει το υλικό σου" : null; }

        /// <summary>A browser or video player: full screen means a film, not a game.</summary>
        public static bool IsViewer(string name) { return Viewer.IsMatch(name); }

        // Where the launchers put games. The second kind holds the launcher too, which is not a game.
        static readonly string[] Libraries = { "\\steamapps\\common\\", "\\xboxgames\\", "\\gog games\\", "\\gog galaxy\\games\\", "\\ea games\\", "\\origin games\\", "\\ubisoft game launcher\\games\\", "\\amazon games\\library\\" };
        static readonly string[][] Mixed = { new[] { "\\epic games\\", "launcher\\", "epic online services\\", "directxredist\\", "ue_" }, new[] { "\\riot games\\", "riot client\\" }, new[] { "\\rockstar games\\", "launcher\\", "social club\\" } };

        public static bool IsGame(string path)
        {
            string p = path.ToLowerInvariant();
            if (Libraries.Any(l => p.Contains(l))) return true;
            foreach (string[] m in Mixed)
            {
                int i = p.IndexOf(m[0], StringComparison.Ordinal);
                if (i >= 0) return !m.Skip(1).Any(not => p.Substring(i + m[0].Length).StartsWith(not));
            }
            return false;
        }

        public static Identity Identify(Proc p)
        {
            Identity i = Who(p);
            if (Only != null && i.Lock == null && !(p.Path ?? "").StartsWith(Only, StringComparison.OrdinalIgnoreCase)) i.Lock = "Not part of this trial|Εκτός δοκιμής";
            if (i.Lock == null && Starts.IsMatch(p.Path ?? "")) i.Launcher = true;
            if (i.Lock == null && Recorder.IsMatch(p.Path ?? "")) i.Records = true;
            return i;
        }

        static Identity Who(Proc p)
        {
            string path = (p.Path ?? "").ToLowerInvariant();
            if (path == "" || path.StartsWith(Win)) return System();
            if (Own != "" && path.StartsWith(Own.ToLowerInvariant() + "\\") || p.Name.Equals("Sys-Torming.exe", StringComparison.OrdinalIgnoreCase)) return Locked("self", "Sys-Torming", "This program|Αυτό το πρόγραμμα");
            if (p.Name.Equals("Ram-Ming.exe", StringComparison.OrdinalIgnoreCase)) return Locked("ram-ming", "Ram-Ming", "Works together with Sys-Torming|Συνεργάζεται με το Sys-Torming");
            string who = p.Company + " " + p.Product + " " + p.Name;
            // before the games: an anti-cheat often lies in the folder of its game, and must not make the game look open
            if (Care.IsMatch(who)) return Locked("safe:" + Folder(path), Best(p, p.Name), "Must keep running|Πρέπει να τρέχει ελεύθερο");
            if (IsGame(path)) return Playing(p, path);
            if (Security.IsMatch(who)) return Locked("safe:" + Folder(path), Best(p, p.Name), "Security|Ασφάλεια");
            if (path.Contains("\\windows defender")) return System();

            int w = path.IndexOf("\\windowsapps\\", StringComparison.Ordinal);
            if (w >= 0)
            {
                string pkg = path.Substring(w + 13).Split('\\')[0].Split('_')[0];
                if (pkg.StartsWith("openai.")) return Make("chatgpt", "ChatGPT");
                if (pkg == "claude") return Make("claude", "Claude");
                if (pkg == "microsoftwindows.client.webexperience" || pkg == "microsoft.widgetsplatformruntime" || pkg == "microsoft.startexperiencesapp") return Make("widgets", "Microsoft Widgets");
                if (pkg == "microsoftwindows.crossdevice" || pkg == "microsoft.yourphone") return Make("phone", "Phone Link");
                if (pkg.StartsWith("microsoftwindows.") || pkg.StartsWith("microsoft.windows") || pkg.StartsWith("microsoft.sechealth")) return System();
                if (p.Game && !IsViewer(p.Name)) return Playing(p, path);
                return Make("pkg:" + pkg, Best(p, pkg));
            }
            if (path.EndsWith("\\claude.exe") || path.Contains("\\appdata\\local\\claude")) return Make("claude", "Claude");
            if (path.Contains("\\steam\\steam") || path.Contains("\\steam\\bin\\")) return Launcher("steam", "Steam");
            if (path.Contains("\\epic games\\")) return Launcher("epic", "Epic Games");
            if (path.Contains("\\wargaming.net\\gamecenter\\")) return Launcher("wargaming", "Wargaming Game Center");
            if (path.Contains("\\appdata\\local\\discord")) return Make("discord", "Discord");
            if (path.Contains("\\microsoft onedrive\\") || path.Contains("\\microsoft\\onedrive\\")) return Make("onedrive", "OneDrive");
            if (path.Contains("\\proton\\drive\\")) return Make("protondrive", "Proton Drive");
            if (path.Contains("\\clicktorun\\")) return System();
            if (p.Game && !IsViewer(p.Name)) return Playing(p, path); // after the launchers: they carry the same files
            if (Hardware.IsMatch(p.Company) || Hardware.IsMatch(Folder(path))) return Locked("hw:" + Folder(path), Best(p, p.Name), "Runs your hardware|Δουλεύει το υλικό σου");
            return Make("dir:" + Folder(path), Best(p, p.Name));
        }

        /// <summary>Without line breaks and invisible characters, which could make a name look like something else.</summary>
        static string Plain(string s)
        {
            return new string((s ?? "").Where(c => { UnicodeCategory u = char.GetUnicodeCategory(c); return u != UnicodeCategory.Control && u != UnicodeCategory.Format && u != UnicodeCategory.LineSeparator && u != UnicodeCategory.ParagraphSeparator; }).ToArray()).Trim();
        }

        static string Best(Proc p, string fallback)
        {
            string s = Plain(p.Product);
            fallback = Plain(fallback);
            if (s.Length < 2 || s.Length > 40 || s.IndexOf("Operating System", StringComparison.OrdinalIgnoreCase) >= 0) s = fallback;
            return s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? s.Substring(0, s.Length - 4) : s;
        }

        /// <summary>The install folder: the first part after Program Files, AppData and so on.</summary>
        public static string Folder(string path)
        {
            string p = path.ToLowerInvariant();
            foreach (string root in new[] { "\\program files (x86)\\", "\\program files\\", "\\appdata\\local\\programs\\", "\\appdata\\local\\", "\\appdata\\roaming\\", "\\programdata\\" })
            {
                int i = p.IndexOf(root, StringComparison.Ordinal);
                if (i < 0) continue;
                string[] seg = p.Substring(i + root.Length).Split('\\');
                if (seg.Length == 1 || seg[0] == "temp") break; // a shared folder: every program on its own
                return Vendors.Contains(seg[0]) && seg.Length > 2 ? seg[0] + "\\" + seg[1] : seg[0];
            }
            return global::System.IO.Path.GetDirectoryName(p) ?? p;
        }

        /// <summary>Collects processes into programs. A WebView2 belongs to whoever opened it.</summary>
        public static List<AppGroup> Group(IList<Proc> all, int mySession)
        {
            Dictionary<int, Proc> byPid = new Dictionary<int, Proc>();
            foreach (Proc p in all) byPid[p.Pid] = p;
            Dictionary<string, AppGroup> groups = new Dictionary<string, AppGroup>();
            foreach (Proc p in all.OrderByDescending(x => x.Ram))
            {
                if (p.Pid == 0) continue;
                Proc owner = p;
                for (int hop = 0; hop < 8 && owner.Name.Equals("msedgewebview2.exe", StringComparison.OrdinalIgnoreCase); hop++)
                {
                    Proc up;
                    if (!byPid.TryGetValue(owner.Parent, out up) || up.Created > owner.Created) break;
                    owner = up;
                }
                Identity id;
                try { id = p.Session != mySession ? System() : Identify(owner); }
                catch (ArgumentException) { id = System(); } // a path that makes no sense: leave it alone
                AppGroup g;
                if (!groups.TryGetValue(id.Key, out g)) groups[id.Key] = g = new AppGroup { Id = id };
                g.Procs.Add(p);
            }
            return groups.Values.ToList();
        }
    }

    public enum Level { Normal, Low, High }
    public enum Card { Normal, Last, Saver } // Last: other programs go first. Saver: from its next start on the power-saving graphics card

    /// <summary>What the user wants for one program. 0 means no limit.</summary>
    public sealed class Limit
    {
        public const int MinCpu = 1, MinRam = 100, MinNet = 100, Paused = -1;
        public Level Level;
        public Card Card;
        public int Cpu; // percent of the whole processor, as in Task Manager
        public int Ram; // MB
        public int Net; // KB a second, or Paused
        public bool Gaming; // only while a game runs

        public bool Any { get { return Level != Level.Normal || Card != Card.Normal || Cpu > 0 || Ram > 0 || Net != 0; } }
        public Limit Copy() { return (Limit)MemberwiseClone(); }

        /// <summary>Never what would leave a program without air, whatever the file says.</summary>
        public Limit Sane()
        {
            Limit l = Copy();
            l.Cpu = l.Cpu <= 0 || l.Cpu >= 100 ? 0 : Math.Max(MinCpu, l.Cpu);
            l.Ram = l.Ram <= 0 ? 0 : Math.Max(MinRam, l.Ram);
            l.Net = l.Net == Paused ? Paused : l.Net <= 0 ? 0 : Math.Max(MinNet, l.Net);
            return l;
        }

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "level:{0},card:{1},cpu:{2},ram:{3},net:{4},gaming:{5}", Level, Card, Cpu, Ram, Net, Gaming ? 1 : 0);
        }

        public static Limit Parse(string s)
        {
            Limit l = new Limit();
            foreach (string part in s.Split(','))
            {
                int i = part.IndexOf(':'), n;
                if (i < 0) continue;
                string k = part.Substring(0, i).Trim(), v = part.Substring(i + 1).Trim();
                bool num = int.TryParse(v, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out n);
                Level lv; Card c;
                if (k == "level" && Enum.TryParse(v, true, out lv) && Enum.IsDefined(typeof(Level), lv)) l.Level = lv;
                if (k == "card" && Enum.TryParse(v, true, out c) && Enum.IsDefined(typeof(Card), c)) l.Card = c;
                if (k == "cpu" && num) l.Cpu = n;
                if (k == "ram" && num) l.Ram = n;
                if (k == "net" && num) l.Net = n;
                if (k == "gaming") l.Gaming = v == "1";
            }
            return l.Sane();
        }

        /// <summary>In a few words, for the list.</summary>
        public string Say()
        {
            List<string> p = new List<string>();
            if (Level == Level.High) p.Add(L.T("Priority|Προτεραιότητα"));
            if (Level == Level.Low) p.Add(L.T("Low|Χαμηλή"));
            if (Cpu > 0) p.Add("CPU " + Cpu + "%");
            if (Ram > 0) p.Add(Fmt.Size((long)Ram << 20));
            if (Net == Paused) p.Add(L.T("No internet|Χωρίς internet")); else if (Net > 0) p.Add(Fmt.Speed(Net * 1024.0));
            if (Card == Card.Last) p.Add(L.T("GPU last|GPU τελευταία"));
            if (Card == Card.Saver) p.Add(L.T("GPU saver|GPU οικονομίας"));
            return string.Join(" · ", p);
        }
    }

    public sealed class Known { public string Name = "", Path = ""; }

    public sealed class Settings
    {
        /// <summary>Raise this when terms.txt changes in substance: everyone is asked again before anything happens.</summary>
        public const int TermsNow = 4; // 2: it can delete programs, and close one that fills the memory. 3: MIT licence, free, beta. 4: a helper that stays open can read the processor through a driver
        public Dictionary<string, Limit> Limits = new Dictionary<string, Limit>();
        public Dictionary<string, Known> Names = new Dictionary<string, Known>(); // so that a limited program has a name while it is closed
        public Dictionary<string, Known> First = new Dictionary<string, Known>(); // given priority by hand once: from then on they get it by themselves
        public bool GameMode = true, Notify = true, FreeRam = true, Remember = true, Guard = true, ReadCpu; // ReadCpu: its temperature, with a helper that Windows asks you about. Guard: closes what would hang the PC. FreeRam: only while Ram-Ming does not do it. Remember: fills First
        public int GameNet = 500; // KB a second for each program in the background while a game runs. 0: no limit
        public double Price = 0.15; // for a kWh
        public string Money = "€", Lang = "auto";
        public double Rest; // watts of everything that has no meter. 0: not known yet
        public bool RestByUser;
        public int Terms;
        public string AcceptedOn = "";
        public bool Welcomed { get { return Terms >= TermsNow; } set { Terms = value ? TermsNow : 0; AcceptedOn = value ? DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : ""; } }

        public Settings Copy()
        {
            Settings s = (Settings)MemberwiseClone();
            s.Limits = Limits.ToDictionary(p => p.Key, p => p.Value.Copy());
            s.Names = new Dictionary<string, Known>(Names);
            s.First = new Dictionary<string, Known>(First);
            return s;
        }

        public void Set(string key, string name, string path, Limit l)
        {
            if (l == null || !l.Any) { Limits.Remove(key); Names.Remove(key); return; }
            Limits[key] = l.Sane();
            Names[key] = new Known { Name = name, Path = path };
        }

        static double Number(string v, double low, double high, double other)
        {
            double d;
            return double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d) && d >= low && d <= high ? d : other;
        }

        public static Settings Load(string file)
        {
            Settings s = new Settings();
            try
            {
                foreach (string line in Files.Read(file))
                {
                    int i = line.StartsWith("app:") || line.StartsWith("name:") || line.StartsWith("first:") ? line.LastIndexOf('=') : line.IndexOf('=');
                    if (i < 0) continue;
                    string k = line.Substring(0, i).Trim(), v = line.Substring(i + 1).Trim();
                    if (k.StartsWith("app:")) { Limit l = Limit.Parse(v); if (l.Any) s.Limits[k.Substring(4)] = l; }
                    else if (k.StartsWith("name:"))
                    {
                        string[] np = v.Split('|');
                        if (np.Length == 2) s.Names[k.Substring(5)] = new Known { Name = np[0], Path = np[1] };
                    }
                    else if (k.StartsWith("first:"))
                    {
                        string[] np = v.Split('|');
                        if (np.Length == 2 && k.Length > 6) s.First[k.Substring(6)] = new Known { Name = np[0], Path = np[1] };
                    }
                    else if (k == "gamemode") s.GameMode = v == "1";
                    else if (k == "gamenet") { int n; if (int.TryParse(v, out n)) s.GameNet = n <= 0 ? 0 : Math.Max(Limit.MinNet, n); }
                    else if (k == "notify") s.Notify = v == "1";
                    else if (k == "freeram") s.FreeRam = v == "1";
                    else if (k == "remember") s.Remember = v == "1";
                    else if (k == "guard") s.Guard = v == "1";
                    else if (k == "readcpu") s.ReadCpu = v == "1";
                    else if (k == "price") s.Price = Number(v, 0, 1000, s.Price);
                    else if (k == "money" && v.Length > 0 && v.Length <= 4) s.Money = v;
                    else if (k == "lang" && (v == "el" || v == "en" || v == "auto")) s.Lang = v;
                    else if (k == "rest") s.Rest = Number(v, 0, 1000, 0);
                    else if (k == "restbyuser") s.RestByUser = v == "1";
                    else if (k == "terms") int.TryParse(v, out s.Terms);
                    else if (k == "accepted") s.AcceptedOn = v;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return s;
        }

        static string Say(Known n) { return n.Name.Replace("|", " ").Replace("=", " ") + "|" + n.Path.Replace("=", ""); }

        public void Save(string file)
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            Files.Write(file, new[] { "gamemode=" + (GameMode ? 1 : 0), "gamenet=" + GameNet, "notify=" + (Notify ? 1 : 0), "freeram=" + (FreeRam ? 1 : 0), "remember=" + (Remember ? 1 : 0), "guard=" + (Guard ? 1 : 0), "readcpu=" + (ReadCpu ? 1 : 0), "price=" + Price.ToString("0.####", c), "money=" + Money, "lang=" + Lang, "rest=" + Rest.ToString("0.##", c), "restbyuser=" + (RestByUser ? 1 : 0), "terms=" + Terms, "accepted=" + AcceptedOn }
                .Concat(Limits.OrderBy(m => m.Key).Select(m => "app:" + m.Key + "=" + m.Value))
                .Concat(Names.Where(n => Limits.ContainsKey(n.Key)).OrderBy(n => n.Key).Select(n => "name:" + n.Key + "=" + Say(n.Value)))
                .Concat(First.OrderBy(n => n.Key).Select(n => "first:" + n.Key + "=" + Say(n.Value))));
        }
    }

    public static class Files
    {
        /// <summary>A backup or antivirus may hold the file for a moment. Giving up means forgetting every choice.</summary>
        public static string[] Read(string file)
        {
            for (int tries = 0; File.Exists(file); tries++)
            {
                try { return File.ReadAllLines(file); }
                catch (IOException) { if (tries == 20) throw; Thread.Sleep(100); }
            }
            return new string[0];
        }

        /// <summary>Written whole first, so that a power cut cannot leave half a file.</summary>
        public static void Write(string file, IEnumerable<string> lines)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string fresh = file + ".new";
            File.WriteAllLines(fresh, lines);
            if (File.Exists(file)) File.Replace(fresh, file, null); else File.Move(fresh, file);
        }
    }

    /// <summary>What Ram-Ming is doing, read from its own settings. Never written to.</summary>
    public sealed class RamMing
    {
        public bool Installed, Running, Auto;
        public Dictionary<string, string> Modes = new Dictionary<string, string>(); // Close, Compress, Never

        public string ModeOf(string key) { string m; return Modes.TryGetValue(key, out m) ? m : "Compress"; }
        public bool Never(string key) { return Installed && ModeOf(key) == "Never"; }
        /// <summary>Ram-Ming tells idle programs by how little they do. One that is held back here can look idle to it.</summary>
        public bool MayClose(string key) { return Running && Auto && ModeOf(key) == "Close"; }

        public static RamMing Parse(IEnumerable<string> lines)
        {
            RamMing r = new RamMing { Installed = true };
            foreach (string line in lines)
            {
                int i = line.LastIndexOf('=');
                if (i < 0) continue;
                string k = line.Substring(0, i).Trim(), v = line.Substring(i + 1).Trim();
                if (k == "auto") r.Auto = v == "1";
                if (k.StartsWith("app:")) r.Modes[k.Substring(4)] = v;
            }
            return r;
        }
    }

    /// <summary>Which program everything else makes way for.</summary>
    public sealed class Focus
    {
        public static readonly TimeSpan Stay = TimeSpan.FromMinutes(5); // so long you may look at something else in between
        public string Key, Name; // null when nothing has priority
        public bool ByHand;
        /// <summary>You chose it, so it is raised itself, and its own limits wait. Never for a game: those are not touched.</summary>
        public bool Own;
        string hand;
        bool fresh;
        DateTime handAt;
        readonly HashSet<string> let = new HashSet<string>(), plays = new HashSet<string>();
        readonly Dictionary<string, int> streak = new Dictionary<string, int>();
        readonly Dictionary<string, DateTime> born = new Dictionary<string, DateTime>();

        public bool On { get { return Key != null; } }

        /// <summary>By hand: for this program, until switched off or closed. Null ends it for whoever has it, also when it came by itself.</summary>
        public void Hold(string key)
        {
            if (key == null) { if (Key != null) let.Add(Key); hand = null; }
            else { let.Remove(key); hand = key; fresh = true; }
        }

        /// <summary>A game that nobody knows: it fills the screen and works the graphics card hard, for a while.</summary>
        public bool Plays(string key) { return plays.Contains(key); }
        bool IsGame(AppGroup g) { return g.Id.Game || plays.Contains(g.Key); }

        void Notice(IList<AppGroup> groups, Settings s, DateTime now)
        {
            HashSet<string> live = new HashSet<string>(groups.Select(g => g.Key));
            let.RemoveWhere(k => !live.Contains(k)); // closed and opened again: a new start
            plays.RemoveWhere(k => !live.Contains(k));
            foreach (string k in streak.Keys.Where(k => !live.Contains(k)).ToList()) streak.Remove(k);
            foreach (string k in born.Keys.Where(k => !live.Contains(k)).ToList()) born.Remove(k);
            foreach (AppGroup g in groups)
            {
                bool like = g.Full && g.GpuShare > .35 && g.Id.Lock == null && !g.Id.Launcher && !g.Id.Records && !s.First.ContainsKey(g.Key) && !s.Limits.ContainsKey(g.Key) && !g.Procs.Any(p => Rules.IsViewer(p.Name));
                int n;
                streak.TryGetValue(g.Key, out n);
                streak[g.Key] = n = like ? n + 1 : 0;
                if (n >= 5) plays.Add(g.Key);
                if (IsGame(g) && !born.ContainsKey(g.Key)) born[g.Key] = now;
            }
        }

        public void Look(IList<AppGroup> groups, Settings s, DateTime now)
        {
            if (fresh) { handAt = now; fresh = false; }
            Notice(groups, s, now);
            AppGroup held = hand == null ? null : groups.FirstOrDefault(x => x.Key == hand);
            if (held == null) hand = null; // it was closed
            List<AppGroup> near = groups.Where(x => !let.Contains(x.Key) && x.LastFront != default(DateTime) && now - x.LastFront <= Stay).OrderByDescending(x => x.LastFront).ToList();
            AppGroup g = s.GameMode ? near.FirstOrDefault(IsGame) : null;
            if (held != null && (g == null || born[g.Key] <= handAt)) g = held; // a game that you start later goes before what you chose earlier
            ByHand = held != null && g == held;
            if (g == null) g = near.FirstOrDefault(x => Wants(s, x));
            string key = g == null ? null : g.Key;
            if (key != Key) Ease();
            Key = key;
            Name = g == null ? null : g.Name;
            Own = g != null && g.Id.Lock == null && !IsGame(g) && (ByHand || s.First.ContainsKey(g.Key));
        }

        static bool Wants(Settings s, AppGroup g) { Limit l; return s.First.ContainsKey(g.Key) || s.Limits.TryGetValue(g.Key, out l) && l.Level == Level.High; }

        // ---- when the processor is full, going second is not enough: the busy ones in the background also get a ceiling, as low as needed
        public const int LeastCap = 5;
        public int Cap { get; private set; } // percent of the processor for each of them. 0: none
        int full, quiet;
        readonly HashSet<string> pressed = new HashSet<string>();
        public bool Pressed(string key) { return pressed.Contains(key); }

        void Ease() { Cap = full = quiet = 0; pressed.Clear(); }

        /// <param name="others">those that make way now</param>
        /// <param name="busy">of the whole processor, 0 to 1</param>
        public void Press(IList<AppGroup> others, double busy)
        {
            if (!On || others.Count == 0) { Ease(); return; }
            double top = others.Max(g => g.CpuShare);
            full = busy >= .85 ? full + 1 : 0;
            quiet = busy < .65 ? quiet + 1 : 0;
            if (full >= 3 && top > .05 && others.Sum(g => g.CpuShare) > .15) { Cap = Math.Max(LeastCap, (int)Math.Round(Cap == 0 ? top * 60 : Math.Min(Cap, top * 100) * .8)); full = 0; } // one clear step, then small ones, and no further when it is no longer they who fill it
            else if (quiet >= 5 && Cap > 0) // there is room again: give it back, a little at a time
            {
                quiet = 2;
                Cap = top * 100 < Cap * .5 ? 0 : Cap + Math.Max(1, (int)((.75 - busy) * 50));
                if (Cap >= 90) Cap = 0;
            }
            if (Cap == 0) pressed.Clear(); else foreach (AppGroup g in others) if (g.CpuShare > .03) pressed.Add(g.Key);
        }
    }
    /// <summary>What to do to one program right now.</summary>
    public sealed class Wish
    {
        public Level Level;
        public Card Card;
        public int Cpu, Ram, Net;
        public bool Calm; // held back only because a game runs
        public bool Behind; // the others get the processor first, and nothing else changes
        /// <summary>
        /// No limit yet, but there may be one soon. Windows ties a connection to its limit at the moment it opens,
        /// so a program that will be held needs its fence before that.
        /// </summary>
        public bool Ready;
        public bool Holds { get { return Behind || Level != Level.Normal || Card == Card.Last || Cpu > 0 || Ram > 0 || Net != 0; } }
        /// <summary>It gets less than it would by itself.</summary>
        public bool Less { get { return Behind || Level == Level.Low || Card == Card.Last || Cpu > 0 || Ram > 0 || Net != 0; } }
        public bool Any { get { return Holds || Ready; } }

        /// <summary>While something has priority, the rest makes way. Not what you just looked at, not what you hear or talk with, not what films the game, and not what Ram-Ming must leave alone.</summary>
        public static bool MakesWay(AppGroup g, Settings s, RamMing r, Focus f, DateTime now)
        {
            Limit l;
            return f.On && s.Welcomed && g.Key != f.Key && g.Id.Lock == null && !g.Id.Records && !f.Plays(g.Key) && !g.Front && !g.Audio && !r.Never(g.Key)
                && now - g.LastFront >= TimeSpan.FromSeconds(10) && !(s.Limits.TryGetValue(g.Key, out l) && l.Level == Level.High);
        }

        public static Wish For(AppGroup g, Settings s, RamMing r, Focus f, bool netHeld, DateTime now)
        {
            Wish w = new Wish();
            if (g.Id.Lock != null || !s.Welcomed) return w;
            Limit l;
            w.Ready = s.Limits.TryGetValue(g.Key, out l) ? l.Net != 0 : g.Id.Launcher && s.GameMode && s.GameNet > 0 && !r.Never(g.Key);
            if (f.Own && g.Key == f.Key) { w.Level = Level.High; return w; }
            if (l != null && (!l.Gaming || f.On)) { w.Level = l.Level; w.Card = l.Card; w.Cpu = l.Cpu; w.Ram = l.Ram; w.Net = l.Net; }
            if (!MakesWay(g, s, r, f, now)) return w;
            if (w.Level == Level.Normal) { w.Level = Level.Low; w.Calm = true; }
            if (s.GameNet > 0 && w.Net == 0 && (netHeld || g.NetPerSec > s.GameNet * 1024)) { w.Net = s.GameNet; w.Calm = true; }
            if (f.Pressed(g.Key) && (w.Cpu == 0 || w.Cpu > f.Cap)) { w.Cpu = f.Cap; w.Calm = true; }
            return w;
        }
    }
    /// <summary>
    /// A program that keeps taking memory until the PC hangs. First it is braked. If that is not enough it is closed, because everything else would go down with it.
    /// Full memory alone is never a reason, only a program that goes on taking more. Windows, security and hardware programs are only reported. For the processor the brake is always enough: nothing is closed for that.
    /// </summary>
    public sealed class Rescue
    {
        public const int BrakeCpu = 20;
        public sealed class Order { public AppGroup Close, Warn, Brake; public Proc Piece; public long Held, Left; } // Piece: one part of it holds nearly everything, so only that has to go

        public string Key { get; private set; } // braked now
        public bool ForRam { get; private set; }
        readonly Dictionary<string, List<KeyValuePair<DateTime, long>>> past = new Dictionary<string, List<KeyValuePair<DateTime, long>>>();
        DateTime start, tight, flood, empty, hot, easy, braked, closed, warned;
        int held; // MB it had when it was braked: from then on it has to make do with that, and not take from the others

        static bool Tight(RamState r) { return r.Available < r.Total * .05 || r.CommitFree < r.CommitTotal * .10; }
        static bool Flood(RamState r) { return r.Available < Math.Max(r.Total * .02, 130L << 20); }
        static bool Empty(RamState r) { return r.CommitFree < Math.Max(r.CommitTotal * .035, 300L << 20); }
        /// <summary>Memory is going fast: do not wait for the next look.</summary>
        public static bool Hurry(RamState now, RamState before) { return now.CommitTotal > 0 && (now.Available < now.Total * .10 && before.Available - now.Available > now.Total * .004 || now.CommitFree < now.CommitTotal * .15 && before.CommitFree - now.CommitFree > now.CommitTotal * .004); }

        static double Since(ref DateTime at, bool yes, DateTime now) { if (!yes) { at = default(DateTime); return -1; } if (at == default(DateTime)) at = now; return (now - at).TotalSeconds; }

        /// <summary>How much more it asked for than at its lowest in the last seconds.</summary>
        long Grew(string key, double seconds, DateTime now)
        {
            List<KeyValuePair<DateTime, long>> p = past[key];
            return p[p.Count - 1].Value - p.Where(x => (now - x.Key).TotalSeconds <= seconds).Min(x => x.Value);
        }

        void Note(IList<AppGroup> groups, DateTime now)
        {
            HashSet<string> live = new HashSet<string>(groups.Select(g => g.Key));
            foreach (string k in past.Keys.Where(k => !live.Contains(k)).ToList()) past.Remove(k);
            foreach (AppGroup g in groups)
            {
                List<KeyValuePair<DateTime, long>> p;
                if (!past.TryGetValue(g.Key, out p)) { past[g.Key] = p = new List<KeyValuePair<DateTime, long>>(); if (start != default(DateTime)) p.Add(new KeyValuePair<DateTime, long>(now, 0)); } // opened just now: all of it is new
                p.Add(new KeyValuePair<DateTime, long>(now, g.Procs.Sum(x => x.Want)));
                p.RemoveAll(x => (now - x.Key).TotalSeconds > 45);
            }
            if (start == default(DateTime)) start = now;
        }

        public void Off() { Key = null; past.Clear(); start = tight = flood = empty = hot = easy = braked = default(DateTime); }

        /// <param name="first">who has priority: never put behind the others for the processor</param>
        public Order Step(IList<AppGroup> groups, RamState ram, double busy, string first, DateTime now)
        {
            Order o = new Order { Left = Math.Min(ram.Available, ram.CommitFree) };
            Note(groups, now);
            if (ram.Total <= 0 || ram.CommitTotal <= 0) return o;
            double t = Since(ref tight, Tight(ram), now), f = Since(ref flood, Flood(ram), now), e = Since(ref empty, Empty(ram), now);
            List<AppGroup> all = groups.Where(g => g.Key != "windows" && g.Key != "self").ToList();
            AppGroup top = all.OrderByDescending(g => Grew(g.Key, 45, now)).FirstOrDefault();
            long grew = top == null ? 0 : Grew(top.Key, 45, now), still = top == null ? 0 : Grew(top.Key, 6, now);
            bool mine = top != null && top.Id.Lock == null;

            if (t >= 1 && mine && grew > ram.Total * .04 && still > ram.Total * .005 && !(Key == top.Key && ForRam)) { Key = top.Key; ForRam = true; braked = now; easy = default(DateTime); held = Math.Max(Limit.MinRam, (int)(top.Ram >> 20)); o.Brake = top; }
            double pace = top == null ? 0 : Grew(top.Key, 3, now) / 3.0;
            if (e >= 0 && e < 1 || ram.CommitFree < ram.CommitTotal * .08) if (ram.CommitFree < pace * 1.2) e = Math.Max(1, e); // about a second left at this pace: no time to look twice
            bool danger = e >= 1 && grew > ram.Total * .04 || f >= 4 && grew > ram.Total * .08 && still > ram.Total * .005;
            if (danger && (now - closed).TotalSeconds >= 5)
            {
                bool last = !mine && top.Id.Game && Rules.Only == null && e >= 2; // a game is never braked, but now it would go down with the PC
                if (!mine && !last) { if ((now - warned).TotalMinutes >= 5) { warned = now; o.Warn = top; o.Held = top.Procs.Sum(p => p.Want); } }
                else if (e >= 1 || (now - braked).TotalSeconds >= 3)
                {
                    HashSet<int> pids = new HashSet<int>(top.Procs.Select(p => p.Pid));
                    long whole = top.Procs.Sum(p => p.Want);
                    o.Close = top; o.Held = whole; closed = now;
                    o.Piece = last ? null : top.Procs.FirstOrDefault(p => top.Procs.Count > 1 && p.Want > whole * .6 && pids.Contains(p.Parent));
                }
            }
            if (Key != null && ForRam && past.ContainsKey(Key) && Since(ref easy, ram.Available > ram.Total * .10 && ram.CommitFree > ram.CommitTotal * .15 || Grew(Key, 10, now) < ram.Total * .005, now) >= 10) Key = null; // there is room again, or it takes no more

            // ---- the processor: one program in the background takes nearly all of it
            AppGroup hog = all.OrderByDescending(g => g.CpuShare).FirstOrDefault();
            bool heavy = hog != null && busy >= .97 && hog.CpuShare > .6 && hog.Id.Lock == null && !hog.Id.Records && !hog.Front && hog.Key != first;
            if (Key == null) { if (Since(ref hot, heavy, now) >= 8) { Key = hog.Key; ForRam = false; hot = easy = default(DateTime); } }
            else if (!ForRam) { AppGroup g = all.FirstOrDefault(x => x.Key == Key); if (Since(ref easy, g == null || g.Front || g.Key == first || g.CpuShare < .4, now) >= (g != null && (g.Front || g.Key == first) ? 0 : 10)) { Key = null; easy = default(DateTime); } }
            if (Key != null && !groups.Any(g => g.Key == Key)) Key = null;
            return o;
        }

        /// <summary>Adds the brake to what is wanted for this program anyway.</summary>
        public Wish Ease(AppGroup g, Wish w)
        {
            if (g.Key != Key || g.Id.Lock != null) return w;
            w.Behind = true;
            if (ForRam) { w.Cpu = w.Cpu == 0 ? BrakeCpu : Math.Min(w.Cpu, BrakeCpu); w.Ram = w.Ram == 0 ? held : Math.Min(w.Ram, held); if (w.Level == Level.High) w.Level = Level.Normal; }
            return w;
        }
    }

    /// <summary>
    /// Makes room in RAM when Ram-Ming is not there to do it: which programs are idle, and is it worth it now?
    /// Windows packs what an idle program is not using. Nothing is lost, and nothing is ever closed.
    /// </summary>
    public sealed class Room
    {
        sealed class Seen { public DateTime Busy, Done; public long Before, After; public bool Waiting; }
        readonly Dictionary<string, Seen> seen = new Dictionary<string, Seen>();
        readonly List<string> names = new List<string>();
        long batch;
        const long Worth = 60L << 20;

        /// <summary>How long a program must have done nothing. Null: there is room enough, leave everything alone.</summary>
        public static TimeSpan? Patience(double used, bool focus)
        {
            if (used >= .85) return TimeSpan.FromMinutes(1);
            if (used >= .65) return TimeSpan.FromMinutes(focus ? 1 : 5);
            return null;
        }

        static bool Works(AppGroup g) { return g.Front || g.Audio || g.CpuShare > (g.Id.Launcher ? .04 : .015) || g.NetPerSec > 100 * 1024 || g.GpuShare > .02; }

        /// <summary>The programs to pack now. By itself one at a time, so that a game does not feel it; by hand all that do nothing.</summary>
        public List<AppGroup> Pick(IList<AppGroup> groups, Func<AppGroup, bool> may, double used, bool focus, bool byHand, DateTime now)
        {
            TimeSpan? wait = Patience(used, focus);
            List<AppGroup> r = new List<AppGroup>();
            foreach (string k in seen.Keys.Where(k => !groups.Any(g => g.Key == k)).ToList()) seen.Remove(k);
            foreach (AppGroup g in groups)
            {
                Seen x;
                if (!seen.TryGetValue(g.Key, out x)) seen[g.Key] = x = new Seen { Busy = now };
                if (Works(g)) x.Busy = now;
                if (g.Id.Lock != null || !may(g) || g.Ram < Worth || x.Waiting || x.Busy == now && Works(g)) continue;
                if (byHand) { r.Add(g); continue; }
                if (wait == null || now - x.Busy < wait || now - g.LastFront < wait) continue;
                if (x.Done != default(DateTime) && (now - x.Done < TimeSpan.FromMinutes(10) || g.Ram < x.After * 1.3 + (30 << 20))) continue; // it would only take the same back again
                r.Add(g);
            }
            r = r.OrderByDescending(g => g.Ram).ToList();
            return byHand ? r : r.Take(1).ToList();
        }

        /// <summary>This one was packed just now.</summary>
        public void Packed(AppGroup g, DateTime now) { Seen x = seen[g.Key]; x.Done = now; x.Before = g.Ram; x.Waiting = true; }

        /// <summary>A look later: how much came free? Counted after the program took back what it really needs.</summary>
        public void Count(IList<AppGroup> groups, DateTime now)
        {
            foreach (AppGroup g in groups)
            {
                Seen x;
                if (!seen.TryGetValue(g.Key, out x) || !x.Waiting || x.Done == now) continue;
                x.Waiting = false; x.After = g.Ram;
                if (x.Before - x.After < 5 << 20) continue;
                batch += x.Before - x.After; names.Add(g.Name);
            }
        }

        /// <summary>Everything that belongs together, once: bytes and names. False while there is nothing to tell.</summary>
        public bool Result(out long bytes, out string who)
        {
            bytes = batch; who = string.Join(", ", names.Distinct());
            if (seen.Values.Any(x => x.Waiting) || batch == 0) return false;
            batch = 0; names.Clear();
            return true;
        }
    }

    public static class Share
    {
        /// <summary>
        /// One limit for a program of many pieces. Everyone gets a little, the rest goes to those that do the work.
        /// What is given out is never more than the whole.
        /// </summary>
        public static double[] Split(double total, IList<double> use, double least)
        {
            int n = use.Count;
            if (n == 0) return new double[0];
            double floor = Math.Min(least, total / (5 * n)), spare = total - floor * n, shy = total / 50, sum = use.Sum(u => Math.Max(0, u)) + shy * n;
            return use.Select(u => floor + spare * (Math.Max(0, u) + shy) / sum).ToArray();
        }
    }

    /// <summary>
    /// Holds a program to a speed. Windows can only slow down what a program sends; what it receives follows,
    /// because the other side waits for its answers. How closely differs from line to line, so this watches and corrects.
    /// </summary>
    public sealed class Throttle
    {
        const double Least = 1500; // bytes a second: enough to open a connection
        public double Up { get; private set; } // what it may send, in bytes a second
        public bool Failing { get { return bad >= 12; } } // it does not work here, e.g. through some VPNs
        int bad;
        double target;

        /// <summary>There is no limit now. The next one starts afresh.</summary>
        public void Rest() { target = 0; bad = 0; }

        /// <summary>The internet is cut off. What still moves after a while is not in our hands.</summary>
        public void Shut(double rate) { target = 0; bad = rate > 65536 ? bad + 1 : 0; }

        /// <summary>A limit holds only the connections that were opened under it.</summary>
        /// <param name="turns">when a program came under our hand, when it was let go, and so on by turns</param>
        public static bool Ours(IEnumerable<long> turns, long opened) { return turns.Count(t => t <= opened) % 2 == 1; }

        static double Base(double t) { return Math.Max(Least, t / 40); }

        /// <param name="rate">what it moved in the last look, bytes a second</param>
        public double Step(double rate, double limit)
        {
            if (limit != target) { target = limit; Up = Base(limit); bad = 0; return Up; }
            if (rate > limit * 1.08) Up = Math.Max(Least, Up * Math.Max(.35, Math.Pow(limit / rate, .8)));
            else if (rate < limit * .92)
            {
                bool sending = rate > Up * .6 && rate < Up * 1.6; // it sends, and we are what holds it
                bool receiving = rate > Up * 8;
                if (sending) Up = Math.Min(limit, Up * 1.6);
                else if (receiving) Up = Math.Min(limit, Up * Math.Min(1.35, Math.Pow(limit / rate, .8)));
                else Up += (Base(limit) - Up) * .3; // it does little: be ready for the next download
            }
            bad = rate > limit * 1.6 && Up <= Math.Max(Least, limit / 300) ? bad + 1 : 0;
            return Up;
        }
    }

    public static class Fmt
    {
        public static string Size(long bytes)
        {
            double mb = bytes / 1048576.0;
            return mb >= 1000 ? (mb / 1024).ToString("0.0", L.Culture) + " GB" : Math.Round(mb).ToString("0", L.Culture) + " MB";
        }
        public static string Speed(double b) { return b >= 1000 * 1024 ? (b / 1048576).ToString("0.0", L.Culture) + " MB/s" : b < 512 ? "0 KB/s" : (b / 1024).ToString("0", L.Culture) + " KB/s"; }
        public static string Watts(double w) { return (w < 10 ? w.ToString("0.0", L.Culture) : w.ToString("0", L.Culture)) + " W"; }
        public static string Kwh(double wh) { double k = wh / 1000; return k.ToString(k < 10 ? "0.00" : k < 100 ? "0.0" : "0", L.Culture) + " kWh"; }
        public static string Percent(double share) { double p = share * 100; return (p < 9.95 ? p.ToString("0.0", L.Culture) : p.ToString("0", L.Culture)) + "%"; }
        public static string Time(TimeSpan t) { int m = Math.Max(1, (int)Math.Round(t.TotalMinutes)), h = m / 60; m %= 60; return h == 0 ? L.F(m == 1 ? "1 minute|1 λεπτό" : "{0} minutes|{0} λεπτά", m) : m == 0 ? L.F(h == 1 ? "1 hour|1 ώρα" : "{0} hours|{0} ώρες", h) : L.F("{0} h {1} min|{0} ώ. {1} λ.", h, m); }
        public static string Degrees(double c) { return Math.Round(c).ToString("0", L.Culture) + " °C"; }
        public static string Degrees(double from, double to) { return Math.Round(from) == Math.Round(to) ? Degrees(from) : L.F("{0} to {1}|{0} έως {1}", Math.Round(from).ToString("0", L.Culture), Degrees(to)); }
        public static string Cost(double wh, Settings s) { return (wh / 1000 * s.Price).ToString("0.00", L.Culture) + " " + s.Money; }
    }

    /// <summary>What may be asked of the program when it starts.</summary>
    public static class Launch
    {
        /// <summary>Started with "Run as administrator" (2 in Windows' own list). It could then hold back programs of others, and it never needs to.</summary>
        public static bool TooPowerful(int elevationType) { return elevationType == 2; }
    }
}
