// The part that always runs: the engine's thread and the icon next to the clock. The window is opened only when asked for.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using System.Windows.Forms.Integration;
using Microsoft.Win32;

[assembly: AssemblyTitle("Sys-Torming")]
[assembly: AssemblyDescription("Shows what your PC uses in watts, and sets limits for apps")]

namespace SysTorming
{
    sealed class App : ApplicationContext, IHost
    {
        [DllImport("psapi.dll")] static extern bool EmptyWorkingSet(IntPtr h);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", RunName = "Sys-Torming";

        readonly string file;
        readonly Engine engine; // null in the demo
        readonly Func<Snapshot> demo;
        readonly Control ui = new Control(); // only for getting back to the window thread
        readonly ConcurrentQueue<Action> jobs = new ConcurrentQueue<Action>();
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly NotifyIcon tray = new NotifyIcon();
        readonly ToolStripMenuItem open, first, game, quit;
        readonly Thread worker;
        Shell shell;
        Settings demoSettings;
        volatile bool stop, visible, quick; // visible: the window can be seen; quick: it is the one in use
        bool told, testBoot;
        int shownWatts = -1;
        IntPtr drawn;

        public Settings S { get { return engine == null ? demoSettings : engine.S; } }
        public Snapshot Last { get; private set; }
        public IList<Sample> History { get; private set; }
        public IList<Happening> Log { get; private set; }
        public Book Book { get; private set; }
        public Climate Climate { get; private set; }
        public string Label { get; private set; }
        public bool Test { get; private set; }
        public Places Places { get; private set; }
        public bool LooksOnly { get { return Test && Places != null && !Places.Trial; } }

        public App(string file, bool test, Engine e, Func<Snapshot> demo, bool hidden, Places places)
        {
            this.file = file; this.demo = demo; Test = test; engine = e; Places = places;
            Label = test ? (demo != null ? "demo" : L.T("test settings|δοκιμαστικές ρυθμίσεις")) : L.T("beta, by ATLAS-XV|beta, από τον ATLAS-XV");
            History = new List<Sample>(); Log = new List<Happening>();
            if (engine == null) { demoSettings = Demo.Settings(); Book = Demo.Book(); Climate = Demo.Climate(); History = Demo.Past(); Log = Demo.Log(); }
            else
            {
                Book = engine.Book;
                Climate = engine.Climate;
                engine.Say = h => Ui(delegate { Note(h); });
                engine.Learned = w => Ui(delegate { if (!S.RestByUser) { Change(s => s.Rest = w); if (shell != null) shell.Load(); } });
            }
            IntPtr make = ui.Handle;

            ContextMenuStrip menu = new ContextMenuStrip();
            open = (ToolStripMenuItem)menu.Items.Add("", null, delegate { Reveal(); });
            first = (ToolStripMenuItem)menu.Items.Add("");
            game = (ToolStripMenuItem)menu.Items.Add("", null, delegate { if (!S.Welcomed) { Reveal(); return; } Change(s => s.GameMode = !s.GameMode); if (shell != null) shell.Load(); });
            menu.Items.Add(new ToolStripSeparator());
            quit = (ToolStripMenuItem)menu.Items.Add("", null, delegate { Quit(); });
            menu.Opening += delegate { game.Checked = S.GameMode && S.Welcomed; Offer(); };
            first.DropDownItems.Add("-"); // so that it has an arrow
            Words();
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico")) tray.Icon = new Icon(s, SystemInformation.SmallIconSize);
            tray.Text = "Sys-Torming";
            tray.ContextMenuStrip = menu;
            tray.MouseClick += delegate(object o, MouseEventArgs a) { if (a.Button == MouseButtons.Left) Reveal(); };
            tray.BalloonTipClicked += delegate { Reveal(); };
            tray.Visible = true;
            SystemEvents.SessionEnding += Ending;

            worker = new Thread(Work) { IsBackground = true, Name = "engine", Priority = ThreadPriority.AboveNormal }; // it must get its turn when somebody else takes everything
            worker.SetApartmentState(ApartmentState.MTA);
            worker.Start();
            if (!hidden || !S.Welcomed) Reveal(); else Slim();
        }

