using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;

namespace Rider2Q3.Mac
{
    /// <summary>
    /// Session Structure dialog laid out like the Quantum3 one: same sections, order and pixel positions as the
    /// Windows SessionStructureForm. Editable: input count, aux mono/stereo, group mono/stereo; the rest is drawn inert.
    /// ShowDialog&lt;SessionPlan&gt; returns the new plan, or null on cancel.
    /// </summary>
    public class SessionStructureWindow : Window
    {
        static readonly Color Face = Color.FromRgb(128, 128, 128), Shade = Color.FromRgb(110, 110, 110), StripC = Color.FromRgb(64, 64, 64),
            BtnC = Color.FromRgb(60, 60, 60), BtnOff = Color.FromRgb(150, 150, 150), RedC = Color.FromRgb(128, 0, 0),
            NumBack = Color.FromRgb(225, 228, 240), NumText = Color.FromRgb(20, 40, 220), LineC = Color.FromRgb(165, 165, 165);

        // WinForms point sizes at 96 dpi, in Avalonia device-independent pixels
        const double F825 = 11, F75 = 10, F675 = 9, F9 = 12, F10 = 13.33;
        static readonly FontFamily Arial = new FontFamily("Arial, Helvetica, Inter");

        readonly Canvas _c = new Canvas { Width = 660, Height = 610 };
        readonly CountBox _in, _mono, _stereo, _gMono, _gStereo;
        readonly TextBlock _spareCh, _spareBus;
        readonly SessionPlan _start, _suggested;

        public SessionStructureWindow() : this(new SessionPlan(), null, "") { }   // designer/XAML loader

