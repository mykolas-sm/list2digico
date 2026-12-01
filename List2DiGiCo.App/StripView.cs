using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace List2DiGiCo.App
{
    /// <summary>Console-style channel strip for one input: mic, socket, gain, 48V, HPF and a graphical 4-band EQ.</summary>
    public class StripView : UserControl
    {
        Library _lib;
        InRow _row;
        bool _binding;
        public event Action Changed, Prev, Next, CopyToRole;

        readonly Border _hdr;
        readonly TextBlock _ch, _role, _check;
        readonly TextBox _name, _notes;
        readonly AutoCompleteBox _mic;
        readonly PickCell _sock;
        List<SockItem> _sockItems = new List<SockItem>();
        readonly ToggleButton _phantom, _hpfIn, _eqIn;
        readonly Knob _gain, _hpf;
        readonly EqView _eq;
        readonly Knob[] _f = new Knob[4], _g = new Knob[4], _q = new Knob[4];
        readonly Panel _body;

        public StripView(Library lib)
        {
            _lib = lib;
            Width = 504;

            // header: ◀  Ch n  [name]  role  ▶
            _ch = new TextBlock { FontSize = 26, FontFamily = Ui.Tight, LetterSpacing = 0.5, FontWeight = FontWeight.ExtraBold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, MinWidth = 64 };
            _name = new TextBox { FontSize = 16, FontWeight = FontWeight.SemiBold, Background = new SolidColorBrush(Color.FromArgb(90, 0, 0, 0)), BorderThickness = new Thickness(0), Foreground = Brushes.White, VerticalContentAlignment = VerticalAlignment.Center, Watermark = "channel name" };
            _name.TextChanged += (s, e) => { if (Can()) { _row.Name = _name.Text; Raise(Changed); } };
            _role = new TextBlock { FontSize = 11.5, LetterSpacing = 1.4, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(Color.FromArgb(220, 255, 255, 255)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0) };
            var prev = Nav("◀", () => Raise(Prev), "Previous channel (Page Up)");
            var next = Nav("▶", () => Raise(Next), "Next channel (Page Down)");
            var hg = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto,Auto"), Margin = new Thickness(8) };
            Place(hg, prev, 0); Place(hg, _ch, 1); Place(hg, _name, 2); Place(hg, _role, 3); Place(hg, next, 4);
            _ch.Margin = new Thickness(10, 0, 8, 0);
            _hdr = new Border { CornerRadius = new CornerRadius(16, 16, 0, 0), Child = hg, Background = new SolidColorBrush(Ui.RoleColor("")) };

            // input section
            _mic = new AutoCompleteBox { ItemsSource = lib.Mics.Select(m => m.Desc).Distinct().ToList(), FilterMode = AutoCompleteFilterMode.ContainsOrdinal, Watermark = "mic or DI", MinimumPrefixLength = 0, Height = 36 };
            _mic.PropertyChanged += (s, e) => { if (e.Property == AutoCompleteBox.TextProperty) MicChanged(false); };
            _mic.LostFocus += (s, e) => MicChanged(true);
            _mic.KeyDown += (s, e) => { if (e.Key == Key.Enter) MicChanged(true); };
            _phantom = Ui.Toggle("48V", "red");
            _phantom.Width = 62;
            ToolTip.SetTip(_phantom, "Phantom power on the socket");
            _phantom.IsCheckedChanged += (s, e) => { if (Can()) { _row.Phantom = _phantom.IsChecked == true; Raise(Changed); } };
            _sock = PickCell.ForValue(() => _row == null || _row.Socket == null || _row.Socket.Name.Length == 0 ? "" : _row.Socket.Text, () => MainWindow.SockPicks(_sockItems),
                it => { if (Can() && it.Value is SockItem) { _row.Socket = (SockItem)it.Value; Raise(Changed); } }, "not patched");
            _sock.HorizontalAlignment = HorizontalAlignment.Stretch;
            // as tall as the 48V and HPF keys on the same line
            _sock.Margin = new Thickness(0); _sock.Height = 36; _sock.CornerRadius = new CornerRadius(9);
            ToolTip.SetTip(_sock, "Rack socket this channel is patched from");
            _gain = new Knob("gain", -20, 60, 30, false, 1) { Ring = Color.Parse("#F2B233"), Format = v => (v > 0 ? "+" : "") + v.ToString("0", CultureInfo.InvariantCulture) + " dB" };
            _gain.ValueChanged += v => { if (Can()) { _row.Gain = Num.Fmt(v); Raise(Changed); } };
            _hpf = new Knob("hpf", 20, 1000, 80, true) { Format = v => v.ToString("0", CultureInfo.InvariantCulture) + " Hz" };
            _hpf.ValueChanged += v => { if (Can()) { _eq.HpfFreq = Math.Round(v); _row.Hpf = Num.Fmt(_eq.HpfFreq); _eq.Hpf = _row.R.Hpf; _binding = true; _hpfIn.IsChecked = true; _binding = false; _eq.InvalidateVisual(); Raise(Changed); } };
            _hpfIn = Ui.Toggle("HPF in");
            _hpfIn.IsCheckedChanged += (s, e) => { if (Can()) { _row.Hpf = _hpfIn.IsChecked == true ? Num.Fmt(_hpf.Value) : "off"; _eq.Hpf = _row.R.Hpf; _eq.InvalidateVisual(); Raise(Changed); } };

            var sockRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 8 };
            Place(sockRow, _phantom, 0); Place(sockRow, _sock, 1);
            var left = Ui.Col(6, Ui.Text("Mic / DI", "label"), _mic, Ui.Text("Socket", "label"), sockRow);
            var inGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), ColumnSpacing = 14 };
            Place(inGrid, left, 0);
            Place(inGrid, Ui.Col(0, _gain), 1);
            var hpfCol = Ui.Col(6, _hpf, _hpfIn);
            _hpfIn.HorizontalAlignment = HorizontalAlignment.Center;
            Place(inGrid, hpfCol, 2);

            // EQ section
            _eqIn = Ui.Toggle("EQ in", "green");
            _eqIn.IsCheckedChanged += (s, e) => { if (Can()) { _eq.Eq.On = _eqIn.IsChecked == true; EqEdited(); } };
            var flat = Ui.Key("Flat", () => { if (_row == null) return; _eq.Eq = new EqState(); EqEdited(); }, "All four bands to 0 dB");
            var deflt = Ui.Key("Role default", RoleDefault, "HPF and EQ from the rules for this source");
            var eqHead = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto,Auto"), ColumnSpacing = 6 };
            Place(eqHead, Ui.Text("Equaliser", "label"), 0); Place(eqHead, _eqIn, 1); Place(eqHead, flat, 2); Place(eqHead, deflt, 3);
            _eq = new EqView { Height = 210 };
            ToolTip.SetTip(_eq, "Drag a point: frequency + gain (Ctrl = frequency only). Wheel: Q. Double-click: flat band. Drag the HPF marker; double-click it to switch it in/out.");
            _eq.Changed += () =>
            {
                if (_row == null) return;
                if (_eq.Hpf != _row.R.Hpf) _row.Hpf = _eq.Hpf > 0 ? Num.Fmt(_eq.Hpf) : "off";
                _binding = true; _hpf.Set(_eq.HpfFreq); _hpfIn.IsChecked = _eq.Hpf > 0; _binding = false;
                EqEdited();
            };

            string[] bandName = { "low", "lo-mid", "hi-mid", "high" };
            var bands = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*,*"), ColumnSpacing = 6 };
            for (int k = 0; k < 4; k++)
            {
                int kk = k;
                _f[k] = new Knob("freq", 20, 20000, EqState.DefaultFreq[k], true) { Ring = Ui.Band[k], Format = v => v >= 1000 ? (v / 1000).ToString("0.0#", CultureInfo.InvariantCulture) + "k" : v.ToString("0", CultureInfo.InvariantCulture) };
                _g[k] = new Knob("gain", -18, 18, 0, false, 0.5) { Ring = Ui.Band[k], Format = v => (v > 0 ? "+" : "") + v.ToString("0.#", CultureInfo.InvariantCulture) };
                _q[k] = new Knob("Q", 0.1, 20, 1, true) { Ring = Ui.Band[k], Format = v => v.ToString("0.0#", CultureInfo.InvariantCulture) };
                _f[k].ValueChanged += v => { if (Can()) { _eq.Eq.Freq[kk] = Math.Round(v); _eq.Selected = kk; EqEdited(); } };
                _g[k].ValueChanged += v => { if (Can()) { _eq.Eq.Gain[kk] = v; _eq.Eq.On = true; _eq.Selected = kk; EqEdited(); } };
                _q[k].ValueChanged += v => { if (Can()) { _eq.Eq.Q[kk] = Math.Round(v * 100) / 100; _eq.Selected = kk; EqEdited(); } };
                var title = new Border
                {
                    Background = new SolidColorBrush(Draw.Alpha(Ui.Band[k], 36)), CornerRadius = new CornerRadius(5), Padding = new Thickness(0, 3),
                    Child = new TextBlock { Text = bandName[k].ToUpperInvariant(), LetterSpacing = 1.2, Foreground = new SolidColorBrush(Ui.Band[k]), FontWeight = FontWeight.SemiBold, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center }
                };
                var pair = Ui.Row(0, _f[k], _g[k]); pair.HorizontalAlignment = HorizontalAlignment.Center;
                _q[k].HorizontalAlignment = HorizontalAlignment.Center;
                var col = Ui.Col(2, title, pair, _q[k]);
                Place(bands, col, k);
            }

            var copy = Ui.Key("Copy HPF + EQ to the same role", () => Raise(CopyToRole), "Every other channel with this role gets this HPF and EQ");
            _notes = new TextBox { Watermark = "notes" };
            _notes.TextChanged += (s, e) => { if (Can()) { _row.Notes = _notes.Text; Raise(Changed); } };
            _check = new TextBlock { Foreground = Ui.Amber, TextWrapping = TextWrapping.Wrap, FontSize = 12 };

            _body = Ui.Col(14,
                Ui.Text("Input", "label"), inGrid,
                new Border { Height = 1, Background = Ui.Line },
                eqHead, _eq, bands,
                new Border { Height = 1, Background = Ui.Line },
                copy, _notes, _check);
            _body.Margin = new Thickness(16, 14, 16, 18);

            var all = Ui.Col(0, _hdr, _body);
            Content = new Border { Background = Ui.Panel, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16), Child = all, ClipToBounds = true };
            KeyDown += (s, e) =>
            {
                if (e.Key == Key.PageUp) { Raise(Prev); e.Handled = true; }
                else if (e.Key == Key.PageDown) { Raise(Next); e.Handled = true; }
            };
            Bind(null);
        }

        static void Place(Grid g, Control c, int col) { Grid.SetColumn(c, col); g.Children.Add(c); }

        static Button Nav(string t, Action a, string tip)
        {
            var b = Ui.Key(t, a, tip);
            b.Background = new SolidColorBrush(Color.FromArgb(70, 0, 0, 0)); b.BorderThickness = new Thickness(0); b.Foreground = Brushes.White;
            b.Width = 36; b.Height = 36; b.FontFamily = Ui.Font; b.Padding = new Thickness(0); b.HorizontalContentAlignment = HorizontalAlignment.Center;
            return b;
        }

        bool Can() { return !_binding && _row != null; }
        void Raise(Action h) { if (h != null) h(); }
        public InRow Row { get { return _row; } }

        public void SetLibrary(Library lib)
        {
            _lib = lib;
            _mic.ItemsSource = lib.Mics.Select(m => m.Desc).Distinct().ToList();
        }

        public void SetSockets(List<SockItem> items)
        {
            _binding = true;
            _sockItems = items ?? new List<SockItem>();
            _binding = false;
            if (_row != null) Bind(_row);
        }

        void MicChanged(bool commit)
        {
            if (!Can()) return;
            var text = _mic.Text ?? "";
            _row.Mic = text;
            var m = _lib.Mics.FirstOrDefault(x => string.Equals(x.Desc, text, StringComparison.OrdinalIgnoreCase));
            if (m == null && commit) m = _lib.MatchMic(text);
            if (m != null)
            {
                _row.Gain = Num.Fmt(m.Gain); _row.Phantom = m.Phantom;
                _binding = true; _gain.Set(m.Gain); _phantom.IsChecked = m.Phantom; _binding = false;
            }
            Raise(Changed);
        }

        void EqEdited()
        {
            if (_row == null) return;
            _row.R.Eq = _eq.Eq.ToString();
            _row.Refresh();
            SyncKnobs();
            _eq.InvalidateVisual();
            Raise(Changed);
        }

        void SyncKnobs()
        {
            _binding = true;
            for (int k = 0; k < 4; k++) { _f[k].Set(_eq.Eq.Freq[k]); _g[k].Set(_eq.Eq.Gain[k]); _q[k].Set(_eq.Eq.Q[k]); }
            _eqIn.IsChecked = _eq.Eq.On;
            _binding = false;
        }

        void RoleDefault()
        {
            if (_row == null) return;
            var tmp = new InputRow { Name = _row.R.Name, Mic = _row.R.Mic };
            Analyzer.Apply(tmp, _lib);
            _row.R.Hpf = tmp.Hpf; _row.R.Eq = tmp.Eq; _row.R.Role = tmp.Role;
            _row.Refresh();
            Bind(_row);
            Raise(Changed);
        }

        public void Bind(InRow r)
        {
            _row = r;
            _binding = true;
            _body.IsEnabled = r != null;
            _name.IsEnabled = r != null;
            _ch.Text = r == null ? "--" : r.Ch.ToString("00");
            _name.Text = r == null ? "" : r.Name;
            _role.Text = (r == null ? "select a channel" : (r.Role ?? "")).ToUpperInvariant();
            _hdr.Background = new SolidColorBrush(Ui.RoleColor(r == null ? "" : r.Role));
            _mic.Text = r == null ? "" : r.Mic;
            _sock.UpdateText();
            _phantom.IsChecked = r != null && r.Phantom;
            _gain.Set(r == null ? 30 : r.R.Gain);
            _hpfIn.IsChecked = r != null && r.R.Hpf > 0;
            if (r != null && r.R.Hpf > 0) _hpf.Set(r.R.Hpf);
            _eq.Hpf = r == null ? 0 : r.R.Hpf;
            _eq.HpfFreq = _hpf.Value;
            _eq.Eq = EqState.Parse(r == null ? "" : r.R.Eq);
            _eq.Selected = -1;
            _notes.Text = r == null ? "" : r.Notes;
            _check.Text = r == null ? "" : r.Check;
            _check.IsVisible = r != null && !string.IsNullOrEmpty(r.Check);
            _binding = false;
            SyncKnobs();
            _eq.InvalidateVisual();
        }
    }
}
