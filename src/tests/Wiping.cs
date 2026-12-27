// The tests for deleting programs and for what is done before the PC hangs. Only on made-up programs, in a folder and a registry key of their own.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using Microsoft.Win32;
using SysTorming;
using Trace = SysTorming.Trace;

static partial class Tests
{
    static void Guarding()
    {
        Console.WriteLine("What is never deleted, whatever a list says");
        Places at = Places.Real();
        string user = at.User, pf = at.Programs[0], x86 = at.Programs[1], win = at.Windows;
        string[] no =
        {
            "", " ", "C:", @"C:\", @"C:\*", win, win + @"\System32", win + @"\Temp\x", win.ToUpperInvariant() + "\\", pf, x86, pf + "\\", pf + @"\Common Files", pf + @"\Common Files\Microsoft Shared", pf + @"\Common Files\Microsoft Shared\x", pf + @"\WindowsApps", pf + @"\WindowsApps\x", pf + @"\Windows Defender\x", x86 + @"\Microsoft", x86 + @"\Microsoft\EdgeWebView\Application", pf + @"\dotnet",
            user, Path.GetDirectoryName(user), Path.Combine(user, "AppData"), at.Local, at.Roaming, at.LocalLow, at.Common, at.Temp, at.Local + @"\Programs", at.Local + @"\Packages", at.Local + @"\Packages\x", at.Local + @"\Microsoft", at.Local + @"\Microsoft\Windows", at.Roaming + @"\Microsoft\Windows\Start Menu", at.Common + @"\Microsoft\x", at.Common + @"\Package Cache\x", at.Local + @"\Sys-Torming", at.Local + @"\Programs\Sys-Torming",
            user + @"\Documents", user + @"\Documents\My project", user + @"\Desktop\x", user + @"\Downloads", user + @"\Pictures\x", @"C:\Users\Public", @"C:\Users\Public\Documents\x", pf + @"\Foo\..\..\Windows", pf + @"\Foo\..", pf + @"\Foo*", @"Foo\Bar", @"\\server\share\Foo", @"C:Foo", "C:/Windows", @"C:\$Recycle.Bin", @"C:\Recovery", @"D:\SteamLibrary\steamapps", @"D:\SteamLibrary\steamapps\common", @"C:\Games", pf + @"\Epic Games", @"C:\XboxGames"
        };
        foreach (string f in no) if (Guard.Folder(f, at) == null) Ok(false, "folder refused: " + f);
        Ok(no.All(f => Guard.Folder(f, at) != null), no.Length + " folders that must stay are refused");
        string[] yes = { pf + @"\Foo", pf + @"\Foo\Bar", x86 + @"\Microsoft\Copilot", at.Local + @"\Foo", at.Local + @"\Programs\Foo", at.Roaming + @"\Foo", at.Common + @"\Foo", @"C:\Games\Foo", user + @"\.foo", @"D:\SteamLibrary\steamapps\common\Foo" };
        foreach (string f in yes) if (Guard.Folder(f, at) != null) Ok(false, "folder allowed: " + f);
        Ok(yes.All(f => Guard.Folder(f, at) == null), "folders of programs are not");
        Ok(Guard.Folder(@"C:\PROGRA~1", at) != null && Guard.Folder(@"C:\PROGRA~1\WINDOW~1", at) != null, "short names do not get around it");

        string[] nokey =
        {
            "", "HKCU", @"HKCU\Software", @"HKCU\Software\Microsoft", @"HKCU\Software\microsoft\Windows", @"HKCU\Software\Microsoft\Windows\CurrentVersion\Run", @"HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall", @"HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\", @"HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\a\b", @"HKCU\Software\Classes", @"HKCU\Software\Classes\.txt", @"HKCU\Software\Classes\CLSID", @"HKCU\Software\Classes\exefile",
            @"HKCU\Software\Classes\*", @"HKCU\Software\Classes\*\shell", @"HKCU\Software\Classes\Directory\shell", @"HKCU\Software\Classes\Local Settings", @"HKCU\Software\Classes\Foo\shell", @"HKLM64\Software\Policies", @"HKLM64\Software\Policies\Foo", @"HKLM64\Software\Google", @"HKLM64\Software\NVIDIA Corporation\x", @"HKLM64\System\CurrentControlSet\Services\Foo", @"HKLM64\Software\\Foo", @"HKCU\Foo", @"HKU\Software\Foo", @"HKCU\Environment"
        };
        foreach (string k in nokey) if (Guard.Key(k, at) == null) Ok(false, "key refused: " + k);
        Ok(nokey.All(k => Guard.Key(k, at) != null), nokey.Length + " registry keys that must stay are refused");
        string[] yeskey = { @"HKCU\Software\Foo", @"HKLM32\Software\Foo\Bar", @"HKLM64\Software\Microsoft\Windows\CurrentVersion\Uninstall\Foo", @"HKLM64\Software\Microsoft\Windows\CurrentVersion\App Paths\foo.exe", @"HKLM64\Software\Google\Chrome", @"HKCU\Software\Classes\foo", @"HKCU\Software\Classes\CLSID\{1}", @"HKLM64\Software\Classes\*\shell\Foo", @"HKLM64\Software\Classes\Directory\Background\shell\Foo" };
        foreach (string k in yeskey) if (Guard.Key(k, at) != null) Ok(false, "key allowed: " + k);
        Ok(yeskey.All(k => Guard.Key(k, at) == null), "keys of programs are not");

        Func<Sort, string, string, bool> may = (sort, where, name) => Guard.Why(new Trace { Sort = sort, Where = where, Name = name }, at) == null;
        Ok(!may(Sort.File, user + @"\Desktop\letter.docx", "") && !may(Sort.File, user + @"\Documents\x.lnk", "") && may(Sort.File, user + @"\Desktop\Foo.lnk", ""), "of single files only shortcuts, and only on the desktop and in the menus");
        Ok(!may(Sort.Value, @"HKCU\Software\Microsoft\Windows\CurrentVersion\Policies", "x") && !may(Sort.Value, @"HKCU\Software\Microsoft\Windows\CurrentVersion\Run", "") && may(Sort.Value, @"HKCU\Software\Microsoft\Windows\CurrentVersion\Run", "Foo"), "values only in the known lists");
        Ok(!may(Sort.Path, at.MachineEnv, win + @"\System32") && !may(Sort.Path, at.MachineEnv, @"%SystemRoot%\system32") && may(Sort.Path, at.UserEnv, @"C:\Foo\bin"), "the search path keeps Windows");
        Ok(!may(Sort.Service, at.Services + @"\Foo", "Bar") && !may(Sort.Service, at.Services, "") && may(Sort.Service, at.Services + @"\Foo", "Foo"), "a service is named the same twice");
        Ok(!may(Sort.Task, @"\Microsoft\Windows\x", "") && !may(Sort.Rule, win + @"\System32\svchost.exe", "") && !may(Sort.Package, "x' ; calc", "") && may(Sort.Package, "Foo.Bar_1.2.3.4_x64__8wekyb3d8bbwe", ""), "no task or firewall rule of Windows, and no command inside the name of a package");
        Ok(!may(Sort.Folder, pf + "\\Foo\n", "") && !may(Sort.Key, "HKCU\\Software\\Foo\t", ""), "no hidden characters");
        Plan p = new Plan { Name = "A\tb", Own = "\"C:\\x y\\u.exe\" /S", OwnAdmin = true, Greek = true }, q;
        p.Roots.Add(pf + @"\Foo"); p.Traces.Add(new Trace { Sort = Sort.Value, Where = @"HKCU\Software\X", Name = "a=b", Admin = true, Data = true });
        q = Plan.Parse(p.ToText());
        Ok(q.Name == "A b" && q.Own == p.Own && q.OwnAdmin && q.Greek && q.Roots[0] == p.Roots[0] && q.Traces[0].Sort == Sort.Value && q.Traces[0].Name == "a=b" && q.Traces[0].Admin && q.Traces[0].Data && q.ToText() == p.ToText(), "the list arrives at the helper as it was");
    }

