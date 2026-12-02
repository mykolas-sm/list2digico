using System;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace List2DiGiCo.App
{
    /// <summary>Palette (mirrors App.axaml) and small widget factories.</summary>
    static class Ui
    {
        /// <summary>The app icon set (Assets folder, from digico-io-converter-icons). Null when the resource is missing, so callers fall back quietly.</summary>
        public static bool HasAsset(string file)
        {
            try { return Avalonia.Platform.AssetLoader.Exists(new Uri("avares://List2DiGiCo/Assets/" + file)); }
            catch { return false; }
        }

        public static Avalonia.Media.Imaging.Bitmap Asset(string file)
        {
            try { using (var s = Avalonia.Platform.AssetLoader.Open(new Uri("avares://List2DiGiCo/Assets/" + file))) return new Avalonia.Media.Imaging.Bitmap(s); }
            catch { return null; }
        }

        public static WindowIcon AppIcon()
        {
            try { using (var s = Avalonia.Platform.AssetLoader.Open(new Uri("avares://List2DiGiCo/Assets/app.ico"))) return new WindowIcon(s); }
            catch { return null; }
        }

        /// <summary>The logo at a given size, or null.</summary>
        public static Control Logo(string file, double size)
        {
            var bmp = Asset(file);
            if (bmp == null) return null;
            var img = new Image { Source = bmp, Width = size, Height = size };
            RenderOptions.SetBitmapInterpolationMode(img, Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality);
            return img;
        }

        static IBrush B(string hex) { return new SolidColorBrush(Color.Parse(hex)); }

        /// <summary>Card surface: the card colour, a shade lighter at the top so cards lift off the page.</summary>
        static IBrush CardShade()
        {
            return new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.Parse("#1F2334"), 0), new GradientStop(Color.Parse("#1A1E2B"), 0.35), new GradientStop(Color.Parse("#181B27"), 1) }
            };
        }

        public static readonly IBrush Bg = B("#0E1017"), Panel = B("#161924"), CardBg = CardShade(), CardSolid = B("#1B1F2D"), Raised = B("#2A3047"), Line = B("#2C3246"), Field = B("#11141E"),
            Ink = B("#F2F3FA"), Dim = B("#AEB4CC"), Label = B("#A8B5E2"), Lavender = B("#B9B9F2"), Navy = B("#15155C"),
            Cyan = B("#5CB8FF"), Red = B("#E0364A"), Green = B("#1B7F37"), Amber = B("#F2B233"), Grid = B("#222638");

        /// <summary>The one decorative accent: a soft lavender-to-cyan glow in a card's top-right corner (DiGiCo key colours).</summary>
        public static IBrush Glow(byte a = 70)
        {
            return new RadialGradientBrush
            {
                Center = new RelativePoint(1, 0, RelativeUnit.Relative), GradientOrigin = new RelativePoint(1, 0, RelativeUnit.Relative),
                RadiusX = new RelativeScalar(0.55, RelativeUnit.Relative), RadiusY = new RelativeScalar(1.1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.FromArgb(a, 0xB9, 0xB9, 0xF2), 0), new GradientStop(Color.FromArgb((byte)(a / 2), 0x5C, 0xB8, 0xFF), 0.45), new GradientStop(Color.FromArgb(0, 0x5C, 0xB8, 0xFF), 1) }
            };
        }

        public static bool Mac { get { return OperatingSystem.IsMacOS(); } }

        /// <summary><paramref name="name"/> as a file name every system accepts. macOS allows : ? * " | &lt; &gt; \, but a showfile
        /// copied from there to a console USB stick or a Windows PC would then fail, so they become _ everywhere.</summary>
        public static string SafeFileName(string name)
        {
            var bad = Path.GetInvalidFileNameChars().Concat("<>:\"/\\|?*").ToArray();
            return string.Join("_", (name ?? "").Split(bad)).TrimEnd('.', ' ');
        }

        /// <summary>A shortcut written for Windows ("Ctrl+Shift+S") as the platform shows it: Cmd on macOS.</summary>
        public static string Gesture(string g) { return g == null || !Mac ? g : g.Replace("Ctrl+", "Cmd+"); }

        /// <summary>The same shortcut for reading in help text: "⌘⇧S" style on macOS.</summary>
        public static string KeyText(string g) { return g == null || !Mac ? g : g.Replace("Ctrl+", "⌘").Replace("Shift+", "⇧").Replace("Alt+", "⌥"); }

        /// <summary>The platform's command modifier is down: Ctrl on Windows / Linux, Cmd on macOS (Ctrl also accepted there).</summary>
        public static bool CmdDown(KeyModifiers m) { return (m & (Mac ? KeyModifiers.Meta | KeyModifiers.Control : KeyModifiers.Control)) != 0; }

      public static readonly Color[] Band = { Color.Parse("#E8503F"), Color.Parse("#F2B233"), Color.Parse("#3CC873"), Color.Parse("#5CB8FF") };

        /// <summary>Channel colour by role, like scribble-strip colours on the console.</summary>
        public static Color RoleColor(string role)
        {
            switch ((role ?? "").ToLowerInvariant())
            {
                case "kick": case "snare": case "tom": case "hihat": case "ride": case "overhead": case "trig": case "perc": return Color.Parse("#C8463C");
                case "bass": case "synth": return Color.Parse("#8E5BD0");
                case "guitar": case "acgtr": case "banjo": return Color.Parse("#2E9A5E");
                case "keys": case "accordion": return Color.Parse("#D48A1E");
                case "sax": case "trombone": case "trumpet": case "wind": return Color.Parse("#B99A22");
                case "vocal": return Color.Parse("#2F86D8");
                case "playback": case "click": case "timecode": return Color.Parse("#6A6F7D");
                case "talkback": return Color.Parse("#1AA6A6");
                default: return Color.Parse("#4A4F5C");
            }
        }

        public static readonly FontFamily Font = new FontFamily("fonts:App#Inter 18pt");
        public static readonly FontFamily Tight = new FontFamily("fonts:App#Inter Tight");
        public static readonly FontFamily Mono = new FontFamily("Cascadia Mono, Consolas, Menlo, monospace");

        /// <summary>Key / header caption (sentence case).</summary>
        public static TextBlock Caps(string text, double spacing = 0)
        {
            var t = new TextBlock { Text = text ?? "", VerticalAlignment = VerticalAlignment.Center };
            t.Classes.Add("caps");
            return t;
        }

        /// <summary>Clicking into the box selects what is in it, so typing replaces it (no deleting "off" first).</summary>
        public static void SelectAllOnFocus(TextBox t)
        {
            bool fresh = false;
            t.GotFocus += (s, e) => { fresh = true; t.SelectAll(); Avalonia.Threading.Dispatcher.UIThread.Post(t.SelectAll); };
            // the click that focused the box would put the caret where it landed: select again once it is released
            t.AddHandler(InputElement.PointerReleasedEvent, (s, e) => { if (fresh) { fresh = false; t.SelectAll(); } }, Avalonia.Interactivity.RoutingStrategies.Tunnel | Avalonia.Interactivity.RoutingStrategies.Bubble, true);
            t.LostFocus += (s, e) => fresh = false;
        }

        public static Button Key(string text, Action click, string tip = null, string cls = null)
        {
            var b = new Button { Content = text };
            b.Classes.Add("key");
            if (cls != null) foreach (var c in cls.Split(' ')) b.Classes.Add(c);
            b.Click += (s, e) => click();
            if (tip != null) ToolTip.SetTip(b, KeyText(tip));
            return b;
        }

        /// <summary>Full-width subtle "+ Add …" row at the bottom of a table or card.</summary>
        public static Button AddRow(string text, Action click, string tip = null)
        {
            var b = new Button { Content = text };
            b.Classes.Add("addrow");
            b.Click += (s, e) => click();
            if (tip != null) ToolTip.SetTip(b, KeyText(tip));
            return b;
        }

        public static ToggleButton Toggle(string text, string cls = null)
        {
            var t = new ToggleButton { Content = text ?? "" };   // plain text, so the key font (not the TextBlock default) applies
            Avalonia.Automation.AutomationProperties.SetName(t, text ?? "");
            t.Classes.Add("tog");
            if (cls != null) foreach (var c in cls.Split(' ')) t.Classes.Add(c);
            return t;
        }

        public static TextBlock Text(string t, string cls = null, double size = 0)
        {
            var b = new TextBlock { Text = t, VerticalAlignment = VerticalAlignment.Center };
            if (cls != null) foreach (var c in cls.Split(' ')) b.Classes.Add(c);
            if (size > 0) b.FontSize = size;
            return b;
        }

        public static StackPanel Row(double spacing, params Control[] items)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, Spacing = spacing };
            foreach (var c in items) p.Children.Add(c);
            return p;
        }

        public static StackPanel Col(double spacing, params Control[] items)
        {
            var p = new StackPanel { Orientation = Orientation.Vertical, Spacing = spacing };
            foreach (var c in items) p.Children.Add(c);
            return p;
        }

        // Layout scale (8 pt grid): Gap between controls, Space between cards / sections and inside cards, one card radius.
        public const double Gap = 8, Space = 16, Radius = 14;
        /// <summary>Card elevation: a soft, low shadow so cards lift off the page without a harder border.</summary>
        public static readonly BoxShadows CardShadow = BoxShadows.Parse("0 4 14 0 #73000000");
        /// <summary>Floating things (popups, dialogs, the bulk-edit bar): a deeper shadow.</summary>
        public static readonly BoxShadows FloatShadow = BoxShadows.Parse("0 10 30 0 #8C000000");

        public static Border Card(Control child, double pad = Space)
        {
            return new Border { Background = CardBg, BorderBrush = Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(Radius), Padding = new Thickness(pad), Child = child, BoxShadow = CardShadow };
        }

        /// <summary>A card with a fixed title row and a scrolling body (title stays put, the card's shadow is never clipped).</summary>
        public static Border ScrollCard(string title, Control body, out ScrollViewer scroll, Control titleExtra = null)
        {
            var head = Text(title, "h");
            Control top = titleExtra == null ? (Control)head : Row(Space, head, titleExtra);
            top.Margin = new Thickness(Space, Space, Space, Gap + 4);
            scroll = new ScrollViewer
            {
                Content = body, Padding = new Thickness(Space, 0, Space, Space),
                HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto
            };
            return TableCard(Dock(top, scroll));
        }

        /// <summary>A card that holds a table edge to edge: the shadow sits on the outer border, the inner one clips the
        /// table to the rounded corners (clipping the outer one would cut the shadow off).</summary>
        public static Border TableCard(Control child)
        {
            var clip = new Border { CornerRadius = new CornerRadius(Radius - 1), ClipToBounds = true, Child = child };
            return new Border { Background = CardBg, BorderBrush = Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(Radius), Child = clip, BoxShadow = CardShadow };
        }

        public static DockPanel Dock(Control top, Control fill, Control bottom = null)
        {
            var d = new DockPanel();
            if (top != null) { DockPanel.SetDock(top, Avalonia.Controls.Dock.Top); d.Children.Add(top); }
            if (bottom != null) { DockPanel.SetDock(bottom, Avalonia.Controls.Dock.Bottom); d.Children.Add(bottom); }
            d.Children.Add(fill);
            return d;
        }

        /// <summary>True when a key event comes from inside a TextBox (including its inner TextPresenter).</summary>
        public static bool IsTyping(object source, Window win = null)
        {
            if (source is TextBox) return true;
            var v = source as Visual;
            if (v != null && v.FindAncestorOfType<TextBox>() != null) return true;
            return win != null && win.FocusManager != null && win.FocusManager.GetFocusedElement() is TextBox;
        }

        /// <summary>Compact ? button that opens a tips / shortcuts popover instead of crowding the toolbar.</summary>
        public static Button HelpKey(string title, params Tuple<string, string>[] items)
        {
            var col = Col(8, Text(title, "h"));
            foreach (var it in items)
            {
                var badge = new Border
                {
                    Background = Raised, CornerRadius = new CornerRadius(5), Padding = new Thickness(8, 2), VerticalAlignment = VerticalAlignment.Top,
                    Child = new TextBlock { Text = it.Item1, FontSize = 12, FontWeight = FontWeight.SemiBold, Foreground = Lavender }
                };
                var desc = new TextBlock { Text = it.Item2, FontSize = 12.5, Foreground = Ink, TextWrapping = TextWrapping.Wrap, MaxWidth = 340, VerticalAlignment = VerticalAlignment.Center };
                col.Children.Add(Row(8, badge, desc));
            }
            var fly = new Flyout { Content = new Border { Padding = new Thickness(10), Child = col }, Placement = PlacementMode.BottomEdgeAlignedRight };
            var b = Key("?", () => { }, "Tips & shortcuts", "quiet iconbtn");
            b.Click += (s, e) => fly.ShowAt(b);
            return b;
        }
    }

    static class Paths
    {
        public static string BaseDir { get { return AppContext.BaseDirectory; } }
        public static string TemplatePath { get { return Path.Combine(BaseDir, "templates", "default.ses"); } }

        /// <summary>Rule files the user may edit, per user: macOS ~/Library/Application Support/List2DiGiCo/config (a bundle is read-only),
        /// Windows %APPDATA%\List2DiGiCo\config (a new portable zip or install must not lose them). A copy the user never edited follows
        /// app updates (a newer mic library or rack list); an edited one is kept. Other systems use the program folder.</summary>
        public static string ConfigDir()
        {
            var bundled = Path.Combine(BaseDir, "config");
            string support = OperatingSystem.IsMacOS() ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support")
                : OperatingSystem.IsWindows() ? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) : null;
            if (string.IsNullOrEmpty(support)) return bundled;
            var dir = Path.Combine(support, "List2DiGiCo", "config");
            try
            {
                var old = Path.Combine(support, "Rider2Q3", "config");   // the app's old name, up to 1.2.0: keep the user's edits
                if (OperatingSystem.IsMacOS() && !Directory.Exists(dir) && Directory.Exists(old)) { Directory.CreateDirectory(Path.GetDirectoryName(dir)); Directory.Move(old, dir); }
                bool fresh = !Directory.Exists(dir);
                var shipped = Path.Combine(dir, ".shipped");   // what the app last installed, to tell user edits from old defaults
                Directory.CreateDirectory(shipped);
                // Windows, first run with per-user rules: the program folder's files (edited there by earlier versions, racks.txt included)
                // become the user's; setup's own record of what it shipped (config\.shipped) tells which ones were edited
                if (fresh && OperatingSystem.IsWindows())
                    foreach (var f in Directory.GetFiles(bundled, "*.txt"))
                    {
                        var name = Path.GetFileName(f);
                        File.Copy(f, Path.Combine(dir, name), true);
                        var prev = Path.Combine(bundled, ".shipped", name);
                        File.Copy(File.Exists(prev) ? prev : f, Path.Combine(shipped, name), true);
                    }
                foreach (var f in Directory.GetFiles(bundled, "*.txt").Where(p => !Path.GetFileName(p).StartsWith("._")))   // ._x.txt: signature data a non-Apple unzip leaves as files
                {
                    var name = Path.GetFileName(f);
                    var t = Path.Combine(dir, name);
                    var last = Path.Combine(shipped, name);
                    bool untouched = !File.Exists(t) || (File.Exists(last) && SameBytes(t, last));
                    if (untouched && (!File.Exists(t) || !SameBytes(f, t))) File.Copy(f, t, true);
                    if (untouched || !File.Exists(last)) File.Copy(f, last, true);
                }
                return dir;
            }
            catch { return bundled; }
        }

        static bool SameBytes(string a, string b)
        {
            var x = File.ReadAllBytes(a); var y = File.ReadAllBytes(b);
            if (x.Length != y.Length) return false;
            for (int i = 0; i < x.Length; i++) if (x[i] != y[i]) return false;
            return true;
        }
    }
}
