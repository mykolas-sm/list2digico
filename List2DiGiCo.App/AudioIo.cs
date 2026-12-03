using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;

namespace List2DiGiCo.App
{
    /// <summary>One Audio I/O port of the project (or "0" = the console's local I/O): name, device on a connection, stagebox layout.</summary>
    public class RackSetup
    {
        public string Rack = "";                 // "0" = local, "1".. = port number (the prefix of the socket names)
        public string Label = "";                // the port name on the console; "" = "Rack" + the connection
        public string Device = "";               // Audio I/O device type ("SD Rack", "DMI Dante"...)
        public string Connection = "";           // "MADI 1R", "DMI 1", "Opto 1.11"...
        public string Box = "";                  // built stagebox for an SD Rack; "" = default cards (or the template's, for a template port)
        public bool Used = true;
        public int From;                         // template port it came from; 0 = its own number (older projects), -1 = added
        public Dictionary<string, int> Counts = new Dictionary<string, int>();   // older projects only; no longer used

        public RackSetup Copy() { return new RackSetup { Rack = Rack, Label = Label, Device = Device, Connection = Connection, Box = Box, Used = Used, From = From, Counts = new Dictionary<string, int>(Counts) }; }
        public string Title { get { return Label.Length > 0 ? Label : Rack == "0" ? "Local" : "Rack " + Rack; } }
        public int Port { get { int n; return int.TryParse(Rack, out n) ? n : 0; } }
        /// <summary>The template port whose cards it keeps (0 = none).</summary>
        public int Source { get { return From < 0 ? 0 : From == 0 ? Port : From; } }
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

    /// <summary>Quantum3's Audio I/O, simplified: the console model, the local I/O and any number of ports in any order,
    /// each a device on a MADI, DMI or Optocore connection; an SD Rack takes the cards of a stagebox built in the app.</summary>
    public class AudioIoDialog : Dialog
    {
        public List<RackSetup> Result { get; private set; }
        public bool Pulse { get; private set; }
        public int Rate { get; private set; }   // 48000 / 96000
        readonly List<RackSetup> _racks;
        readonly Dictionary<int, string> _tplDev = new Dictionary<int, string>();
        Library _lib;
        readonly Func<Window, string, Task<Library>> _editBoxes;
        readonly StackPanel _list = new StackPanel { Spacing = 8 };
        readonly TextBlock _problem = new TextBlock { Foreground = Ui.Red, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, IsVisible = false, MaxWidth = 560, VerticalAlignment = VerticalAlignment.Center };
        readonly Button _apply;
        Button _add;
        // column widths, shared by the header and every row so they line up
        static readonly double[] W = { 70, 170, 150, 120, 230, 76, 84, 116 };
        const double Gap = 10, H = 36;

