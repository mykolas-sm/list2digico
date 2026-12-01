using System;
using System.Drawing;
using System.Windows.Forms;

namespace List2DiGiCo
{
    /// <summary>
    /// Session Structure dialog laid out like the Quantum3 one (same sections, order and positions).
    /// Editable: input count, aux mono/stereo, group mono/stereo (stereo includes Master). Everything List2DiGiCo cannot write yet is inert.
    /// </summary>
    public class SessionStructureForm : Form
    {
        static readonly Color Face = Color.FromArgb(128, 128, 128), Shade = Color.FromArgb(110, 110, 110), Strip = Color.FromArgb(64, 64, 64),
            Btn = Color.FromArgb(60, 60, 60), BtnText = Color.White, BtnOff = Color.FromArgb(150, 150, 150), Red = Color.FromArgb(128, 0, 0),
            NumBack = Color.FromArgb(225, 228, 240), NumText = Color.FromArgb(20, 40, 220);

        readonly CountBox _in, _mono, _stereo, _gMono, _gStereo;
        readonly Label _spareCh, _spareBus, _info;
        readonly TextBox _title;
        readonly SessionPlan _start, _suggested;
        readonly Func<string, string> _action;
        readonly ToolTip _tip = new ToolTip { InitialDelay = 300 };
        public SessionPlan Plan { get; private set; }
        public string SessionTitle { get { return _title.Text.Trim(); } }

