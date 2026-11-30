using System;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;

namespace Rider2Q3.App
{
    /// <summary>Palette (mirrors App.axaml) and small widget factories.</summary>
    static class Ui
    {
        /// <summary>The app icon set (Assets folder, from digico-io-converter-icons). Null when the resource is missing, so callers fall back quietly.</summary>
        public static Avalonia.Media.Imaging.Bitmap Asset(string file)
        {
            try { using (var s = Avalonia.Platform.AssetLoader.Open(new Uri("avares://Rider2Q3/Assets/" + file))) return new Avalonia.Media.Imaging.Bitmap(s); }
            catch { return null; }
        }

        public static WindowIcon AppIcon()
        {
            try { using (var s = Avalonia.Platform.AssetLoader.Open(new Uri("avares://Rider2Q3/Assets/app.ico"))) return new WindowIcon(s); }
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

        public static readonly IBrush Bg = B("#0D0E14"), Panel = B("#151721"), CardBg = B("#191C27"), Raised = B("#222634"), Line = B("#262A39"), Field = B("#10121A"),
            Ink = B("#ECEDF5"), Dim = B("#8B90A8"), Label = B("#8E9BC9"), Lavender = B("#B9B9F2"), Navy = B("#15155C"),
            Cyan = B("#5CB8FF"), Red = B("#E0364A"), Green = B("#2DB84D"), Amber = B("#F2B233"), Grid = B("#1E2130");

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

        /// <summary>Segoe Fluent / MDL2 icon glyph (Windows); other systems show the fallback text.</summary>
        public static TextBlock Icon(string glyph, double size = 17, string fallback = null)
        {
            var t = new TextBlock { Text = OperatingSystem.IsWindows() ? glyph : (fallback ?? ""), FontSize = size, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            if (OperatingSystem.IsWindows()) t.Classes.Add("icon");
            return t;
        }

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

        public static readonly FontFamily Font = new FontFamily("Bahnschrift, DIN Alternate, fonts:Inter#Inter");

        /// <summary>Key / header caption (sentence case).</summary>
        public static TextBlock Caps(string text, double spacing = 0)
        {
            var t = new TextBlock { Text = text ?? "", VerticalAlignment = VerticalAlignment.Center };
            t.Classes.Add("caps");
            return t;
        }

        public static Button Key(string text, Action click, string tip = null, string cls = null)
        {
            var b = new Button { Content = text };
            b.Classes.Add("key");
            if (cls != null) foreach (var c in cls.Split(' ')) b.Classes.Add(c);
            b.Click += (s, e) => click();
            if (tip != null) ToolTip.SetTip(b, tip);
            return b;
        }

        public static ToggleButton Toggle(string text, string cls = null)
        {
            var t = new ToggleButton { Content = Caps(text, 0.8) };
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

        public static Border Card(Control child, double pad = 16)
        {
            return new Border { Background = CardBg, BorderBrush = Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16), Padding = new Thickness(pad), Child = child };
        }

        public static DockPanel Dock(Control top, Control fill, Control bottom = null)
        {
            var d = new DockPanel();
            if (top != null) { DockPanel.SetDock(top, Avalonia.Controls.Dock.Top); d.Children.Add(top); }
            if (bottom != null) { DockPanel.SetDock(bottom, Avalonia.Controls.Dock.Bottom); d.Children.Add(bottom); }
            d.Children.Add(fill);
            return d;
        }
    }

    static class Paths
    {
        public static string BaseDir { get { return AppContext.BaseDirectory; } }
        public static string TemplatePath { get { return Path.Combine(BaseDir, "templates", "default.ses"); } }

        /// <summary>Rule files the user may edit. A macOS bundle is read-only, so they are copied once to Application Support.</summary>
        public static string ConfigDir()
        {
            var bundled = Path.Combine(BaseDir, "config");
            if (!OperatingSystem.IsMacOS()) return bundled;
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support", "Rider2Q3", "config");
            try
            {
                Directory.CreateDirectory(dir);
                foreach (var f in Directory.GetFiles(bundled, "*.txt"))
                {
                    var t = Path.Combine(dir, Path.GetFileName(f));
                    if (!File.Exists(t)) File.Copy(f, t);
                }
                return dir;
            }
            catch { return bundled; }
        }
    }
}