        public AudioIoDialog(Q3Session tpl, List<RackSetup> current, Library lib, Func<Window, string, Task<Library>> editBoxes, bool pulse, int rate)
            : base("Audio I/O", 1210, 780)
        {
            _lib = lib; _editBoxes = editBoxes;
            Pulse = pulse; Rate = rate == 96000 ? 96000 : 48000;
            Background = Ui.Bg;
            int ports = tpl.PortCount;
            for (int p = 1; p <= ports; p++) _tplDev[p] = tpl.PortDeviceName(p) ?? "";
            if (current != null && current.Count > 0) _racks = current.Select(c => c.Copy()).ToList();
            else
            {
                // no setup yet: the template's ports as they are (a new project on the built-in session starts with Local I/O only instead)
                _racks = new List<RackSetup>();
                for (int p = 1; p <= ports; p++)
                {
                    string conn = tpl.PortConnection(p) ?? "", nm = tpl.PortName(p) ?? "";
                    _racks.Add(new RackSetup { Rack = p.ToString(), From = p, Device = _tplDev[p], Connection = conn, Label = nm == Q3Ports.DefaultName(conn) ? "" : nm });
                }
            }
            _racks.RemoveAll(r => r.Rack != "0" && r.Port < 1);
            if (!_racks.Any(r => r.Rack == "0")) _racks.Insert(0, new RackSetup { Rack = "0" });
            _racks.Sort((a, b) => a.Port.CompareTo(b.Port));
            foreach (var r in _racks.Where(r => r.Rack != "0" && r.From == 0)) r.From = r.Port;   // older projects: pin the template port before reordering renumbers it
            foreach (var r in _racks.Where(IsPort)) if (r.Device.Length == 0 && _tplDev.ContainsKey(r.Source)) r.Device = _tplDev[r.Source];

            var std = Ui.Toggle("Quantum 338");
            var pls = Ui.Toggle("Quantum 338 Pulse");
            var consoleInfo = new TextBlock { FontSize = 12.5, Foreground = Ui.Dim, TextWrapping = TextWrapping.Wrap, MaxWidth = 640, VerticalAlignment = VerticalAlignment.Center };
            Action showConsole = () =>
            {
                std.IsChecked = !Pulse; pls.IsChecked = Pulse;
                consoleInfo.Text = Pulse ? "156 input channels and 72 aux/group busses. The console needs the Pulse extension, or it won't load the showfile."
                                         : "128 input channels and 64 aux/group busses. Loads on any Quantum 338.";
            };
            std.Click += (s, e) => { Pulse = false; showConsole(); };
            pls.Click += (s, e) => { Pulse = true; showConsole(); };
            showConsole();
            ToolTip.SetTip(std, "The standard Quantum 338: 128 inputs, 64 aux/group busses");
            ToolTip.SetTip(pls, "Quantum 338 with the Pulse extension: 156 inputs, 72 aux/group busses. Other consoles can't load it");
            var consoleRow = Ui.Row(12, Ui.Row(6, std, pls), consoleInfo);

            var k48 = Ui.Toggle("48 kHz");
            var k96 = Ui.Toggle("96 kHz");
            var rateInfo = new TextBlock { FontSize = 12.5, Foreground = Ui.Dim, TextWrapping = TextWrapping.Wrap, MaxWidth = 640, VerticalAlignment = VerticalAlignment.Center };
            Action showRate = () =>
            {
                k48.IsChecked = Rate == 48000; k96.IsChecked = Rate == 96000;
                rateInfo.Text = Rate == 96000 ? "Each MADI rack takes two MADI ports, in and out on each (MADI 1/2, 3/4, 5/6), so up to three MADI racks. Optocore and DMI are the same as at 48 kHz."
                                              : "Each MADI rack takes one MADI port (in and out); an R pair takes two.";
            };
            k48.Click += (s, e) => { Rate = 48000; showRate(); Rebuild(); };
            k96.Click += (s, e) =>
            {
                Rate = 96000;
                var ps = Ports.ToList();
                var moved = Q3Ports.To96(ps.Select(p => p.Connection).ToList());
                for (int i = 0; i < ps.Count; i++) ps[i].Connection = moved[i];
                showRate(); Rebuild();
            };
            showRate();
            ToolTip.SetTip(k48, "48 kHz session: a MADI link carries 64 channels");
            ToolTip.SetTip(k96, "96 kHz session: a MADI link carries 32 channels, so each MADI rack needs two. Same switch as 48/96 kHz in Session Structure");
            var rateRow = Ui.Row(12, Ui.Row(6, k48, k96), rateInfo);

            var intro = new TextBlock
            {
                Text = "Like Setup → Audio I/O on the console. Add a port for every stagebox or DMI card, in the order you want them on the desk. " +
                       "A rack takes a layout you built on the Build page for its model (SD-Rack, SD-MiNi, SD-Nano, D-Rack…); DMI cards have fixed I/O. Only ports in use are patched.",
                TextWrapping = TextWrapping.Wrap, Foreground = Ui.Dim, FontSize = 12.5, MaxWidth = 1080, HorizontalAlignment = HorizontalAlignment.Left
            };
            Rebuild();
            var inner = Ui.Col(12, Ui.Text("Console", "label"), consoleRow, new Border { Height = 6 }, Ui.Text("Sample rate", "label"), rateRow, new Border { Height = 6 }, Ui.Text("Ports", "label"), intro, _list);
            inner.Margin = new Thickness(22, 18);
            var body = new ScrollViewer { Content = inner, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
            var build = Ui.Key("Build stageboxes…", () => EditBoxes(null), "Opens the stagebox builder: rack models and the card in each slot. A built layout can be picked for any port of the same rack model (SD-Rack, SD-MiNi, SD-Nano, D-Rack…)");
            _apply = Ui.Key("Apply", () => { Renumber(); Result = _racks; Close(true); }, "Use these ports for the project", "lav");
            var foot = Footer(_problem, build, new Border { Width = 40 }, Ui.Key("Cancel", () => Close(false), "Close without changing the ports"), _apply);
            Content = Ui.Dock(null, body, foot);
            Validate();
        }

        static bool IsPort(RackSetup r) { return r.Rack != "0"; }
        IEnumerable<RackSetup> Ports { get { return _racks.Where(IsPort); } }

        /// <summary>The name the console shows: the given one, else "Rack" + the connection ("Rack 3" on MADI 3R).</summary>
        internal static string PortName(RackSetup r) { return r.Label.Length > 0 || !IsPort(r) || r.Connection.Length == 0 ? r.Title : Q3Ports.DefaultName(r.Connection); }

        void Renumber()
        {
            int n = 0;
            foreach (var r in _racks) r.Rack = IsPort(r) ? (++n).ToString() : "0";
        }

        void Rebuild()
        {
            Renumber();
            _list.Children.Clear();
            _list.Children.Add(Header());
            foreach (var r in _racks) _list.Children.Add(RackRow(r));
            _add = Ui.Key("+ Add port", AddPort, "Adds a port after the last one (Quantum3 has up to " + Q3Session.MaxPorts + ")", "lav");
            _add.HorizontalAlignment = HorizontalAlignment.Left; _add.Margin = new Thickness(0, 6, 0, 0);
            _list.Children.Add(_add);
            Validate();
        }

        /// <summary>The first connection the device can use that no other port uses.</summary>
        string FreeConnection(PortDevice d, RackSetup self)
        {
            var taken = new HashSet<string>(Ports.Where(x => x != self).SelectMany(x => Q3Ports.Uses(x.Connection)), StringComparer.OrdinalIgnoreCase);
            return Q3Ports.Connections(Rate).FirstOrDefault(c => Q3Ports.Fits(d, c) && !Q3Ports.Uses(c).Any(taken.Contains));
        }

        void AddPort()
        {
            var d = Q3Ports.Device("SD Rack");
            var r = new RackSetup { From = -1, Device = d.Name };
            r.Connection = FreeConnection(d, r) ?? "MADI 1";
            _racks.Add(r);
            Rebuild();
        }

        void Move(RackSetup r, int by)
        {
            int i = _racks.IndexOf(r), j = i + by;
            if (j < 1 || j >= _racks.Count) return;   // the local I/O stays first
            _racks[i] = _racks[j]; _racks[j] = r;
            Rebuild();
        }

        /// <summary>Opens the stagebox builder; for a port (r) without a built stagebox, one built meanwhile becomes its layout.</summary>
        async void EditBoxes(RackSetup r)
        {
            var before = new HashSet<string>(_lib.Boxes.Where(b => b.Kinds != null).Select(b => b.Name));
            var lib = await _editBoxes(this, r != null && r.Box.Length > 0 ? r.Box : null);
            if (lib == null) return;
            _lib = lib;
            var made = _lib.Boxes.LastOrDefault(b => b.Kinds != null && !before.Contains(b.Name));
            if (r != null && made != null && Q3Ports.Takes(Q3Ports.Device(r.Device), made.Model) && (r.Box.Length == 0 || !_lib.Boxes.Any(b => b.Name == r.Box))) r.Box = made.Name;
            Rebuild();
        }

        /// <summary>Two ports on one connection (or on the two halves of a redundant MADI pair) can't both work.</summary>
        void Validate()
        {
            var who = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var bad = new List<string>();
            foreach (var r in Ports)
            {
                var dev = Q3Ports.Device(r.Device);
                if (dev != null && !Q3Ports.Fits(dev, r.Connection)) bad.Add(PortName(r) + ": a " + dev.Name + " can't use " + r.Connection + ".");
                else if (!Q3Ports.Allowed(r.Connection, Rate) && Q3Ports.Uses(r.Connection).Count > 0) bad.Add(PortName(r) + ": at 96 kHz a MADI rack takes two ports (in and out on each); pick MADI 1/2, 3/4 or 5/6.");
                foreach (var u in Q3Ports.Uses(r.Connection))
                {
                    string other;
                    if (who.TryGetValue(u, out other)) bad.Add(u + " is used by " + other + " and " + PortName(r) + ".");
                    else who[u] = PortName(r);
                }
            }
            _problem.Text = string.Join(" ", bad);
            _problem.IsVisible = bad.Count > 0;
            if (_apply != null) _apply.IsEnabled = bad.Count == 0;
            if (_add != null) _add.IsEnabled = Ports.Count() < Q3Session.MaxPorts;
        }

        static T Sized<T>(T c, int col) where T : Control { c.Width = W[col]; return c; }

        static StackPanel Line(params Control[] cells) { return Ui.Row(Gap, cells); }

        Control Header()
        {
            string[] t = { "", "Name", "Device type", "Connection", "Stagebox layout", "", "", "Order" };
            var row = Line(t.Select((x, i) => (Control)Sized(new TextBlock { Text = x, FontSize = 12, Foreground = Ui.Label }, i)).ToArray());
            row.Margin = new Thickness(15, 4, 15, 0);   // the cards' border + padding
            return row;
        }

        /// <summary>"In: Mic 1–48, Line in 1–8.   Out: Line out 1–16." from sockets per kind.</summary>
        static string Describe(IEnumerable<KeyValuePair<string, int>> kinds)
        {
            Func<string, string> side = pre => string.Join(", ", kinds.Where(k => k.Key.StartsWith(pre) && k.Value > 0).Select(k => k.Key.Substring(pre.Length) + " 1–" + k.Value));
            string i = side("in:"), o = side("out:");
            return "In: " + (i.Length > 0 ? i : "none") + ".   Out: " + (o.Length > 0 ? o : "none") + ".";
        }

        static IEnumerable<KeyValuePair<string, int>> KindsOf(PortDevice d)
        {
            foreach (var o in new[] { false, true })
                foreach (var g in d.Kinds(o).GroupBy(k => k)) yield return new KeyValuePair<string, int>((o ? "out:" : "in:") + g.Key, g.Count());
        }

        bool KeepsTemplateCards(RackSetup r)
        {
            string t;
            return r.Box.Length == 0 && r.Source > 0 && _tplDev.TryGetValue(r.Source, out t) && string.Equals(t, r.Device, StringComparison.OrdinalIgnoreCase);
        }

        string Info(RackSetup r, PortDevice dev, StageboxType built)
        {
            if (!IsPort(r)) return "The console's own sockets: 8 mic/line and 8 AES inputs, 8 line and 8 AES outputs. Always there; switch it off to keep the auto patch away from it.";
            if (dev == null) return r.Device + " keeps its cards and socket names from the template session.";
            if (built != null) return "Cards from the built stagebox \"" + built.Name + "\". " + Describe(built.Kinds);
            if (KeepsTemplateCards(r)) return "Cards and socket names as in the template session (port " + r.Source + ").";
            return (dev.SdCards ? "Quantum3's default SD Rack cards. " : "") + Describe(KindsOf(dev)) + (string.IsNullOrEmpty(dev.About) || dev.SdCards ? "" : "  " + dev.About);
        }

        Control RackRow(RackSetup r)
        {
            bool port = IsPort(r);
            var dev = Q3Ports.Device(r.Device);
            var chip = Sized(new Border { Background = (IBrush)Application.Current.FindResource("LavGrad"), CornerRadius = new CornerRadius(9), Height = H,
                Child = new TextBlock { Text = port ? "Port " + r.Rack : "Local", Foreground = Ui.Navy, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } }, 0);
            ToolTip.SetTip(chip, port ? "Port " + r.Rack + " in Audio I/O. Its sockets are called " + r.Rack + ":Mic 1, " + r.Rack + ":Line out 1…" : "The console's local I/O (sockets 0:…)");
            var name = Sized(new TextBox { Text = r.Label, Watermark = port ? Q3Ports.DefaultName(r.Connection) : "Local I/O", Height = H, VerticalContentAlignment = VerticalAlignment.Center, MaxLength = 31 }, 1);
            ToolTip.SetTip(name, port ? "Port name on the console (Audio I/O) and in this app's socket lists. Empty = Rack + the connection number" : "Name shown for the console's own sockets");
            name.PropertyChanged += (s, e) => { if (e.Property == TextBox.TextProperty) r.Label = (name.Text ?? "").Trim(); };
            var used = Sized(Ui.Toggle("In use", "green"), 6);
            used.IsChecked = r.Used; used.Height = H;
            ToolTip.SetTip(used, "Off: the " + (port ? "port stays in the showfile, but" : "local I/O stays, but") + " nothing is patched to it and its sockets aren't offered in the patch lists");
            var info = new TextBlock { FontSize = 12, Foreground = Ui.Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(W[0] + Gap, 0, 0, 0), MaxWidth = 960, HorizontalAlignment = HorizontalAlignment.Left };
            Control devCell, connCell, layoutCell, editCell, orderCell;
            StageboxType built = null;

            if (port)
            {
                var devices = Q3Ports.Devices.Select(d => d.Name).ToList();
                if (dev == null) devices.Insert(0, r.Device);
                var devBox = Sized(new ComboBox { ItemsSource = devices, Height = H, VerticalContentAlignment = VerticalAlignment.Center, SelectedIndex = Math.Max(0, devices.IndexOf(dev != null ? dev.Name : r.Device)) }, 2);
                ToolTip.SetTip(devBox, "Device Type in Audio I/O: a stagebox (SD Rack, D-Rack, MQ-Rack…) on MADI or Optocore, or a DMI card in the console (Dante, AES, ADC…). Changing it gives the port that device's cards");
                var conns = Q3Ports.Connections(Rate).Where(c => dev == null || Q3Ports.Fits(dev, c)).ToList();
                if (!conns.Contains(r.Connection)) conns.Insert(0, r.Connection);
                var connBox = Sized(new ComboBox { ItemsSource = conns.Select(c => Q3Ports.Label(c, Rate)).ToList(), Height = H, VerticalContentAlignment = VerticalAlignment.Center, SelectedIndex = Math.Max(0, conns.IndexOf(r.Connection)) }, 3);
                ToolTip.SetTip(connBox, "Connection in Audio I/O: a MADI port (R = a pair, uses two ports; at 96 kHz every MADI rack takes a pair), a DMI card slot, or an Optocore loop.ID. Each can be used by one port only");
                devBox.SelectionChanged += (s, e) =>
                {
                    var nd = Q3Ports.Device(devBox.SelectedItem as string);
                    if (nd == null || string.Equals(nd.Name, r.Device, StringComparison.OrdinalIgnoreCase)) return;
                    r.Device = nd.Name;
                    var nb = _lib.Boxes.FirstOrDefault(b => b.Kinds != null && b.Name == r.Box);
                    if (nb != null && !Q3Ports.Takes(nd, nb.Model)) r.Box = "";
                    if (!Q3Ports.Fits(nd, r.Connection)) r.Connection = FreeConnection(nd, r) ?? r.Connection;
                    Rebuild();
                };
                connBox.SelectionChanged += (s, e) =>
                {
                    var c = connBox.SelectedIndex >= 0 && connBox.SelectedIndex < conns.Count ? conns[connBox.SelectedIndex] : null;
                    if (c == null || Q3Ports.Uses(c).Count == 0) return;
                    r.Connection = c;
                    name.Watermark = Q3Ports.DefaultName(c);
                    Validate();
                };
                devCell = devBox; connCell = connBox;

                if (dev != null && !dev.Dmi && dev.Model != null)
                {
                    var boxes = _lib.Boxes.Where(b => b.Kinds != null && (Q3Ports.Takes(dev, b.Model) || b.Name == r.Box)).ToList();
                    built = boxes.FirstOrDefault(b => b.Name == r.Box);
                    var items = new List<string> { KeepsTemplateCards(r) ? "Cards as in the template" : dev.SdCards ? "Default SD Rack cards" : dev.In.Length + dev.Out.Length > 0 ? "Built-in cards" : "No layout (console reads it)" };
                    items.AddRange(boxes.Select(b => b.Name + "   " + b.Inputs + " in / " + b.Outputs + " out"));
                    var box = Sized(new ComboBox { ItemsSource = items, Height = H, VerticalContentAlignment = VerticalAlignment.Center, SelectedIndex = built == null ? 0 : boxes.IndexOf(built) + 1 }, 4);
                    ToolTip.SetTip(box, "Which cards the " + dev.Name + " has: a " + dev.Model + " layout you built on the Build page (its cards and socket names go into the showfile), or the default/template cards");
                    box.SelectionChanged += (s, e) =>
                    {
                        r.Box = box.SelectedIndex <= 0 ? "" : boxes[box.SelectedIndex - 1].Name;
                        var b = boxes.FirstOrDefault(x => x.Name == r.Box);
                        info.Text = Info(r, dev, b);
                    };
                    layoutCell = box;
                    var edit = Sized(Ui.Key("Edit…", () => EditBoxes(r), "Opens the stagebox builder on this layout: change its rack model and cards, or build a new one"), 5);
                    edit.Height = H;
                    editCell = edit;
                }
                else
                {
                    layoutCell = Sized(new TextBlock { Text = dev == null ? "From the template" : "Fixed cards", FontSize = 12.5, Foreground = Ui.Dim, VerticalAlignment = VerticalAlignment.Center }, 4);
                    editCell = Sized(new Border(), 5);
                }
                Func<string, string, Action, bool, Button> small = (t, tip, a, on) =>
                {
                    var b = Ui.Key(t, a, tip, "quiet"); b.Width = 34; b.Height = H; b.Padding = new Thickness(0); b.HorizontalContentAlignment = HorizontalAlignment.Center; b.IsEnabled = on;
                    return b;
                };
                int at = _racks.IndexOf(r);
                orderCell = Sized(Ui.Row(7,
                    small("▲", "Move up: becomes port " + (r.Port - 1), () => Move(r, -1), at > 1),
                    small("▼", "Move down: becomes port " + (r.Port + 1), () => Move(r, 1), at < _racks.Count - 1),
                    small("✕", "Remove this port (the ports after it move up one)", () => { _racks.Remove(r); Rebuild(); }, true)), 7);
            }
            else
            {
                devCell = Sized(new TextBlock { Text = "Local I/O", FontSize = 13, Foreground = Ui.Ink, VerticalAlignment = VerticalAlignment.Center }, 2);
                connCell = Sized(new TextBlock { Text = "Built in", FontSize = 13, Foreground = Ui.Dim, VerticalAlignment = VerticalAlignment.Center }, 3);
                layoutCell = Sized(new Border(), 4); editCell = Sized(new Border(), 5); orderCell = Sized(new Border(), 7);
            }
            info.Text = Info(r, dev, built);
            var top = Line(chip, name, devCell, connCell, layoutCell, editCell, used, orderCell);
            var rows = Ui.Col(8, top, info);

            Action applyUsed = () =>
            {
                foreach (var c in top.Children.Where(c => c != used && c != chip && c != orderCell)) c.Opacity = r.Used ? 1 : 0.4;
                info.Opacity = r.Used ? 1 : 0.4;
            };
            used.IsCheckedChanged += (s, e) => { r.Used = used.IsChecked == true; applyUsed(); };
            applyUsed();

            var card = Ui.Card(rows, 14);
            card.Background = Ui.CardBg;
            card.HorizontalAlignment = HorizontalAlignment.Left;
            return card;
        }
    }

