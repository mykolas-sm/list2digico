using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Path = System.IO.Path;

namespace List2DiGiCo.App
{
    /// <summary>A clickable card (start-screen tile, recent project): a Border that screen readers and UI Automation see as a named button.</summary>
    public class ClickCard : Border
    {
        readonly string _name; readonly Action _click;
        public ClickCard(string name, Action click) { _name = name; _click = click; }
        protected override Type StyleKeyOverride => typeof(Border);
        protected override Avalonia.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => new Peer(this);

        sealed class Peer : Avalonia.Automation.Peers.ControlAutomationPeer, Avalonia.Automation.Provider.IInvokeProvider
        {
            readonly ClickCard _card;
            public Peer(ClickCard c) : base(c) { _card = c; }
            protected override Avalonia.Automation.Peers.AutomationControlType GetAutomationControlTypeCore() => Avalonia.Automation.Peers.AutomationControlType.Button;
            protected override string GetNameCore() => _card._name;
            protected override bool IsContentElementCore() => true;
            protected override bool IsControlElementCore() => true;
            protected override bool IsEnabledCore() => _card._click != null;
            public void Invoke() { _card._click?.Invoke(); }
        }
    }

    /// <summary>Recently opened or saved projects, newest first (one path per line in the user's app-data folder).</summary>
    static class Recents
    {
        const int Max = 12;
        static string FilePath { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "List2DiGiCo", "recent.txt"); } }
        // up to 1.2.0 the list lived under the app's old name
        static string OldPath { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Rider2Q3", "recent.txt"); } }

        public static List<string> Load()
        {
            try
            {
                if (File.Exists(OldPath))
                {
                    if (!File.Exists(FilePath)) { Directory.CreateDirectory(Path.GetDirectoryName(FilePath)); File.Copy(OldPath, FilePath); }
                    try { File.Delete(OldPath); } catch { }
                }
                var od = Path.GetDirectoryName(OldPath);   // the emptied folder can lag a moment behind the delete: tidy it on a later start
                try { if (Directory.Exists(od) && !Directory.EnumerateFileSystemEntries(od).Any()) Directory.Delete(od); } catch { }
                if (!File.Exists(FilePath)) return new List<string>();
                var all = File.ReadAllLines(FilePath).Select(l => l.Trim()).Where(l => l.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                // projects deleted or moved since are dropped for good, so the list never offers a dead entry
                var live = all.Where(File.Exists).Take(Max).ToList();
                if (live.Count != all.Count) Store(live);
                return live;
            }
            catch { return new List<string>(); }
        }

        static void Store(IEnumerable<string> l)
        {
            try { Directory.CreateDirectory(Path.GetDirectoryName(FilePath)); File.WriteAllLines(FilePath, l.Take(Max)); }
            catch { }
        }

        public static void Add(string p)
        {
            if (string.IsNullOrEmpty(p)) return;
            var l = Load();
            l.RemoveAll(x => string.Equals(x, p, StringComparison.OrdinalIgnoreCase));
            l.Insert(0, p);
            Store(l);
        }

        public static void Remove(string p)
        {
            var l = Load();
            l.RemoveAll(x => string.Equals(x, p, StringComparison.OrdinalIgnoreCase));
            Store(l);
        }
    }

    /// <summary>Line icons for the start screen, drawn on a 56 x 56 grid.</summary>
    static class StartIcons
    {
        static Control Draw(double size, IBrush stroke, params string[] paths)
        {
            var c = new Canvas { Width = 56, Height = 56 };
            foreach (var d in paths)
                c.Children.Add(new Avalonia.Controls.Shapes.Path
                {
                    Data = Geometry.Parse(d), Stroke = stroke, StrokeThickness = 2.4,
                    StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round
                });
            return new Viewbox { Width = size, Height = size, Child = c };
        }

        /// <summary>A text file with a plus.</summary>
        public static Control FileAdd(double size, IBrush stroke)
        {
            return Draw(size, stroke, "M12,5 H33 L44,16 V51 H12 Z", "M33,5 V16 H44", "M19,24 H30", "M28,38 H40 M34,32 V44", "M19,31 H25");
        }

        /// <summary>An open folder holding a text file.</summary>
        public static Control FolderFile(double size, IBrush stroke)
        {
            return Draw(size, stroke, "M17,26 V9 H33 L39,15 V26", "M22,16 H31 M22,21 H34", "M5,18 H16 L20,22 H51 V48 H5 Z", "M5,28 H51");
        }

        /// <summary>A gear.</summary>
        public static Control Gear(double size, IBrush stroke)
        {
            const int n = 8;
            double cx = 28, cy = 28, ro = 23, ri = 17.5, p = 2 * Math.PI / n;
            var pts = new List<string>();
            for (int i = 0; i < n; i++)
            {
                double a = i * p;
                foreach (var t in new[] { new[] { -0.32, ri }, new[] { -0.17, ro }, new[] { 0.17, ro }, new[] { 0.32, ri } })
                {
                    double ang = a + t[0] * p, r = t[1];
                    pts.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.##},{1:0.##}", cx + r * Math.Cos(ang), cy + r * Math.Sin(ang)));
                }
            }
            var gear = "M" + string.Join(" L", pts) + " Z";
            return Draw(size, stroke, gear, "M35,28 A7,7 0 1 1 21,28 A7,7 0 1 1 35,28 Z");
        }

        /// <summary>A rack front with card slots.</summary>
        public static Control Rack(double size, IBrush stroke)
        {
            return Draw(size, stroke, "M5,14 H51 V42 H5 Z", "M12,20 V36 M18,20 V36 M24,20 V36 M30,20 V36 M36,20 V36", "M42,22 H46 M42,28 H46 M42,34 H46");
        }

        /// <summary>A microphone.</summary>
        public static Control Mic(double size, IBrush stroke)
        {
            return Draw(size, stroke, "M22,10 A6,6 0 0 1 34,10 V27 A6,6 0 0 1 22,27 Z", "M15,25 A13,13 0 0 0 41,25", "M28,38 V48 M20,48 H36");
        }
    }

    /// <summary>The start screen: new project, open project, and the mic / stagebox databases. It covers the editor until a project is chosen.</summary>
    public partial class MainWindow
    {
        Grid _start;
        ContentControl _startBody;
        string _blankJson;
        Action<string> _startDrop;      // what a file dropped on the start screen does (depends on the view)

        static readonly IBrush StartIcon = new SolidColorBrush(Color.Parse("#B9B9F2"));

        Control StartLayer()
        {
            _startBody = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
            // the brand and version live in the top bar, which stays above the start screen
            _start = new Grid { Background = Ui.Bg, IsVisible = false, RowDefinitions = new RowDefinitions("28,*") };
            Grid.SetRow(_startBody, 1);
            _start.Children.Add(_startBody);
            return _start;
        }

        bool StartVisible { get { return _start != null && _start.IsVisible; } }

        void ShowStart() { _start.IsVisible = true; if (_topActions != null) _topActions.IsVisible = false; StartHome(); }

        void HideStart() { _start.IsVisible = false; _startDrop = null; if (_topActions != null) _topActions.IsVisible = true; }

        void StartView(Control view, Action<string> drop)
        {
            _startDrop = drop;
            _startBody.Content = new ScrollViewer { Content = view, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        }

        /// <summary>A file dropped while the start screen is up: the current view decides.</summary>
        bool StartDropped(string path)
        {
            if (!StartVisible) return false;
            if (_startDrop != null) _startDrop(path);
            return true;
        }

        bool HasWork { get { return _inputs.Count > 0 || _outputs.Count > 0 || _projectPath != null; } }

        // ------------------------------------------------------------ pieces

        static Border Tile(Control icon, string title, string text, Action click, double width = 300)
        {
            icon.HorizontalAlignment = HorizontalAlignment.Left;
            var body = Ui.Col(0,
                icon,
                new TextBlock { Text = title, FontFamily = Ui.Tight, FontSize = 22, FontWeight = FontWeight.Bold, Foreground = Ui.Ink, Margin = new Thickness(0, 26, 0, 8) },
                new TextBlock { Text = text, FontSize = 13.5, Foreground = Ui.Dim, TextWrapping = TextWrapping.Wrap, LineHeight = 20 });
            var b = new ClickCard(title, click)
            {
                Width = width, MinHeight = 236, Padding = new Thickness(26, 28, 26, 24), CornerRadius = new CornerRadius(18),
                Background = Ui.CardBg, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), Child = body,
                Cursor = new Cursor(StandardCursorType.Hand), Focusable = true
            };
            b.PointerEntered += (s, e) => { b.BorderBrush = Ui.Lavender; b.Background = Ui.Raised; };
            b.PointerExited += (s, e) => { b.BorderBrush = Ui.Line; b.Background = Ui.CardBg; };
            b.GotFocus += (s, e) => b.BorderBrush = Ui.Lavender;
            b.LostFocus += (s, e) => b.BorderBrush = Ui.Line;
            b.PointerReleased += (s, e) => { if (e.InitialPressMouseButton == MouseButton.Left) click(); };
            b.KeyDown += (s, e) => { if (e.Key == Key.Enter || e.Key == Key.Space) { e.Handled = true; click(); } };
            return b;
        }

        Control ViewHead(string title, string sub, Action back, string backText = "Back")
        {
            var t = Ui.Col(4,
                new TextBlock { Text = title, FontFamily = Ui.Tight, FontSize = 30, FontWeight = FontWeight.Bold, Foreground = Ui.Ink },
                new TextBlock { Text = sub, FontSize = 13.5, Foreground = Ui.Dim, TextWrapping = TextWrapping.Wrap });
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 28) };
            if (back != null)
            {
                var k = Ui.Key(backText, back, backText == "Back" ? "Back (Esc)" : backText);
                k.VerticalAlignment = VerticalAlignment.Top; k.Margin = new Thickness(0, 6, 22, 0);
                DockPanel.SetDock(k, Avalonia.Controls.Dock.Left);
                row.Children.Add(k);
            }
            row.Children.Add(t);
            return row;
        }

        /// <summary>Folder field plus its key, as wide as the other New project fields.</summary>
        static Grid SaveRow(Control field, Control key)
        {
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,Auto"), Width = 640, HorizontalAlignment = HorizontalAlignment.Left };
            Grid.SetColumn(key, 2); g.Children.Add(field); g.Children.Add(key);
            return g;
        }

        static StackPanel Page(params Control[] items)
        {
            var p = Ui.Col(0, items);
            p.Margin = new Thickness(36, 8, 36, 36);
            p.MaxWidth = 1100; p.HorizontalAlignment = HorizontalAlignment.Center;   // centred in a wide window instead of leaving the right half empty
            return p;
        }

        static Control Field(string label, Control c, string hint = null)
        {
            var col = Ui.Col(7, new TextBlock { Text = label, FontSize = 13, Foreground = Ui.Label });
            col.Children.Add(c);
            if (hint != null) col.Children.Add(new TextBlock { Text = hint, FontSize = 12, Foreground = Ui.Dim, TextWrapping = TextWrapping.Wrap });
            col.Margin = new Thickness(0, 0, 0, 22);
            return col;
        }

        /// <summary>A dashed drop area holding a line of text and keys.</summary>
        static Grid DropZone(Control content, double height, bool center = true)
        {
            var g = new Grid { Height = height };
            g.Children.Add(new Rectangle { Stroke = Ui.Line, StrokeThickness = 1.5, StrokeDashArray = new Avalonia.Collections.AvaloniaList<double> { 5, 4 }, RadiusX = 14, RadiusY = 14, Fill = Ui.Field });
            content.HorizontalAlignment = center ? HorizontalAlignment.Center : HorizontalAlignment.Left; if (!center) content.Margin = new Thickness(30, 0, 30, 0); content.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(content);
            return g;
        }

        static string Ago(DateTime t)
        {
            var d = DateTime.Now - t;
            if (d.TotalMinutes < 2) return "just now";
            if (d.TotalHours < 1) return (int)d.TotalMinutes + " minutes ago";
            if (d.TotalDays < 1) return (int)d.TotalHours + (d.TotalHours < 2 ? " hour ago" : " hours ago");
            if (d.TotalDays < 2) return "yesterday";
            if (d.TotalDays < 14) return (int)d.TotalDays + " days ago";
            return t.ToString("d MMM yyyy");
        }

        /// <summary>One recent project: click opens it, the cross forgets it.</summary>
        Control RecentRow(string path, Action changed)
        {
            bool there = File.Exists(path);
            var name = new TextBlock { Text = Path.GetFileNameWithoutExtension(path), FontSize = 14.5, Foreground = there ? Ui.Ink : Ui.Dim, TextTrimming = TextTrimming.CharacterEllipsis };
            var where = new TextBlock
            {
                Text = there ? Ago(File.GetLastWriteTime(path)) + "   " + Path.GetDirectoryName(path) : "Not found: " + Path.GetDirectoryName(path),
                FontSize = 12, Foreground = there ? Ui.Dim : Ui.Red, TextTrimming = TextTrimming.CharacterEllipsis
            };
            var forget = Ui.Key("✕", () => { Recents.Remove(path); changed(); }, "Remove from this list (the file stays)", "quiet");
            forget.VerticalAlignment = VerticalAlignment.Center;
            Avalonia.Automation.AutomationProperties.SetName(forget, "Remove " + Path.GetFileName(path) + " from recent");
            DockPanel.SetDock(forget, Avalonia.Controls.Dock.Right);
            var d = new DockPanel();
            d.Children.Add(forget);
            d.Children.Add(Ui.Col(3, name, where));
            var b = new ClickCard("Open " + Path.GetFileName(path), there ? async () => await StartOpen(path) : (Action)null) { Child = d, Padding = new Thickness(14, 10, 8, 10), CornerRadius = new CornerRadius(10), Background = Brushes.Transparent, Cursor = new Cursor(there ? StandardCursorType.Hand : StandardCursorType.Arrow) };
            ToolTip.SetTip(b, path);
            if (there)
            {
                b.PointerEntered += (s, e) => b.Background = Ui.Raised;
                b.PointerExited += (s, e) => b.Background = Brushes.Transparent;
                b.PointerReleased += async (s, e) => { if (e.InitialPressMouseButton == MouseButton.Left && e.Source != forget && !forget.IsPointerOver) await StartOpen(path); };
                // keyboard: Tab to a recent project, Enter / Space opens it (the tiles already work this way)
                b.Focusable = true;
                b.GotFocus += (s, e) => { if (e.Source == b) b.Background = Ui.Raised; };
                b.LostFocus += (s, e) => { if (!b.IsPointerOver) b.Background = Brushes.Transparent; };
                b.KeyDown += async (s, e) => { if (e.Source == b && (e.Key == Key.Enter || e.Key == Key.Space)) { e.Handled = true; await StartOpen(path); } };
            }
            return b;
        }

        // ------------------------------------------------------------ home

        void StartHome()
        {
            var tiles = Ui.Row(20,
                Tile(StartIcons.FileAdd(54, StartIcon), "New project", "Create a new project by importing an input / output list or a .ses file.", () => StartNew(null)),
                Tile(StartIcons.FolderFile(54, StartIcon), "Open project", "Open a List2DiGiCo project.", StartOpenView),
                Tile(StartIcons.Gear(54, StartIcon), "Build", "Prepare the microphone / DI and stagebox database.", StartBuild));
            var words = Ui.Col(8,
                new TextBlock { Text = "Start", FontFamily = Ui.Tight, FontSize = 38, FontWeight = FontWeight.Bold, Foreground = Ui.Ink },
                new TextBlock { Text = "From a band's input and output list to a Quantum showfile. Drop a list anywhere here to start a project with it.", FontSize = 14, Foreground = Ui.Dim, TextWrapping = TextWrapping.Wrap, MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Left });
            words.VerticalAlignment = VerticalAlignment.Center;
            if (HasWork)
            {
                // back to the open project sits by the title, where it is seen without scrolling
                var back = Ui.Key("Back to " + (_title.Length > 0 ? _title : "the open project"), HideStart, "Esc", "lav");
                back.HorizontalAlignment = HorizontalAlignment.Left; back.Margin = new Thickness(0, 8, 0, 0);
                words.Children.Add(back);
            }
            var hero = Ui.Logo("logo-full.png", 112);
            Control head = hero != null ? (Control)Ui.Row(26, hero, words) : words;
            head.Margin = new Thickness(0, 16, 0, 34);
            var page = Page(head, tiles);
            page.MaxWidth = 940 + 72;   // the three tiles plus the page margins

            var recent = Recents.Load().Take(5).ToList();
            if (recent.Count > 0)
            {
                var list = Ui.Col(2);
                foreach (var r in recent) list.Children.Add(RecentRow(r, StartHome));
                list.MaxWidth = 940; list.HorizontalAlignment = HorizontalAlignment.Left; list.Width = 940;
                page.Children.Add(new TextBlock { Text = "Recent projects", FontSize = 15, Foreground = Ui.Label, Margin = new Thickness(0, 40, 0, 10) });
                page.Children.Add(list);
            }
            StartView(page, p =>
            {
                if (IsProjectFile(p)) { var t = StartOpen(p); }
                else StartNew(p);
            });
        }

        // ------------------------------------------------------------ new project

        /// <summary>Name, console, list and folder; Create imports the list and saves the project there.</summary>
        void StartNew(string listFile)
        {
            string list = listFile, template = null;
            var name = new TextBox { Watermark = "e.g. Band name, tour or venue", Width = 640, Height = 36, VerticalContentAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, FontSize = 15 };
            if (listFile != null) name.Text = Path.GetFileNameWithoutExtension(listFile);

            bool pulse = SessionPlan.Pulse; List<RackSetup> racks = null; string racksFor = null;
            int rate = 48000;
            var k48 = Ui.Toggle("48 kHz");
            var k96 = Ui.Toggle("96 kHz");
            ToolTip.SetTip(k96, "96 kHz session: a MADI link carries 32 channels, so each MADI rack takes two MADI ports (in and out on each). Changeable later in Session Structure and Audio I/O");
            ToolTip.SetTip(k48, "48 kHz session: each MADI rack takes one MADI port (in and out)");
            var std = Ui.Toggle("Quantum 338");
            var pls = Ui.Toggle("Quantum 338 Pulse");
            ToolTip.SetTip(pls, "The Pulse upgrade: 156 input channels, 72 aux/group busses. The showfile then loads only on a console with the Pulse extension");
            var ioText = new TextBlock { FontSize = 12, Foreground = Ui.Dim, TextWrapping = TextWrapping.Wrap, MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Left };
            var ioKey = Ui.Key("Set up Audio I/O…", () => { }, "Like Setup, Audio I/O on the console: per port the device type, connection, name and the sockets in use");
            var builtIn = Ui.Toggle("Quantum3, built-in session");
            var other = Ui.Toggle("Use one of my showfiles…");
            builtIn.IsChecked = true;
            var tplText = new TextBlock { FontSize = 12, Foreground = Ui.Dim, TextWrapping = TextWrapping.Wrap, Text = "The default Quantum3 session (software v22). The channel and bus count follow the list." };

            var listName = new TextBlock { FontSize = 14.5, Foreground = Ui.Ink };
            var listSub = new TextBlock { FontSize = 12, Foreground = Ui.Dim };
            var listClear = Ui.Key("Remove", () => { }, null, "danger");
            var dir = new TextBox { Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "List2DiGiCo"), Height = 36, VerticalContentAlignment = VerticalAlignment.Center };
            var saveAs = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap };
            var err = new TextBlock { FontSize = 13, Foreground = Ui.Red, IsVisible = false, TextWrapping = TextWrapping.Wrap };
            var create = Ui.Key("Create project", () => { }, "Ctrl+Enter", "lav");

            Func<string> target = () =>
            {
                var n = Ui.SafeFileName((name.Text ?? "").Trim());
                var d = (dir.Text ?? "").Trim();
                // a relative folder ("shows", "C:shows") would land wherever the app happened to start
                return n.Length == 0 || d.Length == 0 || !Path.IsPathFullyQualified(d) ? null : Path.Combine(d, n + ProjectExt);
            };
            Action refresh = () =>
            {
                listName.Text = list == null ? "No list yet" : Path.GetFileName(list);
                listSub.Text = list == null ? "Drop a PDF, Excel, CSV or Quantum .ses file here, or choose one. You can also start empty." :
                    list.EndsWith(".ses", StringComparison.OrdinalIgnoreCase) ? "A showfile: its channels, auxes and groups are read, and it becomes the template." :
                    list.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ? "A PDF: next you check which columns are read as what." : "Read as an input / output list.";
                listClear.IsVisible = list != null;
                var t = target();
                var dt = (dir.Text ?? "").Trim();
                if (t == null && dt.Length > 0 && !Path.IsPathFullyQualified(dt)) { saveAs.Text = "\"Save in\" needs a full folder path, like " + Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "List2DiGiCo") + "."; saveAs.Foreground = Ui.Amber; }
                else if (t == null) { saveAs.Text = "Give the project a name and a folder."; saveAs.Foreground = Ui.Dim; }
                else if (File.Exists(t)) { saveAs.Text = "Saved as " + t + ". A project with this name is already there and will be replaced."; saveAs.Foreground = Ui.Amber; }
                else { saveAs.Text = "Saved as " + t; saveAs.Foreground = Ui.Dim; }
                create.IsEnabled = t != null;
                bool ses = list != null && list.EndsWith(".ses", StringComparison.OrdinalIgnoreCase);
                builtIn.IsEnabled = other.IsEnabled = !ses;
                if (ses) tplText.Text = "The imported showfile is the template.";
                else if (template != null) tplText.Text = template;
                else tplText.Text = "The default Quantum3 session (software v22). The channel and bus count follow the list.";
                var eff = ses ? list : template ?? Paths.TemplatePath;
                if (eff != racksFor)
                {
                    racks = ses || template != null ? null : new List<RackSetup> { new RackSetup { Rack = "0" } }; racksFor = eff;
                    try { var es = Q3Session.Load(eff); if (ses) pulse = es.Pulse; rate = es.SampleRate == 96000 ? 96000 : 48000; } catch (Exception) { }
                }
                std.IsChecked = !pulse; pls.IsChecked = pulse;
                k48.IsChecked = rate == 48000; k96.IsChecked = rate == 96000;
                ioText.Text = racks == null ? "Ports as in the " + (ses ? "showfile" : "session") + ". Add, remove and reorder ports here or later (Audio I/O on the Inputs page)."
                    : PortsSummary(racks, pulse) + ".";
            };
            name.TextChanged += (s, e) => refresh();
            dir.TextChanged += (s, e) => refresh();
            listClear.Click += (s, e) => { list = null; refresh(); };
            std.Click += (s, e) => { pulse = false; refresh(); };
            pls.Click += (s, e) => { pulse = true; refresh(); };
            k48.Click += (s, e) => { rate = 48000; refresh(); };
            k96.Click += (s, e) =>
            {
                rate = 96000;
                if (racks != null) { var moved = Q3Ports.To96(racks.Select(r => r.Connection).ToList()); for (int i = 0; i < racks.Count; i++) if (racks[i].Rack != "0") racks[i].Connection = moved[i]; }
                refresh();
            };
            ioKey.Click += async (s, e) =>
            {
                var d = await AskAudioIo(racksFor, racks ?? new List<RackSetup>(), pulse, rate);
                if (d == null) return;
                racks = d.Result; pulse = d.Pulse; rate = d.Rate;
                refresh();
            };

            builtIn.Click += (s, e) => { template = null; builtIn.IsChecked = true; other.IsChecked = false; refresh(); };
            other.Click += async (s, e) =>
            {
                other.IsChecked = template != null; builtIn.IsChecked = template == null;
                var f = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Showfile to use as the template", FileTypeFilter = new[] { new FilePickerFileType("Quantum3 session") { Patterns = new[] { "*.ses" } } } });
                var p = f == null || f.Count == 0 ? null : f[0].TryGetLocalPath();
                if (p == null) return;
                try { Q3Session.Load(p); template = p; other.IsChecked = true; builtIn.IsChecked = false; err.IsVisible = false; }
                catch (Exception ex) { err.Text = "That showfile can't be used: " + ex.Message; err.IsVisible = true; }
                refresh();
            };

            Action<string> setList = p =>
            {
                list = p;
                if (string.IsNullOrWhiteSpace(name.Text)) name.Text = Path.GetFileNameWithoutExtension(p);
                refresh();
            };
            var choose = Ui.Key("Choose a file…", async () =>
            {
                var f = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = "Input / output list or showfile",
                    FileTypeFilter = new[]
                    {
                        new FilePickerFileType("Lists and showfiles") { Patterns = new[] { "*.pdf", "*.xlsx", "*.xlsm", "*.csv", "*.tsv", "*.txt", "*.ses" } },
                        FilePickerFileTypes.All
                    }
                });
                var p = f == null || f.Count == 0 ? null : f[0].TryGetLocalPath();
                if (p != null) setList(p);
            });
            var browse = Ui.Key("Choose folder…", async () =>
            {
                var f = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Folder for the project" });
                var p = f == null || f.Count == 0 ? null : f[0].TryGetLocalPath();
                if (p != null) dir.Text = p;
            });

            var listLine = Ui.Row(14, StartIcons.FileAdd(34, Ui.Dim), Ui.Col(3, listName, listSub));
            var zone = DropZone(Ui.Col(14, listLine, Ui.Row(8, choose, listClear)), 150, false);
            zone.Width = 640; zone.HorizontalAlignment = HorizontalAlignment.Left;

            create.Click += async (s, e) =>
            {
                var t = target();
                if (t == null) return;
                err.IsVisible = false;
                try { Directory.CreateDirectory(Path.GetDirectoryName(t)); }
                catch (Exception ex) { err.Text = "Can't use that folder: " + ex.Message; err.IsVisible = true; return; }
                await CreateProject((name.Text ?? "").Trim(), template, list, t, pulse, racks, rate);
            };

            var page = Page(
                ViewHead("New project", "Name it, pick the console, sample rate and Audio I/O, add the band's list and choose where it is saved.", StartHome),
                Field("Project name", name),
                Field("Console", Ui.Row(8, std, pls), null),
                Field("Sample rate", Ui.Row(8, k48, k96), null),
                Field("Session", Ui.Row(8, builtIn, other), null),
                tplText,
                Field("Audio I/O", Ui.Col(6, ioKey, ioText), null),
                new Border { Height = 22 },
                Field("Input / output list", zone),
                Field("Save in", SaveRow(dir, browse)),
                saveAs,
                err,
                Ui.Row(8, Ui.Key("Cancel", StartHome), create));
            ((Control)page.Children[page.Children.Count - 1]).Margin = new Thickness(0, 26, 0, 0);
            ((Control)page.Children[4]).Margin = new Thickness(0, 0, 0, 8);   // Session: its note sits right under it
            tplText.Margin = new Thickness(0, 0, 0, 14);
            ioText.Margin = new Thickness(0);
            page.KeyDown += (s, e) => { if (e.Key == Key.Enter && Ui.CmdDown(e.KeyModifiers) && create.IsEnabled) { e.Handled = true; create.Command = null; create.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); } };
            refresh();
            StartView(page, setList);
            Avalonia.Threading.Dispatcher.UIThread.Post(() => name.Focus());
        }

        /// <summary>Starts from an empty project, sets the template, imports the list and saves the project file.</summary>
        async Task CreateProject(string name, string template, string list, string path, bool pulse = false, List<RackSetup> racks = null, int rate = 0)
        {
            if (!await MayReplaceProject(name)) return;
            if (_blankJson != null) Restore(ProjectData.FromJson(_blankJson));
            _projectPath = null; _openedShow = null; _matrixKeepPath = null; _matrixClearedPath = null;
            if (template != null && template != _templatePath) _templatePath = template;
            SessionPlan.Pulse = pulse;
            _rate = rate;
            if (racks != null) _racks = racks.Select(r => r.Copy()).ToList();
            TemplateChanged();
            HideStart();
            ShowPage(0);
            if (list != null)
            {
                bool ok = await ImportAsync(list);
                if (!ok) { _savedJson = SafeJson(); ShowStart(); return; }
                // a showfile list resets the console and ports to its own: the choices made here win
                if (list.EndsWith(".ses", StringComparison.OrdinalIgnoreCase) && racks != null) { SessionPlan.Pulse = pulse; _racks = racks.Select(r => r.Copy()).ToList(); TemplateChanged(); }
                else if (list.EndsWith(".ses", StringComparison.OrdinalIgnoreCase)) SessionPlan.Pulse = pulse;
                if (list.EndsWith(".ses", StringComparison.OrdinalIgnoreCase)) _rate = rate;
            }
            _title = name;
            UpdateSummary();
            if (WriteProject(path)) ResetUndo();
        }

        // ------------------------------------------------------------ open project

        void StartOpenView()
        {
            var recent = Recents.Load();
            var left = Ui.Col(2, new TextBlock { Text = "Recent", FontSize = 15, Foreground = Ui.Label, Margin = new Thickness(14, 0, 0, 10) });
            if (recent.Count == 0) left.Children.Add(new TextBlock { Text = "Projects you open or save show up here.", FontSize = 13, Foreground = Ui.Dim, Margin = new Thickness(14, 0, 0, 0), TextWrapping = TextWrapping.Wrap });
            foreach (var r in recent) left.Children.Add(RecentRow(r, StartOpenView));
            var leftCard = new Border { Child = left, Width = 380, Padding = new Thickness(8, 18, 8, 12), CornerRadius = new CornerRadius(16), Background = Ui.Panel, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Stretch };

            var openKey = Ui.Key("Open a project file…", async () => await PickAndOpen(false), "Ctrl+O", "lav");
            var sesKey = Ui.Key("Open a Quantum showfile…", async () => await PickAndOpen(true), "Read an existing .ses: its channels, auxes and groups fill the pages");
            var zone = DropZone(Ui.Col(16,
                StartIcons.FolderFile(48, StartIcon),
                new TextBlock { Text = "Drop a .l2dg project here", FontSize = 16, Foreground = Ui.Ink, HorizontalAlignment = HorizontalAlignment.Center },
                Ui.Row(8, openKey, sesKey)), 300);
            ((Control)((StackPanel)zone.Children[1]).Children[0]).HorizontalAlignment = HorizontalAlignment.Center;
            zone.MinWidth = 520; zone.MinHeight = 300; zone.Height = double.NaN;   // grows to the recent card's height

            var body = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,24,*") };
            Grid.SetColumn(zone, 2);
            zone.VerticalAlignment = VerticalAlignment.Stretch;   // the recent card and the drop zone share one height
            body.Children.Add(leftCard); body.Children.Add(zone);
            StartView(Page(ViewHead("Open project", "Pick up where you left off, or open a project or showfile from disk.", StartHome), body), async p => await StartOpen(p));
        }

        async Task PickAndOpen(bool ses)
        {
            var f = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = ses ? "Open a Quantum showfile" : "Open a project",
                FileTypeFilter = ses ? new[] { new FilePickerFileType("Quantum3 session") { Patterns = new[] { "*.ses" } } }
                                     : new[] { new FilePickerFileType("List2DiGiCo project") { Patterns = new[] { "*" + ProjectExt, "*" + OldProjectExt, "*" + LegacyProjectExt } } }
            });
            var p = f == null || f.Count == 0 ? null : f[0].TryGetLocalPath();
            if (p != null) await StartOpen(p);
        }

        /// <summary>Opens a project or showfile from the start screen; a list goes to the new-project form instead.</summary>
        async Task StartOpen(string path)
        {
            if ((IsProjectFile(path) || path.EndsWith(".ses", StringComparison.OrdinalIgnoreCase)) && !await MayReplaceProject(Path.GetFileName(path))) return;
            if (IsProjectFile(path))
            {
                if (!File.Exists(path)) { Recents.Remove(path); StartOpenView(); return; }
                HideStart();
                await OpenProject(path);
            }
            else if (path.EndsWith(".ses", StringComparison.OrdinalIgnoreCase)) { HideStart(); await OpenShowfile(path); }
            else StartNew(path);
        }

        // ------------------------------------------------------------ build (databases)

        void StartBuild()
        {
            var tiles = Ui.Row(20,
                Tile(StartIcons.Mic(54, StartIcon), "Microphone / DI database", "Mics and DIs the list may name, with the gain and 48V each one gets.", StartMics, 360),
                Tile(StartIcons.Rack(54, StartIcon), "Stageboxes", "Racks and the DiGiCo cards in each slot. Their inputs and outputs become the sockets you patch to.", StartBoxes, 360));
            StartView(Page(ViewHead("Build", "Prepare the databases every project uses.", StartHome), tiles), null);
        }

        // mic database view state: kept while the app runs so editing a preset doesn't reset the filter or the folds
        string _micFind = "", _micKind = "All";
        bool _micByType;
        readonly HashSet<string> _micFolded = new HashSet<string>();
        static readonly string[] MicKinds = { "All", "Dynamic", "Condenser", "Ribbon", "DI", "Line & wireless" };
        // longest first, so "Rupert Neve Designs" wins over a shorter name it starts with
        static readonly string[] MicBrands = new[] { "A-Designs", "AKG", "ART", "Audio-Technica", "Audix", "Avalon", "Behringer", "Beyerdynamic", "BSS", "Countryman", "DPA", "Earthworks", "Electro-Voice", "EV", "Heil Sound", "Heil", "Klark Teknik", "Klark", "Lewitt", "Little Labs", "LR Baggs", "Neumann", "Palmer", "Radial", "Rode", "Royer", "Rupert Neve Designs", "Schoeps", "sE Electronics", "Sennheiser", "Shure", "Tech 21", "Telefunken", "Whirlwind" }.OrderByDescending(b => b.Length).ToArray();

        static string MicKind(MicRule m)
        {
            var d = " " + (m.Desc ?? "") + " ";
            if (System.Text.RegularExpressions.Regex.IsMatch(d, @"\bDI\b")) return "DI";
            if (m.Gain <= 0) return "Line & wireless";
            if (d.IndexOf("(ribbon", StringComparison.OrdinalIgnoreCase) >= 0) return "Ribbon";
            return m.Phantom ? "Condenser" : "Dynamic";
        }

        static string MicBrand(MicRule m)
        {
            var d = (m.Desc ?? "") + " ";
            var b = MicBrands.FirstOrDefault(x => d.StartsWith(x + " ", StringComparison.OrdinalIgnoreCase));
            if (b == "EV") return "Electro-Voice";
            if (b == "Heil") return "Heil Sound";
            if (b == "Klark") return "Klark Teknik";
            return b ?? "Generic";
        }

        void StartMics()
        {
            var rows = Ui.Col(2);
            var find = new TextBox { Watermark = "Find a mic or DI (name or the words it matches)", Width = 380, Text = _micFind };
            var kinds = Ui.Row(6);
            foreach (var k in MicKinds)
            {
                var t = Ui.Toggle(k); var kk = k;
                t.IsChecked = _micKind == k;
                t.Click += (s, e) => { _micKind = kk; foreach (ToggleButton o in kinds.Children) o.IsChecked = o == t; FillMics(rows); };
                kinds.Children.Add(t);
            }
            var byBrand = Ui.Toggle("By brand"); var byType = Ui.Toggle("By type");
            byBrand.IsChecked = !_micByType; byType.IsChecked = _micByType;
            byBrand.Click += (s, e) => { _micByType = false; byBrand.IsChecked = true; byType.IsChecked = false; FillMics(rows); };
            byType.Click += (s, e) => { _micByType = true; byType.IsChecked = true; byBrand.IsChecked = false; FillMics(rows); };
            var foldAll = Ui.Key("Fold all", () => { foreach (var g in MicGroups().Select(x => x.Key)) _micFolded.Add(g); FillMics(rows); }, null, "quiet");
            var openAll = Ui.Key("Unfold all", () => { _micFolded.Clear(); FillMics(rows); }, null, "quiet");
            find.TextChanged += (s, e) => { _micFind = (find.Text ?? "").Trim(); FillMics(rows); };
            var filters = new WrapPanel();
            // the save message sits after the fold keys, so showing it never moves the list under the pointer
            _micMsg = new TextBlock { FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 520, IsVisible = false, VerticalAlignment = VerticalAlignment.Center };
            foreach (var c in new Control[] { find, kinds, Ui.Row(6, byBrand, byType), Ui.Row(6, foldAll, openAll), _micMsg }) { c.Margin = new Thickness(0, 0, 18, 10); filters.Children.Add(c); }
            FillMics(rows);
            var add = AddMicRow();
            var note = new TextBlock { Text = "Click a name, the words, or the gain to change it: Enter or clicking elsewhere saves, Esc undoes. The first preset whose words appear in a list's mic column wins, so the list is read top to bottom. Saved in " + Path.Combine(_configDir, "mics.txt") + ".", FontSize = 12, Foreground = Ui.Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 16, 0, 0) };
            var page = Page(ViewHead("Microphone / DI database", _lib.Mics.Count + " presets. A channel whose mic matches one gets its analog gain and 48V.", StartBuild), add, filters, rows, note);
            page.Width = 980;
            StartView(page, null);
        }

        /// <summary>The presets that pass the search and type filter, grouped by brand or type; each keeps its index in mics.txt.</summary>
        List<IGrouping<string, int>> MicGroups()
        {
            var words = _micFind.ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            return Enumerable.Range(0, _lib.Mics.Count)
                .Where(i =>
                {
                    var m = _lib.Mics[i];
                    if (_micKind != "All" && MicKind(m) != _micKind) return false;
                    var hay = ((m.Desc ?? "") + " " + PresetDialog.Words(m.Pattern.ToString())).ToLowerInvariant();
                    return words.All(w => hay.Contains(w));
                })
                .GroupBy(i => _micByType ? MicKind(_lib.Mics[i]) : MicBrand(_lib.Mics[i]))
                .OrderBy(g => g.Key == "Generic" ? "~" : g.Key, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        void FillMics(StackPanel rows)
        {
            rows.Children.Clear();
            var head = MicGrid(new TextBlock { Text = "Name", Foreground = Ui.Label, FontSize = 12.5 }, new TextBlock { Text = "Matches in the list", Foreground = Ui.Label, FontSize = 12.5 },
                new TextBlock { Text = "Gain", Foreground = Ui.Label, FontSize = 12.5 }, new TextBlock { Text = "48V", Foreground = Ui.Label, FontSize = 12.5 }, new Border());
            head.Margin = new Thickness(42, 8, 14, 6);   // lines up with the rows: indent 26 + tree line 2 + padding 14
            rows.Children.Add(head);
            var groups = MicGroups();
            if (groups.Count == 0) { rows.Children.Add(new TextBlock { Text = "No preset matches. Clear the search or pick All.", Foreground = Ui.Dim, FontSize = 13, Margin = new Thickness(14, 10, 0, 0) }); return; }
            bool searching = _micFind.Length > 0;
            foreach (var g in groups)
            {
                bool folded = !searching && _micFolded.Contains(g.Key);   // a search shows every hit
                var chevron = new TextBlock { Text = folded ? "▸" : "▾", Width = 18, Foreground = Ui.Lavender, FontSize = 14, VerticalAlignment = VerticalAlignment.Center };
                var title = Ui.Row(8, chevron,
                    new TextBlock { Text = g.Key, FontFamily = Ui.Tight, FontSize = 15, FontWeight = FontWeight.Bold, Foreground = Ui.Ink, VerticalAlignment = VerticalAlignment.Center },
                    new TextBlock { Text = g.Count().ToString(), FontSize = 12, Foreground = Ui.Dim, VerticalAlignment = VerticalAlignment.Center });
                var header = new Border { Child = title, Padding = new Thickness(12, 8), Margin = new Thickness(0, 6, 0, 2), CornerRadius = new CornerRadius(8), Background = Ui.Panel, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), Cursor = new Cursor(StandardCursorType.Hand) };
                var key = g.Key;
                header.PointerPressed += (s, e) => { if (!_micFolded.Remove(key)) _micFolded.Add(key); FillMics(rows); };
                rows.Children.Add(header);
                if (folded) continue;
                int n = 0;
                foreach (var i in g)
                {
                    // indented under the group, with a tree line on the left
                    rows.Children.Add(new Border { Child = MicRow(i), Padding = new Thickness(14, 3), Margin = new Thickness(26, 0, 0, 0), CornerRadius = new CornerRadius(0, 8, 8, 0), BorderBrush = Ui.Line, BorderThickness = new Thickness(2, 0, 0, 0), Background = n++ % 2 == 0 ? Ui.CardBg : Brushes.Transparent });
                }
            }
        }

        static Grid MicGrid(Control name, Control match, Control gain, Control ph, Control keys)
        {
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("280,*,70,68,104") };   // fixed key column, so the header (no keys) lines up with the rows
            var cs = new[] { name, match, gain, ph, keys };
            for (int i = 0; i < cs.Length; i++) { Grid.SetColumn(cs[i], i); cs[i].VerticalAlignment = VerticalAlignment.Center; if (i < 4) cs[i].Margin = new Thickness(0, 0, 12, 0); else cs[i].HorizontalAlignment = HorizontalAlignment.Right; g.Children.Add(cs[i]); }
            return g;
        }

        TextBlock _micMsg;

        void MicMessage(string text, bool bad)
        {
            if (_micMsg == null) return;
            _micMsg.Text = text; _micMsg.Foreground = bad ? Ui.Red : Ui.Dim; _micMsg.IsVisible = text.Length > 0;
        }

        /// <summary>A field that looks like text until it is clicked; Enter commits (by losing focus), Esc puts the last saved text back.</summary>
        static TextBox MicBox(string text, string watermark, string tip, bool mono = false)
        {
            var t = new TextBox { Text = text, Watermark = watermark, MinHeight = 0, Padding = new Thickness(8, 5), FontSize = mono ? 13.5 : 14, VerticalAlignment = VerticalAlignment.Center, Tag = text };
            if (mono) { t.FontFamily = Ui.Tight; t.FontWeight = FontWeight.SemiBold; }
            ToolTip.SetTip(t, tip);
            Ui.SelectAllOnFocus(t);
            return t;
        }

        /// <summary>One preset, edited in place: each change is written to its line in mics.txt as soon as the field is left.</summary>
        Control MicRow(int index)
        {
            var m = _lib.Mics[index];
            var name = MicBox(m.Desc, "name", "The mic or DI name shown in the list");
            var match = MicBox(PresetDialog.Words(m.Pattern.ToString()), "words, comma separated", "Words that pick this preset when they appear in a list's mic column, comma separated");
            match.FontSize = 12.5; match.Foreground = Ui.Dim;
            var gain = MicBox(Num.Fmt(m.Gain), "dB", "Analog gain in dB, -20 to 60", true);
            var ph = Ui.Toggle("48V", "red small");
            ph.IsChecked = m.Phantom; ph.HorizontalAlignment = HorizontalAlignment.Left;
            ToolTip.SetTip(ph, "Phantom power for this mic or DI");
            var boxes = new[] { name, match, gain };
            Action save = () =>
            {
                if (index >= _lib.Mics.Count) return;
                var cur = _lib.Mics[index];
                string nm = (name.Text ?? "").Trim().Replace("|", "/");
                // the stored pattern stays exactly as it is unless the words were changed
                string rx = (match.Text ?? "").Trim() == ((string)match.Tag ?? "").Trim() ? cur.Pattern.ToString() : PresetDialog.Rx(match.Text);
                double g;
                string err = nm.Length == 0 ? "A preset needs a name." : rx.Length == 0 ? "Add at least one word to match."
                           : !Num.Parse(gain.Text, out g) || g < -20 || g > 60 ? "Gain must be a number from -20 to 60." : null;
                if (err != null) { foreach (var b in boxes) b.Text = (string)b.Tag; MicMessage(err + " The change was undone.", true); return; }
                Num.Parse(gain.Text, out g);
                bool on = ph.IsChecked == true;
                if (nm == cur.Desc && rx == cur.Pattern.ToString() && g == cur.Gain && on == cur.Phantom) return;
                try
                {
                    PresetDialog.ReplaceMic(_configDir, index, string.Join(" | ", rx, Num.Fmt(g), on ? "1" : "0", nm));
                    ReloadLib();
                    name.Text = nm; gain.Text = Num.Fmt(g);
                    match.Text = PresetDialog.Words(_lib.Mics[index].Pattern.ToString());
                    foreach (var b in boxes) b.Tag = b.Text;
                    MicMessage("Saved " + nm + ".", false);
                }
                catch (Exception ex) { foreach (var b in boxes) b.Text = (string)b.Tag; MicMessage(ex.Message, true); }
            };
            foreach (var b in boxes)
            {
                var box = b;
                box.LostFocus += (s, e) => save();
                box.AddHandler(InputElement.KeyDownEvent, (s, e) =>
                {
                    if (e.Key == Key.Enter) { e.Handled = true; TopLevel.GetTopLevel(box)?.FocusManager?.ClearFocus(); }
                    else if (e.Key == Key.Escape) { e.Handled = true; box.Text = (string)box.Tag; TopLevel.GetTopLevel(box)?.FocusManager?.ClearFocus(); }
                }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
            }
            ph.Click += (s, e) => save();
            var del = Ui.Key("Delete", async () => await DeleteMic(index), "Delete this preset", "danger row");
            return MicGrid(name, match, gain, ph, del);
        }

        /// <summary>The new-preset line above the list: fill it in and press Add (or Enter); no window.</summary>
        Control AddMicRow()
        {
            var name = MicBox("", "New mic or DI, e.g. Shure SM7B", "The name shown in the list");
            var match = MicBox("", "matches (empty = the name)", "Words in a list's mic column that pick this preset, comma separated");
            var gain = MicBox("30", "dB", "Analog gain in dB, -20 to 60", true);
            var ph = Ui.Toggle("48V", "red small"); ph.HorizontalAlignment = HorizontalAlignment.Left;
            Action add = () =>
            {
                string nm = (name.Text ?? "").Trim().Replace("|", "/");
                string rx = PresetDialog.Rx((match.Text ?? "").Trim().Length > 0 ? match.Text : nm);
                double g;
                if (nm.Length == 0) { MicMessage("Type the mic or DI name first.", true); name.Focus(); return; }
                if (rx.Length == 0) { MicMessage("Add at least one word to match.", true); return; }
                if (!Num.Parse(gain.Text, out g) || g < -20 || g > 60) { MicMessage("Gain must be a number from -20 to 60.", true); return; }
                try
                {
                    PresetDialog.Save(_configDir, false, string.Join(" | ", rx, Num.Fmt(g), ph.IsChecked == true ? "1" : "0", nm));
                    ReloadLib();
                    _micFind = nm; _micKind = "All";   // show the new preset
                    StartMics();
                    MicMessage("Added " + nm + " at the top of mics.txt, so it wins over older presets.", false);
                }
                catch (Exception ex) { MicMessage(ex.Message, true); }
            };
            foreach (var b in new[] { name, match, gain })
                b.AddHandler(InputElement.KeyDownEvent, (s, e) => { if (e.Key == Key.Enter) { e.Handled = true; add(); } }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
            var go = Ui.Key("Add", add, "Add this preset at the top of the database", "lav row");
            var g2 = MicGrid(name, match, gain, ph, go);
            return new Border { Child = g2, Padding = new Thickness(14, 8), Margin = new Thickness(0, 0, 0, 18), CornerRadius = new CornerRadius(10), Background = Ui.Panel, BorderBrush = Ui.Lavender, BorderThickness = new Thickness(1) };
        }

        async Task DeleteMic(int index)
        {
            try { PresetDialog.ReplaceMic(_configDir, index, null); ReloadLib(); StartMics(); }
            catch (Exception ex) { await Error(ex); }
        }
    }
}
