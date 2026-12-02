using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using Avalonia.Media;

namespace List2DiGiCo.App
{
    /// <summary>Socket choice: raw session name (stored) + readable label.</summary>
    public class SockItem
    {
        public string Name { get; set; }
        public string Text { get; set; }
        public override string ToString() { return Text; }

        public static readonly SockItem None = new SockItem { Name = "", Text = "not patched" };
        public static List<SockItem> In = new List<SockItem> { None }, Out = new List<SockItem> { None };

        public static List<SockItem> From(List<SocketInfo> l)
        {
            var r = new List<SockItem> { None };
            r.AddRange(l.Select(x => new SockItem { Name = x.Name, Text = Label(x.Name) }));
            return r;
        }

        /// <summary>Rack names from the Audio I/O setup ("1" -> "Stage L").</summary>
        public static Dictionary<string, string> RackNames = new Dictionary<string, string>();

        /// <summary>"1:Mic 6" -> "Stage L · Mic 6" when rack 1 has a name, else "Rack 1 · Mic 6".</summary>
        public static string Label(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            int c = name.IndexOf(':');
            string n;
            if (c > 0 && RackNames.TryGetValue(name.Substring(0, c), out n)) return n + " · " + name.Substring(c + 1);
            return SocketInfo.Display(name);
        }

        public static SockItem Find(List<SockItem> l, string name)
        {
            return l.FirstOrDefault(x => x.Name == (name ?? "")) ?? None;
        }
    }

