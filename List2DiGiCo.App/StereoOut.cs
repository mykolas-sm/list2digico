using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace List2DiGiCo.App
{
    /// <summary>Stereo on the Outputs page: the L and R rows of a mix (e.g. "Drums L" / "Drums R") become one stereo mix,
    /// one row with L and R lines for name and socket; switching Stereo off splits them again.</summary>
    public partial class MainWindow
    {
        /// <summary>Joined mix -> the R row it absorbed (null = it had no partner and was just made stereo).</summary>
        readonly Dictionary<OutputRow, OutputRow> _outPairs = new Dictionary<OutputRow, OutputRow>();

        /// <summary>A grid whose stereo rows are twice as tall: everything but the two-line cells stays one line, centred.</summary>
        static void TallRows(DataGrid g)
        {
            g.RowHeight = double.NaN;
            g.LoadingRow += (s, e) => e.Row.Bind(Layoutable.HeightProperty, new Binding("RowH"));
            g.Styles.Add(new Avalonia.Styling.Style(x => Avalonia.Styling.Selectors.OfType<DataGridCell>(x))
                { Setters = { new Avalonia.Styling.Setter(ContentControl.VerticalContentAlignmentProperty, VerticalAlignment.Center) } });
            foreach (var cls in new[] { "typedbox", "pick" })
                g.Styles.Add(new Avalonia.Styling.Style(x => Avalonia.Styling.Selectors.Class(Avalonia.Styling.Selectors.OfType<Border>(x), cls))
                    { Setters = { new Avalonia.Styling.Setter(Layoutable.HeightProperty, 28.0) } });
        }

        /// <summary>Output sockets: L, plus R under it on a stereo mix. Fixed 22px badge column keeps mono and stereo dropdowns uniformly aligned on both sides.</summary>
        Control OutSocketsCell()
        {
            Func<string, int, Control> leg = (tag, i) =>
            {
                var pc = new PickCell(i == 0 ? "OutLText" : "OutRText", o => SocketItems(SockItem.Out, false), (o, it) => PickOut((OutRow)o, i, (SockItem)it.Value), placeholder: "not patched");
                pc.HorizontalAlignment = HorizontalAlignment.Stretch;
                pc.Margin = new Thickness(0, 4, 4, 4);
                var t = new TextBlock { Text = tag, Foreground = Ui.Lavender, FontWeight = FontWeight.SemiBold, FontSize = 11.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                t.Bind(Visual.IsVisibleProperty, new Binding("Stereo"));
                var g = new Grid { ColumnDefinitions = new ColumnDefinitions("22,*") };
                Grid.SetColumn(pc, 1);
                g.Children.Add(t); g.Children.Add(pc);
                return g;
            };
            var r = leg("R", 1);
            r.Bind(Visual.IsVisibleProperty, new Binding("Stereo"));
            return new StackPanel { Children = { leg("L", 0), r } };
        }

        void StereoOutToggled(OutRow row)
        {
            Dispatcher.UIThread.Post(() =>
            {
                int i = _outputs.IndexOf(row.R);
                if (i < 0) return;
                if (row.R.Stereo) MergeOut(i); else SplitOut(i);
            });
        }

        static bool OutPair(OutputRow a, OutputRow b)
        {
            return StereoPairs.IsPair(a.Name, b.Name) || a.Name.Trim().Length > 0 && string.Equals(a.Name.Trim(), b.Name.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        void MergeOut(int i)
        {
            var me = _outputs[i];
            var prev = i > 0 ? _outputs[i - 1] : null;
            var next = i + 1 < _outputs.Count ? _outputs[i + 1] : null;
            OutputRow left, right;
            if (prev != null && !prev.Stereo && StereoPairs.IsPair(prev.Name, me.Name)) { left = prev; right = me; }
            else if (next != null && !next.Stereo && OutPair(me, next)) { left = me; right = next; }
            else
            {
                _outPairs[me] = null;
                RefreshOutputs(); BuildPatch(); UpdateSummary();
                Status("Aux " + me.Mix + " " + me.Name + " is now stereo: pick its R socket. No L / R mix next to it to join.");
                return;
            }
            var snap = SnapshotMix();
            var l = left.Sockets.Count > 0 ? left.Sockets[0] : ""; var r = right.Sockets.Count > 0 ? right.Sockets[0] : "";
            left.Sockets = l.Length > 0 || r.Length > 0 ? new List<string> { l, r } : new List<string>();
            left.BoxOuts.AddRange(right.BoxOuts); left.BoxOuts.Sort();
            left.NameR = right.Name;
            left.StereoOverride = true;
            _outPairs[left] = right;
            var before = _outputs.ToList();
            _outputs.Remove(right);
            RemapMatrixMixes(before);
            foreach (var x in _outputs) if (x.Mix > right.Mix) x.Mix--;
            var gone = _outRows.FirstOrDefault(x => x.R == right);
            if (gone != null) _outRows.Remove(gone);   // in place: the list keeps its scroll position
            RefreshOutputs();
            var lv = _outRows.FirstOrDefault(x => x.R == left);
            if (lv != null) _gOut.SelectedItem = lv;
            BuildMixFromSnapshot(snap, false); BuildPatch(); UpdateSummary();
            Status(left.Name + " + " + right.Name + " are now one stereo mix: Aux " + left.Mix + ". Mixes after it moved up one.");
        }

        void SplitOut(int i)
        {
            var left = _outputs[i];
            OutputRow right;
            bool known = _outPairs.TryGetValue(left, out right);
            _outPairs.Remove(left);
            if (known && right == null) { RefreshOutputs(); BuildPatch(); UpdateSummary(); Status("Aux " + left.Mix + " " + left.Name + " is mono again."); return; }
            if (right == null) right = new OutputRow();
            if (left.NameR.Length == 0 && right.Name.Length == 0 && left.Name.Trim().Length > 0)
            {
                // no R name anywhere: "Drums" splits into "Drums L" / "Drums R", so ST joins them again
                var stem = left.Name.Trim(); left.Name = stem + " L"; right.Name = stem + " R";
            }
            else right.Name = left.NameR.Length > 0 ? left.NameR : right.Name.Length > 0 ? right.Name : left.Name + " R";
            right.Sockets = left.Sockets.Count > 1 && left.Sockets[1].Length > 0 ? new List<string> { left.Sockets[1] } : new List<string>();
            right.BoxOuts = left.BoxOuts.Skip(1).ToList();
            right.StereoOverride = false;
            left.Sockets = left.Sockets.Take(1).Where(s => s.Length > 0).ToList();
            left.BoxOuts = left.BoxOuts.Take(1).ToList();
            left.NameR = "";
            left.StereoOverride = false;
            foreach (var x in _outputs) if (x.Mix > left.Mix) x.Mix++;
            right.Mix = left.Mix + 1;

            var snap = SnapshotMix();
            foreach (var inp in _inputs)
            {
                string val;
                if (snap.TryGetValue(Tuple.Create(inp, left), out val)) snap[Tuple.Create(inp, right)] = val;
            }
            var before = _outputs.ToList();
            _outputs.Insert(i + 1, right);
            RemapMatrixMixes(before);
            var nv = new OutRow(right) { Kind = KindOf(right) }; nv.Edited += OutputEdited;
            var lv = _outRows.FirstOrDefault(x => x.R == left);
            _outRows.Insert(lv == null ? _outRows.Count : _outRows.IndexOf(lv) + 1, nv);
            RefreshOutputs();
            if (lv != null) _gOut.SelectedItem = lv;
            BuildMixFromSnapshot(snap, false); BuildPatch(); UpdateSummary();
            Status("Split back into Aux " + left.Mix + " " + left.Name + " and Aux " + right.Mix + " " + right.Name + ".");
        }
    }
}
