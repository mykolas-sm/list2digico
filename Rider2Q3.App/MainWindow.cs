using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;

namespace Rider2Q3.App
{
    /// <summary>Import a list → review inputs / outputs / mixes / patch → set the structure → write the .ses.</summary>
    public partial class MainWindow : Window
    {
        Library _lib;
        readonly string _configDir;
        List<InputRow> _inputs = new List<InputRow>();
        List<OutputRow> _outputs = new List<OutputRow>();
        readonly ObservableCollection<InRow> _inRows = new ObservableCollection<InRow>();
        readonly ObservableCollection<OutRow> _outRows = new ObservableCollection<OutRow>();
        ObservableCollection<MixRow> _mixRows = new ObservableCollection<MixRow>();
        List<SocketInfo> _inSock = new List<SocketInfo>(), _outSock = new List<SocketInfo>();

        DataGrid _gIn, _gOut, _gPatch;
        MixMatrix _mx;
        TextBlock _mxInfo;
        StripView _strip;
        IndexPick _cbInStart, _cbOutStart;
        TextBox _log;
        TextBlock _status, _infoSession, _infoTemplate, _infoConsole, _infoList, _lblStructure, _lblTemplate, _mixEmpty;
        readonly Dictionary<string, ToggleButton> _opt = new Dictionary<string, ToggleButton>();
        readonly List<Button> _pageKeys = new List<Button>();
        readonly List<Control> _pages = new List<Control>();

        string _templatePath = Paths.TemplatePath;
        string _title = "";
        int _rate;                  // 0 = the template's rate
        SessionPlan _plan;          // null = follow the imported list
        bool _mixEdited;            // the user typed into the mix grid: keep those levels

        public MainWindow()
        {
            Title = "List2DiGiCo";
            Icon = Ui.AppIcon();
            // the dark top bar is the title bar (system caption buttons stay)
            ExtendClientAreaToDecorationsHint = true;
            ExtendClientAreaTitleBarHeightHint = 64;
            Width = 1520; Height = 960; MinWidth = 1120; MinHeight = 700;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            _configDir = Paths.ConfigDir();
            _lib = LoadLibrary();
            LoadSockets();

            var rail = Rail();
            var header = Header();
            var pages = new Grid { Margin = new Thickness(0, 0, 20, 0) };
            AddPage(pages, "Inputs", "", "Channel names, sockets, mics, gain and processing", InputsPage(), true);
            AddPage(pages, "Outputs", "", "Monitor mixes: names, width and output sockets", OutputsPage(), true);
            AddPage(pages, "Mixes", "", "Send levels from every channel to every mix", _pgMix = MixPage(), true);
            AddPage(pages, "Groups", "", "Group busses and which channels feed them", _pgGroups = GroupsPage(), false);
            AddPage(pages, "Matrix", "", "Matrix inputs, outputs and send levels", _pgMatrix = MatrixPage(), false);
            AddPage(pages, "Patch", "", "Every socket, gain and 48V in one sheet", _pgPatch = PatchPage(), true);
            AddPage(pages, "Build", "", "Template, structure and what goes into the showfile", _pgBuild = BuildPage(), false);
            var structure = NavKey("Structure", "", EditStructure, "Session structure (Ctrl+T)");
            structure.Margin = new Thickness(0, 0, 0, 16); structure.HorizontalAlignment = HorizontalAlignment.Center;
            DockPanel.SetDock(structure, Avalonia.Controls.Dock.Bottom);
            ((DockPanel)rail.Child).Children.Insert(1, structure);
            var home = NavKey("Home", "", ShowStart, "Start screen: new, open, databases");
            home.HorizontalAlignment = HorizontalAlignment.Center;
            DockPanel.SetDock(home, Avalonia.Controls.Dock.Bottom);
            ((DockPanel)rail.Child).Children.Insert(1, home);

            _status = new TextBlock { Text = "Drop a PDF, Excel or CSV input / output list on the window, or choose Open.", Foreground = Ui.Dim, Margin = new Thickness(0, 8, 20, 10), FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis };

            var main = Ui.Dock(header, pages, _status);
            var shell = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
            Grid.SetColumn(main, 1);
            shell.Children.Add(rail); shell.Children.Add(main);
            var root = new Grid();
            root.Children.Add(shell);
            root.Children.Add(StartLayer());
            Content = root;
            ShowPage(0);
            UpdateSummary();

            DragDrop.SetAllowDrop(this, true);
            AddHandler(DragDrop.DragOverEvent, (s, e) => { e.DragEffects = e.Data.Contains(DataFormats.Files) ? DragDropEffects.Copy : DragDropEffects.None; });
            AddHandler(DragDrop.DropEvent, (s, e) =>
            {
                var f = e.Data.GetFiles();
                var p = f == null ? null : f.Select(x => x.TryGetLocalPath()).FirstOrDefault(x => x != null);
                if (p != null && !StartDropped(p)) ImportFile(p);
            });
            KeyDown += OnKey;
            Opened += (s, e) => { StartUndo(); _blank = Capture(); if (Program.StartFile != null && File.Exists(Program.StartFile)) ImportFile(Program.StartFile); else ShowStart(); };
        }

        // ------------------------------------------------------------ shell

        StackPanel _keysPanel;
        TextBlock _pageTitle, _pageSub;
        readonly List<string[]> _pageText = new List<string[]>();

