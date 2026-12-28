// The installer: one window, one button. The same file, copied next to the program as Uninstall.exe, removes it again.
using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media.Imaging;

[assembly: AssemblyTitle("Sys-Torming Setup")]
[assembly: AssemblyDescription("Installs or removes Sys-Torming")]

namespace SysTorming
{
    sealed class SetupWindow
    {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int size);

        public readonly Window W;
        readonly Installer to;
        readonly bool remove;
        readonly string self, version, openWith, openHidden;
        bool busy;
        Action yes;

        T Get<T>(string name) where T : class
        {
            T x = W.FindName(name) as T;
            if (x == null) throw new InvalidOperationException("Setup.xaml has no " + name);
            return x;
        }

        static Stream Part(string name) { return Assembly.GetExecutingAssembly().GetManifestResourceStream(name); }
        static string Text(string name) { using (StreamReader r = new StreamReader(Part(name))) return r.ReadToEnd(); }
        static string Version { get { return Assembly.GetExecutingAssembly().GetName().Version.ToString(3); } }
        static string OpenWith(Installer to, string trial) { return trial == null ? "" : "--settings \"" + to.SettingsFolder + "\" "; }

        public SetupWindow(Installer to, bool remove, string self, string trial)
        {
            this.to = to; this.remove = remove; this.self = self;
            openWith = OpenWith(to, trial);
            openHidden = openWith + "--tray";
            version = Version;
            string look = Text("Window.xaml");
            const string from = "<Window.Resources>", until = "</Window.Resources>";
            int a = look.IndexOf(from, StringComparison.Ordinal), b = look.IndexOf(until, StringComparison.Ordinal) + until.Length;
            W = (Window)XamlReader.Parse(Text("Setup.xaml").Replace("<!--styles: the same as in Window.xaml, put here at the start-->", look.Substring(a, b - a)));
            using (Stream s = Part("app.ico"))
                W.Icon = Get<Image>("Logo").Source = BitmapDecoder.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.OrderByDescending(f => f.PixelWidth).First();
            W.SourceInitialized += delegate { int on = 1; DwmSetWindowAttribute(new WindowInteropHelper(W).Handle, 20, ref on, 4); }; // a dark frame
            W.Closing += (o, e) => e.Cancel = busy;
            Get<Button>("Min").Click += delegate { W.WindowState = WindowState.Minimized; };
            Get<Button>("Shut").Click += delegate { W.Close(); };
            Get<Button>("No").Click += delegate { W.Close(); };
            Get<Button>("Yes").Click += delegate { if (yes != null) yes(); };
            Get<TextBlock>("Sub").Text = L.F("by ATLAS-XV, version {0} beta|από τον ATLAS-XV, έκδοση {0} beta", version);
            Ask();
        }

        /// <summary>One page of the window. An empty yes or where is not shown.</summary>
        void Page(string heading, string body, string where, string yesText, Action yes, string noText, bool forget = false)
        {
            Get<TextBlock>("Heading").Text = L.T(heading);
            Get<TextBlock>("Body").Text = L.T(body);
            Get<TextBlock>("Where").Text = where;
            Get<TextBlock>("Where").Visibility = where == "" ? Visibility.Collapsed : Visibility.Visible;
            Get<TextBlock>("YesText").Text = L.T(yesText);
            Get<Button>("Yes").Visibility = yesText == "" ? Visibility.Collapsed : Visibility.Visible;
            Get<TextBlock>("NoText").Text = L.T(noText);
            Get<CheckBox>("Forget").Visibility = forget ? Visibility.Visible : Visibility.Collapsed;
            this.yes = yes;
        }

        const string Cancel = "Cancel|Άκυρο", Close = "Close|Κλείσιμο", Again = "Try again|Ξανά", Wrong = "That did not work|Δεν τα κατάφερα";

