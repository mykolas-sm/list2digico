using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;

namespace List2DiGiCo.App
{
    /// <summary>A list with its "+ add" line right after the last row: the list takes the height it needs (scrolling when it has to),
    /// and the add line follows it instead of sitting at the bottom of the page.</summary>
    public class FollowPanel : Panel
    {
        readonly Control _list, _add;
        readonly string _anchorHeader;
        readonly double _anchorInset;

        /// <param name="anchorHeader">Header text of the list column the add key lines up with: its left edge + <paramref name="anchorInset"/>
        /// (the channel / aux number chip sits ~11 px past the header edge).</param>
        public FollowPanel(Control list, Control add, string anchorHeader = null, double anchorInset = 11)
        {
            _list = list; _add = add; _anchorHeader = anchorHeader; _anchorInset = anchorInset;
            Children.Add(list); Children.Add(add);
        }

        protected override Size MeasureOverride(Size available)
        {
            _add.Measure(new Size(available.Width, double.PositiveInfinity));
            double addH = _add.DesiredSize.Height;
            double room = double.IsInfinity(available.Height) ? double.PositiveInfinity : Math.Max(0, available.Height - addH);
            _list.Measure(new Size(available.Width, room));
            double listH = Math.Min(_list.DesiredSize.Height, room);
            return new Size(Math.Max(_list.DesiredSize.Width, _add.DesiredSize.Width), listH + addH);
        }

        protected override Size ArrangeOverride(Size final)
        {
            double addH = _add.DesiredSize.Height;
            double listH = Math.Min(_list.DesiredSize.Height, Math.Max(0, final.Height - addH));
            _list.Arrange(new Rect(0, 0, final.Width, listH));
            _add.Arrange(new Rect(0, listH, final.Width, addH));
            AlignAdd();
            return final;
        }

        /// <summary>Lines the add key up with the anchor column; a margin change re-runs layout once (no change → no loop).</summary>
        void AlignAdd()
        {
            if (_anchorHeader == null || !(_add is Decorator d) || d.Child == null) return;
            if (_anchorHeader.Length == 0)
            {
                // "": the rows' left edge (the first column header), so the add key starts where every row starts
                double? left = null;
                foreach (var v in _list.GetVisualDescendants())
                    if (v is Control h && h.GetType().Name == "DataGridColumnHeader" && h.IsVisible && h.Bounds.Width > 0)
                    {
                        var p = h.TranslatePoint(new Point(0, 0), _add);
                        if (p != null && (left == null || p.Value.X < left)) left = p.Value.X;
                    }
                if (left != null) Place(d, left.Value + _anchorInset);
                return;
            }
            // A realized number chip is exact; with no rows yet, fall back to the column header + inset.
            var chip = _list.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.Classes.Contains("addon-chnum") && c.IsEffectivelyVisible);
            var cat = chip?.TranslatePoint(new Point(0, 0), _add);
            if (cat != null) { Place(d, cat.Value.X); return; }
            ContentControl head = null;
            foreach (var v in _list.GetVisualDescendants())
                if (v is ContentControl h && h.GetType().Name == "DataGridColumnHeader" && h.IsVisible && HeaderText(h.Content) == _anchorHeader) { head = h; break; }
            var at = head?.TranslatePoint(new Point(0, 0), _add);
            if (at != null) Place(d, at.Value.X + _anchorInset);
        }

        static void Place(Decorator d, double x)
        {
            // x is relative to the add line; the key sits inside its padding, and its own margin is what moves it.
            double left = Math.Max(0, x - d.Padding.Left);
            if (Math.Abs(d.Child.Margin.Left - left) > 0.5) d.Child.Margin = new Thickness(left, 0, 0, 0);
        }

        static string HeaderText(object content) => content as string ?? (content as TextBlock)?.Text;
    }

    static class UiAdd
    {
        /// <summary>"+ Channel" as one more row of the list: row height, row divider, hover like a row.</summary>
        public static Border Line(string text, Action click, string tip = null, double height = 40)
        {
            var key = Ui.Key(text, click, tip, "lav");
            key.Classes.Add("addkey");
            key.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
            key.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
            var row = new Border { Height = height, Child = key };
            row.Classes.Add("addline");
            return row;
        }
    }
}