        /// <summary>Priority without opening the window: the apps you have open.</summary>
        void Offer()
        {
            Snapshot s = Last;
            List<Row> rows = s == null || !S.Welcomed ? new List<Row>() : s.Rows.Where(r => r.MayFirst && (r.Window || r.Game || r.Key == s.Key)).OrderByDescending(r => r.Key == s.Key).ThenByDescending(r => r.Key == s.NextKey).ThenByDescending(r => r.Game).ThenBy(r => r.Name).Take(14).ToList();
            first.Enabled = rows.Count > 0;
            foreach (ToolStripItem old in first.DropDownItems.Cast<ToolStripItem>().ToList()) old.Dispose();
            foreach (Row r in rows)
            {
                string key = r.Key;
                bool has = key == s.Key;
                first.DropDownItems.Add(new ToolStripMenuItem(r.Name.Replace("&", "&&"), null, delegate { Hold(has ? null : key); }) { Checked = has });
            }
            if (rows.Count == 0) first.DropDownItems.Add("-");
        }

        void Words() { first.Text = L.T("Priority|Προτεραιότητα"); open.Text = L.T("Open Sys-Torming|Άνοιγμα Sys-Torming"); game.Text = L.T("Game mode|Λειτουργία παιχνιδιού"); quit.Text = L.T("Quit and lift all limits|Έξοδος και άρση ορίων"); }

        void Ending(object o, SessionEndingEventArgs a) { if (engine != null) engine.Save(); }

        // ---- the engine's own thread
        void Work()
        {
            int wrong = 0;
            while (!stop)
            {
                try
                {
                    Action job;
                    while (jobs.TryDequeue(out job)) job();
                    if (engine == null || S.Welcomed) // before the terms are accepted it does not even look
                    {
                        Snapshot s = engine == null ? demo() : engine.Tick();
                        Ui(delegate { Seen(s); });
                    }
                    wrong = 0;
                }
                catch (Exception ex)
                {
                    if (++wrong == 3) Ui(delegate { Note(new Happening { Kind = Kind.Problem, Title = L.T("Something went wrong|Κάτι πήγε στραβά"), Detail = ex.Message }); });
                    if (wrong == 3) Crash.Write(ex);
                }
                RamState before = Native.Ram();
                for (int left = quick ? 1000 : 2000; left > 0 && !stop && !wake.WaitOne(500); left -= 500) if (engine != null && S.Guard && Rescue.Hurry(Native.Ram(), before)) break;
            }
            if (engine != null) engine.Dispose(); // on this thread: nothing else can be holding a program back at the same time
        }

        void Ui(Action a) { try { ui.BeginInvoke(a); } catch (InvalidOperationException) { } }
        void Post(Action a) { jobs.Enqueue(a); wake.Set(); }

        void Seen(Snapshot s)
        {
            Last = s;
            DateTime now = DateTime.Now;
            if (History.Count == 0 || (now - History[History.Count - 1].At).TotalSeconds >= 8) History.Add(new Sample { At = now, Watts = s.Power.Total });
            while (History.Count > 0 && (now - History[0].At).TotalMinutes > 61) History.RemoveAt(0);
            string text = L.F("{0} now, {1} today|{0} τώρα, {1} σήμερα", Fmt.Watts(s.Power.Total), Fmt.Kwh(s.Today));
            tray.Text = "Sys-Torming: " + text;
            Badge((int)Math.Round(s.Power.Total));
            if (shell != null && visible) shell.Refresh();
        }

        /// <summary>The watts themselves are the icon.</summary>
        void Badge(int watts)
        {
            if (watts == shownWatts) return;
            shownWatts = watts;
            int n = Math.Max(16, SystemInformation.SmallIconSize.Width);
            string t = Math.Min(999, watts).ToString();
            using (Bitmap b = new Bitmap(n, n))
            {
                using (Graphics g = Graphics.FromImage(b))
                using (Font f = new Font("Bahnschrift SemiBold Condensed", n * (t.Length > 2 ? .72f : .94f), FontStyle.Bold, GraphicsUnit.Pixel))
                using (Brush back = new SolidBrush(Color.FromArgb(13, 17, 21)), ink = new SolidBrush(Color.FromArgb(255, 196, 0)))
                using (StringFormat mid = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip })
                {
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    g.FillRectangle(back, 0, 0, n, n);
                    g.DrawString(t, f, ink, new RectangleF(0, n * .04f, n, n), mid);
                }
                IntPtr h = b.GetHicon(), old = drawn;
                tray.Icon = Icon.FromHandle(h);
                drawn = h;
                if (old != IntPtr.Zero) DestroyIcon(old);
            }
        }