        /// <summary>Left navigation rail: logo, one key per page, Session structure at the bottom.</summary>
        Border Rail()
        {
            var logo = Ui.Logo("logo-mark.png", 52);
            var mark = new Border
            {
                Width = 52, Height = 52, CornerRadius = new CornerRadius(13),
                Background = logo != null ? Brushes.Transparent : (IBrush)Application.Current.FindResource("LavGrad"),
                Child = logo ?? new TextBlock { Text = "L2", FontWeight = FontWeight.Bold, FontSize = 16, Foreground = Ui.Navy, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                Margin = new Thickness(0, OperatingSystem.IsMacOS() ? 40 : 14, 0, 18), HorizontalAlignment = HorizontalAlignment.Center
            };
            ToolTip.SetTip(mark, "List2DiGiCo: input / output list to Quantum showfile");
            _keysPanel = new StackPanel { Spacing = 4, HorizontalAlignment = HorizontalAlignment.Center };
            var d = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(mark, Avalonia.Controls.Dock.Top);
            d.Children.Add(mark);
            d.Children.Add(new ScrollViewer { Content = _keysPanel, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden });
            return new Border { Background = Ui.Panel, Width = 96, Child = d, Margin = new Thickness(0, 0, 20, 0), BorderBrush = Ui.Line, BorderThickness = new Thickness(0, 0, 1, 0) };
        }

        static Button NavKey(string text, string glyph, Action click, string tip)
        {
            var b = new Button { Content = Ui.Col(4, Ui.Icon(glyph, 19, text.Substring(0, 1)), new TextBlock { Text = text, FontSize = 11.5, HorizontalAlignment = HorizontalAlignment.Center }) };
            b.Classes.Add("nav");
            b.Click += (s, e) => click();
            ToolTip.SetTip(b, tip);
            return b;
        }

        /// <summary>Page header: title and what the page is for, the session at a glance, and the file actions (it is also the title bar).</summary>
        Control Header()
        {
            _pageTitle = new TextBlock { FontSize = 28, FontWeight = FontWeight.Light, Foreground = Ui.Ink };
            _pageSub = new TextBlock { FontSize = 13, Foreground = Ui.Dim, Margin = new Thickness(0, 2, 0, 0) };
            Func<string, TextBlock, Control> pair = (label, value) =>
            {
                value.Foreground = Ui.Cyan; value.FontSize = 12.5; value.VerticalAlignment = VerticalAlignment.Center;
                var l = new TextBlock { Text = label, Foreground = Ui.Dim, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center };
                return new Border { Background = Ui.Panel, CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 4), Child = Ui.Row(6, l, value) };
            };
            _infoSession = new TextBlock(); _infoTemplate = new TextBlock(); _infoConsole = new TextBlock(); _infoList = new TextBlock();
            var info = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            foreach (var c in new[] { pair("Session", _infoSession), pair("List", _infoList), pair("Console", _infoConsole), pair("Template", _infoTemplate) }) { c.Margin = new Thickness(0, 0, 8, 6); info.Children.Add(c); }

            var actions = Ui.Row(8,
                Ui.Key("Open…", () => ImportFile(null), "A list (PDF, Excel, CSV, TSV), a project (.r2q) or an existing showfile (.ses) (Ctrl+O). You can also drop a file on the window."),
                Ui.Key("Paste", PasteAny, "Paste cells copied from Excel or Google Sheets (Ctrl+Shift+V)"),
                Ui.Key("Save showfile", SaveShowfile, "Write the Quantum3 .ses file (Ctrl+S)", "lav"));
            actions.VerticalAlignment = VerticalAlignment.Top;
            actions.Margin = new Thickness(0, OperatingSystem.IsWindows() ? 44 : 4, 0, 0);
            var left = Ui.Col(0, _pageTitle, _pageSub, info);
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 18, 20, 10) };
            Grid.SetColumn(actions, 1);
            g.Children.Add(left); g.Children.Add(actions);
            return g;
        }

        void AddPage(Grid host, string title, string glyph, string sub, Control page, bool card)
        {
            int idx = _pages.Count;
            var k = NavKey(title, glyph, () => ShowPage(idx), title + " (Ctrl+" + (idx + 1) + ")");
            _keysPanel.Children.Add(k);
            _pageKeys.Add(k);
            _pageText.Add(new[] { title == "Mixes" ? "Monitor mixes" : title, sub });
            Control shown = card ? new Border { Background = Ui.CardBg, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(18), Child = page, ClipToBounds = true } : page;
            shown.IsVisible = false;
            _pages.Add(page);
            _hosts.Add(shown);
            host.Children.Add(shown);
        }

        readonly List<Control> _hosts = new List<Control>();

        void ShowPage(int i)
        {
            if (i < 0 || i >= _pages.Count) return;
            for (int k = 0; k < _pages.Count; k++) { _hosts[k].IsVisible = k == i; _pageKeys[k].Classes.Set("on", k == i); }
            _pageTitle.Text = _pageText[i][0]; _pageSub.Text = _pageText[i][1];
            var p = _pages[i];
            if (p == _pgMix && !_mixEdited) BuildMix();
            if (p == _pgGroups) BuildGroups();
            if (p == _pgMatrix) BuildMatrix();
            if (p == _pgPatch) BuildPatch();
            if (p == _pgBuild) UpdateSummary();
        }

        Control _pgMix, _pgGroups, _pgMatrix, _pgPatch, _pgBuild;

        void OnKey(object sender, KeyEventArgs e)
        {
            if (StartVisible)
            {
                if (e.Key == Key.Escape) { e.Handled = true; if (HasWork) HideStart(); else StartHome(); }
                return;
            }
            bool cmd = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0;
            if (!cmd && e.Key == Key.Delete && !(e.Source is TextBox))
            {
                if (_hosts[0].IsVisible && _gIn.SelectedItems.Count > 0) { DeleteChannels(); e.Handled = true; }
                else if (_hosts[1].IsVisible && _gOut.SelectedItems.Count > 0) { DeleteMixes(); e.Handled = true; }
                return;
            }
            if (!cmd) return;
            bool shift = (e.KeyModifiers & KeyModifiers.Shift) != 0;
            bool typing = e.Source is TextBox;
            if (e.Key == Key.O) ImportFile(null);
            else if (e.Key == Key.S && shift) SaveProject(false);
            else if (e.Key == Key.S) SaveShowfile();
            else if (!typing && (e.Key == Key.Y || (e.Key == Key.Z && shift))) Undo(true);
            else if (!typing && e.Key == Key.Z) Undo(false);
            else if (e.Key == Key.T) EditStructure();
            else if (e.Key == Key.V && shift) PasteAny();
            else if (e.Key >= Key.D1 && e.Key <= Key.D7) ShowPage(e.Key - Key.D1);
            else return;
            e.Handled = true;
        }

        static Control Toolbar(params Control[] items)
        {
            var p = new WrapPanel { Orientation = Orientation.Horizontal };
            foreach (var c in items) { c.Margin = new Thickness(0, 0, 8, 6); p.Children.Add(c); }
            return new Border { Padding = new Thickness(16, 14, 16, 6), Child = p };
        }

        /// <summary>A bin button at the end of each row.</summary>
        static DataGridTemplateColumn BinCol(Action<object> delete, string tip)
        {
            var c = new DataGridTemplateColumn
            {
                Header = "", Width = new DataGridLength(46),
                CellTemplate = new FuncDataTemplate<object>((r, ns) =>
                {
                    var b = new Button { Content = Ui.Icon("\uE74D", 14, "✕"), Padding = new Thickness(6, 3), Background = Brushes.Transparent, Foreground = Ui.Dim, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Cursor = new Cursor(StandardCursorType.Hand) };
                    b.Classes.Add("trash");
                    ToolTip.SetTip(b, tip);
                    b.Click += (s, e) => { if (b.DataContext != null) delete(b.DataContext); };
                    return b;
                })
            };
            return c;
        }

        /// <summary>How the grid is edited: ✎ cells are typed, ▾ cells are chosen from a list.</summary>
        static Control Legend(bool multi = false)
        {
            Func<string, string, IBrush, Control> one = (mark, text, b) =>
            {
                var m = new Border { Background = Ui.Raised, CornerRadius = new CornerRadius(5), Width = 22, Height = 22, Child = new TextBlock { Text = mark, Foreground = b, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontSize = 12 } };
                return Ui.Row(6, m, new TextBlock { Text = text, Foreground = Ui.Dim, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center });
            };
            var p = Ui.Row(16, one("✎", "click and type", Ui.Ink), one("▾", "click and choose", Ui.Lavender));
            if (multi)
            {
                var m = one("⇧", "Shift / Ctrl + click rows to edit several at once", Ui.Lavender);
                ToolTip.SetTip(m, "Select several channels (Shift + click a range, Ctrl + click single rows, Ctrl + A all). Then a mic, role or 48V chosen on one of them, or set in the bar above the list, goes to all of them.");
                p.Children.Add(m);
            }
            p.Margin = new Thickness(10, 0, 0, 0);
            p.VerticalAlignment = VerticalAlignment.Center; p.MinHeight = 36;
            return p;
        }

        static TextBlock Hint(string t)
        {
            var h = Ui.Text(t, "dim", 12);
            h.Margin = new Thickness(10, 0, 0, 0);
            h.TextWrapping = TextWrapping.Wrap; h.MaxWidth = 620; h.HorizontalAlignment = HorizontalAlignment.Left;
            return h;
        }

        static DataGrid NewGrid()
        {
            return new DataGrid
            {
                AutoGenerateColumns = false, CanUserReorderColumns = false, CanUserSortColumns = false, CanUserResizeColumns = true,
                SelectionMode = DataGridSelectionMode.Extended, HeadersVisibility = DataGridHeadersVisibility.Column, RowHeight = 34,
                Margin = new Thickness(16, 0, 16, 12)
            };
        }

        static DataGridTextColumn TextCol(string header, string path, double width = 0, bool readOnly = false)
        {
            var c = new DataGridTextColumn { Header = Ui.Caps(header, 1.2), Binding = new Binding(path) { Mode = readOnly ? BindingMode.OneWay : BindingMode.TwoWay }, IsReadOnly = readOnly };
            if (width > 0) c.Width = new DataGridLength(width);
            return c;
        }

        static DataGridTemplateColumn TemplateCol<T>(string header, double width, Func<T, Control> make)
        {
            var c = new DataGridTemplateColumn { Header = Ui.Caps(header, 1.2), CellTemplate = new FuncDataTemplate<T>((r, ns) => make(r)) };
            c.Width = width > 0 ? new DataGridLength(width) : new DataGridLength(1, DataGridLengthUnitType.Star);
            return c;
        }

        /// <summary>Channel / aux number chip in the scribble-strip colour.</summary>
        static Control Chip(string numberPath, string brushPath)
        {
            var t = new TextBlock { FontWeight = FontWeight.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontSize = 12.5 };
            t.Bind(TextBlock.TextProperty, new Binding(numberPath) { StringFormat = "{0:00}" });
            var b = new Border { CornerRadius = new CornerRadius(5), MinWidth = 36, Padding = new Thickness(5, 0), Height = 24, Child = t, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(8, 0, 0, 0) };
            if (brushPath.StartsWith("#")) b.Background = new SolidColorBrush(Color.Parse(brushPath));
            else b.Bind(Border.BackgroundProperty, new Binding(brushPath));
            return b;
        }

        static ComboBox SockCombo(List<SockItem> items, string path)
        {
            var cb = new ComboBox { ItemsSource = items, MaxDropDownHeight = 420, VerticalAlignment = VerticalAlignment.Center };
            cb.Classes.Add("cell");
            cb.Bind(SelectingItemsControl.SelectedItemProperty, new Binding(path) { Mode = BindingMode.TwoWay });
            return cb;
        }

        // ------------------------------------------------------------ pages

        ToggleButton _stripKey;
        void ShowStrip(bool on) { if (_stripKey != null) _stripKey.IsChecked = on; }

        Control InputsPage()
        {
            _gIn = NewGrid();
            WireTyped(_gIn);
            TallRows(_gIn);   // a stereo channel is one row, twice as tall
            _gIn.Columns.Add(PickedCol());
            _gIn.Columns.Add(TemplateCol<InRow>("Ch", 70, r => Chip("ChText", "RoleBrush")));
            _gIn.Columns.Add(TypedCol(_gIn, "Name", "Name", 140, o => ((InRow)o).Name, (o, v) => ((InRow)o).Name = v, null,
                "NameR", o => ((InRow)o).NameR, (o, v) => ((InRow)o).NameR = v));
            _gIn.Columns.Add(PickCol("Input", 170, InputCell));
            _gIn.Columns.Add(TemplateCol<InRow>("ST", 60, r =>
            {
                var t = Ui.Toggle("ST", "small");
                t.Bind(ToggleButton.IsCheckedProperty, new Binding("Stereo") { Mode = BindingMode.TwoWay });
                t.HorizontalAlignment = HorizontalAlignment.Center;
                t.Bind(ToolTip.TipProperty, new Binding("RightText"));
                return t;
            }));
            _gIn.Columns.Add(PickCol("Mic", 132, () => new PickCell("Mic", o => _lib.Mics.Where(m => m.Desc.Length > 0).GroupBy(m => m.Desc).Select(g => g.First())
                    .Select(m => new PickItem { Text = m.Desc, Sub = Num.Fmt(m.Gain) + " dB" + (m.Phantom ? " · 48V" : ""), Value = m }),
                (o, it) => { foreach (var r in Targets((InRow)o)) SetMic(r, (MicRule)it.Value); BulkStatus((InRow)o, "mic " + ((MicRule)it.Value).Desc); },
                "+ Add mic preset…", o => AddMicPreset((InRow)o), "no mic")));
            _gIn.Columns.Add(TemplateCol<InRow>("48V", 70, r =>
            {
                var t = Ui.Toggle("48V", "red small");
                t.Bind(ToggleButton.IsCheckedProperty, new Binding("Phantom") { Mode = BindingMode.TwoWay });
                t.HorizontalAlignment = HorizontalAlignment.Center;
                return t;
            }));
            _gIn.Columns.Add(TypedCol(_gIn, "Gain dB", "Gain", 76, o => ((InRow)o).Gain, (o, v) => ((InRow)o).Gain = v, "Analog gain, -20 to +60 dB"));
            _gIn.Columns.Add(TypedCol(_gIn, "HPF Hz", "Hpf", 74, o => ((InRow)o).Hpf, (o, v) => ((InRow)o).Hpf = v, "20 to 1000 Hz, or off"));
            _gIn.Columns.Add(TemplateCol<InRow>("EQ", 92, r => { var m = new MiniEq { Margin = new Thickness(6, 0), VerticalAlignment = VerticalAlignment.Center, Cursor = new Cursor(StandardCursorType.Hand) }; ToolTip.SetTip(m, "Click to edit HPF and EQ in the channel strip"); m.PointerPressed += (s, e) => ShowStrip(true); return m; }));
            _gIn.Columns.Add(PickCol("Role", 112, () => new PickCell("Role", o => _lib.Roles.Select(x => x.Role).Distinct().Select(x => new PickItem { Text = x, Value = x }),
                (o, it) => { foreach (var r in Targets((InRow)o)) RoleChosen(r, (string)it.Value); BulkStatus((InRow)o, "role " + it.Value); }, "+ Add role…", o => AddRole((InRow)o), "none")));
            _gIn.Columns.Add(TypedCol(_gIn, "Notes", "Notes", 0, o => ((InRow)o).Notes, (o, v) => ((InRow)o).Notes = v));
            _gIn.Columns.Add(TemplateCol<InRow>("", 40, r =>
            {
                // amber mark when the analyser wants a look; the text is in the tooltip and the strip
                var t = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = Ui.Amber, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(6, 0),
                    Child = new TextBlock { Text = "!", Foreground = Brushes.Black, FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
                t.Bind(ToolTip.TipProperty, new Binding("Check"));
                t.Bind(Visual.IsVisibleProperty, new Binding("Check") { Converter = StringConverters.IsNotNullOrEmpty });
                return t;
            }));
            _gIn.Columns.Add(BinCol(o => { _gIn.SelectedItem = o; DeleteChannels(); }, "Delete this channel (Delete key deletes the selected channels)"));
            _gIn.ItemsSource = _inRows;
            _gIn.SelectionChanged += (s, e) => { foreach (var r in e.AddedItems.OfType<InRow>()) r.Picked = true; foreach (var r in e.RemovedItems.OfType<InRow>()) r.Picked = false; if (_allBox != null) _allBox.IsChecked = _inRows.Count > 0 && _gIn.SelectedItems.Count == _inRows.Count ? true : _gIn.SelectedItems.Count > 1 ? (bool?)null : false; _strip.Bind(_gIn.SelectedItem as InRow); UpdateBulkBar(); };

            _strip = new StripView(_lib);
            _strip.SetSockets(SockItem.In);
            _strip.Prev += () => MoveSel(-1);
            _strip.Next += () => MoveSel(1);
            _strip.CopyToRole += CopyToRole;
            var side = new ScrollViewer { Content = _strip, Margin = new Thickness(0, 0, 14, 14), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

            var body = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            Grid.SetColumn(_gIn, 0); Grid.SetColumn(side, 1);
            body.Children.Add(_gIn); body.Children.Add(side);

            var stripKey = Ui.Toggle("Channel strip");
            stripKey.IsChecked = false; side.IsVisible = false; _stripKey = stripKey;
            stripKey.MinHeight = 36;
            stripKey.IsCheckedChanged += (s, e) => side.IsVisible = stripKey.IsChecked == true;
            ToolTip.SetTip(stripKey, "Show or hide the channel strip (EQ, gain, HPF of the selected channel)");
            var bar = Toolbar(
                Ui.Key("+ Channel", AddChannel), Ui.Key("Delete", DeleteChannels, "Delete the selected channels"),
                Ui.Key("Channel order…", async () => Status(await ChannelOrder())),
                Ui.Key("Re-apply rules", () => { ReloadLib(); Reanalyze(); }, "Mic gain / 48V and role HPF + EQ from the config files"),
                Ui.Key("Rules folder", OpenConfig, "Mic and instrument rule files"),
                stripKey,
                Legend(true));
            _bulkBar = new Border
            {
                IsVisible = false, Margin = new Thickness(16, 0, 34, 10), Padding = new Thickness(14, 10), CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(Color.FromArgb(40, 0xB9, 0xB9, 0xF2)), BorderBrush = Ui.Lavender, BorderThickness = new Thickness(1)
            };
            return Ui.Dock(Ui.Col(0, bar, _bulkBar), body);
        }

        Control OutputsPage()
        {
            _gOut = NewGrid();
            WireTyped(_gOut);
            TallRows(_gOut);   // a stereo mix is one row, twice as tall
            _gOut.Columns.Add(TemplateCol<OutRow>("Aux", 72, r => Chip("Aux", "#3A4A8C")));
            _gOut.Columns.Add(TypedCol(_gOut, "Name", "Name", 210, o => ((OutRow)o).Name, (o, v) => ((OutRow)o).Name = v, null,
                "NameR", o => ((OutRow)o).NameR, (o, v) => ((OutRow)o).NameR = v));
            _gOut.Columns.Add(TemplateCol<OutRow>("Width", 96, r =>
            {
                var t = Ui.Toggle("Stereo", "small");
                t.Bind(ToggleButton.IsCheckedProperty, new Binding("Stereo") { Mode = BindingMode.TwoWay });
                t.HorizontalAlignment = HorizontalAlignment.Center;
                ToolTip.SetTip(t, "Stereo joins this mix with its L / R partner row (e.g. Drums L + Drums R): one aux, two output sockets");
                return t;
            }));
            _gOut.Columns.Add(TypedCol(_gOut, "Stagebox outs", "Outs", 120, o => ((OutRow)o).Outs, (o, v) => ((OutRow)o).Outs = v, "The list's stagebox output numbers, e.g. 5, 6"));
            _gOut.Columns.Add(PickCol("Output sockets", 400, OutSocketsCell));
            _gOut.Columns.Add(TextCol("Mix type", "Kind", 0, true));
            _gOut.Columns[_gOut.Columns.Count - 1].Width = new DataGridLength(1, DataGridLengthUnitType.Star);
            _gOut.Columns.Add(BinCol(o => { _gOut.SelectedItem = o; DeleteMixes(); }, "Delete this mix (Delete key deletes the selected mixes)"));
            _gOut.ItemsSource = _outRows;
            var bar = Toolbar(Ui.Key("+ Mix", AddMix), Ui.Key("Delete", DeleteMixes, "Delete the selected mixes"),
                              Ui.Key("Aux order…", async () => Status(await AuxOrder())),
                              Legend(),
                              Hint("Stereo joins a mix's L and R rows into one stereo aux. Picking L fills R with the next socket when it is free. The mix type comes from the name."));
            return Ui.Dock(bar, _gOut);
        }

        static readonly IValueConverter MixBack = new FuncValueConverter<string, IBrush>(v =>
        {
            double d;
            if (string.IsNullOrEmpty(v) || v == "off" || !Num.Parse(v, out d)) return Brushes.Transparent;
            double t = Math.Max(0, Math.Min(1, (d + 30) / 30));
            return new SolidColorBrush(Color.FromRgb((byte)(20 + t * 20), (byte)(40 + t * 85), (byte)(60 + t * 120)));
        });
        static readonly IValueConverter MixFore = new FuncValueConverter<string, IBrush>(v =>
        {
            double d;
            if (string.IsNullOrEmpty(v) || v == "off" || !Num.Parse(v, out d)) return new SolidColorBrush(Color.Parse("#4A4E5C"));
            return d >= -3 ? Brushes.White : Ui.Ink;
        });

        Control MixPage()
        {
            _mx = new MixMatrix();
            _mx.Edited += () => _mixEdited = true;
            _mixEmpty = Hint("Open an input and an output list to build the monitor mixes.");
            _mixEmpty.Margin = new Thickness(20);
            _pre = Ui.Toggle("Pre-fader sends", "green");
            _pre.IsChecked = true;
            _pre.MinHeight = 36;
            ToolTip.SetTip(_pre, "On: every aux send is pre-fader, so moving a channel fader does not change the monitor mixes.\nOff: post-fader (the console's default after DEFAULT ALL).");
            _pre.Click += (s, e) => Status("Aux sends will be written " + (_pre.IsChecked == true ? "pre-fader." : "post-fader."));
            Button fold = null;
            fold = Ui.Key("Fold all families", () => { var f = !_mx.AllFolded; _mx.FoldAll(f); fold.Content = f ? "Unfold all families" : "Fold all families"; }, "Fold every instrument family into one row; a folded row trims the whole family");
            var bar = Toolbar(Ui.Key("Rebuild mixes", () => { _mixEdited = false; BuildMix(); Status("Monitor mixes rebuilt from the rules."); }, "Discard edits and rebuild from the rules"), _pre, fold);

            // how to change a level, always in view
            Func<string, string, Control> how = (key, text) =>
            {
                var k = new Border { Background = Ui.Raised, CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 3), Child = new TextBlock { Text = key, FontWeight = FontWeight.SemiBold, FontSize = 12, Foreground = Ui.Lavender } };
                return Ui.Row(7, k, new TextBlock { Text = text, FontSize = 12.5, Foreground = Ui.Ink, VerticalAlignment = VerticalAlignment.Center });
            };
            var tips = new WrapPanel();
            foreach (var c in new[] { how("Wheel", "on a level: ±1 dB (Shift: ½ dB)"), how("Drag ↕", "on a level: up louder, down quieter"), how("Double-click", "type a level"), how("Right-click", "off / 0 dB / presets"), how("Click a family", "fold it; a folded row moves the whole family") })
            { c.Margin = new Thickness(0, 0, 18, 6); tips.Children.Add(c); }
            // colour key of the level cubes
            var ramp = new LinearGradientBrush { StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative) };
            for (int k = 0; k <= 14; k++) { double db = -60 + k * 5; ramp.GradientStops.Add(new GradientStop(MixMatrix.LevelColor(k == 0 ? double.NegativeInfinity : db), k / 14.0)); }
            var key = Ui.Row(7, new TextBlock { Text = "off / −60", FontSize = 12, Foreground = Ui.Dim, VerticalAlignment = VerticalAlignment.Center },
                new Border { Width = 160, Height = 12, CornerRadius = new CornerRadius(3), Background = ramp, VerticalAlignment = VerticalAlignment.Center },
                new TextBlock { Text = "0 dB green · +10 dB red", FontSize = 12, Foreground = Ui.Dim, VerticalAlignment = VerticalAlignment.Center });
            key.Margin = new Thickness(0, 0, 18, 6);
            tips.Children.Add(key);
            var banner = new Border { Background = Ui.Glow(40), BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 9, 14, 3), Margin = new Thickness(16, 0, 16, 10), Child = tips };

            _mxInfo = new TextBlock { Foreground = Ui.Cyan, FontSize = 13, Margin = new Thickness(18, 8, 16, 12), Text = " " };
            _mx.Hover += s => _mxInfo.Text = s ?? " ";

            var vbar = new ScrollBar { Orientation = Orientation.Vertical, AllowAutoHide = false };
            var hbar = new ScrollBar { Orientation = Orientation.Horizontal, AllowAutoHide = false };
            _mx.VBar = vbar; _mx.HBar = hbar;
            vbar.Scroll += (s, e) => _mx.ScrollTo(hbar.Value, vbar.Value);
            hbar.Scroll += (s, e) => _mx.ScrollTo(hbar.Value, vbar.Value);
            var overlay = new Canvas();
            _mx.TypeRequest += (line, col, rect) =>
            {
                var tb = new TextBox { Width = rect.Width, Height = rect.Height, MinHeight = 0, Padding = new Thickness(4, 2), HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, Text = _mx.CellText(line, col) };
                Canvas.SetLeft(tb, rect.X); Canvas.SetTop(tb, rect.Y);
                bool done = false;
                Action<bool> finish = ok => { if (done) return; done = true; if (ok) _mx.SetTyped(line, col, tb.Text); overlay.Children.Remove(tb); _mx.Focus(); };
                tb.KeyDown += (s, e) => { if (e.Key == Key.Enter) { finish(true); e.Handled = true; } else if (e.Key == Key.Escape) { finish(false); e.Handled = true; } };
                tb.LostFocus += (s, e) => finish(true);
                overlay.Children.Add(tb);
                Dispatcher.UIThread.Post(() => { tb.Focus(); tb.SelectAll(); });
            };
            var area = new Grid { RowDefinitions = new RowDefinitions("*,Auto"), ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(16, 0, 10, 0) };
            Grid.SetColumn(vbar, 1); Grid.SetRow(hbar, 1);
            area.Children.Add(_mx); area.Children.Add(overlay); area.Children.Add(vbar); area.Children.Add(hbar); area.Children.Add(_mixEmpty);
            return Ui.Dock(Ui.Col(0, bar, banner), area, _mxInfo);
        }

        Control PatchPage()
        {
            _cbInStart = new IndexPick { Width = 190 };
            _cbOutStart = new IndexPick { Width = 190 };
            FillStarts();
            _gPatch = NewGrid();
            _gPatch.IsReadOnly = true;
            _gPatch.Columns.Add(TextCol("Signal", "Signal", 260, true));
            _gPatch.Columns.Add(TemplateCol<PatchRow>("Socket", 200, r =>
            {
                var t = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0), Text = r == null ? "" : r.Socket };
                if (r != null && r.Socket == "not patched") t.Foreground = Ui.Dim;
                return t;
            }));
            _gPatch.Columns.Add(TextCol("Gain dB", "Gain", 104, true));
            _gPatch.Columns.Add(TemplateCol<PatchRow>("48V", 70, r =>
            {
                var b = new Border { CornerRadius = new CornerRadius(4), Background = Ui.Red, Padding = new Thickness(7, 2), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = "48V", Foreground = Brushes.White, FontWeight = FontWeight.SemiBold, FontSize = 11 } };
                b.IsVisible = r != null && r.Phantom;
                return b;
            }));
            _gPatch.Columns.Add(TemplateCol<PatchRow>("Note", 0, r =>
            {
                var t = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0), Text = r == null ? "" : r.Note };
                if (r != null && r.Note.Contains("twice")) t.Foreground = Ui.Red;
                return t;
            }));
            var bar = Toolbar(
                Ui.Text("Ch 1 starts at", "label"), _cbInStart,
                Ui.Key("Auto patch inputs", () => { int i = Math.Max(0, _cbInStart.SelectedIndex); Patcher.AutoInputs(_inputs, _inSock, i); RefreshInputs(); BuildPatch(); Status("Inputs patched by channel number from " + _cbInStart.SelectedItem + "."); }),
                new Border { Width = 14 },
                Ui.Text("Stagebox out 1 is", "label"), _cbOutStart,
                Ui.Key("Auto patch outputs", () => { int i = Math.Max(0, _cbOutStart.SelectedIndex); Patcher.AutoOutputs(_outputs, _outSock, i); RefreshOutputs(); BuildPatch(); Status("Outputs patched from the list's stagebox numbers, starting at " + _cbOutStart.SelectedItem + "."); }),
                new Border { Width = 14 },
                Ui.Key("Export patch sheet…", ExportPatch, "CSV for the stage crew"),
                Ui.Key("Stageboxes…", EditAudioIo, "Name the racks, set each one's stagebox type and the sockets in use (like Audio I/O on the console)", "lav"));
            var hint = Hint("Patch, gain and 48V are written into the showfile. Change single sockets on the Inputs and Outputs pages or in the channel strip.");
            hint.Margin = new Thickness(16, 0, 16, 10);
            return Ui.Dock(Ui.Col(0, bar, hint), _gPatch);
        }

        Control BuildPage()
        {
            _lblTemplate = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Ui.Cyan };
            _lblStructure = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Ui.Cyan };
            var tpl = Ui.Card(Ui.Col(10, Ui.Text("Template session", "h"), _lblTemplate, Ui.Row(8, Ui.Key("Use another template…", PickTemplate), Ui.Key("Built-in default", () => { _templatePath = Paths.TemplatePath; TemplateChanged(); }))));
            var st = Ui.Card(Ui.Col(10, Ui.Text("Session structure", "h"), _lblStructure, Ui.Key("Session structure…", EditStructure)));
            var proj = Ui.Card(Ui.Col(10, Ui.Text("Project", "h"),
                new TextBlock { Text = "A project keeps everything set up here (lists, mixes, groups, matrix, structure, stageboxes) to reopen later. Undo: Ctrl+Z, redo: Ctrl+Y.", TextWrapping = TextWrapping.Wrap, Foreground = Ui.Dim, FontSize = 12.5 },
                Ui.Row(8, Ui.Key("Open…", () => ImportFile(null), "A list, a project (.r2q) or an existing showfile (.ses) (Ctrl+O)"),
                    Ui.Key("Save project", () => SaveProject(false), "Ctrl+Shift+S"), Ui.Key("Save project as…", () => SaveProject(true)))));

            // what goes into the file: one tile per option, title + what it means
            var tiles = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 10, RowSpacing = 10 };
            Action<string, string, string> opt = (key, text, sub) =>
            {
                var dot = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(2), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 0, 0),
                    Child = new TextBlock { Text = "✓", FontSize = 11, FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
                dot.Classes.Add("dot");
                var words = Ui.Col(2, new TextBlock { Text = text, FontSize = 14, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
                                      new TextBlock { Text = sub, FontSize = 12, TextWrapping = TextWrapping.Wrap, Opacity = 0.75 });
                var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 10 };
                Grid.SetColumn(words, 1);
                g.Children.Add(dot); g.Children.Add(words);
                var t = new ToggleButton { IsChecked = true, Content = g };
                t.Classes.Add("opt");
                _opt[key] = t;
                int i = tiles.Children.Count;
                if (i % 2 == 0) tiles.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                Grid.SetRow(t, i / 2); Grid.SetColumn(t, i % 2);
                tiles.Children.Add(t);
            };
            opt("names", "Channel names", "Every input's name on its strip");
            opt("eq", "HPF and EQ", "From the rules or as you set them");
            opt("patch", "Patch", "Input and output sockets");
            opt("preamp", "Gain and 48V", "On the socket each channel uses");
            opt("auxnames", "Aux names", "Mix names and widths");
            opt("sends", "Monitor mixes", "All aux send levels");
            opt("faders", "Faders at 0 dB", "Inputs and auxes");
            opt("pan", "Pan L / R pairs", "Names ending in L or R");
            opt("title", "Session title", "As set in Session structure");
            var save = Ui.Key("Save showfile (.ses)…", SaveShowfile, "Ctrl+S", "go");
            save.HorizontalAlignment = HorizontalAlignment.Stretch; save.HorizontalContentAlignment = HorizontalAlignment.Center; save.Height = 48; save.FontSize = 15;
            var write = Ui.Card(Ui.Col(14, Ui.Text("Write into the showfile", "h"), tiles, save), 18);

            // the session at a glance
            Func<string, TextBlock, TextBlock, Control, Control> stat = (label, big, sub, extra) =>
            {
                big.FontSize = 38; big.FontWeight = FontWeight.Light; big.Foreground = Ui.Ink; big.Margin = new Thickness(0, 4, 0, 0);
                sub.FontSize = 12.5; sub.Foreground = Ui.Dim; sub.TextWrapping = TextWrapping.Wrap;
                var col = Ui.Col(2, new TextBlock { Text = label, FontSize = 13, Foreground = Ui.Ink }, big, sub);
                if (extra != null) { extra.Margin = new Thickness(0, 10, 0, 0); col.Children.Add(extra); }
                var c = Ui.Card(col, 18);
                c.Background = Ui.CardBg;
                return new Panel { Children = { c, new Border { CornerRadius = new CornerRadius(16), Background = Ui.Glow(55), IsHitTestVisible = false } } };
            };
            _statCh = new TextBlock(); _statChSub = new TextBlock(); _statMix = new TextBlock(); _statMixSub = new TextBlock();
            _statPatch = new TextBlock(); _statPatchSub = new TextBlock(); _statGrp = new TextBlock(); _statGrpSub = new TextBlock();
            _patchBar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Height = 10 };
            var stats = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*,*"), ColumnSpacing = 14 };
            var tiles4 = new[] { stat("Input channels", _statCh, _statChSub, null), stat("Monitor mixes", _statMix, _statMixSub, null), stat("Patched", _statPatch, _statPatchSub, _patchBar), stat("Groups", _statGrp, _statGrpSub, null) };
            for (int k = 0; k < 4; k++) { Grid.SetColumn(tiles4[k], k); stats.Children.Add(tiles4[k]); }

            _log = new TextBox { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap, FontFamily = new FontFamily("Cascadia Mono,Consolas,Menlo,monospace"), FontSize = 12, Foreground = new SolidColorBrush(Color.Parse("#9FE0B0")), BorderThickness = new Thickness(0), Background = Ui.Field, Height = 220 };
            var logCard = Ui.Card(Ui.Col(10, Ui.Text("Write log", "h"), _log), 18);

            var right = Ui.Col(14, proj, tpl, st);
            var mid = new Grid { ColumnDefinitions = new ColumnDefinitions("3*,2*"), ColumnSpacing = 14 };
            Grid.SetColumn(right, 1);
            mid.Children.Add(write); mid.Children.Add(right);
            var page = Ui.Col(14, stats, mid, logCard);
            page.Margin = new Thickness(0, 0, 14, 16);
            return new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }

        TextBlock _statCh, _statChSub, _statMix, _statMixSub, _statPatch, _statPatchSub, _statGrp, _statGrpSub;
        StackPanel _patchBar;

        /// <summary>Build page numbers; the patch bar has one pill per tenth: cyan = patched.</summary>
        void UpdateStats()
        {
            if (_statCh == null) return;
            int st = _inputs.Count(r => r.Stereo), ph = _inputs.Count(r => r.Phantom);
            _statCh.Text = _inputs.Count.ToString();
            _statChSub.Text = st + " stereo · " + ph + " with 48V";
            _statMix.Text = _outputs.Count.ToString();
            _statMixSub.Text = _outputs.Count(o => o.Stereo) + " stereo · " + (_pre.IsChecked == true ? "pre-fader" : "post-fader");
            int need = _inputs.Count + _outputs.Sum(o => o.Stereo ? 2 : 1);
            int done = _inputs.Count(r => r.Socket.Length > 0) + _outputs.Sum(o => o.Sockets.Take(o.Stereo ? 2 : 1).Count(x => x.Length > 0));
            _statPatch.Text = need == 0 ? "–" : done + " / " + need;
            _statPatchSub.Text = need == 0 ? "nothing to patch yet" : need - done == 0 ? "every input and output has a socket" : (need - done) + " not patched yet";
            _patchBar.Children.Clear();
            for (int k = 0; k < 10; k++)
            {
                bool on = need > 0 && done * 10 >= (k + 1) * need;
                _patchBar.Children.Add(new Border { Width = 22, Height = 8, CornerRadius = new CornerRadius(4), Background = on ? Ui.Cyan : Ui.Raised });
            }
            _statGrp.Text = _groups.Count.ToString();
            _statGrpSub.Text = _groups.Count(g => g.Master) > 0 ? "Master + " + (_groups.Count - 1) + " groups" : "groups";
        }

        // ------------------------------------------------------------ sockets

        void LoadSockets()
        {
            try
            {
                var s = LoadTemplate();
                _inSock = Patcher.InputOrder(s.Sockets(false));
                _outSock = Patcher.OutputOrder(s.Sockets(true));
            }
            catch { _inSock = new List<SocketInfo>(); _outSock = new List<SocketInfo>(); }
            ApplyRacks();
        }

        void FillStarts()
        {
            if (_cbInStart == null) return;
            _cbInStart.ItemsSource = _inSock.Select(x => SockItem.Label(x.Name)).ToList();
            _cbOutStart.ItemsSource = _outSock.Select(x => SockItem.Label(x.Name)).ToList();
            if (_inSock.Count > 0) _cbInStart.SelectedIndex = 0;
            if (_outSock.Count > 0) _cbOutStart.SelectedIndex = 0;
        }

        void TemplateChanged()
        {
            LoadSockets();
            FillStarts();
            _strip.SetSockets(SockItem.In);
            RebuildRows();
            BuildPatch();
            UpdateSummary();
        }

        // ------------------------------------------------------------ import

        void ReloadLib() { _lib = LoadLibrary(); _strip.SetLibrary(_lib); }

        async void ImportFile(string f) { await ImportAsync(f); }

        /// <summary>Reads a list, project or showfile; true when something was loaded.</summary>
        async Task<bool> ImportAsync(string f)
        {
            if (f == null)
            {
                var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = "Open a list, a project or a showfile", AllowMultiple = false,
                    FileTypeFilter = new[]
                    {
                        new FilePickerFileType("Lists, projects, showfiles") { Patterns = new[] { "*.pdf", "*.xlsx", "*.xlsm", "*.csv", "*.tsv", "*.txt", "*" + ProjectExt, "*.ses" } },
                        new FilePickerFileType("Rider2Q3 project") { Patterns = new[] { "*" + ProjectExt } },
                        new FilePickerFileType("Quantum3 showfile") { Patterns = new[] { "*.ses" } },
                        FilePickerFileTypes.All
                    }
                });
                if (files == null || files.Count == 0) return false;
                f = files[0].TryGetLocalPath();
                if (f == null) return false;
            }
            if (f.EndsWith(ProjectExt, StringComparison.OrdinalIgnoreCase)) { await OpenProject(f); return true; }
            if (f.EndsWith(".ses", StringComparison.OrdinalIgnoreCase)) { await OpenShowfile(f); return true; }
            try
            {
                Status("Reading " + Path.GetFileName(f) + "…");
                var path = f;
                SplitResult split = null;
                if (f.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                {
                    // PDFs first show the page: the user sees which columns are read as what and can correct it
                    var doc = await Task.Run(() => PdfText.Read(path));
                    if (doc.Runs.Count > 0)
                    {
                        var regions = await Task.Run(() => PdfLayout.Auto(doc));
                        var pk = new PdfPicker(doc, regions, Path.GetFileName(f));
                        if (!await pk.ShowDialog<bool>(this)) { Status("Import cancelled."); return false; }
                        if (!pk.UseClassic) split = PdfLayout.ToSplit(doc, pk.Regions);
                    }
                }
                if (split == null) split = await Task.Run(() => SectionSplitter.Split(path));
                if (split.All.Count == 0 || split.All.All(r => r.All(c => string.IsNullOrWhiteSpace(c))))
                {
                    Status(Path.GetFileName(f) + ": no text found." + (f.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ? " A scanned PDF has no text layer: export the list from Excel or Sheets instead." : ""), true);
                    return false;
                }
                bool took = await Take(split, Path.GetFileName(f));
                if (took && string.IsNullOrEmpty(_title)) { _title = Path.GetFileNameWithoutExtension(f); UpdateSummary(); }
                return took;
            }
            catch (Exception ex) { await Error(ex); return false; }
        }

        async void PasteAny()
        {
            var text = Clipboard == null ? null : await Clipboard.GetTextAsync();
            if (string.IsNullOrWhiteSpace(text)) { Status("The clipboard has no text. Copy the list cells in Excel or Sheets first.", true); return; }
            await Take(SectionSplitter.SplitRows(TableReader.Parse(text, null)), "clipboard");
        }

        /// <summary>Imports a split file; asks only when it holds both lists (or nothing was recognised).</summary>
        async Task<bool> Take(SplitResult split, string source)
        {
            // always show the import window: column mapping, in / out / skip per row, and cell fixes happen there
            var d = new ImportDialog(split, source);
            if (!await d.ShowDialog<bool>(this)) { Status("Import cancelled."); return false; }
            bool useIn = d.ImportInputs && split.Inputs.Count > 0, useOut = d.ImportOutputs && split.Outputs.Count > 0;
            if (useIn) LoadInputs(split.Inputs, d.InCols, d.JoinPairs, d.Renumber);
            if (useOut) LoadOutputs(split.Outputs, d.OutCols, d.JoinPairs);
            _plan = null;
            _mixEdited = false;
            BuildMix();
            BuildPatch();
            UpdateSummary();
            ShowPage(0);
            if (_inRows.Count > 0) _gIn.SelectedIndex = 0;
            Status(string.Format("{0}: {1} inputs, {2} output mixes. {3} channel(s) need a look (Check column).", source, _inputs.Count, _outputs.Count, _inputs.Count(r => r.Check.Length > 0)));
            return true;
        }

        public void LoadInputs(List<string[]> rows, int[] cols = null, bool join = false, bool renumber = false)
        {
            _inputs = ListParser.ParseInputs(rows, cols, renumber);
            foreach (var r in _inputs) Analyzer.Apply(r, _lib);
            Patcher.AutoInputs(_inputs, _inSock, Math.Max(0, _cbInStart.SelectedIndex));
            _pairs.Clear();
            if (join) StereoPairs.JoinInputs(_inputs);   // after patching: each channel keeps the input its list row had
            RebuildInputRows();
        }

        public void LoadOutputs(List<string[]> rows, int[] cols = null, bool join = false)
        {
            _outputs = ListParser.ParseOutputs(rows, cols);
            Patcher.AutoOutputs(_outputs, _outSock, Math.Max(0, _cbOutStart.SelectedIndex));
            _outPairs.Clear();
            if (join) StereoPairs.JoinOutputs(_outputs);
            RebuildOutputRows();
        }

        void Reanalyze()
        {
            foreach (var r in _inputs) Analyzer.Apply(r, _lib);
            RefreshInputs();
            _mixEdited = false; BuildMix();
            Status("Rules re-applied from the config files.");
        }

        // ------------------------------------------------------------ rows

        void RebuildRows() { RebuildInputRows(); RebuildOutputRows(); }

        void RebuildInputRows()
        {
            var sel = _gIn.SelectedIndex;
            _inRows.Clear();
            _gIn.ItemsSource = null;
            foreach (var r in _inputs) { var v = new InRow(r); v.Edited += InputEdited; _inRows.Add(v); }
            _gIn.ItemsSource = _inRows;
            if (_inRows.Count > 0) { _gIn.SelectedIndex = Math.Max(0, Math.Min(_inRows.Count - 1, sel)); _gIn.ScrollIntoView(_gIn.SelectedItem, null); }
            _strip.Bind(_gIn.SelectedItem as InRow);
        }

        void RebuildOutputRows()
        {
            _outRows.Clear();
            _gOut.ItemsSource = null;
            foreach (var o in _outputs) { var v = new OutRow(o) { Kind = KindOf(o) }; v.Edited += OutputEdited; _outRows.Add(v); }
            _gOut.ItemsSource = _outRows;
        }

        void RefreshInputs() { foreach (var r in _inRows) r.Refresh(); _strip.Bind(_strip.Row); }
        void RefreshOutputs() { foreach (var r in _outRows) r.Refresh(); }

        string KindOf(OutputRow o)
        {
            string role, num; List<string> tok;
            var kind = MixEngine.ClassifyAux(o.Name, _lib, out role, out num, out tok);
            return kind + (role != "" ? " (" + role + (num != "" ? " " + num : "") + ")" : tok.Count > 0 ? " (" + string.Join(" ", tok) + ")" : "");
        }

        // ---- multiple selection: one edit, every selected channel ----
        CheckBox _allBox;

        /// <summary>First column: a tick box per row showing it is selected. Ticking adds the row to the selection (others stay); the header box selects all or none.</summary>
        DataGridTemplateColumn PickedCol()
        {
            _allBox = new CheckBox { IsThreeState = false, MinWidth = 0, Padding = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Center };
            ToolTip.SetTip(_allBox, "Select all channels / none");
            _allBox.Click += (s, e) =>
            {
                if (_gIn.SelectedItems.Count == _inRows.Count) _gIn.SelectedItem = null; else _gIn.SelectAll();
            };
            var c = new DataGridTemplateColumn
            {
                Header = _allBox, Width = new DataGridLength(44), CanUserSort = false, CanUserResize = false,
                CellTemplate = new FuncDataTemplate<InRow>((r, ns) =>
                {
                    var cb = new CheckBox { MinWidth = 0, Padding = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                    cb.Bind(ToggleButton.IsCheckedProperty, new Binding("Picked") { Mode = BindingMode.OneWay });
                    ToolTip.SetTip(cb, "Tick several channels to set mic, 48V, gain, HPF, role or notes on all of them at once");
                    cb.Click += (s, e) =>
                    {
                        var row = cb.DataContext as InRow;
                        if (row == null) return;
                        if (_gIn.SelectedItems.Contains(row)) _gIn.SelectedItems.Remove(row); else _gIn.SelectedItems.Add(row);
                        cb.IsChecked = row.Picked;
                    };
                    return cb;
                })
            };
            return c;
        }

        Border _bulkBar;
        bool _fanning;

        List<InRow> SelectedIns() { return _gIn == null ? new List<InRow>() : _gIn.SelectedItems.OfType<InRow>().ToList(); }

        /// <summary>The rows an edit on <paramref name="r"/> goes to: the whole selection when r is part of a multiple selection, else r alone.</summary>
        List<InRow> Targets(InRow r)
        {
            var sel = SelectedIns();
            return sel.Count > 1 && sel.Contains(r) ? sel : new List<InRow> { r };
        }

        void SetMic(InRow r, MicRule m) { r.R.Gain = m.Gain; r.R.Phantom = m.Phantom; r.Mic = m.Desc; r.Refresh(); }

        void BulkStatus(InRow r, string what)
        {
            int n = Targets(r).Count;
            if (n > 1) Status(n + " channels set to " + what + ".");
        }

        /// <summary>48V, gain, HPF and notes changed on one selected row go to the other selected rows too.</summary>
        void Fan(InRow src, string prop)
        {
            if (_fanning || (prop != "Phantom" && prop != "Gain" && prop != "Hpf" && prop != "Notes")) return;
            var to = Targets(src);
            if (to.Count < 2) return;
            _fanning = true;
            try
            {
                foreach (var t in to)
                {
                    if (t == src) continue;
                    if (prop == "Phantom") t.Phantom = src.Phantom;
                    else if (prop == "Gain") t.Gain = src.Gain;
                    else if (prop == "Hpf") t.Hpf = src.Hpf;
                    else t.Notes = src.Notes;
                }
            }
            finally { _fanning = false; }
            UpdateBulkBar();
        }

        /// <summary>Shown while two or more channels are selected: set mic, 48V, gain, HPF, role or notes on all of them at once.
        /// Blank fields mean the selected channels differ.</summary>
        void UpdateBulkBar()
        {
            if (_bulkBar == null) return;
            var sel = SelectedIns();
            _bulkBar.IsVisible = sel.Count > 1;
            if (sel.Count < 2) { _bulkBar.Child = null; return; }
            Func<Func<InRow, string>, string> same = f => sel.Select(f).Distinct().Count() == 1 ? f(sel[0]) : null;   // null = the selected channels differ
            Func<string, Control, Control> field = (label, c) =>
                Ui.Row(8, new TextBlock { Text = label, Foreground = Ui.Label, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center }, c);
            Func<string, double, string, Action<InRow, string>, TextBox> box = (text, w, tip, set) =>
            {
                var tb = new TextBox { Text = text ?? "", Width = w, Watermark = text == null ? "mixed" : null, VerticalAlignment = VerticalAlignment.Center };
                ToolTip.SetTip(tb, tip + ". Enter sets it on every selected channel.");
                Action commit = () =>
                {
                    var v = (tb.Text ?? "").Trim();
                    if (v.Length == 0 || v == (text ?? "")) return;
                    _fanning = true;
                    try { foreach (var r in SelectedIns()) set(r, v); } finally { _fanning = false; }
                    Status(sel.Count + " channels set.");
                    UpdateBulkBar();
                };
                tb.KeyDown += (s, e) => { if (e.Key == Key.Enter) { e.Handled = true; commit(); } };
                tb.LostFocus += (s, e) => commit();
                return tb;
            };

            var mic = PickCell.ForValue(() => same(r => r.Mic) ?? "", () => _lib.Mics.Where(m => m.Desc.Length > 0).GroupBy(m => m.Desc).Select(g => g.First())
                    .Select(m => new PickItem { Text = m.Desc, Sub = Num.Fmt(m.Gain) + " dB" + (m.Phantom ? " · 48V" : ""), Value = m }),
                it => { foreach (var r in SelectedIns()) SetMic(r, (MicRule)it.Value); Status(sel.Count + " channels set to mic " + it.Text + "."); UpdateBulkBar(); }, same(r => r.Mic) == null ? "mixed" : "no mic");
            mic.Width = 150;
            var role = PickCell.ForValue(() => same(r => r.Role) ?? "", () => _lib.Roles.Select(x => x.Role).Distinct().Select(x => new PickItem { Text = x, Value = x }),
                it => { foreach (var r in SelectedIns()) RoleChosen(r, (string)it.Value); Status(sel.Count + " channels set to role " + it.Text + "."); UpdateBulkBar(); }, same(r => r.Role) == null ? "mixed" : "none");
            role.Width = 120;

            var p48 = Ui.Toggle("48V", "red small");
            p48.IsChecked = sel.All(r => r.Phantom);
            ToolTip.SetTip(p48, sel.All(r => r.Phantom) ? "48V is on for all selected channels" : sel.Any(r => r.Phantom) ? "48V is on for some selected channels; click to turn it on for all" : "48V is off for all selected channels");
            p48.IsCheckedChanged += (s, e) =>
            {
                bool on = p48.IsChecked == true;
                _fanning = true;
                try { foreach (var r in SelectedIns()) r.Phantom = on; } finally { _fanning = false; }
            };

            var gain = box(same(r => r.Gain), 60, "Analog gain, -20 to +60 dB", (r, v) => r.Gain = v);
            var hpf = box(same(r => r.Hpf), 60, "HPF, 20 to 1000 Hz, or off", (r, v) => r.Hpf = v);
            var notes = box(same(r => r.Notes), 180, "Notes", (r, v) => r.Notes = v);

            var count = new TextBlock { Text = sel.Count + " channels selected", FontWeight = FontWeight.SemiBold, Foreground = Ui.Ink, FontSize = 13.5, VerticalAlignment = VerticalAlignment.Center };
            var clear = Ui.Key("Select one", () => _gIn.SelectedItem = SelectedIns().FirstOrDefault(), "Keep only the first selected channel", "quiet");
            var wrap = new WrapPanel { Orientation = Orientation.Horizontal };
            foreach (var c in new Control[] { count, field("Mic", mic), p48, field("Gain", gain), field("HPF", hpf), field("Role", role), field("Notes", notes), clear })
            {
                c.Margin = new Thickness(0, 2, 18, 2); c.VerticalAlignment = VerticalAlignment.Center;
                wrap.Children.Add(c);
            }
            _bulkBar.Child = wrap;
        }

        void InputEdited(InRow row, string prop)
        {
            Fan(row, prop);
            if (prop == "Mic")
            {
                var m = _lib.MatchMic(row.R.Mic);
                if (m != null && !_strip.IsKeyboardFocusWithin) { row.R.Gain = m.Gain; row.R.Phantom = m.Phantom; row.Refresh(); }
            }
            if (prop == "Name" && (row.R.Role == "" || row.R.Role == "default")) { Analyzer.Apply(row.R, _lib); row.Refresh(); }
            if (prop == "Stereo") StereoToggled(row);
            if (_strip.Row == row && !_strip.IsKeyboardFocusWithin) _strip.Bind(row);
            if (prop == "Name" || prop == "Role" || prop == "Ch") BuildMix(_mixEdited ? MixCells() : null);
            UpdateSummary();
        }

        void OutputEdited(OutRow row, string prop)
        {
            if (prop == "Stereo") StereoOutToggled(row);
            if (prop == "Name") row.Kind = KindOf(row.R);
            // typed / loaded levels survive a rename or width change (only the headers change)
            if (prop == "Name" || prop == "Stereo") BuildMix(_mixEdited ? MixCells() : null);
            UpdateSummary();
        }

        void MoveSel(int by)
        {
            if (_inRows.Count == 0) return;
            int i = Math.Max(0, Math.Min(_inRows.Count - 1, Math.Max(0, _gIn.SelectedIndex) + by));
            _gIn.SelectedIndex = i;
            _gIn.ScrollIntoView(_gIn.SelectedItem, null);
        }

        void CopyToRole()
        {
            var src = _strip.Row;
            if (src == null) return;
            int n = 0;
            foreach (var r in _inRows)
            {
                if (r == src || r.R.Role != src.R.Role) continue;
                r.R.Hpf = src.R.Hpf; r.R.Eq = src.R.Eq; r.Refresh(); n++;
            }
            Status("HPF and EQ copied to " + n + " other '" + src.R.Role + "' channel(s).");
        }

        void AddChannel()
        {
            int ch = _inputs.Count == 0 ? 1 : _inputs.Max(x => x.Ch) + 1;
            var r = new InputRow { Ch = ch, Name = "Ch " + ch };
            if (ch - 1 < _inSock.Count) r.Socket = _inSock[ch - 1].Name;
            Analyzer.Apply(r, _lib);
            _inputs.Add(r);
            RebuildInputRows();
            _gIn.SelectedIndex = _inRows.Count - 1;
            _gIn.ScrollIntoView(_gIn.SelectedItem, null);
            BuildMix(_mixEdited ? MixCells() : null);   // the new channel's row comes from the rules
            UpdateSummary();
        }

        void DeleteChannels()
        {
            var sel = _gIn.SelectedItems.OfType<InRow>().ToList();
            if (sel.Count == 0) return;
            var gone = new HashSet<InputRow>(sel.Select(r => r.R));
            var keep = _mixEdited ? MixCells().Where((c, i) => i < _inputs.Count && !gone.Contains(_inputs[i])).ToArray() : null;
            // remove in place: the list keeps its scroll position and the next row takes the selection
            int at = sel.Select(r => _inRows.IndexOf(r)).Where(k => k >= 0).DefaultIfEmpty(0).Min();
            foreach (var r in sel) { _inputs.Remove(r.R); _inRows.Remove(r); }
            if (_inRows.Count > 0) _gIn.SelectedIndex = Math.Min(at, _inRows.Count - 1);
            _strip.Bind(_gIn.SelectedItem as InRow);
            BuildMix(keep);
            UpdateSummary();
            Status(sel.Count + " channel(s) deleted.");
        }

        async Task<string> ChannelOrder()
        {
            if (_inputs.Count == 0) return "Import an input list first.";
            var d = new OrderDialog("Channel order", _inputs.Count, i => "Ch " + _inputs[i].Ch + "    " + _inputs[i].Name, "Select a source and move it (Alt+Up / Alt+Down). Channel numbers stay in sequence.");
            if (!await d.ShowDialog<bool>(this)) return "Channel order unchanged.";
            var chans = _inputs.Select(r => r.Ch).OrderBy(c => c).ToList();
            var re = d.Order.Select(i => _inputs[i]).ToList();
            for (int k = 0; k < re.Count; k++) re[k].Ch = chans[k];
            _inputs = re;
            RebuildInputRows(); _mixEdited = false; BuildMix(); BuildPatch();
            return "Channel order changed (monitor mixes rebuilt).";
        }

        void AddMix()
        {
            _outputs.Add(new OutputRow { Mix = _outputs.Count == 0 ? 1 : _outputs.Max(o => o.Mix) + 1, Name = "Mix " + (_outputs.Count + 1) });
            RebuildOutputRows(); _mixEdited = false; BuildMix(); UpdateSummary();
        }

        void DeleteMixes()
        {
            var sel = _gOut.SelectedItems.OfType<OutRow>().ToList();
            if (sel.Count == 0) return;
            // typed levels of the other mixes survive (drop the deleted mixes' columns)
            var goneIdx = new HashSet<int>(sel.Select(o => _outputs.IndexOf(o.R)));
            var keep = _mixEdited ? MixCells().Select(c => c.Where((v, m) => !goneIdx.Contains(m)).ToArray()).ToArray() : null;
            int at = sel.Select(o => _outRows.IndexOf(o)).Where(k => k >= 0).DefaultIfEmpty(0).Min();
            foreach (var o in sel) { _outputs.Remove(o.R); _outRows.Remove(o); }
            if (_outRows.Count > 0) _gOut.SelectedIndex = Math.Min(at, _outRows.Count - 1);
            BuildMix(keep); UpdateSummary();
            Status(sel.Count + " mix(es) deleted.");
        }

        async Task<string> AuxOrder()
        {
            if (_outputs.Count == 0) return "Import an output list first.";
            var d = new OrderDialog("Aux order", _outputs.Count, i => _outputs[i].Name + (_outputs[i].Stereo ? "   (stereo)" : ""), "Mono mixes take the first auxes and stereo mixes follow (Quantum3 order).");
            if (!await d.ShowDialog<bool>(this)) return "Aux order unchanged.";
            _outputs = d.Order.Select(i => _outputs[i]).ToList();
            for (int k = 0; k < _outputs.Count; k++) _outputs[k].Mix = k + 1;
            RebuildOutputRows(); _mixEdited = false; BuildMix(); BuildPatch();
            return "Aux order changed (monitor mixes rebuilt).";
        }

        // ------------------------------------------------------------ mixes + patch

        /// <param name="keep">typed levels to show instead of the rules' (from a project or undo); used only when its size fits</param>
        void BuildMix(string[][] keep = null)
        {
            if (_mx == null) return;
            var sends = MixEngine.Generate(_inputs, _outputs, _lib);
            // a kept row is used when it has one cell per mix; other rows (e.g. a new channel) come from the rules
            if (keep != null && !keep.Any(k => k != null && k.Length == _outputs.Count)) { keep = null; _mixEdited = false; }
            var rows = new ObservableCollection<MixRow>();
            for (int i = 0; i < _inputs.Count; i++)
            {
                var cells = new string[_outputs.Count];
                bool kept = keep != null && i < keep.Length && keep[i] != null && keep[i].Length == _outputs.Count;
                for (int m = 0; m < _outputs.Count; m++) cells[m] = kept ? keep[i][m] : double.IsNegativeInfinity(sends[i, m]) ? "off" : sends[i, m].ToString("0", CultureInfo.InvariantCulture);
                rows.Add(new MixRow(_inputs[i].Ch, _inputs[i].ConsoleName(), new SolidColorBrush(Ui.RoleColor(_inputs[i].Role)), cells));
            }
            _mixRows = rows;
            _mx.SetData(rows.ToList(), _outputs.ToList(), _inputs.Select(r => r.Role).ToList());
            _mixEmpty.IsVisible = rows.Count == 0 || _outputs.Count == 0;
        }

        double[,] ReadMix()
        {
            var res = new double[_inputs.Count, _outputs.Count];
            for (int i = 0; i < _inputs.Count; i++)
                for (int m = 0; m < _outputs.Count; m++)
                {
                    double d = MixEngine.Off;
                    if (i < _mixRows.Count && m < _mixRows[i].Count && !Num.Parse(_mixRows[i][m], out d)) d = MixEngine.Off;
                    res[i, m] = d;
                }
            return res;
        }

        void BuildPatch()
        {
            if (_gPatch == null) return;
            _gPatch.ItemsSource = Patcher.Lines(_inputs, _outputs).Select(l => new PatchRow
            {
                Signal = l.What, Socket = l.Socket.Length > 0 ? SockItem.Label(l.Socket) : "not patched",
                Gain = l.Output ? "" : l.Gain.ToString("0.#", CultureInfo.InvariantCulture), Phantom = !l.Output && l.Phantom, Output = l.Output, Note = l.Note ?? ""
            }).ToList();
        }

        async void ExportPatch()
        {
            var f = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Patch sheet", SuggestedFileName = (_title.Length > 0 ? _title : "patch") + " patch.csv", DefaultExtension = "csv",
                FileTypeChoices = new[] { new FilePickerFileType("CSV") { Patterns = new[] { "*.csv" } } }
            });
            var path = f == null ? null : f.TryGetLocalPath();
            if (path == null) return;
            var sb = new StringBuilder("Signal;Socket;Gain dB;48V;Note\r\n");
            foreach (var l in Patcher.Lines(_inputs, _outputs))
                sb.AppendLine(string.Join(";", l.What, l.Socket.Length > 0 ? SockItem.Label(l.Socket) : "not patched", l.Output ? "" : l.Gain.ToString("0.#", CultureInfo.InvariantCulture), !l.Output && l.Phantom ? "ON" : "", l.Note));
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
            Status("Patch sheet saved: " + path);
        }

        // ------------------------------------------------------------ showfile

        Q3Session LoadTemplate()
        {
            if (!File.Exists(_templatePath)) throw new FileNotFoundException("Template session not found: " + _templatePath);
            var s = Q3Session.Load(_templatePath);
            ConformBuiltRacks(s, null);
            return s;
        }

        SessionPlan _tplPlan; string _tplPlanPath;
        SessionPlan TemplatePlan()
        {
            if (_tplPlan != null && _tplPlanPath == _templatePath) return _tplPlan;
            try { _tplPlan = ShowfileWriter.PlanOf(LoadTemplate()); }
            catch { _tplPlan = new SessionPlan(); }
            _tplPlanPath = _templatePath;
            return _tplPlan;
        }

        int _tplRate; string _tplRatePath;
        /// <summary>The rate the file will have: the user's choice, else the template's.</summary>
        int Rate()
        {
            if (_rate > 0) return _rate;
            if (_tplRatePath != _templatePath) { try { _tplRate = LoadTemplate().SampleRate; } catch { _tplRate = 0; } _tplRatePath = _templatePath; }
            return _tplRate > 0 ? _tplRate : 48000;
        }

        public SessionPlan CurrentPlan() { return _plan ?? SessionPlan.Suggest(_inputs, _outputs, TemplatePlan()); }

        void UpdateSummary()
        {
            if (_infoSession == null) return;
            UpdateStats();
            var p = CurrentPlan();
            _infoSession.Text = _title.Length > 0 ? _title : "untitled";
            _infoList.Text = string.Format("{0} inputs, {1} mixes ({2} stereo)", _inputs.Count, _outputs.Count, _outputs.Count(o => o.Stereo));
            var wide = (p.GroupLcr > 0 ? "+" + p.GroupLcr + " LCR" : "") + (p.GroupLcrs > 0 ? "+" + p.GroupLcrs + " LCRS" : "") + (p.Group51 > 0 ? "+" + p.Group51 + " 5.1" : "");
            _infoConsole.Text = (Rate() / 1000) + " kHz, " + string.Format("{0} ch, {1}+{2} aux, {3}+{4}{5} grp, {6} spare busses{7}", p.Inputs, p.MonoAux, p.StereoAux, p.GroupMono, p.GroupStereo, wide, p.SpareBusses(), _plan == null ? " (auto)" : " (set by you)");
            bool builtIn = _templatePath == Paths.TemplatePath;
            _infoTemplate.Text = builtIn ? "built-in default (Quantum3 v22)" : Path.GetFileName(_templatePath);
            if (_lblStructure != null)
            {
                _lblStructure.Text = string.Format("{0} inputs, {1} mono + {2} stereo auxes, {3} + {4} groups{5}", p.Inputs, p.MonoAux, p.StereoAux, p.GroupMono, p.GroupStereo, _plan == null ? "  (from the list)" : "  (set by you)");
                _lblTemplate.Text = builtIn ? "Built-in DEFAULT ALL session (Quantum3 v22)" : _templatePath;
            }
        }

        async void PickTemplate()
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Template session", FileTypeFilter = new[] { new FilePickerFileType("Quantum3 session") { Patterns = new[] { "*.ses" } } } });
            var path = files == null || files.Count == 0 ? null : files[0].TryGetLocalPath();
            if (path == null) return;
            try { Q3Session.Load(path); _templatePath = path; TemplateChanged(); Status("Template: " + path); }
            catch (Exception ex) { await Error(ex); }
        }

        async void EditStructure()
        {
            var tpl = TemplatePlan();
            var suggested = _inputs.Count > 0 || _outputs.Count > 0 ? SessionPlan.Suggest(_inputs, _outputs, tpl) : null;
            var plan = CurrentPlan();
            var d = new StructureDialog(plan, suggested, _title, Rate(), ChannelItems(plan.Inputs), _outputs.Select((o, i) => new StructItem(i, o.Name, o.Stereo)).ToList(), _structKeys);
            if (!await d.ShowDialog<bool>(this)) return;
            _structKeys = d.Keys;
            _plan = d.Plan;
            _title = d.SessionTitle;
            _rate = d.SampleRate;
            if (d.AuxSendsPre.HasValue) _pre.IsChecked = d.AuxSendsPre.Value;
            bool chs = ApplyChannels(d.Channels), auxes = ApplyAuxes(d.Auxes);
            if (chs) RebuildInputRows();
            if (auxes) RebuildOutputRows();
            if (chs || auxes) { _mixEdited = false; BuildMix(); BuildPatch(); }
            UpdateSummary();
            Status("Session structure set." + (chs || auxes ? " Channel / aux order changed: monitor mixes rebuilt." : ""));
        }

        /// <summary>Inputs by channel position for the Session Structure order list (gaps = empty channels; rows without a usable number go last).</summary>
        List<StructItem> ChannelItems(int count)
        {
            var at = new Dictionary<int, int>(); var rest = new List<int>();
            for (int i = 0; i < _inputs.Count; i++) { int c = _inputs[i].Ch; if (c > 0 && !at.ContainsKey(c)) at[c] = i; else rest.Add(i); }
            int n = Math.Max(count, at.Count == 0 ? 0 : at.Keys.Max());
            var l = new List<StructItem>();
            var blankSt = _plan != null ? _plan.StereoChannels : new List<int>();
            for (int c = 1; c <= n; c++) { int i; l.Add(at.TryGetValue(c, out i) ? new StructItem(i, _inputs[i].Name, _inputs[i].Stereo) : StructItem.Blank(blankSt.Contains(c))); }
            foreach (var i in rest) l.Add(new StructItem(i, _inputs[i].Name, _inputs[i].Stereo));
            return l;
        }

        /// <summary>Channel n = line n of the dialog's list; empty lines stay empty channels. False when nothing moved.</summary>
        bool ApplyChannels(List<StructItem> items)
        {
            var rows = new List<InputRow>(); var ch = new List<int>();
            var st = new List<bool>();
            for (int k = 0; k < items.Count; k++) if (items[k].Src >= 0) { rows.Add(_inputs[items[k].Src]); ch.Add(k + 1); st.Add(items[k].Stereo); }
            bool changed = rows.Count != _inputs.Count;
            for (int k = 0; k < rows.Count; k++) if (rows[k].Ch != ch[k] || rows[k].Stereo != st[k]) changed = true;
            if (!changed) return false;
            for (int k = 0; k < rows.Count; k++) { rows[k].Ch = ch[k]; rows[k].Stereo = st[k]; }
            _inputs = rows;
            return true;
        }

        /// <summary>Auxes are filled in list order (mono first, then stereo). An empty line before a mix becomes an empty mix so the ones after it keep their aux.</summary>
        bool ApplyAuxes(List<StructItem> items)
        {
            var outs = new List<OutputRow>();
            foreach (var stereo in new[] { false, true })
            {
                var part = items.Where(i => i.Stereo == stereo).ToList();
                int last = part.FindLastIndex(i => i.Src >= 0);
                for (int k = 0; k <= last; k++)
                    outs.Add(part[k].Src >= 0 ? _outputs[part[k].Src] : new OutputRow { Name = "Aux " + (items.IndexOf(part[k]) + 1), StereoOverride = stereo });
            }
            bool changed = outs.Count != _outputs.Count
                || !outs.Where(o => !o.Stereo).SequenceEqual(_outputs.Where(o => !o.Stereo))
                || !outs.Where(o => o.Stereo).SequenceEqual(_outputs.Where(o => o.Stereo));
            if (!changed) return false;
            for (int k = 0; k < outs.Count; k++) outs[k].Mix = k + 1;
            _outputs = outs;
            return true;
        }

        async void SaveShowfile()
        {
            if (_inputs.Count == 0 && _outputs.Count == 0) { Status("Nothing to write yet: import an input list first.", true); return; }
            var name = string.Join("_", (_title.Length > 0 ? _title : "showfile").Split(Path.GetInvalidFileNameChars()));
            var f = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Save Quantum3 showfile", SuggestedFileName = name + ".ses", DefaultExtension = "ses",
                FileTypeChoices = new[] { new FilePickerFileType("Quantum3 session") { Patterns = new[] { "*.ses" } } }
            });
            var path = f == null ? null : f.TryGetLocalPath();
            if (path == null) return;
            try
            {
                WriteShowfile(path);
                Status("Showfile saved: " + path + ". Copy it to the console's Projects folder (or a USB stick) and load it.");
            }
            catch (Exception ex) { await Error(ex); }
        }

        Avalonia.Controls.Primitives.ToggleButton _pre;
        HashSet<string> _structKeys = new HashSet<string>();   // Session Structure initial-state keys that are lit
        List<GroupRow> _groups = new List<GroupRow> { new GroupRow { Name = "Master", Stereo = true, Master = true } };
        MatrixSetup _matrix = new MatrixSetup();

        bool On(string key) { ToggleButton t; return !_opt.TryGetValue(key, out t) || t.IsChecked == true; }

        /// <summary>The Save path without the file picker.</summary>
        public void WriteShowfile(string path)
        {
            ReloadLib();
            var s = LoadTemplate();
            var opt = new WriteOptions
            {
                Names = On("names"), Eq = On("eq"), Faders = On("faders"), Pan = On("pan"), AuxNames = On("auxnames"), AuxSends = On("sends"),
                Patch = On("patch"), Preamp = On("preamp"),
                SampleRate = _rate,
                PreFaderSends = _pre.IsChecked == true,
                DirectOutsPre = _structKeys.Contains("directpre"),
                AutoAuxOuts = _structKeys.Contains("aux.auto"), AutoGroupOuts = _structKeys.Contains("grp.auto"),
                AutoMatrixOuts = _structKeys.Contains("mo.auto"), AutoMatrixIns = _structKeys.Contains("mi.auto"),
                ClearInputs = _structKeys.Contains("in.clear"), AutoInputs = _structKeys.Contains("in.auto"),
                ClearAuxes = _structKeys.Contains("aux.clear"), ClearGroups = _structKeys.Contains("grp.clear"),
                RackDefault = _structKeys.Contains("sdrack"),
                Title = On("title") ? (_title.Length > 0 ? _title : Path.GetFileNameWithoutExtension(path)) : null
            };
            var sends = _mixEdited ? ReadMix() : MixEngine.Generate(_inputs, _outputs, _lib);
            var log = ShowfileWriter.Apply(s, CurrentPlan(), _inputs, _outputs, sends, opt, _groups, _matrix);
            var tmp = path + ".tmp";
            s.Save(tmp);
            Q3Session.Load(tmp);   // re-parse what we wrote before replacing anything
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
            Log("---- " + path);
            foreach (var l in log) Log(l);
        }

        // ------------------------------------------------------------ misc

        async void OpenConfig()
        {
            try { await Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(_configDir)); }
            catch (Exception ex) { await Error(ex); }
        }

        void Log(string s)
        {
            if (_log == null) return;
            var t = _log.Text ?? "";
            if (t.Length > 400000) t = "";
            _log.Text = t + DateTime.Now.ToString("HH:mm:ss") + "  " + s + Environment.NewLine;
            _log.CaretIndex = _log.Text.Length;
        }

        void Status(string s, bool warn = false)
        {
            if (s == null) return;
            _status.Text = s;
            _status.Foreground = warn ? Ui.Red : Ui.Ink;
        }

        Task Error(Exception ex)
        {
            Status("Error: " + ex.Message, true);
            return Alert.Show(this, "Rider2Q3", ex.Message);
        }
    }
}