        /// <param name="action">Handles "channel order" / "aux order" in the main window; returns a line for the info strip.</param>
        public SessionStructureForm(SessionPlan current, SessionPlan suggested, string templateInfo, string title = "", Func<string, string> action = null)
        {
            _start = current; _suggested = suggested; _action = action;
            Text = "Session Structure";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(660, 646);
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
            BackColor = Face;
            Font = new Font("Arial", 8.25f);

            // title strip
            var strip = new Panel { Bounds = new Rectangle(0, 0, 660, 28), BackColor = Strip };
            strip.Controls.Add(new Label { Text = "Session Structure", ForeColor = Color.White, Font = new Font("Arial", 9f, FontStyle.Bold), AutoSize = false, Bounds = new Rectangle(160, 0, 340, 28), TextAlign = ContentAlignment.MiddleCenter });
            strip.Controls.Add(K("REVERT", 2, 2, 54, 22, false, () => { Set(_start); return "Reverted to the counts you opened the window with."; }, "Back to the counts this window opened with."));
            strip.Controls.Add(K("CANCEL", 606, 2, 52, 22, false, () => { DialogResult = DialogResult.Cancel; Close(); return null; }, "Close without changes (Esc)."));
            Controls.Add(strip);

            Lbl("session title", 12, 44);
            _title = new TextBox { Bounds = new Rectangle(84, 41, 290, 20), BackColor = Color.White, Text = title ?? "" };
            _tip.SetToolTip(_title, "Written as the session title (max 31 characters) and used as the file name when you save.");
            Controls.Add(_title);
            var k48 = K("48kHz", 390, 41, 48, 20, false, () => "Sample rate comes from the template session (48 kHz).", "Sample rate of the template session.");
            k48.Size = new Size(48, 20); k48.LitColor = Color.FromArgb(178, 34, 34); k48.On = true;
            var k96 = K("96kHz", 440, 41, 48, 20, false, () => "96 kHz is not written: the template's 48 kHz is kept. Switch it on the console if needed.", "Not written: the template's rate is kept.");
            k96.Size = new Size(48, 20);
            Controls.Add(k48); Controls.Add(k96);

            // the shaded "initial state" column
            _shades.Add(new Rectangle(86, 88, 140, 472));
            Lbl("initial state", 90, 90, true);
            Lbl("channel count", 240, 90, true);
            Lbl("aux sends", 318, 97, true); Lbl("direct sends", 412, 97, true); Lbl("channel sets", 585, 97, true);

            // input channels
            Row("input channels", 122);
            Add(K("clear all", 89, 110, 55, 25, true, () => { _in.Value = 1; return "Input channels cleared to 1. Type a count, use the wheel, or press 'from list'."; }, "Set the input count to the minimum."));
            Add(K("auto-route", 149, 110, 70, 25, true, () => "Inputs are routed to Master like the template's channels.", "Inputs keep the template's routing (Master)."));
            _in = Count(241, 112, current.Inputs, 1, SessionPlan.MaxInputs);
            Add(K("Post-Fader", 297, 110, 92, 25, false, () => "Aux sends keep the template's pre/post setting; monitor mixes are written as send levels.", "Send position comes from the template."));
            Add(K("Post-Fader", 405, 110, 70, 25, false, () => "Direct outputs are not used by List2DiGiCo.", "Direct outputs are not written."));
            Add(K("channel order", 493, 110, 77, 25, false, () => Act("channel order"), "Reorder the input list: which source sits on which channel."));
            Add(K("clear all", 586, 110, 55, 25, true, () => "No channel sets in a generated session: nothing to clear.", "Channel sets are not written."));
            Line(12, 146, 632);

            Lbl("Mono", 243, 149); Lbl("Stereo", 285, 149); Lbl("LCR", 335, 149); Lbl("LCRS", 375, 149); Lbl("5.1", 425, 149);

            // aux busses
            Row("aux busses", 181);
            Add(K("clear all", 89, 168, 55, 25, true, () => { _mono.Value = 1; _stereo.Value = 0; return "Aux busses cleared (one mono aux kept: the console needs at least one)."; }, "Set the aux count to the minimum."));
            Add(K("auto-route", 149, 168, 70, 25, false, () => "Aux outputs are patched from the PATCH page / patch sheet; the showfile keeps the template's output patch.", "Output patch is on the patch sheet."));
            _mono = Count(241, 171, current.MonoAux, 0, 64);
            _stereo = Count(285, 171, current.StereoAux, 0, 32);
            Add(K("aux order", 493, 168, 77, 25, false, () => Act("aux order"), "Reorder the monitor mixes: which mix lands on which aux."));
            Line(12, 202, 562);
            // group busses (stereo includes Master; LCR/LCRS/5.1 not supported)
            Row("group busses", 224);
            Add(K("clear all", 89, 212, 55, 25, true, () => { _gMono.Value = 0; _gStereo.Value = 1; return "Groups cleared. Master stays (it is the first stereo group)."; }, "Remove all groups except Master."));
            Add(K("auto-route", 149, 212, 70, 25, false, () => "Groups are routed to Master like the template's groups.", "Groups keep the template's routing."));
            _gMono = Count(241, 215, current.GroupMono, 0, 64); _gStereo = Count(285, 215, current.GroupStereo, 1, 32);
            ReadOnly(329, 215, 0); ReadOnly(373, 215, 0); ReadOnly(417, 215, 0);
            Add(K("group order", 493, 212, 77, 25, false, () => "Groups keep their numbers; Master is always the first stereo group.", "Group order is fixed."));
            Line(12, 246, 562);

            // fixed sections
            Func<string, Func<string>> fixedMsg = what => () => what + " stay as in the template (fixed in this version).";
            Row("matrix inputs", 268); Add(K("clear all", 89, 256, 55, 25, true, fixedMsg("Matrix inputs"), "Fixed: 24")); Add(K("auto-route", 149, 256, 70, 25, false, fixedMsg("Matrix routes"), "Fixed")); Fixed(244, 258, 24);
            Row("matrix outputs", 312); Add(K("clear all", 89, 300, 55, 25, true, fixedMsg("Matrix outputs"), "Fixed: 24")); Add(K("auto-route", 149, 300, 70, 25, false, fixedMsg("Matrix routes"), "Fixed")); Fixed(244, 302, 24);
            Row("control groups", 356); Add(K("clear all", 89, 344, 55, 25, true, fixedMsg("Control groups"), "Fixed: 24")); Fixed(244, 346, 24);
            Row("graphic eqs", 400); Add(K("clear all", 89, 388, 55, 25, true, fixedMsg("Graphic EQs"), "Fixed"));
            Row("processors", 444); Add(K("fx", 89, 432, 55, 25, true, fixedMsg("FX racks"), "Fixed")); Add(K("Spice\nRack", 149, 432, 55, 25, true, fixedMsg("Spice Rack slots"), "Fixed"));
            Row("audio i/o", 488); Add(K("SD Rack\nDefault", 89, 476, 55, 25, true, fixedMsg("Audio I/O racks"), "Fixed: see the PATCH page for the stagebox"));
            Row("comms", 532); Add(K("clear all", 89, 520, 55, 25, true, fixedMsg("Comms"), "Fixed"));
            foreach (var y in new[] { 290, 334, 378, 422, 466, 510 }) Line(12, y, 258);

            var def = K("DEFAULT ALL", 391, 280, 127, 33, false, () => { Set(new SessionPlan()); return "Default: 48 inputs, 6+6 auxes, 6+6 groups (Master included)."; }, "48 inputs, 6 mono + 6 stereo auxes, 6 + 6 groups.");
            def.Font = new Font("Arial", 8.25f, FontStyle.Bold);
            Controls.Add(def);

            // rebuild / clear block
            _shades.Add(new Rectangle(297, 359, 237, 162)); _shades.Add(new Rectangle(297, 359, 117, 192));
            var hb = K("rebuild banks\nhorizontally", 308, 369, 97, 33, true, () => "Banks are always rebuilt horizontally (12 strips per bank) when the structure changes.", "Done automatically on Restructure.");
            hb.On = true; hb.LitColor = Color.FromArgb(178, 34, 34); Add(hb);
            Add(K("rebuild banks\nvertically", 428, 369, 97, 33, false, () => "Vertical banks are not supported; banks are built horizontally.", "Not supported."));
            Func<string, Func<string>> clean = what => () => "The built-in template has no " + what + "; a custom template keeps its own.";
            Add(K("clear snapshots", 308, 413, 97, 25, true, clean("snapshots"), "Template content is kept."));
            Add(K("clear automation", 308, 449, 97, 25, true, clean("automation"), "Template content is kept."));
            Add(K("clear macros", 308, 485, 97, 25, true, clean("macros"), "Template content is kept."));
            Add(K("clear all presets", 308, 521, 105, 25, true, clean("presets"), "Template content is kept."));

            // from the imported list (List2DiGiCo addition)
            var sug = K("from list", 12, 556, 66, 25, false, () =>
            {
                if (_suggested == null) return "Import an input / output list first.";
                _in.Value = _suggested.Inputs; _mono.Value = _suggested.MonoAux; _stereo.Value = _suggested.StereoAux;
                return string.Format("From the list: {0} inputs, {1} mono + {2} stereo auxes.", _suggested.Inputs, _suggested.MonoAux, _suggested.StereoAux);
            }, suggested != null ? string.Format("List needs {0} inputs, {1} mono + {2} stereo auxes", suggested.Inputs, suggested.MonoAux, suggested.StereoAux) : "Import a list first.");
            sug.LitColor = Color.FromArgb(0, 120, 170); sug.On = suggested != null;
            Controls.Add(sug);

            Lbl("spare:  channel processing", 100, 572);
            _spareCh = Box(236, 568, 34);
            Lbl("busses", 283, 572);
            _spareBus = Box(318, 568, 34);

            var ok = K("Restructure", 545, 507, 92, 31, false, () => { Commit(); return null; }, "Apply (Enter).");
            ok.Font = new Font("Arial", 9f, FontStyle.Bold); ok.LitColor = Color.FromArgb(30, 140, 60); ok.On = true;
            var cancel = K("Cancel", 545, 555, 92, 31, false, () => { DialogResult = DialogResult.Cancel; Close(); return null; }, "Close without changes (Esc).");
            cancel.Font = new Font("Arial", 9f, FontStyle.Bold);
            Controls.Add(ok); Controls.Add(cancel);

            _info = new Label { Bounds = new Rectangle(0, 604, 660, 42), BackColor = Strip, ForeColor = Color.FromArgb(255, 210, 90), Padding = new Padding(10, 4, 10, 4), Font = new Font("Arial", 8.5f), TextAlign = ContentAlignment.MiddleLeft,
                Text = "Template: " + templateInfo + ".  Type counts, use the mouse wheel or arrow keys. Every key shows what it does here." };
            Controls.Add(_info);
            KeyPreview = true;
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } else if (e.KeyCode == Keys.Enter && !(ActiveControl is Key)) Commit(); };

