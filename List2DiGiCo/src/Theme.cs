using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace List2DiGiCo
{
    /// <summary>Console-style palette and controls (dark surface, lit keys, rotary encoders).</summary>
    public static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(24, 25, 28), Panel = Color.FromArgb(36, 38, 42), Panel2 = Color.FromArgb(48, 51, 56),
            KeyFace = Color.FromArgb(62, 66, 72), KeyEdge = Color.FromArgb(92, 97, 105), Text = Color.FromArgb(232, 234, 237), Dim = Color.FromArgb(150, 156, 164),
            Lit = Color.FromArgb(0, 168, 230), Green = Color.FromArgb(40, 200, 90), Red = Color.FromArgb(220, 50, 40), Orange = Color.FromArgb(255, 140, 0),
            Yellow = Color.FromArgb(245, 200, 40), Screen = Color.FromArgb(14, 16, 20), Grid = Color.FromArgb(44, 48, 54);

        /// <summary>EQ band colours, low to high.</summary>
        public static readonly Color[] Band = { Color.FromArgb(230, 70, 60), Color.FromArgb(240, 190, 40), Color.FromArgb(60, 200, 110), Color.FromArgb(60, 150, 240) };

        public static Font F(float size, bool bold = false) { return new Font("Arial", size, bold ? FontStyle.Bold : FontStyle.Regular); }

        /// <summary>Strip header colour by instrument role.</summary>
        public static Color RoleColor(string role)
        {
            switch (role ?? "")
            {
                case "kick": case "snare": case "tom": case "hihat": case "ride": case "overhead": case "trig": case "perc": return Color.FromArgb(200, 60, 50);
                case "bass": case "synth": return Color.FromArgb(150, 80, 200);
                case "guitar": case "acgtr": case "banjo": return Color.FromArgb(40, 150, 90);
                case "keys": case "accordion": return Color.FromArgb(220, 150, 30);
                case "sax": case "trombone": case "trumpet": case "wind": return Color.FromArgb(200, 170, 40);
                case "vocal": return Color.FromArgb(30, 130, 220);
                case "playback": case "click": case "timecode": return Color.FromArgb(110, 115, 125);
                case "talkback": return Color.FromArgb(0, 170, 170);
                default: return Color.FromArgb(90, 96, 105);
            }
        }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            if (d <= 1) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    /// <summary>A console key: flat face, lights up when on, reacts to hover and press. Toggle keys flip <see cref="On"/> when clicked.</summary>
    public class Key : Control
    {
        bool _on, _hover, _down;
        public bool Toggle;
        public Color LitColor = Theme.Lit;
        public Color Face = Theme.KeyFace;
        public event EventHandler Changed;

        public Key(string text, int w = 100, int h = 30)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            Text = text; Size = new Size(w, h); Font = Theme.F(8.5f, true); ForeColor = Theme.Text; BackColor = Color.Transparent;
            Cursor = Cursors.Hand; Margin = new Padding(3);
        }

        public bool On
        {
            get { return _on; }
            set { if (_on == value) return; _on = value; Invalidate(); var h = Changed; if (h != null) h(this, EventArgs.Empty); }
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _down = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnClick(EventArgs e) { if (!Enabled) return; if (Toggle) On = !On; base.OnClick(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Color face = !Enabled ? Color.FromArgb(48, 50, 54) : _on ? LitColor : Face;
            if (_down) face = ControlPaint.Dark(face, 0.15f);
            else if (_hover && Enabled) face = ControlPaint.Light(face, 0.25f);
            using (var path = Theme.Round(r, 4))
            {
                using (var b = new LinearGradientBrush(r, ControlPaint.Light(face, 0.12f), face, 90f)) g.FillPath(b, path);
                using (var p = new Pen(_on ? ControlPaint.Light(LitColor, 0.4f) : _hover ? Theme.Lit : Theme.KeyEdge)) g.DrawPath(p, path);
            }
            var tc = !Enabled ? Theme.Dim : _on && LitColor.GetBrightness() > 0.6f ? Color.Black : ForeColor;
            TextRenderer.DrawText(g, Text, Font, Rectangle.Round(r), tc, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>Rotary encoder: drag up/down or use the wheel; Shift = fine; double-click = default. Optional log scale (frequencies).</summary>
    public class Knob : Control
    {
        double _v;
        public double Min, Max, Default, Step;
        public bool Log;
        public Color Ring = Theme.Lit;
        public string Caption = "";
        public Func<double, string> Format = v => v.ToString("0");
        public event EventHandler ValueChanged;
        int _lastY; bool _drag;

        public Knob(string caption, double min, double max, double def, bool log = false, double step = 1)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Caption = caption; Min = min; Max = max; Default = def; Log = log; Step = step; _v = def;
            Size = new Size(58, 74); Font = Theme.F(7.5f); ForeColor = Theme.Text; BackColor = Theme.Panel; Cursor = Cursors.SizeNS;
        }

        public double Value
        {
            get { return _v; }
            set
            {
                double n = Math.Max(Min, Math.Min(Max, value));
                if (Step > 0 && !Log) n = Math.Round(n / Step) * Step;
                if (Math.Abs(n - _v) < 1e-9) return;
                _v = n; Invalidate();
                var h = ValueChanged; if (h != null) h(this, EventArgs.Empty);
            }
        }

        /// <summary>Sets the value without raising ValueChanged (binding).</summary>
        public void Set(double v) { _v = Math.Max(Min, Math.Min(Max, v)); Invalidate(); }

        double Norm(double v) { return Log ? Math.Log(v / Min) / Math.Log(Max / Min) : (v - Min) / (Max - Min); }
        double FromNorm(double t) { t = Math.Max(0, Math.Min(1, t)); return Log ? Min * Math.Pow(Max / Min, t) : Min + t * (Max - Min); }

        protected override void OnMouseDown(MouseEventArgs e) { Focus(); _drag = true; _lastY = e.Y; Capture = true; base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _drag = false; Capture = false; base.OnMouseUp(e); }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_drag)
            {
                double sens = (ModifierKeys & Keys.Shift) != 0 ? 0.0015 : 0.006;
                Value = FromNorm(Norm(_v) + (_lastY - e.Y) * sens);
                _lastY = e.Y;
            }
            base.OnMouseMove(e);
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            double dir = e.Delta > 0 ? 1 : -1;
            if (Log) Value = FromNorm(Norm(_v) + dir * ((ModifierKeys & Keys.Shift) != 0 ? 0.005 : 0.025));
            else Value = _v + dir * (Step > 0 ? Step : (Max - Min) / 100) * ((ModifierKeys & Keys.Shift) != 0 ? 1 : 1);
            if (e is HandledMouseEventArgs) ((HandledMouseEventArgs)e).Handled = true;
        }
        protected override void OnDoubleClick(EventArgs e) { Value = Default; base.OnDoubleClick(e); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Up || k == Keys.Down || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down)
            {
                double dir = e.KeyCode == Keys.Up ? 1 : -1;
                Value = Log ? FromNorm(Norm(_v) + dir * 0.01) : _v + dir * (Step > 0 ? Step : 1);
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            int d = Math.Min(Width - 12, Height - 30);
            var rc = new RectangleF((Width - d) / 2f, 14, d, d);
            TextRenderer.DrawText(g, Caption, Font, new Rectangle(0, 0, Width, 14), Theme.Dim, TextFormatFlags.HorizontalCenter);
            float start = 135, sweep = 270;
            double t = Norm(_v);
            using (var p = new Pen(Theme.Grid, 4)) g.DrawArc(p, rc, start, sweep);
            var ring = Enabled ? Ring : Theme.Dim;
            if (Min < 0 && Max > 0 && !Log)
            {
                double z = Norm(0);
                float a0 = start + (float)(z * sweep), a1 = start + (float)(t * sweep);
                using (var p = new Pen(ring, 4)) g.DrawArc(p, rc, Math.Min(a0, a1), Math.Max(0.5f, Math.Abs(a1 - a0)));
            }
            else using (var p = new Pen(ring, 4)) g.DrawArc(p, rc, start, Math.Max(0.5f, (float)(t * sweep)));
            var inner = RectangleF.Inflate(rc, -6, -6);
            using (var b = new LinearGradientBrush(inner, Color.FromArgb(78, 82, 90), Color.FromArgb(40, 42, 46), 90f)) g.FillEllipse(b, inner);
            if (Focused) using (var p = new Pen(Theme.Lit)) g.DrawEllipse(p, inner);
            double ang = (start + t * sweep) * Math.PI / 180;
            float cx = inner.X + inner.Width / 2, cy = inner.Y + inner.Height / 2, rr = inner.Width / 2 - 2;
            using (var p = new Pen(Color.White, 2)) g.DrawLine(p, cx + (float)Math.Cos(ang) * rr * 0.35f, cy + (float)Math.Sin(ang) * rr * 0.35f, cx + (float)Math.Cos(ang) * rr, cy + (float)Math.Sin(ang) * rr);
            TextRenderer.DrawText(g, Format(_v), Theme.F(8f, true), new Rectangle(0, Height - 15, Width, 15), Enabled ? ForeColor : Theme.Dim, TextFormatFlags.HorizontalCenter);
        }
    }
}
