// The window: shows what the engine sees and passes your choices on. Built when opened, gone when closed.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SysTorming
{
    /// <summary>One line of the list. Only what changed is redrawn.</summary>
    public sealed class AppLine : INotifyPropertyChanged
    {
        static readonly KeyValuePair<string, Func<AppLine, object>>[] All = new Dictionary<string, Func<AppLine, object>>
        {
            { "Status", l => l.Status }, { "Watts", l => l.Watts }, { "Cpu", l => l.Cpu }, { "Ram", l => l.Ram }, { "Net", l => l.Net }, { "Gpu", l => l.Gpu },
            { "Limits", l => l.Limits }, { "Mark", l => l.Mark }, { "Can", l => l.Can }, { "Fade", l => l.Fade }, { "ButtonName", l => l.ButtonName }, { "Icon", l => l.Icon }
        }.ToArray();
        readonly object[] was = new object[All.Length];
        public event PropertyChangedEventHandler PropertyChanged;
        public Row Row { get; private set; }
        public string Key { get { return Row.Key; } }
        public string Name { get { return Row.Name; } }
        public ImageSource Icon { get; private set; }
        public string Status { get { return Row.Status; } }
        public string Watts { get { return Row.Running ? Fmt.Watts(Row.Watts) : ""; } }
        public string Cpu { get { return Row.Running ? Fmt.Percent(Row.Cpu) : ""; } }
        public string Ram { get { return Row.Running ? Fmt.Size(Row.Ram) : ""; } }
        public string Net { get { return Row.Net < 512 ? "" : Fmt.Speed(Row.Net); } }
        public string Gpu { get { return Row.Gpu < .005 ? "" : Math.Round(Row.Gpu * 100) + "%"; } }
        public bool Can { get { return Row.Lock == ""; } }
        public double Fade { get { return Row.Running ? 1 : .45; } }
        public string Limits { get { return Row.Limit != null ? Row.Limit.Say() : Row.Game && Row.Lock != "" ? L.T("Protected|Προστατεύεται") : Row.Lock != "" ? L.T("Left alone|Δεν πειράζεται") : L.T("Set limits|Βάλε όρια"); } }
        public string ButtonName { get { return Row.Name + ": " + Limits; } }
        public Brush Mark { get { return Row.Problem != "" ? Paint.Warn : Row.Held ? Paint.Held : First || Row.Game ? Paint.Volt : Paint.Line; } }
        public bool First { get; private set; } // it has priority now

        public AppLine(Row r, bool first) { Row = r; First = first; Icon = Icons.Of(r.Path); for (int i = 0; i < All.Length; i++) was[i] = All[i].Value(this); }
        public void Set(Row r, bool first)
        {
            First = first;
            if (Icon == null && r.Path != Row.Path) Icon = Icons.Of(r.Path);
            Row = r;
            for (int i = 0; i < All.Length; i++)
            {
                object now = All[i].Value(this);
                if (Equals(now, was[i])) continue;
                was[i] = now;
                if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs(All[i].Key));
            }
        }
    }

    public sealed class TopLine { public string Name { get; set; } public string Value { get; set; } public double Part { get; set; } }

    /// <summary>One sensor in the list: what it says now, and its lowest and highest.</summary>
    public sealed class SensorLine : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        public string Key { get; private set; }
        public string Name { get; private set; }
        public string Model { get; private set; }
        public string Now { get; private set; }
        public string Low { get; private set; }
        public string High { get; private set; }
        public string Status { get { return L.F("{0} now, lowest {1}, highest {2}|{0} τώρα, ελάχιστη {1}, μέγιστη {2}", Now, Low, High); } }
        public SensorLine(string key) { Key = key; }
        public void Set(string name, string model, string now, string low, string high)
        {
            if (Name == name && Model == model && Now == now && Low == low && High == high) return;
            Name = name; Model = model; Now = now; Low = low; High = high;
            if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs("")); // all of it
        }
    }

    public sealed class RunLine { public string When { get; set; } public string Title { get; set; } public string Detail { get; set; } }

    public sealed class LogLine
    {
        public string Time { get; private set; }
        public string Glyph { get; private set; }
        public Brush Color { get; private set; }
        public string Title { get; private set; }
        public string Detail { get; private set; }
        public LogLine(Happening h)
        {
            Time = h.At.ToString("HH:mm"); Title = h.Title; Detail = h.Detail;
            Glyph = h.Kind == Kind.Held ? "\uE72E" : h.Kind == Kind.Free ? "\uE785" : h.Kind == Kind.Problem ? "\uE7BA" : "\uE946";
            Color = h.Kind == Kind.Problem ? Paint.Warn : h.Kind == Kind.Held ? Paint.Held : Paint.Dim;
        }
    }

    static class Icons
    {
        static readonly Dictionary<string, ImageSource> known = new Dictionary<string, ImageSource>();

        /// <summary>A simple sign on a plate, for the made-up programs of the demo.</summary>
        static ImageSource Drawn(string glyph)
        {
            GlyphTypeface face; ushort at;
            if (!new Typeface(new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal).TryGetGlyphTypeface(out face) || !face.CharacterToGlyphMap.TryGetValue(glyph[0], out at)) return null;
            GeometryDrawing plate = new GeometryDrawing(Paint.B("#33404C"), null, Paint.Cut(new Rect(0, 0, 32, 32), 7));
            GeometryDrawing sign = new GeometryDrawing(Paint.Ink, null, new GlyphRun(face, 0, false, 18, 1, new[] { at }, new Point(7, 25), new[] { 18.0 }, null, null, null, null, null, null).BuildGeometry());
            DrawingImage i = new DrawingImage(new DrawingGroup { Children = { plate, sign } });
            i.Freeze();
            return i;
        }

        public static ImageSource Of(string path)
        {
            ImageSource s;
            if (string.IsNullOrEmpty(path)) return null;
            lock (known) if (known.TryGetValue(path, out s)) return s;
            if (path.StartsWith("glyph:")) { s = Drawn(path.Substring(6)); lock (known) return known[path] = s; }
            try
            {
                if (path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) // apps from the Store
                {
                    BitmapImage b = new BitmapImage();
                    b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.DecodePixelWidth = 48; b.UriSource = new Uri(path); b.EndInit(); b.Freeze();
                    lock (known) return known[path] = b;
                }
                using (System.Drawing.Icon i = System.Drawing.Icon.ExtractAssociatedIcon(path))
                {
                    s = Imaging.CreateBitmapSourceFromHIcon(i.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    s.Freeze();
                }
            }
            catch (Exception) { s = null; } // no icon is fine, the name is there
            lock (known) return known[path] = s;
        }
    }

    /// <summary>What the window needs from the part that keeps running.</summary>
    interface IHost
    {
        Settings S { get; }
        Snapshot Last { get; }
        IList<Sample> History { get; }
        IList<Happening> Log { get; }
        Book Book { get; }
        Climate Climate { get; }
        bool Boot { get; set; }
        string Label { get; }
        void Change(Action<Settings> edit);
        void Hold(string key);
        void Free();
        void AskAgain(); // for the temperature of the processor
        void Quit();
        void Rebuild(); // another language
        void Note(Happening h);
        Places Places { get; } // where to look for what is installed. Null: made up
        bool LooksOnly { get; } // trial settings on a real PC: nothing is deleted
    }

    sealed partial class Shell
    {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int size);

        public readonly Window W;
        readonly IHost host;
        readonly ObservableCollection<AppLine> lines = new ObservableCollection<AppLine>();
        readonly ObservableCollection<LogLine> log = new ObservableCollection<LogLine>();
        readonly ObservableCollection<SensorLine> sensors = new ObservableCollection<SensorLine>();
        static readonly string[] Pages = { "Apps", "Gone", "Energy", "Heat", "Log", "Set" };
        bool loading;
        string sort = "Watts";
        DateTime sorted;
        Action<bool> answer;
        int turn;
        string chosen; // by you, in this window. Null: whoever has priority, or else what you used last

        // ---- the steps of the sliders. The last one always means: no limit
        static readonly int[] CpuSteps = { 1, 2, 3, 5, 7, 10, 15, 20, 25, 30, 35, 40, 45, 50, 60, 70, 80, 90, 0 };
        static readonly int[] NetSteps = { Limit.Paused, 100, 200, 300, 500, 750, 1000, 1500, 2000, 3000, 5000, 7500, 10000, 20000, 0 };
        int[] ramSteps;
        Row sheet;

        T Get<T>(string name) where T : class
        {
            T x = W.FindName(name) as T;
            if (x == null) throw new InvalidOperationException("Window.xaml has no " + name);
            return x;
        }
        void Text(string name, string t) { TextBlock b = Get<TextBlock>(name); if (b.Text != t) b.Text = t; }
        void Show(string name, bool on) { Get<FrameworkElement>(name).Visibility = on ? Visibility.Visible : Visibility.Collapsed; }
        bool Shown(string name) { return Get<FrameworkElement>(name).Visibility == Visibility.Visible; }
        void Click(string name, Action a) { Get<Button>(name).Click += delegate { a(); }; }
        void Switch(string name, Action<bool> a) { CheckBox c = Get<CheckBox>(name); c.Click += delegate { if (!loading) a(c.IsChecked == true); }; }
        void Pick(string name, Action a) { Get<RadioButton>(name).Checked += delegate { if (!loading) a(); }; }
        void Check(string name, bool on) { Get<ToggleButton>(name).IsChecked = on; }
        bool Checked(string name) { return Get<ToggleButton>(name).IsChecked == true; }

        public Shell(IHost h)
        {
            host = h;
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Window.xaml")) W = (Window)XamlReader.Load(s);
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico"))
                W.Icon = Get<Image>("Logo").Source = Get<Image>("AskLogo").Source = BitmapDecoder.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.OrderByDescending(f => f.PixelWidth).First();
            W.SourceInitialized += delegate { int on = 1; DwmSetWindowAttribute(new WindowInteropHelper(W).Handle, 20, ref on, 4); }; // a dark frame
            W.StateChanged += delegate { Get<Grid>("Main").Margin = W.WindowState == WindowState.Maximized ? new Thickness(29, 7, 29, 25) : new Thickness(22, 0, 22, 18); };
            Get<ItemsControl>("Apps").ItemsSource = lines;
            Get<ItemsControl>("Log").ItemsSource = log;
            foreach (Happening x in host.Log) log.Add(new LogLine(x));
            Text("Caption", host.Label);
            Text("About", L.F("Version {0} beta, by ATLAS-XV. Free and open source, without warranty. It makes no connection to the internet. It asks for an administrator only to delete an app that is installed for everyone.|Έκδοση {0} beta, από τον ATLAS-XV. Δωρεάν και ανοιχτού κώδικα, χωρίς εγγύηση. Δεν συνδέεται πουθενά στο internet. Άδεια διαχειριστή ζητάει μόνο για να διαγράψει εφαρμογή που είναι εγκατεστημένη για όλους.", Assembly.GetExecutingAssembly().GetName().Version.ToString(3)));

            Click("Min", delegate { W.WindowState = WindowState.Minimized; });
            Click("Max", delegate { W.WindowState = W.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; });
            Click("Hide", delegate { W.Close(); });
            Click("First", delegate { Prefer(true); });
            ListBox apps = Get<ListBox>("Apps");
            apps.SelectionChanged += delegate { AppLine l = apps.SelectedItem as AppLine; if (!loading && l != null) Choose(l.Key); };
            apps.MouseDoubleClick += (o, a) => { if (!Within<Button>(a.OriginalSource as DependencyObject) && Within<ListBoxItem>(a.OriginalSource as DependencyObject)) Prefer(false); };
            apps.KeyDown += (o, a) => { if (a.Key == Key.Enter && !(a.OriginalSource is Button)) { Prefer(false); a.Handled = true; } };
            foreach (string p in Pages) { string mine = p; Get<RadioButton>("Tab" + p).Checked += delegate { foreach (string q in Pages) Show("Page" + q, q == mine); if (mine == "Energy") Energy(); if (mine == "Heat") Heat(); if (mine == "Gone" && gone == null) LookGone(); }; }
            Uninstaller();
            foreach (string p in new[] { "Name", "Watts", "Cpu", "Ram", "Net", "Gpu" }) { string mine = p; Click("By" + p, delegate { sort = mine; sorted = default(DateTime); Heads(); Refresh(); }); }
            Heads();
            Get<ItemsControl>("Apps").AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((o, a) => { Button b = a.OriginalSource as Button; if (b != null && b.Tag is string) { Choose((string)b.Tag); Open((string)b.Tag); } }));
            Get<Map>("Map").Picked += key =>
            {
                Check("TabApps", true);
                Choose(key);
                AppLine l = lines.FirstOrDefault(x => x.Key == key);
                FrameworkElement row = l == null ? null : apps.ItemContainerGenerator.ContainerFromItem(l) as FrameworkElement;
                if (row != null) row.BringIntoView();
            };

            Switch("GameMode", on => host.Change(s => s.GameMode = on));
            Switch("Notify", on => host.Change(s => s.Notify = on));
            Switch("FreeRam", on => host.Change(s => s.FreeRam = on));
            Switch("Guard", on => host.Change(s => s.Guard = on));
            Switch("ReadCpu", on => { host.Change(s => s.ReadCpu = on); if (on) host.AskAgain(); });
            Click("CpuGo", CpuGo);
            Switch("Remember", on => { host.Change(s => { s.Remember = on; if (!on) s.First.Clear(); }); Refresh(); });
            Click("RoomFree", delegate { Snapshot s = host.Last; if (s == null || !host.S.Welcomed) return; if (s.RamMing.Running) Engine.OpenRamMing(); else host.Free(); });
            Switch("Boot", on => { host.Boot = on; Load(); });
            foreach (int n in new[] { 0, 200, 500, 2000 }) { int mine = n; Pick("Net" + n, delegate { host.Change(s => s.GameNet = mine); }); }
            Pick("LangEl", delegate { host.Change(s => s.Lang = "el"); host.Rebuild(); });
            Pick("LangEn", delegate { host.Change(s => s.Lang = "en"); host.Rebuild(); });
            foreach (string p in new[] { "Span24", "Span30", "Span12" }) Get<RadioButton>(p).Checked += delegate { Energy(); };
            Get<ListBox>("Sensors").ItemsSource = sensors;
            Get<ListBox>("Sensors").SelectionChanged += delegate { if (!loading) Heat(); };
            foreach (string p in new[] { "Heat24", "Heat30", "Heat12", "HeatRuns" }) Get<RadioButton>(p).Checked += delegate { Heat(); };
            Click("PriceSet", Price);
            Click("PlugSet", Plug);
            Click("PlugAuto", delegate { host.Change(s => { s.Rest = 0; s.RestByUser = false; }); Load(); });
            Click("RamMing", delegate { if (!Engine.OpenRamMing()) Text("RamMingText", L.T("It is not installed here|Δεν είναι εγκατεστημένο εδώ")); });
            Click("Free", delegate
            {
                int n = host.S.Limits.Count;
                if (n > 0) Question(L.F("Remove {0} limits?|Άρση ορίων για {0} εφαρμογές;", n), L.T("Every app runs freely again. This cannot be undone.|Κάθε εφαρμογή τρέχει πάλι ελεύθερα. Αυτό δεν αναιρείται."), L.T("Remove all|Άρση όλων"), L.T("Keep them|Κράτησέ τα"), yes => { if (yes) { host.Change(s => { s.Limits.Clear(); s.Names.Clear(); }); Load(); } });
            });
            Click("Export", Export);
            foreach (string b in new[] { "Terms", "AskTerms" }) Click(b, delegate { Read("terms"); });
            Click("Page", delegate // the browser opens it, not Sys-Torming
            {
                string page;
                using (StreamReader r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("home.txt"))) page = r.ReadToEnd().Trim();
                try { System.Diagnostics.Process.Start(page); } catch (System.ComponentModel.Win32Exception) { Tell("GitHub", page); }
            });
            foreach (string b in new[] { "Privacy", "AskPrivacy" }) Click(b, delegate { Read("privacy"); });
            Click("ReadDone", delegate { Reading(false); });
            Click("AskYes", delegate { Answer(true); });
            Click("AskNo", delegate { Answer(false); });

            foreach (string b in new[] { "CpuBar", "RamBar", "NetBar" }) Get<Slider>(b).ValueChanged += delegate { if (!loading) Sheet(); };
            foreach (string b in new[] { "LevelLow", "LevelNormal", "LevelHigh", "CardNormal", "CardLast", "CardSaver", "WhenAlways", "WhenGaming" }) Pick(b, Sheet);
            Click("SheetSave", delegate { Keep(Chosen()); });
            Click("SheetClear", delegate { Keep(null); });
            Click("SheetBack", delegate { Close(); });

            W.PreviewKeyDown += (o, a) =>
            {
                if (a.Key != Key.Escape) return;
                if (Shown("Read")) Reading(false); else if (Shown("Wipe")) WipeEnd(); else if (Shown("Ask")) { if (host.S.Welcomed) Answer(false); } else if (Shown("Sheet")) Close(); // Escape is not a yes to the terms
                a.Handled = true;
            };
            foreach (string b in new[] { "Price", "Money" }) Get<TextBox>(b).KeyDown += (o, a) => { if (a.Key == Key.Enter) Price(); };
            Get<TextBox>("Plug").KeyDown += (o, a) => { if (a.Key == Key.Enter) Plug(); };

            Load();
            if (!host.S.Welcomed) Welcome();
            Refresh();
        }

        // ---- the first start
        void Welcome()
        {
            bool before = host.S.Terms > 0, third = host.S.Terms == 3; // an update: keep what was chosen, and say what is new
            if (before) { Check("AskGame", host.S.GameMode); Check("AskRam", host.S.FreeRam); Check("AskBoot", host.Boot); }
            Question(third ? L.T("New: the processor's temperature|Νέο: θερμοκρασία επεξεργαστή") : before ? L.T("New: delete apps, and crash protection|Νέα: διαγραφή και προστασία") : L.T("Your PC, under control|Ο υπολογιστής σου, υπό έλεγχο"),
                third ? L.T("If you want it, Sys-Torming now shows how warm the processor is, with history like the rest.\n\nThat needs a free driver made by somebody else, PawnIO, and a small helper with administrator rights. Windows asks you about the helper each time Sys-Torming opens. All it does is read the temperature.\n\nIt stays off until you switch it on, on the Temperatures page or in Settings. The terms say this now, so I ask you once more. Your settings stay as they are.|Αν το θέλεις, το Sys-Torming δείχνει πλέον και πόσο ζεστός είναι ο επεξεργαστής, με ιστορικό όπως στα υπόλοιπα.\n\nΓι' αυτό χρειάζεται έναν δωρεάν οδηγό που έχει φτιάξει άλλος, το PawnIO, και έναν μικρό βοηθό με δικαιώματα διαχειριστή. Για τον βοηθό σε ρωτάνε τα Windows κάθε φορά που ανοίγει το Sys-Torming. Το μόνο που κάνει είναι να διαβάζει τη θερμοκρασία.\n\nΜένει κλειστό μέχρι να το ανοίξεις, στις Θερμοκρασίες ή στις Ρυθμίσεις. Οι όροι το γράφουν τώρα, γι' αυτό σε ρωτάω ξανά. Οι ρυθμίσεις σου μένουν όπως είναι.")
                : before ? L.T("Uninstall manager: it deletes an app with everything it left behind, also when the app resists.\n\nCrash protection: when an app fills the RAM until the PC hangs, Sys-Torming brakes it, and closes it if that is not enough. What you did not save in that app is then lost. You can switch it off in Settings.\n\nThe licence and the terms are new: Sys-Torming is now free and open source. Your settings stay as they are.|Διαχείριση απεγκατάστασης: διαγράφει μια εφαρμογή με ό,τι άφησε πίσω της, ακόμη κι αν αντιστέκεται.\n\nΠροστασία από κρασάρισμα: όταν μια εφαρμογή γεμίζει τη RAM μέχρι να κολλήσει ο υπολογιστής, το Sys-Torming τη φρενάρει και, αν δεν φτάνει, την κλείνει. Τότε χάνεται ό,τι δεν είχες αποθηκεύσει σε αυτήν. Αν δεν τη θέλεις, τη σβήνεις στις Ρυθμίσεις.\n\nΆδεια και όροι είναι νέοι: το Sys-Torming είναι πλέον δωρεάν και ανοιχτού κώδικα. Οι ρυθμίσεις σου μένουν όπως είναι.") : L.T("The next step after Ram-Ming. Sys-Torming shows how much electricity your PC uses right now and what it costs. You decide how much processor, RAM, internet and graphics each app may take.\n\nNothing is held back until you say so. Only when an app fills the RAM until the PC hangs, it brakes that app, and closes it if that is not enough. You can switch this off in Settings.|Το επόμενο βήμα μετά το Ram-Ming. Το Sys-Torming δείχνει πόσο ρεύμα καίει ο υπολογιστής σου αυτή τη στιγμή και τι κοστίζει. Εσύ ορίζεις πόσο επεξεργαστή, RAM, internet και γραφικά θα παίρνει κάθε εφαρμογή.\n\nΤίποτα δεν περιορίζεται πριν το πεις εσύ. Μόνο όταν μια εφαρμογή γεμίζει τη RAM μέχρι να κολλήσει ο υπολογιστής, τη φρενάρει και, αν δεν φτάνει, την κλείνει. Αν δεν το θέλεις, το σβήνεις στις Ρυθμίσεις."),
                L.T("Accept|Αποδοχή"), L.T("Quit|Έξοδος"), yes =>
                {
                    if (!yes) { host.Quit(); return; }
                    bool game = Checked("AskGame"), ram = Checked("AskRam"), boot = Checked("AskBoot");
                    host.Change(s => { s.Welcomed = true; s.GameMode = game; s.FreeRam = ram; });
                    if (boot || before) host.Boot = boot;
                    Load();
                });
            Show("AskFirst", true);
        }

        void Question(string title, string text, string yes, string no, Action<bool> then)
        {
            Text("AskTitle", title); Text("AskText", text); Text("AskYesText", yes); Text("AskNoText", no);
            Show("AskFirst", false);
            answer = then;
            Show("Ask", true);
            Get<Grid>("Main").IsEnabled = false;
            W.Dispatcher.BeginInvoke((Action)delegate { Get<Control>(Shown("AskFirst") ? "AskGame" : Shown("AskNo") ? "AskNo" : "AskYes").Focus(); }, System.Windows.Threading.DispatcherPriority.Input);
        }

        void Answer(bool yes)
        {
            Action<bool> a = answer;
            answer = null;
            Show("Ask", false);
            Get<Grid>("Main").IsEnabled = true;
            if (a != null) a(yes);
        }

        // ---- terms and privacy
        void Read(string which)
        {
            string text;
            using (StreamReader r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(which + (L.Greek ? ".el.txt" : ".en.txt")))) text = r.ReadToEnd();
            StackPanel page = Get<StackPanel>("ReadPage");
            page.Children.Clear();
            bool first = true;
            foreach (string raw in text.Replace("\r", "").Split('\n'))
            {
                string line = raw.Trim();
                if (line == "") continue;
                if (first) { Text("ReadTitle", line.TrimStart('#', ' ')); first = false; continue; }
                bool head = line.StartsWith("# "), dot = line.StartsWith("- ");
                page.Children.Add(new TextBlock { Text = dot ? "•  " + line.Substring(2) : line.TrimStart('#', ' '), TextWrapping = TextWrapping.Wrap, FontSize = head ? 16 : 14, FontWeight = head ? FontWeights.SemiBold : FontWeights.Normal, LineHeight = 21, Margin = new Thickness(dot ? 10 : 0, head ? 14 : 3, 14, 3) });
            }
            Reading(true);
            Get<ScrollViewer>("ReadScroll").ScrollToTop();
        }
        void Reading(bool on) { Show("Read", on); W.Dispatcher.BeginInvoke((Action)delegate { if (on) Get<ScrollViewer>("ReadScroll").Focus(); }, System.Windows.Threading.DispatcherPriority.Input); }

        // ---- settings
        public void Load()
        {
            loading = true;
            Settings s = host.S;
            Check("GameMode", s.GameMode); Check("Notify", s.Notify); Check("FreeRam", s.FreeRam); Check("Remember", s.Remember); Check("Guard", s.Guard); Check("ReadCpu", s.ReadCpu); Check("Boot", host.Boot);
            foreach (int n in new[] { 0, 200, 500, 2000 }) Check("Net" + n, s.GameNet == n);
            Check("LangEl", L.Greek); Check("LangEn", !L.Greek);
            Get<TextBox>("Price").Text = s.Price.ToString("0.####", L.Culture);
            Get<TextBox>("Money").Text = s.Money;
            Text("FreeText", s.Limits.Count == 0 ? L.T("No app has limits|Καμία εφαρμογή δεν έχει όρια") : s.Limits.Count == 1 ? L.T("1 app has limits|1 εφαρμογή έχει όρια") : L.F("{0} apps have limits|{0} εφαρμογές έχουν όρια", s.Limits.Count));
            Get<Button>("Free").IsEnabled = s.Limits.Count > 0;
            Text("RestText", s.RestByUser ? L.F("Set by your meter: screen, board and disks use {0}.|Ορίστηκε από τον μετρητή σου: οθόνη, πλακέτα και δίσκοι καίνε {0}.", Fmt.Watts(s.Rest))
                : s.Rest > 0 ? L.F("Learned from your battery: screen, board and disks use about {0}. With a meter at the wall it gets exact.|Το έμαθα από την μπαταρία: οθόνη, πλακέτα και δίσκοι καίνε περίπου {0}. Με μετρητή πρίζας γίνεται ακριβές.", Fmt.Watts(s.Rest))
                : L.T("Screen, board and disks have no meter of their own, so they are estimated. Type what your plug meter shows now, or let a laptop run on battery for a few minutes.|Οθόνη, πλακέτα και δίσκοι δεν έχουν δικό τους αισθητήρα, άρα υπολογίζονται κατ' εκτίμηση. Γράψε τι δείχνει τώρα ο μετρητής πρίζας, ή άφησε το laptop λίγα λεπτά με μπαταρία."));
            Get<TextBox>("Plug").Text = "";
            loading = false;
        }

        /// <summary>Accepts 0,15 and 0.15 alike.</summary>
        static bool Number(string t, double low, double high, out double v)
        {
            return double.TryParse((t ?? "").Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out v) && v >= low && v <= high;
        }

        void Price()
        {
            double v;
            string money = Get<TextBox>("Money").Text.Trim();
            if (!Number(Get<TextBox>("Price").Text, 0, 1000, out v)) { Tell(L.T("That is not a price|Αυτό δεν είναι τιμή"), L.T("Write it like 0.15|Γράψ' το όπως 0,15")); Load(); return; }
            host.Change(s => { s.Price = v; if (money != "") s.Money = money; });
            Load(); Refresh();
        }

        void Plug()
        {
            double v;
            Snapshot shot = host.Last;
            if (shot == null || !Number(Get<TextBox>("Plug").Text, 1, 2000, out v)) { Tell(L.T("That is not a number of watts|Αυτό δεν είναι αριθμός watt"), L.T("Write what the meter shows, like 62|Γράψε ό,τι δείχνει ο μετρητής, όπως 62")); return; }
            if (shot.Power.OnBattery) { Tell(L.T("The PC runs on battery|Ο υπολογιστής είναι με μπαταρία"), L.T("Plug it in first: now the meter does not show what it uses|Βάλ' τον πρώτα στην πρίζα: τώρα ο μετρητής δεν δείχνει τι καίει")); return; }
            double rest = Meter.RestFrom(v, shot.Power);
            host.Change(s => { s.Rest = Math.Round(rest, 1); s.RestByUser = true; });
            Load();
        }

        void Tell(string title, string text) { Question(title, text, "OK", "", delegate { }); Show("AskNo", false); answer = delegate { Show("AskNo", true); }; }

        void Export()
        {
            Microsoft.Win32.SaveFileDialog d = new Microsoft.Win32.SaveFileDialog { FileName = "Sys-Torming " + DateTime.Now.ToString("yyyy-MM-dd") + ".csv", Filter = "CSV|*.csv", DefaultExt = ".csv" };
            if (d.ShowDialog(W) != true) return;
            try { lock (host.Book) host.Book.Export(d.FileName, host.S); }
            catch (Exception ex) { if (!(ex is IOException || ex is UnauthorizedAccessException)) throw; Tell(L.T("The file was not saved|Το αρχείο δεν αποθηκεύτηκε"), ex.Message); }
        }

        // ---- limits for one app
        static int Near(int[] steps, int value) // the closest step; 0 is the last one
        {
            if (value == 0) return steps.Length - 1;
            int best = 0;
            for (int i = 0; i < steps.Length - 1; i++) if (Math.Abs(steps[i] - value) < Math.Abs(steps[best] - value)) best = i;
            return best;
        }

        void Open(string key)
        {
            Snapshot s = host.Last;
            sheet = s == null ? null : s.Rows.FirstOrDefault(r => r.Key == key);
            if (sheet == null || sheet.Lock != "") return;
            Limit l = sheet.Limit ?? new Limit();
            int total = (int)(s.Ram.Total >> 20);
            ramSteps = new[] { 100, 150, 200, 300, 400, 500, 600, 700, 800, 1000, 1200, 1500, 2000, 2500, 3000, 4000, 6000, 8000, 12000, 16000, 24000, 32000 }.Where(x => x < total * .8).Concat(new[] { 0 }).ToArray();
            loading = true;
            Text("SheetName", sheet.Name);
            Get<Image>("SheetIcon").Source = Icons.Of(sheet.Path);
            foreach (KeyValuePair<string, int[]> b in new Dictionary<string, int[]> { { "CpuBar", CpuSteps }, { "RamBar", ramSteps }, { "NetBar", NetSteps } }) { Slider x = Get<Slider>(b.Key); x.Minimum = 0; x.Maximum = b.Value.Length - 1; }
            Get<Slider>("CpuBar").Value = Near(CpuSteps, l.Cpu); Get<Slider>("RamBar").Value = Near(ramSteps, l.Ram); Get<Slider>("NetBar").Value = Near(NetSteps, l.Net);
            Check("LevelLow", l.Level == Level.Low); Check("LevelNormal", l.Level == Level.Normal); Check("LevelHigh", l.Level == Level.High);
            Check("CardNormal", l.Card == Card.Normal); Check("CardLast", l.Card == Card.Last); Check("CardSaver", l.Card == Card.Saver);
            Get<RadioButton>("CardSaver").IsEnabled = Cards.Can(sheet.Path) || sheet.Path.StartsWith("glyph:");
            Check("WhenAlways", !l.Gaming); Check("WhenGaming", l.Gaming);
            Get<Button>("SheetClear").IsEnabled = sheet.Limit != null;
            loading = false;
            Sheet();
            Show("Sheet", true);
            Get<Grid>("Main").IsEnabled = false;
            W.Dispatcher.BeginInvoke((Action)delegate { Get<Slider>("CpuBar").Focus(); }, System.Windows.Threading.DispatcherPriority.Input);
        }

        Limit Chosen()
        {
            return new Limit
            {
                Cpu = CpuSteps[(int)Get<Slider>("CpuBar").Value], Ram = ramSteps[(int)Get<Slider>("RamBar").Value], Net = NetSteps[(int)Get<Slider>("NetBar").Value],
                Level = Checked("LevelLow") ? Level.Low : Checked("LevelHigh") ? Level.High : Level.Normal,
                Card = Checked("CardLast") ? Card.Last : Checked("CardSaver") ? Card.Saver : Card.Normal, Gaming = Checked("WhenGaming")
            };
        }

        /// <summary>What the choice means, said before it is made.</summary>
        void Sheet()
        {
            if (sheet == null) return;
            Limit l = Chosen();
            Snapshot s = host.Last;
            Row now = s.Rows.FirstOrDefault(r => r.Key == sheet.Key) ?? sheet;
            string none = L.T("No limit|Χωρίς όριο");
            Text("SheetNow", now.Running ? L.F("Now: {0}, CPU {1}, RAM {2}, internet {3}|Τώρα: {0}, CPU {1}, RAM {2}, internet {3}", Fmt.Watts(now.Watts), Fmt.Percent(now.Cpu), Fmt.Size(now.Ram), Fmt.Speed(now.Net)) : L.T("It is not running now|Δεν τρέχει τώρα"));
            Text("CpuText", l.Cpu == 0 ? none : l.Cpu + "%");
            Text("RamText", l.Ram == 0 ? none : Fmt.Size((long)l.Ram << 20));
            Text("NetText", l.Net == 0 ? none : l.Net == Limit.Paused ? L.T("Off|Κομμένο") : Fmt.Speed(l.Net * 1024.0));
            List<string> notes = new List<string>();
            if (l.Level == Level.High) notes.Add(L.T("While you use it, the other apps make way, as they do for a game.|Όσο τη χρησιμοποιείς, οι άλλες εφαρμογές κάνουν χώρο, όπως σε παιχνίδι."));
            if (l.Level == Level.High && (l.Cpu > 0 || l.Ram > 0)) notes.Add(L.T("Going first and a limit work against each other.|Το «Προηγείται» και ένα όριο δουλεύουν το ένα κόντρα στο άλλο."));
            if (l.Ram > 0 && now.Running && ((long)l.Ram << 20) < now.Ram * .7) notes.Add(L.F("It uses {0} now. With less it gets slower, but loses nothing.|Τώρα χρησιμοποιεί {0}. Με λιγότερη θα γίνει πιο αργή, αλλά δεν χάνει τίποτα.", Fmt.Size(now.Ram)));
            if (l.Cpu > 0 && l.Cpu < 5) notes.Add(L.T("With so little processor its window may answer slowly.|Με τόσο λίγο επεξεργαστή το παράθυρό της μπορεί να αργεί να ανταποκριθεί."));
            if (l.Net != 0) notes.Add(L.T("Connections that are already open may stay free until you restart the app.|Συνδέσεις που είναι ήδη ανοιχτές ίσως μείνουν ελεύθερες μέχρι να κάνεις επανεκκίνηση στην εφαρμογή."));
            if (l.Card == Card.Saver) notes.Add(L.T("The power-saving card counts from the next start of the app, always.|Η κάρτα οικονομίας ισχύει από την επόμενη εκκίνηση της εφαρμογής, πάντα."));
            if (s.RamMing.MayClose(sheet.Key) && (l.Cpu > 0 && l.Cpu <= 12 || l.Net != 0 && l.Net <= 300)) notes.Add(L.T("Ram-Ming may close this app when it looks idle, and held back this much it can look idle. Choose Compress only for it there.|Το Ram-Ming έχει άδεια να κλείνει αυτή την εφαρμογή όταν φαίνεται αδρανής, και με τόσο χαμηλό όριο μπορεί να φαίνεται έτσι. Βάλε της εκεί «Compress only»."));
            else if (l.Ram > 0 && s.RamMing.Never(sheet.Key)) notes.Add(L.T("In Ram-Ming you chose Never touch for this app.|Στο Ram-Ming έχεις διαλέξει «Never touch» για αυτή την εφαρμογή."));
            StackPanel p = Get<StackPanel>("Notes");
            p.Children.Clear();
            foreach (string n in notes)
            {
                DockPanel d = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
                d.Children.Add(new TextBlock { Text = "\uE946", FontFamily = (FontFamily)W.FindResource("Glyph"), Foreground = Paint.Held, Margin = new Thickness(0, 3, 9, 0) });
                d.Children.Add(new TextBlock { Text = n, Foreground = Paint.Dim, TextWrapping = TextWrapping.Wrap });
                p.Children.Add(d);
            }
        }

        void Keep(Limit l)
        {
            Row r = sheet;
            Close();
            host.Change(s => s.Set(r.Key, r.Name, r.Path, l));
            Load();
        }

        void Close() { sheet = null; Show("Sheet", false); Get<Grid>("Main").IsEnabled = true; }

        // ---- who goes first
        static bool Within<T>(DependencyObject x) where T : DependencyObject
        {
            while (x != null && !(x is T)) x = x is Visual ? VisualTreeHelper.GetParent(x) : LogicalTreeHelper.GetParent(x);
            return x != null;
        }

        Row Chosen(Snapshot s)
        {
            return s == null ? null : s.Rows.FirstOrDefault(r => r.Key == chosen) ?? s.Rows.FirstOrDefault(r => r.Key == s.Key) ?? s.Rows.FirstOrDefault(r => r.Key == s.NextKey);
        }

        void Choose(string key) { chosen = key; Refresh(); }

        /// <summary>Priority for the chosen program. With the button a second time: the end of it.</summary>
        void Prefer(bool mayEnd)
        {
            Snapshot s = host.Last;
            Row r = Chosen(s);
            if (r == null || !host.S.Welcomed) return;
            chosen = r.Key;
            if (r.Key == s.Key) { if (mayEnd) host.Hold(null); }
            else if (r.MayFirst) host.Hold(r.Key);
        }

        void First(Snapshot s, Settings set)
        {
            Row r = Chosen(s);
            bool has = r != null && r.Key == s.Key, may = r != null && r.MayFirst;
            ListBox apps = Get<ListBox>("Apps");
            AppLine line = r == null ? null : lines.FirstOrDefault(l => l.Key == r.Key);
            loading = true; // showing it is not choosing it
            if (apps.SelectedItem != line) apps.SelectedItem = line;
            loading = false;
            Get<Map>("Map").Choose(r == null ? null : r.Key);
            Get<Button>("First").IsEnabled = set.Welcomed && (has || may);
            Text("FirstHead", has ? L.T("LET GO|ΤΕΛΟΣ") : L.T("PUT IT FIRST|ΠΡΟΤΕΡΑΙΟΤΗΤΑ"));
            Text("FirstWhat", r == null ? L.T("Choose an app|Διάλεξε εφαρμογή")
                : has ? (s.Calm == 0 ? L.F("{0} goes first|Προηγείται: {0}", r.Name) : s.Calm == 1 ? L.F("1 app makes way for {0}|1 εφαρμογή κάνει χώρο για: {0}", r.Name) : L.F("{1} apps make way for {0}|{1} εφαρμογές κάνουν χώρο για: {0}", r.Name, s.Calm))
                : may ? L.F("For {0}|Για: {0}", r.Name) : !r.Running ? L.F("Not running: {0}|Δεν τρέχει: {0}", r.Name) : L.F("Not for {0}|Δεν γίνεται για: {0}", r.Name));
            Text("FirstHint", !has ? (s.Key != null ? L.F("Has it now: {0}|Την έχει τώρα: {0}", s.For) : L.T("Choose an app from the list, then press|Διάλεξε εφαρμογή από τη λίστα και πάτα"))
                : s.ByHand ? (set.First.ContainsKey(r.Key) ? L.T("From now on it gets it by itself|Από εδώ και πέρα την παίρνει μόνη της") : L.T("Until you end it or close the app|Μέχρι να το σταματήσεις ή να κλείσει"))
                : r.Game ? L.T("By itself, because it is a game|Αυτόματα, γιατί είναι παιχνίδι") : L.T("By itself, because you chose it before|Αυτόματα, γιατί την είχες διαλέξει"));
            AutomationProperties.SetName(Get<Button>("First"), Get<TextBlock>("FirstHead").Text + ". " + Get<TextBlock>("FirstWhat").Text);
            Text("RememberText", !set.Remember ? L.T("Off: priority ends when the app is closed|Κλειστό: η προτεραιότητα τελειώνει όταν κλείσει η εφαρμογή") : set.First.Count == 0 ? L.T("What you put first gets priority by itself, each time you use it|Όποια βάλεις πρώτη, την παίρνει μόνη της κάθε φορά που τη χρησιμοποιείς")
                : L.F("They get it by themselves when you use them: {0}. Switch it off to forget them|Την παίρνουν μόνες τους όταν τις χρησιμοποιείς: {0}. Κλείσ' το για να τις ξεχάσει", string.Join(", ", set.First.Values.Select(k => k.Name))));
        }

        // ---- what changes all the time
        void Heads()
        {
            foreach (KeyValuePair<string, string> h in new Dictionary<string, string> { { "Name", L.T("App|Εφαρμογή") }, { "Watts", "Watt" }, { "Cpu", "CPU" }, { "Ram", "RAM" }, { "Net", "Internet" }, { "Gpu", "GPU" } })
            {
                Button b = Get<Button>("By" + h.Key);
                b.Content = h.Value + (sort == h.Key ? " ▾" : "");
                b.Foreground = sort == h.Key ? Paint.Ink : Paint.Dim;
                AutomationProperties.SetName(b, L.F("Sort by {0}|Ταξινόμηση κατά {0}", h.Value));
            }
        }

        double Weight(Row r) { return sort == "Cpu" ? r.Cpu : sort == "Ram" ? r.Ram : sort == "Net" ? r.Net : sort == "Gpu" ? r.Gpu : r.Watts; }

        void Rows(IList<Row> rows, string first)
        {
            Dictionary<string, Row> by = rows.ToDictionary(r => r.Key);
            foreach (AppLine l in lines.Where(l => !by.ContainsKey(l.Key)).ToList()) lines.Remove(l);
            foreach (AppLine l in lines) l.Set(by[l.Key], l.Key == first);
            HashSet<string> have = new HashSet<string>(lines.Select(l => l.Key));
            bool fresh = false;
            foreach (Row r in rows.Where(r => !have.Contains(r.Key))) { lines.Add(new AppLine(r, r.Key == first)); fresh = true; }
            // Lines that jump away from under the mouse are a nuisance: the order changes only now and then, and never while you point at it.
            if (!fresh && (DateTime.UtcNow - sorted).TotalSeconds < 6 || sorted != default(DateTime) && Get<ItemsControl>("Apps").IsMouseOver) return;
            sorted = DateTime.UtcNow;
            List<AppLine> order = sort == "Name" ? lines.OrderBy(l => l.Name, StringComparer.Create(L.Culture, true)).ToList() : lines.OrderByDescending(l => l.Row.Running).ThenByDescending(l => Weight(l.Row)).ThenBy(l => l.Name).ToList();
            for (int i = 0; i < order.Count; i++) { int at = lines.IndexOf(order[i]); if (at != i) lines.Move(at, i); }
        }

        public void Refresh()
        {
            Snapshot s = host.Last;
            Settings set = host.S;
            if (s == null) { Get<Button>("First").IsEnabled = false; Text("From", L.T("measuring…|μετράω…")); Text("FirstHead", L.T("PUT IT FIRST|ΠΡΟΤΕΡΑΙΟΤΗΤΑ")); return; }
            Power p = s.Power;
            Text("Watts", Math.Round(p.Total).ToString("0", L.Culture));
            Text("From", p.OnBattery ? L.T("from the battery|από την μπαταρία") : p.Charging > .5 ? L.F("and {0} into the battery|και {0} στην μπαταρία", Fmt.Watts(p.Charging)) : L.T("from the wall|από την πρίζα"));
            Text("Trust", p.FromBattery ? L.T("Measured by the battery.|Μετρημένο από την μπαταρία.")
                : p.CpuMeasured ? L.F("Measured: {0}. {1}|Μετρημένα: {0}. {1}", p.HasCard && p.CardMeasured ? p.CardChip ? L.T("processor, RAM and graphics chip|επεξεργαστής, RAM και τσιπ γραφικών") : L.T("processor, RAM and graphics card|επεξεργαστής, RAM και κάρτα γραφικών") : L.T("processor and RAM|επεξεργαστής και RAM"), p.RestKnown ? L.T("The rest is known from this PC.|Τα υπόλοιπα είναι γνωστά από αυτόν τον υπολογιστή.") : L.T("The rest (≈) is estimated.|Τα υπόλοιπα (≈) είναι εκτίμηση."))
                : p.HasCard && p.CardMeasured ? L.F("Measured: {0}. The rest (≈) is estimated.|Μετρημένα: {0}. Τα υπόλοιπα (≈) είναι εκτίμηση.", p.CardChip ? L.T("graphics chip, without the memory on its card|τσιπ γραφικών, χωρίς τη μνήμη της κάρτας") : L.T("graphics card|κάρτα γραφικών"))
                : L.T("This PC has no power meter that Windows can read, so this is an estimate.|Αυτός ο υπολογιστής δεν έχει αισθητήρα που να διαβάζουν τα Windows, άρα αυτό είναι εκτίμηση."));
            Text("Today", Fmt.Kwh(s.Today)); Text("TodayCost", Fmt.Cost(s.Today, set));
            Text("Month", Fmt.Kwh(s.Month)); Text("MonthCost", Fmt.Cost(s.Month, set));
            Get<Hour>("Hour").Show(host.History);
            Get<Parts>("Parts").Show(p);
            if (turn++ % 2 == 0) Get<Map>("Map").Show(s.Rows, W.IsActive);
            Text("AppsHead", L.F("By app: {0} for what runs now|Ανά εφαρμογή: {0} για ό,τι τρέχει τώρα", Fmt.Watts(s.Rows.Sum(r => r.Watts))));
            loading = true; // lines that move or go are not choices
            Rows(s.Rows, s.Key);
            loading = false;
            First(s, set);
            if (Shown("PageEnergy") && turn % 20 == 0) Energy();
            if (Shown("PageHeat") && turn % 2 == 0) Heat();

            RamMing r2 = s.RamMing;
            double usedRam = s.Ram.Total <= 0 ? 0 : Math.Max(0, Math.Min(1, 1 - (double)s.Ram.Available / s.Ram.Total));
            System.Windows.Shapes.Rectangle fill = Get<System.Windows.Shapes.Rectangle>("RoomFill");
            fill.Width = 120 * usedRam; fill.Fill = usedRam > .9 ? Paint.Warn : Paint.Volt;
            Text("RoomNow", L.F("{0} of {1}|{0} από {1}", Fmt.Size(s.Ram.Total - s.Ram.Available), Fmt.Size(s.Ram.Total)));
            bool justNow = (DateTime.UtcNow - s.FreedAt).TotalSeconds < 8;
            Get<Button>("RoomFree").Content = r2.Running ? L.T("Ram-Ming takes care of it|Τη φροντίζει το Ram-Ming") : justNow ? (s.Freed > 0 ? L.F("{0} made free|Ελευθερώθηκαν {0}", Fmt.Size(s.Freed)) : L.T("Nothing idle to take from|Δεν υπάρχει κάτι αδρανές")) : L.T("Make room now|Ελευθέρωσε τώρα");
            Text("FreeRamText", r2.Running ? L.T("Ram-Ming does this now. If it is not running, Sys-Torming takes over|Τώρα το κάνει το Ram-Ming. Όταν δεν τρέχει, αναλαμβάνει το Sys-Torming") : L.T("When it runs short, idle apps give back what they do not use|Όταν λιγοστεύει, οι αδρανείς εφαρμογές δίνουν πίσω ό,τι δεν χρησιμοποιούν"));
            Text("RamMingText", !r2.Installed ? L.T("Not installed, and not needed. If you add it, the two work together|Δεν υπάρχει, ούτε χρειάζεται. Αν το βάλεις, τα δύο συνεργάζονται") : !r2.Running ? L.T("Not running. Sys-Torming does its work until it is back|Δεν τρέχει. Μέχρι να ανοίξει, κάνει τη δουλειά του το Sys-Torming")
                : r2.Auto ? L.T("Running: it takes RAM from idle apps, Sys-Torming keeps your limits|Τρέχει: αυτό παίρνει RAM από τις αδρανείς, το Sys-Torming κρατάει τα όριά σου") : L.T("Running, with automatic switched off|Τρέχει, με το αυτόματο κλειστό"));
            Get<Button>("RamMing").IsEnabled = r2.Installed;
            Show("NoLog", log.Count == 0);
        }

        void Energy()
        {
            Settings s = host.S;
            DateTime now = DateTime.Now, from;
            List<Bar> bars;
            List<KeyValuePair<string, double>> top;
            double month;
            bool day = Checked("Span24"), days = Checked("Span30");
            lock (host.Book)
            {
                bars = day ? host.Book.Hours(now) : days ? host.Book.Days(now) : host.Book.Months(now);
                from = now.Date.AddDays(day ? -1 : -29); // apps are kept for two months
                top = host.Book.Top(from, 8);
                month = host.Book.PerMonth(now);
            }
            Get<Bars>("Bars").Show(bars, day ? "HH:mm" : days ? "d MMM" : "MMM yy", day ? 4 : days ? 5 : 1, s);
            Text("TopHead", day ? L.T("Top apps since yesterday|Οι πιο ενεργοβόρες από χθες") : L.T("Top apps in 30 days|Οι πιο ενεργοβόρες σε 30 ημέρες"));
            double max = top.Count == 0 ? 1 : Math.Max(1e-9, top[0].Value);
            Get<ItemsControl>("Top").ItemsSource = top.Where(t => t.Value >= .5).Select(t => new TopLine { Name = t.Key, Value = Fmt.Kwh(t.Value), Part = t.Value / max }).ToList();
            Show("NoTop", top.All(t => t.Value < .5));
            double sum = bars.Sum(b => b.Wh);
            Text("Forecast", L.F("Together {0}, {1}.|Σύνολο {0}, {1}.", Fmt.Kwh(sum), Fmt.Cost(sum, s)) + (month < 0 ? " " + L.T("After three days I can say what a month costs.|Μετά από τρεις ημέρες θα σου λέω πόσο βγαίνει ο μήνας.") : " " + L.F("At this pace a month is {0}, about {1}.|Με αυτόν τον ρυθμό ο μήνας βγαίνει {0}, περίπου {1}.", Fmt.Kwh(month), Fmt.Cost(month, s))));
        }

        void Heat()
        {
            Snapshot shot = host.Last;
            List<Warm> warm = shot == null ? new List<Warm>() : shot.Warm;
            DateTime now = DateTime.Now, from;
            bool day = Checked("Heat24"), days = Checked("Heat30"), runs = Checked("HeatRuns");
            DateTime hour = new DateTime(now.Year, now.Month, now.Day, now.Hour, 0, 0), month = new DateTime(now.Year, now.Month, 1);
            from = day ? hour.AddHours(-23) : days || runs ? now.Date.AddDays(-29) : month.AddMonths(-11);
            ListBox list = Get<ListBox>("Sensors");
            lock (host.Climate)
            {
                List<Warm> known = host.Climate.Sensors(from);
                bool was = loading;
                loading = true; // the list is filled, nobody has chosen anything
                foreach (SensorLine old in sensors.Where(l => known.All(k => k.Key != l.Key)).ToList()) sensors.Remove(old);
                for (int i = 0; i < known.Count; i++)
                {
                    SensorLine l = sensors.FirstOrDefault(x => x.Key == known[i].Key);
                    if (l == null) sensors.Insert(i, l = new SensorLine(known[i].Key)); else if (sensors.IndexOf(l) != i) sensors.Move(sensors.IndexOf(l), i);
                    Warm at = warm.FirstOrDefault(x => x.Key == l.Key);
                    Range r = host.Climate.Over(l.Key, from);
                    l.Set(known[i].Name, known[i].Model, at == null ? "–" : Fmt.Degrees(at.Now), Fmt.Degrees(r.Min), Fmt.Degrees(r.Max));
                }
                if (list.SelectedItem == null && sensors.Count > 0) list.SelectedIndex = 0;
                loading = was;

                SensorLine mine = list.SelectedItem as SensorLine;
                string key = mine == null ? "" : mine.Key;
                Show("Thermo", !runs); Show("RunsBox", runs);
                if (runs)
                {
                    List<Session> all = host.Climate.Sessions(60);
                    Get<ItemsControl>("Runs").ItemsSource = all.Select(s => new RunLine
                    {
                        When = s.Start.ToString(s.Start.Date == now.Date ? "HH:mm" : "d MMM HH:mm", L.Culture), Detail = host.Climate.Say(s),
                        Title = (s.Key == "" ? L.T("This PC|Αυτός ο υπολογιστής") : s.Name) + ", " + Fmt.Time(s.End - s.Start) + (s.Open && (now - s.End).TotalMinutes < 2 ? L.T(", still running|, ακόμα ανοιχτό") : "")
                    }).ToList();
                    Show("NoRuns", all.Count == 0);
                }
                else Get<Thermo>("Thermo").Show(day ? host.Climate.Hours(key, now) : days ? host.Climate.Days(key, now) : host.Climate.Months(key, now), day ? "HH:mm" : days ? "d MMM" : "MMM yy", day ? 4 : days ? 5 : 1);

                Range whole = key == "" ? null : host.Climate.Over(key, from);
                string form = day ? "HH:mm" : "d MMM, HH:mm";
                Text("HeatNote", runs ? L.T("A session lasts from switching the PC on until it sleeps or is switched off, and for a game until you close it.|Μια συνεδρία κρατάει από όταν ανοίγει ο υπολογιστής μέχρι να κοιμηθεί ή να κλείσει, και για ένα παιχνίδι μέχρι να το κλείσεις.")
                    : whole == null ? L.T("Fills up as the PC runs.|Γεμίζει όσο δουλεύει ο υπολογιστής.")
                    : L.F("{0}: highest {1} ({2}), lowest {3} ({4}), {5} on average.|{0}: μέγιστη {1} ({2}), ελάχιστη {3} ({4}), {5} κατά μέσο όρο.", mine.Name, Fmt.Degrees(whole.Max), whole.MaxAt.ToString(form, L.Culture), Fmt.Degrees(whole.Min), whole.MinAt.ToString(form, L.Culture), Fmt.Degrees(whole.Average)));
                Text("HeatHead", day ? L.T("Now, and in 24 hours|Τώρα, και σε 24 ώρες") : days || runs ? L.T("Now, and in 30 days|Τώρα, και σε 30 ημέρες") : L.T("Now, and in 12 months|Τώρα, και σε 12 μήνες"));
                Show("NoSensors", sensors.Count == 0);
                Show("NoCpu", warm.All(k => k.Part != Part.Processor));
                CpuSays(shot == null ? Reach.Off : shot.Reach, shot != null && shot.Gaming);
            }
        }

        /// <summary>What is missing until the processor shows up too, and the button that goes on from there.</summary>
        void CpuSays(Reach r, bool playing)
        {
            bool off = !host.S.ReadCpu;
            Text("CpuMiss", off ? L.T("Processor: only an administrator can read its temperature, through the free driver PawnIO. Windows then asks you each time Sys-Torming opens.|Επεξεργαστής: τη θερμοκρασία του τη διαβάζει μόνο διαχειριστής, με τον δωρεάν οδηγό PawnIO. Τα Windows θα σε ρωτούν κάθε φορά που ανοίγει το Sys-Torming.")
                : r == Reach.NoDriver ? L.T("Processor: the driver PawnIO is missing. Install it from its own page, and this goes on by itself. The anti-cheat of FACEIT does not allow it.|Επεξεργαστής: λείπει ο οδηγός PawnIO. Εγκατάστησέ τον από τη σελίδα του, και συνεχίζω μόνος μου. Το anti-cheat του FACEIT δεν τον επιτρέπει.")
                : r == Reach.Refused ? L.T("Processor: without your yes to Windows I cannot read it.|Επεξεργαστής: χωρίς το «Ναι» σου στα Windows δεν μπορώ να τον διαβάσω.")
                : r == Reach.Failed ? L.T("Processor: the driver gives no answer.|Επεξεργαστής: ο οδηγός δεν απαντάει.")
                : r == Reach.Unknown ? L.T("Processor: I do not know how to read this one. While the free app Core Temp runs, it shows up here.|Επεξεργαστής: αυτόν δεν ξέρω να τον διαβάζω. Όσο τρέχει η δωρεάν εφαρμογή Core Temp, φαίνεται εδώ.")
                : r == Reach.Off && playing ? L.T("Processor: I ask Windows for it when you stop playing, not now.|Επεξεργαστής: θα τον ζητήσω από τα Windows όταν σταματήσεις να παίζεις, όχι τώρα.")
                : L.T("Processor: say yes when Windows asks. The first number follows in a moment.|Επεξεργαστής: πάτα «Ναι» όταν ρωτήσουν τα Windows. Ο πρώτος αριθμός έρχεται αμέσως μετά."));
            Text("CpuGoText", off ? L.T("Show it too|Δείξε και αυτόν") : r == Reach.NoDriver ? L.T("Open pawnio.eu|Άνοιξε το pawnio.eu") : r == Reach.Off ? L.T("Ask now|Ρώτα τώρα") : L.T("Ask again|Ρώτα ξανά"));
            Show("CpuGo", off || r == Reach.Off && playing || r == Reach.NoDriver || r == Reach.Refused || r == Reach.Failed);
        }

        void CpuGo()
        {
            Snapshot s = host.Last;
            if (!host.S.Welcomed) return;
            if (!host.S.ReadCpu) { host.Change(x => x.ReadCpu = true); host.AskAgain(); Load(); }
            else if (s != null && s.Reach == Reach.NoDriver) try { System.Diagnostics.Process.Start("https://pawnio.eu"); } catch (System.ComponentModel.Win32Exception) { Tell("PawnIO", "https://pawnio.eu"); } // the browser opens it, not Sys-Torming
            else host.AskAgain();
            Heat();
        }

        public void Happened(Happening h) { log.Insert(0, new LogLine(h)); while (log.Count > 100) log.RemoveAt(log.Count - 1); Show("NoLog", false); }
    }
}
