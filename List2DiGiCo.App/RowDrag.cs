using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace List2DiGiCo.App
{
    /// <summary>Reorders a DataGrid's rows: drag the grip at the start of a row (the selected rows, when it is one of them) and drop it
    /// between two rows, or move the selection with Alt+Up / Alt+Down. The grid's owner does the actual move.</summary>
    sealed class RowDrag
    {
        readonly DataGrid _g;
        readonly Action<List<object>, int> _move;   // rows to move (in list order), insertion index in the list as it is now
        List<object> _items;
        Point _start;
        bool _active;
        int _target = -1;
        Border _line;
        DispatcherTimer _scroll;
        int _scrollDir;

        RowDrag(DataGrid g, Action<List<object>, int> move)
        {
            _g = g; _move = move;
            _g.AddHandler(InputElement.KeyDownEvent, OnKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        }

        /// <summary>Adds a grip column at the front of the grid and Alt+Up / Alt+Down; move(rows, at) reorders the rows.</summary>
        public static RowDrag Attach(DataGrid g, Action<List<object>, int> move, string tip)
        {
            var d = new RowDrag(g, move);
            var c = new DataGridTemplateColumn
            {
                Header = "", Width = new DataGridLength(26), MinWidth = 26, CanUserResize = false,
                CellTemplate = new FuncDataTemplate<object>((r, ns) => d.Grip(tip))
            };
            g.Columns.Insert(0, c);
            return d;
        }

        IList Rows { get { return _g.ItemsSource as IList; } }

        Control Grip(string tip)
        {
            var dots = new Canvas { Width = 8, Height = 14, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            for (int y = 0; y < 3; y++)
                for (int x = 0; x < 2; x++)
                {
                    var e = new Ellipse { Width = 3, Height = 3, Fill = Ui.Dim };
                    Canvas.SetLeft(e, x * 5); Canvas.SetTop(e, y * 5.5);
                    dots.Children.Add(e);
                }
            var b = new Border { Background = Brushes.Transparent, Child = dots, Cursor = new Cursor(StandardCursorType.SizeNorthSouth) };
            ToolTip.SetTip(b, tip);
            b.PointerPressed += (s, e) =>
            {
                if (!e.GetCurrentPoint(b).Properties.IsLeftButtonPressed || b.DataContext == null || Rows == null) return;
                _g.CommitEdit();
                var sel = _g.SelectedItems.Cast<object>().ToList();
                _items = sel.Contains(b.DataContext) ? sel : new List<object> { b.DataContext };
                if (!sel.Contains(b.DataContext)) _g.SelectedItem = b.DataContext;
                _items = _items.Where(x => Rows.IndexOf(x) >= 0).OrderBy(x => Rows.IndexOf(x)).ToList();
                _start = e.GetPosition(_g);
                _active = false;
                e.Pointer.Capture(b);
                e.Handled = true;   // no row selection change, no cell edit
            };
            b.PointerMoved += (s, e) =>
            {
                if (_items == null) return;
                var p = e.GetPosition(_g);
                if (!_active && Math.Abs(p.Y - _start.Y) < 4) return;
                _active = true;
                Track(p.Y);
            };
            b.PointerReleased += (s, e) =>
            {
                if (_items == null) return;
                var items = _items; int at = _target; bool moved = _active;
                End();
                e.Pointer.Capture(null);
                if (moved && at >= 0) _move(items, at);
            };
            b.PointerCaptureLost += (s, e) => End();
            return b;
        }

        /// <summary>The visible rows with their top and bottom in grid coordinates, top to bottom.</summary>
        List<Tuple<object, double, double>> Visible()
        {
            var l = new List<Tuple<object, double, double>>();
            foreach (var row in _g.GetVisualDescendants().OfType<DataGridRow>())
            {
                if (!row.IsVisible || row.DataContext == null || Rows == null || Rows.IndexOf(row.DataContext) < 0) continue;
                var tl = row.TranslatePoint(new Point(0, 0), _g);
                if (tl == null) continue;
                double top = tl.Value.Y, bottom = top + row.Bounds.Height;
                if (bottom <= 0 || top >= _g.Bounds.Height) continue;
                l.Add(Tuple.Create(row.DataContext, top, bottom));
            }
            return l.OrderBy(x => x.Item2).ToList();
        }

        void Track(double y)
        {
            var vis = Visible();
            if (vis.Count == 0) return;
            // the gap nearest the pointer: before a row (upper half) or after it (lower half)
            double lineY; int at;
            var hit = vis.FirstOrDefault(v => y >= v.Item2 && y < v.Item3);
            if (hit == null) hit = y < vis[0].Item2 ? vis[0] : vis[vis.Count - 1];
            bool after = y >= (hit.Item2 + hit.Item3) / 2;
            at = Rows.IndexOf(hit.Item1) + (after ? 1 : 0);
            lineY = after ? hit.Item3 : hit.Item2;
            _target = at;
            ShowLine(lineY);
            // near the top or bottom edge: keep scrolling while the pointer stays there
            double head = vis[0].Item2;
            _scrollDir = y < head + 18 ? -1 : y > _g.Bounds.Height - 24 ? 1 : 0;
            if (_scrollDir != 0 && _scroll == null)
            {
                _scroll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(90) };
                _scroll.Tick += (s, e) => ScrollStep();
                _scroll.Start();
            }
        }

        void ScrollStep()
        {
            if (_scrollDir == 0 || !_active) return;
            var vis = Visible();
            if (vis.Count == 0) return;
            int i = Rows.IndexOf(_scrollDir < 0 ? vis[0].Item1 : vis[vis.Count - 1].Item1) + _scrollDir;
            if (i < 0 || i >= Rows.Count) return;
            _g.ScrollIntoView(Rows[i], null);
            _target = _scrollDir < 0 ? i : i + 1;
            Dispatcher.UIThread.Post(() =>
            {
                var v = Visible().FirstOrDefault(x => Rows.IndexOf(x.Item1) == i);
                if (v != null) ShowLine(_scrollDir < 0 ? v.Item2 : v.Item3);
            }, DispatcherPriority.Background);
        }

        void ShowLine(double y)
        {
            if (_line == null)
            {
                var layer = AdornerLayer.GetAdornerLayer(_g);
                if (layer == null) return;
                _line = new Border { Height = 3, CornerRadius = new CornerRadius(2), Background = Ui.Lavender, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Stretch };
                AdornerLayer.SetAdornedElement(_line, _g);
                layer.Children.Add(_line);
            }
            _line.Margin = new Thickness(6, Math.Max(0, y - 1.5), 6, 0);
        }

        void End()
        {
            _items = null; _active = false; _target = -1; _scrollDir = 0;
            if (_scroll != null) { _scroll.Stop(); _scroll = null; }
            if (_line != null)
            {
                var layer = _line.Parent as Panel;
                if (layer != null) layer.Children.Remove(_line);
                _line = null;
            }
        }

        void OnKey(object sender, KeyEventArgs e)
        {
            if ((e.KeyModifiers & KeyModifiers.Alt) == 0 || (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0) return;
            if (e.Key != Key.Up && e.Key != Key.Down) return;
            if (e.Source is TextBox || Rows == null) return;
            var sel = _g.SelectedItems.Cast<object>().Where(x => Rows.IndexOf(x) >= 0).OrderBy(x => Rows.IndexOf(x)).ToList();
            if (sel.Count == 0) return;
            e.Handled = true;
            int first = Rows.IndexOf(sel[0]), last = Rows.IndexOf(sel[sel.Count - 1]);
            if (e.Key == Key.Up && first > 0) _move(sel, first - 1);
            else if (e.Key == Key.Down && last < Rows.Count - 1) _move(sel, last + 2);
        }

        /// <summary>The list with the block taken out and put back at the insertion index "at" of the original list.</summary>
        public static List<T> MoveBlock<T>(IList<T> list, ICollection<T> block, int at)
        {
            int before = list.Take(Math.Max(0, Math.Min(at, list.Count))).Count(block.Contains);
            var rest = list.Where(x => !block.Contains(x)).ToList();
            rest.InsertRange(Math.Max(0, Math.Min(rest.Count, at - before)), list.Where(block.Contains));
            return rest;
        }
    }
}