    static void Naming()
    {
        Console.WriteLine("Whose it is");
        Ok(Words.Clean("RiffMaster 1.0.0") == "RiffMaster" && Words.Clean("WinRAR 7.13 (64-bit)") == "WinRAR" && Words.Clean("Foo (x64) version 5.5.1") == "Foo", "a name without its version");
        Ok(Words.Maker("Valve Corporation") == "valve" && Words.Maker("Foo, Inc.") == "foo" && Words.Maker("win.rar GmbH") == "winrar", "a maker without its legal form");
        Ok(!Words.Tells("microsoft") && !Words.Tells("update") && !Words.Tells("64") && Words.Tells("discord"), "common words say nothing");
        Ok(Words.Part("Application") && Words.Part("app-1.0.9") && Words.Part("1.2.3") && Words.Part("bin") && !Words.Part("Discord"), "parts of a program");
        string e, a;
        Ok(Words.Split("\"C:\\a b\\u.exe\" /x \"y\"", out e, out a) && e == @"C:\a b\u.exe" && a == "/x \"y\"", "a command with quotes");
        Ok(Words.Split(@"C:\Program Files\No Such\un.exe /S", out e, out a) && e == @"C:\Program Files\No Such\un.exe" && a == "/S", "and one without");
        Ok(Words.Split("MsiExec.exe /X{1}", out e, out a) && e == "MsiExec.exe" && a == "/X{1}" && !Words.Split("", out e, out a) && !Words.Split("\"abc", out e, out a), "and others");
    }

