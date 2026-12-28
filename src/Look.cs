// What is drawn by hand: steel plates, the map of watts per app, the last hour, and the bars of energy.
// The plates come from Ram-Ming (MIT, ATLAS-XV), so that the two look like a family.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace SysTorming
{
    /// <summary>A text in the window: {a:S 'English|Greek'}</summary>
    [MarkupExtensionReturnType(typeof(string))]
    public sealed class S : MarkupExtension
    {
        readonly string both;
        public S(string both) { this.both = both; }
        public override object ProvideValue(IServiceProvider p) { return L.T(both); }
    }

    static class Paint
    {
        public static readonly Color VoltC = C("#FFC400"), CalmC = C("#39434D");
        public static readonly Brush Ink = B("#F2F5F7"), Dim = B("#9AA8B5"), Black = B("#0B0F13"), Volt = B("#FFC400"), Held = B("#4FA3DA"), Back = B("#0D1115"), Steel = B("#222B34"), Line = B("#2C3742"), Warn = B("#FF7A4D");
        public static readonly Typeface Bold = new Typeface(new FontFamily("Bahnschrift, Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Condensed);
        public static readonly Typeface Semi = new Typeface(new FontFamily("Bahnschrift, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.SemiCondensed);
        public static readonly Typeface Plain = new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

        public static Color C(string s) { return (Color)ColorConverter.ConvertFromString(s); }
        public static Brush B(string s) { return B(C(s)); }
        public static Brush B(Color c) { SolidColorBrush b = new SolidColorBrush(c); b.Freeze(); return b; }
        public static Pen P(Brush b, double w) { Pen p = new Pen(b, w) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; p.Freeze(); return p; }

        /// <summary>One hue, from steel to volt: more watts, brighter.</summary>
        public static Color Heat(double watts)
        {
            double t = Math.Min(1, Math.Sqrt(Math.Max(0, watts) / 25));
            return Color.FromRgb((byte)(CalmC.R + (VoltC.R - CalmC.R) * t), (byte)(CalmC.G + (VoltC.G - CalmC.G) * t), (byte)(CalmC.B + (VoltC.B - CalmC.B) * t));
        }

        public static Brush TextOn(Color c)
        {
            Func<byte, double> l = v => { double x = v / 255.0; return x <= .04045 ? x / 12.92 : Math.Pow((x + .055) / 1.055, 2.4); };
            return .2126 * l(c.R) + .7152 * l(c.G) + .0722 * l(c.B) > .19 ? Black : Ink;
        }

        public static FormattedText T(Visual v, string s, Typeface f, double size, Brush b) { return new FormattedText(s, L.Culture, FlowDirection.LeftToRight, f, size, b, VisualTreeHelper.GetDpi(v).PixelsPerDip); }

        /// <summary>A plate with two corners cut off, like armour.</summary>
        public static Geometry Cut(Rect r, double cut)
        {
            cut = Math.Max(0, Math.Min(cut, Math.Min(r.Width, r.Height) * 0.45));
            return Poly(true, r.Left, r.Top, r.Right - cut, r.Top, r.Right, r.Top + cut, r.Right, r.Bottom, r.Left + cut, r.Bottom, r.Left, r.Bottom - cut);
        }

        public static Geometry Poly(bool closed, params double[] xy)
        {
            StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext c = g.Open())
            {
                c.BeginFigure(new Point(xy[0], xy[1]), closed, closed);
                for (int i = 2; i < xy.Length; i += 2) c.LineTo(new Point(xy[i], xy[i + 1]), true, true);
            }
            g.Freeze();
            return g;
        }

        /// <summary>A small label beside the mouse that stays inside the picture.</summary>
        public static void Tip(DrawingContext d, FrameworkElement on, string text, double x, double top)
        {
            FormattedText t = T(on, text, Plain, 12, Ink);
            double left = x + 12;
            if (left + t.Width + 20 > on.ActualWidth) left = Math.Max(0, x - t.Width - 32);
            d.DrawRectangle(B("#2A343E"), new Pen(B("#4B5866"), 1), new Rect(left, top, t.Width + 20, t.Height + 12));
            d.DrawText(t, new Point(left + 10, top + 6));
        }

        /// <summary>A round number above the highest value, and how far apart the lines are.</summary>
        public static double Step(double max) { double p = Math.Pow(10, Math.Floor(Math.Log10(Math.Max(1e-6, max)))), r = max / p; return r > 5 ? 2 * p : r > 2 ? p : r > 1 ? p / 2 : p / 5; }
    }

    public sealed class Plate : Decorator
    {
        public static readonly DependencyProperty FillProperty = DependencyProperty.Register("Fill", typeof(Brush), typeof(Plate), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty CutProperty = DependencyProperty.Register("Cut", typeof(double), typeof(Plate), new FrameworkPropertyMetadata(10.0, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty EdgeProperty = DependencyProperty.Register("Edge", typeof(Brush), typeof(Plate), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
        public Brush Edge { get { return (Brush)GetValue(EdgeProperty); } set { SetValue(EdgeProperty, value); } }
        public Brush Fill { get { return (Brush)GetValue(FillProperty); } set { SetValue(FillProperty, value); } }
        public double Cut { get { return (double)GetValue(CutProperty); } set { SetValue(CutProperty, value); } }
        protected override void OnRender(DrawingContext d) { Rect r = new Rect(RenderSize); if (Edge != null && r.Width > 4 && r.Height > 4) r.Inflate(-1, -1); d.DrawGeometry(Fill, Edge == null ? null : Paint.P(Edge, 2), Paint.Cut(r, Cut)); }
    }

    /// <summary>Which part of the PC uses how much: one bar each, with its name and its watts.</summary>
    public sealed class Parts : FrameworkElement
    {
        Power p;
        string shown;
        public void Show(Power power)
        {
            p = power;
            string now = string.Join(", ", Rows().Select(r => r.Item1 + " " + r.Item3));
            if (now == shown) return; // drawing the same again only costs power
            AutomationProperties.SetName(this, shown = now);
            InvalidateVisual();
        }

        List<Tuple<string, double, string>> Rows()
        {
            List<Tuple<string, double, string>> r = new List<Tuple<string, double, string>>();
            if (p == null) return r;
            Action<string, double, bool> add = (n, w, known) => r.Add(Tuple.Create(L.T(n), w, (known ? "" : "≈ ") + Fmt.Watts(w)));
            add("Processor|Επεξεργαστής", p.Cpu, p.CpuMeasured);
            if (p.HasCard) add(p.CardChip ? "Graphics chip|Τσιπ γραφικών" : "Graphics card|Κάρτα γραφικών", p.Card, p.CardMeasured);
            add("RAM|RAM", p.Ram, p.CpuMeasured);
            add("Screen, board, disks|Οθόνη, πλακέτα, δίσκοι", p.Rest, p.FromBattery);
            if (p.Loss > 0) add("Lost in the charger|Απώλειες τροφοδοτικού", p.Loss, false);
            return r;
        }

        protected override void OnRender(DrawingContext d)
        {
            List<Tuple<string, double, string>> rows = Rows();
            if (rows.Count == 0 || ActualWidth < 60) return;
            double h = Math.Min(46, ActualHeight / rows.Count), max = Math.Max(20, rows.Max(r => r.Item2));
            for (int i = 0; i < rows.Count; i++)
            {
                double y = i * h;
                FormattedText name = Paint.T(this, rows[i].Item1, Paint.Plain, 13, Paint.Dim), watts = Paint.T(this, rows[i].Item3, Paint.Semi, 15, Paint.Ink);
                name.MaxTextWidth = Math.Max(10, ActualWidth - watts.Width - 10); name.MaxLineCount = 1; name.Trimming = TextTrimming.CharacterEllipsis;
                d.DrawText(name, new Point(0, y + 1));
                d.DrawText(watts, new Point(ActualWidth - watts.Width, y));
                d.DrawRectangle(Paint.Steel, null, new Rect(0, y + 22, ActualWidth, 6));
                d.DrawRectangle(Paint.Volt, null, new Rect(0, y + 22, Math.Max(2, ActualWidth * rows[i].Item2 / max), 6));
            }
        }
    }

    /// <summary>What the programs use, as one picture: the bigger the plate, the more watts.</summary>
    public sealed class Map : FrameworkElement
    {
        sealed class Tile { public string Key, Name, Tip; public double Watts; public bool Held, Can, Gone; public Rect From, To, Now; }

        const double Move = .5;
        readonly Dictionary<string, Tile> tiles = new Dictionary<string, Tile>();
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly ToolTip tip = new ToolTip();
        IList<Row> shown;
        Tile over;
        double start = -10;
        bool running;
        public event Action<string> Picked;
        string chosen;
        public void Choose(string key) { if (key != chosen) { chosen = key; InvalidateVisual(); } }

        public Map()
        {
            ClipToBounds = true;
            ToolTip = tip;
            ToolTipService.SetInitialShowDelay(this, 150);
            Unloaded += delegate { Run(false); };
            SizeChanged += delegate { if (shown != null) Place(shown, false); };
        }

        void Run(bool on)
        {
            if (on == running) return;
            running = on;
            if (on) CompositionTarget.Rendering += Frame; else CompositionTarget.Rendering -= Frame;
        }

        /// <param name="move">the plates may glide to their new places; not when nobody is looking, because that costs the most</param>
        public void Show(IList<Row> rows, bool move)
        {
            foreach (string k in slow.Keys.Where(k => rows.All(r => r.Key != k)).ToList()) slow.Remove(k);
            foreach (Row r in rows) { double v; slow[r.Key] = !slow.TryGetValue(r.Key, out v) || r.Watts > 2 * v + 1 || r.Watts < v / 2 - 1 ? r.Watts : v + (r.Watts - v) * .3; }
            if (shown != null && ActualWidth >= 50 && ActualHeight >= 50 && Still(rows)) return;
            Place(rows, move && SystemParameters.ClientAreaAnimation && shown != null);
        }

        // The sizes follow the watts calmly, and what is small does not come and go all the time: easier to read, and cheaper to draw.
        readonly Dictionary<string, double> slow = new Dictionary<string, double>();
        double Size(Row r) { double v; return slow.TryGetValue(r.Key, out v) ? v : r.Watts; }
        List<Row> Top(IList<Row> all) { return all.Where(r => Size(r) >= (tiles.ContainsKey(r.Key) ? .06 : .2)).OrderByDescending(r => Size(r)).Take(14).ToList(); }

        void Place(IList<Row> all, bool animate)
        {
            shown = all;
            if (ActualWidth < 50 || ActualHeight < 50) return;
            List<Row> rows = Top(all);
            List<Rect> rects = Squares(rows.Select(r => Size(r)).ToList(), new Rect(0, 0, ActualWidth, ActualHeight));
            HashSet<string> live = new HashSet<string>();
            for (int i = 0; i < rows.Count; i++)
            {
                Row r = rows[i];
                Tile t;
                live.Add(r.Key);
                if (!tiles.TryGetValue(r.Key, out t)) tiles[r.Key] = t = new Tile { Key = r.Key, Now = animate ? new Rect(rects[i].X + rects[i].Width / 2, rects[i].Y + rects[i].Height / 2, 0, 0) : rects[i] };
                t.Name = r.Name; t.Watts = r.Watts; t.Held = r.Held; t.Can = Can(r); t.Tip = r.Status; t.Gone = false;
                t.From = animate ? t.Now : rects[i]; t.To = rects[i];
                if (!animate) t.Now = rects[i];
            }
            foreach (Tile t in tiles.Values.Where(t => !live.Contains(t.Key)).ToList())
            {
                if (!animate) { tiles.Remove(t.Key); continue; }
                t.Gone = true; t.From = t.Now;
                t.To = new Rect(t.Now.X + t.Now.Width / 2, t.Now.Y + t.Now.Height / 2, 0, 0);
            }
            AutomationProperties.SetName(this, L.T("Watts for each app|Watt ανά εφαρμογή") + ". " + string.Join(", ", rows.Select(r => r.Name + " " + Fmt.Watts(r.Watts))));
            if (over != null && !tiles.ContainsKey(over.Key)) Over(null); else if (over != null) Tell(over);
            start = animate ? clock.Elapsed.TotalSeconds : -10;
            if (animate) Run(true);
            InvalidateVisual();
        }

        /// <summary>Nothing moved that anyone would notice: the plates stay where they are, and are drawn again only when a number changed.</summary>
        bool Still(IList<Row> all)
        {
            List<Row> rows = Top(all);
            if (rows.Count == 0 || rows.Count != tiles.Count) return false;
            List<Rect> rects = Squares(rows.Select(r => Size(r)).ToList(), new Rect(0, 0, ActualWidth, ActualHeight));
            for (int i = 0; i < rows.Count; i++)
            {
                Tile t;
                if (!tiles.TryGetValue(rows[i].Key, out t) || t.Gone) return false;
                Rect a = t.To, b = rects[i];
                if (Math.Abs(a.X - b.X) > 14 || Math.Abs(a.Y - b.Y) > 14 || Math.Abs(a.Width - b.Width) > 14 || Math.Abs(a.Height - b.Height) > 14) return false;
            }
            bool changed = false;
            foreach (Row r in rows)
            {
                Tile t = tiles[r.Key];
                if (Fmt.Watts(t.Watts) != Fmt.Watts(r.Watts) || t.Held != r.Held) { changed = true; t.Watts = r.Watts; t.Held = r.Held; }
                t.Tip = r.Status; t.Can = Can(r);
            }
            if (changed) InvalidateVisual();
            return true;
        }
        static bool Can(Row r) { return r.MayFirst || r.Lock == ""; }

        /// <summary>Squarified treemap: pieces as close to square as possible, area by size.</summary>
        static List<Rect> Squares(List<double> v, Rect box)
        {
            List<Rect> done = new List<Rect>();
            double sum = v.Sum(), area = box.Width * box.Height;
            if (sum <= 0 || area <= 0) { while (done.Count < v.Count) done.Add(new Rect(box.TopLeft, new Size(0, 0))); return done; }
            List<double> a = v.Select(x => x / sum * area).ToList();
            int i = 0;
            while (i < a.Count)
            {
                double side = Math.Min(box.Width, box.Height), rowSum = 0, best = double.MaxValue;
                int n = 0;
                while (i + n < a.Count)
                {
                    double s = rowSum + a[i + n], worst = Math.Max(side * side * a[i] / (s * s), s * s / (side * side * a[i + n]));
                    if (n > 0 && worst > best) break;
                    best = worst; rowSum = s; n++;
                }
                double thick = side > 0 ? rowSum / side : 0, at = 0;
                bool tall = box.Width >= box.Height;
                for (int j = 0; j < n; j++)
                {
                    double len = thick > 0 ? a[i + j] / thick : 0;
                    done.Add(tall ? new Rect(box.X, box.Y + at, thick, len) : new Rect(box.X + at, box.Y, len, thick));
                    at += len;
                }
                box = tall ? new Rect(box.X + thick, box.Y, Math.Max(0, box.Width - thick), box.Height) : new Rect(box.X, box.Y + thick, box.Width, Math.Max(0, box.Height - thick));
                i += n;
            }
            return done;
        }

        bool skip;
        void Frame(object o, EventArgs e)
        {
            if (skip = !skip) return; // every second picture is smooth enough, for half the work
            double p = Math.Min(1, Math.Max(0, (clock.Elapsed.TotalSeconds - start) / Move)), k = 1 - Math.Pow(1 - p, 4);
            foreach (Tile t in tiles.Values.ToList())
            {
                t.Now = new Rect(t.From.X + (t.To.X - t.From.X) * k, t.From.Y + (t.To.Y - t.From.Y) * k, Math.Max(0, t.From.Width + (t.To.Width - t.From.Width) * k), Math.Max(0, t.From.Height + (t.To.Height - t.From.Height) * k));
                if (p >= 1 && t.Gone) tiles.Remove(t.Key);
            }
            InvalidateVisual();
            if (p >= 1) Run(false);
        }

        protected override void OnRender(DrawingContext d)
        {
            d.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); // so the mouse is felt everywhere
            if (shown != null && tiles.Count == 0)
            {
                d.DrawGeometry(Paint.B("#151B21"), null, Paint.Cut(new Rect(RenderSize), 12));
                d.DrawText(Paint.T(this, L.T("All quiet: no app is working now|Ησυχία: καμία εφαρμογή δεν δουλεύει τώρα"), Paint.Plain, 13, Paint.Dim), new Point(14, 12));
            }
            foreach (Tile t in tiles.Values)
            {
                Rect r = t.Now;
                if (r.Width < 3 || r.Height < 3) continue;
                r = new Rect(r.X + 1, r.Y + 1, Math.Max(0, r.Width - 2), Math.Max(0, r.Height - 2));
                Color c = Paint.Heat(t.Watts);
                Brush ink = Paint.TextOn(c);
                Geometry g = Paint.Cut(r, 12);
                d.DrawGeometry(Paint.B(c), null, g);
                if (t.Held && r.Height > 14 && r.Width > 30) { d.PushClip(g); d.DrawRectangle(Paint.Held, null, new Rect(r.X, r.Bottom - 5, r.Width, 5)); d.Pop(); }
                if (t == over) d.DrawGeometry(Paint.B(Color.FromArgb(40, 255, 255, 255)), null, g);
                if (t.Key == chosen && r.Width > 8 && r.Height > 8) d.DrawGeometry(null, Paint.P(Paint.Ink, 2), Paint.Cut(new Rect(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2), 11));
                double size = Math.Min(19, Math.Max(13, Math.Sqrt(r.Width * r.Height) / 9)), pad = r.Width < 90 ? 7 : 10;
                FormattedText name = Paint.T(this, t.Name, Paint.Semi, size, ink), watts = Paint.T(this, Fmt.Watts(t.Watts), Paint.Semi, Math.Max(12, size - 3), ink);
                if (r.Width < 46 || name.Height + 2 * pad > r.Height) continue; // the tip has it
                name.MaxTextWidth = Math.Max(1, r.Width - 2 * pad); name.MaxLineCount = 1; name.Trimming = TextTrimming.CharacterEllipsis;
                d.DrawText(name, new Point(r.X + pad, r.Y + pad - 2));
                if (watts.Width + 2 * pad <= r.Width && name.Height + watts.Height + 2 * pad <= r.Height + 2) d.DrawText(watts, new Point(r.X + pad, r.Y + pad - 2 + name.Height));
            }
        }

        void Tell(Tile t)
        {
            StackPanel p = new StackPanel();
            p.Children.Add(new TextBlock { Text = t.Name + "  " + Fmt.Watts(t.Watts), FontWeight = FontWeights.SemiBold });
            p.Children.Add(new TextBlock { Text = t.Tip, Foreground = Paint.Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            if (t.Can) p.Children.Add(new TextBlock { Text = L.T("Click to choose it|Κλικ για να τη διαλέξεις"), Foreground = Paint.Dim, Margin = new Thickness(0, 6, 0, 0) });
            tip.Content = p;
        }

        void Over(Tile t)
        {
            if (t == over) return;
            over = t;
            Cursor = t != null && t.Can ? Cursors.Hand : Cursors.Arrow;
            tip.IsOpen = false;
            tip.Visibility = t == null ? Visibility.Collapsed : Visibility.Visible;
            if (t != null) { Tell(t); tip.PlacementTarget = this; tip.Placement = System.Windows.Controls.Primitives.PlacementMode.Mouse; tip.IsOpen = true; }
            InvalidateVisual();
        }

        protected override void OnMouseMove(MouseEventArgs e) { Point p = e.GetPosition(this); Over(tiles.Values.FirstOrDefault(t => !t.Gone && t.Now.Contains(p))); }
        protected override void OnMouseLeave(MouseEventArgs e) { Over(null); }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (over == null || !over.Can || Picked == null) return;
            tip.IsOpen = false;
            Picked(over.Key);
        }
    }

    public struct Sample { public DateTime At; public double Watts; }

    /// <summary>Watts in the last hour.</summary>
    public sealed class Hour : FrameworkElement
    {
        IList<Sample> data = new Sample[0];
        double mouse = -1;
        DateTime shown;
        const double Left = 44, Bottom = 24, Top = 6, Right = 8;

        public void Show(IList<Sample> samples)
        {
            DateTime last = samples.Count == 0 ? default(DateTime) : samples[samples.Count - 1].At;
            if (samples == data && last == shown) return;
            data = samples; shown = last;
            InvalidateVisual();
        }
        protected override void OnMouseMove(MouseEventArgs e) { mouse = e.GetPosition(this).X; InvalidateVisual(); }
        protected override void OnMouseLeave(MouseEventArgs e) { mouse = -1; InvalidateVisual(); }

        protected override void OnRender(DrawingContext d)
        {
            double w = ActualWidth - Left - Right, h = ActualHeight - Top - Bottom;
            if (w < 40 || h < 30) return;
            d.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            DateTime now = DateTime.Now, start = now.AddHours(-1);
            List<Sample> mine = data.Where(s => s.At >= start).ToList();
            double max = mine.Count == 0 ? 50 : Math.Max(10, mine.Max(s => s.Watts)), step = Paint.Step(max);
            max = Math.Ceiling(max * 1.02 / step) * step;
            Func<DateTime, double> X = t => Left + w * (t - start).TotalMinutes / 60;
            Func<double, double> Y = v => Top + h * (1 - v / max);
            for (double v = 0; v <= max + .01; v += step)
            {
                double y = Math.Round(Y(v)) + .5;
                d.DrawLine(new Pen(Paint.Line, 1), new Point(Left, y), new Point(Left + w, y));
                FormattedText t = Paint.T(this, v.ToString("0.#", L.Culture) + (v == 0 ? "" : " W"), Paint.Plain, 11, Paint.Dim);
                d.DrawText(t, new Point(Left - 8 - t.Width, y - t.Height / 2));
            }
            foreach (int m in new[] { 60, 30, 0 })
            {
                FormattedText t = Paint.T(this, m == 0 ? L.T("now|τώρα") : L.F("{0} min ago|πριν {0} λεπτά", m), Paint.Plain, 11, Paint.Dim);
                double x = X(now.AddMinutes(-m));
                d.DrawText(t, new Point(m == 60 ? x : m == 0 ? x - t.Width : x - t.Width / 2, Top + h + 7));
            }
            if (mine.Count == 0) return;
            // where the PC slept or the program was closed there is a gap, not a line
            List<List<Point>> runs = new List<List<Point>>();
            for (int i = 0; i < mine.Count; i++)
            {
                if (i == 0 || (mine[i].At - mine[i - 1].At).TotalSeconds > 40) runs.Add(new List<Point>());
                runs[runs.Count - 1].Add(new Point(X(mine[i].At), Y(mine[i].Watts)));
            }
            foreach (List<Point> run in runs.Where(r => r.Count > 1))
            {
                double[] xy = run.SelectMany(p => new[] { p.X, p.Y }).ToArray();
                d.DrawGeometry(Paint.B(Color.FromArgb(26, 255, 196, 0)), null, Paint.Poly(true, xy.Concat(new[] { run.Last().X, Top + h, run[0].X, Top + h }).ToArray()));
                d.DrawGeometry(null, Paint.P(Paint.Volt, 2), Paint.Poly(false, xy));
            }
            Sample at = mouse < 0 ? mine.Last() : mine.OrderBy(s => Math.Abs(X(s.At) - mouse)).First();
            Point dot = new Point(X(at.At), Y(at.Watts));
            if (mouse >= 0) d.DrawLine(new Pen(Paint.Dim, 1), new Point(dot.X, Top), new Point(dot.X, Top + h));
            d.DrawEllipse(Paint.Volt, new Pen(Paint.Back, 2), dot, 5.5, 5.5);
            if (mouse >= 0) Paint.Tip(d, this, at.At.ToString("HH:mm") + "   " + Fmt.Watts(at.Watts), dot.X, Top + 4);
        }
    }

    /// <summary>How warm it was in each hour, day or month: a bar from the lowest to the highest, with the average on it.</summary>
    public sealed class Thermo : FrameworkElement
    {
        IList<Slot> data = new Slot[0];
        string form = "HH:mm";
        int every = 4;
        double mouse = -1;
        const double Left = 48, Bottom = 24, Top = 8;

        public void Show(IList<Slot> slots, string format, int labelEvery)
        {
            data = slots; form = format; every = labelEvery;
            AutomationProperties.SetName(this, string.Join(", ", slots.Where(s => s.Range != null).Select(s => s.At.ToString(form, L.Culture) + " " + Fmt.Degrees(s.Range.Min, s.Range.Max))));
            InvalidateVisual();
        }
        protected override void OnMouseMove(MouseEventArgs e) { mouse = e.GetPosition(this).X; InvalidateVisual(); }
        protected override void OnMouseLeave(MouseEventArgs e) { mouse = -1; InvalidateVisual(); }

        protected override void OnRender(DrawingContext d)
        {
            double w = ActualWidth - Left, h = ActualHeight - Top - Bottom;
            if (w < 60 || h < 40 || data.Count == 0) return;
            d.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            List<Range> known = data.Where(s => s.Range != null).Select(s => s.Range).ToList();
            double low = known.Count == 0 ? 20 : Math.Floor((known.Min(r => r.Min) - 2) / 10) * 10, high = known.Count == 0 ? 80 : Math.Ceiling((known.Max(r => r.Max) + 2) / 10) * 10, step = high - low > 50 ? 20 : high - low > 20 ? 10 : 5, slot = w / data.Count;
            Func<double, double> Y = c => Top + h * (1 - (c - low) / (high - low));
            for (double v = low; v <= high + .01; v += step)
            {
                double y = Math.Round(Y(v)) + .5;
                d.DrawLine(new Pen(Paint.Line, 1), new Point(Left, y), new Point(Left + w, y));
                FormattedText t = Paint.T(this, Fmt.Degrees(v), Paint.Plain, 11, Paint.Dim);
                d.DrawText(t, new Point(Left - 8 - t.Width, y - t.Height / 2));
            }
            int over = mouse < Left ? -1 : Math.Min(data.Count - 1, (int)((mouse - Left) / slot));
            for (int i = 0; i < data.Count; i++)
            {
                double x = Left + i * slot, b = Math.Min(20, slot - 3), left = x + (slot - b) / 2;
                Range r = data[i].Range;
                if (i == over) d.DrawRectangle(Paint.B(Color.FromArgb(18, 255, 255, 255)), null, new Rect(x, Top, slot, h));
                if (r != null)
                {
                    double top = Y(r.Max), tall = Math.Max(3, Y(r.Min) - top), mid = Math.Max(top + 1, Math.Min(top + tall - 1, Y(r.Average)));
                    d.DrawRectangle(Paint.B(Color.FromArgb((byte)(i == over ? 150 : 110), 255, 196, 0)), null, new Rect(left, top, b, tall));
                    d.DrawRectangle(Paint.Volt, null, new Rect(left, mid - 1, b, 2));
                }
                if ((data.Count - 1 - i) % every != 0) continue;
                FormattedText t = Paint.T(this, data[i].At.ToString(form, L.Culture), Paint.Plain, 11, Paint.Dim);
                d.DrawText(t, new Point(Math.Max(Left, Math.Min(ActualWidth - t.Width, x + (slot - t.Width) / 2)), Top + h + 7));
            }
            if (over < 0) return;
            Slot hit = data[over];
            Paint.Tip(d, this, hit.At.ToString(form, L.Culture) + "   " + (hit.Range == null ? L.T("nothing known|τίποτα γνωστό") : Fmt.Degrees(hit.Range.Min, hit.Range.Max) + L.F(", average {0}|, μέσος όρος {0}", Fmt.Degrees(hit.Range.Average))), Left + (over + .5) * slot, Top + 4);
        }
    }

    /// <summary>Energy per hour, day or month.</summary>
    public sealed class Bars : FrameworkElement
    {
        IList<Bar> data = new Bar[0];
        Settings s = new Settings();
        string form = "HH:mm";
        int every = 3;
        double mouse = -1;
        const double Left = 62, Bottom = 24, Top = 8;

        public void Show(IList<Bar> bars, string format, int labelEvery, Settings settings)
        {
            data = bars; form = format; every = labelEvery; s = settings;
            AutomationProperties.SetName(this, string.Join(", ", bars.Where(b => b.Wh > 0).Select(b => b.At.ToString(form, L.Culture) + " " + Fmt.Kwh(b.Wh))));
            InvalidateVisual();
        }
        protected override void OnMouseMove(MouseEventArgs e) { mouse = e.GetPosition(this).X; InvalidateVisual(); }
        protected override void OnMouseLeave(MouseEventArgs e) { mouse = -1; InvalidateVisual(); }

        protected override void OnRender(DrawingContext d)
        {
            double w = ActualWidth - Left, h = ActualHeight - Top - Bottom;
            if (w < 60 || h < 40 || data.Count == 0) return;
            d.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            double top = Math.Max(.01, data.Max(b => b.Wh) / 1000), step = Paint.Step(top), max = Math.Ceiling(top * 1.02 / step) * step, slot = w / data.Count;
            for (double v = 0; v <= max + step / 100; v += step)
            {
                double y = Math.Round(Top + h * (1 - v / max)) + .5;
                d.DrawLine(new Pen(Paint.Line, 1), new Point(Left, y), new Point(Left + w, y));
                FormattedText t = Paint.T(this, v == 0 ? "0" : v.ToString("0.###", L.Culture) + " kWh", Paint.Plain, 11, Paint.Dim);
                d.DrawText(t, new Point(Left - 8 - t.Width, y - t.Height / 2));
            }
            int over = mouse < Left ? -1 : Math.Min(data.Count - 1, (int)((mouse - Left) / slot));
            for (int i = 0; i < data.Count; i++)
            {
                double x = Left + i * slot, tall = h * data[i].Wh / 1000 / max;
                if (i == over) d.DrawRectangle(Paint.B(Color.FromArgb(18, 255, 255, 255)), null, new Rect(x, Top, slot, h));
                if (data[i].Wh > 0) { double b = Math.Min(26, slot - 2); d.DrawRectangle(i == over ? Paint.B("#FFD84D") : Paint.Volt, null, new Rect(x + (slot - b) / 2, Top + h - Math.Max(1, tall), b, Math.Max(1, tall))); }
                if ((data.Count - 1 - i) % every != 0) continue;
                FormattedText t = Paint.T(this, data[i].At.ToString(form, L.Culture), Paint.Plain, 11, Paint.Dim);
                d.DrawText(t, new Point(Math.Max(Left, Math.Min(ActualWidth - t.Width, x + slot / 2 - t.Width / 2)), Top + h + 7));
            }
            if (over < 0) return;
            Bar o = data[over];
            Paint.Tip(d, this, o.At.ToString(form, L.Culture) + "   " + Fmt.Kwh(o.Wh) + "   " + Fmt.Cost(o.Wh, s) + (o.Hours > .02 ? "\n" + L.F("on for {0:0.0} hours, {1} on average|{0:0.0} ώρες ανοιχτό, {1} μέσος όρος", o.Hours, Fmt.Watts(o.Wh / o.Hours)) : ""), Left + (over + .5) * slot, Top + 2);
        }
    }
}