        public void Note(Happening h)
        {
            Log.Insert(0, h);
            while (Log.Count > 100) Log.RemoveAt(Log.Count - 1);
            if (shell != null) shell.Happened(h);
            if (h.Loud) tray.ShowBalloonTip(8000, h.Title, h.Detail, ToolTipIcon.Warning);
            else if (h.Tell && S.Notify) tray.ShowBalloonTip(8000, h.Title, h.Detail == "" ? " " : h.Detail, ToolTipIcon.None);
            else if (h.Kind == Kind.Problem && S.Notify && (Last == null || !Last.Gaming)) tray.ShowBalloonTip(4000, h.Title, h.Detail == "" ? " " : h.Detail, ToolTipIcon.None);
        }

        // ---- what the window asks for
        public void Change(Action<Settings> edit)
        {
            Settings s = S.Copy();
            edit(s);
            if (engine == null) demoSettings = s; else engine.S = s;
            Demo.Now = s;
            if (engine == null) { wake.Set(); return; }
            try { s.Save(file); }
            catch (Exception ex) { if (!(ex is IOException || ex is UnauthorizedAccessException)) throw; Note(new Happening { Kind = Kind.Problem, Title = L.T("Settings were not saved|Οι ρυθμίσεις δεν αποθηκεύτηκαν"), Detail = ex.Message }); }
            wake.Set();
        }

        /// <summary>Priority for this program, or null: the end of it. An app is remembered, a game gets it by itself anyway.</summary>
        public void Hold(string key)
        {
            Snapshot s = Last;
            Row r = s == null ? null : s.Rows.FirstOrDefault(x => x.Key == (key ?? s.Key));
            if (key == null && r != null && S.First.ContainsKey(r.Key)) Change(x => x.First.Remove(r.Key));
            if (key != null && r != null && S.Remember && !r.Game) Change(x => x.First[key] = new Known { Name = r.Name, Path = r.Path });
            if (engine == null) { Demo.Hold(key); wake.Set(); } else Post(delegate { engine.Hold(key); });
        }

        public void Free() { if (engine == null) { Demo.FreedAt = DateTime.UtcNow; wake.Set(); } else Post(engine.Free); }

        /// <summary>Once more: may the helper read the processor?</summary>
        public void AskAgain() { if (engine != null) Post(engine.Probe.Again); }