        public SessionStructureWindow(SessionPlan current, SessionPlan suggested, string templateInfo)
        {
            _start = current; _suggested = suggested;
            Title = "Session Structure";
            Width = 660; Height = 610; CanResize = false;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            RequestedThemeVariant = ThemeVariant.Light;   // light text fields like Quantum3
            Background = new SolidColorBrush(Face);
            FontFamily = Arial; FontSize = F825;
            Content = _c;

            // drawn first so everything sits on top of them
            Shadow(86, 88, 140, 472);
            Shadow(297, 359, 237, 162); Shadow(297, 359, 117, 192);

            // title strip
            Rect(0, 0, 660, 28, StripC);
            Text("Session Structure", 160, 0, 340, 28, F9, true, Colors.White, TextAlignment.Center);
            Keycap("REVERT", 2, 2, 54, 22, () => Set(_start), BtnC, Colors.White, F825);
            Keycap("CANCEL", 606, 2, 52, 22, () => Close(null), BtnC, Colors.White, F825);

            Lbl("session title", 12, 44);
            var title = new TextBox { Width = 290, Height = 20, MinHeight = 0, Padding = new Thickness(2, 0), IsEnabled = false, Background = Brushes.White, CornerRadius = new CornerRadius(0) };
            Place(title, 84, 41);
            Toggle("48kHz", 390, 41, true); Toggle("96kHz", 440, 41, false);

            Lbl("initial state", 90, 90, true);
            Lbl("channel count", 240, 90, true);
            Lbl("aux sends", 318, 97, true); Lbl("direct sends", 412, 97, true); Lbl("channel sets", 585, 97, true);

            // input channels
            Row("input channels", 122);
            Inert("clear all", 89, 110, 55, 25, true); Inert("auto-route", 149, 110, 70, 25, true);
            _in = Count(241, 112, current.Inputs, 1, SessionPlan.MaxInputs);
            Inert("Post-Fader", 297, 110, 92, 25, false); Inert("Post-Fader", 405, 110, 70, 25, false);
            Inert("channel order", 493, 110, 77, 25, false); Inert("clear all", 586, 110, 55, 25, true);
            Line(12, 146, 632);

            Lbl("Mono", 243, 149); Lbl("Stereo", 285, 149); Lbl("LCR", 335, 149); Lbl("LCRS", 375, 149); Lbl("5.1", 425, 149);

            // aux busses
            Row("aux busses", 181);
            Inert("clear all", 89, 168, 55, 25, true); Inert("auto-route", 149, 168, 70, 25, false);
            _mono = Count(241, 171, current.MonoAux, 0, 64);
            _stereo = Count(285, 171, current.StereoAux, 0, 32);
            Inert("aux order", 493, 168, 77, 25, false);
            Line(12, 202, 562);

            // group busses (stereo includes Master; LCR/LCRS/5.1 not supported)
            Row("group busses", 224);
            Inert("clear all", 89, 212, 55, 25, true); Inert("auto-route", 149, 212, 70, 25, false);
            _gMono = Count(241, 215, current.GroupMono, 0, 64); _gStereo = Count(285, 215, current.GroupStereo, 1, 32);
            ReadOnlyCount(329, 215, 0); ReadOnlyCount(373, 215, 0); ReadOnlyCount(417, 215, 0);
            Inert("group order", 493, 212, 77, 25, false);
            Line(12, 246, 562);

            // fixed sections
            Row("matrix inputs", 268); Inert("clear all", 89, 256, 55, 25, true); Inert("auto-route", 149, 256, 70, 25, false); Fixed(244, 258, 24);
            Row("matrix outputs", 312); Inert("clear all", 89, 300, 55, 25, true); Inert("auto-route", 149, 300, 70, 25, false); Fixed(244, 302, 24);
            Row("control groups", 356); Inert("clear all", 89, 344, 55, 25, true); Fixed(244, 346, 24);
            Row("graphic eqs", 400); Inert("clear all", 89, 388, 55, 25, true);
            Row("processors", 444); Inert("fx", 89, 432, 55, 25, true); Inert("Spice\nRack", 149, 432, 55, 25, true);
            Row("audio i/o", 488); Inert("SD Rack\nDefault", 89, 476, 55, 25, true);
            Row("comms", 532); Inert("clear all", 89, 520, 55, 25, true);
            foreach (var y in new[] { 290, 334, 378, 422, 466, 510 }) Line(12, y, 258);

            Keycap("DEFAULT ALL", 391, 280, 127, 33, () => Set(new SessionPlan()), BtnC, Colors.White, F825, true);

            // rebuild / clear block (not applicable to a generated file)
            Inert("rebuild banks\nhorizontally", 308, 369, 97, 33, true); Inert("rebuild banks\nvertically", 428, 369, 97, 33, false);
            Inert("clear snapshots", 308, 413, 97, 25, true); Inert("clear automation", 308, 449, 97, 25, true);
            Inert("clear macros", 308, 485, 97, 25, true); Inert("clear all presets", 308, 521, 105, 25, true);

            // from the imported list (Rider2Q3 addition)
            var sug = Keycap("from list", 12, 556, 66, 25, () =>
            {
                if (_suggested == null) return;
                _in.Value = _suggested.Inputs; _mono.Value = _suggested.MonoAux; _stereo.Value = _suggested.StereoAux;
            }, BtnC, suggested != null ? Colors.White : BtnOff, F825);
            if (suggested != null)
                ToolTip.SetTip(sug, string.Format("List needs {0} inputs, {1} mono + {2} stereo auxes", suggested.Inputs, suggested.MonoAux, suggested.StereoAux));

            Lbl("spare:  channel processing", 100, 572);
            _spareCh = Box(236, 568, 34);
            Lbl("busses", 283, 572);
            _spareBus = Box(318, 568, 34);

            Keycap("Restructure", 545, 507, 92, 31, Commit, Color.FromRgb(70, 70, 70), Colors.White, F9, true);
            Keycap("Cancel", 545, 555, 92, 31, () => Close(null), BtnC, Colors.White, F9, true);
            AddHandler(KeyDownEvent, (s, e) =>
            {
                if (e.Key == Key.Escape) { e.Handled = true; Close(null); }
                else if (e.Key == Key.Enter) { e.Handled = true; Commit(); }
            }, RoutingStrategies.Tunnel);

            ToolTip.SetTip(_c, "Template: " + templateInfo);
            foreach (var c in new[] { _in, _mono, _stereo, _gMono, _gStereo }) c.ValueChanged += UpdateSpare;
            UpdateSpare();
        }

