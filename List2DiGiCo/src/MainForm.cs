using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace List2DiGiCo
{
    public class MainForm : Form
    {
        Library _lib;
        string _configDir;
        List<InputRow> _inputs = new List<InputRow>();
        List<OutputRow> _outputs = new List<OutputRow>();

        DataTable _tIn, _tOut, _tMix;
        DataGridView _gIn, _gOut, _gMix, _gPatch;
        ComboBox _cbInStart, _cbOutStart;
        List<SocketInfo> _inSock = new List<SocketInfo>(), _outSock = new List<SocketInfo>();   // template sockets, patch order
        DataGridViewComboBoxColumn _colSock, _colOutL, _colOutR;
        Key _chkPatch, _chkPreamp;

        /// <summary>Combo item: raw socket name (stored) + readable label.</summary>
        public class SockItem { public string Name { get; set; } public string Text { get; set; } }

        List<SockItem> SockItems(List<SocketInfo> l)
        {
            var r = new List<SockItem> { new SockItem { Name = "", Text = "—" } };
            r.AddRange(l.Select(x => new SockItem { Name = x.Name, Text = SocketInfo.Display(x.Name) }));
            return r;
        }

        void LoadSockets()
        {
            try
            {
                var s = LoadTemplate();
                _inSock = Patcher.InputOrder(s.Sockets(false));
                _outSock = Patcher.OutputOrder(s.Sockets(true));
            }
            catch { _inSock = new List<SocketInfo>(); _outSock = new List<SocketInfo>(); }
            if (_colSock != null) _colSock.DataSource = SockItems(_inSock);
            if (_colOutL != null) { _colOutL.DataSource = SockItems(_outSock); _colOutR.DataSource = SockItems(_outSock); }
            if (_cbInStart != null) FillStart(_cbInStart, _inSock);
            if (_cbOutStart != null) FillStart(_cbOutStart, _outSock);
            if (_strip != null) _strip.SetSockets(_inSock);
        }

        void FillStart(ComboBox cb, List<SocketInfo> l)
        {
            cb.DisplayMember = "Text"; cb.ValueMember = "Name";
            cb.DataSource = l.Select(x => new SockItem { Name = x.Name, Text = SocketInfo.Display(x.Name) }).ToList();
        }

        DataGridViewComboBoxColumn SockColumn(string name, string prop, List<SocketInfo> l)
        {
            return new DataGridViewComboBoxColumn
            {
                Name = name, HeaderText = name, DataPropertyName = prop, DataSource = SockItems(l), ValueMember = "Name", DisplayMember = "Text",
                FlatStyle = FlatStyle.Flat, DisplayStyle = DataGridViewComboBoxDisplayStyle.Nothing, Width = 130, AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
                SortMode = DataGridViewColumnSortMode.NotSortable
            };
        }

        void AutoPatchInputs(int start)
        {
            Patcher.AutoInputs(_inputs, _inSock, start);
        }

        void AutoPatchOutputs(int start)
        {
            Patcher.AutoOutputs(_outputs, _outSock, start);
        }
        TextBox _txtLog;
        Key _chkNames, _chkEq, _chkFaders, _chkAuxNames, _chkAuxSends, _chkPan;
        Label _status, _lblStructure, _lblTemplate, _summary;
        ChannelStrip _strip;
        string _templatePath = ShowfileWriter.DefaultTemplatePath();
        string _title = "";
        SessionPlan _plan;          // null = follow the imported list
        bool _sync;                 // grid <-> strip update in progress

        readonly List<Key> _tabKeys = new List<Key>();
        readonly List<Control> _pages = new List<Control>();
        readonly ToolTip _tipMain = new ToolTip { InitialDelay = 400 };
        Panel _content;

        const string ColEq = "EQ";

        public MainForm()
        {
            Text = "Rider → Quantum3";
            Width = 1500; Height = 940;
            MinimumSize = new Size(1100, 700);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.Bg; ForeColor = Theme.Text;
            Font = Theme.F(9f);
            KeyPreview = true;
            AllowDrop = true;

            _configDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config");
            _lib = Library.Load(_configDir);
            LoadSockets();

            // header: logo, main actions, summary
            var head = new Panel { Dock = DockStyle.Top, Height = 62, BackColor = Theme.Panel };
            head.Paint += (s, e) => { using (var p = new Pen(Theme.Lit, 2)) e.Graphics.DrawLine(p, 0, head.Height - 1, head.Width, head.Height - 1); };
            head.Controls.Add(new Label { Text = "RIDER ▸ QUANTUM", Font = Theme.F(15f, true), ForeColor = Theme.Lit, Bounds = new Rectangle(14, 8, 230, 28) });
            head.Controls.Add(new Label { Text = "input / output list  →  DiGiCo showfile", Font = Theme.F(8f), ForeColor = Theme.Dim, Bounds = new Rectangle(16, 36, 230, 16) });
            int x = 250;
            Func<string, int, Color?, EventHandler, string, Key> hk = (t, w, lit, click, tip) =>
            {
                var k = new Key(t, w, 40) { Location = new Point(x, 11) };
                if (lit.HasValue) { k.LitColor = lit.Value; k.On = true; }
                k.Click += click; x += w + 8;
                _tipMain.SetToolTip(k, tip);
                head.Controls.Add(k);
                return k;
            };
            hk("IMPORT FILE…", 140, Theme.Lit, (s, e) => ImportFile(null), "PDF, Excel (.xlsx), CSV or TSV (Ctrl+O). Input and output lists in one file are split automatically. You can also drop files on the window.");
            hk("PASTE", 80, null, (s, e) => PasteAny(), "Paste cells copied from Excel / Google Sheets (Ctrl+Shift+V).");
            hk("SESSION STRUCTURE", 170, null, (s, e) => EditStructure(), "Channel, aux and group counts (Ctrl+T).");
            hk("SAVE SHOWFILE", 160, Theme.Orange, (s, e) => SaveShowfile(), "Write the Quantum3 .ses file (Ctrl+S).");
            _summary = new Label { Bounds = new Rectangle(x + 10, 8, 560, 46), ForeColor = Theme.Text, Font = Theme.F(9f), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            head.Controls.Add(_summary);

            // page selector
            var tabs = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, BackColor = Theme.Bg, Padding = new Padding(8, 6, 8, 0) };
            _content = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg };
            AddPage(tabs, "INPUTS", InputsPage());
            AddPage(tabs, "OUTPUTS / AUXES", OutputsPage());
            AddPage(tabs, "MONITOR MIXES", MixPage());
            AddPage(tabs, "PATCH", PatchPage());
            AddPage(tabs, "BUILD", BuildPage());

            _status = new Label { Dock = DockStyle.Bottom, Height = 26, Padding = new Padding(10, 5, 0, 0), BackColor = Theme.Panel, ForeColor = Theme.Dim,
                Text = "Drop a PDF / Excel / CSV input-output list on the window, or press IMPORT FILE." };

            Controls.Add(_content);
            Controls.Add(tabs);
            Controls.Add(head);
            Controls.Add(_status);
            ShowPage(0);
            UpdateSummary();

            DragEnter += (s, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            DragDrop += (s, e) => { var f = e.Data.GetData(DataFormats.FileDrop) as string[]; if (f != null && f.Length > 0) ImportFile(f[0]); };
            KeyDown += (s, e) =>
            {
                if (e.Control && e.KeyCode == Keys.O) { ImportFile(null); e.Handled = true; }
                else if (e.Control && e.KeyCode == Keys.S) { SaveShowfile(); e.Handled = true; }
                else if (e.Control && e.KeyCode == Keys.T) { EditStructure(); e.Handled = true; }
                else if (e.Control && e.Shift && e.KeyCode == Keys.V) { PasteAny(); e.Handled = true; }
                else if (e.Control && e.KeyCode >= Keys.D1 && e.KeyCode <= Keys.D5) { ShowPage(e.KeyCode - Keys.D1); e.Handled = true; }
            };
        }

        void AddPage(FlowLayoutPanel bar, string title, Control page)
        {
            int idx = _pages.Count;
            var k = new Key(title, Math.Max(110, TextRenderer.MeasureText(title, Theme.F(8.5f, true)).Width + 34), 32) { LitColor = Theme.Lit, Margin = new Padding(2, 0, 2, 0) };
            k.Click += (s, e) => ShowPage(idx);
            _tipMain.SetToolTip(k, "Ctrl+" + (idx + 1));
            bar.Controls.Add(k);
            _tabKeys.Add(k);
            page.Dock = DockStyle.Fill; page.Visible = false;
            _pages.Add(page);
            _content.Controls.Add(page);
        }

        void ShowPage(int i)
        {
            if (i < 0 || i >= _pages.Count) return;
            for (int k = 0; k < _pages.Count; k++) { _pages[k].Visible = k == i; _tabKeys[k].On = k == i; }
            if (i == 3) { PullTables(); BuildPatch(); }
            if (i == 4) UpdateStructureLabel();
        }

        Key Btn(string text, EventHandler click, int w = 0)
        {
            var k = new Key(text, w > 0 ? w : TextRenderer.MeasureText(text, Theme.F(8.5f, true)).Width + 28, 30);
            k.Click += click;
            return k;
        }

        DataGridView Grid()
        {
            var g = new DataGridView
            {
                Dock = DockStyle.Fill, BackgroundColor = Theme.Bg, ForeColor = Theme.Text, BorderStyle = BorderStyle.None, GridColor = Theme.Grid,
                AllowUserToAddRows = false, RowHeadersWidth = 22, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells,
                SelectionMode = DataGridViewSelectionMode.CellSelect, CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing, ColumnHeadersHeight = 30
            };
            g.RowTemplate.Height = 26;
            g.EnableHeadersVisualStyles = false;
            g.ColumnHeadersDefaultCellStyle.BackColor = Theme.Panel2;
            g.ColumnHeadersDefaultCellStyle.ForeColor = Theme.Text;
            g.ColumnHeadersDefaultCellStyle.Font = Theme.F(8.5f, true);
            g.RowHeadersDefaultCellStyle.BackColor = Theme.Panel;
            g.DefaultCellStyle.BackColor = Color.FromArgb(30, 32, 36);
            g.DefaultCellStyle.ForeColor = Theme.Text;
            g.DefaultCellStyle.SelectionBackColor = Color.FromArgb(0, 90, 130);
            g.DefaultCellStyle.SelectionForeColor = Color.White;
            g.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(36, 38, 43);
            g.DataError += (s, e) => { e.ThrowException = false; };
            return g;
        }

        Panel Bar(params Control[] items)
        {
            var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(6, 5, 6, 0), BackColor = Theme.Panel };
            foreach (var c in items) bar.Controls.Add(c);
            return bar;
        }

        Label Hint(string t)
        {
            return new Label { Text = t, AutoSize = true, ForeColor = Theme.Dim, Margin = new Padding(12, 9, 3, 0) };
        }

        // ------------------------------------------------------------ pages

        Control InputsPage()
        {
            var p = new Panel { BackColor = Theme.Bg };
            _tIn = new DataTable();
            _tIn.Columns.Add("Ch", typeof(int));
            _tIn.Columns.Add("Name", typeof(string));
            _tIn.Columns.Add("Socket", typeof(string));
            _tIn.Columns.Add("Mic", typeof(string));
            _tIn.Columns.Add("48V", typeof(bool));
            _tIn.Columns.Add("Gain dB", typeof(double));
            _tIn.Columns.Add("HPF Hz", typeof(double));
            _tIn.Columns.Add(ColEq, typeof(string));
            _tIn.Columns.Add("Role", typeof(string));
            _tIn.Columns.Add("Notes", typeof(string));
            _tIn.Columns.Add("Check", typeof(string));
            _gIn = Grid();
            _colSock = SockColumn("Socket", "Socket", _inSock);
            _gIn.Columns.Add(_colSock);
            _gIn.DataSource = _tIn;
            _gIn.DataBindingComplete += (s, e) =>
            {
                foreach (DataGridViewColumn c in _gIn.Columns) c.SortMode = DataGridViewColumnSortMode.NotSortable;
                var eq = _gIn.Columns[ColEq];
                if (eq != null) { eq.ReadOnly = true; eq.AutoSizeMode = DataGridViewAutoSizeColumnMode.None; eq.Width = 120; eq.ToolTipText = "Edit in the channel strip"; }
                if (_gIn.Columns["Check"] != null) _gIn.Columns["Check"].ReadOnly = true;
                _colSock.DisplayIndex = Math.Min(2, _gIn.Columns.Count - 1);
            };
            _gIn.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0 || e.RowIndex >= _tIn.Rows.Count) return;
                var col = _gIn.Columns[e.ColumnIndex].Name;
                if (col == "Check" && e.Value != null && e.Value.ToString().Length > 0) e.CellStyle.ForeColor = Theme.Orange;
                if (col == "Ch") { e.CellStyle.BackColor = Theme.RoleColor(_tIn.Rows[e.RowIndex]["Role"].ToString()); e.CellStyle.ForeColor = Color.White; e.CellStyle.Font = Theme.F(9f, true); }
            };
            _gIn.CellPainting += (s, e) =>
            {
                if (e.RowIndex < 0 || e.ColumnIndex < 0 || e.RowIndex >= _tIn.Rows.Count || _gIn.Columns[e.ColumnIndex].Name != ColEq) return;
                e.PaintBackground(e.CellBounds, (e.State & DataGridViewElementStates.Selected) != 0);
                var row = _tIn.Rows[e.RowIndex];
                double hpf = row["HPF Hz"] == DBNull.Value ? 0 : (double)row["HPF Hz"];
                EqGraph.DrawMini(e.Graphics, Rectangle.Inflate(e.CellBounds, -3, -3), row[ColEq].ToString(), hpf);
                e.Handled = true;
            };
            _gIn.CellValueChanged += (s, e) => { if (!_sync && e.RowIndex >= 0) GridEdited(e.RowIndex, _gIn.Columns[e.ColumnIndex].Name); };
            _gIn.CurrentCellDirtyStateChanged += (s, e) => { if (_gIn.IsCurrentCellDirty && (_gIn.CurrentCell is DataGridViewCheckBoxCell || _gIn.CurrentCell is DataGridViewComboBoxCell)) _gIn.CommitEdit(DataGridViewDataErrorContexts.Commit); };
            _gIn.SelectionChanged += (s, e) => { if (!_sync) BindStrip(); };

            _strip = new ChannelStrip(_lib) { Location = new Point(0, 0) };
            _strip.SetSockets(_inSock);
            _strip.Changed += (s, e) => StripEdited();
            _strip.Prev += (s, e) => MoveSel(-1);
            _strip.Next += (s, e) => MoveSel(1);
            _strip.ApplyToRole += (s, e) => CopyToRole();
            var side = new Panel { Dock = DockStyle.Right, Width = _strip.Width + SystemInformation.VerticalScrollBarWidth + 4, AutoScroll = true, BackColor = Theme.Panel };
            side.Controls.Add(_strip);

            var bar = Bar(Btn("+ CHANNEL", (s, e) => AddChannel()), Btn("DELETE", (s, e) => DeleteChannels()), Btn("CHANNEL ORDER…", (s, e) => Status(ChannelOrder())),
                          Btn("RE-APPLY RULES", (s, e) => { ReloadLib(); Reanalyze(); }), Btn("MIC & INSTRUMENT RULES…", (s, e) => Process.Start("explorer.exe", _configDir)),
                          Hint("Click a channel to edit it in the strip. PgUp / PgDn step through channels."));
            p.Controls.Add(_gIn);
            p.Controls.Add(side);
            p.Controls.Add(bar);
            return p;
        }

        Control OutputsPage()
        {
            var p = new Panel { BackColor = Theme.Bg };
            _tOut = new DataTable();
            _tOut.Columns.Add("Aux", typeof(int));
            _tOut.Columns.Add("Name", typeof(string));
            _tOut.Columns.Add("Stereo", typeof(bool));
            _tOut.Columns.Add("Stagebox outs", typeof(string));
            _tOut.Columns.Add("Out L", typeof(string));
            _tOut.Columns.Add("Out R", typeof(string));
            _tOut.Columns.Add("Mix type", typeof(string));
            _gOut = Grid();
            _colOutL = SockColumn("Out L", "Out L", _outSock); _colOutR = SockColumn("Out R", "Out R", _outSock);
            _gOut.Columns.Add(_colOutL); _gOut.Columns.Add(_colOutR);
            _gOut.DataSource = _tOut;
            _gOut.DataBindingComplete += (s, e) => { foreach (DataGridViewColumn c in _gOut.Columns) c.SortMode = DataGridViewColumnSortMode.NotSortable; if (_gOut.Columns["Mix type"] != null) _gOut.Columns["Mix type"].ReadOnly = true; _colOutL.DisplayIndex = Math.Min(4, _gOut.Columns.Count - 1); _colOutR.DisplayIndex = Math.Min(5, _gOut.Columns.Count - 1); };
            _gOut.CurrentCellDirtyStateChanged += (s, e) => { if (_gOut.IsCurrentCellDirty && (_gOut.CurrentCell is DataGridViewCheckBoxCell || _gOut.CurrentCell is DataGridViewComboBoxCell)) _gOut.CommitEdit(DataGridViewDataErrorContexts.Commit); };
            _gOut.CellValueChanged += (s, e) => { if (!_sync && e.RowIndex >= 0) BeginInvoke((Action)(() => { PullTables(); PushOutputs(); BuildMix(); UpdateSummary(); })); };
            _gOut.CellFormatting += (s, e) => { if (e.RowIndex >= 0 && _gOut.Columns[e.ColumnIndex].Name == "Aux") { e.CellStyle.BackColor = Color.FromArgb(0, 90, 130); e.CellStyle.Font = Theme.F(9f, true); } };
            p.Controls.Add(_gOut);
            p.Controls.Add(Bar(Btn("+ MIX", (s, e) => AddMix()), Btn("DELETE", (s, e) => DeleteMixes()), Btn("AUX ORDER…", (s, e) => Status(AuxOrder())),
                               Hint("Stereo = IEM pair. Mix type comes from the name and drives the automatic monitor mix.")));
            return p;
        }

        Control MixPage()
        {
            var p = new Panel { BackColor = Theme.Bg };
            _gMix = Grid();
            _gMix.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0 || e.ColumnIndex < 2 || e.Value == null) return;
                var v = e.Value.ToString();
                double d;
                e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                if (v == "off" || v.Length == 0) { e.CellStyle.ForeColor = Color.FromArgb(80, 84, 90); return; }
                if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                {
                    double t = Math.Max(0, Math.Min(1, (d + 30) / 30));
                    e.CellStyle.BackColor = Color.FromArgb((int)(30 + t * 10), (int)(40 + t * 90), (int)(50 + t * 120));
                    if (d >= -3) { e.CellStyle.Font = Theme.F(9f, true); e.CellStyle.ForeColor = Color.White; }
                }
            };
            p.Controls.Add(_gMix);
            p.Controls.Add(Bar(Btn("REBUILD MIXES", (s, e) => { PullTables(); BuildMix(); }),
                               Hint("Send levels in dB, \"off\" = send off. Each musician hears their own source up front; drummer gets kit + click; timecode is never sent.")));
            return p;
        }

        Control PatchPage()
        {
            var p = new Panel { BackColor = Theme.Bg };
            Func<ComboBox> cb = () => new ComboBox { Width = 190, DropDownStyle = ComboBoxStyle.DropDownList, BackColor = Theme.Screen, ForeColor = Theme.Text, FlatStyle = FlatStyle.Flat, Margin = new Padding(3, 4, 3, 0), MaxDropDownItems = 30 };
            _cbInStart = cb(); _cbOutStart = cb();
            FillStart(_cbInStart, _inSock); FillStart(_cbOutStart, _outSock);
            _gPatch = Grid();
            _gPatch.ReadOnly = true;
            _gPatch.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0) return;
                var col = _gPatch.Columns[e.ColumnIndex].Name;
                if (col == "Note" && e.Value != null && e.Value.ToString().Contains("twice")) e.CellStyle.ForeColor = Theme.Red;
                if (col == "48V" && e.Value != null && e.Value.ToString() == "ON") { e.CellStyle.BackColor = Theme.Red; e.CellStyle.ForeColor = Color.White; }
            };
            p.Controls.Add(_gPatch);
            p.Controls.Add(Bar(new Label { Text = "Ch 1 starts at", AutoSize = true, Margin = new Padding(3, 9, 3, 0) }, _cbInStart,
                               Btn("AUTO PATCH INPUTS", (s, e) => { PullTables(); AutoPatchInputs(_cbInStart.SelectedIndex); PushInputs(); BuildPatch(); Status("Inputs patched by channel number from " + _cbInStart.Text + "."); }),
                               new Label { Text = "Stagebox out 1 =", AutoSize = true, Margin = new Padding(16, 9, 3, 0) }, _cbOutStart,
                               Btn("AUTO PATCH OUTPUTS", (s, e) => { PullTables(); AutoPatchOutputs(_cbOutStart.SelectedIndex); PushOutputs(); BuildPatch(); Status("Outputs patched from the list's stagebox numbers, starting at " + _cbOutStart.Text + "."); }),
                               Btn("EXPORT PATCH SHEET…", (s, e) => ExportPatch()),
                               Hint("Patch, gain and 48V are written into the showfile. Change single sockets in the INPUTS / OUTPUTS grids or the channel strip.")));
            return p;
        }

        Control BuildPage()
        {
            var p = new Panel { BackColor = Theme.Bg };
            var left = new Panel { Dock = DockStyle.Left, Width = 400, BackColor = Theme.Panel, AutoScroll = true };
            int y = 14;
            Func<string, Label> head = t => { var l = new Label { Text = t, Bounds = new Rectangle(14, y, 370, 18), ForeColor = Theme.Lit, Font = Theme.F(9f, true) }; left.Controls.Add(l); y += 22; return l; };
            Func<Label> info = () => { var l = new Label { Bounds = new Rectangle(14, y, 370, 36), ForeColor = Theme.Dim }; left.Controls.Add(l); y += 38; return l; };
            Action<Control> put = c => { c.Location = new Point(14, y); left.Controls.Add(c); y += c.Height + 8; };

            head("TEMPLATE SESSION");
            _lblTemplate = info();
            put(Btn("USE ANOTHER TEMPLATE…", (s, e) => PickTemplate(), 220));
            y += 6;
            head("SESSION STRUCTURE");
            _lblStructure = info();
            put(Btn("SESSION STRUCTURE…", (s, e) => EditStructure(), 220));
            y += 6;
            head("WRITE INTO THE SHOWFILE");
            Func<string, Key> opt = t => { var k = new Key(t, 370, 28) { Toggle = true, On = true, LitColor = Theme.Green }; put(k); y -= 4; return k; };
            _chkNames = opt("CHANNEL NAMES");
            _chkEq = opt("HPF + EQ");
            _chkFaders = opt("FADERS AT 0 dB (INPUTS + AUXES)");
            _chkPan = opt("PAN L / R CHANNELS (NAME ENDS IN L / R)");
            _chkAuxNames = opt("AUX NAMES");
            _chkAuxSends = opt("MONITOR MIXES (AUX SENDS)");
            _chkPatch = opt("PATCH: INPUT + OUTPUT SOCKETS");
            _chkPreamp = opt("ANALOG GAIN + 48V ON THE SOCKETS");
            y += 12;
            var save = new Key("SAVE SHOWFILE (.ses)…", 370, 46) { LitColor = Theme.Orange, On = true, Font = Theme.F(11f, true) };
            save.Click += (s, e) => SaveShowfile();
            put(save);
            left.Controls.Add(new Label { Bounds = new Rectangle(14, y, 370, 60), ForeColor = Theme.Dim, Text = "Gain and 48V are set on the socket each channel is patched to (PATCH page)." });

            _txtLog = new TextBox { Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Both, WordWrap = false, ReadOnly = true, BackColor = Theme.Screen, ForeColor = Color.FromArgb(150, 230, 170), Font = new Font("Consolas", 9f), BorderStyle = BorderStyle.None };
            p.Controls.Add(_txtLog);
            p.Controls.Add(left);
            return p;
        }

        // ------------------------------------------------------------ import

        void ReloadLib()
        {
            _lib = Library.Load(_configDir);
        }

        void ImportFile(string f)
        {
            if (f == null)
                using (var d = new OpenFileDialog { Title = "Input / output list", Filter = "Lists (*.pdf;*.xlsx;*.xlsm;*.csv;*.tsv;*.txt)|*.pdf;*.xlsx;*.xlsm;*.csv;*.tsv;*.txt|All files|*.*" })
                {
                    if (d.ShowDialog(this) != DialogResult.OK) return;
                    f = d.FileName;
                }
            try
            {
                Cursor = Cursors.WaitCursor;
                var split = SectionSplitter.Split(f);
                Cursor = Cursors.Default;
                if (split.All.Count == 0 || split.All.All(r => r.All(c => string.IsNullOrWhiteSpace(c))))
                {
                    Status(Path.GetFileName(f) + ": no text found." + (f.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ? " A scanned PDF has no text layer: export the list from Excel / Sheets instead." : ""));
                    return;
                }
                if (Take(split, Path.GetFileName(f)) && string.IsNullOrEmpty(_title)) _title = Path.GetFileNameWithoutExtension(f);
            }
            catch (Exception ex) { Cursor = Cursors.Default; Error(ex); }
        }

        void PasteAny()
        {
            if (!Clipboard.ContainsText()) { Status("Clipboard has no text. Copy the list cells in Excel / Sheets first."); return; }
            Take(SectionSplitter.SplitRows(TableReader.Parse(Clipboard.GetText(), null)), "clipboard");
        }

        /// <summary>Imports a split file; asks only when the file holds both lists (or nothing was recognised).</summary>
        bool Take(SplitResult split, string source)
        {
            int ins = ListParser.ParseInputs(split.Inputs).Count, outs = ListParser.ParseOutputs(split.Outputs).Count;
            bool useIn = ins > 0, useOut = outs > 0;
            if ((ins > 0 && outs > 0) || (ins == 0 && outs == 0))
                using (var f = new ImportForm(split, source))
                {
                    if (f.ShowDialog(this) != DialogResult.OK) return false;
                    useIn = f.ImportInputs && split.Inputs.Count > 0; useOut = f.ImportOutputs && split.Outputs.Count > 0;
                }
            if (useIn) LoadInputs(split.Inputs);
            if (useOut) LoadOutputs(split.Outputs);
            _plan = null;
            UpdateSummary();
            ShowPage(0);
            if (_inputs.Count > 0) MoveSel(-_inputs.Count);
            Status(string.Format("{0}: {1} inputs, {2} output mixes. {3} channel(s) need a look (orange Check column).", source, _inputs.Count, _outputs.Count, _inputs.Count(r => r.Check.Length > 0)));
            return true;
        }

        public void LoadInputs(List<string[]> rows)
        {
            _inputs = ListParser.ParseInputs(rows);
            foreach (var r in _inputs) Analyzer.Apply(r, _lib);
            Analyzer.ApplyContext(_inputs, _lib);
            AutoPatchInputs(_cbInStart != null && _cbInStart.SelectedIndex > 0 ? _cbInStart.SelectedIndex : 0);
            PushInputs();
            BuildMix();
            BuildPatch();
        }

        public void LoadOutputs(List<string[]> rows)
        {
            _outputs = ListParser.ParseOutputs(rows);
            AutoPatchOutputs(_cbOutStart != null && _cbOutStart.SelectedIndex > 0 ? _cbOutStart.SelectedIndex : 0);
            PushOutputs();
            BuildMix();
            BuildPatch();
        }

        void Reanalyze()
        {
            PullTables();
            foreach (var r in _inputs) Analyzer.Apply(r, _lib);
            Analyzer.ApplyContext(_inputs, _lib);
            PushInputs();
            BuildMix();
            Status("Rules re-applied from the config files.");
        }

        // ------------------------------------------------------------ inputs <-> grid <-> strip

        void PushInputs()
        {
            _sync = true;
            _tIn.Rows.Clear();
            foreach (var r in _inputs) _tIn.Rows.Add(r.Ch, r.Name, r.Socket, r.Mic, r.Phantom, r.Gain, r.Hpf, r.Eq, r.Role, r.Notes, r.Check);
            _sync = false;
            BindStrip();
        }

        void PushInputRow(int i)
        {
            if (i < 0 || i >= _inputs.Count || i >= _tIn.Rows.Count) return;
            var r = _inputs[i];
            _sync = true;
            _tIn.Rows[i].ItemArray = new object[] { r.Ch, r.Name, r.Socket, r.Mic, r.Phantom, r.Gain, r.Hpf, r.Eq, r.Role, r.Notes, r.Check };
            _sync = false;
            _gIn.InvalidateRow(i);
        }

        int SelectedInput()
        {
            return _gIn.CurrentCell != null ? _gIn.CurrentCell.RowIndex : -1;
        }

        void BindStrip()
        {
            int i = SelectedInput();
            _strip.Bind(i >= 0 && i < _inputs.Count ? _inputs[i] : null);
        }

        void GridEdited(int i, string col)
        {
            if (i >= _inputs.Count) return;
            var d = _tIn.Rows[i];
            var r = _inputs[i];
            if (d["Ch"] != DBNull.Value) r.Ch = (int)d["Ch"];
            r.Name = d["Name"].ToString();
            r.Mic = d["Mic"].ToString();
            r.Socket = d["Socket"].ToString();
            r.Phantom = d["48V"] != DBNull.Value && (bool)d["48V"];
            r.Gain = d["Gain dB"] == DBNull.Value ? 0 : (double)d["Gain dB"];
            r.Hpf = d["HPF Hz"] == DBNull.Value ? 0 : (double)d["HPF Hz"];
            r.Role = d["Role"].ToString();
            r.Notes = d["Notes"].ToString();
            if (col == "Mic")
            {
                var m = _lib.MatchMic(r.Mic);
                if (m != null) { r.Gain = m.Gain; r.Phantom = m.Phantom; }
            }
            if (col == "Name" && (r.Role == "" || r.Role == "default")) Analyzer.Apply(r, _lib);
            BeginInvoke((Action)(() =>
            {
                PushInputRow(i);
                if (i == SelectedInput()) _strip.Bind(r);
                if (col == "Name" || col == "Role") BuildMix();
                UpdateSummary();
            }));
        }

        void StripEdited()
        {
            int i = _inputs.IndexOf(_strip.Row);
            if (i >= 0) PushInputRow(i);
        }

        void MoveSel(int by)
        {
            if (_inputs.Count == 0 || _gIn.Rows.Count == 0) return;
            int i = SelectedInput();
            int j = Math.Max(0, Math.Min(_gIn.Rows.Count - 1, (i < 0 ? 0 : i) + by));
            int col = _gIn.CurrentCell != null ? _gIn.CurrentCell.ColumnIndex : 1;
            _gIn.CurrentCell = _gIn.Rows[j].Cells[col];
        }

        void CopyToRole()
        {
            var src = _strip.Row;
            if (src == null) return;
            int n = 0;
            for (int i = 0; i < _inputs.Count; i++)
            {
                var r = _inputs[i];
                if (r == src || r.Role != src.Role) continue;
                r.Hpf = src.Hpf; r.Eq = src.Eq; n++;
                PushInputRow(i);
            }
            Status("HPF + EQ copied to " + n + " other '" + src.Role + "' channel(s).");
        }

        void AddChannel()
        {
            int ch = _inputs.Count == 0 ? 1 : _inputs.Max(x => x.Ch) + 1;
            var r = new InputRow { Ch = ch, Name = "Ch " + ch };
            if (ch - 1 < _inSock.Count) r.Socket = _inSock[ch - 1].Name;
            Analyzer.Apply(r, _lib);
            _inputs.Add(r);
            PushInputs();
            BuildMix();
            MoveSel(_inputs.Count);
            UpdateSummary();
        }

        void DeleteChannels()
        {
            var rows = _gIn.SelectedCells.Cast<DataGridViewCell>().Select(c => c.RowIndex).Distinct().OrderByDescending(x => x).ToList();
            if (rows.Count == 0) return;
            foreach (var i in rows) if (i < _inputs.Count) _inputs.RemoveAt(i);
            PushInputs();
            BuildMix();
            UpdateSummary();
            Status(rows.Count + " channel(s) deleted.");
        }

        string ChannelOrder()
        {
            if (_inputs.Count == 0) return "Import an input list first.";
            using (var f = new OrderForm("Channel order", _inputs.Count, i => "Ch " + _inputs[i].Ch + "   " + _inputs[i].Name, "Select a source and move it (Alt+Up / Alt+Down). Channel numbers stay in sequence."))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return "Channel order unchanged.";
                var chans = _inputs.Select(r => r.Ch).OrderBy(c => c).ToList();
                var re = f.Order.Select(i => _inputs[i]).ToList();
                for (int k = 0; k < re.Count; k++) re[k].Ch = chans[k];
                _inputs = re;
            }
            PushInputs(); BuildMix(); BuildPatch();
            return "Channel order changed (monitor mixes rebuilt).";
        }

        void AddMix()
        {
            PullTables();
            _outputs.Add(new OutputRow { Mix = _outputs.Count == 0 ? 1 : _outputs.Max(o => o.Mix) + 1, Name = "MIX " + (_outputs.Count + 1) });
            PushOutputs(); BuildMix(); UpdateSummary();
        }

        void DeleteMixes()
        {
            PullTables();
            var rows = _gOut.SelectedCells.Cast<DataGridViewCell>().Select(c => c.RowIndex).Distinct().OrderByDescending(x => x).ToList();
            foreach (var i in rows) if (i < _outputs.Count) _outputs.RemoveAt(i);
            PushOutputs(); BuildMix(); UpdateSummary();
        }

        string AuxOrder()
        {
            PullTables();
            if (_outputs.Count == 0) return "Import an output list first.";
            using (var f = new OrderForm("Aux order", _outputs.Count, i => _outputs[i].Name + (_outputs[i].Stereo ? "   (stereo)" : ""), "Mono mixes take the first auxes, stereo mixes follow (Quantum3 order)."))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return "Aux order unchanged.";
                _outputs = f.Order.Select(i => _outputs[i]).ToList();
                for (int k = 0; k < _outputs.Count; k++) _outputs[k].Mix = k + 1;
            }
            PushOutputs(); BuildMix(); BuildPatch();
            return "Aux order changed (monitor mixes rebuilt).";
        }

        void PushOutputs()
        {
            _sync = true;
            _tOut.Rows.Clear();
            foreach (var o in _outputs)
            {
                string role, num; List<string> tok;
                var kind = MixEngine.ClassifyAux(o.Name, _lib, out role, out num, out tok);
                _tOut.Rows.Add(o.Mix, o.Name, o.Stereo, string.Join(",", o.BoxOuts), o.Sockets.Count > 0 ? o.Sockets[0] : "", o.Sockets.Count > 1 ? o.Sockets[1] : "", kind + (role != "" ? " (" + role + (num != "" ? " " + num : "") + ")" : tok.Count > 0 ? " (" + string.Join(" ", tok) + ")" : ""));
            }
            _sync = false;
        }

        /// <summary>Reads user edits back from the grids.</summary>
        void PullTables()
        {
            _gIn.EndEdit(); _gOut.EndEdit(); _gMix.EndEdit();
            for (int i = 0; i < _inputs.Count && i < _tIn.Rows.Count; i++)
            {
                var d = _tIn.Rows[i]; var r = _inputs[i];
                if (d["Ch"] != DBNull.Value) r.Ch = (int)d["Ch"];
                r.Name = d["Name"].ToString(); r.Mic = d["Mic"].ToString(); r.Socket = d["Socket"].ToString(); r.Notes = d["Notes"].ToString(); r.Role = d["Role"].ToString();
                r.Gain = d["Gain dB"] == DBNull.Value ? 0 : (double)d["Gain dB"];
                r.Phantom = d["48V"] != DBNull.Value && (bool)d["48V"];
                r.Hpf = d["HPF Hz"] == DBNull.Value ? 0 : (double)d["HPF Hz"];
                r.Eq = d[ColEq].ToString();
            }
            _outputs = new List<OutputRow>();
            foreach (DataRow d in _tOut.Rows)
            {
                var o = new OutputRow { Mix = d["Aux"] == DBNull.Value ? _outputs.Count + 1 : (int)d["Aux"], Name = d["Name"].ToString() };
                foreach (var s in d["Stagebox outs"].ToString().Split(new[] { ',', ' ', '/' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    int n; if (int.TryParse(s, out n)) o.BoxOuts.Add(n);
                }
                if (d["Stereo"] != DBNull.Value) o.StereoOverride = (bool)d["Stereo"];
                o.Sockets = new List<string> { d["Out L"].ToString(), d["Out R"].ToString() };
                if (o.Sockets[1].Length == 0) o.Sockets.RemoveAt(1);
                if (o.Sockets[0].Length == 0 && o.Sockets.Count == 1) o.Sockets.Clear();
                _outputs.Add(o);
            }
        }

        void BuildMix()
        {
            _tMix = new DataTable();
            _tMix.Columns.Add("Ch", typeof(int));
            _tMix.Columns.Add("Name", typeof(string));
            foreach (var o in _outputs) _tMix.Columns.Add(o.Mix + " " + o.Name, typeof(string));
            var sends = MixEngine.Generate(_inputs, _outputs, _lib);
            for (int i = 0; i < _inputs.Count; i++)
            {
                var row = _tMix.NewRow();
                row[0] = _inputs[i].Ch; row[1] = _inputs[i].Name;
                for (int m = 0; m < _outputs.Count; m++)
                    row[m + 2] = double.IsNegativeInfinity(sends[i, m]) ? "off" : sends[i, m].ToString("0", CultureInfo.InvariantCulture);
                _tMix.Rows.Add(row);
            }
            _gMix.DataSource = _tMix;
            foreach (DataGridViewColumn c in _gMix.Columns) c.SortMode = DataGridViewColumnSortMode.NotSortable;
            if (_gMix.Columns.Count > 1) { _gMix.Columns[0].ReadOnly = true; _gMix.Columns[1].ReadOnly = true; _gMix.Columns[1].Frozen = true; }
        }

        double[,] ReadMix()
        {
            _gMix.EndEdit();
            var res = new double[_inputs.Count, _outputs.Count];
            for (int i = 0; i < _inputs.Count; i++)
                for (int m = 0; m < _outputs.Count; m++)
                {
                    double d = MixEngine.Off;
                    if (_tMix != null && i < _tMix.Rows.Count && m + 2 < _tMix.Columns.Count)
                    {
                        var v = _tMix.Rows[i][m + 2].ToString().Trim().Replace(',', '.');
                        if (!double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) d = MixEngine.Off;
                    }
                    res[i, m] = d;
                }
            return res;
        }

        void BuildPatch()
        {
            if (_gPatch == null) return;
            var t = new DataTable();
            t.Columns.Add("Signal"); t.Columns.Add("Socket"); t.Columns.Add("Gain dB"); t.Columns.Add("48V"); t.Columns.Add("Note");
            foreach (var l in Patcher.Lines(_inputs, _outputs))
                t.Rows.Add(l.What, l.Socket.Length > 0 ? SocketInfo.Display(l.Socket) : "— not patched —", l.Output ? "" : l.Gain.ToString("0.#", CultureInfo.InvariantCulture), l.Output ? "" : l.Phantom ? "ON" : "", l.Note);
            _gPatch.DataSource = t;
        }

        void ExportPatch()
        {
            if (_gPatch.DataSource == null) return;
            using (var d = new SaveFileDialog { Filter = "CSV|*.csv", FileName = (_title.Length > 0 ? _title : "patch") + " patch.csv" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                var sb = new StringBuilder("Signal;Socket;Gain dB;48V;Note\r\n");
                foreach (DataRow r in ((DataTable)_gPatch.DataSource).Rows)
                    sb.AppendLine(string.Join(";", r.ItemArray.Select(x => x.ToString())));
                File.WriteAllText(d.FileName, sb.ToString(), Encoding.UTF8);
                Status("Patch sheet saved: " + d.FileName);
            }
        }

        // ------------------------------------------------------------ showfile

        Q3Session LoadTemplate()
        {
            if (!File.Exists(_templatePath)) throw new FileNotFoundException("Template session not found: " + _templatePath);
            return Q3Session.Load(_templatePath);
        }

        SessionPlan _tplPlan; string _tplPlanPath;
        SessionPlan TemplatePlan()
        {
            if (_tplPlan != null && _tplPlanPath == _templatePath) return _tplPlan;
            try { _tplPlan = ShowfileWriter.PlanOf(LoadTemplate()); }
            catch { _tplPlan = new SessionPlan(); }
            _tplPlanPath = _templatePath;
            return _tplPlan;
        }

        SessionPlan EffectivePlan()
        {
            return _plan ?? SessionPlan.Suggest(_inputs, _outputs, TemplatePlan());
        }

        void UpdateSummary()
        {
            if (_summary == null) return;
            var p = EffectivePlan();
            _summary.Text = string.Format("{0} inputs  ·  {1} mixes ({2} stereo)\r\nConsole: {3} ch · {4}+{5} aux · {6}+{7} grp · {8} spare busses{9}",
                _inputs.Count, _outputs.Count, _outputs.Count(o => o.Stereo), p.Inputs, p.MonoAux, p.StereoAux, p.GroupMono, p.GroupStereo, p.SpareBusses(), _plan == null ? "  (auto)" : "  (set by you)");
            UpdateStructureLabel();
        }

        void UpdateStructureLabel()
        {
            if (_lblStructure == null || _lblTemplate == null) return;
            var p = EffectivePlan();
            _lblStructure.Text = string.Format("{0} inputs, {1} mono + {2} stereo auxes, {3} + {4} groups{5}", p.Inputs, p.MonoAux, p.StereoAux, p.GroupMono, p.GroupStereo, _plan == null ? "  (from the list)" : "  (set by you)");
            _lblTemplate.Text = _templatePath == ShowfileWriter.DefaultTemplatePath() ? "Built-in DEFAULT (Quantum3 v22)" : _templatePath;
        }

        void PickTemplate()
        {
            using (var d = new OpenFileDialog { Filter = "Quantum3 session|*.ses", Title = "Template session" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try { Q3Session.Load(d.FileName); _templatePath = d.FileName; LoadSockets(); PushInputs(); PushOutputs(); BuildPatch(); UpdateSummary(); }
                catch (Exception ex) { Error(ex); }
            }
        }

        void EditStructure()
        {
            PullTables();
            var tpl = TemplatePlan();
            var suggested = _inputs.Count > 0 || _outputs.Count > 0 ? SessionPlan.Suggest(_inputs, _outputs, tpl) : null;
            Func<string, string> act = what => what == "channel order" ? ChannelOrder() : what == "aux order" ? AuxOrder() : null;
            using (var f = new SessionStructureForm(EffectivePlan(), suggested, Path.GetFileName(_templatePath), _title, act))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                _plan = f.Plan;
                _title = f.SessionTitle;
            }
            UpdateSummary();
            Status("Session structure set.");
        }

        void SaveShowfile()
        {
            ReloadLib();
            PullTables();
            if (_inputs.Count == 0 && _outputs.Count == 0) { Status("Nothing to write: import an input list first."); return; }
            var name = string.Join("_", (_title.Length > 0 ? _title : "showfile").Split(Path.GetInvalidFileNameChars()));
            using (var d = new SaveFileDialog { Filter = "Quantum3 session|*.ses", FileName = name + ".ses", Title = "Save Quantum3 showfile" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    var s = LoadTemplate();
                    var opt = new WriteOptions
                    {
                        Names = _chkNames.On, Eq = _chkEq.On, Faders = _chkFaders.On, Pan = _chkPan.On,
                        AuxNames = _chkAuxNames.On, AuxSends = _chkAuxSends.On, Patch = _chkPatch.On, Preamp = _chkPreamp.On,
                        Title = _title.Length > 0 ? _title : Path.GetFileNameWithoutExtension(d.FileName)
                    };
                    var log = ShowfileWriter.Apply(s, EffectivePlan(), _inputs, _outputs, _tMix != null ? ReadMix() : MixEngine.Generate(_inputs, _outputs, _lib), opt);
                    var tmp = d.FileName + ".tmp";
                    s.Save(tmp);
                    Q3Session.Load(tmp);   // re-parse what we wrote before replacing anything
                    if (File.Exists(d.FileName)) File.Delete(d.FileName);
                    File.Move(tmp, d.FileName);
                    Log("---- " + d.FileName);
                    foreach (var l in log) Log(l);
                    Status("Showfile saved: " + d.FileName + "  · copy it to the console's Projects folder (or USB) and load it.");
                }
                catch (Exception ex) { Error(ex); }
            }
        }

        // ------------------------------------------------------------ misc

        void Log(string s)
        {
            if (InvokeRequired) { BeginInvoke((Action)(() => Log(s))); return; }
            if (_txtLog.TextLength > 400000) _txtLog.Clear();
            _txtLog.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + s + "\r\n");
        }

        void Status(string s) { _status.Text = s; _status.ForeColor = Theme.Text; }
        void Error(Exception ex) { Status("Error: " + ex.Message); _status.ForeColor = Theme.Red; MessageBox.Show(this, ex.Message, "Rider → Quantum3", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }
}
