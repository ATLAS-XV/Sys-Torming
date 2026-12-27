// The second page: what is installed, what goes when you delete it, your yes, and how it went. The work itself is in Remove.cs.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace SysTorming
{
    public sealed class GoneLine
    {
        public Installed App { get; private set; }
        public ImageSource Icon { get; private set; }
        public string Id { get { return App.Id; } }
        public string Name { get { return App.Name; } }
        public string Size { get { return App.Size > 0 ? Fmt.Size(App.Size) : ""; } }
        public string Detail { get { string by = string.Join(" · ", new[] { App.Publisher, App.Version }.Where(x => x != "")); return App.Way == Way.Full ? by : L.T(App.Why); } }
        public string Button { get { return App.Way == Way.Full ? L.T("Delete|Διαγραφή") : App.Way == Way.Own ? L.T("Its own uninstaller|Δική της απεγκατάσταση") : L.T("Stays|Μένει"); } }
        public string ButtonName { get { return Button + ": " + App.Name; } }
        public bool Can { get { return App.Way != Way.Never; } }
        public GoneLine(Installed p, ImageSource icon) { App = p; Icon = icon; }
    }

    public sealed class TraceLine
    {
        public string Text { get; private set; }
        public string Size { get; private set; }
        public TraceLine(string text, string size) { Text = text; Size = size; }
    }

    sealed partial class Shell
    {
        List<GoneLine> gone; // null: not looked yet
        bool looking, stale, working; // working: it deletes now, and there is no way back
        Installed wiping;
        List<Trace> traces;

        void Uninstaller()
        {
            Get<TextBox>("GoneFind").TextChanged += delegate { Show("GoneHint", Get<TextBox>("GoneFind").Text == ""); ShowGone(); };
            foreach (string b in new[] { "GoneByName", "GoneBySize" }) Pick(b, ShowGone);
            Get<ItemsControl>("Gone").AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((o, a) =>
            {
                Button b = a.OriginalSource as Button;
                GoneLine l = b == null ? null : b.DataContext as GoneLine;
                if (l == null || !host.S.Welcomed) return;
                if (l.App.Way == Way.Full) Wipe(l); else Own(l.App);
            }));
            Get<CheckBox>("WipeData").Click += delegate { ShowWipe(); };
            Click("WipeYes", WipeNow);
            Click("WipeNo", WipeEnd);
            W.Activated += delegate { if (stale && Shown("PageGone") && !Shown("Wipe")) LookGone(); }; // back from an uninstaller
        }

        /// <summary>Off the window's thread, and back with the answer. Must: also when the window or the program closes meanwhile.</summary>
        void Job<T>(Func<T> work, Action<T> then, bool must = false)
        {
            new Thread(delegate()
            {
                T r = default(T);
                string wrong = null;
                try { r = work(); }
                catch (Exception ex) { wrong = ex.Message; Crash.Write(ex); }
                W.Dispatcher.BeginInvoke((Action)delegate
                {
                    if (wrong == null) { then(r); return; }
                    looking = working = false; wiping = null;
                    Show("Wipe", false); Get<Grid>("Main").IsEnabled = true;
                    Tell(L.T("Something went wrong|Κάτι πήγε στραβά"), wrong);
                });
            }) { IsBackground = !must, Name = "uninstall" }.Start();
        }

        // ---- the list
        void LookGone()
        {
            if (looking) return;
            looking = true; stale = false;
            Text("GoneNote", L.T("Looking at what is installed…|Κοιτάζω τι είναι εγκατεστημένο…"));
            Places at = host.Places;
            ImageSource none = Icons.Of("glyph:\uE74C");
            if (at == null) { looking = false; gone = Demo.Installed().Select(p => new GoneLine(p, Icons.Of(p.Icon))).ToList(); ShowGone(); return; }
            Job(() => Installs.All(at).Select(p => new GoneLine(p, Icons.Of(p.Icon) ?? none)).ToList(), all => { looking = false; gone = all; ShowGone(); });
        }

        void ShowGone()
        {
            if (gone == null) return;
            string find = Get<TextBox>("GoneFind").Text.Trim();
            IEnumerable<GoneLine> some = gone.Where(l => find == "" || L.Culture.CompareInfo.IndexOf(l.Name + " " + l.App.Publisher, find, System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0);
            if (Checked("GoneBySize")) some = some.OrderByDescending(l => l.App.Size);
            List<GoneLine> show = some.ToList();
            Get<ItemsControl>("Gone").ItemsSource = show;
            Text("GoneNote", find == "" ? (gone.Count == 1 ? L.T("1 app|1 εφαρμογή") : L.F("{0} apps|{0} εφαρμογές", gone.Count)) : L.F("{0} of {1}|{0} από {1}", show.Count, gone.Count));
        }

        /// <summary>Those that force could break something with: their own uninstaller, with its own windows.</summary>
        void Own(Installed p)
        {
            Question(L.F("Uninstall {0}?|Απεγκατάσταση: {0};", p.Name), L.T(p.Why) + ".\n\n" + L.T("I open its own uninstaller, and you go on from there.|Ανοίγω τον δικό της απεγκαταστάτη και συνεχίζεις από εκεί."), L.T("Open it|Άνοιγμα"), L.T("Cancel|Άκυρο"), yes =>
            {
                if (!yes || host.Places == null) return;
                if (host.LooksOnly) { Tell(p.Name, L.T("With trial settings this page only shows.|Με δοκιμαστικές ρυθμίσεις αυτή η σελίδα μόνο δείχνει.")); return; }
                stale = true;
                if (!Installs.OpenOwn(p)) Tell(L.T("It did not open|Δεν άνοιξε"), L.T("Try it from Windows Settings, Apps.|Δοκίμασε από τις Ρυθμίσεις των Windows, Εφαρμογές."));
            });
        }

        // ---- one program: what goes, your yes, and how it went
        void Wipe(GoneLine l)
        {
            Installed p = wiping = l.App;
            traces = null;
            Get<Image>("WipeIcon").Source = l.Icon;
            Text("WipeName", p.Name);
            Text("WipeSum", L.T("Looking everywhere for what belongs to it…|Ψάχνω παντού τι είναι δικό της…"));
            Get<ItemsControl>("WipeList").ItemsSource = null;
            foreach (string x in new[] { "WipeData", "WipeWarn", "WipeYes", "WipeFrame" }) Show(x, false);
            Check("WipeData", true);
            Get<Button>("WipeNo").IsEnabled = true;
            Text("WipeNoText", L.T("Cancel|Άκυρο"));
            Show("Wipe", true);
            Get<Grid>("Main").IsEnabled = false;
            W.Dispatcher.BeginInvoke((Action)delegate { Get<Button>("WipeNo").Focus(); }, System.Windows.Threading.DispatcherPriority.Input);
            Places at = host.Places;
            List<Installed> all = gone.Select(x => x.App).ToList();
            Job(() => at == null ? Demo.Traces(p) : Traces.Find(p, all, at), found => { if (wiping != p) return; traces = found; ShowWipe(); });
        }

        List<Trace> Chosen(bool data) { return traces.Where(t => data || !t.Data).ToList(); }

        static string Count(int n, string one, string many) { return n == 0 ? null : n == 1 ? L.T(one) : L.F(many, n); }

        void ShowWipe()
        {
            List<Trace> go = Chosen(Checked("WipeData"));
            long size = go.Sum(t => t.Size);
            string what = string.Join(", ", new[]
            {
                Count(go.Count(t => t.Sort == Sort.Folder), "1 folder|1 φάκελος", "{0} folders|{0} φάκελοι"), Count(go.Count(t => t.Sort == Sort.Key || t.Sort == Sort.Value || t.Sort == Sort.Path), "1 registry entry|1 καταχώριση μητρώου", "{0} registry entries|{0} καταχωρίσεις μητρώου"),
                Count(go.Count(t => t.Sort == Sort.File), "1 shortcut|1 συντόμευση", "{0} shortcuts|{0} συντομεύσεις"), Count(go.Count(t => t.Sort == Sort.Service), "1 service|1 υπηρεσία", "{0} services|{0} υπηρεσίες"),
                Count(go.Count(t => t.Sort == Sort.Task), "1 scheduled task|1 προγραμματισμένη εργασία", "{0} scheduled tasks|{0} προγραμματισμένες εργασίες"), Count(go.Count(t => t.Sort == Sort.Rule), "1 firewall entry|1 καταχώριση στο τείχος προστασίας", "{0} firewall entries|{0} καταχωρίσεις στο τείχος προστασίας")
            }.Where(x => x != null));
            Text("WipeSum", wiping.Package != null ? L.T("An app from the Microsoft Store. Windows removes it with its data.|Εφαρμογή από το Microsoft Store. Τα Windows την αφαιρούν μαζί με τα δεδομένα της.") : L.F("This goes: {0}|Φεύγουν: {0}", what) + (size > 0 ? ", " + Fmt.Size(size) : ""));
            Get<ItemsControl>("WipeList").ItemsSource = go.Select(t => new { T = t.Say(), S = t.Size }).GroupBy(t => t.T).Select(g => new TraceLine(g.Key, g.First().S > 0 ? Fmt.Size(g.First().S) : "")).ToList();
            Show("WipeFrame", go.Count > 0);
            Show("WipeData", traces.Any(t => t.Data));
            Text("WipeWarn", L.T("This cannot be undone. The app closes at once, and what you did not save in it is lost, as are projects or files that it keeps in these folders.|Δεν αναιρείται. Η εφαρμογή κλείνει αμέσως και ό,τι δεν έχεις αποθηκεύσει σε αυτήν χάνεται, όπως και έργα ή αρχεία που κρατάει μέσα σε αυτούς τους φακέλους.")
                + (host.Places != null && Plan.For(wiping, go, host.Places).NeedsAdmin ? L.T(" It is installed for everyone on this PC, so Windows asks you to allow it.| Είναι εγκατεστημένη για όλους σε αυτόν τον υπολογιστή, γι' αυτό τα Windows θα σου ζητήσουν άδεια.") : ""));
            Show("WipeWarn", true);
            Show("WipeYes", go.Count > 0);
        }

        void WipeEnd()
        {
            if (working) return;
            bool done = traces == null && wiping == null;
            wiping = null; traces = null;
            Show("Wipe", false);
            Get<Grid>("Main").IsEnabled = true;
            if (done) LookGone();
        }

        void WipeNow()
        {
            if (working || wiping == null || traces == null) return;
            Installed p = wiping;
            Places at = host.Places;
            if (host.LooksOnly && at != null && !at.Trial) { WipeEnd(); Tell(p.Name, L.T("With trial settings this page only shows.|Με δοκιμαστικές ρυθμίσεις αυτή η σελίδα μόνο δείχνει.")); return; }
            List<Trace> go = Chosen(Checked("WipeData"));
            working = true;
            foreach (string x in new[] { "WipeData", "WipeWarn", "WipeYes" }) Show(x, false);
            Get<Button>("WipeNo").IsEnabled = false;
            Text("WipeNoText", L.T("Deleting…|Διαγράφω…"));
            Action<string> say = s => W.Dispatcher.BeginInvoke((Action)delegate { if (working) Text("WipeSum", s + "…"); });
            string me = Keeper.Program;
            Job(() => at == null ? Demo.Wipe(p, go, say) : Helper.Go(Plan.For(p, go, at), at, me, say), o => Wiped(p, go, o), true);
        }

        void Wiped(Installed p, List<Trace> went, Outcome o)
        {
            working = false;
            Get<Button>("WipeNo").IsEnabled = true;
            Text("WipeNoText", L.T("Close|Κλείσιμο"));
            if (o.Refused)
            {
                Text("WipeSum", L.T("Nothing was changed: Windows was not allowed to go on.|Δεν άλλαξε τίποτα: δεν δόθηκε η άδεια στα Windows."));
                Text("WipeWarn", L.T("To delete it, press the button again and choose Yes when Windows asks.|Για να διαγραφεί, πάτα ξανά το κουμπί και διάλεξε Ναι όταν ρωτήσουν τα Windows."));
                Show("WipeWarn", true); Show("WipeYes", true);
                return;
            }
            wiping = null; traces = null; // so that closing this looks again at what is installed
            string freed = o.Freed >= 1 << 20 ? L.F(" {0} are free again.| Ελευθερώθηκαν {0}.", Fmt.Size(o.Freed)) : "";
            Text("WipeSum", (o.Left.Count == 0 ? L.T("It is gone, with everything on the list.|Έφυγε, μαζί με όλα όσα ήταν στη λίστα.") : L.T("Most of it is gone. This is still there:|Τα περισσότερα έφυγαν. Έμειναν αυτά:")) + freed);
            List<TraceLine> rest = o.Left.Distinct().Select(x => new TraceLine(x, "")).Concat(o.Later.Distinct().Select(x => new TraceLine(x, L.T("at the next restart|στην επανεκκίνηση")))).ToList();
            Get<ItemsControl>("WipeList").ItemsSource = rest;
            Show("WipeFrame", rest.Count > 0);
            string more = o.Left.Count > 0 ? L.T("Another program holds it open, or Windows protects it. Restart the PC and delete it again.|Το κρατάει ανοιχτό άλλο πρόγραμμα ή το προστατεύουν τα Windows. Κάνε επανεκκίνηση και διάγραψέ το ξανά.") : o.Later.Count > 0 ? L.T("Another program holds a part of it open. Windows deletes that by itself at the next restart.|Ένα κομμάτι το κρατάει ανοιχτό άλλο πρόγραμμα. Τα Windows το σβήνουν μόνα τους στην επόμενη επανεκκίνηση.") : "";
            Text("WipeWarn", more);
            Show("WipeWarn", more != "");
            Get<Button>("WipeNo").Focus();
            host.Note(new Happening { Kind = o.Left.Count == 0 ? Kind.Free : Kind.Problem, Title = L.F("{0} is deleted|Διαγράφηκε: {0}", p.Name), Detail = L.F("{0} of {1} traces are gone.|Έφυγαν {0} από {1} ίχνη.", o.Done, went.Count) + freed });
            Forget(went.Where(t => t.Sort == Sort.Folder).Select(t => t.Where).ToList());
        }

        /// <summary>Limits and priority of a program that is no longer there.</summary>
        void Forget(List<string> folders)
        {
            Func<Known, bool> was = k => folders.Any(f => Guard.Under(k.Path, f));
            Settings s = host.S;
            if (!s.Names.Values.Any(was) && !s.First.Values.Any(was)) return;
            host.Change(x =>
            {
                foreach (string k in x.Names.Where(n => was(n.Value)).Select(n => n.Key).ToList()) { x.Names.Remove(k); x.Limits.Remove(k); }
                foreach (string k in x.First.Where(n => was(n.Value)).Select(n => n.Key).ToList()) x.First.Remove(k);
            });
            Load();
        }
    }
}