        void Ask()
        {
            if (remove)
            {
                Page("Remove Sys-Torming?|Αφαίρεση του Sys-Torming;", "This deletes the program and its entry in the Start menu. If Sys-Torming is running, it stops first and lifts every limit.|Διαγράφεται το πρόγραμμα και η καταχώρισή του στο μενού Έναρξη. Αν το Sys-Torming τρέχει, σταματάει πρώτα και σηκώνει κάθε όριο.", to.Folder, "Remove|Αφαίρεση", Go, "Keep it|Κράτησέ το", true);
                return;
            }
            string old = to.Installed;
            if (old == null) Page("Install Sys-Torming|Εγκατάσταση Sys-Torming", "The next step after Ram-Ming. It shows how much electricity your PC uses, and lets you set how much processor, RAM and internet each app may take. It also deletes apps with all that they leave behind, and steps in when an app is about to freeze the PC.\n\nIt is installed for you only and needs no administrator. It asks for your yes before it does anything.|Το επόμενο βήμα μετά το Ram-Ming. Δείχνει πόσο ρεύμα καίει ο υπολογιστής σου και σου επιτρέπει να ορίζεις πόσο επεξεργαστή, RAM και internet θα παίρνει κάθε εφαρμογή. Διαγράφει επίσης εφαρμογές μαζί με ό,τι αφήνουν πίσω τους, και επεμβαίνει όταν μια εφαρμογή πάει να κολλήσει τον υπολογιστή.\n\nΕγκαθίσταται μόνο για εσένα και δεν χρειάζεται διαχειριστή. Σε ρωτάει πριν κάνει οτιδήποτε.", L.F("Goes to {0}|Θα μπει στο {0}", to.Folder), "Install|Εγκατάσταση", Go, Cancel);
            else Page("Update Sys-Torming|Ενημέρωση Sys-Torming", old == version ? "This version is already here. You can install it again. Your settings and your history stay as they are.|Αυτή η έκδοση υπάρχει ήδη. Μπορείς να την εγκαταστήσεις ξανά. Οι ρυθμίσεις και το ιστορικό μένουν όπως είναι." : string.Format("You have version {0}. This is version {1}. Your settings and your history stay as they are.|Έχεις την έκδοση {0}. Αυτή είναι η {1}. Οι ρυθμίσεις και το ιστορικό μένουν όπως είναι.", old, version), to.Folder, old == version ? "Install again|Εγκατάσταση ξανά" : "Update|Ενημέρωση", Go, Cancel);
        }

        void Go()
        {
            bool forget = remove && Get<CheckBox>("Forget").IsChecked == true;
            busy = true;
            Get<Button>("Yes").IsEnabled = Get<Button>("No").IsEnabled = Get<Button>("Shut").IsEnabled = Get<CheckBox>("Forget").IsEnabled = false;
            Get<TextBlock>("YesText").Text = remove ? L.T("Removing…|Αφαιρώ…") : L.T("Installing…|Εγκαθιστώ…");
            bool had = to.Installed != null;
            DateTime began = DateTime.UtcNow;
            new Thread(delegate()
            {
                bool stopped = false, ran = false;
                string wrong = null;
                try
                {
                    ran = to.Running;
                    if (!remove) stopped = Place(to, self, ran, openHidden);
                    else if (stopped = to.Quit(12000)) to.Uninstall(forget);
                }
                catch (Exception ex) { wrong = ex.Message; }
                TimeSpan rest = TimeSpan.FromSeconds(1) - (DateTime.UtcNow - began); // it is often done at once: then a double click would press the next button too
                if (rest > TimeSpan.Zero) Thread.Sleep(rest);
                W.Dispatcher.BeginInvoke((Action)delegate { Done(stopped, wrong, had, ran); });
            }) { IsBackground = true, Name = "setup" }.Start();
        }

        /// <summary>Stops Sys-Torming if it runs, puts this version in its place, and starts it again if it ran. False: it did not stop.</summary>
        static bool Place(Installer to, string self, bool ran, string openHidden)
        {
            if (!to.Quit(12000)) return false;
            try
            {
                using (Stream app = Part("Sys-Torming.exe")) using (MemoryStream licence = new MemoryStream())
                {
                    foreach (string p in new[] { "LICENSE", "MODULES", "COPYING" }) // ours, and that of the modules inside
                    {
                        using (Stream one = Part(p)) one.CopyTo(licence);
                        licence.Write(new byte[] { 13, 10, 13, 10 }, 0, 4);
                    }
                    licence.Position = 0;
                    to.Install(app, licence, self, Version, Text("home.txt").Trim(), L.T("Watts, and limits for apps|Watt, και όρια για εφαρμογές"));
                }
            }
            catch (Exception)
            {
                if (ran) try { to.Open(openHidden); } catch (Win32Exception) { } // the old one goes on, with your limits
                throw;
            }
            if (ran) to.Open(openHidden);
            return true;
        }

        /// <summary>The same as the button Install, without a window: for whoever pressed Install in Com-Manding. False: it did not work, and the window has to say why.</summary>
        public static bool Quiet(Installer to, string self, string trial)
        {
            try { return Place(to, self, to.Running, OpenWith(to, trial) + "--tray"); }
            catch (Exception) { return false; }
        }