    /// <summary>A window around a view that is normally a page of the start screen (the stagebox builder).</summary>
    public class HostDialog : Dialog
    {
        public HostDialog(string title, double w, double h) : base(title, w, h) { Background = Ui.Bg; }
    }

    public partial class MainWindow
    {
        List<RackSetup> _racks = new List<RackSetup>();

        /// <summary>The Audio I/O choices onto a session: as many ports as set up, in that order, each with its device, connection and name.
        /// An empty list leaves the template's ports as they are.</summary>
        static void ApplyPorts(Q3Session s, IList<RackSetup> racks, StringBuilder log)
        {
            if (racks == null || racks.Count == 0) return;
            var ports = racks.Where(r => r.Rack != "0").ToList();
            var orig = Q3Session.FromBytes((byte[])s.Data.Clone());
            while (s.PortCount > ports.Count && s.RemoveLastPort(log)) { }
            for (int i = 0; i < ports.Count; i++)
            {
                var r = ports[i];
                int n = i + 1, src = r.Source <= orig.PortCount ? r.Source : 0;
                string dev = r.Device.Length > 0 ? r.Device : src > 0 ? orig.PortDeviceName(src) ?? "SD Rack" : "SD Rack";
                if (n > s.PortCount)
                {
                    if (s.AddPort(Q3Ports.Device(dev) != null ? dev : "SD Rack", r.Connection, r.Label, log) == 0) break;
                    if (src > 0) s.CopyPortFrom(orig, src, n);
                }
                else if (src != n)
                {
                    // another port moved here: its cards, or the device's default ones
                    if (src > 0) s.CopyPortFrom(orig, src, n);
                    else s.DefaultPortCards(n, Q3Ports.Device(dev) ?? Q3Ports.Device("SD Rack"));
                }
                s.SetPort(n, Q3Ports.Device(r.Device) != null ? r.Device : null, r.Connection, r.Label, log);
            }
        }

