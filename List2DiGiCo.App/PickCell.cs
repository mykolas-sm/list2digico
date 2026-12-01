using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace List2DiGiCo.App
{
    /// <summary>One entry in a pick list. Entries with a <see cref="Group"/> are listed under a collapsible header (e.g. "Local · Mic"), shown by <see cref="Short"/>.</summary>
    public class PickItem
    {
        public string Text, Sub, Group, Short;
        public object Value;
        public override string ToString() { return Text; }
    }

    /// <summary>A header in a grouped pick list.</summary>
    class PickGroup
    {
        public string Name; public int Count; public bool Open;
    }

    /// <summary>A dropdown cell that costs almost nothing until clicked: the value as a chip with a chevron.
    /// Click opens a searchable list (grouped into collapsible branches when the entries have groups), with an optional "+ Add new…" at the bottom.
    /// Works on the row in DataContext (cells are recycled), or on a value of its own (<see cref="ForValue"/>).</summary>
    public class PickCell : Border
    {
        readonly Func<object, IEnumerable<PickItem>> _items;
        readonly Action<object, PickItem> _pick;
        readonly string _addText;
        readonly Action<object> _add;
        readonly TextBlock _text, _ph;
        Func<string> _value;   // value mode: the text to show

        protected override Type StyleKeyOverride { get { return typeof(Border); } }

        public PickCell(string textPath, Func<object, IEnumerable<PickItem>> items, Action<object, PickItem> pick, string addText = null, Action<object> add = null, string placeholder = "choose")
        {
            _items = items; _pick = pick; _addText = addText; _add = add;
            Classes.Add("pick");
            _text = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 13.5 };
            _ph = new TextBlock { Text = placeholder, Foreground = Ui.Dim, FontStyle = FontStyle.Italic, VerticalAlignment = VerticalAlignment.Center, FontSize = 13 };
            if (textPath != null)
            {
                _text.Bind(TextBlock.TextProperty, new Binding(textPath) { FallbackValue = "" });
                _ph.Bind(Visual.IsVisibleProperty, new Binding(textPath) { Converter = Avalonia.Data.Converters.StringConverters.IsNullOrEmpty });
            }
            var chev = new TextBlock { Text = "▾", Foreground = Ui.Lavender, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            Grid.SetColumn(chev, 1);
            g.Children.Add(_text); g.Children.Add(_ph); g.Children.Add(chev);
            Child = g;
            VerticalAlignment = VerticalAlignment.Stretch;
            PointerPressed += (s, e) =>
            {
                if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
                var grid = this.FindAncestorOfType<DataGrid>();
                if (grid != null && DataContext != null && (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Shift | KeyModifiers.Meta)) == 0 && !grid.SelectedItems.Contains(DataContext))
                    grid.SelectedItem = DataContext;
                e.Handled = true;
                Open();
            };
        }

        /// <summary>A picker outside a grid: shows <paramref name="text"/>, lists <paramref name="items"/>, calls <paramref name="pick"/>.</summary>
        public static PickCell ForValue(Func<string> text, Func<IEnumerable<PickItem>> items, Action<PickItem> pick, string placeholder = "choose")
        {
            var p = new PickCell(null, o => items(), (o, it) => pick(it), null, null, placeholder) { DataContext = new object(), MinHeight = 28, VerticalAlignment = VerticalAlignment.Center };
            p._value = text;
            p.UpdateText();
            return p;
        }

        /// <summary>Value mode: re-read the shown text.</summary>
        public void UpdateText()
        {
            if (_value == null) return;
            _text.Text = _value() ?? "";
            _ph.IsVisible = _text.Text.Length == 0;
        }

        void Open()
        {
            var row = DataContext;
            if (row == null) return;
            var all = _items(row).ToList();
            var cur = _text.Text;
            bool grouped = all.Any(x => x.Group != null);
            var groups = new Dictionary<string, PickGroup>();
            if (grouped)
            {
                var current = all.FirstOrDefault(x => x.Text == cur);
                foreach (var x in all.Where(x => x.Group != null))
                {
                    PickGroup pg;
                    if (!groups.TryGetValue(x.Group, out pg)) groups[x.Group] = pg = new PickGroup { Name = x.Group };
                    pg.Count++;
                }
                // the current value's branch starts open; with two branches or fewer all are open
                foreach (var pg in groups.Values) pg.Open = groups.Count <= 2 || current != null && current.Group == pg.Name;
            }
            double popW = Math.Max(260, Bounds.Width - 14);
            var search = new TextBox { Watermark = grouped ? "Search, or open a group" : "Search", Margin = new Thickness(2, 2, 2, 6), MinWidth = popW };
            var list = new ListBox { MaxHeight = 380, Background = Brushes.Transparent };
            list.ItemTemplate = new FuncDataTemplate<object>((o, ns) =>
            {
                var pg = o as PickGroup;
                if (pg != null)
                {
                    var head = new TextBlock { Text = (pg.Open ? "▾  " : "▸  ") + pg.Name, FontSize = 13, FontWeight = FontWeight.SemiBold, Foreground = Ui.Lavender };
                    var cnt = new TextBlock { Text = pg.Count.ToString(), FontSize = 11.5, Foreground = Ui.Dim, VerticalAlignment = VerticalAlignment.Center };
                    var hg = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
                    Grid.SetColumn(cnt, 1); hg.Children.Add(head); hg.Children.Add(cnt);
                    return hg;
                }
                var it = o as PickItem;
                if (it == null) return new TextBlock();
                bool inGroup = grouped && it.Group != null;
                var t = new TextBlock { Text = inGroup && !string.IsNullOrEmpty(it.Short) ? it.Short : it.Text, FontSize = 13.5, Margin = new Thickness(inGroup ? 18 : 0, 0, 0, 0) };
                if (string.IsNullOrEmpty(it.Sub)) return t;
                var sub = new TextBlock { Text = it.Sub, FontSize = 12, Foreground = Ui.Dim, Margin = t.Margin };
                return Ui.Col(1, t, sub);
            });
            Func<string, List<object>> view = q =>
            {
                var hit = q.Length == 0 ? all : all.Where(x => x.Text.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 || (x.Sub ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                if (!grouped) return hit.Cast<object>().ToList();
                var rows = new List<object>();
                rows.AddRange(hit.Where(x => x.Group == null));
                foreach (var grp in hit.Where(x => x.Group != null).GroupBy(x => x.Group))
                {
                    var pg = groups[grp.Key];
                    rows.Add(pg);
                    if (pg.Open || q.Length > 0) rows.AddRange(grp);   // a search shows every match
                }
                return rows;
            };
            list.ItemsSource = view("");
            list.SelectedItem = all.FirstOrDefault(x => x.Text == cur);
            var panel = new DockPanel();
            DockPanel.SetDock(search, Dock.Top);
            panel.Children.Add(search);
            Flyout fly = null;
            if (_add != null)
            {
                var add = Ui.Key(_addText ?? "+ Add new…", () => { fly.Hide(); _add(row); }, null, "lav");
                add.HorizontalAlignment = HorizontalAlignment.Stretch; add.HorizontalContentAlignment = HorizontalAlignment.Center; add.Margin = new Thickness(2, 6, 2, 2);
                DockPanel.SetDock(add, Dock.Bottom);
                panel.Children.Add(add);
            }
            panel.Children.Add(list);
            panel.MinWidth = popW;
            fly = new Flyout { Content = panel, Placement = PlacementMode.BottomEdgeAlignedRight, FlyoutPresenterClasses = { "pick" } };
            bool done = false;
            Action<PickGroup, bool?> toggle = (pg, open) =>
            {
                pg.Open = open ?? !pg.Open;
                list.ItemsSource = view((search.Text ?? "").Trim());
                list.SelectedItem = pg;
            };
            Action<object> choose = o =>
            {
                var pg = o as PickGroup;
                if (pg != null) { toggle(pg, null); return; }
                var it = o as PickItem;
                if (done || it == null) return;
                done = true; fly.Hide(); _pick(row, it); UpdateText();
            };
            list.PointerReleased += (s, e) =>
            {
                if (e.InitialPressMouseButton != MouseButton.Left) return;
                var v = e.Source as Visual;
                var lbi = v == null ? null : v.FindAncestorOfType<ListBoxItem>();
                if (lbi != null) choose(lbi.DataContext);
            };
            list.KeyDown += (s, e) =>
            {
                var pg = list.SelectedItem as PickGroup;
                var pi = list.SelectedItem as PickItem;
                if (e.Key == Key.Enter) { choose(list.SelectedItem); e.Handled = true; }
                else if (pg != null && e.Key == Key.Right) { toggle(pg, true); e.Handled = true; }
                else if (pg != null && e.Key == Key.Left) { toggle(pg, false); e.Handled = true; }
                else if (pi != null && pi.Group != null && e.Key == Key.Left) { toggle(groups[pi.Group], false); e.Handled = true; }
            };
            search.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Down) { list.Focus(); if (list.SelectedIndex < 0 && list.ItemCount > 0) list.SelectedIndex = 0; e.Handled = true; }
                else if (e.Key == Key.Enter)
                {
                    var first = list.SelectedItem as PickItem ?? ((IEnumerable<object>)list.ItemsSource).OfType<PickItem>().FirstOrDefault();
                    choose(first); e.Handled = true;
                }
            };
            search.PropertyChanged += (s, e) =>
            {
                if (e.Property != TextBox.TextProperty) return;
                var f = view((search.Text ?? "").Trim());
                list.ItemsSource = f;
                var firstItem = f.OfType<PickItem>().FirstOrDefault();
                if (firstItem != null) list.SelectedItem = firstItem;
            };
            fly.Opened += (s, e) => { search.Focus(); if (list.SelectedItem != null) list.ScrollIntoView(list.SelectedItem); };
            fly.ShowAt(this);
        }
    }
}

