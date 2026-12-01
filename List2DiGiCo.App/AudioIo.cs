using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;

namespace List2DiGiCo.App
{
    /// <summary>What one rack in the template is used as: a name, a stagebox type, and how many sockets of each kind are in use.</summary>
    public class RackSetup
    {
        public string Rack = "";                 // "0" = local, "1".. = port racks (the prefix of the socket names)
        public string Label = "";                // shown instead of "Rack n"
        public string Box = "";                  // stagebox type name (stageboxes.txt), "" = as in the template
        public bool Used = true;
        public Dictionary<string, int> Counts = new Dictionary<string, int>();   // "in:Mic" / "out:Line out" -> sockets in use

        public RackSetup Copy() { return new RackSetup { Rack = Rack, Label = Label, Box = Box, Used = Used, Counts = new Dictionary<string, int>(Counts) }; }
    }

    /// <summary>Socket name parts: "1:Mic 12" -> rack "1", kind "Mic", number 12.</summary>
    static class SockName
    {
        static readonly Regex Rx = new Regex(@"^(\d+):(.*?)\s*(\d+)\s*$");
        public static bool Split(string name, out string rack, out string kind, out int n)
        {
            rack = kind = ""; n = 0;
            var m = Rx.Match(name ?? "");
            if (!m.Success) return false;
            rack = m.Groups[1].Value; kind = m.Groups[2].Value.Trim(); n = int.Parse(m.Groups[3].Value);
            return true;
        }
    }

    /// <summary>Stagebox setup, laid out like Quantum3's Audio I/O window: one row per rack of the template.</summary>
    public class AudioIoDialog : Dialog
    {
        public List<RackSetup> Result { get; private set; }
        readonly List<RackSetup> _racks;
        readonly Dictionary<string, int> _max;            // "rack|in:Mic" -> sockets in the template
        readonly Library _lib;
        readonly StackPanel _list = new StackPanel { Spacing = 10 };