        /// <summary>Applies the rack setup to the template's socket lists: ports not in use drop out, sockets past a built stagebox's cards too.</summary>
        void ApplyRacks()
        {
            SockItem.RackNames = _racks.Where(r => AudioIoDialog.PortName(r) != r.Title || r.Label.Length > 0).ToDictionary(r => r.Rack, r => AudioIoDialog.PortName(r));
            Func<SocketInfo, bool, bool> keep = (s, isOut) =>
            {
                if (string.IsNullOrEmpty(s.Name)) return false;   // a port whose device has no card there
                string rack, kind; int n;
                if (!SockName.Split(s.Name, out rack, out kind, out n)) return true;
                var r = _racks.FirstOrDefault(x => x.Rack == rack);
                if (r == null) return true;
                if (!r.Used) return false;
                var rd = Q3Ports.Device(r.Device.Length > 0 ? r.Device : "SD Rack");
                var built = _lib == null || rd == null || rd.Dmi ? null : _lib.Boxes.FirstOrDefault(b => b.Kinds != null && b.Name == r.Box);
                int k;
                return built == null || (built.Kinds.TryGetValue((isOut ? "out:" : "in:") + kind, out k) && n <= k);
            };
            _inSock = _inSock.Where(s => keep(s, false)).ToList();
            _outSock = _outSock.Where(s => keep(s, true)).ToList();
            SockItem.In = SockItem.From(_inSock);
            SockItem.Out = SockItem.From(_outSock);
        }

