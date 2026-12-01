using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace List2DiGiCo.App
{
    /// <summary>One send fader: a console-style taper from off to +10 dB. Drag (Shift for fine), wheel ±1 dB, arrow keys,
    /// double-click for 0 dB. Reports dB, or -infinity for off.</summary>
    public class SendFader : Control
    {
        public const double Min = -60, Max = 10;
        // fader position (0 bottom .. 1 top) against dB: roughly the spacing of a console fader's scale
        static readonly double[] PosAt = { 0.04, 0.25, 0.50, 0.75, 1.00 };
        static readonly double[] DbAt = { -60, -30, -10, 0, 10 };
        static readonly double[] Ticks = { 10, 5, 0, -5, -10, -20, -30, -40, -60 };
        const double Pad = 14, CapH = 20, CapW = 34;

        double _db = double.NegativeInfinity;
        bool _drag; double _grabOffset;

        public event Action<double> Moved;

        public SendFader() { Focusable = true; Cursor = new Cursor(StandardCursorType.Hand); MinHeight = 160; Width = 56; ClipToBounds = false; }

        public double Db { get { return _db; } set { _db = Clamp(value); InvalidateVisual(); } }

        static double Clamp(double d) { return double.IsNegativeInfinity(d) || d < Min - 0.25 ? double.NegativeInfinity : Math.Min(Max, Math.Max(Min, d)); }

        public static double ToPos(double db)
        {
            if (double.IsNegativeInfinity(db) || db < Min) return 0;
            for (int i = 1; i < DbAt.Length; i++)
                if (db <= DbAt[i]) return PosAt[i - 1] + (db - DbAt[i - 1]) / (DbAt[i] - DbAt[i - 1]) * (PosAt[i] - PosAt[i - 1]);
            return 1;
        }

        public static double ToDb(double pos)
        {
            if (pos < PosAt[0] * 0.5) return double.NegativeInfinity;
            if (pos <= PosAt[0]) return Min;
            for (int i = 1; i < PosAt.Length; i++)
                if (pos <= PosAt[i]) return DbAt[i - 1] + (pos - PosAt[i - 1]) / (PosAt[i] - PosAt[i - 1]) * (DbAt[i] - DbAt[i - 1]);
            return Max;
        }

        double Travel { get { return Math.Max(1, Bounds.Height - 2 * Pad); } }
        double YOf(double pos) { return Pad + (1 - pos) * Travel; }
        double PosOf(double y) { return Math.Max(0, Math.Min(1, 1 - (y - Pad) / Travel)); }

        void Set(double db)
        {
            db = Clamp(db);
            if (!double.IsNegativeInfinity(db)) db = Math.Round(db * 2) / 2;
            if (db.Equals(_db)) return;
            _db = db; InvalidateVisual();
            var h = Moved; if (h != null) h(_db);
        }

        void Nudge(double step)
        {
            if (double.IsNegativeInfinity(_db)) { if (step > 0) Set(Min); return; }
            var n = _db + step;
            Set(n < Min ? double.NegativeInfinity : n);
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            Focus();
            if (e.ClickCount == 2) { Set(0); e.Handled = true; return; }
            double y = e.GetPosition(this).Y, cy = YOf(ToPos(_db));
            _grabOffset = Math.Abs(y - cy) <= CapH / 2 + 2 ? y - cy : 0;   // grab the cap where it was hit; a click on the track jumps
            if (_grabOffset == 0) Set(ToDb(PosOf(y)));
            _drag = true; e.Pointer.Capture(this); e.Handled = true;
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            if (!_drag) return;
            double y = e.GetPosition(this).Y - _grabOffset;
            if ((e.KeyModifiers & KeyModifiers.Shift) != 0)
            {
                // fine: a quarter of the travel per pixel
                double cy = YOf(ToPos(_db));
                y = cy + (y - cy) * 0.25;
            }
            Set(ToDb(PosOf(y)));
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e) { base.OnPointerReleased(e); _drag = false; e.Pointer.Capture(null); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            double step = (e.KeyModifiers & KeyModifiers.Shift) != 0 ? 0.5 : 1;
            if (e.Key == Key.Up) Nudge(step);
            else if (e.Key == Key.Down) Nudge(-step);
            else if (e.Key == Key.PageUp) Nudge(6);
            else if (e.Key == Key.PageDown) Nudge(-6);
            else if (e.Key == Key.Home) Set(0);
            else if (e.Key == Key.End) Set(double.NegativeInfinity);
            else return;
            e.Handled = true;
        }

        static readonly IBrush Groove = new SolidColorBrush(Color.Parse("#0B0D14")), TickBrush = new SolidColorBrush(Color.Parse("#4A5272")),
            ZeroTick = new SolidColorBrush(Color.Parse("#B9B9F2")), CapLine = new SolidColorBrush(Color.Parse("#15155C"));
        static readonly IBrush CapFill = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Color.Parse("#DCDCFA"), 0), new GradientStop(Color.Parse("#9DA6EE"), 1) }
        };
        static readonly Pen FocusPen = new Pen(new SolidColorBrush(Color.Parse("#5CB8FF")), 1.5);

        public override void Render(DrawingContext g)
        {
            double w = Bounds.Width, cx = Math.Round(w / 2) + 6;
            foreach (var t in Ticks)
            {
                double y = Math.Round(YOf(ToPos(t))) + 0.5;
                bool zero = t == 0;
                g.DrawLine(new Pen(zero ? ZeroTick : TickBrush, zero ? 1.5 : 1), new Point(cx - (zero ? 22 : 17), y), new Point(cx - 9, y));
            }
            g.FillRectangle(Groove, new Rect(cx - 2.5, Pad, 5, Travel), 2.5f);
            double pos = ToPos(_db), capY = YOf(pos);
            if (!double.IsNegativeInfinity(_db))
                g.FillRectangle(new SolidColorBrush(MixMatrix.LevelColor(_db)), new Rect(cx - 2.5, capY, 5, Pad + Travel - capY), 2.5f);
            var cap = new Rect(cx - CapW / 2, capY - CapH / 2, CapW, CapH);
            g.DrawRectangle(CapFill, IsFocused ? FocusPen : null, cap, 4, 4, BoxShadows.Parse("0 2 5 0 #99000000"));
            g.DrawLine(new Pen(CapLine, 2), new Point(cap.X + 5, capY), new Point(cap.Right - 5, capY));
        }

        protected override void OnGotFocus(GotFocusEventArgs e) { base.OnGotFocus(e); InvalidateVisual(); }
        protected override void OnLostFocus(Avalonia.Interactivity.RoutedEventArgs e) { base.OnLostFocus(e); InvalidateVisual(); }
    }

    /// <summary>The Mixes page body: choose one monitor mix, then set every channel's send to it on a fader. Channels stay in
    /// channel order, grouped under their instrument family. Writes into the same MixRow cells the showfile writer reads.</summary>
    public class MixFaders : DockPanel
    {
        List<MixRow> _rows = new List<MixRow>();
        List<OutputRow> _mixes = new List<OutputRow>();
        List<string> _roles = new List<string>();
        int _col = -1;
        readonly ComboBox _pick;
        readonly TextBlock _info;
        readonly StackPanel _strips;
        readonly Button _copy;
        readonly MenuFlyout _copyMenu = new MenuFlyout();
        readonly List<Strip> _live = new List<Strip>();
        bool _loading;

        public event Action Edited;

        class Strip { public int Row; public SendFader Fader; public TextBox Box; public ToggleButton On; public double Last = 0; }

        public MixFaders()
        {
            _pick = new ComboBox { MinWidth = 300, Height = 36, MaxDropDownHeight = 480, VerticalAlignment = VerticalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
            _pick.SelectionChanged += (s, e) => { if (!_loading && _pick.SelectedIndex >= 0) { _col = _pick.SelectedIndex; Refresh(); FillCopy(); } };
            var prev = Ui.Key("‹", () => Step(-1), "Previous mix", "iconbtn");
            var next = Ui.Key("›", () => Step(1), "Next mix", "iconbtn");
            var off = Ui.Key("All off", () => SetAll(double.NegativeInfinity), "Every send to this mix off");
            var zero = Ui.Key("All to 0 dB", () => SetAll(0), "Every send to this mix at 0 dB");
            _copy = Ui.Key("Copy from ▾", () => { FillCopy(); _copyMenu.ShowAt(_copy); }, "Copy every send level from another mix into this one");
            // opened from the click (not Button.Flyout), filled just before it opens: the list always matches the current mix
            _info = new TextBlock { Foreground = Ui.Cyan, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Ui.Space, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            var label = new TextBlock { Text = "Mix", FontFamily = Ui.Tight, FontSize = 15, FontWeight = FontWeight.Bold, Foreground = Ui.Label, VerticalAlignment = VerticalAlignment.Center };
            var head = new WrapPanel { Margin = new Thickness(Ui.Space, Ui.Space, Ui.Space, Ui.Gap) };
            foreach (var c in new Control[] { label, prev, _pick, next, off, zero, _copy, _info }) { c.Margin = new Thickness(0, 0, Ui.Gap, Ui.Gap); head.Children.Add(c); }
            label.Margin = new Thickness(0, 0, 12, Ui.Gap);
            DockPanel.SetDock(head, Dock.Top);
            Children.Add(head);

            _strips = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, Margin = new Thickness(Ui.Space, 0, Ui.Space, Ui.Space) };
            var scroll = new ScrollViewer { Content = _strips, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };
            // the wheel scrolls the channels left / right (never the faders)
            scroll.AddHandler(PointerWheelChangedEvent, (s, e) =>
            {
                double d = Math.Abs(e.Delta.X) > Math.Abs(e.Delta.Y) ? e.Delta.X : e.Delta.Y;
                double max = Math.Max(0, scroll.Extent.Width - scroll.Viewport.Width);
                scroll.Offset = new Vector(Math.Max(0, Math.Min(max, scroll.Offset.X - d * 120)), 0);
                e.Handled = true;
            }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
            Children.Add(scroll);
        }

        public void SetData(List<MixRow> rows, List<OutputRow> mixes, List<string> roles)
        {
            int keepAux = _col >= 0 && _col < _mixes.Count ? _mixes[_col].Mix : -1;
            _rows = rows ?? new List<MixRow>(); _mixes = mixes ?? new List<OutputRow>(); _roles = roles ?? new List<string>();
            _loading = true;
            _pick.ItemsSource = _mixes.Select(Label).ToList();
            _col = _mixes.Count == 0 ? -1 : Math.Max(0, _mixes.FindIndex(m => m.Mix == keepAux));
            _pick.SelectedIndex = _col;
            _loading = false;
            BuildStrips();
            Refresh();
            FillCopy();
        }

        static string Label(OutputRow m)
        {
            var n = m.ConsoleName();
            return "Aux " + m.Mix + (n.Length > 0 ? " · " + n : "") + (m.Stereo ? "  (stereo)" : "");
        }

        void Step(int d)
        {
            if (_mixes.Count == 0) return;
            _pick.SelectedIndex = (_col + d + _mixes.Count) % _mixes.Count;
        }

        void BuildStrips()
        {
            _strips.Children.Clear(); _live.Clear();
            int i = 0;
            while (i < _rows.Count)
            {
                var fam = MixMatrix.Family(i < _roles.Count ? _roles[i] : null);
                var group = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
                int start = i;
                while (i < _rows.Count && MixMatrix.Family(i < _roles.Count ? _roles[i] : null) == fam) group.Children.Add(MakeStrip(i++));
                var colour = _rows[start].RoleBrush;
                var title = new Border
                {
                    BorderBrush = colour, BorderThickness = new Thickness(0, 0, 0, 2), Padding = new Thickness(2, 0, 2, 5), Margin = new Thickness(0, 0, 0, 8),
                    Child = Ui.Row(8,
                        new TextBlock { Text = fam, FontFamily = Ui.Tight, FontSize = 12.5, FontWeight = FontWeight.Bold, Foreground = Ui.Label, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center },
                        new Border { Background = colour, CornerRadius = new CornerRadius(5), MinWidth = 24, Height = 20, Padding = new Thickness(6, 0), VerticalAlignment = VerticalAlignment.Center,
                            Child = new TextBlock { Text = (i - start).ToString(), FontFamily = Ui.Tight, FontWeight = FontWeight.ExtraBold, FontSize = 12, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } })
                };
                ToolTip.SetTip(title, fam + ": " + (i - start) + " channel" + (i - start == 1 ? "" : "s") + " in this group");
                var g = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
                Grid.SetRow(group, 1);
                g.Children.Add(title); g.Children.Add(group);
                _strips.Children.Add(g);
            }
        }

        Control MakeStrip(int row)
        {
            var r = _rows[row];
            var st = new Strip { Row = row };
            var chip = new Border
            {
                CornerRadius = new CornerRadius(5), Height = 24, MinWidth = 36, HorizontalAlignment = HorizontalAlignment.Center, Background = r.RoleBrush,
                Child = new TextBlock { Text = r.Ch.ToString("00"), FontFamily = Ui.Tight, FontWeight = FontWeight.ExtraBold, FontSize = 13, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            var name = new TextBlock { Text = r.Name, FontSize = 12, Foreground = Ui.Ink, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis, Height = 32, Margin = new Thickness(0, 6, 0, 2) };
            ToolTip.SetTip(name, r.Name);
            st.Fader = new SendFader { HorizontalAlignment = HorizontalAlignment.Center };
            ToolTip.SetTip(st.Fader, "Send level from channel " + r.Ch + " to this mix. Drag (Shift: fine), arrow keys ±1 dB, Page Up/Down ±6 dB; double-click for 0 dB. The mouse wheel scrolls the channels");
            st.Box = new TextBox { Width = 62, MinHeight = 0, Height = 28, Padding = new Thickness(4, 2), FontFamily = Ui.Tight, FontSize = 13, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            st.On = Ui.Toggle("ON", "small green");
            st.On.HorizontalAlignment = HorizontalAlignment.Center; st.On.Width = 62; st.On.Margin = new Thickness(0, 6, 0, 0);
            ToolTip.SetTip(st.On, "Send on / off (off keeps the last level to come back to)");

            st.Fader.Moved += db => Write(st, db);
            st.Box.KeyDown += (s, e) => { if (e.Key == Key.Enter) { Typed(st); e.Handled = true; } else if (e.Key == Key.Escape) { Show(st); e.Handled = true; } };
            st.Box.LostFocus += (s, e) => Typed(st);
            Ui.SelectAllOnFocus(st.Box);
            Avalonia.Automation.AutomationProperties.SetName(st.Box, "Send level: " + r.Ch.ToString("00") + " " + r.Name);
            ToolTip.SetTip(st.Box, "Send level in dB: off, or −60 … +10. Click and type a number, or \"off\"; Enter sets it, Esc undoes");
            st.On.Click += (s, e) => Write(st, st.On.IsChecked == true ? st.Last : double.NegativeInfinity);

            var g = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto,Auto"), Width = 72 };
            Grid.SetRow(name, 1); Grid.SetRow(st.Fader, 2); Grid.SetRow(st.Box, 3); Grid.SetRow(st.On, 4);
            g.Children.Add(chip); g.Children.Add(name); g.Children.Add(st.Fader); g.Children.Add(st.Box); g.Children.Add(st.On);
            _live.Add(st);
            return new Border { Child = g, Background = Ui.Field, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(4, 8, 4, 8) };
        }

        static double Parse(string v) { double d; return string.IsNullOrEmpty(v) || v == "off" || !Num.Parse(v, out d) ? double.NegativeInfinity : d; }
        static string Fmt(double d) { return double.IsNegativeInfinity(d) || d < SendFader.Min - 0.25 ? "off" : Num.Fmt(Math.Round(d * 2) / 2); }

        void Refresh()
        {
            foreach (var st in _live) { if (_col >= 0) { var d = Parse(_rows[st.Row][_col]); if (!double.IsNegativeInfinity(d)) st.Last = d; } Show(st); }
            UpdateInfo();
        }

        /// <summary>A strip from before the last SetData (its box can still lose focus after the rebuild) points at old rows.</summary>
        bool Stale(Strip st) { return !_live.Contains(st) || st.Row >= _rows.Count; }

        void Show(Strip st)
        {
            if (Stale(st)) return;
            double d = _col >= 0 ? Parse(_rows[st.Row][_col]) : double.NegativeInfinity;
            st.Fader.Db = d;
            st.Box.Text = double.IsNegativeInfinity(d) ? "off" : Num.Fmt(d);
            st.On.IsChecked = !double.IsNegativeInfinity(d);
            st.Fader.IsEnabled = st.Box.IsEnabled = st.On.IsEnabled = _col >= 0;
        }

        void Write(Strip st, double db)
        {
            if (_col < 0 || Stale(st)) return;
            var v = Fmt(db);
            if (_rows[st.Row][_col] != v) { _rows[st.Row][_col] = v; var h = Edited; if (h != null) h(); }
            if (!double.IsNegativeInfinity(db)) st.Last = db;
            Show(st);
            UpdateInfo();
        }

        void Typed(Strip st)
        {
            var s = (st.Box.Text ?? "").Trim().ToLowerInvariant();
            double d;
            if (s.Length == 0 || s == "off" || s == "-") Write(st, double.NegativeInfinity);
            else if (Num.Parse(s, out d)) Write(st, Math.Max(SendFader.Min, Math.Min(SendFader.Max, d)));
            else Show(st);
        }

        void SetAll(double db)
        {
            if (_col < 0) return;
            foreach (var r in _rows) r[_col] = Fmt(db);
            var h = Edited; if (h != null) h();
            Refresh();
        }

        void FillCopy()
        {
            var menu = _copyMenu;
            menu.Items.Clear();
            for (int m = 0; m < _mixes.Count; m++)
            {
                if (m == _col) continue;
                int from = m;
                var mi = new MenuItem { Header = Label(_mixes[m]) };
                mi.Click += (s, e) =>
                {
                    if (_col < 0) return;
                    foreach (var r in _rows) r[_col] = r[from];
                    var h = Edited; if (h != null) h();
                    Refresh();
                };
                menu.Items.Add(mi);
            }
            if (menu.Items.Count == 0) menu.Items.Add(new MenuItem { Header = "No other mix", IsEnabled = false });
        }

        void UpdateInfo()
        {
            if (_col < 0) { _info.Text = ""; return; }
            int on = _rows.Count(r => !double.IsNegativeInfinity(Parse(r[_col])));
            _info.Text = on + " of " + _rows.Count + " channels sent to this mix";
        }
    }
}