    // ---------------------------------------------------------------- a made-up PC
    static void Touch(string file, string text = "x") { Directory.CreateDirectory(Path.GetDirectoryName(file)); File.WriteAllText(file, text); }
    static void Put(string path, string name, object v) { using (RegistryKey k = Registry.CurrentUser.CreateSubKey(path.Substring(5))) k.SetValue(name, v); }

    /// <summary>Nobody may touch it, not even you.</summary>
    static void Forbid(string path)
    {
        FileSystemAccessRule rule = new FileSystemAccessRule(new SecurityIdentifier("S-1-1-0"), FileSystemRights.FullControl, AccessControlType.Deny);
        if (Directory.Exists(path)) { DirectorySecurity s = Directory.GetAccessControl(path); s.AddAccessRule(rule); Directory.SetAccessControl(path, s); }
        else { FileSecurity s = File.GetAccessControl(path); s.AddAccessRule(rule); File.SetAccessControl(path, s); }
    }
    static void Shell(string args) { using (Process p = Process.Start(new ProcessStartInfo("cmd.exe", "/c " + args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })) { p.StandardOutput.ReadToEnd(); p.WaitForExit(); } }
    static Process Open(string exe, string args) { return Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true }); }

    /// <summary>A PC of its own in a folder, with a program that resists and one next to it that must stay as it is.</summary>
    static void Wipe()
    {
        Console.WriteLine("Deleting a program that resists");
        string pc = Path.Combine(Here, "pc-" + Process.GetCurrentProcess().Id), cv = @"\Microsoft\Windows\CurrentVersion\", un = cv + @"Uninstall\";
        Places at = Places.Trialing(pc);
        string pf = at.Programs[0], home = pf + @"\Acme\Stubborn", next = pf + @"\Acme\Neighbour", exe = home + @"\Stubborn.exe", far = pc + @"\Precious", all = at.MachineSoft[0], mine = at.UserSoft, start = @"Explorer\StartupApproved\Run";
        Reg.Delete(Places.TrialKeys);
        try
        {
            foreach (string d in new[] { at.Windows, at.Menus[0], at.Desks[0], at.Mine[0], home, next }) Directory.CreateDirectory(d);
            foreach (string f in new[] { exe, home + @"\Stubborn helper.exe", home + @"\remove.exe", next + @"\Neighbour.exe", next + @"\remove.exe" }) File.Copy(Fake, f);
            Touch(home + @"\data\readonly.txt"); File.SetAttributes(home + @"\data\readonly.txt", FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System);
            Touch(home + @"\data\forbidden.txt"); Touch(home + @"\closed\inside\x.txt"); Forbid(home + @"\data\forbidden.txt"); Forbid(home + @"\closed\inside"); Forbid(home + @"\closed");
            Touch(far + @"\letter.txt"); Shell("mklink /J \"" + home + "\\link\" \"" + far + "\"");
            string deep = home + @"\deep"; for (int i = 0; i < 3; i++) deep += "\\" + new string((char)(97 + i), 60);
            Shell("mkdir \"\\\\?\\" + deep + "\"");
            Touch(at.Roaming + @"\Stubborn\settings.txt", new string('x', 3000000)); Touch(at.Local + @"\Acme\Stubborn\cache.bin"); Touch(at.Common + @"\Stubborn\log.txt"); Touch(at.User + @"\.stubborn\x");
            Touch(at.Local + @"\Acme\Neighbour\cache.bin"); Touch(at.Roaming + @"\Neighbour\x"); Touch(at.Mine[0] + @"\Stubborn\my letter.txt"); Touch(at.Windows + @"\Stubborn\x");
            foreach (string l in new[] { at.Menus[0] + @"\Programs\Acme\Stubborn.lnk", at.Desks[0] + @"\Any name.lnk" }) { Directory.CreateDirectory(Path.GetDirectoryName(l)); Shortcut.Write(l, exe, "x"); }
            Shortcut.Write(at.Desks[0] + @"\Neighbour.lnk", next + @"\Neighbour.exe", "x");

            // its own uninstaller never ends, and does nothing
            string its = all + un + "Stubborn", other = all + un + "Neighbour";
            Put(its, "DisplayName", "Stubborn 3.1"); Put(its, "Publisher", "Acme Inc."); Put(its, "DisplayIcon", exe + ",0"); Put(its, "UninstallString", "\"" + home + "\\remove.exe\""); Put(its, "QuietUninstallString", "\"" + home + "\\remove.exe\" idle");
            Put(other, "DisplayName", "Neighbour"); Put(other, "Publisher", "Acme Inc."); Put(other, "UninstallString", "\"" + next + "\\remove.exe\"");
            Put(all + un + "Needed", "DisplayName", "Microsoft Visual C++ 2022 Redistributable"); Put(all + un + "Needed", "Publisher", "Microsoft Corporation"); Put(all + un + "Hidden", "DisplayName", "Part"); Put(all + un + "Hidden", "SystemComponent", 1);
            Put(all + un + "Shield", "DisplayName", "Shield"); Put(all + un + "Shield", "Publisher", "Malwarebytes");
            Directory.CreateDirectory(pf + @"\Disk tool"); Put(all + un + "Disk tool", "DisplayName", "Disk tool"); Put(all + un + "Disk tool", "UninstallString", "\"" + pf + "\\Disk tool\\remove.exe\""); Put(at.Services + @"\disk", "ImagePath", @"\??\" + pf + @"\Disk tool\disk.sys"); Put(at.Services + @"\disk", "Type", 1);
            Put(mine + @"\Stubborn", "x", 1); Put(mine + @"\Acme\Stubborn\deeper", "x", 1); Put(mine + @"\Acme\Neighbour", "x", 1); Put(all + @"\Neighbour", "x", 1);
            Put(mine + cv + "Run", "Stubborn starts", "\"" + exe + "\" hydra"); Put(mine + cv + "Run", "Neighbour", next + @"\Neighbour.exe"); Put(mine + cv + start, "Stubborn starts", 2); Put(mine + cv + start, "Neighbour", 2);
            Put(all + cv + @"App Paths\stubborn.exe", "", exe); Put(all + @"\Classes\stubborn\shell\open\command", "", "\"" + exe + "\" \"%1\""); Put(all + @"\Classes\CLSID\{0F}\InprocServer32", "", home + @"\menu.dll"); Put(all + @"\Classes\*\shellex\ContextMenuHandlers\Stubborn", "", "{0F}"); Put(all + @"\Classes\*\shell\neighbour\command", "", next + @"\Neighbour.exe");
            Put(at.Services + @"\StubbornSvc", "ImagePath", "\"" + exe + "\" service"); Put(at.Services + @"\StubbornSvc", "Type", 16); Put(at.Services + @"\Neighbour", "ImagePath", next + @"\Neighbour.exe"); Put(at.Services + @"\Neighbour", "Type", 16);
            Put(at.UserEnv, "Path", @"C:\Tools;" + home + @"\bin;" + next + @"\bin");

            List<Installed> list = Installs.All(at);
            Installed p = list.First(x => x.Name == "Stubborn 3.1");
            Func<string, Way> way = n => list.First(x => x.Name.StartsWith(n)).Way;
            Ok(list.Count == 5 && p.Way == Way.Full && way("Neighbour") == Way.Full && way("Microsoft") == Way.Never && way("Shield") == Way.Own && way("Disk tool") == Way.Own, "the list: what may go, what others need, and what only its own uninstaller may take (security, drivers)");
            List<Trace> t = Traces.Find(p, list, at);
            Ok(!t.Any(x => (x.Where + x.Name).IndexOf("Neighbour", StringComparison.OrdinalIgnoreCase) >= 0) && !t.Any(x => x.Where.StartsWith(at.Mine[0]) || x.Where.StartsWith(at.Windows) || x.Where.Contains("Precious")), "nothing of the program next to it, of your documents or of Windows is on the list");
            Func<Sort, int> count = k => t.Count(x => x.Sort == k);
            Ok(count(Sort.Folder) == 5 && count(Sort.File) == 2 && count(Sort.Service) == 1 && count(Sort.Path) == 1 && count(Sort.Value) == 2 && count(Sort.Key) == 7, string.Format("everything of it is: {0} folders, {1} shortcuts, {2} service, {3} search path, {4} values, {5} keys", count(Sort.Folder), count(Sort.File), count(Sort.Service), count(Sort.Path), count(Sort.Value), count(Sort.Key)));
            Trace saved = t.FirstOrDefault(x => x.Where == at.Roaming + @"\Stubborn");
            Ok(saved != null && saved.Size == 3000000 && saved.Data && !t.First(x => x.Where == home).Data, "with sizes, and what it saved apart from the program");

            Plan plan = Plan.For(p, t, at);
            Ok(plan.NeedsAdmin && plan.Own.EndsWith("remove.exe\" idle"), "installed for everyone: through the helper, its own uninstaller first");
            string pipe = "Sys-Torming-test-" + Guid.NewGuid().ToString("N");
            using (NamedPipeServerStream s = new NamedPipeServerStream(pipe, PipeDirection.InOut))
            using (Process h = Open(Me, "--remove " + pipe + " " + Plan.Hash(plan.ToText())))
            {
                s.WaitForConnection();
                byte[] changed = System.Text.Encoding.UTF8.GetBytes(plan.ToText().Replace("Stubborn", "Neighbour") + ".\n");
                s.Write(changed, 0, changed.Length);
                Ok(h.WaitForExit(10000) && h.ExitCode == 2 && Directory.Exists(next) && Directory.Exists(home), "a list that was changed on the way is not carried out");
            }

            using (Open(exe, "hydra")) Thread.Sleep(1200);
            Func<int> alive = () => Process.GetProcesses().Count(x => Native.PathOf(x.Id).StartsWith(home, StringComparison.OrdinalIgnoreCase));
            int before = alive();
            Ok(before >= 2, "it runs, and its two halves start each other again: " + before);
            Outcome o;
            Stopwatch w = Stopwatch.StartNew();
            using (new FileStream(home + @"\data\open.txt", FileMode.Create, FileAccess.Write, FileShare.Read)) o = Helper.Go(plan, at, Me, s => Console.WriteLine("        " + s)); // held by a program that is not part of it: this one
            Ok(alive() == 0, "it is closed and stays closed");
            foreach (string x in o.Left) Console.WriteLine("        left: " + x);
            Ok(o.Left.Count == 2 && o.Left.Any(x => x.EndsWith("Stubborn")) && File.Exists(home + @"\data\open.txt") && Reg.Has(p.Entry), string.Format("a file that another program holds open stays and is reported, and the program stays on the list ({0:0} s)", w.Elapsed.TotalSeconds));
            list = Installs.All(at); p = list.First(x => x.Name == "Stubborn 3.1");
            o = Helper.Go(Plan.For(p, Traces.Find(p, list, at), at), at, Me, s => { });
            foreach (string x in o.Left) Console.WriteLine("        left: " + x);
            Ok(o.Left.Count == 0 && o.Later.Count == 0 && !Directory.Exists(home) && !Reg.Has(its), "the second time all of it is gone: its forbidden, hidden, read-only, linked and very long files too");
            string[] files = Directory.GetFileSystemEntries(pc, "*", SearchOption.AllDirectories).Where(x => x.Substring(pc.Length).IndexOf("stubborn", StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
            Ok(files.Length == 4 && files.All(x => x.StartsWith(at.Mine[0]) || x.StartsWith(at.Windows)), "nothing with its name is left, but in your documents and in Windows: " + files.Length);
            Ok(File.Exists(far + @"\letter.txt"), "what a link inside it led to is untouched");
            Ok(File.Exists(next + @"\Neighbour.exe") && File.Exists(at.Local + @"\Acme\Neighbour\cache.bin") && File.Exists(at.Roaming + @"\Neighbour\x") && File.Exists(at.Desks[0] + @"\Neighbour.lnk"), "the program next to it has all its files");
            Ok(Reg.Has(mine + @"\Acme\Neighbour") && Reg.Has(all + @"\Neighbour") && Reg.Has(at.Services + @"\Neighbour") && Reg.Has(all + @"\Classes\*\shell\neighbour") && Reg.Values(mine + cv + "Run").Single() == "Neighbour" && Reg.Values(mine + cv + start).Single() == "Neighbour" && Reg.Has(other), "and all its registry entries");
            Ok(!Directory.Exists(at.Menus[0] + @"\Programs\Acme") && Directory.Exists(at.Menus[0] + @"\Programs") && !Reg.Has(all + @"\Classes\stubborn") && !Reg.Has(all + @"\Classes\CLSID\{0F}") && !Reg.Has(at.Services + @"\StubbornSvc") && Reg.Text(at.UserEnv, "Path") == @"C:\Tools;" + next + @"\bin", "menu folder, file type, menu entry, service and search path are clean");
        }
        finally
        {
            foreach (Process x in Process.GetProcesses()) if (Native.PathOf(x.Id).StartsWith(pc + "\\", StringComparison.OrdinalIgnoreCase)) try { x.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
            Thread.Sleep(300);
            Reg.Delete(@"HKCU\Software\Sys-Torming-test");
            if (Directory.Exists(home + @"\closed")) { Shell("icacls \"" + home + "\" /reset /T /C /Q"); }
            if (Directory.Exists(home + @"\link")) Directory.Delete(home + @"\link");
            Shell("rmdir /s /q \"\\\\?\\" + pc + "\"");
            if (Directory.Exists(pc)) Console.WriteLine("        not cleaned up: " + pc);
        }
    }

    // ---------------------------------------------------------------- a program that would hang the PC
    sealed class Story // eight GB of RAM and a page file, second by second
    {
        public readonly Rescue R = new Rescue();
        public readonly Dictionary<string, AppGroup> Apps = new Dictionary<string, AppGroup>();
        public readonly List<string> Said = new List<string>();
        public double Free = 3000, Promise = 6000, Busy = .2; // MB
        public string First;
        DateTime now = new DateTime(2026, 1, 1);
        public AppGroup Add(string key, int mb, bool game = false, string locked = null) { AppGroup g = G(key, game, locked); g.Procs[0].Want = (long)mb << 20; return Apps[key] = g; }

        /// <summary>So many seconds, in each of which this program takes so much more.</summary>
        public Story Go(int seconds, string who = null, double mb = 0)
        {
            for (int i = 0; i < seconds; i++)
            {
                now = now.AddSeconds(1);
                if (who != null && Apps.ContainsKey(who)) { Apps[who].Procs.Last().Want += (long)(mb * 1048576); Free = Math.Max(20, Free - mb); Promise -= mb; }
                Rescue.Order o = R.Step(Apps.Values.ToList(), new RamState { Total = 8000L << 20, Available = (long)(Free * 1048576), CommitTotal = 14000L << 20, CommitFree = (long)(Promise * 1048576) }, Busy, First, now);
                if (o.Brake != null) Said.Add("brake " + o.Brake.Key);
                if (o.Warn != null) Said.Add("warn " + o.Warn.Key);
                if (o.Close == null) continue;
                Said.Add((o.Piece != null ? "piece " : "close ") + o.Close.Key + " at " + (int)Promise);
                double back = (o.Piece != null ? o.Piece.Want : o.Close.Procs.Sum(p => p.Want)) / 1048576.0;
                Free += back; Promise += back;
                if (o.Piece != null) o.Close.Procs.Remove(o.Piece); else Apps.Remove(o.Close.Key);
            }
            return this;
        }
        public string All { get { return string.Join(", ", Said); } }
    }

    static Story Tale() { Story s = new Story(); s.Add("windows", 1500, false, "x"); s.Add("browser", 1800); s.Add("leak", 300); s.Add("game", 2500, true); s.Add("vpn", 100, false, "Security"); return s.Go(50); }

    static void Saving()
    {
        Console.WriteLine("Before the PC hangs");
        Wish w;
        Story s = Tale().Go(8, "leak", 150);
        Ok(s.All == "", "a program that takes much while there is room: nothing " + s.All);
        s = Tale(); s.Free = 100; s.Promise = 300; s.Go(60);
        Ok(s.All == "", "full, but nobody takes more: nothing is touched " + s.All);
        s = Tale().Go(60, "leak", 150);
        Ok(s.Said.Count == 2 && s.Said[0] == "brake leak" && s.Said[1].StartsWith("close leak at ") && s.Apps.Count == 4, "a leak: first the brake, then it is closed, and nothing else: " + s.All);
        Ok(s.Said.Count == 2 && int.Parse(s.Said[1].Split(' ').Last()) > 0, "in time");
        s = Tale().Go(40, "leak", 1100);
        Ok(s.Said.Any(x => x.StartsWith("close leak")) && s.Apps.Count == 4 && int.Parse(s.Said.Last().Split(' ').Last()) > 0, "a very fast one, also in time: " + s.All);
        s = Tale(); s.Free = 500; s.Go(8, "browser", 45); s.Go(30);
        Ok(s.All == "brake browser" && s.R.Key == null, "full, and a program takes a little more and stops: a brake for a moment, and it stays open: " + s.All);
        s = Tale().Go(20, "leak", 140); w = s.R.Ease(s.Apps["leak"], new Wish()); Ok(w.Behind && w.Cpu == Rescue.BrakeCpu && w.Ram >= Limit.MinRam, "the brake: less processor, and no more RAM than it has"); bool on = s.R.Key == "leak"; s.Go(5); s.Free = 2500; s.Go(15);
        Ok(on && s.All == "brake leak" && s.R.Key == null && s.Apps.Count == 5, "it stops by itself after the brake: not closed, and free again: " + s.All);
        s = Tale().Go(60, "windows", 150);
        Ok(!s.Said.Any(x => x.Contains("windows")) && s.Apps.Count == 5, "Windows itself is never closed " + s.All);
        s = Tale().Go(60, "vpn", 150);
        Ok(s.All == "warn vpn" && s.Apps.Count == 5, "security programs: only a word to you, once: " + s.All);
        s = Tale().Go(60, "game", 150);
        Ok(s.Said.Count == 2 && s.Said[0] == "warn game" && s.Said[1].StartsWith("close game"), "a game: a word first, never the brake, closed only when all would go down: " + s.All);
        Rules.Only = @"C:\x\"; s = Tale().Go(60, "game", 150); Rules.Only = null;
        Ok(s.Apps.Count == 5, "and in a trial not at all");
        s = Tale(); AppGroup b = s.Apps["browser"]; b.Procs.Add(new Proc { Pid = 77, Parent = b.Procs[0].Pid, Want = 100 << 20 }); s.Go(28, "browser", 150);
        Ok(s.Said.Any(x => x.StartsWith("piece browser")) && s.Apps.ContainsKey("browser") && b.Procs.Count == 1, "one tab of a browser: only that tab: " + s.All);
        s = Tale(); s.Free = 900; s.Promise = 2500; s.Add("new", 700); s.Free -= 300; s.Promise -= 700; s.Go(30);
        Ok(s.All == "", "a big program that you open: nothing " + s.All);

        s = Tale(); s.Busy = 1; s.Apps["leak"].Procs[0].CpuShare = .9; s.Go(7); on = s.R.Key == null; s.Go(3);
        w = s.R.Ease(s.Apps["leak"], new Wish());
        Ok(on && s.R.Key == "leak" && !s.R.ForRam && w.Behind && w.Cpu == 0 && w.Holds && s.Said.Count == 0, "a full processor: after a while the others go before it, and it is never closed for that");
        Ok(!s.R.Ease(s.Apps["browser"], new Wish()).Any, "the others are not touched");
        s.Apps["leak"].Front = true; s.Go(1);
        Ok(s.R.Key == null, "it is let go when you use it");
        s.Go(20); Ok(s.R.Key == null, "what you use is not put behind");
        s = Tale(); s.Busy = 1; s.First = "leak"; s.Apps["leak"].Procs[0].CpuShare = .9; s.Go(20); Ok(s.R.Key == null, "nor what has priority");
        RamState full = new RamState { Total = 8000, Available = 500, CommitTotal = 14000, CommitFree = 6000 }, more = full; more.Available = 440;
        Ok(Rescue.Hurry(more, full) && !Rescue.Hurry(full, full) && !Rescue.Hurry(new RamState { Total = 8000, Available = 4000, CommitTotal = 14000, CommitFree = 6000 }, new RamState { Total = 8000, Available = 5000, CommitTotal = 14000, CommitFree = 6000 }), "it looks again at once only while memory runs out");
        Settings t = new Settings { Guard = false };
        string f = Path.Combine(Path.GetTempPath(), "sys-torming-test-" + Guid.NewGuid().ToString("N"), "settings.txt"); t.Save(f);
        Ok(new Settings().Guard && !Settings.Load(f).Guard, "on unless you switch it off");
        Directory.Delete(Path.GetDirectoryName(f), true);
    }

    /// <summary>The whole engine, on a real program that keeps taking memory. How full the PC is, is only said: it is never really filled.</summary>
    static void Hog()
    {
        Console.WriteLine("A program that fills the memory, for real");
        string folder = Path.Combine(Here, "hog-" + Process.GetCurrentProcess().Id), a = folder + @"\Leak", b = folder + @"\Quiet";
        Directory.CreateDirectory(a); Directory.CreateDirectory(b);
        File.Copy(Fake, a + @"\Leak.exe"); File.Copy(Fake, b + @"\Quiet.exe");
        Rules.Only = folder + "\\"; // no other program on this PC can be meant
        List<Happening> said = new List<Happening>();
        using (Engine e = new Engine(folder + @"\settings", new Settings { Welcomed = true, GameMode = false, FreeRam = false }))
        {
            e.Say = said.Add;
            double left = .5; // of what Windows can promise
            e.Memory = () => new RamState { Total = 4L << 30, Available = (long)((4L << 30) * Math.Min(1, left * 2)), CommitTotal = 8L << 30, CommitFree = (long)((8L << 30) * left) };
            using (Process quiet = Open(b + @"\Quiet.exe", "ram 60"))
            {
                e.Tick(); Thread.Sleep(500); e.Tick();
                using (Process leak = Open(a + @"\Leak.exe", "grow 420 60"))
                {
                    Stopwatch w = Stopwatch.StartNew();
                    string status = null;
                    while (!leak.HasExited && w.Elapsed.TotalSeconds < 25)
                    {
                        Thread.Sleep(500);
                        left = Math.Max(.02, .5 - w.Elapsed.TotalSeconds * .06);
                        Snapshot s = e.Tick();
                        if (status == null && said.Any(h => h.Kind == Kind.Held)) { Row r = s.Rows.FirstOrDefault(x => x.Path.EndsWith("Leak.exe")); status = r == null ? "" : r.Status; }
                    }
                    foreach (Happening h in said) Console.WriteLine("        " + h.Title + " | " + h.Detail);
                    Ok((status ?? "").StartsWith("Braked"), "first it is braked, and the window says so: " + status);
                    Ok(leak.HasExited && leak.ExitCode == 1, string.Format("then it is closed, after {0:0} s", w.Elapsed.TotalSeconds));
                    if (!leak.HasExited) leak.Kill();
                    Ok(!quiet.HasExited && said.Count(h => h.Loud) == 1, "the other one goes on, and you are told once");
                }
                quiet.Kill(); quiet.WaitForExit();
            }
        }
        Rules.Only = null;
        Thread.Sleep(300);
        Directory.Delete(folder, true);
    }
}