        public AudioIoDialog(List<SocketInfo> ins, List<SocketInfo> outs, List<RackSetup> current, Library lib, Action editTypes) : base("Audio I/O: stageboxes", 980, 640)
        {
            _lib = lib;
            Background = Ui.Bg;
            _max = new Dictionary<string, int>();
            var order = new List<string>();
            foreach (var s in ins.Select(x => new { x.Name, Out = false }).Concat(outs.Select(x => new { x.Name, Out = true })))
            {
                string rack, kind; int n;
                if (!SockName.Split(s.Name, out rack, out kind, out n)) continue;
                var key = rack + "|" + (s.Out ? "out:" : "in:") + kind;
                int m; _max.TryGetValue(key, out m); _max[key] = Math.Max(m, n);
                if (!order.Contains(rack)) order.Add(rack);
            }
            order = order.OrderBy(r => r == "0" ? 999 : int.Parse(r)).ToList();
            _racks = order.Select(r =>
            {
                var c = (current ?? new List<RackSetup>()).FirstOrDefault(x => x.Rack == r);
                c = c != null ? c.Copy() : new RackSetup { Rack = r };
                foreach (var k in _max.Keys.Where(k => k.StartsWith(r + "|")))
                {
                    var kind = k.Substring(r.Length + 1);
                    if (!c.Counts.ContainsKey(kind)) c.Counts[kind] = _max[k];
                    c.Counts[kind] = Math.Min(c.Counts[kind], _max[k]);
                }
                return c;
            }).ToList();

            foreach (var r in _racks) _list.Children.Add(RackRow(r));

            var intro = new TextBlock
            {
                Text = "List2DiGiCo patches only to the racks and sockets switched on here, and shows each rack by its name. " +
                       "The racks come from the template session (Local and port racks 1–3 in the built-in one). " +
                       "Pick a stagebox you built (Start, Build, Stageboxes) and the showfile gets its cards and socket names; the console shows them in Setup → Audio I/O.",
                TextWrapping = TextWrapping.Wrap, Foreground = Ui.Dim, FontSize = 12.5, Margin = new Thickness(0, 0, 0, 6)
            };
            // the inset is a margin on the content (a ScrollViewer padding still let the intro run past the right edge)
            var inner = Ui.Col(12, intro, _list); inner.Margin = new Thickness(22, 18);
            var body = new ScrollViewer { Content = inner, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            var types = Ui.Key("Edit stagebox types…", editTypes, "stageboxes.txt: name | inputs | outputs");
            var foot = Footer(types, new Border { Width = 200 }, Ui.Key("Cancel", () => Close(false)), Ui.Key("Apply", () => { Result = _racks; Close(true); }, null, "lav"));
            Content = Ui.Dock(null, body, foot);
        }

        Control RackRow(RackSetup r)
        {
            var used = Ui.Toggle("In use", "green");
            used.IsChecked = r.Used; used.Width = 84;
            var chip = new Border { Background = (IBrush)Application.Current.FindResource("LavGrad"), CornerRadius = new CornerRadius(9), Width = 74, Height = 36, VerticalAlignment = VerticalAlignment.Bottom,
                Child = new TextBlock { Text = r.Rack == "0" ? "Local" : "Port " + r.Rack, Foreground = Ui.Navy, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            var name = new TextBox { Text = r.Label, Watermark = r.Rack == "0" ? "Local" : "Rack " + r.Rack, Width = 170, Height = 36, VerticalContentAlignment = VerticalAlignment.Center };
            name.PropertyChanged += (s, e) => { if (e.Property == TextBox.TextProperty) r.Label = (name.Text ?? "").Trim(); };
            var boxes = new List<string> { "As in the template" };
            boxes.AddRange(_lib.Boxes.Select(b => b.ToString()));
            var box = new ComboBox { ItemsSource = boxes, Width = 250, Height = 36, VerticalContentAlignment = VerticalAlignment.Center, SelectedIndex = Math.Max(0, _lib.Boxes.FindIndex(b => b.Name == r.Box) + 1) };

            var counts = new WrapPanel();
            var spins = new Dictionary<string, NumericUpDown>();
            foreach (var kind in r.Counts.Keys.OrderBy(k => k.StartsWith("out:")).ToList())
            {
                int max = _max[r.Rack + "|" + kind];
                var nud = new NumericUpDown { Minimum = 0, Maximum = max, Value = r.Counts[kind], Increment = 1, FormatString = "0", Width = 112, Height = 36 };
                string k = kind;
                nud.ValueChanged += (s, e) => r.Counts[k] = (int)(nud.Value ?? 0);
                spins[kind] = nud;
                var lbl = new TextBlock { Text = (kind.StartsWith("in:") ? "▸ " : "◂ ") + kind.Substring(kind.IndexOf(':') + 1) + "  (of " + max + ")", FontSize = 12, Foreground = kind.StartsWith("in:") ? Ui.Cyan : Ui.Amber };
                var cell = Ui.Col(3, lbl, nud);
                cell.Margin = new Thickness(0, 0, 14, 6);
                counts.Children.Add(cell);
            }
            var builtInfo = new TextBlock { FontSize = 12.5, Foreground = Ui.Ink, TextWrapping = TextWrapping.Wrap };
            Action showBuilt = () =>
            {
                var bt = box.SelectedIndex <= 0 ? null : _lib.Boxes[box.SelectedIndex - 1];
                bool built = bt != null && bt.Kinds != null;
                counts.IsVisible = !built; builtInfo.IsVisible = built;
                if (built)
                    builtInfo.Text = "Cards from the built stagebox. In: " + string.Join(", ", bt.Kinds.Where(k => k.Key.StartsWith("in:")).Select(k => k.Key.Substring(3) + " 1–" + k.Value)) +
                                     ".   Out: " + string.Join(", ", bt.Kinds.Where(k => k.Key.StartsWith("out:")).Select(k => k.Key.Substring(4) + " 1–" + k.Value)) + ".";
            };
            box.SelectionChanged += (s, e) =>
            {
                r.Box = box.SelectedIndex <= 0 ? "" : _lib.Boxes[box.SelectedIndex - 1].Name;
                showBuilt();
                if (box.SelectedIndex <= 0) return;
                var t = _lib.Boxes[box.SelectedIndex - 1];
                if (t.Kinds != null)
                {
                    // a built stagebox knows its sockets per kind
                    foreach (var k in spins.Keys) { int c; t.Kinds.TryGetValue(k, out c); spins[k].Value = Math.Min(c, (int)spins[k].Maximum); }
                    return;
                }
                // the box's analog I/O goes to the rack's first input and first output kind
                var fi = spins.Keys.FirstOrDefault(k => k.StartsWith("in:")); var fo = spins.Keys.FirstOrDefault(k => k.StartsWith("out:"));
                if (fi != null) spins[fi].Value = Math.Min(t.Inputs, (int)spins[fi].Maximum);
                if (fo != null) spins[fo].Value = Math.Min(t.Outputs, (int)spins[fo].Maximum);
            };
            Action applyUsed = () =>
            {
                counts.IsEnabled = box.IsEnabled = name.IsEnabled = r.Used;
                counts.Opacity = builtInfo.Opacity = box.Opacity = name.Opacity = r.Used ? 1 : 0.4;
            };
            used.IsCheckedChanged += (s, e) => { r.Used = used.IsChecked == true; applyUsed(); };
            applyUsed();

            var top = Ui.Row(12, chip, Ui.Col(4, Ui.Text("Name", "label"), name), Ui.Col(4, Ui.Text("Stagebox type", "label"), box), used);
            used.VerticalAlignment = VerticalAlignment.Bottom;
            showBuilt();
            var card = Ui.Card(Ui.Col(12, top, counts, builtInfo), 14);
            card.Background = Ui.CardBg;
            return card;
        }
    }

    public partial class MainWindow
    {
        List<RackSetup> _racks = new List<RackSetup>();

        /// <summary>Applies the rack setup to the template's socket lists: hidden racks / sockets drop out, racks show by name.</summary>
        void ApplyRacks()
        {
            SockItem.RackNames = _racks.Where(r => r.Label.Length > 0).ToDictionary(r => r.Rack, r => r.Label);
            Func<SocketInfo, bool, bool> keep = (s, isOut) =>
            {
                string rack, kind; int n;
                if (!SockName.Split(s.Name, out rack, out kind, out n)) return true;
                var r = _racks.FirstOrDefault(x => x.Rack == rack);
                if (r == null) return true;
                if (!r.Used) return false;
                // a built stagebox decides which sockets exist; sockets past its cards keep old names and drop out here
                var built = _lib == null ? null : _lib.Boxes.FirstOrDefault(b => b.Kinds != null && b.Name == r.Box);
                int k;
                if (built != null) return built.Kinds.TryGetValue((isOut ? "out:" : "in:") + kind, out k) && n <= k;
                int c;
                return !r.Counts.TryGetValue((isOut ? "out:" : "in:") + kind, out c) || n <= c;
            };
            _inSock = _inSock.Where(s => keep(s, false)).ToList();
            _outSock = _outSock.Where(s => keep(s, true)).ToList();
            SockItem.In = SockItem.From(_inSock);
            SockItem.Out = SockItem.From(_outSock);
        }

        async void EditAudioIo()
        {
            List<SocketInfo> ins, outs;
            try { var s = Q3Session.Load(_templatePath); ins = s.Sockets(false); outs = s.Sockets(true); }
            catch (Exception ex) { await Error(ex); return; }
            var d = new AudioIoDialog(ins, outs, _racks, _lib, () => OpenConfig());
            if (!await d.ShowDialog<bool>(this) || d.Result == null) return;
            _racks = d.Result;
            TemplateChanged();
            var on = _racks.Where(r => r.Used).Select(r => r.Label.Length > 0 ? r.Label : r.Rack == "0" ? "Local" : "Rack " + r.Rack);
            Status("Stageboxes: " + string.Join(", ", on) + ". Socket lists and auto patch use only these.");
        }
    }
}
