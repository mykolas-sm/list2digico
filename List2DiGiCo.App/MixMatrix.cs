using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace List2DiGiCo.App
{
    /// <summary>The monitor-mix matrix, drawn directly (only what is on screen), so it stays fast with any channel count.
    /// Rows are grouped by instrument family; a family folds into one row whose cells trim the whole family.
    /// Levels: mouse wheel or drag up / down on a cell, double-click to type, right-click for off / 0 dB.</summary>
    public class MixMatrix : Control
    {
        public const double Min = -60, Max = 10;
        const double HeadH = 76, RowH = 44, BandH = 36, NameW = 236, CellW = 88;

        List<MixRow> _rows = new List<MixRow>();
        List<OutputRow> _mixes = new List<OutputRow>();
        List<string> _family = new List<string>();
        readonly HashSet<string> _folded = new HashSet<string>();
        readonly List<Line> _lines = new List<Line>();   // what is drawn top to bottom

        class Line { public bool Band; public string Family; public List<int> Rows; public int Row; public double Y; }

        double _sx, _sy;
        int _hoverLine = -1, _hoverCol = -1;
        bool _dragging; double _dragStartY; double[] _dragStart; int _dragLine, _dragCol; bool _dragMoved;

        public event Action Edited, Scrolled;
        public event Action<string> Hover;
        public event Action<int, int, Rect> TypeRequest;   // line, column, cell rect: host shows a text box
        public ScrollBar HBar, VBar;

        public MixMatrix()
        {
            ClipToBounds = true;
            Focusable = true;
            Cursor = new Cursor(StandardCursorType.Arrow);
        }

        // ------------------------------------------------------------ data

        public void SetData(List<MixRow> rows, List<OutputRow> mixes, List<string> roles)
        {
            _rows = rows; _mixes = mixes;
            _family = roles.Select(Family).ToList();
            Relayout();
        }

        public static string Family(string role)
        {
            switch ((role ?? "").ToLowerInvariant())
            {
                case "kick": case "snare": case "tom": case "hihat": case "ride": case "overhead": case "trig": case "perc": return "Drums & percussion";
                case "bass": case "synth": return "Bass & synth";
                case "guitar": case "acgtr": case "banjo": return "Guitars";
                case "keys": case "accordion": return "Keys";
                case "sax": case "trombone": case "trumpet": case "wind": return "Brass & wind";
                case "vocal": return "Vocals";
                case "playback": case "click": case "timecode": return "Playback & click";
                case "talkback": return "Talkback";
                default: return "Other";
            }
        }

        public bool AllFolded { get { return _family.Distinct().All(f => _folded.Contains(f)); } }
        public void FoldAll(bool fold) { _folded.Clear(); if (fold) foreach (var f in _family.Distinct()) _folded.Add(f); Relayout(); }

        void Relayout()
        {
            _lines.Clear();
            double y = 0;
            // families keep the order of their first channel
            foreach (var fam in _family.Distinct())
            {
                var idx = Enumerable.Range(0, _rows.Count).Where(i => _family[i] == fam).ToList();
                _lines.Add(new Line { Band = true, Family = fam, Rows = idx, Y = y }); y += BandH;
                if (_folded.Contains(fam)) continue;
                foreach (var i in idx) { _lines.Add(new Line { Row = i, Family = fam, Y = y }); y += RowH; }
            }
            _contentH = y;
            UpdateBars();
            InvalidateVisual();
        }

        double _contentH;
        double ContentW { get { return _mixes.Count * CellW; } }

        void UpdateBars()
        {
            var vw = Math.Max(0, Bounds.Width - NameW); var vh = Math.Max(0, Bounds.Height - HeadH);
            _sx = Math.Max(0, Math.Min(_sx, ContentW - vw)); _sy = Math.Max(0, Math.Min(_sy, _contentH - vh));
            if (HBar != null) { HBar.Maximum = Math.Max(0, ContentW - vw); HBar.ViewportSize = vw; HBar.Value = _sx; HBar.IsVisible = ContentW > vw + 1; HBar.SmallChange = CellW; HBar.LargeChange = vw; }
            if (VBar != null) { VBar.Maximum = Math.Max(0, _contentH - vh); VBar.ViewportSize = vh; VBar.Value = _sy; VBar.IsVisible = _contentH > vh + 1; VBar.SmallChange = RowH; VBar.LargeChange = vh; }
        }

        public void ScrollTo(double x, double y) { _sx = x; _sy = y; UpdateBars(); InvalidateVisual(); var h = Scrolled; if (h != null) h(); }

        protected override void OnSizeChanged(SizeChangedEventArgs e) { base.OnSizeChanged(e); UpdateBars(); }

        // ------------------------------------------------------------ levels

        static bool Off(string v, out double d) { d = Min; return string.IsNullOrEmpty(v) || v == "off" || !Num.Parse(v, out d); }

        static string Fmt(double d) { return d <= Min - 0.01 ? "off" : Num.Fmt(Math.Round(d * 2) / 2); }

        double[] Get(Line l, int col)
        {
            var rows = l.Band ? l.Rows : new List<int> { l.Row };
            return rows.Select(i => { double d; return Off(_rows[i][col], out d) ? double.NegativeInfinity : d; }).ToArray();
        }

        /// <summary>Single row: set the level. Folded family: move every channel that is not off by the same amount.</summary>
        void Apply(Line l, int col, double[] start, double delta, double? absolute = null)
        {
            var rows = l.Band ? l.Rows : new List<int> { l.Row };
            for (int k = 0; k < rows.Count; k++)
            {
                string v;
                if (absolute.HasValue) v = Fmt(absolute.Value);
                else if (double.IsNegativeInfinity(start[k])) { if (l.Band) continue; v = delta > 0 ? Fmt(Math.Min(Max, -30 + delta)) : "off"; }
                else { var n = start[k] + delta; v = n < Min ? "off" : Fmt(Math.Min(Max, n)); }
                _rows[rows[k]][col] = v;
            }
            InvalidateVisual();
            var h = Edited; if (h != null) h();
            Describe(l, col);
        }

        public void SetTyped(int line, int col, string text)
        {
            if (line < 0 || line >= _lines.Count || col < 0 || col >= _mixes.Count) return;
            var s = (text ?? "").Trim().ToLowerInvariant();
            double d;
            if (s.Length == 0 || s == "off" || s == "-") Apply(_lines[line], col, Get(_lines[line], col), 0, Min - 1);
            else if (Num.Parse(s, out d)) Apply(_lines[line], col, Get(_lines[line], col), 0, Math.Max(Min, Math.Min(Max, d)));
        }

        public string CellText(int line, int col)
        {
            var l = _lines[line];
            return l.Band ? "" : _rows[l.Row][col];
        }

        // ------------------------------------------------------------ hit testing

        bool HitCell(Point p, out int line, out int col)
        {
            line = -1; col = -1;
            if (p.Y < HeadH) return false;
            double y = p.Y - HeadH + _sy;
            for (int i = 0; i < _lines.Count; i++) { var h = _lines[i].Band ? BandH : RowH; if (y >= _lines[i].Y && y < _lines[i].Y + h) { line = i; break; } }
            if (line < 0) return false;
            if (p.X >= NameW) { col = (int)((p.X - NameW + _sx) / CellW); if (col >= _mixes.Count) col = -1; }
            return true;
        }

        public Rect CellRect(int line, int col)
        {
            var l = _lines[line];
            return new Rect(NameW + col * CellW - _sx, HeadH + l.Y - _sy, CellW, l.Band ? BandH : RowH);
        }

        void Describe(Line l, int col)
        {
            var h = Hover; if (h == null) return;
            if (l == null || col < 0) { h(null); return; }
            var mix = _mixes[col].Name;
            if (l.Band)
            {
                var on = Get(l, col).Where(x => !double.IsNegativeInfinity(x)).ToList();
                h(l.Family + " → " + mix + ": " + (on.Count == 0 ? "all off" : on.Count + " of " + l.Rows.Count + " sent, " + Fmt(on.Min()) + " to " + Fmt(on.Max()) + " dB") + ".  Wheel or drag moves the whole family.");
            }
            else
            {
                var r = _rows[l.Row]; var v = r[col];
                h("Ch " + r.Ch + " " + r.Name + " → " + mix + ": " + (v == "off" || v == "" ? "off" : v + " dB"));
            }
        }

        // ------------------------------------------------------------ input

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            var p = e.GetPosition(this);
            if (_dragging)
            {
                double dy = _dragStartY - p.Y;
                bool fine = (e.KeyModifiers & KeyModifiers.Shift) != 0;
                double delta = Math.Round(dy / (fine ? 12 : 4) * (fine ? 2 : 1)) / (fine ? 2 : 1);
                if (Math.Abs(dy) > 2) _dragMoved = true;
                if (_dragMoved) Apply(_lines[_dragLine], _dragCol, _dragStart, delta);
                return;
            }
            int line, col;
            HitCell(p, out line, out col);
            if (line != _hoverLine || col != _hoverCol)
            {
                _hoverLine = line; _hoverCol = col;
                Cursor = new Cursor(col >= 0 && line >= 0 ? StandardCursorType.SizeNorthSouth : line >= 0 && _lines[line].Band ? StandardCursorType.Hand : StandardCursorType.Arrow);
                Describe(line >= 0 ? _lines[line] : null, col);
                InvalidateVisual();
            }
        }

        protected override void OnPointerExited(PointerEventArgs e)
        {
            base.OnPointerExited(e);
            if (_dragging) return;
            _hoverLine = _hoverCol = -1; Describe(null, -1); InvalidateVisual();
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            Focus();
            var p = e.GetPosition(this);
            int line, col;
            if (!HitCell(p, out line, out col)) return;
            var pt = e.GetCurrentPoint(this).Properties;
            if (col < 0)
            {
                // name column: a family band folds / unfolds
                if (_lines[line].Band && pt.IsLeftButtonPressed) { var f = _lines[line].Family; if (!_folded.Remove(f)) _folded.Add(f); Relayout(); }
                return;
            }
            if (pt.IsRightButtonPressed) { RightMenu(line, col); e.Handled = true; return; }
            if (!pt.IsLeftButtonPressed) return;
            if (e.ClickCount == 2 && !_lines[line].Band) { var h = TypeRequest; if (h != null) h(line, col, CellRect(line, col)); e.Handled = true; return; }
            _dragging = true; _dragMoved = false; _dragStartY = p.Y; _dragLine = line; _dragCol = col; _dragStart = Get(_lines[line], col);
            e.Pointer.Capture(this);
            e.Handled = true;
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            if (!_dragging) return;
            _dragging = false;
            e.Pointer.Capture(null);
        }

        protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
        {
            base.OnPointerWheelChanged(e);
            var p = e.GetPosition(this);
            int line, col;
            if (HitCell(p, out line, out col) && col >= 0 && (e.KeyModifiers & KeyModifiers.Control) == 0)
            {
                // over a level: change it (Shift = half-dB steps)
                double step = (e.KeyModifiers & KeyModifiers.Shift) != 0 ? 0.5 : 1;
                double dir = e.Delta.Y != 0 ? Math.Sign(e.Delta.Y) : Math.Sign(e.Delta.X);
                if (dir != 0) Apply(_lines[line], col, Get(_lines[line], col), dir * step);
            }
            else
            {
                // names / headers (or Ctrl + wheel anywhere): scroll
                if ((e.KeyModifiers & KeyModifiers.Shift) != 0) _sx -= e.Delta.Y * CellW; else { _sy -= e.Delta.Y * RowH * 3; _sx -= e.Delta.X * CellW; }
                UpdateBars(); InvalidateVisual(); var sh = Scrolled; if (sh != null) sh();
            }
            e.Handled = true;
        }

        void RightMenu(int line, int col)
        {
            var l = _lines[line];
            var menu = new MenuFlyout();
            Action<string, double?, double> add = (text, abs, delta) =>
            {
                var mi = new MenuItem { Header = text };
                mi.Click += (s, e) => Apply(l, col, Get(l, col), delta, abs);
                menu.Items.Add(mi);
            };
            if (l.Band) { add("Whole family off", Min - 1, 0); add("Whole family +3 dB", null, 3); add("Whole family −3 dB", null, -3); }
            else { add("Off", Min - 1, 0); add("0 dB", 0, 0); add("−5 dB", -5, 0); add("−10 dB", -10, 0); add("−20 dB", -20, 0); }
            menu.ShowAt(this, true);
        }

        // ------------------------------------------------------------ drawing

        static readonly IBrush HeadBg = new SolidColorBrush(Color.Parse("#161924")), BandBg = new SolidColorBrush(Color.Parse("#1E2334")),
            CrossBg = new SolidColorBrush(Color.FromArgb(20, 0xB9, 0xB9, 0xF2)), GridPen = new SolidColorBrush(Color.Parse("#222638")),
            OffInk = new SolidColorBrush(Color.Parse("#9AA2BD")), HoverPen = new SolidColorBrush(Color.Parse("#B9B9F2"));
        static readonly Color BarA = Color.Parse("#5CB8FF"), BarB = Color.Parse("#B9B9F2");

        public override void Render(DrawingContext g)
        {
            var w = Bounds.Width; var h = Bounds.Height;
            g.FillRectangle(Ui.CardSolid, new Rect(0, 0, w, h));
            if (_mixes.Count == 0 || _rows.Count == 0 || w <= NameW || h <= HeadH) return;
            var gridPen = new Pen(GridPen, 1);

            // body
            using (g.PushClip(new Rect(0, HeadH, w, h - HeadH)))
            {
                for (int i = 0; i < _lines.Count; i++)
                {
                    var l = _lines[i]; var lh = l.Band ? BandH : RowH;
                    double y = HeadH + l.Y - _sy;
                    if (y + lh < HeadH || y > h) continue;
                    if (l.Band) g.FillRectangle(BandBg, new Rect(0, y, w, lh));
                    if (i == _hoverLine) g.FillRectangle(CrossBg, new Rect(0, y, w, lh));
                    using (g.PushClip(new Rect(NameW, y, w - NameW, lh)))
                        for (int c = (int)(_sx / CellW); c < _mixes.Count; c++)
                        {
                            double x = NameW + c * CellW - _sx;
                            if (x > w) break;
                            DrawCell(g, l, c, new Rect(x, y, CellW, lh), i == _hoverLine && c == _hoverCol);
                        }
                    // name column (frozen)
                    g.FillRectangle(l.Band ? BandBg : Ui.CardSolid, new Rect(0, y, NameW, lh));
                    if (i == _hoverLine) g.FillRectangle(CrossBg, new Rect(0, y, NameW, lh));
                    if (l.Band)
                    {
                        bool fold = _folded.Contains(l.Family);
                        Draw.Text(g, fold ? "▸" : "▾", 14, y + 7, 13, Ui.Lavender);
                        Draw.TightText(g, l.Family, 32, y + 7, 14, Ui.Ink, 0, FontWeight.Bold);
                        Draw.TightText(g, l.Rows.Count.ToString(), NameW - 14, y + 8, 12.5, Ui.Dim, 1, FontWeight.Bold);
                    }
                    else
                    {
                        var r = _rows[l.Row];
                        g.FillRectangle(r.RoleBrush, new Rect(14, y + (RowH - 20) / 2, 32, 20), 5);
                        Draw.TightText(g, r.Ch.ToString("00"), 30, y + RowH / 2 - 8, 12.5, Brushes.White, 0.5, FontWeight.Bold);
                        Draw.TextWrap(g, r.Name, 56, y + RowH / 2 - 9, NameW - 64, 22, 13.5, Ui.Ink, TextAlignment.Left, FontWeight.SemiBold, 1);
                    }
                    g.DrawLine(gridPen, new Point(0, y + lh - 0.5), new Point(w, y + lh - 0.5));
                }
            }
            // header (frozen)
            g.FillRectangle(HeadBg, new Rect(0, 0, w, HeadH));
            using (g.PushClip(new Rect(NameW, 0, w - NameW, HeadH)))
                for (int c = (int)(_sx / CellW); c < _mixes.Count; c++)
                {
                    double x = NameW + c * CellW - _sx;
                    if (x > w) break;
                    if (c == _hoverCol) g.FillRectangle(CrossBg, new Rect(x, 0, CellW, HeadH));
                    var m = _mixes[c];
                    Draw.TightText(g, "Aux " + m.Mix + (m.Stereo ? " ST" : ""), x + CellW / 2, 8, 12, Ui.Label, 0.5, FontWeight.Bold);
                    Draw.TextWrap(g, m.Name, x + 4, 26, CellW - 8, 44, 13, Ui.Ink, TextAlignment.Center, FontWeight.SemiBold, 2, tight: true);
                }
            Draw.TightText(g, "Channel", 16, 32, 13, Ui.Label, 0, FontWeight.Bold);
            g.DrawLine(new Pen(Ui.Line, 1), new Point(0, HeadH - 0.5), new Point(w, HeadH - 0.5));
            g.DrawLine(new Pen(Ui.Line, 1), new Point(NameW - 0.5, 0), new Point(NameW - 0.5, h));
        }

        static string Trim(string s, int n) { s = s ?? ""; return s.Length <= n ? s : s.Substring(0, n - 1) + "…"; }

        // level colours of a cube: off / -60 dB gray, 0 dB green, +10 dB red (amber on the way)
        static readonly Color CubeOff = Color.Parse("#25293A"), CubeLow = Color.Parse("#3E544F"), CubeZero = Color.Parse("#1F8640"), CubeHot = Color.Parse("#F2B233"), CubeMax = Color.Parse("#E0364A");

        static Color Mixc(Color a, Color b, double t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
        }

        /// <summary>The cube colour for a send level in dB.</summary>
        public static Color LevelColor(double db)
        {
            if (double.IsNegativeInfinity(db) || db <= Min) return CubeOff;
            if (db <= 0) { double t = (db - Min) / -Min; return Mixc(CubeLow, CubeZero, t * t); }   // most of the change near 0 dB, where mixes live
            if (db <= 5) return Mixc(CubeZero, CubeHot, db / 5);
            return Mixc(CubeHot, CubeMax, (db - 5) / 5);
        }

        static Color Shade(Color c, double f) { return f >= 1 ? Mixc(c, Colors.White, f - 1) : Mixc(Colors.Black, c, f); }

        /// <summary>One send as a cube: level colour, a lit top edge and a shaded bottom, the value on it.</summary>
        void DrawCell(DrawingContext g, Line l, int c, Rect r, bool hover)
        {
            if (c == _hoverCol && !hover) g.FillRectangle(CrossBg, r);
            var cube = r.Deflate(new Thickness(3, 3));
            var vals = Get(l, c);
            var on = vals.Where(x => !double.IsNegativeInfinity(x)).ToList();
            double top = on.Count == 0 ? double.NegativeInfinity : on.Max();
            var col = LevelColor(top);
            if (l.Band) col = Mixc(col, Color.Parse("#1C2030"), 0.35);   // a folded family is a dimmer cube
            var face = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Shade(col, 1.18), 0), new GradientStop(col, 0.45), new GradientStop(Shade(col, 0.78), 1) }
            };
            g.FillRectangle(new SolidColorBrush(Shade(col, 0.55)), cube.Translate(new Vector(0, 1.5)), 4);   // depth under the cube
            g.FillRectangle(face, cube, 4);
            g.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)), 1), new Point(cube.X + 4, cube.Y + 0.75), new Point(cube.Right - 4, cube.Y + 0.75));
            string txt;
            if (on.Count == 0) txt = l.Band ? "–" : "off";
            else txt = l.Band && on.Count != vals.Length ? on.Count + "/" + vals.Length : Fmt(top);
            double lum = (0.2126 * col.R + 0.7152 * col.G + 0.0722 * col.B) / 255.0;
            IBrush ink = on.Count == 0 ? OffInk : lum > 0.46 ? new SolidColorBrush(Color.Parse("#0E1017")) : Brushes.White;
            Draw.TightText(g, txt, cube.Center.X, cube.Y + cube.Height / 2 - 8, 13, ink, 0.5, on.Count > 0 ? FontWeight.Bold : FontWeight.SemiBold);
            if (hover)
            {
                g.DrawRectangle(null, new Pen(HoverPen, 2), cube.Inflate(1), 5, 5);
                // up / down marks: this value moves with the wheel or a drag
                Draw.Text(g, "▴", cube.Right - 9, cube.Y - 1, 10, Ui.Lavender);
                Draw.Text(g, "▾", cube.Right - 9, cube.Bottom - 12, 10, Ui.Lavender);
            }
        }
    }
}