        /// <summary>Opens Audio I/O on a template; returns the new setup and console, or null when cancelled.</summary>
        async Task<AudioIoDialog> AskAudioIo(string template, List<RackSetup> racks, bool pulse, int rate)
        {
            Q3Session tpl;
            try { tpl = Q3Session.Load(template); }
            catch (Exception ex) { await Error(ex); return null; }
            if (_lib == null) ReloadLib();
            var d = new AudioIoDialog(tpl, racks, _lib, EditStageboxes, pulse, rate);
            return await d.ShowDialog<bool>(this) && d.Result != null ? d : null;
        }

        Action<Control> _boxesHost;
        Action _boxesClose;

        /// <summary>The stagebox builder in its own window over another one; returns the reloaded library.</summary>
        async Task<Library> EditStageboxes(Window owner, string select)
        {
            var w = new HostDialog("Stageboxes", 1480, 900);
            try { var rl = RackLibrary.Load(_configDir); int i = rl.Racks.FindIndex(x => x.Name == select); if (i >= 0) _rackSel = i; } catch (Exception) { }
            _boxesHost = c => w.Content = new ScrollViewer { Content = c, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
            _boxesClose = () => w.Close(true);
            try
            {
                StartBoxes();
                await w.ShowDialog<bool>(owner);
            }
            finally { _boxesHost = null; _boxesClose = null; }
            ReloadLib();
            return _lib;
        }

        async void EditAudioIo()
        {
            var d = await AskAudioIo(_templatePath, _racks, SessionPlan.Pulse, Rate());
            if (d == null) return;
            _racks = d.Result;
            SessionPlan.Pulse = d.Pulse;
            _rate = d.Rate;
            TemplateChanged();
            UpdateSummary();
            Status(PortsSummary(_racks, d.Pulse) + ", " + d.Rate / 1000 + " kHz. Socket lists and auto patch use only the ports in use.");
        }

        static string PortsSummary(List<RackSetup> racks, bool pulse)
        {
            var on = racks.Where(r => r.Used).Select(r => r.Rack == "0" && r.Label.Length == 0 ? "Local I/O" : AudioIoDialog.PortName(r) + (r.Device.Length > 0 ? " (" + r.Device + (r.Connection.Length > 0 ? ", " + r.Connection : "") + ")" : ""));
            return "Quantum 338" + (pulse ? " Pulse" : "") + ": " + string.Join(", ", on) + (racks.Any(r => r.Rack != "0") ? "" : " only, no ports yet. Add a port for each stagebox or DMI card");
        }
    }
}