        SessionPlan Read()
        {
            return new SessionPlan { Inputs = _in.Value, MonoAux = _mono.Value, StereoAux = _stereo.Value, GroupMono = _gMono.Value, GroupStereo = _gStereo.Value };
        }

        void Set(SessionPlan p) { _in.Value = p.Inputs; _mono.Value = p.MonoAux; _stereo.Value = p.StereoAux; _gMono.Value = p.GroupMono; _gStereo.Value = p.GroupStereo; }

        void UpdateSpare()
        {
            var p = Read();
            _spareCh.Text = (SessionPlan.MaxInputs - p.Inputs).ToString();
            int bus = p.SpareBusses();
            _spareBus.Text = bus.ToString();
            _spareBus.Foreground = bus < 0 ? Brushes.Red : Brushes.Black;
        }

        async void Commit()
        {
            var p = Read();
            if (p.MonoAux + p.StereoAux < 1) { await MessageDialog.Show(this, Title, "At least one aux buss is needed."); return; }
            if (p.SpareBusses() < 0) { await MessageDialog.Show(this, Title, "Not enough busses: reduce the aux or group count (a stereo buss uses two)."); return; }
            Close(p);
        }

        // ------------------------------------------------------------ widgets (absolute positions, Quantum3 layout)

        void Place(Control c, double x, double y) { Canvas.SetLeft(c, x); Canvas.SetTop(c, y); _c.Children.Add(c); }

        void Rect(double x, double y, double w, double h, Color c) { Place(new Rectangle { Width = w, Height = h, Fill = new SolidColorBrush(c) }, x, y); }
        void Shadow(double x, double y, double w, double h) { Rect(x, y, w, h, Shade); }
        void Line(double x, double y, double w) { Rect(x, y, w, 1, LineC); }

        void Text(string t, double x, double y, double w, double h, double size, bool bold, Color fg, TextAlignment align)
        {
            Place(new TextBlock
            {
                Text = t, Width = w, Height = h, FontSize = size, FontWeight = bold ? FontWeight.Bold : FontWeight.Normal,
                Foreground = new SolidColorBrush(fg), TextAlignment = align, VerticalAlignment = VerticalAlignment.Center,
                Padding = new Thickness(0, (h - size * 1.2) / 2, 0, 0)
            }, x, y);
        }

        void Lbl(string t, double x, double y, bool bold = false)
        {
            Place(new TextBlock { Text = t, Foreground = Brushes.Black, FontSize = bold ? F75 : F825, FontWeight = bold ? FontWeight.Bold : FontWeight.Normal }, x, y);
        }

        void Row(string t, double y) { Lbl(t, 12, y - 6); }

        /// <summary>A flat Quantum3 key: dark face, 1 px border, centred (possibly two-line) caption.</summary>
        Border Keycap(string t, double x, double y, double w, double h, Action click, Color face, Color fg, double size, bool bold = false)
        {
            var b = new Border
            {
                Width = w, Height = h, Background = new SolidColorBrush(face), BorderBrush = Brushes.Black, BorderThickness = new Thickness(1),
                Child = new TextBlock
                {
                    Text = t, Foreground = new SolidColorBrush(fg), FontSize = size, FontWeight = bold ? FontWeight.Bold : FontWeight.Normal,
                    TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                }
            };
            if (click != null)
            {
                b.Cursor = new Cursor(StandardCursorType.Hand);
                b.PointerReleased += (s, e) => { if (e.InitialPressMouseButton == MouseButton.Left) click(); };
            }
            Place(b, x, y);
            return b;
        }

