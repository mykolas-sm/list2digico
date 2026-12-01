using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace List2DiGiCo
{
    /// <summary>Preview of how a file was split into input and output rows. Rows can be moved between the two lists before importing.</summary>
    public class ImportForm : Form
    {
        readonly SplitResult _split;
        readonly DataGridView _grid;
        readonly Label _summary;
        readonly Key _useIn, _useOut;
        public bool ImportInputs { get { return _useIn.On; } }
        public bool ImportOutputs { get { return _useOut.On; } }

        public ImportForm(SplitResult split, string file)
        {
            _split = split;
            Text = "Import  ·  " + file;
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(980, 720);
            MinimumSize = new Size(700, 400);
            BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.F(9f);
            KeyPreview = true;

            var top = new Panel { Dock = DockStyle.Top, Height = 96, BackColor = Theme.Panel };
            top.Controls.Add(new Label { Text = "Check the split. Blue rows go to the input list, orange rows to the output list. Select rows and move them if the guess is wrong.", Bounds = new Rectangle(12, 8, 940, 20), ForeColor = Theme.Text });
            var toIn = new Key("SELECTED → INPUTS", 150, 30) { Location = new Point(12, 34), LitColor = Theme.Lit };
            var toOut = new Key("SELECTED → OUTPUTS", 150, 30) { Location = new Point(168, 34) };
            var startOut = new Key("OUTPUTS START HERE", 160, 30) { Location = new Point(324, 34) };
            toIn.Click += (s, e) => MoveRows(false); toOut.Click += (s, e) => MoveRows(true);
            startOut.Click += (s, e) =>
            {
                if (_grid.CurrentRow == null) return;
                _split.SplitAt(_grid.CurrentRow.Index);
                Refresh2();
            };
            _useIn = new Key("IMPORT INPUTS", 130, 30) { Toggle = true, On = true, Location = new Point(560, 34), LitColor = Theme.Lit };
            _useOut = new Key("IMPORT OUTPUTS", 130, 30) { Toggle = true, On = true, Location = new Point(696, 34), LitColor = Theme.Orange };
            _summary = new Label { Bounds = new Rectangle(12, 70, 940, 20), ForeColor = Theme.Yellow, Font = Theme.F(9f, true) };
            top.Controls.AddRange(new Control[] { toIn, toOut, startOut, _useIn, _useOut, _summary });

            var bottom = new Panel { Dock = DockStyle.Bottom, Height = 52, BackColor = Theme.Panel };
            var ok = new Key("IMPORT", 130, 36) { LitColor = Theme.Green, On = true, Anchor = AnchorStyles.Right | AnchorStyles.Top };
            var cancel = new Key("CANCEL", 110, 36) { Anchor = AnchorStyles.Right | AnchorStyles.Top };
            ok.Location = new Point(bottom.Width - 260, 8); cancel.Location = new Point(bottom.Width - 120, 8);
            bottom.Resize += (s, e) => { ok.Left = bottom.Width - 260; cancel.Left = bottom.Width - 120; };
            ok.Click += (s, e) => { DialogResult = DialogResult.OK; Close(); };
            cancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            bottom.Controls.Add(ok); bottom.Controls.Add(cancel);

            _grid = new DataGridView
            {
                Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToResizeRows = false, RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect, BackgroundColor = Theme.Bg, BorderStyle = BorderStyle.None,
                GridColor = Theme.Grid, EnableHeadersVisualStyles = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells
            };
            _grid.ColumnHeadersDefaultCellStyle.BackColor = Theme.Panel2; _grid.ColumnHeadersDefaultCellStyle.ForeColor = Theme.Text;
            _grid.DefaultCellStyle.ForeColor = Theme.Text; _grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(70, 80, 95);
            int cols = split.All.Count == 0 ? 1 : split.All.Max(r => r.Length);
            _grid.Columns.Add("addon-to", "→");
            for (int c = 0; c < cols; c++) _grid.Columns.Add("c" + c, ((char)('A' + Math.Min(25, c))).ToString());
            foreach (var r in split.All) { var vals = new object[cols + 1]; vals[0] = ""; for (int c = 0; c < r.Length; c++) vals[c + 1] = r[c]; _grid.Rows.Add(vals); }
            _grid.RowPrePaint += (s, e) =>
            {
                bool o = _split.IsOutput[e.RowIndex];
                _grid.Rows[e.RowIndex].DefaultCellStyle.BackColor = o ? Color.FromArgb(60, 40, 15) : Color.FromArgb(18, 40, 60);
                _grid.Rows[e.RowIndex].Cells[0].Value = o ? "OUT" : "IN";
                _grid.Rows[e.RowIndex].Cells[0].Style.ForeColor = o ? Theme.Orange : Theme.Lit;
            };
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.I) MoveRows(false);
                else if (e.KeyCode == Keys.O) MoveRows(true);
                else if (e.KeyCode == Keys.Enter) { DialogResult = DialogResult.OK; Close(); }
                else if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
            };

            Controls.Add(_grid); Controls.Add(top); Controls.Add(bottom);
            _useIn.Changed += (s, e) => Refresh2(); _useOut.Changed += (s, e) => Refresh2();
            Refresh2();
        }

        void MoveRows(bool toOut)
        {
            foreach (DataGridViewRow r in _grid.SelectedRows) _split.IsOutput[r.Index] = toOut;
            _split.Rebuild();
            Refresh2();
        }

        void Refresh2()
        {
            var ins = ListParser.ParseInputs(_split.Inputs);
            var outs = ListParser.ParseOutputs(_split.Outputs);
            _summary.Text = string.Format("Inputs: {0} channels{1}      Outputs: {2} mixes ({3} stereo){4}",
                ins.Count, _useIn.On ? "" : " (skipped)", outs.Count, outs.Count(o => o.Stereo), _useOut.On ? "" : " (skipped)");
            _grid.Invalidate();
        }
    }

    /// <summary>Reorder a list (channel order / aux order): drag-free, keys and buttons only. Returns the new order as indexes.</summary>
    public class OrderForm : Form
    {
        readonly ListBox _list;
        readonly List<int> _order;
        readonly Func<int, string> _label;
        public List<int> Order { get { return _order; } }

        public OrderForm(string title, int count, Func<int, string> label, string hint)
        {
            _label = label;
            _order = Enumerable.Range(0, count).ToList();
            Text = title;
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(460, 600);
            BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.F(9.5f);
            FormBorderStyle = FormBorderStyle.SizableToolWindow;
            _list = new ListBox { Bounds = new Rectangle(10, 34, 300, 470), BackColor = Theme.Screen, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, Font = Theme.F(10f), IntegralHeight = false, Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            Controls.Add(new Label { Text = hint, Bounds = new Rectangle(10, 8, 430, 22), ForeColor = Theme.Dim });
            Controls.Add(_list);
            int y = 34;
            Action<string, Action> key = (t, a) =>
            {
                var k = new Key(t, 120, 32) { Location = new Point(320, y), Anchor = AnchorStyles.Top | AnchorStyles.Right };
                k.Click += (s, e) => a();
                Controls.Add(k); y += 38;
            };
            key("▲  UP", () => Shift(-1));
            key("▼  DOWN", () => Shift(1));
            key("TO TOP", () => Shift(-10000));
            key("TO BOTTOM", () => Shift(10000));
            var ok = new Key("OK", 120, 36) { LitColor = Theme.Green, On = true, Location = new Point(320, 510), Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
            var cancel = new Key("CANCEL", 120, 32) { Location = new Point(320, 470), Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
            ok.Click += (s, e) => { DialogResult = DialogResult.OK; Close(); };
            cancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(ok); Controls.Add(cancel);
            KeyPreview = true;
            KeyDown += (s, e) =>
            {
                if (e.Alt && e.KeyCode == Keys.Up) { Shift(-1); e.Handled = true; }
                else if (e.Alt && e.KeyCode == Keys.Down) { Shift(1); e.Handled = true; }
                else if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
            };
            Fill(0);
        }

        void Fill(int sel)
        {
            _list.BeginUpdate();
            _list.Items.Clear();
            for (int i = 0; i < _order.Count; i++) _list.Items.Add((i + 1).ToString().PadLeft(3) + "   " + _label(_order[i]));
            _list.EndUpdate();
            if (_order.Count > 0) _list.SelectedIndex = Math.Max(0, Math.Min(_order.Count - 1, sel));
        }

        void Shift(int by)
        {
            int i = _list.SelectedIndex;
            if (i < 0) return;
            int j = Math.Max(0, Math.Min(_order.Count - 1, i + by));
            var v = _order[i];
            _order.RemoveAt(i); _order.Insert(j, v);
            Fill(j);
        }
    }
}
