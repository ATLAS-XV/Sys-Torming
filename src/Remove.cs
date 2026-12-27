// Takes a program away together with everything it leaves behind: files, registry, services, tasks, shortcuts.
// Installs and Traces only look. Eraser only does what is on the list that the user saw and said yes to.
// Whatever is on that list passes the Guard twice: when the list is made, and again right before it goes.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml;
using Microsoft.Win32;

namespace SysTorming
{
    /// <summary>Where things are. Tests have places of their own, and then nothing outside them can be touched.</summary>
    public sealed class Places
    {
        public string Base; // of a trial, or null
        public string Windows, User, Common, Local, LocalLow, Roaming, Temp;
        public string[] Programs, Menus, Desks, Mine = new string[0]; // Mine: documents, pictures and so on
        public string UserSoft, Services, UserEnv, MachineEnv;
        public string[] MachineSoft;
        public bool Trial { get { return Base != null; } }
        public IEnumerable<string> Softs { get { return new[] { UserSoft }.Concat(MachineSoft); } }

        static string F(Environment.SpecialFolder f) { return Environment.GetFolderPath(f); }

        public static Places Real()
        {
            string user = F(Environment.SpecialFolder.UserProfile), roaming = F(Environment.SpecialFolder.ApplicationData);
            return new Places
            {
                Windows = F(Environment.SpecialFolder.Windows), User = user, Common = F(Environment.SpecialFolder.CommonApplicationData), Local = F(Environment.SpecialFolder.LocalApplicationData), LocalLow = Path.Combine(user, "AppData", "LocalLow"), Roaming = roaming, Temp = Path.GetTempPath().TrimEnd('\\'),
                Programs = new[] { F(Environment.SpecialFolder.ProgramFiles), F(Environment.SpecialFolder.ProgramFilesX86) },
                Menus = new[] { F(Environment.SpecialFolder.StartMenu), F(Environment.SpecialFolder.CommonStartMenu), Path.Combine(roaming, @"Microsoft\Internet Explorer\Quick Launch") },
                Desks = new[] { F(Environment.SpecialFolder.DesktopDirectory), F(Environment.SpecialFolder.CommonDesktopDirectory) },
                Mine = new[] { F(Environment.SpecialFolder.MyDocuments), F(Environment.SpecialFolder.MyPictures), F(Environment.SpecialFolder.MyMusic), F(Environment.SpecialFolder.MyVideos), F(Environment.SpecialFolder.DesktopDirectory), F(Environment.SpecialFolder.CommonDocuments), Path.Combine(user, "Downloads"), Path.Combine(user, "Saved Games"), Path.Combine(user, "Documents"), Path.Combine(user, "Desktop"), Path.Combine(user, "Pictures"), Environment.GetEnvironmentVariable("OneDrive") ?? "" }.Where(x => x != "").ToArray(),
                UserSoft = @"HKCU\Software", MachineSoft = new[] { @"HKLM64\Software", @"HKLM32\Software" }, Services = @"HKLM64\System\CurrentControlSet\Services", UserEnv = @"HKCU\Environment", MachineEnv = @"HKLM64\System\CurrentControlSet\Control\Session Manager\Environment"
            };
        }

        public const string TrialKeys = @"HKCU\Software\Sys-Torming-test\wipe";
        public static Places Trialing(string folder)
        {
            string f = Path.GetFullPath(folder).TrimEnd('\\'), user = Path.Combine(f, "User");
            return new Places
            {
                Base = f, Windows = Path.Combine(f, "Windows"), User = user, Common = Path.Combine(f, "ProgramData"), Local = Path.Combine(user, @"AppData\Local"), LocalLow = Path.Combine(user, @"AppData\LocalLow"), Roaming = Path.Combine(user, @"AppData\Roaming"), Temp = Path.Combine(user, @"AppData\Local\Temp"),
                Programs = new[] { Path.Combine(f, "Program Files") }, Menus = new[] { Path.Combine(f, "Menu") }, Desks = new[] { Path.Combine(user, "Desktop") }, Mine = new[] { Path.Combine(user, "Documents"), Path.Combine(user, "Desktop") },
                UserSoft = TrialKeys + @"\User", MachineSoft = new[] { TrialKeys + @"\Machine" }, Services = TrialKeys + @"\Services", UserEnv = TrialKeys + @"\Env", MachineEnv = TrialKeys + @"\EnvAll"
            };
        }
    }

    /// <summary>The registry by path: HKCU\..., HKLM64\..., HKLM32\... (the two halves of a 64-bit Windows).</summary>
    public static class Reg
    {
        public static RegistryKey Open(string path, bool write = false)
        {
            int i = path.IndexOf('\\');
            string hive = path.Substring(0, i);
            try { using (RegistryKey k = RegistryKey.OpenBaseKey(hive == "HKCU" ? RegistryHive.CurrentUser : RegistryHive.LocalMachine, hive == "HKLM32" ? RegistryView.Registry32 : RegistryView.Registry64)) return k.OpenSubKey(path.Substring(i + 1), write); }
            catch (Exception ex) { if (Refused(ex)) return null; throw; }
        }
        public static bool Refused(Exception ex) { return ex is System.Security.SecurityException || ex is UnauthorizedAccessException || ex is IOException; }
        public static bool Has(string path) { using (RegistryKey k = Open(path)) return k != null; }
        public static string[] Keys(string path) { using (RegistryKey k = Open(path)) return k == null ? new string[0] : k.GetSubKeyNames(); }
        public static string[] Values(string path) { using (RegistryKey k = Open(path)) return k == null ? new string[0] : k.GetValueNames(); }
        public static string Text(string path, string name) { using (RegistryKey k = Open(path)) return k == null ? "" : Convert.ToString(k.GetValue(name), CultureInfo.InvariantCulture) ?? ""; }

        public static void Delete(string path)
        {
            int i = path.LastIndexOf('\\');
            using (RegistryKey k = Open(path.Substring(0, i), true)) if (k != null) k.DeleteSubKeyTree(path.Substring(i + 1), false);
        }
    }

    /// <summary>One thing that a program left somewhere.</summary>
    public enum Sort { Folder, File, Key, Value, Service, Task, Rule, Path, Package }
    public sealed class Trace
    {
        public Sort Sort;
        public string Where, Name = ""; // Name: of a value in Where, or the piece of a search path
        public long Size;
        public bool Admin, Data; // Data: what it saved, as against the program itself
        public string Say()
        {
            string w = Regex.Replace(Where, @"^HKLM(64|32)\\", @"HKLM\");
            switch (Sort)
            {
                case Sort.Service: return L.F("Service: {0}|Υπηρεσία: {0}", Name);
                case Sort.Task: return L.F("Scheduled task: {0}|Προγραμματισμένη εργασία: {0}", Where);
                case Sort.Rule: return L.F("Firewall rules for {0}|Κανόνες τείχους προστασίας για {0}", Where);
                case Sort.Path: return L.F("Search path: {0}|Διαδρομή αναζήτησης: {0}", Name);
                case Sort.Package: return L.F("Store app: {0}|Εφαρμογή Store: {0}", Where);
                case Sort.Value: return w + "  >  " + Name;
                default: return w;
            }
        }
    }