        /// <summary>A Quantum3 key Rider2Q3 has no use for in a generated file: drawn, never active.</summary>
        void Inert(string t, double x, double y, double w, double h, bool red)
        {
            Keycap(t, x, y, w, h, null, red ? RedC : BtnC, red ? Colors.White : BtnOff, t.Contains("\n") ? F675 : F75);
        }

        void Toggle(string t, double x, double y, bool on)
        {
            Keycap(t, x, y, 48, 20, null, on ? Color.FromRgb(178, 34, 34) : Color.FromRgb(150, 70, 70), Colors.White, F825);
        }

        CountBox Count(double x, double y, int v, int min, int max)
        {
            var c = new CountBox(min, max) { Value = v };
            Place(c.Box, x, y);
            return c;
        }

        void ReadOnlyCount(double x, double y, int v) { var c = Count(x, y, v, 0, 99); c.Box.IsEnabled = false; }

        void Fixed(double x, double y, int v) { var l = Box(x, y, 26); l.Text = v.ToString(); l.Foreground = Brushes.Gray; }

        TextBlock Box(double x, double y, double w)
        {
            var t = new TextBlock { FontSize = F10, FontWeight = FontWeight.Bold, TextAlignment = TextAlignment.Right, Foreground = Brushes.Black, Padding = new Thickness(0, 0, 2, 0), VerticalAlignment = VerticalAlignment.Center };
            Place(new Border { Width = w, Height = 18, Background = new SolidColorBrush(Color.FromRgb(235, 235, 235)), BorderBrush = Brushes.Black, BorderThickness = new Thickness(1), Child = t }, x, y);
            return t;
        }

        /// <summary>Numeric field styled like the Quantum3 count boxes. Type a number, or use the wheel / arrow keys.</summary>
        sealed class CountBox
        {
            public readonly TextBox Box;
            readonly int _min, _max;
            int _v = int.MinValue;
            public event Action ValueChanged;

            public CountBox(int min, int max)
            {
                _min = min; _max = max;
                Box = new TextBox
                {
                    Width = 30, Height = 20, MinHeight = 0, MinWidth = 0, Padding = new Thickness(1, 0), MaxLength = 3,
                    TextAlignment = TextAlignment.Right, VerticalContentAlignment = VerticalAlignment.Center,
                    FontFamily = Arial, FontSize = F10, FontWeight = FontWeight.Bold,
                    Foreground = new SolidColorBrush(NumText), Background = new SolidColorBrush(NumBack),
                    BorderBrush = Brushes.Black, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(0)
                };
                Box.AddHandler(InputElement.TextInputEvent, (s, e) => { if (e.Text != null && e.Text.Any(ch => !char.IsDigit(ch))) e.Handled = true; }, RoutingStrategies.Tunnel);
                Box.AddHandler(InputElement.KeyDownEvent, (s, e) =>
                {
                    if (e.Key == Key.Up) { Value++; e.Handled = true; }
                    else if (e.Key == Key.Down) { Value--; e.Handled = true; }
                }, RoutingStrategies.Tunnel);
                Box.PointerWheelChanged += (s, e) => { Value += e.Delta.Y > 0 ? 1 : -1; e.Handled = true; };
                Box.TextChanged += (s, e) =>
                {
                    int n;
                    if (int.TryParse(Box.Text, out n) && n >= _min && n <= _max && n != _v) { _v = n; Fire(); }
                };
                Box.LostFocus += (s, e) => { Box.Text = _v.ToString(); };
            }

            public int Value
            {
                get { return _v; }
                set
                {
                    int n = Math.Max(_min, Math.Min(_max, value));
                    bool changed = n != _v;
                    _v = n; Box.Text = n.ToString();
                    if (changed) Fire();
                }
            }

            void Fire() { var h = ValueChanged; if (h != null) h(); }
        }
    }
}
