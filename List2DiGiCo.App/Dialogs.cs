using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace List2DiGiCo.App
{
    public abstract class Dialog : Window
    {
        protected Dialog(string title, double w, double h)
        {
            Title = title; Width = w; Height = h;
            Icon = Ui.AppIcon();
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            CanResize = true;
            KeyDown += (s, e) => { if (!e.Handled && e.Key == Key.Escape) { e.Handled = true; OnEscape(); } };
        }

        protected virtual void OnEscape() { Close(false); }

        protected static Border Footer(params Control[] right)
        {
            var row = Ui.Row(8, right);
            row.HorizontalAlignment = HorizontalAlignment.Right;
            return new Border { Background = Ui.Panel, BorderBrush = Ui.Line, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(16, 12), Child = row };
        }
    }

    public class Alert : Dialog
    {
        Alert(string title, string text) : base(title, 460, 200)
        {
            Height = double.NaN; SizeToContent = SizeToContent.Height; CanResize = false;
            var body = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(20, 18) };
            Content = Ui.Dock(null, body, Footer(Ui.Key("OK", () => Close(true), null, "lav")));
        }

        public static Task Show(Window owner, string title, string text) { return new Alert(title, text).ShowDialog(owner); }
    }

    public enum UnsavedChoice { Cancel, Save, Quit }

    /// <summary>Close confirmation when the user has unsaved changes: Save, Cancel, or Quit without saving.</summary>
    public class UnsavedDialog : Dialog
    {
        UnsavedDialog(string projectName, bool hasPath, string opening) : base("Unsaved changes", 510, 200)
        {
            Height = double.NaN; SizeToContent = SizeToContent.Height; CanResize = false;
            Background = Ui.Bg;

            var badge = new Border
            {
                Width = 36, Height = 36, CornerRadius = new CornerRadius(18),
                Background = new SolidColorBrush(Color.FromArgb(40, 0xF2, 0xB2, 0x33)),
                BorderBrush = Ui.Amber, BorderThickness = new Thickness(1.5),
                VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 0, 0),
                Child = new TextBlock { Text = "!", Foreground = Ui.Amber, FontSize = 18, FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            var name = string.IsNullOrWhiteSpace(projectName) ? "Untitled" : projectName;
            var title = new TextBlock { Text = opening == null ? "Quit without saving?" : "Discard unsaved changes?", FontFamily = Ui.Tight, FontSize = 18, FontWeight = FontWeight.Bold, Foreground = Ui.Ink, TextWrapping = TextWrapping.Wrap };
            var msg = new TextBlock
            {
                Text = hasPath
                    ? "You have unsaved changes in \"" + name + "\". If you " + (opening == null ? "quit" : "open \"" + opening + "\"") + " now, changes made since your last save will be lost."
                    : "You have unsaved work in \"" + name + "\". Save it as a project (.l2dg) before " + (opening == null ? "quitting" : "opening \"" + opening + "\"") + " so you can reopen it later.",
                FontSize = 13.5, Foreground = Ui.Dim, TextWrapping = TextWrapping.Wrap, LineHeight = 20
            };

            var bodyGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 14, Margin = new Thickness(22, 20, 22, 22) };
            var words = Ui.Col(6, title, msg);
            Grid.SetColumn(words, 1);
            bodyGrid.Children.Add(badge); bodyGrid.Children.Add(words);

            var quit = Ui.Key(opening == null ? "Quit without saving" : "Don't save", () => Close(UnsavedChoice.Quit), opening == null ? "Close the app and discard unsaved changes" : "Discard unsaved changes and open " + opening, "danger");
            var cancel = Ui.Key("Cancel", () => Close(UnsavedChoice.Cancel), "Return to the app (Esc)");
            var save = Ui.Key(hasPath ? "Save" : "Save…", () => Close(UnsavedChoice.Save), opening == null ? "Save project and quit" : "Save project, then open " + opening, "lav");

            var footGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
            var rightKeys = Ui.Row(8, cancel, save);
            Grid.SetColumn(rightKeys, 2);
            footGrid.Children.Add(quit); footGrid.Children.Add(rightKeys);
            var foot = new Border { Background = Ui.Panel, BorderBrush = Ui.Line, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(16, 12), Child = footGrid };

            Content = Ui.Dock(null, bodyGrid, foot);
            Opened += (s, e) => save.Focus();
        }

        protected override void OnEscape() { Close(UnsavedChoice.Cancel); }

        public static Task<UnsavedChoice> Show(Window owner, string projectName, string projectPath, string opening = null)
        {
            var label = !string.IsNullOrEmpty(projectPath) ? System.IO.Path.GetFileNameWithoutExtension(projectPath) : projectName;
            return new UnsavedDialog(label, !string.IsNullOrEmpty(projectPath), opening).ShowDialog<UnsavedChoice>(owner);
        }
    }

    // ------------------------------------------------------------------ import split preview

    public class ImportRow : Notifier
    {
        readonly string[] _cells;
        public ImportRow(int index, string[] cells, bool isOut) { Index = index; _cells = cells; _out = isOut; }
        public int Index { get; private set; }
        bool _out, _skip;
        public bool IsOut { get { return _out; } set { _out = value; On("Tag"); On("TagBrush"); } }
        public bool Skip { get { return _skip; } set { _skip = value; On("Tag"); On("TagBrush"); On("RowOpacity"); On("Label"); } }
        /// <summary>Row number in the file, or "skip".</summary>
        public string Label { get { return _skip ? "skip" : (Index + 1).ToString(); } }
        public string Tag { get { return _skip ? "skip" : _out ? "out" : "in"; } }
        public IBrush TagBrush { get { return _skip ? Ui.Dim : _out ? Ui.Amber : Ui.Cyan; } }
        public double RowOpacity { get { return _skip ? 0.4 : 1; } }
        /// <summary>Cells are editable: the edit goes straight into the row the import reads.</summary>
        public string this[int i]
        {
            get { return i < _cells.Length ? _cells[i] : ""; }
            set { if (i < _cells.Length && _cells[i] != value) { _cells[i] = value ?? ""; On("Item[]"); } }
        }
    }

    /// <summary>Import window, split in half: the input list on the left, the output list on the right.
    /// Each side has its own column mapping, rows, preview and on / off. Rows move across with the arrow keys; cells can be fixed by double-click.</summary>
    public class ImportDialog : Dialog
    {
        readonly SplitResult _split;
        readonly List<ImportRow> _rows = new List<ImportRow>();
        readonly ObservableCollection<ImportRow> _inView = new ObservableCollection<ImportRow>(), _outView = new ObservableCollection<ImportRow>();
        readonly DataGrid _gIn, _gOut;
        readonly TextBlock _sumIn, _sumOut, _prevIn, _prevOut;
        readonly ToggleButton _useIn, _useOut;
        public bool ImportInputs { get { return _useIn.IsChecked == true; } }
        public bool ImportOutputs { get { return _useOut.IsChecked == true; } }
        readonly ToggleButton _join, _renumber, _lowPairs;
        bool _lowPairsSet, _lowPairsTouched;
        /// <summary>"3-4" / "5/6" in the channel column: stereo channels (true) or rack-input addresses (false); null when the list has none.</summary>
        public bool? LowPairs { get { return _lowPairs.IsVisible ? _lowPairs.IsChecked == true : (bool?)null; } }
        /// <summary>Join "X L" / "X R" rows (and a mix named twice) into one stereo channel or mix.</summary>
        public bool JoinPairs { get { return _join.IsChecked == true; } }
        /// <summary>Auto-enumerate: channels 1, 2, 3… in list order (for channel columns like "SD1-15" / "2SD22").</summary>
        public bool Renumber { get { return _renumber.IsChecked == true; } }

        // column chosen for each field: inputs {channel, name, mic, notes}, outputs {stagebox out, mix nr, name}; -1 = none
        public int[] InCols { get; private set; }
        public int[] OutCols { get; private set; }
        static readonly string[] InFields = { "Channel", "Name", "Mic / DI", "Notes", "Input" }, OutFields = { "Stagebox out", "Mix", "Name" };
        readonly int _cols;

        static string Letter(int c) { string r = ""; for (int n = c; n >= 0; n = n / 26 - 1) r = (char)('A' + (n % 26)) + r; return r; }

        public ImportDialog(SplitResult split, string file) : base("Import " + file, 1500, 880)
        {
            _split = split;
            Background = Ui.Bg;
            _cols = split.All.Count == 0 ? 1 : split.All.Max(r => r.Length);
            // pad every row to the full width so any cell can be typed into
            for (int i = 0; i < split.All.Count; i++)
                if (split.All[i].Length < _cols) { var a = new string[_cols]; for (int k = 0; k < _cols; k++) a[k] = k < split.All[i].Length ? split.All[i][k] : ""; split.All[i] = a; }
            split.Skip = new HashSet<int>();
            split.Rebuild();
            for (int i = 0; i < split.All.Count; i++) _rows.Add(new ImportRow(i, split.All[i], split.IsOutput[i]));

            int h;
            InCols = ListParser.InputColumns(split.Inputs, out h);
            OutCols = ListParser.OutputColumns(split.Outputs, out h);

            _useIn = Ui.Toggle("Import", "green"); _useIn.IsChecked = true;
            _useOut = Ui.Toggle("Import", "green"); _useOut.IsChecked = true;
            _useIn.IsCheckedChanged += (s, e) => Refresh(); _useOut.IsCheckedChanged += (s, e) => Refresh();
            _sumIn = Summary(Ui.Cyan); _sumOut = Summary(Ui.Amber);
            _prevIn = Preview(); _prevOut = Preview();
            _gIn = MakeGrid(_inView, false); _gOut = MakeGrid(_outView, true);

            var left = Side("Input list", Ui.Cyan, InFields, InCols, split.Inputs, _useIn, _sumIn, _prevIn, _gIn,
                Ui.Key("Selected → outputs", () => Move(_gIn, true), "Key →"),
                Ui.Key("From here down → outputs", () => { var r = _gIn.SelectedItem as ImportRow; if (r == null) return; _split.SplitAt(r.Index); Sync(); }, "This row and every row after it in the file belong to the output list"));
            var right = Side("Output list", Ui.Amber, OutFields, OutCols, split.Outputs, _useOut, _sumOut, _prevOut, _gOut,
                Ui.Key("← Selected to inputs", () => Move(_gOut, false), "Key ←"), null);

            var halves = new Grid { ColumnDefinitions = new ColumnDefinitions("*,14,*") };
            Avalonia.Controls.Grid.SetColumn(right, 2);
            halves.Children.Add(left); halves.Children.Add(right);
            halves.Margin = new Thickness(16, 0, 16, 12);

            var helpRow = new DockPanel { Margin = new Thickness(18, 12, 18, 10) };
            var helpKey = Ui.HelpKey("Import shortcuts",
                Tuple.Create("→ / ←  (O / I)", "Move selected rows between Input and Output lists"),
                Tuple.Create("S", "Skip or restore selected rows (titles, notes)"),
                Tuple.Create("Delete", "Remove selected rows from import"),
                Tuple.Create("Double-click", "Edit any cell directly"),
                Tuple.Create("Ctrl + Enter", "Confirm import"));
            DockPanel.SetDock(helpKey, Dock.Right);
            helpRow.Children.Add(helpKey);
            helpRow.Children.Add(new TextBlock { Text = "Check each side's column mapping and rows, then click Import.", Foreground = Ui.Dim, FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
            var help = helpRow;
            _restore = Ui.Key("Restore removed rows", Restore, "Bring back every row removed with the bin");
            _restore.IsVisible = false;
            _join = Ui.Toggle("Join L / R pairs into stereo", "green"); _join.IsChecked = true;
            ToolTip.SetTip(_join, "Rows like \"Guit L\" / \"Guit R\" become one stereo channel; channels after it move up. Mixes like \"Drums L\" / \"Drums R\" or \"Bvox 1\" twice become one stereo mix.");
            _renumber = Ui.Toggle("Auto-number channels", "green");
            _renumber.IsChecked = ListParser.ChannelsAreAddresses(split.Inputs, InCols[0]);
            ToolTip.SetTip(_renumber, "Channels 1, 2, 3… in list order. On by itself when the channel column holds stagebox addresses (\"SD1-15\", \"2SD22\"): those still patch each channel to its input.");
            _renumber.IsCheckedChanged += (s, e) => Refresh();
            _lowPairs = Ui.Toggle("Stereo pairs", "green");
            _lowPairs.IsVisible = false;
            _lowPairs.IsCheckedChanged += (s, e) => { if (!_lowPairsSet) _lowPairsTouched = true; Refresh(); };
            Content = Ui.Dock(help, halves, Footer(_renumber, new Border { Width = 12 }, _lowPairs, new Border { Width = 12 }, _join, new Border { Width = 24 }, _restore, new Border { Width = 24 }, Ui.Key("Cancel", () => Close(false)), Ui.Key("Import", () => Close(true), null, "go")));
            KeyDown += (s, e) =>
            {
                if (Ui.IsTyping(e.Source, this)) return;
                var g = _gOut.IsKeyboardFocusWithin ? _gOut : _gIn;
                if (e.Key == Key.Right || e.Key == Key.O) { Move(_gIn, true); e.Handled = true; }
                else if (e.Key == Key.Left || e.Key == Key.I) { Move(_gOut, false); e.Handled = true; }
                else if (e.Key == Key.S) { ToggleSkip(g); e.Handled = true; }
                else if (e.Key == Key.Delete || e.Key == Key.Back) { Delete(g.SelectedItems.OfType<ImportRow>().ToList()); e.Handled = true; }
                else if (e.Key == Key.Enter && Ui.CmdDown(e.KeyModifiers)) Close(true);
            };
            Sync();
        }

        static TextBlock Summary(IBrush b) { return new TextBlock { Foreground = b, FontWeight = FontWeight.SemiBold, FontSize = 14, VerticalAlignment = VerticalAlignment.Center }; }
        static TextBlock Preview() { return new TextBlock { Foreground = Ui.Dim, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, MaxHeight = 36 }; }

        DataGrid MakeGrid(ObservableCollection<ImportRow> view, bool outputs)
        {
            var g = new DataGrid { AutoGenerateColumns = false, SelectionMode = DataGridSelectionMode.Extended, CanUserSortColumns = false, RowHeight = 34, HeadersVisibility = DataGridHeadersVisibility.Column };
            g.Columns.Add(new DataGridTemplateColumn
            {
                Header = Ui.Caps("#"), Width = new DataGridLength(56), IsReadOnly = true,
                CellTemplate = new FuncDataTemplate<ImportRow>((r, ns) =>
                {
                    var t = new TextBlock { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0) };
                    t.Bind(TextBlock.TextProperty, new Binding("Label"));
                    t.Bind(TextBlock.ForegroundProperty, new Binding("TagBrush"));
                    return t;
                })
            });
            for (int c = 0; c < _cols; c++)
                g.Columns.Add(new DataGridTextColumn { Header = Letter(c), Binding = new Binding("[" + c + "]") { Mode = BindingMode.TwoWay }, MinWidth = 50 });
            g.Columns.Add(new DataGridTemplateColumn
            {
                Header = "", Width = new DataGridLength(44), IsReadOnly = true,
                CellTemplate = new FuncDataTemplate<ImportRow>((r, ns) =>
                {
                    var b = new Button { Content = LineIcons.Get(LineIcons.Trash, 16), Padding = new Thickness(6, 3), Background = Brushes.Transparent, Foreground = Ui.Dim, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Cursor = new Cursor(StandardCursorType.Hand) };
                    b.Classes.Add("trash");
                    ToolTip.SetTip(b, "Remove this row from the import (Delete key removes the selected rows)");
                    b.Click += (s, e) => { var row = b.DataContext as ImportRow; if (row != null) Delete(new List<ImportRow> { row }); };
                    return b;
                })
            });
            g.LoadingRow += (s, e) => e.Row.Bind(Visual.OpacityProperty, new Binding("RowOpacity"));
            g.CellEditEnded += (s, e) => Refresh();
            g.ItemsSource = view;
            return g;
        }

        Control Side(string title, IBrush accent, string[] fields, int[] cols, List<string[]> sample, ToggleButton use, TextBlock sum, TextBlock prev, DataGrid grid, Button move, Button extra)
        {
            // which column is what
            var map = new Grid { ColumnDefinitions = new ColumnDefinitions(string.Join(",", fields.Select(f => "*"))), ColumnSpacing = 8 };
            for (int f = 0; f < fields.Length; f++)
            {
                var items = new List<string> { "none" };
                for (int c = 0; c < _cols; c++) items.Add(Letter(c) + ColumnSample(c, sample));
                var cb = new ComboBox { ItemsSource = items, SelectedIndex = Math.Max(0, Math.Min(items.Count - 1, cols[f] + 1)), HorizontalAlignment = HorizontalAlignment.Stretch, MaxDropDownHeight = 360 };
                int ff = f;
                cb.SelectionChanged += (s, e) => { cols[ff] = cb.SelectedIndex - 1; Refresh(); };
                var cell = Ui.Col(4, new TextBlock { Text = fields[f], FontSize = 12, Foreground = accent, FontWeight = FontWeight.SemiBold }, cb);
                Avalonia.Controls.Grid.SetColumn(cell, f);
                map.Children.Add(cell);
            }
            var head = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 12 };
            var t = new TextBlock { Text = title, FontFamily = Ui.Tight, FontSize = 19, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center };
            Avalonia.Controls.Grid.SetColumn(sum, 1); Avalonia.Controls.Grid.SetColumn(use, 2);
            head.Children.Add(t); head.Children.Add(sum); head.Children.Add(use);

            var keys = new WrapPanel();
            foreach (var k in new Control[] { move, extra, Ui.Key("Skip / keep selected", () => ToggleSkip(grid), "Key S: leave rows out, e.g. titles or notes") })
                if (k != null) { k.Margin = new Thickness(0, 0, 8, 0); keys.Children.Add(k); }

            var top = Ui.Col(12, head, map, prev, keys);
            var stripe = new Border { Height = 3, CornerRadius = new CornerRadius(2), Background = accent, Opacity = 0.8, Margin = new Thickness(0, 0, 0, 12) };
            var body = Ui.Dock(Ui.Col(0, stripe, top), grid);
            ((Control)body.Children[0]).Margin = new Thickness(0, 0, 0, 10);
            var card = Ui.Card(body, 16);
            card.Background = Ui.CardBg;
            return card;
        }

        /// <summary>" · first non-empty text" of a column in these rows, so the pick list shows what is in it.</summary>
        string ColumnSample(int c, List<string[]> rows)
        {
            var all = rows.Count > 0 ? rows : _split.All;
            // a title alone on its row ("INPUT LIST") says nothing about the column: prefer the header / first data row
            foreach (var r in all.Where(x => x.Count(v => !string.IsNullOrWhiteSpace(v)) >= 2).Concat(all))
            {
                var t = c < r.Length ? (r[c] ?? "").Trim() : "";
                if (t.Length > 0) return "  ·  " + (t.Length > 18 ? t.Substring(0, 17) + "…" : t);
            }
            return "";
        }

        void ToggleSkip(DataGrid g)
        {
            var sel = g.SelectedItems.OfType<ImportRow>().ToList();
            if (sel.Count == 0) return;
            bool skip = !sel.All(r => r.Skip);
            foreach (var r in sel) { r.Skip = skip; if (skip) _split.Skip.Add(r.Index); else _split.Skip.Remove(r.Index); }
            _split.Rebuild();
            Refresh();
        }

        void Move(DataGrid from, bool toOut)
        {
            var sel = from.SelectedItems.OfType<ImportRow>().ToList();
            if (sel.Count == 0) return;
            foreach (var r in sel) _split.IsOutput[r.Index] = toOut;
            _split.Rebuild();
            Sync();
        }

        readonly HashSet<int> _deleted = new HashSet<int>();
        Button _restore;

        /// <summary>Removes rows from the import (they stay in the file); Restore brings them back.</summary>
        void Delete(List<ImportRow> rows)
        {
            if (rows.Count == 0) return;
            foreach (var r in rows) { _deleted.Add(r.Index); _split.Skip.Add(r.Index); }
            _split.Rebuild();
            // take the rows out in place, so the list keeps its scroll position and the selection moves to the next row
            foreach (var side in new[] { Tuple.Create(_gIn, _inView), Tuple.Create(_gOut, _outView) })
            {
                var g = side.Item1; var v = side.Item2;
                var at = rows.Select(r => v.IndexOf(r)).Where(k => k >= 0).ToList();
                if (at.Count == 0) continue;
                foreach (var r in rows) v.Remove(r);
                if (v.Count == 0) continue;
                g.SelectedIndex = Math.Min(at.Min(), v.Count - 1);
                g.ScrollIntoView(g.SelectedItem, null);
                g.Focus();
            }
            if (_restore != null) { _restore.IsVisible = true; _restore.Content = "Restore removed rows (" + _deleted.Count + ")"; }
            Refresh();
        }

        void Restore()
        {
            foreach (var i in _deleted) { _split.Skip.Remove(i); _rows[i].Skip = false; }
            _deleted.Clear();
            _split.Rebuild();
            Sync();
        }

        /// <summary>Re-fills both halves from the split (rows keep file order).</summary>
        void Sync()
        {
            _inView.Clear(); _outView.Clear();
            foreach (var r in _rows) { r.IsOut = _split.IsOutput[r.Index]; if (!_deleted.Contains(r.Index)) (r.IsOut ? _outView : _inView).Add(r); }
            if (_restore != null) { _restore.IsVisible = _deleted.Count > 0; _restore.Content = "Restore removed rows (" + _deleted.Count + ")"; }
            Refresh();
        }

        void Refresh()
        {
            if (_sumIn == null || _gOut == null) return;
            if (_lowPairs != null)
            {
                // "3-4" is stereo channel 3 in one list and rack 3 input 4 in another: show how it reads, and let the user flip it
                bool st;
                var cells = ListParser.LowPairs(_split.Inputs, InCols, out st);
                _lowPairs.IsVisible = cells.Count > 0;
                if (!_lowPairsTouched) { _lowPairsSet = true; _lowPairs.IsChecked = st; _lowPairsSet = false; }
                if (cells.Count > 0)
                {
                    var ex = cells[0];
                    var m = System.Text.RegularExpressions.Regex.Match(ex, @"(\d+)\D+(\d+)");
                    _lowPairs.Content = "\"" + ex + "\" = stereo channel " + m.Groups[1].Value;
                    ToolTip.SetTip(_lowPairs, cells.Count + " channel cell(s) like \"" + ex + "\". On: stereo channel " + m.Groups[1].Value + " (L/R on " + m.Groups[1].Value + " and " + m.Groups[2].Value + "). Off: rack " + m.Groups[1].Value + ", input " + m.Groups[2].Value + ". Set by itself from the numbering around them.");
                }
            }
            var ins = ListParser.ParseInputs(_split.Inputs, InCols, _renumber != null && _renumber.IsChecked == true, LowPairs);
            var outs = ListParser.ParseOutputs(_split.Outputs, OutCols);
            _sumIn.Text = ImportInputs ? ins.Count + " channels" : "not imported";
            _sumOut.Text = ImportOutputs ? outs.Count + " mixes, " + outs.Count(o => o.Stereo) + " stereo" : "not imported";
            _prevIn.Text = ins.Count == 0 ? "No channels found: check the Name column." : "Reads as: " + string.Join("   ", ins.Take(6).Select(r => r.Ch + " " + r.Name + (r.Mic.Length > 0 ? " (" + r.Mic + ")" : "")));
            _prevOut.Text = outs.Count == 0 ? "No mixes found: check the Mix and Name columns." : "Reads as: " + string.Join("   ", outs.Take(6).Select(o => o.Mix + " " + o.Name + (o.BoxOuts.Count > 0 ? " [" + string.Join(",", o.BoxOuts) + "]" : "")));
            Heads(_gIn, InCols, InFields);
            Heads(_gOut, OutCols, OutFields);
        }

        /// <summary>Grid headers show the mapping of that side: "B / Name".</summary>
        void Heads(DataGrid g, int[] cols, string[] fields)
        {
            for (int c = 0; c < _cols; c++)
            {
                int f = Array.IndexOf(cols, c);
                g.Columns[c + 1].Header = f < 0 ? (object)Letter(c) : Ui.Col(0, new TextBlock { Text = Letter(c), FontSize = 11, Foreground = Ui.Dim }, new TextBlock { Text = fields[f], FontSize = 12, Foreground = Ui.Lavender, FontWeight = FontWeight.SemiBold });
            }
        }
    }

    // ------------------------------------------------------------------ reorder

    public class OrderDialog : Dialog
    {
        readonly List<int> _order;
        readonly Func<int, string> _label;
        readonly ListBox _list;
        public List<int> Order { get { return _order; } }

        public OrderDialog(string title, int count, Func<int, string> label, string hint) : base(title, 520, 640)
        {
            _label = label;
            _order = Enumerable.Range(0, count).ToList();
            _list = new ListBox { Background = Ui.Field, CornerRadius = new CornerRadius(8) };
            var keys = Ui.Col(8,
                Ui.Key("Up", () => Shift(-1), "Alt+Up"), Ui.Key("Down", () => Shift(1), "Alt+Down"),
                Ui.Key("To top", () => Shift(-10000)), Ui.Key("To bottom", () => Shift(10000)));
            foreach (var c in keys.Children.OfType<Button>()) { c.HorizontalAlignment = HorizontalAlignment.Stretch; c.HorizontalContentAlignment = HorizontalAlignment.Center; }
            // number in a fixed column, so the names line up past 9
            _list.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<string>((s, ns) =>
            {
                var parts = (s ?? "").Split(new[] { '\t' }, 2);
                var num = new TextBlock { Text = parts[0], Width = 30, TextAlignment = TextAlignment.Right, Foreground = Ui.Dim, Margin = new Thickness(0, 0, 14, 0) };
                return Ui.Row(0, num, new TextBlock { Text = parts.Length > 1 ? parts[1] : "" });
            });
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,130"), ColumnSpacing = 12, Margin = new Thickness(16) };
            Grid.SetColumn(_list, 0); Grid.SetColumn(keys, 1); g.Children.Add(_list); g.Children.Add(keys);
            var hintText = new TextBlock { Text = hint, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16, 14, 16, 0) };
            hintText.Classes.Add("dim");
            Content = Ui.Dock(hintText, g, Footer(Ui.Key("Cancel", () => Close(false)), Ui.Key("Apply order", () => Close(true), null, "go")));
            KeyDown += (s, e) =>
            {
                if ((e.KeyModifiers & KeyModifiers.Alt) != 0 && e.Key == Key.Up) { Shift(-1); e.Handled = true; }
                else if ((e.KeyModifiers & KeyModifiers.Alt) != 0 && e.Key == Key.Down) { Shift(1); e.Handled = true; }
            };
            Fill(0);
        }

        void Fill(int sel)
        {
            _list.ItemsSource = _order.Select((o, i) => (i + 1) + "\t" + _label(o)).ToList();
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