            foreach (var c in new[] { _in, _mono, _stereo, _gMono, _gStereo }) c.ValueChanged += (s, e) => UpdateSpare();
            UpdateSpare();
        }

        string Act(string what)
        {
            if (_action == null) return "Import a list first.";
            return _action(what);
        }

        void Add(Control c) { Controls.Add(c); }

        /// <summary>A key that always reacts: runs its action and shows the result (or what it means for the generated file) in the info strip.</summary>
        Key K(string t, int x, int y, int w, int h, bool red, Func<string> act, string tip)
        {
            var k = new Key(t, w, h) { Location = new Point(x, y), Face = red ? Red : Btn, LitColor = Color.FromArgb(178, 34, 34), Font = new Font("Arial", t.Contains("\n") ? 6.75f : 7.5f) };
            k.Click += (s, e) => { var m = act(); if (m != null && _info != null && !IsDisposed) { _info.Text = m; _info.ForeColor = Color.FromArgb(255, 210, 90); } };
            if (tip != null) _tip.SetToolTip(k, tip);
            return k;
        }

        SessionPlan Read()
        {
            return new SessionPlan { Inputs = _in.Value, MonoAux = _mono.Value, StereoAux = _stereo.Value, GroupMono = _gMono.Value, GroupStereo = _gStereo.Value };
        }

        void Warn(string m) { _info.Text = m; _info.ForeColor = Color.FromArgb(255, 120, 110); System.Media.SystemSounds.Beep.Play(); }

        void Set(SessionPlan p) { _in.Value = p.Inputs; _mono.Value = p.MonoAux; _stereo.Value = p.StereoAux; _gMono.Value = p.GroupMono; _gStereo.Value = p.GroupStereo; }

        void UpdateSpare()
        {
            var p = Read();
            _spareCh.Text = (SessionPlan.MaxInputs - p.Inputs).ToString();
            int bus = p.SpareBusses();
            _spareBus.Text = bus.ToString();
            _spareBus.ForeColor = bus < 0 ? Color.Red : Color.Black;
        }

        void Commit()
        {
            var p = Read();
            if (p.MonoAux + p.StereoAux < 1) { Warn("At least one aux buss is needed."); return; }
            if (p.SpareBusses() < 0) { Warn("Not enough busses: reduce the aux or group count (a stereo buss uses two)."); return; }
            Plan = p;
            DialogResult = DialogResult.OK;
            Close();
        }

        // ------------------------------------------------------------ widgets

        void Lbl(string t, int x, int y, bool bold = false)
        {
            Controls.Add(new Label { Text = t, AutoSize = true, Location = new Point(x, y), BackColor = Color.Transparent, ForeColor = Color.Black, Font = bold ? new Font("Arial", 7.5f, FontStyle.Bold) : Font });
        }

        void Row(string t, int y) { Lbl(t, 12, y - 6); }

        readonly System.Collections.Generic.List<Rectangle> _shades = new System.Collections.Generic.List<Rectangle>(), _lines = new System.Collections.Generic.List<Rectangle>();
        void Line(int x, int y, int w) { _lines.Add(new Rectangle(x, y, w, 1)); }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            base.OnPaintBackground(e);
            using (var b = new SolidBrush(Shade)) foreach (var r in _shades) e.Graphics.FillRectangle(b, r);
            using (var b = new SolidBrush(Color.FromArgb(165, 165, 165))) foreach (var r in _lines) e.Graphics.FillRectangle(b, r);
        }

        CountBox Count(int x, int y, int v, int min, int max)
        {
            var c = new CountBox(min, max) { Location = new Point(x, y), Value = v };
            Controls.Add(c);
            return c;
        }

        void ReadOnly(int x, int y, int v) { var c = Count(x, y, v, 0, 99); c.Enabled = false; }

        void Fixed(int x, int y, int v)
        {
            var l = Box(x, y, 26); l.Text = v.ToString(); l.ForeColor = Color.Gray;
        }

        Label Box(int x, int y, int w)
        {
            var l = new Label { Bounds = new Rectangle(x, y, w, 18), BackColor = Color.FromArgb(235, 235, 235), BorderStyle = BorderStyle.FixedSingle, TextAlign = ContentAlignment.MiddleRight, Font = new Font("Arial", 10f, FontStyle.Bold) };
            Controls.Add(l);
            return l;
        }

        /// <summary>Numeric box styled like the Quantum3 count fields. Type a number, or use the wheel / arrow keys.</summary>
        class CountBox : TextBox
        {
            readonly int _min, _max;
            int _v;
            public event EventHandler ValueChanged;

            public CountBox(int min, int max)
            {
                _min = min; _max = max;
                Size = new Size(30, 20);
                TextAlign = HorizontalAlignment.Right;
                Font = new Font("Arial", 10f, FontStyle.Bold);
                ForeColor = NumText; BackColor = NumBack;
                BorderStyle = BorderStyle.FixedSingle;
                MaxLength = 3;
                KeyPress += (s, e) => { if (!char.IsDigit(e.KeyChar) && !char.IsControl(e.KeyChar)) e.Handled = true; };
                KeyDown += (s, e) => { if (e.KeyCode == Keys.Up) { Value++; e.Handled = true; } else if (e.KeyCode == Keys.Down) { Value--; e.Handled = true; } };
                MouseWheel += (s, e) => { Value += e.Delta > 0 ? 1 : -1; };
                TextChanged += (s, e) => { int n; if (int.TryParse(Text, out n) && n >= _min && n <= _max && n != _v) { _v = n; Fire(); } };
                Leave += (s, e) => { Text = _v.ToString(); };
            }

            public int Value
            {
                get { return _v; }
                set { int n = Math.Max(_min, Math.Min(_max, value)); bool ch = n != _v; _v = n; Text = n.ToString(); if (ch) Fire(); }
            }

            void Fire() { var h = ValueChanged; if (h != null) h(this, EventArgs.Empty); }
        }
    }
}