        static string Command { get { return "\"" + Application.ExecutablePath + "\" --tray"; } }
        public bool Boot
        {
            get
            {
                if (Test) return testBoot;
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && (k.GetValue(RunName) as string) == Command;
            }
            set
            {
                if (Test) { testBoot = value; return; }
                try { using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey)) if (value) k.SetValue(RunName, Command); else k.DeleteValue(RunName, false); }
                catch (Exception ex) { if (!(ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException)) throw; Note(new Happening { Kind = Kind.Problem, Title = L.T("Could not change what starts with Windows|Δεν μπόρεσα να αλλάξω τι ξεκινάει με τα Windows"), Detail = ex.Message }); }
            }
        }

        // ---- opening, hiding, leaving
        public void Reveal()
        {
            if (stop) return;
            if (shell == null)
            {
                shell = new Shell(this);
                ElementHost.EnableModelessKeyboardInterop(shell.W);
                Shell mine = shell;
                shell.W.Closed += delegate { if (shell != mine) return; shell = null; visible = quick = false; if (S.Welcomed) Hidden(); else Quit(); }; // nothing runs without a yes to the terms
                Action look = delegate // nobody sees it: nothing is drawn, and the engine looks less often
                {
                    if (shell != mine) return;
                    bool see = mine.W.WindowState != System.Windows.WindowState.Minimized, back = see && !visible;
                    visible = see; quick = see && mine.W.IsActive;
                    if (back) mine.Refresh();
                    if (quick) wake.Set();
                };
                shell.W.StateChanged += delegate { look(); }; shell.W.Activated += delegate { look(); }; shell.W.Deactivated += delegate { look(); };
                visible = quick = true;
                shell.W.Show();
                wake.Set();
            }
            if (shell.W.WindowState == System.Windows.WindowState.Minimized) shell.W.WindowState = System.Windows.WindowState.Normal;
            shell.W.Activate();
        }

        public void Rebuild()
        {
            L.Choose(S.Lang);
            Words();
            Ui(delegate
            {
                Shell old = shell;
                if (old == null) return;
                shell = null;
                Reveal();
                shell.W.Left = old.W.Left; shell.W.Top = old.W.Top; shell.W.Width = old.W.Width; shell.W.Height = old.W.Height;
                ((System.Windows.Controls.RadioButton)shell.W.FindName("TabSet")).IsChecked = true;
                old.W.Close();
            });
        }

        void Hidden()
        {
            if (stop) return;
            if (!told && S.Notify) tray.ShowBalloonTip(5000, L.T("Still working, next to the clock|Συνεχίζω, δίπλα στο ρολόι"), L.T("The number is your watts. To stop: right-click it and choose Quit.|Ο αριθμός είναι τα watt σου. Για τέλος: δεξί κλικ και Έξοδος."), ToolTipIcon.None);
            told = true;
            Slim();
        }

        /// <summary>Practise what we preach: give back what starting up or the window used.</summary>
        void Slim()
        {
            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer { Interval = 2500 };
            t.Tick += delegate
            {
                t.Stop(); t.Dispose();
                if (shell != null) return;
                GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                EmptyWorkingSet(new IntPtr(-1));
            };
            t.Start();
        }

        public void Quit()
        {
            if (stop) return;
            stop = true;
            wake.Set();
            tray.Visible = false;
            SystemEvents.SessionEnding -= Ending;
            Shell s = shell;
            shell = null;
            if (s != null) s.W.Close();
            worker.Join(8000); // it lifts every limit before it ends
            ExitThread();
        }
    }

    /// <summary>If it falls over, the reason stays in a file on this PC. The keeper lifts the limits.</summary>
    static class Crash
    {
        public static string Folder;
        public static void Write(object ex)
        {
            if (Folder == null) return;
            try { Directory.CreateDirectory(Folder); File.WriteAllText(Path.Combine(Folder, "error.txt"), DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "  " + Assembly.GetExecutingAssembly().GetName().Version + "  " + Environment.OSVersion.Version + "\r\n" + ex); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    static class Program
    {
        [DllImport("kernel32.dll")] static extern bool SetDefaultDllDirectories(uint where);
        [DllImport("kernel32.dll")] static extern bool SetProcessMitigationPolicy(int policy, ref uint flags, int size);
        [DllImport("psapi.dll")] static extern bool EmptyWorkingSet(IntPtr h);

        /// <summary>--tray: start hidden. --settings folder: keep everything apart. --only folder: touch no program outside it. --pc folder: a trial PC for the uninstall page. --demo: made-up programs, with --alone as if there were no Ram-Ming.</summary>
        [STAThread]
        static int Main(string[] args)
        {
            SetDefaultDllDirectories(0x800); // before anything else loads: libraries by name come only from Windows' own folder
            uint strict = 1 | 2 | 4; // and no code from another computer, from a file a browser wrote in its sandbox, or before Windows' own
            SetProcessMitigationPolicy(10, ref strict, 4);
            if (args.Length == 1 && args[0] == "--keeper") { Watch(); return 0; }
            if (args.Length == 3 && args[0] == "--remove") return Remove(args[1], args[2]);
            if (args.Length == 2 && args[0] == "--heat") return Heat(args[1]);
            return Start(args);
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static void Watch()
        {
            TextReader pipe = new StreamReader(Console.OpenStandardInput());
            EmptyWorkingSet(new IntPtr(-1));
            Keeper.Run(pipe);
        }

        /// <summary>The short-lived helper that Windows asks you about: it deletes what is installed for everyone, and ends.</summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static int Remove(string pipe, string hash)
        {
            Rules.Own = Path.GetDirectoryName(Application.ExecutablePath);
            try { return Helper.Serve(pipe, hash); }
            catch (IOException) { return 1; }
            catch (TimeoutException) { return 1; }
        }

        /// <summary>The helper that reads the temperature of the processor, after Windows has asked you. It ends together with the Sys-Torming that wants it.</summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static int Heat(string pipe)
        {
            EmptyWorkingSet(new IntPtr(-1));
            try { using (Pawn driver = new Pawn()) return Reader.Serve(pipe, Silicon.Here(), driver, Reader.Every); }
            catch (IOException) { return 1; } // nobody listens any more
            catch (TimeoutException) { return 1; }
        }

        /// <summary>Null when another program uses the name.</summary>
        static EventWaitHandle Signal(string name, out bool first)
        {
            first = false;
            try { return new EventWaitHandle(false, EventResetMode.AutoReset, name, out first); }
            catch (Exception ex) { if (ex is UnauthorizedAccessException || ex is WaitHandleCannotBeOpenedException || ex is IOException) return null; throw; }
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static int Start(string[] args)
        {
            int i = Array.IndexOf(args, "--settings");
            bool demo = args.Contains("--demo"), test = demo || i >= 0, hidden = args.Contains("--tray");
            string folder = i >= 0 && i + 1 < args.Length ? Path.GetFullPath(args[i + 1]) : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sys-Torming"), file = Path.Combine(folder, "settings.txt");
            Settings s = Settings.Load(file);
            L.Choose(args.Contains("--en") ? "en" : args.Contains("--el") ? "el" : s.Lang);
            if (Launch.TooPowerful(Native.ElevationType()))
            {
                if (!hidden) MessageBox.Show(L.T("Sys-Torming does not run as administrator, because its daily work does not need those rights.\n\nPlease start it normally.|Το Sys-Torming δεν τρέχει ως διαχειριστής, γιατί η καθημερινή του δουλειά δεν χρειάζεται τέτοια δικαιώματα.\n\nΆνοιξέ το κανονικά."), "Sys-Torming");
                return 1;
            }
            string name = "Local\\Sys-Torming" + (test ? "-test" : "");
            bool first, any;
            using (EventWaitHandle show = Signal(name, out first))
            using (EventWaitHandle leave = Signal(name + "-quit", out any))
            {
                if (show == null) { if (!hidden) MessageBox.Show(L.T("Another program uses the name of Sys-Torming.|Κάποιο άλλο πρόγραμμα χρησιμοποιεί το όνομα του Sys-Torming."), "Sys-Torming"); return 1; }
                if (!first) { if (!hidden) show.Set(); return 0; } // already running: just show it
                Crash.Folder = demo ? null : folder;
                AppDomain.CurrentDomain.UnhandledException += (o, a) => Crash.Write(a.ExceptionObject);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Rules.Own = Path.GetDirectoryName(Application.ExecutablePath);
                Keeper.Program = Application.ExecutablePath;
                Demo.Alone = args.Contains("--alone"); // without Ram-Ming
                int only = Array.IndexOf(args, "--only"), pc = test ? Array.IndexOf(args, "--pc") : -1;
                if (only >= 0 && only + 1 < args.Length) Rules.Only = Path.GetFullPath(args[only + 1]).TrimEnd('\\') + "\\";
                App app = new App(file, test, demo ? null : new Engine(folder, s), demo ? Demo.Next : (Func<Snapshot>)null, hidden, demo ? null : pc >= 0 && pc + 1 < args.Length ? Places.Trialing(args[pc + 1]) : Places.Real());
                Control ui = new Control();
                IntPtr make = ui.Handle;
                RegisteredWaitHandle w = ThreadPool.RegisterWaitForSingleObject(show, delegate { try { ui.BeginInvoke((Action)app.Reveal); } catch (InvalidOperationException) { } }, null, -1, false);
                RegisteredWaitHandle q = leave == null ? null : ThreadPool.RegisterWaitForSingleObject(leave, delegate { try { ui.BeginInvoke((Action)app.Quit); } catch (InvalidOperationException) { } }, null, -1, true);
                Application.Run(app);
                w.Unregister(null);
                if (q != null) q.Unregister(null);
            }
            return 0;
        }
    }
}