    public abstract class Notifier : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        protected void On(string p) { var h = PropertyChanged; if (h != null) h(this, new PropertyChangedEventArgs(p)); }
        /// <summary>Every bound property changed (after an edit elsewhere, e.g. the channel strip).</summary>
        public void Refresh() { On(""); }
    }

    static class Num
    {
        public static string Fmt(double v) { return v.ToString("0.#", CultureInfo.InvariantCulture); }
        /// <summary>A typed send level meaning off: empty, "off", "-", "-inf", "-∞", "mute" (the last three used to be ignored silently).</summary>
        public static bool IsOff(string s)
        {
            var t = (s ?? "").Trim().ToLowerInvariant().Replace((char)0x2212, '-');
            return t.Length == 0 || t == "off" || t == "-" || t == "-inf" || t == "-∞" || t == "∞" || t == "mute";
        }
        public static bool Parse(string s, out double v)
        {
            // "NaN" / "Infinity" parse as doubles but slip through Math.Min/Max clamps: not numbers here
            // "-3 dB", "80Hz" and a pasted typographic minus / dash ("−6") mean the number: without this a typed send silently became "off"
            var t = (s ?? "").Trim().Replace((char)0x2212, '-').Replace((char)0x2013, '-').Replace(',', '.');
            t = System.Text.RegularExpressions.Regex.Replace(t, @"\s*(db|hz)\s*$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !double.IsNaN(v) && !double.IsInfinity(v);
        }
    }

    /// <summary>One input channel; edits go straight into the core InputRow.</summary>
    public class InRow : Notifier
    {
        public readonly InputRow R;
        public event Action<InRow, string> Edited;


        void Changed(string p) { On(p); var h = Edited; if (h != null) h(this, p); }

        public int Ch { get { return R.Ch; } set { if (R.Ch != value) { R.Ch = value; Changed("Ch"); On("ChText"); } } }
        public string Name { get { return R.Name; } set { if (R.Name != value) { R.Name = value ?? ""; Changed("Name"); } } }
        public string Mic { get { return R.Mic; } set { if (R.Mic != value) { R.Mic = value ?? ""; Changed("Mic"); } } }
        public bool Phantom { get { return R.Phantom; } set { if (R.Phantom != value) { R.Phantom = value; Changed("Phantom"); } } }
        public string Role { get { return R.Role; } set { if (R.Role != value) { R.Role = value ?? ""; Changed("Role"); On("RoleBrush"); } } }
        public string Notes { get { return R.Notes; } set { if (R.Notes != value) { R.Notes = value ?? ""; Changed("Notes"); } } }
        public string Check { get { return R.Check; } }
        public string Eq { get { return R.Eq; } }
        public IBrush RoleBrush { get { return new SolidColorBrush(Ui.RoleColor(R.Role)); } }

        public string Gain
        {
            get { return Num.Fmt(R.Gain); }
            set { double v; if (Num.Parse(value, out v)) { v = Math.Max(-20, Math.Min(60, v)); if (v != R.Gain) { R.Gain = v; Changed("Gain"); } } }
        }

        public string Hpf
        {
            get { return R.Hpf > 0 ? Num.Fmt(R.Hpf) : "off"; }
            set
            {
                double v; var s = (value ?? "").Trim();
                if (s.Length == 0 || s.Equals("off", StringComparison.OrdinalIgnoreCase)) v = 0;
                else if (!Num.Parse(s, out v)) return;
                v = v <= 0 ? 0 : Math.Max(20, Math.Min(1000, v));
                if (v != R.Hpf) { R.Hpf = v; Changed("Hpf"); }
            }
        }

        /// <summary>The row is selected in the grid (UI only, drives the tick box).</summary>
        public bool Picked { get { return _picked; } set { if (_picked != value) { _picked = value; On("Picked"); } } }
        bool _picked;

        /// <summary>Patch sheet warning (e.g. duplicate socket), computed by MainWindow.BuildPatch.</summary>
        public string PatchWarn { get { return _patchWarn; } set { var v = value ?? ""; if (_patchWarn != v) { _patchWarn = v; On("PatchWarn"); } } }
        string _patchWarn = "";

        public InRow(InputRow r) { R = r; }

        /// <summary>Channel chip text.</summary>
        public string ChText { get { return R.Ch.ToString("00"); } }

        /// <summary>A stereo channel is one row, twice as tall: L and R lines in Name and Input.</summary>
        public double RowH { get { return R.Stereo ? 78 : 40; } }

        /// <summary>The R line's name ("Guit R"). The console gets one name per channel (see InputRow.ConsoleName).</summary>
        public string NameR { get { return R.NameR; } set { if (R.NameR != value) { R.NameR = value ?? ""; Changed("NameR"); } } }

        public SockItem Socket
        {
            get { return SockItem.Find(SockItem.In, R.Socket); }
            set { var n = value == null ? "" : value.Name; if (n != R.Socket) { R.Socket = n; Changed("Socket"); On("SocketText"); On("SocketRText"); On("RightText"); } }
        }

        public string SocketText { get { return R.Socket.Length == 0 ? "" : SockItem.Label(R.Socket); } }

        /// <summary>R input: always the one after L (Quantum3 stores only L). Picking R moves L to the input before it.</summary>
        public SockItem SocketR
        {
            get { return SockItem.Find(SockItem.In, SocketInfo.RightOf(R.Socket)); }
            set
            {
                if (value == null || value.Name.Length == 0) return;
                var m = System.Text.RegularExpressions.Regex.Match(value.Name, @"^(.*?)(\d+)\s*$");
                int k = m.Success ? int.Parse(m.Groups[2].Value) - 1 : 0;
                if (k < 1) return;
                Socket = new SockItem { Name = m.Groups[1].Value + k };
            }
        }

        public string SocketRText { get { var n = SocketInfo.RightOf(R.Socket); return n.Length == 0 ? "" : SockItem.Label(n); } }

        /// <summary>Stereo input channel: two processing paths; R gets the same gain / 48V.</summary>
        public bool Stereo { get { return R.Stereo; } set { if (R.Stereo != value) { R.Stereo = value; Changed("Stereo"); On("RightText"); On("RowH"); } } }

        /// <summary>R of a stereo channel: always the input after L (Quantum3 stores only L).</summary>
        public string RightText
        {
            get
            {
                var n = SocketInfo.RightOf(R.Socket);
                string r = n.Length == 0 ? "the input after L" : SockItem.In.Any(x => x.Name == n) ? SockItem.Label(n) : "none (no input after L)";
                return R.Stereo ? "Stereo channel. R: " + r + ", with the same gain / 48V. Click to split it back into two channels."
                    : "Join this channel and the next one into one stereo channel (an \"X R\" row joins its \"X L\" above). R: " + r + ".";
            }
        }
    }

    public class OutRow : Notifier
    {
        public readonly OutputRow R;
        public event Action<OutRow, string> Edited;
        public OutRow(OutputRow r) { R = r; }
        void Changed(string p) { On(p); var h = Edited; if (h != null) h(this, p); }

        public int Aux { get { return R.Mix; } }
        public string Name { get { return R.Name; } set { if (R.Name != value) { R.Name = value ?? ""; Changed("Name"); } } }
        public bool Stereo { get { return R.Stereo; } set { if (R.Stereo != value) { R.StereoOverride = value; Changed("Stereo"); On("RowH"); } } }
        /// <summary>A stereo mix is one row, twice as tall: L and R lines for name and socket.</summary>
        public double RowH { get { return R.Stereo ? 78 : 40; } }
        public string NameR { get { return R.NameR; } set { if (R.NameR != value) { R.NameR = value ?? ""; Changed("NameR"); } } }
        public string Notes { get { return R.Notes; } set { if (R.Notes != value) { R.Notes = value ?? ""; Changed("Notes"); } } }
        public string PatchWarn { get { return _patchWarn; } set { var v = value ?? ""; if (_patchWarn != v) { _patchWarn = v; On("PatchWarn"); } } }
        string _patchWarn = "";
        string _kind = "";
        public string Kind { get { return _kind; } set { _kind = value; On("Kind"); } }

        public string Outs
        {
            get { return string.Join(", ", R.BoxOuts); }
            set
            {
                R.BoxOuts = ListParser.BoxOuts(value); Changed("Outs");   // "13-14" as in the list import (it used to come out empty)
            }
        }

        SockItem Get(int i) { return SockItem.Find(SockItem.Out, R.Sockets.Count > i ? R.Sockets[i] : ""); }
        void Put(int i, SockItem v)
        {
            var n = v == null ? "" : v.Name;
            while (R.Sockets.Count <= i) R.Sockets.Add("");
            if (R.Sockets[i] == n) return;
            R.Sockets[i] = n;
            while (R.Sockets.Count > 0 && R.Sockets[R.Sockets.Count - 1] == "") R.Sockets.RemoveAt(R.Sockets.Count - 1);
            Changed(i == 0 ? "OutL" : "OutR");
            On(i == 0 ? "OutLText" : "OutRText");
        }
        public string OutLText { get { var s = Get(0); return s.Name.Length == 0 ? "" : s.Text; } }
        public string OutRText { get { var s = Get(1); return s.Name.Length == 0 ? "" : s.Text; } }
        public SockItem OutL { get { return Get(0); } set { Put(0, value); } }
        public SockItem OutR { get { return Get(1); } set { Put(1, value); } }
    }

    /// <summary>One input's sends; columns bind to the indexer ("[0]", "[1]"…).</summary>
    public class MixRow : Notifier
    {
        readonly string[] _cells;
        public MixRow(int ch, string name, IBrush role, string[] cells) { Ch = ch; Name = name; RoleBrush = role; _cells = cells; }
        public int Ch { get; private set; }
        public string Name { get; private set; }
        public IBrush RoleBrush { get; private set; }
        public int Count { get { return _cells.Length; } }

        public string this[int i]
        {
            get { return i >= 0 && i < _cells.Length ? _cells[i] : ""; }
            set
            {
                if (i < 0 || i >= _cells.Length || _cells[i] == value) return;
                _cells[i] = value;
                On("Item[]");
            }
        }
    }

    public class PatchRow
    {
        public string Signal { get; set; }
        public string Socket { get; set; }
        public string Gain { get; set; }
        public bool Phantom { get; set; }
        public bool Output { get; set; }
        public string Note { get; set; }
    }
}
