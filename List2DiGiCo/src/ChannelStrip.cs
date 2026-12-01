using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace List2DiGiCo
{
    /// <summary>EQ display: drag a band point (frequency + gain), wheel = Q, double-click = flat band, drag the HPF marker sideways.</summary>
    public class EqGraph : Control
    {
        public EqState Eq = new EqState();
        public double Hpf;            // 0 = off
        public double HpfFreq = 80;   // remembered when off
        public int Selected = -1;
        public event EventHandler Changed;
        int _drag = -2;   // -2 none, -1 hpf, 0..3 band
        const double FMin = 20, FMax = 20000, GMax = 20;

        public EqGraph()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Theme.Screen; Size = new Size(460, 190);
        }

        RectangleF Plot { get { return new RectangleF(30, 8, Width - 38, Height - 26); } }
        float X(double f) { var p = Plot; return p.X + (float)(Math.Log(f / FMin) / Math.Log(FMax / FMin)) * p.Width; }
        float Y(double g) { var p = Plot; return p.Y + (float)((GMax - g) / (2 * GMax)) * p.Height; }
        double F(float x) { var p = Plot; return Math.Max(FMin, Math.Min(FMax, FMin * Math.Pow(FMax / FMin, (x - p.X) / p.Width))); }
        double G(float y) { var p = Plot; return Math.Max(-18, Math.Min(18, GMax - (y - p.Y) / p.Height * 2 * GMax)); }

        PointF BandPt(int k) { return new PointF(X(Eq.Freq[k]), Y(Eq.Gain[k])); }
        PointF HpfPt() { return new PointF(X(Hpf > 0 ? Hpf : HpfFreq), Y(0)); }

        int Hit(Point m)
        {
            for (int k = 3; k >= 0; k--) { var p = BandPt(k); if (Math.Abs(p.X - m.X) < 9 && Math.Abs(p.Y - m.Y) < 9) return k; }
            var h = HpfPt();
            if (Math.Abs(h.X - m.X) < 9 && m.Y > h.Y - 12 && m.Y < h.Y + 20) return -1;
            return -2;
        }

        void Fire() { Invalidate(); var h = Changed; if (h != null) h(this, EventArgs.Empty); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            _drag = Hit(e.Location);
            if (_drag >= 0) { Selected = _drag; Invalidate(); }
            else if (_drag == -2 && e.Button == MouseButtons.Left)
            {
                // click on empty space: grab the band closest in frequency
                double f = F(e.X);
                Selected = _drag = Enumerable.Range(0, 4).OrderBy(k => Math.Abs(Math.Log(Eq.Freq[k] / f))).First();
                if (!Eq.On) Eq.On = true;
                Eq.Freq[_drag] = f; Eq.Gain[_drag] = Math.Round(G(e.Y) * 2) / 2;
                Fire();
            }
            Capture = true;
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_drag >= 0)
            {
                if (!Eq.On) Eq.On = true;
                Eq.Freq[_drag] = Math.Round(F(e.X));
                if ((ModifierKeys & Keys.Control) == 0) Eq.Gain[_drag] = Math.Round(G(e.Y) * 2) / 2;   // Ctrl = frequency only
                Fire();
            }
            else if (_drag == -1)
            {
                HpfFreq = Math.Round(Math.Max(20, Math.Min(1000, F(e.X))));
                if (Hpf > 0) Hpf = HpfFreq;
                Fire();
            }
            else Cursor = Hit(e.Location) != -2 ? Cursors.Hand : Cursors.Cross;
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e) { _drag = -2; Capture = false; base.OnMouseUp(e); }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            int k = Selected >= 0 ? Selected : -2;
            var h = Hit(e.Location); if (h >= 0) k = Selected = h;
            if (k >= 0)
            {
                double q = Eq.Q[k] * (e.Delta > 0 ? 1.15 : 1 / 1.15);
                Eq.Q[k] = Math.Round(Math.Max(0.1, Math.Min(20, q)) * 100) / 100;
                Fire();
            }
            if (e is HandledMouseEventArgs) ((HandledMouseEventArgs)e).Handled = true;
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            int k = Hit(e.Location);
            if (k >= 0) { Eq.Gain[k] = 0; Eq.Q[k] = 1; Fire(); }
            else if (k == -1) { Hpf = Hpf > 0 ? 0 : HpfFreq; Fire(); }
            base.OnMouseDoubleClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            var p = Plot;
            var small = Theme.F(7f);
            using (var grid = new Pen(Theme.Grid))
            {
                foreach (var f in new double[] { 50, 100, 200, 500, 1000, 2000, 5000, 10000 })
                {
                    g.DrawLine(grid, X(f), p.Top, X(f), p.Bottom);
                    TextRenderer.DrawText(g, f >= 1000 ? (f / 1000) + "k" : f.ToString(), small, new Point((int)X(f) - 10, (int)p.Bottom + 2), Theme.Dim);
                }
                foreach (var db in new[] { -18, -12, -6, 0, 6, 12, 18 })
                {
                    using (var pen = new Pen(db == 0 ? Color.FromArgb(80, 86, 94) : Theme.Grid)) g.DrawLine(pen, p.Left, Y(db), p.Right, Y(db));
                    TextRenderer.DrawText(g, (db > 0 ? "+" : "") + db, small, new Rectangle(0, (int)Y(db) - 7, 27, 14), Theme.Dim, TextFormatFlags.Right);
                }
            }
            // per-band fills, then the summed curve
            double hpf = Hpf;
            for (int k = 0; k < 4; k++)
            {
                if (!Eq.On || Math.Abs(Eq.Gain[k]) < 0.05) continue;
                var one = new EqState { On = true };
                one.Freq[k] = Eq.Freq[k]; one.Gain[k] = Eq.Gain[k]; one.Q[k] = Eq.Q[k];
                var pts = new List<PointF> { new PointF(p.Left, Y(0)) };
                for (float x = p.Left; x <= p.Right; x += 2) pts.Add(new PointF(x, Y(Math.Max(-GMax, Math.Min(GMax, one.Response(F(x), 0))))));
                pts.Add(new PointF(p.Right, Y(0)));
                using (var b = new SolidBrush(Color.FromArgb(Selected == k ? 70 : 38, Theme.Band[k]))) g.FillPolygon(b, pts.ToArray());
            }
            var curve = new List<PointF>();
            for (float x = p.Left; x <= p.Right; x += 1.5f) curve.Add(new PointF(x, Y(Math.Max(-GMax, Math.Min(GMax, Eq.Response(F(x), hpf))))));
            using (var pen = new Pen(Eq.On || hpf > 0 ? Color.White : Theme.Dim, 2)) g.DrawLines(pen, curve.ToArray());

            // HPF marker
            var hp = HpfPt();
            var tri = new[] { new PointF(hp.X, hp.Y + 2), new PointF(hp.X - 7, hp.Y + 14), new PointF(hp.X + 7, hp.Y + 14) };
            using (var b = new SolidBrush(hpf > 0 ? Theme.Lit : Color.FromArgb(90, 96, 104))) g.FillPolygon(b, tri);
            TextRenderer.DrawText(g, "HPF", small, new Point((int)hp.X - 9, (int)hp.Y + 14), hpf > 0 ? Theme.Lit : Theme.Dim);

            for (int k = 0; k < 4; k++)
            {
                var bp = BandPt(k);
                float r = Selected == k ? 8 : 6.5f;
                using (var b = new SolidBrush(Eq.On ? Theme.Band[k] : Color.FromArgb(100, 100, 100))) g.FillEllipse(b, bp.X - r, bp.Y - r, 2 * r, 2 * r);
                using (var pen = new Pen(Color.White, Selected == k ? 2 : 1)) g.DrawEllipse(pen, bp.X - r, bp.Y - r, 2 * r, 2 * r);
                TextRenderer.DrawText(g, (k + 1).ToString(), Theme.F(7f, true), new Rectangle((int)(bp.X - r), (int)(bp.Y - r), (int)(2 * r), (int)(2 * r)), Color.Black, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            if (!Eq.On) TextRenderer.DrawText(g, "EQ OUT", Theme.F(9f, true), new Point((int)p.Right - 60, (int)p.Top + 4), Theme.Red);
        }

        /// <summary>Small read-only curve for grid cells.</summary>
        public static void DrawMini(Graphics g, Rectangle r, string eq, double hpf)
        {
            var e = EqState.Parse(eq);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(Theme.Screen)) g.FillRectangle(b, r);
            using (var pen = new Pen(Theme.Grid)) g.DrawLine(pen, r.Left, r.Top + r.Height / 2, r.Right, r.Top + r.Height / 2);
            var pts = new List<PointF>();
            for (int x = 0; x <= r.Width; x += 2)
            {
                double f = 20 * Math.Pow(1000, (double)x / r.Width);
                double db = Math.Max(-12, Math.Min(12, e.Response(f, hpf)));
                pts.Add(new PointF(r.Left + x, r.Top + r.Height / 2f - (float)(db / 12 * (r.Height / 2f - 1))));
            }
            if (pts.Count > 1) using (var pen = new Pen(e.On || hpf > 0 ? Theme.Lit : Theme.Dim, 1.5f)) g.DrawLines(pen, pts.ToArray());
        }
    }

    /// <summary>Console-style channel strip for one input: mic/gain/48V, HPF and a graphical 4-band EQ.</summary>
    public class ChannelStrip : UserControl
    {
        readonly Library _lib;
        InputRow _row;
        bool _binding;
        public event EventHandler Changed, Prev, Next, ApplyToRole;

        readonly Label _hdr, _role, _check;
        readonly TextBox _name, _notes;
        readonly ComboBox _mic, _sock;
        readonly Key _phantom, _hpfKey, _eqKey, _flat, _deflt, _copy, _prev, _next;
        readonly Knob _gain, _hpf;
        readonly EqGraph _graph;
        readonly Knob[] _f = new Knob[4], _g = new Knob[4], _q = new Knob[4];

        public ChannelStrip(Library lib)
        {
            _lib = lib;
            BackColor = Theme.Panel; ForeColor = Theme.Text; Font = Theme.F(8.5f);
            DoubleBuffered = true;
            Width = 480;
            int y = 0;

            // header: < Ch n  name  role >
            _hdr = new Label { Bounds = new Rectangle(0, 0, 480, 46), BackColor = Theme.RoleColor(""), ForeColor = Color.White };
            _prev = new Key("◀", 34, 34) { Location = new Point(6, 6) };
            _next = new Key("▶", 34, 34) { Location = new Point(440, 6) };
            _prev.Click += (s, e) => Raise(Prev); _next.Click += (s, e) => Raise(Next);
            var chLbl = new Label { Name = "addon-ch", Bounds = new Rectangle(46, 4, 70, 38), Font = Theme.F(15f, true), ForeColor = Color.White, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleLeft };
            _name = new TextBox { Bounds = new Rectangle(116, 11, 200, 24), Font = Theme.F(11f, true), BackColor = Theme.Screen, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
            _name.TextChanged += (s, e) => { if (Can()) { _row.Name = _name.Text; Raise(Changed); } };
            _role = new Label { Bounds = new Rectangle(322, 4, 112, 38), ForeColor = Color.White, BackColor = Color.Transparent, Font = Theme.F(8f, true), TextAlign = ContentAlignment.MiddleRight };
            _hdr.Controls.AddRange(new Control[] { _prev, chLbl, _name, _role, _next });
            Controls.Add(_hdr);
            y = 54;

            // INPUT section
            Section("INPUT", y);
            Controls.Add(new Label { Text = "Mic / DI", Location = new Point(12, y + 22), AutoSize = true, ForeColor = Theme.Dim });
            _mic = new ComboBox { Bounds = new Rectangle(12, y + 40, 250, 24), DropDownStyle = ComboBoxStyle.DropDown, BackColor = Theme.Screen, ForeColor = Theme.Text, FlatStyle = FlatStyle.Flat, Font = Theme.F(9.5f) };
            _mic.Items.AddRange(lib.Mics.Select(m => (object)m.Desc).Distinct().ToArray());
            _mic.AutoCompleteMode = AutoCompleteMode.SuggestAppend; _mic.AutoCompleteSource = AutoCompleteSource.ListItems;
            _mic.TextChanged += (s, e) => MicChanged();
            Controls.Add(_mic);
            _phantom = new Key("48V", 56, 30) { Toggle = true, LitColor = Theme.Red, Location = new Point(12, y + 72) };
            _phantom.Changed += (s, e) => { if (Can()) { _row.Phantom = _phantom.On; Raise(Changed); } };
            Controls.Add(_phantom);
            Controls.Add(new Label { Text = "Socket", Location = new Point(76, y + 80), AutoSize = true, ForeColor = Theme.Dim });
            _sock = new ComboBox { Bounds = new Rectangle(122, y + 75, 140, 24), DropDownStyle = ComboBoxStyle.DropDownList, BackColor = Theme.Screen, ForeColor = Theme.Text, FlatStyle = FlatStyle.Flat, Font = Theme.F(9f), MaxDropDownItems = 30, DisplayMember = "Text", ValueMember = "Name" };
            _sock.SelectedIndexChanged += (s, e) => { if (Can() && _sock.SelectedValue != null) { _row.Socket = _sock.SelectedValue.ToString(); Raise(Changed); } };
            Controls.Add(_sock);
            _gain = new Knob("GAIN", -20, 60, 30) { Location = new Point(286, y + 18), Ring = Theme.Yellow, Format = v => (v > 0 ? "+" : "") + v.ToString("0") + " dB" };
            _gain.ValueChanged += (s, e) => { if (Can()) { _row.Gain = _gain.Value; Raise(Changed); } };
            Controls.Add(_gain);
            _hpf = new Knob("HPF", 20, 1000, 80, true) { Location = new Point(346, y + 18), Format = v => v.ToString("0") + " Hz" };
            _hpf.ValueChanged += (s, e) => { if (Can()) { _graph.HpfFreq = _hpf.Value; if (!_hpfKey.On) _hpfKey.On = true; _row.Hpf = _hpf.Value; _graph.Hpf = _row.Hpf; _graph.Invalidate(); Raise(Changed); } };
            Controls.Add(_hpf);
            _hpfKey = new Key("HPF IN", 64, 30) { Toggle = true, Location = new Point(408, y + 30) };
            _hpfKey.Changed += (s, e) => { if (Can()) { _row.Hpf = _hpfKey.On ? _hpf.Value : 0; _graph.Hpf = _row.Hpf; _graph.Invalidate(); Raise(Changed); } };
            Controls.Add(_hpfKey);
            y += 112;

            // EQ section
            Section("EQUALISER", y);
            _eqKey = new Key("EQ IN", 64, 26) { Toggle = true, Location = new Point(150, y - 2), LitColor = Theme.Green };
            _eqKey.Changed += (s, e) => { if (Can()) { _graph.Eq.On = _eqKey.On; EqEdited(); } };
            _flat = new Key("FLAT", 56, 26) { Location = new Point(220, y - 2) };
            _flat.Click += (s, e) => { if (_row == null) return; _graph.Eq = new EqState(); EqEdited(); };
            _deflt = new Key("ROLE DEFAULT", 104, 26) { Location = new Point(282, y - 2) };
            _deflt.Click += (s, e) => RoleDefault();
            Controls.AddRange(new Control[] { _eqKey, _flat, _deflt });
            _graph = new EqGraph { Location = new Point(10, y + 28), Size = new Size(460, 180) };
            _graph.Changed += (s, e) =>
            {
                if (_row == null) return;
                if (_graph.Hpf != _row.Hpf) { _row.Hpf = _graph.Hpf; }
                _binding = true; _hpf.Set(_graph.HpfFreq); _hpfKey.On = _graph.Hpf > 0; _binding = false;
                EqEdited();
            };
            Controls.Add(_graph);
            y += 214;
            string[] bandName = { "LOW", "LO-MID", "HI-MID", "HIGH" };
            for (int k = 0; k < 4; k++)
            {
                int bx = 10 + k * 116, kk = k;
                Controls.Add(new Label { Text = bandName[k], Bounds = new Rectangle(bx, y, 112, 16), ForeColor = Theme.Band[k], Font = Theme.F(8f, true), TextAlign = ContentAlignment.MiddleCenter, BackColor = Theme.Panel2 });
                _f[k] = new Knob("FREQ", 20, 20000, EqState.DefaultFreq[k], true) { Location = new Point(bx, y + 18), Size = new Size(56, 70), Ring = Theme.Band[k], Format = v => v >= 1000 ? (v / 1000).ToString("0.0#") + "k" : v.ToString("0") };
                _g[k] = new Knob("GAIN", -18, 18, 0, false, 0.5) { Location = new Point(bx + 56, y + 18), Size = new Size(56, 70), Ring = Theme.Band[k], Format = v => (v > 0 ? "+" : "") + v.ToString("0.#") };
                _q[k] = new Knob("Q", 0.1, 20, 1, true) { Location = new Point(bx + 28, y + 88), Size = new Size(56, 70), Ring = Theme.Band[k], Format = v => v.ToString("0.0#") };
                _f[k].ValueChanged += (s, e) => { if (Can()) { _graph.Eq.Freq[kk] = Math.Round(_f[kk].Value); _graph.Selected = kk; EqEdited(); } };
                _g[k].ValueChanged += (s, e) => { if (Can()) { _graph.Eq.Gain[kk] = _g[kk].Value; _graph.Eq.On = true; _graph.Selected = kk; EqEdited(); } };
                _q[k].ValueChanged += (s, e) => { if (Can()) { _graph.Eq.Q[kk] = Math.Round(_q[kk].Value * 100) / 100; _graph.Selected = kk; EqEdited(); } };
                Controls.AddRange(new Control[] { _f[k], _g[k], _q[k] });
            }
            y += 164;

            _copy = new Key("COPY HPF + EQ TO ALL SAME ROLE", 250, 28) { Location = new Point(10, y) };
            _copy.Click += (s, e) => Raise(ApplyToRole);
            Controls.Add(_copy);
            y += 36;
            Controls.Add(new Label { Text = "Notes", Location = new Point(12, y), AutoSize = true, ForeColor = Theme.Dim });
            _notes = new TextBox { Bounds = new Rectangle(60, y - 3, 410, 22), BackColor = Theme.Screen, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle };
            _notes.TextChanged += (s, e) => { if (Can()) { _row.Notes = _notes.Text; Raise(Changed); } };
            Controls.Add(_notes);
            y += 26;
            _check = new Label { Bounds = new Rectangle(12, y, 460, 34), ForeColor = Theme.Orange, Font = Theme.F(8f) };
            Controls.Add(_check);
            Height = y + 40;
            Bind(null);
        }

        void Section(string t, int y)
        {
            Controls.Add(new Label { Text = t, Bounds = new Rectangle(6, y, 140, 18), ForeColor = Theme.Lit, Font = Theme.F(8.5f, true) });
            Controls.Add(new Label { Bounds = new Rectangle(6, y - 4, 468, 1), BackColor = Theme.Panel2 });
        }

        bool Can() { return !_binding && _row != null; }
        void Raise(EventHandler h) { if (h != null) h(this, EventArgs.Empty); }
        public InputRow Row { get { return _row; } }

        public void SetSockets(List<SocketInfo> list)
        {
            _binding = true;
            var items = new List<MainForm.SockItem> { new MainForm.SockItem { Name = "", Text = "— not patched —" } };
            items.AddRange(list.Select(x => new MainForm.SockItem { Name = x.Name, Text = SocketInfo.Display(x.Name) }));
            _sock.DataSource = items;
            _binding = false;
            if (_row != null) Bind(_row);
        }

        void MicChanged()
        {
            if (!Can()) return;
            _row.Mic = _mic.Text;
            var m = _lib.MatchMic(_mic.Text) ?? _lib.Mics.FirstOrDefault(x => x.Desc == _mic.Text);
            if (m != null)
            {
                _row.Gain = m.Gain; _row.Phantom = m.Phantom;
                _binding = true; _gain.Set(m.Gain); _phantom.On = m.Phantom; _binding = false;
            }
            Raise(Changed);
        }

        void EqEdited()
        {
            if (_row == null) return;
            _row.Eq = _graph.Eq.ToString();
            SyncKnobs();
            _graph.Invalidate();
            Raise(Changed);
        }

        void SyncKnobs()
        {
            _binding = true;
            for (int k = 0; k < 4; k++) { _f[k].Set(_graph.Eq.Freq[k]); _g[k].Set(_graph.Eq.Gain[k]); _q[k].Set(_graph.Eq.Q[k]); }
            _eqKey.On = _graph.Eq.On;
            _binding = false;
        }

        void RoleDefault()
        {
            if (_row == null) return;
            var tmp = new InputRow { Name = _row.Name, Mic = _row.Mic };
            Analyzer.Apply(tmp, _lib);
            _row.Hpf = tmp.Hpf; _row.Eq = tmp.Eq; _row.Role = tmp.Role;
            Bind(_row);
            Raise(Changed);
        }

        public void Bind(InputRow r)
        {
            _row = r;
            _binding = true;
            foreach (Control c in Controls) if (c != _hdr) c.Enabled = r != null;
            _hdr.Controls[1].Text = r == null ? "" : "Ch " + r.Ch;
            _name.Text = r == null ? "" : r.Name;
            _name.Enabled = r != null;
            _role.Text = r == null ? "select a channel" : (r.Role ?? "").ToUpperInvariant();
            _hdr.BackColor = Theme.RoleColor(r == null ? "" : r.Role);
            _mic.Text = r == null ? "" : r.Mic;
            if (_sock.DataSource != null) _sock.SelectedValue = r == null ? "" : r.Socket ?? "";
            _phantom.On = r != null && r.Phantom;
            _gain.Set(r == null ? 30 : r.Gain);
            _hpfKey.On = r != null && r.Hpf > 0;
            if (r != null && r.Hpf > 0) _hpf.Set(r.Hpf);
            _graph.Hpf = r == null ? 0 : r.Hpf;
            _graph.HpfFreq = _hpf.Value;
            _graph.Eq = EqState.Parse(r == null ? "" : r.Eq);
            _graph.Selected = -1;
            _notes.Text = r == null ? "" : r.Notes;
            _check.Text = r == null ? "" : r.Check;
            _binding = false;
            SyncKnobs();
            _graph.Invalidate();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.PageUp) { Raise(Prev); return true; }
            if (keyData == Keys.PageDown) { Raise(Next); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }
}
