using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace List2DiGiCo.App
{
    /// <summary>Groups page (group list + channel -> group routing) and Matrix page (matrix input sources + output send grid).</summary>
    public partial class MainWindow
    {
        StackPanel _grpList, _mtxIns;
        Grid _grpRoute, _mtxOuts;
        ScrollViewer _grpScroll, _mtxOutScroll;
        readonly List<PickCell> _intoCells = new List<PickCell>();

        // ------------------------------------------------------------ groups

        Control GroupsPage()
        {
            _grpList = Ui.Col(6);
            _grpRoute = new Grid();
            // the "+ Mono / + Stereo / ..." keys sit under the group list (like "+ Channel" under the inputs)
            var bar = Toolbar(
                Ui.Key("All to Master", () => { foreach (var r in _inputs) r.Groups = new List<int> { 0 }; BuildGroups(); Status("Every channel routed to Master only."); }),
                Ui.Key("Clear routing", () => { foreach (var r in _inputs) r.Groups = new List<int>(); BuildGroups(); Status("No channel routed to any group."); }),
                Ui.HelpKey("Groups & routing",
                    Tuple.Create("Master", "The main buss (always first; takes the widest format in use)."),
                    Tuple.Create("Routed into", "Send a sub-group (e.g. Drums) into Master instead of direct outputs."),
                    Tuple.Create("Session budget", "Adding groups raises Session Structure counts automatically when spare busses allow.")));
            ScrollViewer routeScroll;
            var left = Ui.ScrollCard("Groups", _grpList, out _grpScroll); left.MinWidth = 480;            var right = Ui.ScrollCard("Channel routing", _grpRoute, out routeScroll); right.MinWidth = 280;
            var split = new GridSplitter { ResizeDirection = GridResizeDirection.Columns, Margin = new Thickness(4, Ui.Space, 4, Ui.Space) };
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("1.25*," + Ui.Space + ",1*") };
            Grid.SetColumn(split, 1); Grid.SetColumn(right, 2);
            g.Children.Add(left); g.Children.Add(split); g.Children.Add(right);
            return Ui.Dock(bar, g);
        }

        void AddGroup(int legs)
        {
            int n = _groups.Count(x => !x.Master && x.Legs() == legs) + 1;
            string prefix = legs == 1 ? "Group " : legs == 2 ? "St Grp " : GroupRow.Format(legs) + " ";
            // after a delete the count repeats a name still in use ("Group 2" twice): take the next free one
            while (_groups.Any(x => string.Equals(x.Name, prefix + n, StringComparison.OrdinalIgnoreCase))) n++;
            _groups.Add(new GroupRow { Name = prefix + n, Stereo = legs == 2, Width = legs > 2 ? legs : 0 });
            FitGroupCounts();
            BuildGroups();
            if (_grpScroll != null) Avalonia.Threading.Dispatcher.UIThread.Post(() => _grpScroll.ScrollToEnd());
        }

        /// <summary>Master row's width follows the session (Master takes the widest format in use).</summary>
        void SyncMasterRow()
        {
            var m = _groups.FirstOrDefault(x => x.Master);
            if (m == null) return;
            int w = CurrentPlan().MasterWidth();
            m.Stereo = w == 2; m.Width = w > 2 ? w : 0;
        }

        /// <summary>Raises the session's group counts so every group row has a console group (within the bus budget).</summary>
        void FitGroupCounts()
        {
            var p = CurrentPlan();
            var q = p.Copy();
            Func<int, int> rows = w => _groups.Count(x => !x.Master && x.Legs() == w);
            Func<int, int, int> have = (w, cnt) => cnt - (q.MasterWidth() == w ? 1 : 0);   // console groups of width w besides Master
            bool raised = false, short_ = false;
            Action<int> fit = w =>
            {
                for (int guard = 0; guard < 64; guard++)
                {
                    int cnt = w == 1 ? q.GroupMono : w == 2 ? q.GroupStereo : w == 3 ? q.GroupLcr : w == 4 ? q.GroupLcrs : q.Group51;
                    if ((w == 1 ? cnt : have(w, cnt)) >= rows(w)) return;
                    var t = q.Copy();
                    if (w == 1) t.GroupMono++; else if (w == 2) t.GroupStereo++; else if (w == 3) t.GroupLcr++; else if (w == 4) t.GroupLcrs++; else t.Group51++;
                    // a first wide group takes over Master (Master gets the widest format): add one more so the row gets its own
                    if (t.SpareBusses() < 0) { short_ = true; return; }
                    q = t; raised = true;
                }
            };
            foreach (var w in new[] { 6, 4, 3, 2, 1 }) fit(w);
            if (!raised) { if (short_) Status("No spare busses left: some groups have no console group and will not be written.", true); return; }
            _plan = q;
            SyncMasterRow();
            UpdateSummary();
            Status(short_ ? "No spare busses left: some groups have no console group and will not be written."
                : string.Format("Session structure raised to {0} mono, {1} stereo, {2} LCR, {3} LCRS, {4} 5.1 groups.", q.GroupMono, q.GroupStereo, q.GroupLcr, q.GroupLcrs, q.Group51), short_);
        }

        void MoveGroup(int g, int d)
        {
            int h = g + d;
            if (g <= 0 || h <= 0 || h >= _groups.Count) return;   // Master stays first
            var t = _groups[g]; _groups[g] = _groups[h]; _groups[h] = t;
            Func<int, int> map = x => x == g ? h : x == h ? g : x;
            foreach (var r in _inputs) r.Groups = r.Groups.Select(map).ToList();
            foreach (var b in _matrix.Inputs) if (b != null && b.Kind == 'G') b.Row = map(b.Row);
            foreach (var x in _groups) if (x.Into >= 0) x.Into = map(x.Into);
            BuildGroups();
        }

        /// <summary>True when group <paramref name="from"/> already ends up in <paramref name="to"/> (following "routed into"): routing to → from would loop.</summary>
        bool Reaches(int from, int to)
        {
            for (int g = from, n = 0; g >= 0 && g < _groups.Count && n <= _groups.Count; g = _groups[g].Into, n++) if (g == to) return true;
            return false;
        }

        /// <summary>"Routed into": a group can feed another group (drums -> Drum group -> Master) instead of only its outputs.</summary>
        Control IntoCell(int gi)
        {
            var gr = _groups[gi];
            if (gr.Master) return new TextBlock { Text = "the outputs", Foreground = Ui.Dim, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
            var cell = PickCell.ForValue(
                () => gr.Into >= 0 && gr.Into < _groups.Count ? _groups[gr.Into].Name : "",
                () =>
                {
                    var l = new List<PickItem> { new PickItem { Text = "No other group (outputs only)", Value = -1 } };
                    for (int t = 0; t < _groups.Count; t++)
                        if (t != gi && !Reaches(t, gi))
                            l.Add(new PickItem { Text = _groups[t].Name, Value = t, Sub = (_groups[t].Master ? "master " : "") + GroupRow.Format(_groups[t].Legs()) });
                    return l;
                },
                it =>
                {
                    gr.Into = (int)it.Value;
                    Status(gr.Into < 0 ? "Group '" + gr.Name + "' feeds only its outputs." : "Group '" + gr.Name + "' is routed into '" + _groups[gr.Into].Name + "'. Route its channels to it, not to " + _groups[gr.Into].Name + " as well.");
                },
                "outputs only");
            cell.Margin = new Thickness(0, 1, 8, 1);
            ToolTip.SetTip(cell, "Send this group into another group, e.g. Drums into Master. Channels routed to this group then reach that group through it.");
            _intoCells.Add(cell);
            return cell;
        }

        /// <summary>Matrix inputs fed by a mix follow that mix row (by row, not position) after mixes were deleted, reordered, joined or
        /// re-imported; a source whose mix is gone, or whose R leg no longer exists, is cleared.</summary>
        void RemapMatrixMixes(List<OutputRow> before)
        {
            for (int k = 0; k < _matrix.Inputs.Length; k++)
            {
                var b = _matrix.Inputs[k];
                if (b == null || b.Kind != 'A') continue;
                int now = b.Row >= 0 && b.Row < before.Count ? _outputs.IndexOf(before[b.Row]) : -1;
                if (now < 0 || (b.Leg > 0 && !_outputs[now].Stereo)) _matrix.Inputs[k] = null; else b.Row = now;
            }
        }

        void DeleteGroup(int g)
        {
            if (g <= 0 || g >= _groups.Count) return;
            _groups.RemoveAt(g);
            foreach (var r in _inputs) r.Groups = r.Groups.Where(x => x != g).Select(x => x > g ? x - 1 : x).ToList();
            foreach (var x in _groups) x.Into = x.Into == g ? -1 : x.Into > g ? x.Into - 1 : x.Into;
            for (int k = 0; k < _matrix.Inputs.Length; k++)
            {
                var b = _matrix.Inputs[k];
                if (b == null || b.Kind != 'G') continue;
                if (b.Row == g) _matrix.Inputs[k] = null; else if (b.Row > g) b.Row--;
            }
            BuildGroups();
        }

        void BuildGroups()
        {
            if (_grpList == null) return;
            _grpList.Children.Clear();
            _intoCells.Clear();
            SyncMasterRow();
            const string cols = "144,64,150,*,Auto";
            var head = new Grid { ColumnDefinitions = new ColumnDefinitions(cols), Margin = new Thickness(0, 0, 0, 4) };
            int c0 = 0;
            foreach (var h in new[] { "Name", "Type", "Routed into", "Outputs (per leg)" }) { var t = Ui.Text(h, "label", 12); Grid.SetColumn(t, c0++); head.Children.Add(t); }
            _grpList.Children.Add(head);
            for (int g = 0; g < _groups.Count; g++)
            {
                int gi = g; var gr = _groups[g];
                int legs = gr.Legs();
                var row = new Grid { ColumnDefinitions = new ColumnDefinitions(cols), MinHeight = 38 };
                var name = new TextBox { Text = gr.Name, MaxLength = 31, IsEnabled = !gr.Master, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
                Action commitGroupName = () => { var nt = name.Text ?? ""; if (gr.Name != nt) { gr.Name = nt; foreach (var ic in _intoCells) ic.UpdateText(); BuildRouting(); } };
                name.LostFocus += (s, e) => commitGroupName();
                name.KeyDown += (s, e) => { if (e.Key == Avalonia.Input.Key.Enter) { commitGroupName(); e.Handled = true; } };
                var kind = Ui.Text((gr.Master ? "master " : "") + GroupRow.Format(legs), "dim", 12);
                kind.Margin = new Thickness(6, 0); kind.TextWrapping = TextWrapping.Wrap;
                Grid.SetColumn(kind, 1);
                row.Children.Add(name); row.Children.Add(kind);
                var legNames = new[] { "L" }.Concat(Q3Session.LegNames(legs)).ToArray();
                if (legs == 1) legNames = new[] { "" };
                // legs stack one per line: every row keeps one narrow natural width, so ▲ ▼ ✕ stay in the card and a narrow window scrolls instead of overlapping
                var outs = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, MaxWidth = 132 + 6 + 27 + 2 };
                while (gr.Sockets.Count < legs) gr.Sockets.Add("");
                for (int leg = 0; leg < legs; leg++)
                {
                    int lg = leg;
                    var cb = PickCell.ForValue(() => SockItem.Label(gr.Sockets[lg]), () => SockPicks(SockItem.Out), it => { var si = it.Value as SockItem; gr.Sockets[lg] = si == null ? "" : si.Name; }, "not patched");
                    cb.Width = legs > 2 ? 118 : 132; cb.Margin = new Thickness(0, 1, 6, 1);
                    if (legNames[leg].Length > 0) ToolTip.SetTip(cb, "Output for the " + legNames[leg] + " leg");
                    outs.Children.Add(legNames[leg].Length > 0 ? (Control)Ui.Row(3, new TextBlock { Text = legNames[leg], Width = 24, Foreground = Ui.Label, VerticalAlignment = VerticalAlignment.Center }, cb) : cb);
                }
                Grid.SetColumn(outs, 3);
                var into = IntoCell(gi);
                Grid.SetColumn(into, 2);
                row.Children.Add(into);
                row.Children.Add(outs);
                if (!gr.Master)
                {
                    var keys = Ui.Row(3, Ui.Key("▲", () => MoveGroup(gi, -1), "Move up", "iconbtn row"), Ui.Key("▼", () => MoveGroup(gi, 1), "Move down", "iconbtn row"), Ui.Key("✕", () => DeleteGroup(gi), "Delete group", "quiet iconbtn row"));
                    keys.VerticalAlignment = VerticalAlignment.Center;
                    Grid.SetColumn(keys, 4);
                    row.Children.Add(keys);
                }
                _grpList.Children.Add(row);
            }
            // add-group keys as the row after the last group (same look as "+ Channel")
            var addBar = new WrapPanel { Orientation = Orientation.Horizontal };
            foreach (var btn in new Control[]
            {
                Ui.Key("+ Mono", () => AddGroup(1), "Add a mono group buss"),
                Ui.Key("+ Stereo", () => AddGroup(2), "Add a stereo group buss"),
                Ui.Key("+ LCR", () => AddGroup(3), "Add an LCR group"),
                Ui.Key("+ LCRS", () => AddGroup(4), "Add an LCRS group"),
                Ui.Key("+ 5.1", () => AddGroup(6), "Add a 5.1 group")
            })
            {
                btn.Margin = new Thickness(0, 0, Ui.Gap, Ui.Gap);
                btn.Classes.Add("lav"); btn.Classes.Add("addkey");
                addBar.Children.Add(btn);
            }
            var addRow = new Border
            {
                Padding = new Thickness(0, Ui.Gap, 0, 0),
                Child = addBar
            };
            _grpList.Children.Add(addRow);

            var p = CurrentPlan();
            var sum = Ui.Text(string.Format("Session: {0} mono, {1} stereo, {2} LCR, {3} LCRS, {4} 5.1 groups. Master takes the widest format in use.",
                p.GroupMono, p.GroupStereo, p.GroupLcr, p.GroupLcrs, p.Group51), "dim", 12);
            sum.TextWrapping = TextWrapping.Wrap;
            sum.Margin = new Thickness(0, 4, 0, 0);
            _grpList.Children.Add(sum);
            BuildRouting();
        }

        void BuildRouting()
        {
            var gr = _grpRoute;
            gr.Children.Clear(); gr.RowDefinitions.Clear(); gr.ColumnDefinitions.Clear();
            gr.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(190)));
            foreach (var _ in _groups) gr.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(78)));
            gr.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));   // spare width, so the row stripes run to the card edge
            gr.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            for (int g = 0; g < _groups.Count; g++)
            {
                var t = new TextBlock { Text = _groups[g].Name, FontFamily = Ui.Tight, FontSize = 12.5, FontWeight = FontWeight.Bold, Foreground = Ui.Label, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(4, 0, 4, 8) };
                ToolTip.SetTip(t, _groups[g].Name);
                Grid.SetColumn(t, g + 1); gr.Children.Add(t);
            }
            if (_inputs.Count == 0) { var e = Hint("Import an input list to route channels."); Grid.SetRow(e, 0); Grid.SetColumnSpan(e, _groups.Count + 1); gr.Children.Clear(); gr.Children.Add(e); return; }
            var order = _inputs.OrderBy(r => r.Ch <= 0 ? int.MaxValue : r.Ch).ToList();
            var alt = new SolidColorBrush(Color.FromArgb(90, 0x11, 0x14, 0x1E));
            for (int i = 0; i < order.Count; i++)
            {
                var r = order[i];
                gr.RowDefinitions.Add(new RowDefinition(new GridLength(34)));
                if (i % 2 == 1)
                {
                    var stripe = new Border { Background = alt, CornerRadius = new CornerRadius(5) };
                    Grid.SetRow(stripe, i + 1); Grid.SetColumnSpan(stripe, _groups.Count + 2);
                    gr.Children.Add(stripe);
                }
                var lbl = new TextBlock { Text = (r.Ch > 0 ? r.Ch.ToString("00") : "--") + "  " + r.ConsoleName(), FontSize = 13.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 4, 0), TextTrimming = TextTrimming.CharacterEllipsis };
                Grid.SetRow(lbl, i + 1); gr.Children.Add(lbl);
                for (int g = 0; g < _groups.Count; g++)
                {
                    int gi = g;
                    var cb = new CheckBox { IsChecked = r.Groups.Contains(g), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                    cb.IsCheckedChanged += (s, e) =>
                    {
                        if (cb.IsChecked == true) { if (!r.Groups.Contains(gi)) r.Groups.Add(gi); }
                        else r.Groups.Remove(gi);
                    };
                    Grid.SetRow(cb, i + 1); Grid.SetColumn(cb, g + 1); gr.Children.Add(cb);
                }
            }
        }

        // ------------------------------------------------------------ matrix

        class SrcItem
        {
            public BusRef Ref; public string Text;
            public override string ToString() { return Text; }
        }

        List<SrcItem> MatrixSources()
        {
            var l = new List<SrcItem> { new SrcItem { Text = "—" } };
            for (int g = 0; g < _groups.Count; g++)
            {
                int w = _groups[g].Legs();
                // wide groups: only the main (L) leg until the matrix leg numbering of LCR / 5.1 legs is verified
                for (int leg = 0; leg < (w == 2 ? 2 : 1); leg++)
                    l.Add(new SrcItem { Ref = new BusRef('G', g, leg), Text = _groups[g].Name + (w == 2 ? (leg == 0 ? " L" : " R") : w > 2 ? " L" : "") });
            }
            for (int a = 0; a < _outputs.Count; a++)
                for (int leg = 0; leg < (_outputs[a].Stereo ? 2 : 1); leg++)
                    l.Add(new SrcItem { Ref = new BusRef('A', a, leg), Text = "Aux " + (a + 1) + " " + _outputs[a].Name + (_outputs[a].Stereo ? (leg == 0 ? " L" : " R") : "") });
            return l;
        }

        static bool Same(BusRef a, BusRef b) { return a != null && b != null && a.Kind == b.Kind && a.Row == b.Row && a.Leg == b.Leg; }

        string SourceText(int k)
        {
            var b = _matrix.Inputs[k];
            var it = b == null ? null : MatrixSources().FirstOrDefault(x => Same(x.Ref, b));
            return it == null ? "In " + (k + 1) : it.Text;
        }

        void AddMatrixOutput()
        {
            // the console has 24; the writer would silently drop the rest
            if (_matrix.Outputs.Count >= MatrixSetup.Size) { Status("Quantum3 has " + MatrixSetup.Size + " matrix outputs; all of them are in use.", true); return; }
            int mn = _matrix.Outputs.Count + 1;
            while (_matrix.Outputs.Any(x => string.Equals(x.Name, "Matrix " + mn, StringComparison.OrdinalIgnoreCase))) mn++;
            _matrix.Outputs.Add(new MatrixOut { Name = "Matrix " + mn });
            BuildMatrixOuts();
            if (_mtxOutScroll != null) Avalonia.Threading.Dispatcher.UIThread.Post(() => _mtxOutScroll.ScrollToEnd());
        }

        Control MatrixPage()
        {
            _mtxIns = Ui.Col(4);
            _mtxOuts = new Grid();
            var bar = Toolbar(
                Ui.Key("Inputs from groups", () =>
                {
                    int k = 0;
                    for (int i = 0; i < MatrixSetup.Size; i++) _matrix.Inputs[i] = null;
                    for (int g = 0; g < _groups.Count; g++)
                        for (int leg = 0; leg < (_groups[g].Stereo ? 2 : 1) && k < MatrixSetup.Size; leg++) _matrix.Inputs[k++] = new BusRef('G', g, leg);
                    BuildMatrix(); Status("Matrix inputs fed from " + k + " group legs.");
                }, "Matrix input 1, 2, ... from the groups in order (both legs of a stereo group)"),
                Ui.Key("Clear matrix", () => { _matrix = new MatrixSetup(); _matrixKeepPath = null; _matrixClearedPath = _templatePath != Paths.TemplatePath ? _templatePath : null; BuildMatrix(); }),
                Ui.HelpKey("Matrix",
                    Tuple.Create("Matrix inputs", "Choose which group or aux leg feeds each input, or click the bin to clear it."),
                    Tuple.Create("Send levels", "Scroll wheel or drag ↕ on any cube (±1 dB; Shift = 0.5 dB). Double-click resets to off. Right-click for presets.")));

            ScrollViewer inScroll;
            var left = Ui.ScrollCard("Matrix inputs", _mtxIns, out inScroll); left.MinWidth = 300;
            var split = new GridSplitter { ResizeDirection = GridResizeDirection.Columns, Margin = new Thickness(4, Ui.Space, 4, Ui.Space) };
            var outCard = Ui.ScrollCard("Matrix outputs", _mtxOuts, out _mtxOutScroll); outCard.MinWidth = 340;
            var g2 = new Grid { ColumnDefinitions = new ColumnDefinitions("360," + Ui.Space + ",*") };
            Grid.SetColumn(split, 1); Grid.SetColumn(outCard, 2);
            g2.Children.Add(left); g2.Children.Add(split); g2.Children.Add(outCard);
            return Ui.Dock(bar, g2);
        }

        void BuildMatrix()
        {
            if (_mtxIns == null) return;
            var src = MatrixSources();
            _mtxIns.Children.Clear();
            for (int k = 0; k < MatrixSetup.Size; k++)
            {
                int ki = k;
                var row = new Grid { ColumnDefinitions = new ColumnDefinitions("44,*,Auto"), ColumnSpacing = 6 };
                var lbl = new TextBlock { Text = "In " + (k + 1), FontFamily = Ui.Tight, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center, Foreground = Ui.Label, FontSize = 13 };
                var del = new Button
                {
                    Content = LineIcons.Get(LineIcons.Trash, 16),
                    Background = Brushes.Transparent, Foreground = Ui.Dim,
                    VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
                    Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand)
                };
                del.Classes.Add("trash"); del.Classes.Add("iconbtn");
                ToolTip.SetTip(del, "Reset Matrix input " + (k + 1));
                Action syncDel = () => { bool has = _matrix.Inputs[ki] != null; del.IsEnabled = has; del.Opacity = has ? 1 : 0.25; };

                PickCell cb = null;
                cb = PickCell.ForValue(() => { var cur = src.FirstOrDefault(x => Same(x.Ref, _matrix.Inputs[ki])); return cur == null ? "" : cur.Text; },
                    () => src.Select(x => new PickItem { Text = x.Text, Value = x, Group = x.Ref == null ? null : x.Ref.Kind == 'G' ? "Groups" : "Auxes" }),
                    pi =>
                    {
                        var it = pi.Value as SrcItem;
                        _matrix.Inputs[ki] = it == null || it.Ref == null ? null : new BusRef(it.Ref.Kind, it.Ref.Row, it.Ref.Leg);
                        syncDel();
                        BuildMatrixOuts();
                    }, "—");
                cb.HorizontalAlignment = HorizontalAlignment.Stretch;
                del.Click += (s, e) =>
                {
                    if (_matrix.Inputs[ki] == null) return;
                    _matrix.Inputs[ki] = null;
                    cb.UpdateText();
                    syncDel();
                    BuildMatrixOuts();
                };
                syncDel();
                Grid.SetColumn(cb, 1); Grid.SetColumn(del, 2);
                row.Children.Add(lbl); row.Children.Add(cb); row.Children.Add(del);
                _mtxIns.Children.Add(row);
            }
            BuildMatrixOuts();
        }

        void BuildMatrixOuts()
        {
            var gr = _mtxOuts;
            gr.Children.Clear(); gr.RowDefinitions.Clear(); gr.ColumnDefinitions.Clear();
            var ins = Enumerable.Range(0, MatrixSetup.Size).Where(k => _matrix.Inputs[k] != null).ToList();
            gr.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(170)));
            gr.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(210)));
            foreach (var _ in ins) gr.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(82)));
            gr.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
            gr.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Action<Control, int, int> put = (c, r, col) => { Grid.SetRow(c, r); Grid.SetColumn(c, col); gr.Children.Add(c); };
            put(Ui.Text("Name", "label", 12), 0, 0); put(Ui.Text("Output socket", "label", 12), 0, 1);
            for (int i = 0; i < ins.Count; i++)
            {
                var t = new TextBlock { Text = SourceText(ins[i]), FontFamily = Ui.Tight, FontSize = 12.5, FontWeight = FontWeight.Bold, Foreground = Ui.Label, TextWrapping = TextWrapping.Wrap, MaxHeight = 36, TextTrimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Center, Margin = new Thickness(3, 0, 3, 8), VerticalAlignment = VerticalAlignment.Bottom };
                ToolTip.SetTip(t, "Matrix input " + (ins[i] + 1) + ": " + SourceText(ins[i]));
                put(t, 0, 2 + i);
            }
            for (int j = 0; j < _matrix.Outputs.Count; j++)
            {
                int ji = j; var mo = _matrix.Outputs[j];
                gr.RowDefinitions.Add(new RowDefinition(new GridLength(42)));
                var name = new TextBox { Text = mo.Name, MaxLength = 31, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
                name.LostFocus += (s, e) => mo.Name = name.Text ?? "";
                name.KeyDown += (s, e) => { if (e.Key == Avalonia.Input.Key.Enter) { mo.Name = name.Text ?? ""; e.Handled = true; } };
                put(name, j + 1, 0);
                var cb = PickCell.ForValue(() => SockItem.Label(mo.Socket), () => SockPicks(SockItem.Out), it => { var si = it.Value as SockItem; mo.Socket = si == null ? "" : si.Name; }, "not patched");
                cb.HorizontalAlignment = HorizontalAlignment.Stretch; cb.Margin = new Thickness(0, 0, 6, 0);
                put(cb, j + 1, 1);
                for (int i = 0; i < ins.Count; i++)
                {
                    int k = ins[i]; double v;
                    double? init = mo.Sends.TryGetValue(k, out v) ? (double?)v : null;
                    var cell = new MatrixLevelCell(init, nv =>
                    {
                        if (nv.HasValue) mo.Sends[k] = nv.Value;
                        else mo.Sends.Remove(k);
                    });
                    put(cell, j + 1, 2 + i);
                }
                var delOut = new Button
                {
                    Content = LineIcons.Get(LineIcons.Trash, 16),
                    Background = Brushes.Transparent, Foreground = Ui.Dim,
                    VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
                    Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand)
                };
                delOut.Classes.Add("trash"); delOut.Classes.Add("iconbtn");
                ToolTip.SetTip(delOut, "Delete matrix output");
                delOut.Click += (s, e) => { _matrix.Outputs.RemoveAt(ji); BuildMatrixOuts(); };
                put(delOut, j + 1, 2 + ins.Count);
            }
            // "+ Matrix output" as the next row, like "+ Channel" on Inputs
            gr.RowDefinitions.Add(new RowDefinition(new GridLength(42)));
            var add = UiAdd.Line("+ Matrix output", AddMatrixOutput, "Add a matrix output (fills, delays, broadcast feed…)", 42);
            add.Padding = new Thickness(0); add.Margin = new Thickness(0);
            Grid.SetColumnSpan(add, 3 + ins.Count);
            put(add, _matrix.Outputs.Count + 1, 0);
        }
    }
}