    /// <summary>What may never be deleted, whatever a list says. Everything here answers null for "fine", or else the reason.</summary>
    public static class Guard
    {
        const string No = "protected";
        public static string Full(string path)
        {
            try { return string.IsNullOrWhiteSpace(path) || path.IndexOfAny(new[] { '*', '?', '<', '>', '|', '"' }) >= 0 ? null : Path.GetFullPath(path.Trim()).TrimEnd('\\'); }
            catch (Exception ex) { if (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException) return null; throw; }
        }
        public static bool Same(string a, string b) { return string.Equals((a ?? "").TrimEnd('\\'), (b ?? "").TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }
        /// <summary>path lies inside folder, and is not the folder itself.</summary>
        public static bool Under(string path, string folder) { return !string.IsNullOrEmpty(path) && !string.IsNullOrEmpty(folder) && path.StartsWith(folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase); }

        public static string Folder(string path, Places at)
        {
            string f = Full(path);
            if (f == null || f.Length < 4 || f[1] != ':' || f[2] != '\\' || !Same(f, path)) return No;
            if (at.Trial && !Under(f, at.Base)) return No;
            if (Same(f, at.Windows) || Under(f, at.Windows)) return No;
            string users = Path.GetDirectoryName(at.User);
            // these, and every folder above them, stay
            List<string> keep = new List<string> { at.User, users, Path.Combine(users, "Public"), Path.GetDirectoryName(at.Local), at.Local, at.LocalLow, at.Roaming, at.Common, at.Temp, Path.Combine(at.Local, "Programs"), Path.Combine(at.Local, "Packages"), Path.Combine(at.Local, "Microsoft") };
            keep.AddRange(at.Programs); keep.AddRange(at.Programs.Select(p => Path.Combine(p, "Common Files"))); keep.AddRange(at.Menus); keep.AddRange(at.Desks); keep.AddRange(at.Mine);
            if (keep.Any(k => Same(f, k) || Under(k, f))) return No;
            // and inside these nothing goes either
            List<string> closed = new List<string> { Path.Combine(at.Local, "Microsoft"), Path.Combine(at.Local, "Packages"), Path.Combine(at.Roaming, "Microsoft"), Path.Combine(at.LocalLow, "Microsoft"), Path.Combine(at.Common, "Microsoft"), Path.Combine(at.Common, "Package Cache"), Path.Combine(at.Common, "Packages"), Path.Combine(at.Local, "Sys-Torming"), Path.Combine(at.Local, @"Programs\Sys-Torming") };
            closed.AddRange(at.Mine); closed.AddRange(at.Menus); closed.AddRange(at.Desks);
            foreach (string p in at.Programs) closed.AddRange(new[] { "WindowsApps", "ModifiableWindowsApps", "Windows Defender", "Windows NT", @"Common Files\Microsoft Shared", @"Common Files\System", @"Common Files\Services", "dotnet", @"Microsoft\EdgeWebView", @"Microsoft\Edge", @"Microsoft\EdgeUpdate" }.Select(x => Path.Combine(p, x)));
            if (Rules.Own != "") closed.Add(Rules.Own);
            if (closed.Any(c => Same(f, c) || Under(f, c) || Under(c, f))) return No;
            string leaf = f.Substring(f.LastIndexOf('\\') + 1).ToLowerInvariant();
            return new[] { "$recycle.bin", "system volume information", "recovery", "boot", "efi", "perflogs", "windows.old", "steamapps", "common", "games", "epic games", "xboxgames", "gog games", "ea games", "electronic arts", "origin games", "riot games", "amazon games", "ubisoft", "rockstar games" }.Contains(leaf) ? No : null;
        }

        static readonly HashSet<string> Shared = new HashSet<string> { "microsoft", "classes", "policies", "clients", "registeredapplications", "wow6432node", "odbc", "windows", "openssh", "khronos", "google", "intel", "nvidia corporation", "amd", "ati technologies", "realtek", "asus", "mozilla", "python", "javasoft", "software", "sys-torming", "sys-torming-test", "ram-ming" };
        static readonly HashSet<string> Kinds = new HashSet<string> { "*", "clsid", "interface", "typelib", "appid", "applications", "directory", "drive", "folder", "file", "local settings", "wow6432node", "mime", "protocols", "exefile", "lnkfile", "batfile", "cmdfile", "comfile", "txtfile", "http", "https", "ftp", "mailto", "unknown", "allfilesystemobjects", "activatableclasses", "installer", "packagedcom", "extensions", "record", "component categories", "network", "desktopbackground", "systemfileassociations" };
        static readonly Regex Menu = new Regex(@"^(\*|directory|directory\\background|drive|folder|allfilesystemobjects)\\(shell|shellex\\contextmenuhandlers)\\[^\\]+$");

        public static string Key(string path, Places at)
        {
            foreach (string soft in at.Softs)
            {
                if (!Under(path, soft)) continue;
                string rest = path.Substring(soft.Length + 1).ToLowerInvariant();
                string[] s = rest.Split('\\');
                if (s.Any(x => x.Trim() == "")) return No;
                if (s[0] == "microsoft") return s.Length == 5 && (rest.StartsWith(@"microsoft\windows\currentversion\uninstall\") || rest.StartsWith(@"microsoft\windows\currentversion\app paths\")) ? null : No;
                if (s[0] != "classes") return Shared.Contains(s[0]) ? (s.Length > 1 && s[0] == "google" ? null : No) : null;
                if (s.Length == 1) return No;
                if (s.Length == 2) return Kinds.Contains(s[1]) || s[1].StartsWith(".") ? No : null;
                if (s.Length == 3 && (s[1] == "clsid" || s[1] == "applications")) return null;
                return Menu.IsMatch(rest.Substring(8)) ? null : No;
            }
            return No;
        }

        // lists in the registry where a program may have a line of its own
        public static readonly string[] Lists =
        {
            @"Microsoft\Windows\CurrentVersion\Run", @"Microsoft\Windows\CurrentVersion\RunOnce", @"Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", @"Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32",
            @"Classes\Local Settings\Software\Microsoft\Windows\Shell\MuiCache", @"Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Compatibility Assistant\Store", @"Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers", @"Microsoft\DirectX\UserGpuPreferences"
        };

        public static string Why(Trace t, Places at)
        {
            if ((t.Where + t.Name).Any(char.IsControl)) return No;
            switch (t.Sort)
            {
                case Sort.Folder: return Folder(t.Where, at);
                case Sort.File: // only shortcuts, and only where Windows keeps them
                    string f = Full(t.Where);
                    return f != null && Same(f, t.Where) && f.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && at.Menus.Concat(at.Desks).Any(m => Under(f, m)) ? null : No;
                case Sort.Key: return Key(t.Where, at);
                case Sort.Value: return at.Softs.Any(s => Lists.Any(l => Same(t.Where, s + "\\" + l))) && t.Name != "" ? null : No;
                case Sort.Path: return (Same(t.Where, at.UserEnv) || Same(t.Where, at.MachineEnv)) && t.Name != "" && !Under(Environment.ExpandEnvironmentVariables(t.Name), at.Windows) ? null : No;
                case Sort.Service: return t.Name != "" && t.Name.IndexOf('\\') < 0 && Same(t.Where, at.Services + "\\" + t.Name) ? null : No;
                case Sort.Task: return t.Where.StartsWith("\\") && !t.Where.StartsWith("\\Microsoft\\", StringComparison.OrdinalIgnoreCase) ? null : No;
                case Sort.Rule: return Full(t.Where) != null && !Under(t.Where, at.Windows) && t.Where.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? null : No;
                default: return Regex.IsMatch(t.Where, @"^[A-Za-z0-9.\-]+_[0-9.]+_[A-Za-z0-9]+__[a-z0-9]+$") ? null : No;
            }
        }
    }

    /// <summary>Names of programs, and what in them says something.</summary>
    public static class Words
    {
        static readonly Regex Extra = new Regex(@"\(.*?\)|\[.*?\]|\bversion\b.*$|\bv?\d+(\.\d+)+.*$|\b(x64|x86|amd64|win64|win32|64-?bit|32-?bit)\b|\s-\s[a-z]{2}-[a-z]{2}$", RegexOptions.IgnoreCase);
        static readonly Regex Legal = new Regex(@",|\b(inc|llc|ltd|limited|gmbh|corp|corporation|company|co|ag|kg|sa|s\.a|srl|bv|b\.v|pte|pty|plc|oy|ab|as|foundation|technologies|software foundation)\b\.?", RegexOptions.IgnoreCase);
        // too common to belong to one program
        static readonly HashSet<string> Common = new HashSet<string>("microsoft windows google intel amd nvidia asus adobe apple mozilla oracle common commonfiles programs packages temp cache data update updater game games launcher setup install installer uninstall app apps application applications bin client server service services tools support user users default public system system32 software classes policies driver drivers python java code node npm desktop documents downloads music pictures videos config settings local roaming program files runtime network security media player editor browser studio library libraries shared assembly fonts connecteddevicesplatform crashdumps comms publishers virtualstore elevateddiagnostics onedrive diagnostics help manager helper plugins addons resources test demo print scanner mail video photo photos audio email chat backup sync cloud drive store backgroundtaskhost history squirreltemp".Split(' '));
        static readonly HashSet<string> Inner = new HashSet<string>("application app apps bin current x64 x86 win64 win32 uninstall uninst uninstaller installer program setup".Split(' '));

        public static string Norm(string s) { return new string((s ?? "").ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray()); }
        public static string Clean(string s) { return Regex.Replace(Extra.Replace(s ?? "", " "), @"\s+", " ").Trim(' ', '-', ',', '.'); }
        public static string Maker(string s) { return Norm(Legal.Replace(s ?? "", " ")); }
        public static bool Tells(string norm) { return norm.Length >= 3 && !Common.Contains(norm) && !norm.All(char.IsDigit); }
        /// <summary>A folder that is only a part of a program, such as "bin" or "1.0.23".</summary>
        public static bool Part(string leaf) { return Inner.Contains(leaf.Trim('_').ToLowerInvariant()) || Regex.IsMatch(leaf, @"^(app-|v)?\d+(\.\d+)+$"); }

        /// <summary>The program in a command line, and the rest. Many are written without quotes.</summary>
        public static bool Split(string line, out string exe, out string args)
        {
            line = Environment.ExpandEnvironmentVariables((line ?? "").Trim()); exe = args = "";
            if (line == "") return false;
            if (line[0] == '"')
            {
                int e = line.IndexOf('"', 1);
                if (e < 0) return false;
                exe = line.Substring(1, e - 1); args = line.Substring(e + 1).Trim();
                return exe != "";
            }
            for (int i = line.IndexOf(".exe", StringComparison.OrdinalIgnoreCase); i >= 0; i = line.IndexOf(".exe", i + 4, StringComparison.OrdinalIgnoreCase))
            {
                if (i + 4 < line.Length && line[i + 4] != ' ') continue;
                exe = line.Substring(0, i + 4); args = line.Substring(i + 4).Trim();
                if (File.Exists(exe) || line.IndexOf(".exe", i + 4, StringComparison.OrdinalIgnoreCase) < 0) return true;
            }
            int s = line.IndexOf(' ');
            exe = s < 0 ? line : line.Substring(0, s); args = s < 0 ? "" : line.Substring(s + 1).Trim();
            return true;
        }
    }

    /// <summary>Full: gone with everything. Own: only its own uninstaller, because force would break something. Never: others need it.</summary>
    public enum Way { Full, Own, Never }

    public sealed class Installed
    {
        public string Id, Name, Publisher = "", Version = "", Location = "", Icon = "", Uninstall = "", Quiet = "", Entry, Package, Why = "";
        public bool Msi, Machine, Guest; // Guest: a web page that a browser shows as an app
        public Way Way;
        public long Size;
        public List<string> Roots = new List<string>(); // its own folders, for certain
        public HashSet<string> Names = new HashSet<string>();
        public string Maker = "";
    }

    /// <summary>What is installed, and what may be done with it. Reading only.</summary>
    public static class Installs
    {
        const string List = @"\Microsoft\Windows\CurrentVersion\Uninstall";
        static readonly Regex Needed = new Regex(@"redistributable|\bruntime\b|webview2?|\.net\b.*(runtime|framework|host|sdk)|update health|^microsoft edge\b|gameinput|compatibility fix|windows (sdk|driver|software development)|directx", RegexOptions.IgnoreCase);

        static string Value(RegistryKey k, string name) { return (Convert.ToString(k.GetValue(name), CultureInfo.InvariantCulture) ?? "").Trim(); }
        static string Unquote(string s) { return Environment.ExpandEnvironmentVariables((s ?? "").Trim().Trim('"').Trim()); }

        public static List<Installed> All(Places at)
        {
            List<Installed> all = new List<Installed>();
            HashSet<string> had = new HashSet<string>();
            foreach (string soft in at.Softs)
                foreach (string name in Reg.Keys(soft + List))
                    using (RegistryKey k = Reg.Open(soft + List + "\\" + name))
                    {
                        if (k == null || Value(k, "DisplayName") == "" || Value(k, "SystemComponent") == "1" || Value(k, "ParentKeyName") != "" || Value(k, "ReleaseType").IndexOf("update", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                        Installed p = new Installed
                        {
                            Id = soft + "\\" + name, Entry = soft + List + "\\" + name, Name = Value(k, "DisplayName"), Publisher = Value(k, "Publisher"), Version = Value(k, "DisplayVersion"), Location = Unquote(Value(k, "InstallLocation")), Uninstall = Value(k, "UninstallString"), Quiet = Value(k, "QuietUninstallString"),
                            Icon = Unquote(Regex.Replace(Value(k, "DisplayIcon"), @",\s*-?\d+$", "")), Machine = soft != at.UserSoft, Msi = Value(k, "WindowsInstaller") == "1" && Regex.IsMatch(name, @"^\{[0-9A-Fa-f\-]{36}\}$")
                        };
                        long kb;
                        if (long.TryParse(Value(k, "EstimatedSize"), out kb)) p.Size = kb << 10;
                        p.Guest = p.Uninstall.Contains("--uninstall-app-id");
                        if (!had.Add(p.Name + "|" + p.Version + "|" + p.Uninstall)) continue; // the same one in both halves of the registry
                        all.Add(p);
                        Know(p, name, at);
                    }
            AskInstaller(all.Where(p => p.Msi && p.Roots.Count == 0).ToList(), at);
            List<Trace> drivers = Traces.Drivers(at);
            foreach (Installed p in all) Judge(p, all, drivers, at);
            if (!at.Trial) Store.Add(all, at);
            return all.OrderBy(p => p.Name, StringComparer.Create(L.Culture, true)).ToList();
        }

        /// <summary>Up from "Application\1.2\Installer" to the folder that is the program.</summary>
        static string Climb(string folder, Places at)
        {
            string f = Guard.Full(folder);
            if (f == null) return null;
            while (Words.Part(Path.GetFileName(f)))
            {
                string up = Path.GetDirectoryName(f);
                if (up == null || Guard.Folder(up, at) != null) break;
                f = up;
            }
            return Guard.Folder(f, at) == null ? f : null;
        }

        static string DirOf(string exe, Places at)
        {
            string f = exe.IndexOf('\\') < 0 ? null : Guard.Full(exe);
            if (f == null || Guard.Under(f, at.Windows) || Regex.IsMatch(f, @"\\(Package Cache|InstallShield Installation Information|Installer2)\\", RegexOptions.IgnoreCase)) return null;
            return Climb(Path.GetDirectoryName(f), at);
        }

        /// <summary>Which names and folders are its own.</summary>
        static void Know(Installed p, string key, Places at)
        {
            p.Maker = Words.Maker(p.Publisher);
            string name = Words.Clean(p.Name), n = Words.Norm(name);
            List<string> names = new List<string> { n };
            Func<string, string> without = x => { string[] w = x.Split(' '); for (int i = 1; i < w.Length; i++) if (Words.Norm(string.Concat(w.Take(i))) == p.Maker) return Words.Norm(string.Concat(w.Skip(i))); return ""; }; // "Maker Program" is also "Program"
            names.Add(without(name));
            if (!key.StartsWith("{")) names.Add(Words.Norm(Words.Clean(Regex.Replace(key, @"_is1$", ""))));
            foreach (string x in names) if (Words.Tells(x)) p.Names.Add(x);

            string exe, args;
            string un = Words.Split(p.Uninstall, out exe, out args) && !p.Guest ? DirOf(exe, at) : null, icon = p.Icon == "" || p.Guest ? null : DirOf(p.Icon, at), loc = Climb(p.Location, at);
            List<string> roots = new List<string> { un, icon };
            // the place it gives itself counts only with something to show for it: it may be the folder of a game it adds to, or one that holds many programs
            if (loc != null && (Guard.Same(loc, un) || Guard.Same(loc, icon) || p.Names.Contains(Words.Norm(Path.GetFileName(loc))))) roots.Add(loc);
            foreach (string r in roots.Where(r => r != null && Directory.Exists(r)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(r => r.Length))
            {
                if (!Its(p, r, at)) continue;
                if (!p.Roots.Any(q => Guard.Same(q, r) || Guard.Under(r, q))) p.Roots.Add(r);
            }
            Call(p, without);
        }

        static IEnumerable<string> Homes(Places at) { return at.Programs.Concat(new[] { at.Local, at.Roaming, at.Common }); }

        /// <summary>An uninstaller lies in this folder. Is the folder the program, or did somebody put it into one that holds more?</summary>
        static bool Its(Installed p, string r, Places at)
        {
            string leaf = Words.Norm(Path.GetFileName(r));
            if (p.Names.Contains(leaf)) return true;
            if (leaf == p.Maker) return false; // a maker's folder can hold more, also what is on no list, such as games
            if (p.Names.Any(n => n.Length > 3 && leaf.Length > 3 && (leaf.Contains(n) || n.Contains(leaf) && leaf.Length * 10 >= n.Length * 6))) return true;
            if (p.Maker.Length > 3 && leaf.Contains(p.Maker)) return true;
            return Homes(at).Any(h => Guard.Under(r, h)) && (Words.Tells(leaf) || p.Maker != "" && Words.Norm(Path.GetFileName(Path.GetDirectoryName(r))) == p.Maker);
        }

        /// <summary>Its folder has a name too, and often the same one elsewhere.</summary>
        static void Call(Installed p, Func<string, string> without)
        {
            foreach (string r in p.Roots) foreach (string leaf in new[] { Words.Norm(Path.GetFileName(r)), without(Path.GetFileName(r).Replace('-', ' ')) }) if (Words.Tells(leaf) && leaf != p.Maker) p.Names.Add(leaf);
        }

        /// <summary>How Windows Installer writes the number of a product.</summary>
        static string Packed(string guid)
        {
            string h = guid.Trim('{', '}').Replace("-", "").ToUpperInvariant();
            StringBuilder b = new StringBuilder();
            int i = 0;
            foreach (int n in new[] { 8, 4, 4, 2, 2, 2, 2, 2, 2, 2, 2 }) { b.Append(h.Substring(i, n).Reverse().ToArray()); i += n; }
            return b.ToString();
        }

        /// <summary>Programs of Windows Installer often do not say where they are. It keeps a list of their files.</summary>
        static void AskInstaller(List<Installed> which, Places at)
        {
            Dictionary<string, List<string>> dirs = which.GroupBy(p => Packed(p.Entry.Substring(p.Entry.LastIndexOf('\\') + 1))).ToDictionary(g => g.Key, g => new List<string>());
            if (dirs.Count == 0 || at.Trial) return;
            string me;
            using (WindowsIdentity w = WindowsIdentity.GetCurrent()) me = w.User.Value;
            foreach (string sid in new[] { "S-1-5-18", me })
                using (RegistryKey all = Reg.Open(@"HKLM64\Software\Microsoft\Windows\CurrentVersion\Installer\UserData\" + sid + @"\Components"))
                    foreach (string c in all == null ? new string[0] : all.GetSubKeyNames())
                        try
                        {
                            using (RegistryKey k = all.OpenSubKey(c))
                                foreach (string n in k == null ? new string[0] : k.GetValueNames())
                                {
                                    List<string> d;
                                    string f = dirs.TryGetValue(n, out d) ? k.GetValue(n) as string ?? "" : "";
                                    if (f.Length > 3 && f[1] == '?') f = f[0] + ":" + f.Substring(2); // shared with others
                                    if (f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && Guard.Full(f) != null && !Guard.Under(f, at.Windows)) d.Add(Path.GetDirectoryName(f));
                                }
                        }
                        catch (Exception ex) { if (!Reg.Refused(ex)) throw; }
            foreach (Installed p in which)
            {
                List<string> d = dirs[Packed(p.Entry.Substring(p.Entry.LastIndexOf('\\') + 1))];
                if (d.Count == 0) continue;
                string top = d[0];
                while (top != null && d.Any(x => !Guard.Same(x, top) && !Guard.Under(x, top))) top = Path.GetDirectoryName(top);
                if (top == null) continue;
                string one = Climb(top, at);
                // in the folder of the maker: only those folders in it that have files of this program
                IEnumerable<string> its = one != null && Its(p, one, at) ? new[] { one } : d.Where(x => Guard.Under(x, top)).Select(x => top + "\\" + x.Substring(top.Length + 1).Split('\\')[0]).Distinct(StringComparer.OrdinalIgnoreCase);
                p.Roots.AddRange(its.Where(x => Directory.Exists(x) && Guard.Folder(x, at) == null && Its(p, x, at)));
                if (p.Roots.Count == 1) Call(p, x => "");
            }
        }

        /// <summary>Games that lie inside the folder of a launcher.</summary>
        static int Library(string root)
        {
            try
            {
                string steam = Path.Combine(root, @"steamapps\common");
                int n = Directory.Exists(steam) ? Directory.GetDirectories(steam).Length : 0;
                return n + Directory.GetDirectories(root).Count(d => Directory.Exists(Path.Combine(d, ".egstore")));
            }
            catch (Exception ex) { if (Reg.Refused(ex)) return 0; throw; }
        }

        static void Judge(Installed p, List<Installed> all, List<Trace> drivers, Places at)
        {
            string who = p.Publisher + " " + p.Name, own = Rules.Delicate(who);
            if (p.Publisher.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase) && Needed.IsMatch(p.Name) || p.Uninstall.IndexOf("sdbinst", StringComparison.OrdinalIgnoreCase) >= 0) { p.Way = Way.Never; p.Why = "Windows or other apps need it|Το χρειάζονται τα Windows ή άλλες εφαρμογές"; return; }
            if (own != null) { p.Way = Way.Own; p.Why = own; return; }
            if (p.Name == "Sys-Torming" || p.Name == "Ram-Ming") { p.Way = Way.Own; p.Why = "It has a clean uninstaller of its own|Έχει δική της καθαρή απεγκατάσταση"; return; }
            if (p.Guest) { p.Way = Way.Own; p.Why = "A web page kept by your browser|Ιστοσελίδα που κρατάει ο browser σου"; return; }
            foreach (Installed q in all)
            {
                if (q == p || q.Guest) continue;
                if (p.Roots.Any(r => q.Roots.Any(x => Guard.Same(x, r)))) { p.Way = Way.Own; p.Why = "Shares its folder with " + q.Name + "|Μοιράζεται φάκελο με: " + q.Name; return; }
                if (p.Roots.Any(r => q.Roots.Any(x => Guard.Under(x, r)))) { p.Way = Way.Own; p.Why = "Its folder also holds " + q.Name + ". Delete that first|Μέσα στον φάκελό της είναι και: " + q.Name + ". Διάγραψε πρώτα εκείνη"; return; }
            }
            int games = p.Roots.Sum(r => Library(r));
            if (games > 0) { p.Way = Way.Own; p.Why = "Holds " + games + " of your games. Delete those first|Μέσα της έχεις παιχνίδια: " + games + ". Διάγραψε πρώτα αυτά"; return; }
            if (drivers.Any(d => p.Roots.Any(r => Guard.Under(d.Where, r)))) { p.Way = Way.Own; p.Why = "Has a driver, and force could keep Windows from starting|Έχει οδηγό (driver), και με το ζόρι ίσως δεν ανοίγουν τα Windows"; return; }
            string exe, args;
            if (p.Roots.Count == 0 && !p.Msi && Words.Split(p.Uninstall, out exe, out args) && (File.Exists(exe) || exe.IndexOf('\\') < 0)) { p.Way = Way.Own; p.Why = "I cannot tell for certain which folder is its own|Δεν ξέρω με σιγουριά ποιος φάκελος είναι δικός της"; }
        }

        /// <summary>Its own uninstaller without questions, or "" when it has no way for that. Then force does it alone.</summary>
        public static string Silent(Installed p)
        {
            if (p.Msi) return "msiexec.exe /x " + p.Entry.Substring(p.Entry.LastIndexOf('\\') + 1) + " /qn /norestart";
            string exe, args;
            if (Words.Split(p.Uninstall, out exe, out args) && File.Exists(exe))
            {
                string kind = Path.GetFileName(exe).IndexOf("unins", StringComparison.OrdinalIgnoreCase) >= 0 ? Kind(exe) : "";
                if (kind == "inno") return "\"" + exe + "\" /VERYSILENT /SUPPRESSMSGBOXES /NORESTART";
                if (kind == "nsis") return "\"" + exe + "\" " + (args + " /S _?=").TrimStart() + Path.GetDirectoryName(exe);
                if (args.Contains("--uninstall") && Path.GetFileName(exe).EndsWith("setup.exe", StringComparison.OrdinalIgnoreCase) && Path.GetFileName(Path.GetDirectoryName(exe)) == "Installer") return "\"" + exe + "\" " + args + " --force-uninstall"; // browsers of the Chromium family
            }
            return p.Quiet != "" && Words.Split(p.Quiet, out exe, out args) && File.Exists(exe) ? "\"" + exe + "\" " + args : "";
        }

        static string Kind(string exe)
        {
            try
            {
                using (FileStream s = new FileStream(exe, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    byte[] b = new byte[Math.Min(s.Length, 3 << 20)];
                    int n = s.Read(b, 0, b.Length);
                    string t = Encoding.ASCII.GetString(b, 0, n);
                    return t.Contains("Nullsoft") || t.Contains("NullsoftInst") ? "nsis" : t.Contains("Inno Setup") ? "inno" : "";
                }
            }
            catch (Exception ex) { if (Reg.Refused(ex)) return ""; throw; }
        }

        /// <summary>Opens its own uninstaller, with its own windows.</summary>
        public static bool OpenOwn(Installed p)
        {
            string exe, args;
            if (!Words.Split(p.Uninstall, out exe, out args)) return false;
            try { using (Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true })) return true; }
            catch (System.ComponentModel.Win32Exception) { return false; }
        }
    }

    /// <summary>Apps from the Microsoft Store. Windows keeps those apart, so nothing of them lies around elsewhere.</summary>
    static class Store
    {
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int SHLoadIndirectString(string s, StringBuilder b, int n, IntPtr r);
        static readonly Regex Needed = new Regex(@"^(Microsoft\.(WindowsStore|StorePurchaseApp|DesktopAppInstaller|SecHealthUI|LanguageExperiencePack.*|MicrosoftEdge.*|Windows\..*|UI\..*|VCLibs.*|Winget.*|OneDriveSync|OneDrive\..*|AIFabric.*)|MicrosoftWindows\..*|windows\..*|Microsoft\.Windows(AppRuntime|Terminal).*)$", RegexOptions.IgnoreCase);

        static string Say(string text, string full, string name)
        {
            if (!text.StartsWith("ms-resource:") && !text.StartsWith("@{")) return text;
            string r = text.StartsWith("@{") ? text : null;
            if (r == null) { string t = text.Substring(12); r = "@{" + full + "?" + (t.StartsWith("//") ? text : "ms-resource://" + name + "/" + (t.Contains("/") ? t.TrimStart('/') : "Resources/" + t)) + "}"; }
            StringBuilder b = new StringBuilder(300);
            return SHLoadIndirectString(r, b, b.Capacity, IntPtr.Zero) == 0 && b.Length > 0 ? b.ToString() : "";
        }

        public static void Add(List<Installed> all, Places at)
        {
            const string list = @"HKCU\Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";
            foreach (IGrouping<string, string[]> g in Reg.Keys(list).Select(f => f.Split('_')).Where(f => f.Length == 5 && f[3] == "" && !Needed.IsMatch(f[0])).GroupBy(f => f[0] + "_" + f[4]))
            {
                string[] f = g.OrderByDescending(x => { Version v; return Version.TryParse(x[1], out v) ? v : new Version(0, 0); }).First();
                string full = string.Join("_", f), root = Reg.Text(list + "\\" + full, "PackageRootFolder");
                if (root == "" || Guard.Under(root, at.Windows) || all.Any(p => p.Roots.Any(r => Guard.Same(r, root) || Guard.Under(root, r)))) continue;
                try
                {
                    string file = Path.Combine(root, "AppxManifest.xml");
                    if (!File.Exists(file)) continue;
                    XmlDocument x = new XmlDocument { XmlResolver = null };
                    x.Load(file);
                    List<XmlElement> e = x.GetElementsByTagName("*").Cast<XmlElement>().ToList();
                    if (e.Any(n => n.LocalName == "Framework" && n.InnerText == "true")) continue;
                    XmlElement look = e.FirstOrDefault(n => n.LocalName == "VisualElements" && n.GetAttribute("AppListEntry") != "none");
                    if (look == null) continue; // nothing you could open: a part of something else
                    string name = Say(look.GetAttribute("DisplayName"), full, f[0]), logo = look.GetAttribute("Square44x44Logo");
                    if (name == "") name = Say(Reg.Text(list + "\\" + full, "DisplayName"), full, f[0]);
                    XmlElement by = e.FirstOrDefault(n => n.LocalName == "PublisherDisplayName");
                    Installed p = new Installed { Id = "pkg:" + full, Package = full, Name = name == "" ? f[0] : name, Version = f[1], Publisher = by == null ? "" : Say(by.InnerText, full, f[0]), Icon = Logo(root, logo) };
                    string own = Rules.Delicate(p.Publisher + " " + p.Name);
                    if (own != null) { p.Way = Way.Never; p.Why = own; }
                    all.Add(p);
                }
                catch (Exception ex) { if (!(ex is XmlException || Reg.Refused(ex) || ex is ArgumentException)) throw; }
            }
        }

        static string Logo(string root, string logo)
        {
            if (logo == "") return "";
            string path = Path.Combine(root, logo), dir = Path.GetDirectoryName(path);
            if (!Directory.Exists(dir)) return "";
            return Directory.GetFiles(dir, Path.GetFileNameWithoutExtension(path) + "*.png").OrderBy(f => f.Contains("contrast") ? 3 : f.Contains("targetsize-32") || f.Contains("targetsize-48") ? 0 : f.Contains("scale-200") ? 1 : 2).ThenBy(f => f.Contains("altform") ? 0 : 1).FirstOrDefault() ?? "";
        }
    }

    /// <summary>Everything that belongs to one program, wherever it is. Reading only.</summary>
    public static class Traces
    {
        /// <summary>Kernel drivers: those are never taken away by force.</summary>
        public static List<Trace> Drivers(Places at) { return ServiceList(at).Where(t => t.Size != 0).ToList(); }

        /// <summary>All services. Where: the program file; Size: 1 for a driver.</summary>
        static List<Trace> ServiceList(Places at)
        {
            List<Trace> r = new List<Trace>();
            using (RegistryKey all = Reg.Open(at.Services))
                foreach (string n in all == null ? new string[0] : all.GetSubKeyNames())
                    try
                    {
                        using (RegistryKey k = all.OpenSubKey(n))
                        {
                            string path = k == null ? "" : k.GetValue("ImagePath") as string ?? "";
                            object type = k == null ? null : k.GetValue("Type");
                            if (path == "" || !(type is int)) continue;
                            path = Environment.ExpandEnvironmentVariables(path.Replace(@"\??\", ""));
                            string exe, args;
                            int sys = path.IndexOf(".sys", StringComparison.OrdinalIgnoreCase);
                            if (sys >= 0) { exe = path.Substring(0, sys + 4).Trim(); args = ""; } else if (!Words.Split(path, out exe, out args)) continue; // drivers are written without quotes, also with spaces
                            r.Add(new Trace { Sort = Sort.Service, Name = n, Where = exe, Size = ((int)type & 0x30) == 0 ? 1 : 0 });
                        }
                    }
                    catch (Exception ex) { if (!Reg.Refused(ex)) throw; }
            return r;
        }
        /// <summary>Still a service of the program in these folders, and not a driver?</summary>
        public static bool IsServiceOf(string name, IList<string> roots, Places at) { return ServiceList(at).Any(s => s.Name == name && s.Size == 0 && roots.Any(r => Guard.Under(s.Where, r))); }

        static void Tasks(dynamic folder, List<KeyValuePair<string, string>> into)
        {
            foreach (dynamic t in folder.GetTasks(1))
                try { foreach (dynamic a in t.Definition.Actions) if ((int)a.Type == 0) into.Add(new KeyValuePair<string, string>((string)t.Path, Environment.ExpandEnvironmentVariables(((string)a.Path ?? "").Trim('"')))); }
                catch (Exception ex) { if (!(ex is COMException || Reg.Refused(ex))) throw; }
            foreach (dynamic f in folder.GetFolders(0)) if ((string)f.Path != "\\Microsoft") Tasks(f, into);
        }

        static List<KeyValuePair<string, string>> TaskList(Places at)
        {
            List<KeyValuePair<string, string>> r = new List<KeyValuePair<string, string>>();
            if (at.Trial) return r;
            try { dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")); s.Connect(); Tasks(s.GetFolder("\\"), r); }
            catch (Exception ex) { if (!(ex is COMException || Reg.Refused(ex))) throw; }
            return r;
        }

        static IEnumerable<string> Dirs(string folder)
        {
            try { return Directory.Exists(folder) ? new DirectoryInfo(folder).GetDirectories().Where(d => (d.Attributes & FileAttributes.ReparsePoint) == 0).Select(d => d.FullName).ToList() : new List<string>(); }
            catch (Exception ex) { if (Reg.Refused(ex)) return new List<string>(); throw; }
        }

        static IEnumerable<string> Links(string folder)
        {
            foreach (string d in Dirs(folder)) foreach (string f in Links(d)) yield return f;
            string[] here;
            try { here = Directory.Exists(folder) ? Directory.GetFiles(folder, "*.lnk") : new string[0]; }
            catch (Exception ex) { if (!Reg.Refused(ex)) throw; here = new string[0]; }
            foreach (string f in here) yield return f;
        }

        public static List<Trace> Find(Installed p, IList<Installed> all, Places at)
        {
            List<Trace> found = new List<Trace>();
            HashSet<string> had = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Action<Sort, string, string, bool> add = (sort, where, name, data) =>
            {
                Trace t = new Trace { Sort = sort, Where = where, Name = name, Data = data };
                if (Guard.Why(t, at) == null && had.Add(sort + "\n" + where + "\n" + name)) found.Add(t);
            };
            if (p.Package != null) { add(Sort.Package, p.Package, "", false); return found; }
            List<Installed> others = all.Where(q => q != p && !q.Guest && q.Package == null).ToList();

            // ---- names that are its alone
            HashSet<string> names = new HashSet<string>(p.Names.Where(n => !others.Any(q => q.Names.Contains(n)) && (n != p.Maker || !others.Any(q => q.Maker == n))));
            Func<string, bool> alone = f => !others.Any(q => q.Roots.Any(r => Guard.Same(r, f) || Guard.Under(r, f)));
            // where it lies below Program Files, e.g. "Maker\Program": it often uses the same two names elsewhere
            HashSet<string> same = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string r in p.Roots)
                foreach (string b in at.Programs.Concat(new[] { Path.Combine(at.Local, "Programs"), at.Local, at.Common }))
                    if (Guard.Under(r, b)) { string rel = r.Substring(b.TrimEnd('\\').Length + 1); if (rel.Split('\\').Length == 2 && Words.Norm(rel.Split('\\')[1]).Length > 2) same.Add(rel); break; }

            // ---- folders
            foreach (string r in p.Roots) if (Directory.Exists(r) && alone(r)) add(Sort.Folder, r, "", false);
            List<string> roots = p.Roots.Where(alone).ToList();
            foreach (string b in at.Programs.Concat(new[] { Path.Combine(at.Local, "Programs"), at.Local, at.LocalLow, at.Roaming, at.Common }))
            {
                bool program = at.Programs.Contains(b) || b.EndsWith("\\Programs");
                foreach (string d in Dirs(b))
                {
                    string n = Words.Norm(Path.GetFileName(d));
                    List<string> hits = new List<string>();
                    if (names.Contains(n)) hits.Add(d);
                    else if (n == p.Maker || same.Any(s => Guard.Same(s.Split('\\')[0], Path.GetFileName(d)))) hits.AddRange(Dirs(d).Where(x => names.Contains(Words.Norm(Path.GetFileName(x))) || same.Any(s => Guard.Same(x, Path.Combine(b, s)))));
                    foreach (string h in hits.Where(h => alone(h) && !roots.Any(r => Guard.Same(r, h) || Guard.Under(h, r))))
                    {
                        add(Sort.Folder, h, "", !program);
                        if (program && Guard.Folder(h, at) == null) roots.Add(h);
                    }
                }
            }
            foreach (string d in Dirs(at.User).Where(d => Path.GetFileName(d).StartsWith(".") && names.Contains(Words.Norm(Path.GetFileName(d))))) add(Sort.Folder, d, "", true);
            foreach (string r in p.Roots.Where(alone))
                foreach (string exe in Directory.GetFiles(r, "*.exe"))
                {
                    string d = Path.Combine(at.Roaming, Path.GetFileNameWithoutExtension(exe));
                    if (Directory.Exists(Path.Combine(d, "Local Storage")) && alone(d) && !others.Any(q => q.Names.Contains(Words.Norm(Path.GetFileName(d))))) add(Sort.Folder, d, "", true);
                }
            Func<string, bool> points = c =>
            {
                c = Environment.ExpandEnvironmentVariables((c ?? "").Trim()).TrimStart('"');
                if (c.StartsWith(@"\??\")) c = c.Substring(4);
                bool through = Regex.IsMatch(c, @"^\S*(rundll32|regsvr32|cmd|wscript|cscript|powershell)(\.exe)?\b", RegexOptions.IgnoreCase);
                return roots.Any(r => through ? c.IndexOf(r + "\\", StringComparison.OrdinalIgnoreCase) >= 0 : Guard.Under(c, r));
            };

            // ---- shortcuts
            foreach (string l in at.Menus.Concat(at.Desks).SelectMany(Links)) if (points(Shortcut.Target(l))) add(Sort.File, l, "", false);

            // ---- registry: the entry, its own keys, and lines elsewhere that lead to it
            if (p.Entry != null) add(Sort.Key, p.Entry, "", false);
            foreach (string soft in at.Softs)
            {
                foreach (string k in Reg.Keys(soft))
                {
                    string n = Words.Norm(k);
                    if (names.Contains(n)) add(Sort.Key, soft + "\\" + k, "", true);
                    else if (n != "" && (n == p.Maker || same.Any(s => Guard.Same(s.Split('\\')[0], k)))) foreach (string x in Reg.Keys(soft + "\\" + k)) if (names.Contains(Words.Norm(x)) || same.Any(s => Guard.Same(s, k + "\\" + x))) add(Sort.Key, soft + "\\" + k + "\\" + x, "", true);
                }
                if (roots.Count == 0) continue;
                foreach (string k in Reg.Keys(soft + @"\Microsoft\Windows\CurrentVersion\App Paths")) if (points(Reg.Text(soft + @"\Microsoft\Windows\CurrentVersion\App Paths\" + k, ""))) add(Sort.Key, soft + @"\Microsoft\Windows\CurrentVersion\App Paths\" + k, "", false);
                HashSet<string> starts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < Guard.Lists.Length; i++)
                {
                    string list = soft + "\\" + Guard.Lists[i];
                    foreach (string v in Reg.Values(list))
                        if (i < 2 ? points(Reg.Text(list, v)) : i < 4 ? starts.Contains(v) : points(v)) { if (i < 2) starts.Add(v); add(Sort.Value, list, v, false); }
                }
                Classes(soft + @"\Classes", soft == at.MachineSoft[at.MachineSoft.Length - 1] && at.MachineSoft.Length > 1, points, add);
            }
            foreach (string env in new[] { at.UserEnv, at.MachineEnv })
                using (RegistryKey k = Reg.Open(env))
                    foreach (string part in k == null ? new string[0] : ((k.GetValue("Path", "", RegistryValueOptions.DoNotExpandEnvironmentNames) as string) ?? "").Split(';'))
                        if (part.Trim() != "" && points(part.Trim().TrimEnd('\\') + "\\")) add(Sort.Path, env, part, false);

            // ---- what starts it without you
            if (roots.Count > 0)
            {
                foreach (Trace s in ServiceList(at)) if (s.Size == 0 && points(s.Where)) add(Sort.Service, at.Services + "\\" + s.Name, s.Name, false);
                foreach (KeyValuePair<string, string> t in TaskList(at)) if (points(t.Value)) add(Sort.Task, t.Key, "", false);
                using (RegistryKey k = at.Trial ? null : Reg.Open(@"HKLM64\SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\FirewallRules"))
                    foreach (string v in k == null ? new string[0] : k.GetValueNames())
                    {
                        Match m = Regex.Match(k.GetValue(v) as string ?? "", @"\|App=([^|]+)\|", RegexOptions.IgnoreCase);
                        if (m.Success && points(m.Groups[1].Value)) add(Sort.Rule, Environment.ExpandEnvironmentVariables(m.Groups[1].Value), "", false);
                    }
            }

            DateTime until = DateTime.UtcNow.AddSeconds(6); // the size is nice to know, not worth a long wait
            foreach (Trace t in found)
            {
                if (t.Sort == Sort.Folder) t.Size = Disk.Size(t.Where, until);
                t.Admin = t.Sort == Sort.Folder || t.Sort == Sort.File ? !Disk.MayDelete(t.Where) : t.Sort == Sort.Service || t.Sort == Sort.Rule ? !at.Trial : t.Sort == Sort.Task ? p.Machine : !t.Where.StartsWith("HKCU\\");
            }
            // a folder inside another one on the list goes with it
            return found.Where(t => t.Sort != Sort.Folder || !found.Any(o => o != t && o.Sort == Sort.Folder && Guard.Under(t.Where, o.Where))).ToList();
        }

        static void Classes(string root, bool onlyParts, Func<string, bool> points, Action<Sort, string, string, bool> add)
        {
            HashSet<string> parts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (RegistryKey all = Reg.Open(root + @"\CLSID"))
                foreach (string id in all == null ? new string[0] : all.GetSubKeyNames())
                    foreach (string how in new[] { "InprocServer32", "LocalServer32" })
                        try { using (RegistryKey k = all.OpenSubKey(id + "\\" + how)) if (k != null && points(k.GetValue("") as string)) { parts.Add(id); add(Sort.Key, root + @"\CLSID\" + id, "", false); } }
                        catch (Exception ex) { if (!Reg.Refused(ex)) throw; }
            if (onlyParts) return; // the rest is the same in both halves
            using (RegistryKey all = Reg.Open(root))
                foreach (string kind in all == null ? new string[0] : all.GetSubKeyNames())
                {
                    if (kind.StartsWith(".")) continue;
                    if (points(Reg.Text(root + "\\" + kind + @"\shell\open\command", ""))) add(Sort.Key, root + "\\" + kind, "", false);
                }
            foreach (string x in Reg.Keys(root + @"\Applications")) if (points(Reg.Text(root + @"\Applications\" + x + @"\shell\open\command", ""))) add(Sort.Key, root + @"\Applications\" + x, "", false);
            foreach (string on in new[] { "*", "Directory", @"Directory\Background", "Drive", "Folder", "AllFilesystemObjects" })
            {
                foreach (string x in Reg.Keys(root + "\\" + on + @"\shell")) if (points(Reg.Text(root + "\\" + on + @"\shell\" + x + @"\command", ""))) add(Sort.Key, root + "\\" + on + @"\shell\" + x, "", false);
                foreach (string x in Reg.Keys(root + "\\" + on + @"\shellex\ContextMenuHandlers")) if (parts.Contains(x) || parts.Contains(Reg.Text(root + "\\" + on + @"\shellex\ContextMenuHandlers\" + x, ""))) add(Sort.Key, root + "\\" + on + @"\shellex\ContextMenuHandlers\" + x, "", false);
            }
        }
    }

    /// <summary>Files and folders. Never through a link: what a link leads to belongs to somebody else.</summary>
    public static class Disk
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)]
        struct Data { public uint Attributes; public long Made, Used, Changed; public uint SizeHigh, SizeLow, R0, R1; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string Short; }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr FindFirstFileW(string path, out Data d);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool FindNextFileW(IntPtr h, out Data d);
        [DllImport("kernel32.dll")] static extern bool FindClose(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateFileW(string path, uint access, uint share, IntPtr sa, uint how, uint flags, IntPtr t);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern uint GetFinalPathNameByHandleW(IntPtr h, StringBuilder b, uint n, uint flags);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetFileInformationByHandle(IntPtr h, int cls, ref uint v, int len);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool SetFileAttributesW(string path, uint a);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool MoveFileExW(string from, string to, uint how);
        static readonly IntPtr Bad = new IntPtr(-1);

        sealed class Entry { public string Name; public bool Dir, Link; public long Size; }
        static string Long(string p) { return @"\\?\" + p; } // also for paths beyond 260 characters

        static List<Entry> List(string dir)
        {
            List<Entry> r = new List<Entry>();
            Data d;
            IntPtr h = FindFirstFileW(Long(dir) + @"\*", out d);
            if (h == Bad) return r;
            do if (d.Name != "." && d.Name != "..") r.Add(new Entry { Name = d.Name, Dir = (d.Attributes & 16) != 0, Link = (d.Attributes & 1024) != 0, Size = ((long)d.SizeHigh << 32) + d.SizeLow });
            while (FindNextFileW(h, out d));
            FindClose(h);
            return r;
        }

        public static long Size(string dir, DateTime until)
        {
            long n = 0;
            foreach (Entry e in List(dir)) { if (e.Link) continue; n += e.Dir ? (DateTime.UtcNow < until ? Size(dir + "\\" + e.Name, until) : 0) : e.Size; }
            return n;
        }

        static IntPtr Open(string path, uint access) { return CreateFileW(Long(path), access, 7, IntPtr.Zero, 3, 0x02000000 | 0x00200000, IntPtr.Zero); } // the link itself, not what it leads to

        public static bool Exists(string path) { IntPtr h = Open(path, 0); if (h == Bad) { int e = Marshal.GetLastWin32Error(); return e != 2 && e != 3; } Native.CloseHandle(h); return true; }
        /// <summary>May this user delete it, or does it take an administrator?</summary>
        public static bool MayDelete(string path) { IntPtr h = Open(path, 0x10000); if (h == Bad) { int e = Marshal.GetLastWin32Error(); return e != 5; } Native.CloseHandle(h); return true; }

        static string Final(IntPtr h) { StringBuilder b = new StringBuilder(33000); uint n = GetFinalPathNameByHandleW(h, b, (uint)b.Capacity, 0); return n == 0 || n >= b.Capacity ? "" : b.ToString(); }

        /// <summary>0, or Windows' number for what went wrong. Checks through the open handle that it still lies where it should, so nobody can swap a folder for a link in between.</summary>
        static int Erase(string path, string inside, bool mayGrant)
        {
            for (bool again = false; ; again = true)
            {
                int err = 0;
                IntPtr h = Open(path, 0x10000 | 0x80);
                if (h == Bad) err = Marshal.GetLastWin32Error();
                else
                {
                    string f = Final(h);
                    if (!Guard.Same(f, inside) && !Guard.Under(f, inside)) { Native.CloseHandle(h); return 5; }
                    uint how = 1 | 2 | 16; // gone at once, also when read-only
                    if (!SetFileInformationByHandle(h, 21, ref how, 4))
                    {
                        err = Marshal.GetLastWin32Error();
                        uint plain = 1;
                        if (err == 87 || err == 50 || err == 1) { SetFileAttributesW(Long(path), 128); err = SetFileInformationByHandle(h, 4, ref plain, 1) ? 0 : Marshal.GetLastWin32Error(); } // a disk that is not NTFS
                    }
                    Native.CloseHandle(h);
                }
                if (err == 2 || err == 3) return 0;
                if (err != 5 || again || !mayGrant || !Grant(path)) return err;
            }
        }

        /// <summary>A program can forbid others to touch its files. They are still yours: take the right back.</summary>
        static bool Grant(string path)
        {
            try
            {
                FileAttributes a = File.GetAttributes(path);
                if ((a & FileAttributes.ReparsePoint) != 0) return false;
                using (WindowsIdentity me = WindowsIdentity.GetCurrent())
                    if ((a & FileAttributes.Directory) != 0)
                    {
                        DirectorySecurity s = new DirectorySecurity(); s.SetAccessRuleProtection(true, false);
                        s.AddAccessRule(new FileSystemAccessRule(me.User, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
                        Directory.SetAccessControl(path, s);
                    }
                    else
                    {
                        FileSecurity s = new FileSecurity(); s.SetAccessRuleProtection(true, false);
                        s.AddAccessRule(new FileSystemAccessRule(me.User, FileSystemRights.FullControl, AccessControlType.Allow));
                        File.SetAccessControl(path, s);
                    }
                return true;
            }
            catch (Exception ex) { if (Reg.Refused(ex) || ex is ArgumentException || ex is NotSupportedException || ex is InvalidOperationException || ex is PrivilegeNotHeldException) return false; throw; }
        }

        static void Tree(string dir, string inside, bool mayGrant, List<string> failed, ref long freed)
        {
            List<Entry> all = List(dir);
            if (all.Count == 0 && mayGrant && Erase(dir, inside, false) == 0) return;
            if (all.Count == 0 && mayGrant && Grant(dir)) all = List(dir); // it would not even be read
            foreach (Entry e in all)
            {
                string x = dir + "\\" + e.Name;
                if (e.Dir && !e.Link) Tree(x, inside, mayGrant, failed, ref freed);
                else if (Erase(x, inside, mayGrant) == 0) freed += e.Link ? 0 : e.Size;
                else failed.Add(x);
            }
            if (Erase(dir, inside, mayGrant) != 0) failed.Add(dir);
        }

        /// <summary>A folder with everything in it. What stayed is in failed, the deepest first.</summary>
        public static void Remove(string folder, bool mayGrant, Places at, List<string> failed, ref long freed)
        {
            IntPtr h = Open(folder, 0);
            if (h == Bad) { if (Exists(folder)) failed.Add(folder); return; }
            string final = Final(h);
            Native.CloseHandle(h);
            string plain = final.StartsWith(@"\\?\") ? final.Substring(4) : "";
            if (Guard.Folder(plain, at) != null) { failed.Add(folder); return; } // it leads somewhere it should not
            bool link = (File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0;
            if (link) { if (Erase(folder, final, mayGrant) != 0) failed.Add(folder); } else Tree(folder, final, mayGrant, failed, ref freed);
        }

        public static bool RemoveFile(string file) { IntPtr h = Open(file, 0); if (h == Bad) return !Exists(file); string final = Final(h); Native.CloseHandle(h); return Erase(file, final, true) == 0; }
        /// <summary>Only when nothing is in it.</summary>
        public static bool RemoveEmpty(string folder) { return Directory.Exists(folder) && (File.GetAttributes(folder) & FileAttributes.ReparsePoint) == 0 && List(folder).Count == 0 && RemoveFile(folder); }
        /// <summary>At the next start of Windows. Needs an administrator.</summary>
        public static bool Later(string path) { return MoveFileExW(Long(path), null, 4); }
    }

    /// <summary>What the user said yes to.</summary>
    public sealed class Plan
    {
        public string Name = "", Own = "", Base = "";
        public bool OwnAdmin, Greek;
        public List<string> Roots = new List<string>();
        public List<Trace> Traces = new List<Trace>();
        public bool NeedsAdmin { get { return OwnAdmin && Own != "" || Traces.Any(t => t.Admin); } }

        public static Plan For(Installed p, IEnumerable<Trace> chosen, Places at)
        {
            Plan n = new Plan { Name = p.Name, Greek = L.Greek, Base = at.Base ?? "", Own = p.Package != null ? "" : Installs.Silent(p), Traces = chosen.ToList() };
            n.Roots = p.Roots.Concat(n.Traces.Where(t => t.Sort == Sort.Folder).Select(t => t.Where)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            n.OwnAdmin = p.Machine;
            return n;
        }

        public string ToText()
        {
            StringBuilder b = new StringBuilder();
            b.Append("name\t" + Name.Replace('\t', ' ') + "\nbase\t" + Base + "\ngreek\t" + (Greek ? 1 : 0) + "\nown\t" + (OwnAdmin ? 1 : 0) + "\t" + Own + "\n");
            foreach (string r in Roots) b.Append("root\t" + r + "\n");
            foreach (Trace t in Traces) b.Append("trace\t" + t.Sort + "\t" + (t.Admin ? 1 : 0) + "\t" + (t.Data ? 1 : 0) + "\t" + t.Where + "\t" + t.Name + "\n");
            return b.ToString();
        }

        public static Plan Parse(string text)
        {
            Plan n = new Plan();
            foreach (string line in text.Split('\n'))
            {
                string[] f = line.Split('\t');
                if (f[0] == "name" && f.Length == 2) n.Name = f[1];
                if (f[0] == "base" && f.Length == 2) n.Base = f[1];
                if (f[0] == "greek" && f.Length == 2) n.Greek = f[1] == "1";
                if (f[0] == "own" && f.Length == 3) { n.OwnAdmin = f[1] == "1"; n.Own = f[2]; }
                if (f[0] == "root" && f.Length == 2) n.Roots.Add(f[1]);
                Sort s;
                if (f[0] == "trace" && f.Length == 6 && Enum.TryParse(f[1], out s)) n.Traces.Add(new Trace { Sort = s, Admin = f[2] == "1", Data = f[3] == "1", Where = f[4], Name = f[5] });
            }
            return n;
        }
        public static string Hash(string text) { using (SHA256 s = SHA256.Create()) return string.Concat(s.ComputeHash(Encoding.UTF8.GetBytes(text)).Select(x => x.ToString("x2"))); }
    }

    public sealed class Outcome
    {
        public int Done;
        public long Freed;
        public bool Refused; // no to the question of Windows for an administrator: nothing happened
        public List<string> Left = new List<string>(), Later = new List<string>();
        public void Add(Outcome o) { Done += o.Done; Freed += o.Freed; Left.AddRange(o.Left); Later.AddRange(o.Later); }
    }

    /// <summary>Does it. In one go for what is yours, and through a helper with administrator rights for what is there for everyone.</summary>
    public static class Eraser
    {
        [DllImport("ntdll.dll")] static extern int NtSuspendProcess(IntPtr h);
        [DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr h, uint code);
        [DllImport("advapi32.dll")] static extern bool SetKernelObjectSecurity(IntPtr h, int what, byte[] sd);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr p, uint access, out IntPtr t);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool LookupPrivilegeValueW(string s, string n, out long id);
        [StructLayout(LayoutKind.Sequential, Pack = 4)] struct Right { public int Count; public long Id; public int On; }
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool AdjustTokenPrivileges(IntPtr t, bool off, ref Right r, int n, IntPtr a, IntPtr b);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr OpenSCManagerW(string m, string d, uint access);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr OpenServiceW(IntPtr m, string n, uint access);
        [DllImport("advapi32.dll")] static extern bool ControlService(IntPtr s, uint what, [Out] byte[] status);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern bool ChangeServiceConfigW(IntPtr s, uint type, uint start, uint error, string path, string group, IntPtr tag, string deps, string user, string pass, string name);
        [DllImport("advapi32.dll")] static extern bool DeleteService(IntPtr s);
        [DllImport("advapi32.dll")] static extern bool CloseServiceHandle(IntPtr s);
        [DllImport("shell32.dll")] static extern void SHChangeNotify(int what, int flags, IntPtr a, IntPtr b);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeoutW(IntPtr h, uint m, IntPtr w, string l, uint flags, uint ms, out IntPtr r);

        /// <summary>So long its own uninstaller may take, in seconds. Then it goes on without it.</summary>
        public static int Patience = 180;

        static void Rights()
        {
            IntPtr t;
            using (Process me = Process.GetCurrentProcess()) if (!OpenProcessToken(me.Handle, 0x28, out t)) return;
            foreach (string n in new[] { "SeDebugPrivilege", "SeBackupPrivilege", "SeRestorePrivilege" }) { Right r = new Right { Count = 1, On = 2 }; if (LookupPrivilegeValueW(null, n, out r.Id)) AdjustTokenPrivileges(t, false, ref r, 0, IntPtr.Zero, IntPtr.Zero); }
            Native.CloseHandle(t);
        }

        static List<int> Running(IList<string> roots, Places at)
        {
            int me = Process.GetCurrentProcess().Id;
            List<int> r = new List<int>();
            foreach (Process p in Process.GetProcesses()) using (p) { string path = p.Id == me || p.Id < 5 ? "" : Native.PathOf(p.Id); if (path != "" && !Guard.Under(path, at.Windows) && roots.Any(x => Guard.Under(path, x))) r.Add(p.Id); }
            return r;
        }

        /// <summary>First all of them stand still, then all of them end: so none can start another again.</summary>
        static bool Close(IList<string> roots, Places at)
        {
            for (int round = 0; round < 12; round++)
            {
                Dictionary<int, IntPtr> held = new Dictionary<int, IntPtr>();
                for (int look = 0; look < 5; look++)
                {
                    List<int> fresh = Running(roots, at).Where(id => !held.ContainsKey(id)).ToList();
                    if (fresh.Count == 0) break;
                    foreach (int id in fresh)
                    {
                        IntPtr h = Native.OpenProcess(0x801, false, id);
                        if (h == IntPtr.Zero) // it forbids that. It is still yours
                        {
                            IntPtr w = Native.OpenProcess(0x40000, false, id);
                            if (w != IntPtr.Zero)
                            {
                                RawSecurityDescriptor all = new RawSecurityDescriptor("D:(A;;GA;;;WD)");
                                byte[] b = new byte[all.BinaryLength]; all.GetBinaryForm(b, 0);
                                SetKernelObjectSecurity(w, 4, b);
                                Native.CloseHandle(w);
                                h = Native.OpenProcess(0x801, false, id);
                            }
                        }
                        held[id] = h;
                        if (h != IntPtr.Zero) NtSuspendProcess(h);
                    }
                }
                if (held.Count == 0) return true;
                foreach (IntPtr h in held.Values) if (h != IntPtr.Zero) { TerminateProcess(h, 1); Native.CloseHandle(h); }
                Thread.Sleep(150);
            }
            return Running(roots, at).Count == 0;
        }

        static void Own(string line, IList<string> roots, Places at)
        {
            string exe, args;
            if (!Words.Split(line, out exe, out args)) return;
            bool msi = exe.Equals("msiexec.exe", StringComparison.OrdinalIgnoreCase);
            if (msi) exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "msiexec.exe"); else if (!File.Exists(exe)) return;
            try
            {
                using (Process p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(exe) }))
                {
                    HashSet<int> family = new HashSet<int> { p.Id };
                    int session = Process.GetCurrentProcess().SessionId;
                    Func<List<int>> busy = () =>
                    {
                        List<Proc> all = Native.Processes(session);
                        for (int i = 0; i < 3; i++) foreach (Proc x in all) if (family.Contains(x.Parent)) family.Add(x.Pid);
                        // a copy of itself in the temporary folder, or a part of the program. Not e.g. a browser that it opened to say goodbye
                        return all.Where(x => family.Contains(x.Pid) && (x.Pid == p.Id || Guard.Under(x.Path, at.Temp) || roots.Any(r => Guard.Under(x.Path, r)))).Select(x => x.Pid).ToList();
                    };
                    List<int> alive = busy();
                    for (Stopwatch w = Stopwatch.StartNew(); alive.Count > 0 && w.Elapsed.TotalSeconds < (msi ? Patience * 2 : Patience); alive = busy()) Thread.Sleep(500);
                    if (!msi) foreach (int id in alive) { IntPtr h = Native.OpenProcess(1, false, id); if (h != IntPtr.Zero) { TerminateProcess(h, 1); Native.CloseHandle(h); } }
                }
            }
            catch (System.ComponentModel.Win32Exception) { } // it wants rights that this one does not have: without it then
        }

        static void Service(string name, bool delete)
        {
            IntPtr m = OpenSCManagerW(null, null, 1);
            if (m == IntPtr.Zero) return;
            IntPtr s = OpenServiceW(m, name, 0x10000 | 0x20 | 0x2);
            if (s != IntPtr.Zero)
            {
                if (delete) DeleteService(s); else { ChangeServiceConfigW(s, 0xFFFFFFFF, 4, 0xFFFFFFFF, null, null, IntPtr.Zero, null, null, null, null); ControlService(s, 1, new byte[28]); }
                CloseServiceHandle(s);
            }
            CloseServiceHandle(m);
        }

        static void Hidden(string exe, string args)
        {
            string system = Environment.GetFolderPath(Environment.SpecialFolder.System);
            using (Process p = Process.Start(new ProcessStartInfo(Path.Combine(system, exe), args) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = system })) p.WaitForExit(90000);
        }

        static void One(Trace t, IList<string> roots, bool admin, Places at, Outcome o, List<string> stuck)
        {
            switch (t.Sort)
            {
                case Sort.Folder: Disk.Remove(t.Where, !admin, at, stuck, ref o.Freed); break;
                case Sort.File: Disk.RemoveFile(t.Where); break;
                case Sort.Key: Reg.Delete(t.Where); break;
                case Sort.Value: using (RegistryKey k = Reg.Open(t.Where, true)) if (k != null) k.DeleteValue(t.Name, false); break;
                case Sort.Service: if (Traces.IsServiceOf(t.Name, roots, at)) { if (at.Trial) Reg.Delete(t.Where); else Service(t.Name, true); } break;
                case Sort.Task: dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")); s.Connect(); s.GetFolder("\\").DeleteTask(t.Where, 0); break;
                case Sort.Rule: Hidden("netsh.exe", "advfirewall firewall delete rule name=all program=\"" + t.Where + "\""); break;
                case Sort.Package: Hidden(@"WindowsPowerShell\v1.0\powershell.exe", "-NoProfile -NonInteractive -Command \"Remove-AppxPackage -Package '" + t.Where + "'\""); break;
                case Sort.Path:
                    using (RegistryKey k = Reg.Open(t.Where, true))
                    {
                        string old = k == null ? null : k.GetValue("Path", null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                        if (old != null) k.SetValue("Path", string.Join(";", old.Split(';').Where(x => x != t.Name)), k.GetValueKind("Path"));
                    }
                    break;
            }
        }

        public static bool Exists(Trace t, Places at)
        {
            switch (t.Sort)
            {
                case Sort.Folder: case Sort.File: return Disk.Exists(t.Where);
                case Sort.Key: return Reg.Has(t.Where);
                case Sort.Value: return Reg.Values(t.Where).Contains(t.Name);
                case Sort.Service: return Reg.Has(t.Where) && Reg.Text(t.Where, "DeleteFlag") != "1";
                case Sort.Path: using (RegistryKey k = Reg.Open(t.Where)) return k != null && ((k.GetValue("Path", "", RegistryValueOptions.DoNotExpandEnvironmentNames) as string) ?? "").Split(';').Contains(t.Name);
                case Sort.Package: return Reg.Has(@"HKCU\Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages\" + t.Where);
                default: return false;
            }
        }

        /// <summary>One half of a plan: what needs an administrator, or the rest.</summary>
        public static Outcome Run(Plan plan, Places at, bool admin, Action<string> say)
        {
            Outcome o = new Outcome();
            List<Trace> mine = plan.Traces.Where(t => t.Admin == admin && Guard.Why(t, at) == null).ToList();
            List<string> roots = plan.Roots.Where(r => Guard.Folder(r, at) == null).ToList(), stuck = new List<string>();
            if (admin && !at.Trial) Rights();
            Action<Trace> one = t => { try { One(t, roots, admin, at, o, stuck); } catch (Exception ex) { if (!(Reg.Refused(ex) || ex is COMException || ex is System.ComponentModel.Win32Exception || ex is ArgumentException)) throw; } };

            say(L.T("Closing it, and what starts it again|Την κλείνω, μαζί με ό,τι την ξαναανοίγει"));
            if (!at.Trial) foreach (Trace t in mine.Where(t => t.Sort == Sort.Service && Traces.IsServiceOf(t.Name, roots, at))) Service(t.Name, false);
            foreach (Trace t in mine.Where(t => t.Sort == Sort.Task)) one(t);
            Close(roots, at);
            if (plan.Own != "" && plan.OwnAdmin == admin)
            {
                say(L.T("Its own uninstaller goes first, without questions|Πρώτα ο δικός της απεγκαταστάτης, χωρίς ερωτήσεις"));
                Own(plan.Own, roots, at);
                Close(roots, at);
            }
            say(L.T("Clearing the registry|Καθαρίζω το μητρώο"));
            Func<Trace, bool> entry = t => t.Sort == Sort.Key && t.Where.IndexOf(@"\CurrentVersion\Uninstall\", StringComparison.OrdinalIgnoreCase) >= 0;
            foreach (Trace t in mine.Where(t => t.Sort != Sort.Folder && t.Sort != Sort.File && t.Sort != Sort.Task && !entry(t))) one(t);
            say(L.T("Deleting files|Σβήνω τα αρχεία"));
            foreach (Trace t in mine.Where(t => t.Sort == Sort.File)) one(t);
            foreach (Trace t in mine.Where(t => t.Sort == Sort.Folder)) for (int i = 0; i < 4 && Disk.Exists(t.Where); i++) { if (i > 0) { Close(roots, at); Thread.Sleep(300 * i); } stuck.RemoveAll(x => Guard.Same(x, t.Where) || Guard.Under(x, t.Where)); one(t); }

            // what another program holds open goes with the next start of Windows. Only below Program Files, where nobody without rights can change it until then
            foreach (Trace t in mine.Where(t => t.Sort == Sort.Folder && Disk.Exists(t.Where)))
                if (admin && at.Programs.Any(p => Guard.Under(t.Where, p)) && stuck.Where(x => Guard.Same(x, t.Where) || Guard.Under(x, t.Where)).ToList().All(Disk.Later)) o.Later.Add(t.Where);

            if (mine.All(t => t.Sort != Sort.Folder || o.Later.Contains(t.Where) || !Disk.Exists(t.Where))) foreach (Trace t in mine.Where(entry)) one(t); // otherwise it stays on the list, to try again

            // the folder or key of the maker, when nothing is left in it
            foreach (Trace t in mine)
            {
                if (t.Sort == Sort.Folder || t.Sort == Sort.File) { string up = Path.GetDirectoryName(t.Where); if (t.Sort == Sort.File ? at.Menus.Any(m => Guard.Under(up, m)) && Regex.Matches(up, @"\\").Count > Regex.Matches(at.Menus.First(m => Guard.Under(up, m)), @"\\").Count + 1 && !up.EndsWith("\\Startup", StringComparison.OrdinalIgnoreCase) : Guard.Folder(up, at) == null && Regex.Matches(up, @"\\").Count > 1) Disk.RemoveEmpty(up); }
                if (t.Sort == Sort.Key && t.Data)
                {
                    string up = t.Where.Substring(0, t.Where.LastIndexOf('\\'));
                    if (!at.Softs.Any(s => Guard.Same(s, up)) && Guard.Key(up, at) == null && Reg.Has(up) && Reg.Keys(up).Length == 0 && Reg.Values(up).Length == 0) one(new Trace { Sort = Sort.Key, Where = up });
                }
            }
            foreach (Trace t in mine) if (!Exists(t, at)) o.Done++; else if (!o.Later.Contains(t.Where)) o.Left.Add(t.Say());
            if (mine.Any(t => t.Sort == Sort.Path)) { IntPtr r; SendMessageTimeoutW(new IntPtr(0xFFFF), 0x1A, IntPtr.Zero, "Environment", 2, 2000, out r); }
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); // icons and file types
            return o;
        }
    }

    /// <summary>
    /// The half that needs an administrator runs in a second Sys-Torming, which Windows asks you about. It gets its list through a pipe.
    /// The list must match the number in its command line, and passes the Guard again there.
    /// </summary>
    public static class Helper
    {
        const int Wait = 60000;

        /// <summary>All of it: first what needs an administrator, because a no from you must leave everything as it was.</summary>
        public static Outcome Go(Plan plan, Places at, string program, Action<string> say)
        {
            Outcome all = new Outcome();
            if (plan.NeedsAdmin)
            {
                say(L.T("Windows asks for your permission|Τα Windows ζητούν την άδειά σου"));
                Outcome o = Ask(plan, program, !at.Trial, say);
                if (o.Refused) return o;
                all.Add(o);
            }
            all.Add(Eraser.Run(plan, at, false, say));
            all.Freed = plan.Traces.Where(t => t.Sort == Sort.Folder && !Disk.Exists(t.Where)).Sum(t => t.Size); // also what its own uninstaller took
            return all;
        }

        public static Outcome Ask(Plan plan, string program, bool raise, Action<string> say)
        {
            string text = plan.ToText(), name = "Sys-Torming-" + Guid.NewGuid().ToString("N");
            using (NamedPipeServerStream pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous))
            {
                Process p;
                ProcessStartInfo how = new ProcessStartInfo(program, "--remove " + name + " " + Plan.Hash(text)) { UseShellExecute = raise, WorkingDirectory = Path.GetDirectoryName(program) };
                if (raise) how.Verb = "runas"; else how.CreateNoWindow = true;
                try { p = Process.Start(how); }
                catch (System.ComponentModel.Win32Exception) { return new Outcome { Refused = true }; } // you said no
                IAsyncResult come = pipe.BeginWaitForConnection(null, null);
                if (!come.AsyncWaitHandle.WaitOne(Wait)) return new Outcome { Refused = true };
                pipe.EndWaitForConnection(come);
                Outcome o = new Outcome();
                bool end = false;
                try
                {
                    StreamWriter w = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true };
                    StreamReader r = new StreamReader(pipe, new UTF8Encoding(false));
                    w.Write(text + ".\n");
                    for (string line = r.ReadLine(); line != null; line = r.ReadLine())
                    {
                        string[] f = line.Split('\t');
                        if (f[0] == "say") say(f[1]);
                        if (f[0] == "left") o.Left.Add(f[1]);
                        if (f[0] == "later") o.Later.Add(f[1]);
                        if (f[0] == "end") { int.TryParse(f[1], out o.Done); long.TryParse(f[2], out o.Freed); end = true; break; }
                    }
                }
                catch (IOException) { }
                if (!end) foreach (Trace t in plan.Traces.Where(t => t.Admin)) o.Left.Add(t.Say());
                if (p != null) p.Dispose();
                return o;
            }
        }

        /// <summary>The other end.</summary>
        public static int Serve(string name, string hash)
        {
            // "Identification": whoever made the pipe learns who we are, and cannot borrow our rights
            using (NamedPipeClientStream pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.None, TokenImpersonationLevel.Identification))
            {
                pipe.Connect(Wait);
                StreamWriter w = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true };
                StreamReader r = new StreamReader(pipe, new UTF8Encoding(false));
                StringBuilder b = new StringBuilder();
                for (string line = r.ReadLine(); line != "."; line = r.ReadLine()) { if (line == null) return 1; b.Append(line + "\n"); }
                if (!string.Equals(Plan.Hash(b.ToString()), hash, StringComparison.OrdinalIgnoreCase)) return 2; // not the list you said yes to
                Plan plan = Plan.Parse(b.ToString());
                L.Greek = plan.Greek;
                Outcome o = Eraser.Run(plan, plan.Base != "" ? Places.Trialing(plan.Base) : Places.Real(), true, s => { try { w.WriteLine("say\t" + s); } catch (IOException) { } });
                foreach (string s in o.Left) w.WriteLine("left\t" + s);
                foreach (string s in o.Later) w.WriteLine("later\t" + s);
                w.WriteLine("end\t" + o.Done + "\t" + o.Freed);
                pipe.WaitForPipeDrain();
                return 0;
            }
        }
    }
}