        void Done(bool stopped, string wrong, bool had, bool ran)
        {
            busy = false;
            Get<Button>("Yes").IsEnabled = Get<Button>("No").IsEnabled = Get<Button>("Shut").IsEnabled = Get<CheckBox>("Forget").IsEnabled = true;
            if (wrong != null) Page(Wrong, wrong, to.Folder, Again, Go, Close, remove);
            else if (!stopped) Page("Sys-Torming is still running|Το Sys-Torming τρέχει ακόμη", "Right-click its icon next to the clock and choose Quit. Then press Try again.|Δεξί κλικ στο εικονίδιό του δίπλα στο ρολόι και Έξοδος. Μετά πάτα Ξανά.", "", Again, Go, Close, remove);
            else if (remove) { W.Closed += delegate { to.Sweep(self); }; Page("Sys-Torming is removed|Το Sys-Torming αφαιρέθηκε", "Every limit is lifted and your apps run freely.|Κάθε όριο σηκώθηκε και οι εφαρμογές σου τρέχουν ελεύθερα.", "", "", null, Close); }
            else Page(had ? "Sys-Torming is up to date|Το Sys-Torming ενημερώθηκε" : "Sys-Torming is installed|Το Sys-Torming εγκαταστάθηκε",
                L.T(ran ? "It is running again, next to the clock.|Τρέχει ξανά, δίπλα στο ρολόι." : had ? "Your settings are as they were.|Οι ρυθμίσεις σου είναι όπως ήταν." : "You find it in the Start menu. The first time, it asks for your yes before it does anything.|Θα το βρεις στο μενού Έναρξη. Την πρώτη φορά σε ρωτάει πριν κάνει οτιδήποτε.") + L.T("\n\nTo remove it: Windows Settings, Apps, Sys-Torming.|\n\nΓια αφαίρεση: Ρυθμίσεις των Windows, Εφαρμογές, Sys-Torming."), "", "Open Sys-Torming|Άνοιγμα Sys-Torming", OpenApp, Close);
            Get<Button>(remove && wrong == null && stopped ? "No" : "Yes").Focus();
        }

        void OpenApp()
        {
            try { to.Open(openWith); }
            catch (Exception ex) { Page(Wrong, ex.Message, to.Folder, Again, OpenApp, Close); return; }
            W.Close();
        }
    }

    static class SetupProgram
    {
        [DllImport("kernel32.dll")] static extern bool SetDefaultDllDirectories(uint where);
        [DllImport("kernel32.dll")] static extern bool SetProcessMitigationPolicy(int policy, ref uint flags, int size);

        /// <summary>--uninstall: remove it. --quiet: install or update without a window, as Com-Manding does. --en, --el: the language. --test folder: try everything below that folder, away from the real program.</summary>
        [STAThread]
        static void Main(string[] args)
        {
            SetDefaultDllDirectories(0x800); // as in App.cs: it is often started from the Downloads folder, next to anything
            uint strict = 1 | 2 | 4;
            SetProcessMitigationPolicy(10, ref strict, 4);
            Start(args);
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static void Start(string[] args)
        {
            int i = Array.IndexOf(args, "--test");
            string trial = i >= 0 && i + 1 < args.Length ? Path.GetFullPath(args[i + 1]) : null, self = Assembly.GetExecutingAssembly().Location;
            Installer to = trial == null ? Installer.Real() : Installer.Trial(trial);
            L.Choose(args.Contains("--en") ? "en" : args.Contains("--el") ? "el" : Settings.Load(Path.Combine(to.SettingsFolder, "settings.txt")).Lang);
            if (Launch.TooPowerful(Native.ElevationType()))
            {
                MessageBox.Show(L.T("Sys-Torming is installed for you only, and does not need an administrator.\n\nPlease start this file normally.|Το Sys-Torming εγκαθίσταται μόνο για εσένα και δεν χρειάζεται διαχειριστή.\n\nΆνοιξε αυτό το αρχείο κανονικά."), "Sys-Torming Setup");
                return;
            }
            bool first;
            using (new Mutex(false, to.Signal + "-setup", out first))
            {
                if (!first) return; // its window is already open
                bool remove = args.Contains("--uninstall") || string.Equals(self, to.Remover, StringComparison.OrdinalIgnoreCase);
                if (!remove && args.Contains("--quiet") && SetupWindow.Quiet(to, self, trial)) return;
                new Application().Run(new SetupWindow(to, remove, self, trial).W);
            }
        }
    }
}
