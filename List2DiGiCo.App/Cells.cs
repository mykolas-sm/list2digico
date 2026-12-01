using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace List2DiGiCo.App
{
    public partial class MainWindow
    {
        /// <summary>A typed cell: an inset field showing the value; one click (or F2 / typing) edits it, Enter commits, Esc cancels.</summary>
        static DataGridTemplateColumn TypedCol(DataGrid grid, string header, string path, double width, Func<object, string> get, Action<object, string> set, string tip = null,
            string pathR = null, Func<object, string> getR = null, Action<object, string> setR = null, bool mono = false)
        {
            // pathR: a second (R) line, shown when the row is a stereo channel

            var c = new DataGridTemplateColumn
            {
                Header = Head(header, true),
                CellTemplate = new FuncDataTemplate<object>((r, ns) =>
                {
                    var t = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = mono ? 14 : 13.5, FontWeight = mono ? FontWeight.SemiBold : FontWeight.Medium };
                    if (mono) t.FontFamily = Ui.Tight;
                    t.Bind(TextBlock.TextProperty, new Binding(path));
                    var b = new Border { Child = t };
                    b.Classes.Add("typedbox");
                    if (tip != null) ToolTip.SetTip(b, tip);
                    if (pathR == null) return b;
                    var t2 = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 13.5 };
                    t2.Bind(TextBlock.TextProperty, new Binding(pathR));
                    var hint = new TextBlock { Text = "R name (optional)", Foreground = Ui.Dim, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center };
                    hint.Bind(Visual.IsVisibleProperty, new Binding(pathR) { Converter = Avalonia.Data.Converters.StringConverters.IsNullOrEmpty });
                    var b2 = new Border { Child = new Panel { Children = { hint, t2 } } };
                    b2.Classes.Add("typedbox");
                    b2.Bind(Visual.IsVisibleProperty, new Binding("Stereo"));
                    return new StackPanel { Children = { b, b2 } };
                }),
                CellEditingTemplate = new FuncDataTemplate<object>((r, ns) =>
                {
                    var tb = new TextBox { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 3), Padding = new Thickness(8, 4), MinHeight = 0, Tag = set };
                    if (mono) { tb.FontFamily = Ui.Tight; tb.FontWeight = FontWeight.SemiBold; }
                    if (pathR == null)
                    {
                        tb.AttachedToVisualTree += (s, e) => { tb.Text = get(tb.DataContext); Dispatcher.UIThread.Post(() => { tb.Focus(); tb.SelectAll(); }); };
                        return tb;
                    }
                    var tb2 = new TextBox { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 3), Padding = new Thickness(8, 4), MinHeight = 0, Tag = setR, Watermark = "R name (optional)" };
                    tb2.Bind(Visual.IsVisibleProperty, new Binding("Stereo"));
                    var p = new StackPanel { Children = { tb, tb2 } };
                    p.AttachedToVisualTree += (s, e) =>
                    {
                        tb.Text = get(p.DataContext); tb2.Text = getR(p.DataContext);
                        var f = EditSecondLine && tb2.IsVisible ? tb2 : tb;
                        Dispatcher.UIThread.Post(() => { f.Focus(); f.SelectAll(); });
                    };
                    return p;
                })
            };
            c.Width = width > 0 ? new DataGridLength(width) : new DataGridLength(1, DataGridLengthUnitType.Star);
            TypedMarks.AddOrUpdate(c, TypedSentinel);
            return c;
        }

        static readonly ConditionalWeakTable<DataGridColumn, object> TypedMarks = new ConditionalWeakTable<DataGridColumn, object>();
        static readonly object TypedSentinel = new object();
        /// <summary>The click that starts an edit was on the lower (R) line of a two-line cell.</summary>
        static bool EditSecondLine;

        /// <summary>Wires a grid so typed cells edit on one left-click and commit through their setter.</summary>
        static void WireTyped(DataGrid grid)
        {
            grid.CellEditEnding += (s, e) =>
            {
                if (e.EditAction != DataGridEditAction.Commit || e.EditingElement == null) return;
                // every line of the cell commits through its own setter (unchanged lines are no-ops)
                var boxes = (e.EditingElement as TextBox) != null ? new List<TextBox> { (TextBox)e.EditingElement } : e.EditingElement.GetVisualDescendants().OfType<TextBox>().ToList();
                foreach (var tb in boxes)
                {
                    var set = tb.Tag as Action<object, string>;
                    if (set != null && tb.IsVisible) set(e.Row.DataContext, tb.Text ?? "");
                }
            };
            grid.CellPointerPressed += (s, e) =>
            {
                object dummy;
                if (e.Column == null || !TypedMarks.TryGetValue(e.Column, out dummy)) return;
                if (!e.PointerPressedEventArgs.GetCurrentPoint(e.Cell).Properties.IsLeftButtonPressed) return;
                var m = e.PointerPressedEventArgs.KeyModifiers;
                if ((m & (KeyModifiers.Control | KeyModifiers.Shift | KeyModifiers.Meta)) != 0) return;
                EditSecondLine = e.Cell != null && e.PointerPressedEventArgs.GetPosition(e.Cell).Y > e.Cell.Bounds.Height / 2;
                Dispatcher.UIThread.Post(() => grid.BeginEdit());
            };
        }

        /// <summary>Column header with a small marker saying how the column is edited: ✎ type, ▾ choose.</summary>
        static Control Head(string text, bool typed)
        {
            var mark = new TextBlock { Text = typed ? "✎" : "▾", Foreground = typed ? Ui.Dim : Ui.Lavender, FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
            var p = Ui.Row(6, Ui.Caps(text), mark);
            ToolTip.SetTip(p, typed ? "Type: click a cell and type, Enter to confirm" : "Choose: click a cell to pick from the list");
            return p;
        }
    }
}