namespace List2DiGiCo.App
{
    /// <summary>A grouped socket picker that keeps an index into a list of socket labels (auto patch: "Ch 1 starts at").</summary>
    public class IndexPick : Border
    {
        System.Collections.Generic.IList<string> _items = new System.Collections.Generic.List<string>();
        int _index = -1;
        readonly PickCell _cell;
        protected override System.Type StyleKeyOverride { get { return typeof(Border); } }

        public IndexPick()
        {
            _cell = PickCell.ForValue(() => SelectedItem as string ?? "",
                () => System.Linq.Enumerable.Select(_items, t => MainWindow.SockPick(new SockItem { Name = t, Text = t })),
                it => { SelectedIndex = _items.IndexOf(it.Text); }, "choose");
            // outside a grid the chip fills the picker (no cell inset), so it is as tall as the keys next to it
            _cell.Margin = new Thickness(0); _cell.VerticalAlignment = VerticalAlignment.Stretch; _cell.CornerRadius = new CornerRadius(9);
            Child = _cell;
        }

        public System.Collections.Generic.IList<string> ItemsSource { get { return _items; } set { _items = value ?? new System.Collections.Generic.List<string>(); if (_index >= _items.Count) SelectedIndex = -1; else _cell.UpdateText(); } }
        public int SelectedIndex { get { return _index; } set { _index = value; _cell.UpdateText(); } }
        public object SelectedItem { get { return _index >= 0 && _index < _items.Count ? _items[_index] : null; } }
    }
}
