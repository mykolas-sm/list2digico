using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace List2DiGiCo.App
{
    /// <summary>ST on the Inputs page: a channel and the one after it (or an "X R" row and its "X L" above) become one stereo channel (one row, L and R lines for name and input),
    /// and come apart again when ST is switched off.</summary>
    public partial class MainWindow
    {
        /// <summary>Joined channel -> the R row it absorbed (null = it had no partner and was just made stereo).</summary>
        readonly Dictionary<InputRow, InputRow> _pairs = new Dictionary<InputRow, InputRow>();

        /// <summary>Input cell: L input, plus the R input under it on a stereo channel.</summary>
        Control InputCell()
        {
            var l = new PickCell("SocketText", o => SocketItems(SockItem.In, true), (o, it) => ((InRow)o).Socket = (SockItem)it.Value, placeholder: "not patched");
            var r = new PickCell("SocketRText", o => SocketItems(SockItem.In, true), (o, it) => ((InRow)o).SocketR = (SockItem)it.Value, placeholder: "no input after L");
            r.Bind(Visual.IsVisibleProperty, new Avalonia.Data.Binding("Stereo"));
            ToolTip.SetTip(r, "R is always the input after L, as on the console. Picking R moves L to the input before it.");
            return new StackPanel { Children = { l, r } };
        }

        void SelectChannel(InputRow r)
        {
            var v = _inRows.FirstOrDefault(x => x.R == r);
            if (v == null) return;
            _gIn.SelectedItem = v; _gIn.ScrollIntoView(v, null);
        }

        void StereoToggled(InRow row)
        {
            // runs after the toggle's own event: the rows are rebuilt here
            Dispatcher.UIThread.Post(() =>
            {
                int i = _inputs.IndexOf(row.R);
                if (i < 0) return;
                if (row.R.Stereo) MergePair(i); else SplitPair(i);
            });
        }

        void MergePair(int i)
        {
            var me = _inputs[i];
            var prev = i > 0 ? _inputs[i - 1] : null;
            var next = i + 1 < _inputs.Count ? _inputs[i + 1] : null;
            InputRow left, right;
            // an "X R" row right after its "X L" joins the row above (the automatic L / R pairing); otherwise ST joins the next
            // channel, whatever the names: ST on Ch 1 makes Ch 1 + Ch 2 one stereo channel
            if (prev != null && !prev.Stereo && StereoPairs.IsPair(prev.Name, me.Name)) { left = prev; right = me; }
            else if (next != null && !next.Stereo) { left = me; right = next; }
            else
            {
                // last channel, or the next one is already stereo: the channel just gets an R line on the input after L
                _pairs[me] = null;
                RefreshInputs(); SelectChannel(me); UpdateSummary();
                var rn = SocketInfo.RightOf(me.Socket);
                var by = _inputs.FirstOrDefault(x => x != me && rn.Length > 0 && x.Socket == rn);
                Status("Ch " + me.Ch + " " + me.Name + " is now stereo. R is the input after L" + (rn.Length > 0 ? " (" + SockItem.Label(rn) + ")" : "")
                    + (by != null ? ", which Ch " + by.Ch + " " + by.Name + " also uses." : "."));
                return;
            }

            var snap = SnapshotMix();
            left.NameR = right.Name;   // both names stay; the console gets the shared part (InputRow.ConsoleName)
            left.Stereo = true;
            right.Stereo = false;
            _pairs[left] = right;
            _inputs.Remove(right);
            foreach (var x in _inputs) if (x.Ch > right.Ch) x.Ch--;

            var gone = _inRows.FirstOrDefault(x => x.R == right);
            if (gone != null) _inRows.Remove(gone);   // in place: the list keeps its scroll position
            RefreshInputs();
            SelectChannel(left);
            BuildMixFromSnapshot(snap, false); BuildPatch();
            UpdateSummary();
            var rs = SocketInfo.RightOf(left.Socket);
            var warn = right.Socket.Length > 0 && left.Socket.Length > 0 && right.Socket != rs
                ? " R is the input after L (" + SockItem.Label(rs) + "), not " + SockItem.Label(right.Socket) + "." : "";
            if (StereoPairs.IsReversedPair(left.Name, right.Name))
                warn += " The list has R before L, so the console's left side carries " + left.Name + ": swap the two cables, or swap L and R on the console.";
            Status(left.Name + " + " + right.Name + " are now one stereo channel: Ch " + left.Ch + ". Channels after it moved up one." + warn);
        }

        void SplitPair(int i)
        {
            var left = _inputs[i];
            InputRow right;
            bool known = _pairs.TryGetValue(left, out right);
            _pairs.Remove(left);
            if (known && right == null)
            {
                // it was made stereo on its own: just mono again
                RefreshInputs(); SelectChannel(left); UpdateSummary();
                Status("Ch " + left.Ch + " " + left.Name + " is mono again.");
                return;
            }
            if (right == null)
            {
                // a stereo channel from a file or the list: its R line becomes a mono channel of its own
                right = new InputRow { Mic = left.Mic, Notes = left.Notes, Role = left.Role, Gain = left.Gain, Phantom = left.Phantom, Hpf = left.Hpf, Eq = left.Eq,
                    Socket = SocketInfo.RightOf(left.Socket), Groups = new List<int>(left.Groups) };
            }
            if (left.NameR.Length == 0 && right.Name.Length == 0 && left.Name.Trim().Length > 0)
            {
                var stem = StereoPairs.Stem(left.Name); left.Name = stem + " L"; right.Name = stem + " R";
            }
            else right.Name = left.NameR.Length > 0 ? left.NameR : right.Name.Length > 0 ? right.Name : left.Name + " R";
            left.NameR = "";
            right.Stereo = false;
            foreach (var x in _inputs) if (x.Ch > left.Ch) x.Ch++;
            right.Ch = left.Ch + 1;

            var snap = SnapshotMix();
            // copy the stereo channel's mix sends onto the newly split R channel
            foreach (var o in _outputs)
            {
                string val;
                if (snap.TryGetValue(Tuple.Create(left, o), out val)) snap[Tuple.Create(right, o)] = val;
            }
            _inputs.Insert(i + 1, right);
            var nv = new InRow(right); nv.Edited += InputEdited;
            var lv = _inRows.FirstOrDefault(x => x.R == left);
            _inRows.Insert(lv == null ? _inRows.Count : _inRows.IndexOf(lv) + 1, nv);
            RefreshInputs();
            SelectChannel(left);
            BuildMixFromSnapshot(snap, false); BuildPatch();
            UpdateSummary();
            Status("Split back into Ch " + left.Ch + " " + left.Name + " and Ch " + right.Ch + " " + right.Name + ".");
        }
    }
}
