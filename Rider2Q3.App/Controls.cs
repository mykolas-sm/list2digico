using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace Rider2Q3.App
{
    static class Draw
    {
        static readonly Typeface Face = new Typeface(Ui.Font);

        public static void Text(DrawingContext g, string s, double x, double y, double size, IBrush b, double align = 0, FontWeight w = FontWeight.Normal)
        {
            var ft = new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Face.FontFamily, FontStyle.Normal, w), size, b);
            g.DrawText(ft, new Point(x - ft.Width * align, y));
        }

        public static StreamGeometry Poly(IList<Point> pts, bool close)
        {
            var geo = new StreamGeometry();
            using (var c = geo.Open())
            {
                c.BeginFigure(pts[0], close);
                for (int i = 1; i < pts.Count; i++) c.LineTo(pts[i]);
                c.EndFigure(close);
            }
            return geo;
        }

        public static StreamGeometry Arc(Point c, double r, double a0, double a1)
        {
            var geo = new StreamGeometry();
            Func<double, Point> at = a => new Point(c.X + r * Math.Cos(a * Math.PI / 180), c.Y + r * Math.Sin(a * Math.PI / 180));
            using (var k = geo.Open())
            {
                if (a1 < a0) { var t = a0; a0 = a1; a1 = t; }
                k.BeginFigure(at(a0), false);
                k.ArcTo(at(a1), new Size(r, r), 0, a1 - a0 > 180, SweepDirection.Clockwise);
                k.EndFigure(false);
            }
            return geo;
        }

        public static Color Alpha(Color c, byte a) { return Color.FromArgb(a, c.R, c.G, c.B); }
    }

    /// <summary>Rotary encoder: drag up/down (Shift = fine), wheel, double-click = default.</summary>
    public class Knob : Control
    {
        public string Label = "";
        public double Min, Max, Default, Step;
        public bool Log;
        public Color Ring = Color.Parse("#5CB8FF");
        public Func<double, string> Format = v => v.ToString("0", CultureInfo.InvariantCulture);
        public event Action<double> ValueChanged;
        double _v;
        Point _start; double _startNorm; bool _drag;

        public Knob(string label, double min, double max, double def, bool log = false, double step = 0)
        {
            Label = label; Min = min; Max = max; Default = def; Log = log; Step = step; _v = def;
            Width = 58; Height = 74;
            Cursor = new Cursor(StandardCursorType.SizeNorthSouth);
            ToolTip.SetTip(this, "Drag up / down (Shift = fine), mouse wheel, double-click = default");
        }

        public double Value { get { return _v; } }

        /// <summary>Sets the value without raising ValueChanged.</summary>
        public void Set(double v) { _v = Clamp(v); InvalidateVisual(); }

        double Clamp(double v)
        {
            v = Math.Max(Min, Math.Min(Max, v));
            if (Step > 0) v = Math.Round(v / Step) * Step;
            return v;
        }

        double Norm(double v) { return Log ? Math.Log(v / Min) / Math.Log(Max / Min) : (v - Min) / (Max - Min); }
        double FromNorm(double n) { n = Math.Max(0, Math.Min(1, n)); return Log ? Min * Math.Pow(Max / Min, n) : Min + n * (Max - Min); }

        void Change(double v)
        {
            v = Clamp(v);
            if (Math.Abs(v - _v) < 1e-9) return;
            _v = v; InvalidateVisual();
            var h = ValueChanged; if (h != null) h(v);
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            if (!IsEnabled) return;
            if (e.ClickCount == 2) { Change(Default); e.Handled = true; return; }
            _drag = true; _start = e.GetPosition(this); _startNorm = Norm(_v);
            e.Pointer.Capture(this); e.Handled = true;
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            if (!_drag) return;
            var p = e.GetPosition(this);
            double k = (e.KeyModifiers & KeyModifiers.Shift) != 0 ? 0.0015 : 0.006;
            Change(FromNorm(_startNorm + (_start.Y - p.Y) * k));
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e) { _drag = false; e.Pointer.Capture(null); }

        protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
        {
            if (!IsEnabled) return;
            double n = Norm(_v) + (e.Delta.Y > 0 ? 1 : -1) * ((e.KeyModifiers & KeyModifiers.Shift) != 0 ? 0.005 : 0.025);
            var v = FromNorm(n);
            if (Step > 0 && Math.Abs(Clamp(v) - _v) < 1e-9) v = _v + Math.Sign(e.Delta.Y) * Step;
            Change(v);
            e.Handled = true;
        }

        public override void Render(DrawingContext g)
        {
            double w = Bounds.Width;
            var c = new Point(w / 2, 34);
            double r = 17;
            var dim = IsEnabled ? Ui.Dim : new SolidColorBrush(Color.Parse("#4A4E5C"));
            Draw.Text(g, Label.ToUpperInvariant(), w / 2, 0, 9.5, dim, 0.5, FontWeight.SemiBold);
            g.DrawGeometry(null, new Pen(new SolidColorBrush(Color.Parse("#2A2D37")), 4, lineCap: PenLineCap.Round), Draw.Arc(c, r, 135, 405));
            double n = Norm(_v), a = 135 + 270 * n;
            double a0 = Min < 0 && Max > 0 && !Log ? 135 + 270 * Norm(0) : 135;
            var ring = IsEnabled ? Ring : Color.Parse("#4A4E5C");
            if (Math.Abs(a - a0) > 0.5) g.DrawGeometry(null, new Pen(new SolidColorBrush(ring), 4, lineCap: PenLineCap.Round), Draw.Arc(c, r, a0, a));
            g.DrawEllipse(new SolidColorBrush(Color.Parse("#1F2128")), new Pen(new SolidColorBrush(Color.Parse("#343846")), 1), c, r - 5, r - 5);
            var tip = new Point(c.X + (r - 7) * Math.Cos(a * Math.PI / 180), c.Y + (r - 7) * Math.Sin(a * Math.PI / 180));
            g.DrawLine(new Pen(IsEnabled ? Ui.Ink : dim, 2, lineCap: PenLineCap.Round), c, tip);
            Draw.Text(g, Format(_v), w / 2, 56, 11.5, IsEnabled ? Ui.Ink : dim, 0.5, FontWeight.SemiBold);
        }
    }

    /// <summary>EQ display: drag a band point (frequency + gain, Ctrl = frequency only), wheel = Q, double-click = flat band; drag the HPF marker sideways, double-click it = in/out.</summary>
    public class EqView : Control
    {
        public EqState Eq = new EqState();
        public double Hpf;            // 0 = off
        public double HpfFreq = 80;   // remembered when off
        public int Selected = -1;
        public event Action Changed;
        int _drag = -2;   // -2 none, -1 hpf, 0..3 band
        const double FMin = 20, FMax = 20000, GMax = 20;

        public EqView() { Height = 200; Focusable = true; ClipToBounds = true; }

        Rect Plot { get { return new Rect(34, 10, Math.Max(10, Bounds.Width - 44), Math.Max(10, Bounds.Height - 30)); } }
        double X(double f) { var p = Plot; return p.X + Math.Log(f / FMin) / Math.Log(FMax / FMin) * p.Width; }
        double Y(double gdb) { var p = Plot; return p.Y + (GMax - gdb) / (2 * GMax) * p.Height; }
        double F(double x) { var p = Plot; return Math.Max(FMin, Math.Min(FMax, FMin * Math.Pow(FMax / FMin, (x - p.X) / p.Width))); }
        double G(double y) { var p = Plot; return Math.Max(-18, Math.Min(18, GMax - (y - p.Y) / p.Height * 2 * GMax)); }
        Point BandPt(int k) { return new Point(X(Eq.Freq[k]), Y(Eq.Gain[k])); }
        Point HpfPt() { return new Point(X(Hpf > 0 ? Hpf : HpfFreq), Y(0)); }

        int Hit(Point m)
        {
            for (int k = 3; k >= 0; k--) { var p = BandPt(k); if (Math.Abs(p.X - m.X) < 10 && Math.Abs(p.Y - m.Y) < 10) return k; }
            var h = HpfPt();
            if (Math.Abs(h.X - m.X) < 10 && m.Y > h.Y - 12 && m.Y < h.Y + 22) return -1;
            return -2;
        }

        void Fire() { InvalidateVisual(); var h = Changed; if (h != null) h(); }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            if (!IsEnabled) return;
            Focus();
            var m = e.GetPosition(this);
            int hit = Hit(m);
            if (e.ClickCount == 2)
            {
                if (hit >= 0) { Eq.Gain[hit] = 0; Eq.Q[hit] = 1; Fire(); }
                else if (hit == -1) { Hpf = Hpf > 0 ? 0 : HpfFreq; Fire(); }
                e.Handled = true; return;
            }
            _drag = hit;
            if (_drag >= 0) { Selected = _drag; InvalidateVisual(); }
            else if (_drag == -2)
            {
                // empty space: grab the band closest in frequency
                double f = F(m.X);
                Selected = _drag = Enumerable.Range(0, 4).OrderBy(k => Math.Abs(Math.Log(Eq.Freq[k] / f))).First();
                Eq.On = true;
                Eq.Freq[_drag] = Math.Round(f); Eq.Gain[_drag] = Math.Round(G(m.Y) * 2) / 2;
                Fire();
            }
            e.Pointer.Capture(this);
            e.Handled = true;
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            var m = e.GetPosition(this);
            if (_drag >= 0)
            {
                Eq.On = true;
                Eq.Freq[_drag] = Math.Round(F(m.X));
                if ((e.KeyModifiers & KeyModifiers.Control) == 0) Eq.Gain[_drag] = Math.Round(G(m.Y) * 2) / 2;
                Fire();
            }
            else if (_drag == -1)
            {
                HpfFreq = Math.Round(Math.Max(20, Math.Min(1000, F(m.X))));
                if (Hpf > 0) Hpf = HpfFreq;
                Fire();
            }
            else Cursor = new Cursor(Hit(m) != -2 ? StandardCursorType.Hand : StandardCursorType.Cross);
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e) { _drag = -2; e.Pointer.Capture(null); }

        protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
        {
            int h = Hit(e.GetPosition(this)); if (h >= 0) Selected = h;
            if (Selected >= 0)
            {
                double q = Eq.Q[Selected] * (e.Delta.Y > 0 ? 1.15 : 1 / 1.15);
                Eq.Q[Selected] = Math.Round(Math.Max(0.1, Math.Min(20, q)) * 100) / 100;
                Fire();
                e.Handled = true;
            }
        }

        public override void Render(DrawingContext g)
        {
            var b = Bounds;
            g.FillRectangle(Ui.Field, new Rect(0, 0, b.Width, b.Height), 8);
            var p = Plot;
            var grid = new Pen(new SolidColorBrush(Color.Parse("#1D2029")), 1);
            foreach (var f in new double[] { 50, 100, 200, 500, 1000, 2000, 5000, 10000 })
            {
                g.DrawLine(grid, new Point(X(f), p.Top), new Point(X(f), p.Bottom));
                Draw.Text(g, f >= 1000 ? (f / 1000) + "k" : f.ToString(CultureInfo.InvariantCulture), X(f), p.Bottom + 3, 10, Ui.Dim, 0.5);
            }
            foreach (var db in new[] { -18, -12, -6, 0, 6, 12, 18 })
            {
                g.DrawLine(db == 0 ? new Pen(new SolidColorBrush(Color.Parse("#3A3E4B")), 1) : grid, new Point(p.Left, Y(db)), new Point(p.Right, Y(db)));
                Draw.Text(g, (db > 0 ? "+" : "") + db, p.Left - 6, Y(db) - 7, 10, Ui.Dim, 1);
            }
            // band fills, then the summed curve
            for (int k = 0; k < 4; k++)
            {
                if (!Eq.On || Math.Abs(Eq.Gain[k]) < 0.05) continue;
                var one = new EqState { On = true };
                one.Freq[k] = Eq.Freq[k]; one.Gain[k] = Eq.Gain[k]; one.Q[k] = Eq.Q[k];
                var pts = new List<Point> { new Point(p.Left, Y(0)) };
                for (double x = p.Left; x <= p.Right; x += 2) pts.Add(new Point(x, Y(Math.Max(-GMax, Math.Min(GMax, one.Response(F(x), 0))))));
                pts.Add(new Point(p.Right, Y(0)));
                g.DrawGeometry(new SolidColorBrush(Draw.Alpha(Ui.Band[k], (byte)(Selected == k ? 80 : 40))), null, Draw.Poly(pts, true));
            }
            var curve = new List<Point>();
            for (double x = p.Left; x <= p.Right; x += 1.5) curve.Add(new Point(x, Y(Math.Max(-GMax, Math.Min(GMax, Eq.Response(F(x), Hpf))))));
            g.DrawGeometry(null, new Pen(Eq.On || Hpf > 0 ? Ui.Ink : Ui.Dim, 2), Draw.Poly(curve, false));

            // HPF marker
            var hp = HpfPt();
            var tri = new List<Point> { new Point(hp.X, hp.Y + 3), new Point(hp.X - 7, hp.Y + 15), new Point(hp.X + 7, hp.Y + 15) };
            g.DrawGeometry(Hpf > 0 ? Ui.Cyan : new SolidColorBrush(Color.Parse("#4A4E5C")), null, Draw.Poly(tri, true));
            Draw.Text(g, "HPF", hp.X, hp.Y + 16, 9.5, Hpf > 0 ? Ui.Cyan : Ui.Dim, 0.5, FontWeight.SemiBold);

            for (int k = 0; k < 4; k++)
            {
                var bp = BandPt(k);
                double r = Selected == k ? 9 : 7.5;
                g.DrawEllipse(new SolidColorBrush(Eq.On ? Ui.Band[k] : Color.Parse("#5A5E6A")), new Pen(Brushes.White, Selected == k ? 2 : 1), bp, r, r);
                Draw.Text(g, (k + 1).ToString(), bp.X, bp.Y - 7, 10, Brushes.Black, 0.5, FontWeight.Bold);
            }
            if (!Eq.On) Draw.Text(g, "EQ out", p.Right - 4, p.Top + 2, 12, Ui.Red, 1, FontWeight.SemiBold);
        }
    }

    /// <summary>Small read-only EQ curve for grid cells; follows the row it is bound to.</summary>
    public class MiniEq : Control
    {
        InRow _row;
        public MiniEq() { Height = 22; Width = 110; }

        protected override void OnDataContextChanged(EventArgs e)
        {
            if (_row != null) _row.PropertyChanged -= RowChanged;
            _row = DataContext as InRow;
            if (_row != null) _row.PropertyChanged += RowChanged;
            InvalidateVisual();
            base.OnDataContextChanged(e);
        }

        void RowChanged(object s, PropertyChangedEventArgs e) { InvalidateVisual(); }

        public override void Render(DrawingContext g)
        {
            var r = new Rect(0, 0, Bounds.Width, Bounds.Height);
            g.FillRectangle(Ui.Field, r, 4);
            if (_row == null) return;
            var e = EqState.Parse(_row.R.Eq);
            double hpf = _row.R.Hpf, mid = r.Height / 2;
            g.DrawLine(new Pen(new SolidColorBrush(Color.Parse("#22252E")), 1), new Point(0, mid), new Point(r.Width, mid));
            var pts = new List<Point>();
            for (double x = 0; x <= r.Width; x += 2)
            {
                double f = 20 * Math.Pow(1000, x / r.Width);
                double db = Math.Max(-12, Math.Min(12, e.Response(f, hpf)));
                pts.Add(new Point(x, mid - db / 12 * (mid - 2)));
            }
            if (pts.Count > 1) g.DrawGeometry(null, new Pen(e.On || hpf > 0 ? Ui.Cyan : Ui.Dim, 1.5), Draw.Poly(pts, false));
        }
    }
}
