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

namespace List2DiGiCo.App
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

        DataGrid _gIn, _gOut, _gPatchIn, _gPatchOut;
        List<InputRow> _mixInRef = new List<InputRow>();
        List<OutputRow> _mixOutRef = new List<OutputRow>();
        Expander _logExpander;
        Grid _patchProgress;
        MixFaders _mx;
        StripView _strip;
        IndexPick _cbInStart, _cbOutStart;
        TextBox _log;
        TextBlock _status, _infoPillText, _lblStructure, _lblTemplate, _mixEmpty;
        Border _infoPill;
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
            ExtendClientAreaTitleBarHeightHint = TopBarHeight;
            Width = 1520; Height = 960; MinWidth = 1120; MinHeight = 700;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            _configDir = Paths.ConfigDir();
            _lib = LoadLibrary();
            LoadSockets();

            var rail = Rail();
            var header = Header();
            var pages = new Grid { Margin = new Thickness(0, 0, 24, 0) };   // left edge = page title (rail margin), right = 24
            AddPage(pages, "Inputs", LineIcons.Inputs, "Channel names, sockets, mics, gain and processing", InputsPage(), false);
            AddPage(pages, "Outputs", LineIcons.Outputs, "Monitor mixes: names, width and output sockets", OutputsPage(), false);
            AddPage(pages, "Mixes", LineIcons.Mixes, "Send levels from every channel to every mix", _pgMix = MixPage(), false);
            AddPage(pages, "Groups", LineIcons.Groups, "Group busses and which channels feed them", _pgGroups = GroupsPage(), false);
            AddPage(pages, "Matrix", LineIcons.Matrix, "Matrix inputs, outputs and send levels", _pgMatrix = MatrixPage(), false);
            AddPage(pages, "Patch", LineIcons.Patch, "Inputs on the left, outputs on the right", _pgPatch = PatchPage(), false);
            AddPage(pages, "Build", LineIcons.Build, "Template, structure and what goes into the showfile", _pgBuild = BuildPage(), false);
            var structure = NavKey("Structure", LineIcons.Structure, EditStructure, "Session structure (Ctrl+T)");
            structure.Margin = new Thickness(0, 0, 0, 4); structure.HorizontalAlignment = HorizontalAlignment.Center;
            DockPanel.SetDock(structure, Avalonia.Controls.Dock.Bottom);
            ((DockPanel)rail.Child).Children.Insert(0, structure);
            var home = NavKey("Home", LineIcons.Home, ShowStart, "Start screen: new, open, databases");
            home.Margin = new Thickness(0, 0, 0, Ui.Space); home.HorizontalAlignment = HorizontalAlignment.Center;
            DockPanel.SetDock(home, Avalonia.Controls.Dock.Bottom);
            ((DockPanel)rail.Child).Children.Insert(0, home);

            _status = new TextBlock { Text = "Drop a PDF, Excel or CSV input / output list on the window, or choose File > Import list.", Foreground = Ui.Dim, Margin = new Thickness(0, 12, 24, 12), FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis };

            var main = Ui.Dock(header, pages, _status);
            var shell = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
            Grid.SetColumn(main, 1);
            shell.Children.Add(rail); shell.Children.Add(main);
            var body = new Grid();
            body.Children.Add(shell);
            body.Children.Add(StartLayer());
            _root = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
            _info = new InfoView();
            Grid.SetRow(_info, 2);
            _root.Children.Add(_info);
            ShowInfo(true);
            Grid.SetRow(body, 1);
            _root.Children.Add(TopBar()); _root.Children.Add(body);
            Content = _root;
            ShowPage(0);
            UpdateSummary();

            DragDrop.SetAllowDrop(this, true);
            AddHandler(DragDrop.DragOverEvent, (s, e) => { e.DragEffects = e.Data.Contains(DataFormats.Files) ? DragDropEffects.Copy : DragDropEffects.None; });
            AddHandler(DragDrop.DropEvent, async (s, e) =>
            {
                var f = e.Data.GetFiles();
                var all = f == null ? new List<string>() : f.Select(x => x.TryGetLocalPath()).Where(x => x != null).ToList();
                var p = all.FirstOrDefault(File.Exists);   // a folder in the drop is skipped: it used to reach the importer as "access denied"
                if (p == null) { if (all.Count > 0) await Error(new IOException("Drop a list, project or showfile file, not a folder.")); return; }
                if (!StartDropped(p)) OpenFromSystem(p);   // a dropped project asks about unsaved work first
            });
            KeyDown += OnKey;
            Opened += (s, e) => { AppLog.Snapshot = SafeJson; AppLog.ShowCrash = t => Alert.Show(this, "List2DiGiCo", t); StartUndo(); _blankJson = _savedJson = SafeJson(); if (Program.StartFile != null && File.Exists(Program.StartFile)) ImportFile(Program.StartFile); else ShowStart(); };
            Closing += OnWindowClosing;
            Closed += (s, e) => { if (_undoTimer != null) _undoTimer.Stop(); };
        }

        // ------------------------------------------------------------ shell

        StackPanel _keysPanel;
        TextBlock _pageTitle, _pageSub;
        readonly List<string[]> _pageText = new List<string[]>();

        /// <summary>Left navigation rail: one key per page, Home and Session structure at the bottom (the logo is in the top bar).</summary>
        Border Rail()
        {
            _keysPanel = new StackPanel { Spacing = 4, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, Ui.Space, 0, Ui.Space) };
            var d = new DockPanel { LastChildFill = true };
            d.Children.Add(new ScrollViewer { Content = _keysPanel, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden });
            return new Border { Background = Ui.Panel, Width = 96, Child = d, Margin = new Thickness(0, 0, 20, 0), BorderBrush = Ui.Line, BorderThickness = new Thickness(0, 0, 1, 0) };
        }

        static Button NavKey(string text, string icon, Action click, string tip)
        {
            var b = new Button { Content = Ui.Col(5, LineIcons.Get(icon, 24, 1.8), new TextBlock { Text = text, FontFamily = Ui.Tight, FontSize = 12, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center }) };
            b.Classes.Add("nav");
            b.Click += (s, e) => click();
            ToolTip.SetTip(b, tip);
            return b;
        }

        /// <summary>Compact page header: page title, single session summary pill (full details in tooltip), and file actions on one aligned row.</summary>
        Control Header()
        {
            _pageTitle = new TextBlock { FontFamily = Ui.Tight, FontSize = 26, FontWeight = FontWeight.Bold, Foreground = Ui.Ink, VerticalAlignment = VerticalAlignment.Center };
            _pageSub = new TextBlock { FontSize = 12.5, Foreground = Ui.Dim, IsVisible = false };
            _infoPillText = new TextBlock { Foreground = Ui.Cyan, FontFamily = Ui.Tight, FontSize = 13, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            _infoPill = new Border
            {
                Background = Ui.Panel, BorderBrush = Ui.Line, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 5), Margin = new Thickness(14, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center, Child = _infoPillText
            };

            var left = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(_infoPill, 1);
            _infoPill.HorizontalAlignment = HorizontalAlignment.Left;
            left.Children.Add(_pageTitle); left.Children.Add(_infoPill);

            var g = new Grid { Margin = new Thickness(0, Ui.Space, 24, Ui.Space), MinHeight = 42 };
            g.Children.Add(left);
            return g;
        }

        void AddPage(Grid host, string title, string icon, string sub, Control page, bool card)
        {
            int idx = _pages.Count;
            var k = NavKey(title, icon, () => ShowPage(idx), "Opens the " + (title == "Mixes" ? "monitor mixes" : title) + " page: " + char.ToLowerInvariant(sub[0]) + sub.Substring(1) + ". Shortcut Ctrl+" + (idx + 1) + ".");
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
            if (p == _pgMix && (_mixRows.Count != _inputs.Count || (_mixRows.Count > 0 && _mixRows[0].Count != _outputs.Count))) BuildMixFromSnapshot(SnapshotMix(), false);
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
            bool typing = Ui.IsTyping(e.Source, this);
            bool cmd = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0;
            // AltGr arrives as Ctrl+Alt on Windows: typing with it in a field is text, not a shortcut
            if (typing && !Ui.Mac && (e.KeyModifiers & KeyModifiers.Alt) != 0) return;
            // the Mac keyboard's delete key is Backspace
            if (!cmd && (e.Key == Key.Delete || (Ui.Mac && e.Key == Key.Back)) && !typing)
            {
                if (_hosts[0].IsVisible && _gIn.SelectedItems.Count > 0) { DeleteChannels(); e.Handled = true; }
                else if (_hosts[1].IsVisible && _gOut.SelectedItems.Count > 0) { DeleteMixes(); e.Handled = true; }
                else if (_pgPatch != null && _pgPatch.IsEffectivelyVisible)
                {
                    // the Patch side that has the keyboard: its lines are the channels / mixes
                    var v = e.Source as Visual;
                    if (v != null && (v == _gPatchIn || Avalonia.VisualTree.VisualExtensions.IsVisualAncestorOf(_gPatchIn, v)) && _gPatchIn.SelectedItems.Count > 0) { DeleteChannels(_gPatchIn); e.Handled = true; }
                    else if (v != null && (v == _gPatchOut || Avalonia.VisualTree.VisualExtensions.IsVisualAncestorOf(_gPatchOut, v)) && _gPatchOut.SelectedItems.Count > 0) { DeleteMixes(_gPatchOut); e.Handled = true; }
                }
                return;
            }
            if (!cmd) return;
            if (Ui.Mac && MacMenu.MenuJustRan) { e.Handled = true; return; }   // the menu bar already ran this shortcut
            bool shift = (e.KeyModifiers & KeyModifiers.Shift) != 0;
            if (e.Key == Key.O) ImportFile(null);
            else if (e.Key == Key.S && shift) SaveProject(true);
            else if (e.Key == Key.S) SaveProject(false);
            else if (e.Key == Key.E) SaveShowfile();
            else if (!typing && (e.Key == Key.Y || (e.Key == Key.Z && shift))) Undo(true);
            else if (!typing && e.Key == Key.Z) Undo(false);
            else if (e.Key == Key.T) EditStructure();
            else if (e.Key == Key.V && shift) PasteAny();
            else if (e.Key >= Key.D1 && e.Key <= Key.D7) ShowPage(e.Key - Key.D1);
            else return;
            e.Handled = true;
            if (Ui.Mac) MacMenu.KeyRan();
        }

        static Control Toolbar(params Control[] items)
        {
            var p = new WrapPanel { Orientation = Orientation.Horizontal };
            foreach (var c in items) { c.Margin = new Thickness(0, 0, Ui.Gap, Ui.Gap); p.Children.Add(c); }
            // flush with the page edge; Gap (item bottom) + this = Space to the cards below
            return new Border { Padding = new Thickness(0, 0, 0, Ui.Space - Ui.Gap), Child = p };
        }

        /// <summary>A bin button at the end of each row.</summary>
        static DataGridTemplateColumn BinCol(Action<object> delete, string tip, double width = 46)
        {
            var c = new DataGridTemplateColumn
            {
                Header = "", Width = new DataGridLength(width),
                CellTemplate = new FuncDataTemplate<object>((r, ns) =>
                {
                    var b = new Button { Content = LineIcons.Get(LineIcons.Trash, 16), Padding = new Thickness(6, 3), Background = Brushes.Transparent, Foreground = Ui.Dim, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Cursor = new Cursor(StandardCursorType.Hand) };
                    b.Classes.Add("trash");
                    ToolTip.SetTip(b, tip);
                    b.Click += (s, e) => { if (b.DataContext != null) delete(b.DataContext); };
                    return b;
                })
            };
            return c;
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
            var g = new DataGrid
            {
                AutoGenerateColumns = false, CanUserReorderColumns = false, CanUserSortColumns = false, CanUserResizeColumns = true,
                SelectionMode = DataGridSelectionMode.Extended, HeadersVisibility = DataGridHeadersVisibility.Column, RowHeight = 40,
                Margin = new Thickness(Ui.Space, Ui.Space, Ui.Space, 0)   // inset like the card padding; the "+ add" line follows the last row
            };
            // faint zebra: recycled rows get their class from their current index
            g.LoadingRow += (s, e) => e.Row.Classes.Set("alt", e.Row.Index % 2 == 1);
            return g;
        }

        /// <summary>Keeps every fixed column at its width and a fill column at least starMin wide. With a fill column the DataGrid
        /// otherwise shrinks the fixed ones (down to 20 px) when space runs out, so Gain / HPF / Role became slivers next to the
        /// channel strip or on a laptop; with the minimums held it scrolls sideways instead. Call after the columns are added.</summary>
        static void HoldWidths(DataGrid g, double starMin)
        {
            foreach (var c in g.Columns)
                c.MinWidth = c.Width.IsStar ? starMin : c.Width.IsAbsolute ? c.Width.Value : c.MinWidth;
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
            var t = new TextBlock { FontFamily = Ui.Tight, FontWeight = FontWeight.ExtraBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontSize = 13 };
            t.Bind(TextBlock.TextProperty, new Binding(numberPath) { StringFormat = "{0:00}" });
            var b = new Border { CornerRadius = new CornerRadius(5), MinWidth = 36, Padding = new Thickness(5, 0), Height = 24, Child = t, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(4, 0, 0, 0) };
            b.Classes.Add("addon-chnum");   // FollowPanel lines the "+ add" key up with this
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
                t.HorizontalAlignment = HorizontalAlignment.Left; t.Margin = new Thickness(4, 0, 0, 0);   // under the header text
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
                t.HorizontalAlignment = HorizontalAlignment.Left; t.Margin = new Thickness(4, 0, 0, 0);   // under the header text
                return t;
            }));
            _gIn.Columns.Add(TypedCol(_gIn, "Gain dB", "Gain", 84, o => ((InRow)o).Gain, (o, v) => ((InRow)o).Gain = v, "Analog gain, -20 to +60 dB", mono: true));
            _gIn.Columns.Add(TypedCol(_gIn, "HPF Hz", "Hpf", 80, o => ((InRow)o).Hpf, (o, v) => ((InRow)o).Hpf = v, "20 to 1000 Hz, or off", mono: true));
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
            RowDrag.Attach(_gIn, MoveChannels, "Drag to move this channel (or the selected ones); the channels between shift by one. Alt+Up / Alt+Down moves the selection");
            HoldWidths(_gIn, 120);
            _gIn.ItemsSource = _inRows;
            _gIn.SelectionChanged += (s, e) => { foreach (var r in e.AddedItems.OfType<InRow>()) r.Picked = true; foreach (var r in e.RemovedItems.OfType<InRow>()) r.Picked = false; if (_allBox != null) _allBox.IsChecked = _inRows.Count > 0 && _gIn.SelectedItems.Count == _inRows.Count ? true : _gIn.SelectedItems.Count > 1 ? (bool?)null : false; _strip.Bind(_gIn.SelectedItem as InRow); UpdateBulkBar(); };

            _strip = new StripView(_lib);
            _strip.SetSockets(SockItem.In);
            _strip.Changed += () => { UpdateSummary(); BuildPatch(); };
            _strip.Prev += () => MoveSel(-1);
            _strip.Next += () => MoveSel(1);
            _strip.CopyToRole += CopyToRole;
            var side = new ScrollViewer { Content = _strip, Margin = new Thickness(Ui.Space, Ui.Space, Ui.Space, Ui.Space), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

            var inArea = new FollowPanel(_gIn, UiAdd.Line("+ Channel", AddChannel, "Add a new input channel after the last one"), "", 4);
            var body = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            Grid.SetColumn(inArea, 0); Grid.SetColumn(side, 1);
            body.Children.Add(inArea); body.Children.Add(side);

            var stripKey = Ui.Toggle("Channel strip");
            stripKey.IsChecked = false; side.IsVisible = false; _stripKey = stripKey;
            stripKey.MinHeight = 36;
            stripKey.IsCheckedChanged += (s, e) =>
            {
                side.IsVisible = stripKey.IsChecked == true;
                // an empty strip says nothing: open it on the first channel when none is selected
                if (side.IsVisible && _gIn.SelectedIndex < 0 && _inRows.Count > 0) _gIn.SelectedIndex = 0;
            };
            ToolTip.SetTip(stripKey, "Show or hide the channel strip (EQ, gain, HPF of the selected channel)");
            var moreMenu = new MenuFlyout();
            var miOrder = new MenuItem { Header = "Channel order…" };
            miOrder.Click += async (s, e) => Status(await ChannelOrder());
            var miReapply = new MenuItem { Header = "Re-apply rules from config" };
            miReapply.Click += (s, e) => { ReloadLib(); Reanalyze(); };
            var miFolder = new MenuItem { Header = "Open rules folder" };
            miFolder.Click += (s, e) => OpenConfig();
            var miLogs = new MenuItem { Header = "Open log folder" };
            miLogs.Click += (s, e) => OpenLogs();
            moreMenu.Items.Add(miOrder); moreMenu.Items.Add(miReapply); moreMenu.Items.Add(miFolder); moreMenu.Items.Add(miLogs);
            var moreBtn = Ui.Key("More ▾", () => { }, "Channel order, re-apply rules, rules folder");
            moreBtn.Flyout = moreMenu;
            var bar = Toolbar(
                Ui.Key("+ Channel", AddChannel),
                Ui.Key("Delete", () => DeleteChannels(), "Delete the selected channels (Delete key)", "danger"),
                stripKey,
                moreBtn,
                Ui.HelpKey("Inputs",
                    Tuple.Create("✎ cells", "Click and type; Enter confirms, Esc cancels"),
                    Tuple.Create("▾ cells", "Click to pick from a searchable list"),
                    Tuple.Create("Multi-select", "Tick checkboxes or Shift/Ctrl + click rows to edit mic, 48V, gain, HPF, role or notes on all at once"),
                    Tuple.Create("EQ curve", "Click any mini EQ cell to open the channel strip"),
                    Tuple.Create("Move", "Drag the dotted handle at the start of a row (or Alt+Up / Alt+Down); the channels between shift by one")));
            _bulkBar = new Border
            {
                IsVisible = false, Margin = new Thickness(0, 0, 0, Ui.Space), Padding = new Thickness(Ui.Space, 10), CornerRadius = new CornerRadius(10), BoxShadow = Ui.FloatShadow,
                Background = new SolidColorBrush(Color.FromArgb(40, 0xB9, 0xB9, 0xF2)), BorderBrush = Ui.Lavender, BorderThickness = new Thickness(1)
            };
            return Ui.Dock(Ui.Col(0, bar, _bulkBar), Ui.TableCard(body));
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
                t.HorizontalAlignment = HorizontalAlignment.Left; t.Margin = new Thickness(4, 0, 0, 0);   // under the header text
                ToolTip.SetTip(t, "Stereo joins this mix with its L / R partner row (e.g. Drums L + Drums R): one aux, two output sockets");
                return t;
            }));
            _gOut.Columns.Add(TypedCol(_gOut, "Stagebox outs", "Outs", 122, o => ((OutRow)o).Outs, (o, v) => ((OutRow)o).Outs = v, "The list's stagebox output numbers, e.g. 5, 6", mono: true));
            _gOut.Columns.Add(PickCol("Output sockets", 280, OutSocketsCell));
            _gOut.Columns.Add(TextCol("Mix type", "Kind", 0, true));
            _gOut.Columns[_gOut.Columns.Count - 1].Width = new DataGridLength(1, DataGridLengthUnitType.Star);
            _gOut.Columns.Add(BinCol(o => { _gOut.SelectedItem = o; DeleteMixes(); }, "Delete this mix (Delete key deletes the selected mixes)"));
            RowDrag.Attach(_gOut, MoveMixes, "Drag to move this mix (or the selected ones); the aux numbers follow. Alt+Up / Alt+Down moves the selection");
            _gOut.ItemsSource = _outRows;
            var bar = Toolbar(
                Ui.Key("+ Mix", AddMix),
                Ui.Key("Delete", () => DeleteMixes(), "Delete the selected mixes (Delete key)", "danger"),
                Ui.Key("Aux order…", async () => Status(await AuxOrder())),
                Ui.Key("Stereo first", () => Status(WidthFirst(true)), "Stereo mixes take the first auxes, mono mixes follow"),
                Ui.Key("Mono first", () => Status(WidthFirst(false)), "Mono mixes take the first auxes, stereo mixes follow (the Quantum3 default)"),
                Ui.HelpKey("Outputs",
                    Tuple.Create("Stereo", "Joins a mix's L and R rows into one stereo aux (two output sockets)"),
                    Tuple.Create("Auto-R", "Picking the L output socket fills R with the next socket when it is free"),
                    Tuple.Create("Mix type", "Detected automatically from the mix name to suggest monitor mixes"),
                    Tuple.Create("Move", "Drag the dotted handle at the start of a row (or Alt+Up / Alt+Down); the aux numbers follow")));
            return Ui.Dock(bar, Ui.TableCard(new FollowPanel(_gOut, UiAdd.Line("+ Mix", AddMix, "Add a new monitor mix after the last one"), "", 4)));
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
            _mx = new MixFaders();
            _mx.Edited += () => _mixEdited = true;
            _mixEmpty = Hint("Open an input and an output list to build the monitor mixes.");
            _mixEmpty.Margin = new Thickness(20); _mixEmpty.HorizontalAlignment = HorizontalAlignment.Center; _mixEmpty.VerticalAlignment = VerticalAlignment.Center;
            _pre = Ui.Toggle("Pre-fader sends", "green");
            _pre.IsChecked = true;
            _pre.MinHeight = 36;
            ToolTip.SetTip(_pre, "On: every aux send is pre-fader, so moving a channel fader does not change the monitor mixes.\nOff: post-fader (the console's default after DEFAULT ALL).");
            _pre.Click += (s, e) => Status("Aux sends will be written " + (_pre.IsChecked == true ? "pre-fader." : "post-fader."));

            var bar = Toolbar(
                Ui.Key("Auto-suggest mixes", () => { _mixEdited = true; BuildMix(null, false); Status("Monitor mixes suggested from the rules."); }, "Set every mix's sends from the rules (overwrites current sends in all mixes)"),
                Ui.Key("Clear all mixes", () => { _mixEdited = true; BuildMix(null, true); Status("All monitor mix sends cleared to off."); }, "Every send in every mix to off"),
                _pre,
                Ui.HelpKey("Monitor mixes",
                    Tuple.Create("Mix", "Pick the mix at the top (or step with ‹ ›); each channel gets a fader into it"),
                    Tuple.Create("Fader", "Drag (Shift for fine), wheel ±1 dB, arrow keys; double-click for 0 dB"),
                    Tuple.Create("Level box", "Type an exact level in dB, or 'off'"),
                    Tuple.Create("ON", "Turns the send off and back on at its last level"),
                    Tuple.Create("Copy from", "Start this mix from another mix's levels")));

            var area = new Grid();
            area.Children.Add(_mx); area.Children.Add(_mixEmpty);
            return Ui.Dock(bar, Ui.TableCard(area));
        }

        /// <summary>ST toggle bound to the row's Stereo: the same join / split and L / R naming as the Inputs and Outputs pages.</summary>
        static DataGridTemplateColumn StCol<T>(string tip)
        {
            return TemplateCol<T>("ST", 64, r =>
            {
                var t = Ui.Toggle("ST", "small");
                t.Bind(ToggleButton.IsCheckedProperty, new Binding("Stereo") { Mode = BindingMode.TwoWay });
                t.HorizontalAlignment = HorizontalAlignment.Left; t.Margin = new Thickness(4, 0, 0, 0);   // under the header text
                ToolTip.SetTip(t, tip);
                return t;
            });
        }

        static DataGridTemplateColumn WarnCol<T>()
        {
            return TemplateCol<T>("", 26, r =>
            {
                var b = new Border
                {
                    Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = Ui.Red,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock { Text = "!", Foreground = Brushes.White, FontWeight = FontWeight.Bold, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                };
                b.Bind(ToolTip.TipProperty, new Binding("PatchWarn"));
                b.Bind(Visual.IsVisibleProperty, new Binding("PatchWarn") { Converter = StringConverters.IsNotNullOrEmpty });
                return b;
            });
        }

        Control PatchPage()
        {
            _cbInStart = new IndexPick { Width = 175, Height = 36 };   // the height of the Auto patch key beside it
            _cbOutStart = new IndexPick { Width = 175, Height = 36 };
            FillStarts();

            // Left: editable Input Patch grid (bound live to _inRows)
            _gPatchIn = NewGrid();
            _gPatchIn.Margin = new Thickness(Ui.Space, 0, Ui.Space, 0);   // the card head above gives the top space
            WireTyped(_gPatchIn);
            TallRows(_gPatchIn);
            _gPatchIn.Columns.Add(TemplateCol<InRow>("Ch", 64, r => Chip("ChText", "RoleBrush")));
            _gPatchIn.Columns.Add(TypedCol(_gPatchIn, "Signal", "Name", 0, o => ((InRow)o).Name, (o, v) => ((InRow)o).Name = v, "Channel name (syncs with Inputs)",
                "NameR", o => ((InRow)o).NameR, (o, v) => ((InRow)o).NameR = v));
            _gPatchIn.Columns.Add(PickCol("Socket", 168, InputCell));
            _gPatchIn.Columns.Add(StCol<InRow>("Stereo channel: this line and the next socket become L / R (names follow the L / R scheme, as on Inputs)"));
            _gPatchIn.Columns.Add(TypedCol(_gPatchIn, "Gain dB", "Gain", 78, o => ((InRow)o).Gain, (o, v) => ((InRow)o).Gain = v, "Analog gain, -20 to +60 dB", mono: true));
            _gPatchIn.Columns.Add(TemplateCol<InRow>("48V", 70, r =>
            {
                var t = Ui.Toggle("48V", "red small");
                t.Bind(ToggleButton.IsCheckedProperty, new Binding("Phantom") { Mode = BindingMode.TwoWay });
                t.HorizontalAlignment = HorizontalAlignment.Left; t.Margin = new Thickness(4, 0, 0, 0);   // under the header text
                return t;
            }));
            _gPatchIn.Columns.Add(WarnCol<InRow>());
            _gPatchIn.Columns.Add(BinCol(o => { _gPatchIn.SelectedItem = o; DeleteChannels(_gPatchIn); }, "Delete this input line and its channel (Delete key deletes the selected lines). To only unpatch it, pick 'not patched' as the socket"));
            HoldWidths(_gPatchIn, 136);   // Signal fills the width
            _gPatchIn.ItemsSource = _inRows;

            // Right: editable Output Patch grid (bound live to _outRows)
            _gPatchOut = NewGrid();
            _gPatchOut.Margin = new Thickness(Ui.Space, 0, Ui.Space, 0);   // the card head above gives the top space
            WireTyped(_gPatchOut);
            TallRows(_gPatchOut);
            _gPatchOut.Columns.Add(TemplateCol<OutRow>("Aux", 70, r => Chip("Aux", "#3A4A8C")));
            _gPatchOut.Columns.Add(TypedCol(_gPatchOut, "Signal", "Name", 0, o => ((OutRow)o).Name, (o, v) => ((OutRow)o).Name = v, "Mix name (syncs with Outputs)",
                "NameR", o => ((OutRow)o).NameR, (o, v) => ((OutRow)o).NameR = v));
            _gPatchOut.Columns.Add(PickCol("Socket", 196, OutSocketsCell));
            _gPatchOut.Columns.Add(StCol<OutRow>("Stereo mix: one aux on two output sockets (names follow the L / R scheme, as on Outputs)"));
            _gPatchOut.Columns.Add(WarnCol<OutRow>());
            _gPatchOut.Columns.Add(BinCol(o => { _gPatchOut.SelectedItem = o; DeleteMixes(_gPatchOut); }, "Delete this output line and its mix (Delete key deletes the selected lines). To only unpatch it, pick 'not patched' as the socket"));
            HoldWidths(_gPatchOut, 120);
            _gPatchOut.ItemsSource = _outRows;

            var inHead = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(Ui.Space, Ui.Space, Ui.Space, Ui.Gap) };
            var inTitle = Ui.Text("Inputs", "h"); inTitle.Margin = new Thickness(0, 0, 16, 4);
            var inLbl = Ui.Text("Ch 1 at", "label"); inLbl.Margin = new Thickness(0, 0, 6, 4);
            _cbInStart.Margin = new Thickness(0, 0, 8, 4);
            var inAuto = Ui.Key("Auto patch", () => { int i = Math.Max(0, _cbInStart.SelectedIndex); Patcher.AutoInputs(_inputs, _inSock, i); RefreshInputs(); BuildPatch(); Status("Inputs patched by channel number from " + _cbInStart.SelectedItem + "."); });
            inAuto.Margin = new Thickness(0, 0, 0, 4);
            inHead.Children.Add(inTitle); inHead.Children.Add(inLbl); inHead.Children.Add(_cbInStart); inHead.Children.Add(inAuto);

            var outHead = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(Ui.Space, Ui.Space, Ui.Space, Ui.Gap) };
            var outTitle = Ui.Text("Outputs", "h"); outTitle.Margin = new Thickness(0, 0, 16, 4);
            var outLbl = Ui.Text("Out 1 at", "label"); outLbl.Margin = new Thickness(0, 0, 6, 4);
            _cbOutStart.Margin = new Thickness(0, 0, 8, 4);
            var outAuto = Ui.Key("Auto patch", () => { int i = Math.Max(0, _cbOutStart.SelectedIndex); Patcher.AutoOutputs(_outputs, _outSock, i); RefreshOutputs(); BuildPatch(); Status("Outputs patched from the list's stagebox numbers, starting at " + _cbOutStart.SelectedItem + "."); });
            outAuto.Margin = new Thickness(0, 0, 0, 4);
            outHead.Children.Add(outTitle); outHead.Children.Add(outLbl); outHead.Children.Add(_cbOutStart); outHead.Children.Add(outAuto);

            var leftCard = Ui.TableCard(Ui.Dock(inHead, new FollowPanel(_gPatchIn, UiAdd.Line("+ Input", AddChannel, "Add an input line (a new input channel)"), "", 4))); leftCard.MinWidth = 420;
            var rightCard = Ui.TableCard(Ui.Dock(outHead, new FollowPanel(_gPatchOut, UiAdd.Line("+ Output", AddMix, "Add an output line (a new mix)"), "", 4))); rightCard.MinWidth = 340;
            var split = new GridSplitter { ResizeDirection = GridResizeDirection.Columns, Margin = new Thickness(4, Ui.Space, 4, Ui.Space) };
            var panes = new Grid { ColumnDefinitions = new ColumnDefinitions("1.25*," + Ui.Space + ",1*") };
            Grid.SetColumn(split, 1); Grid.SetColumn(rightCard, 2);
            panes.Children.Add(leftCard); panes.Children.Add(split); panes.Children.Add(rightCard);

            var bar = Toolbar(
                Ui.Key("Audio I/O…", EditAudioIo, "Console model (Pulse or not) and per port: name, device type, connection, cards and the sockets in use - like Setup, Audio I/O on the console", "lav"),
                Ui.Key("Export patch sheet…", ExportPatch, "Export the patch sheet for the stage crew as CSV or Excel (.xlsx)"),
                Ui.HelpKey("Patch sheet",
                    Tuple.Create("Live editing", "Edit Signal, Socket, Gain and 48V right here — changes sync immediately with Inputs and Outputs."),
                    Tuple.Create("Auto patch", "Use the start picker on each side to patch all inputs or outputs in order."),
                    Tuple.Create("Red ! badge", "Appears whenever two signals share the same physical socket.")));
            return Ui.Dock(bar, panes);
        }

        Control BuildPage()
        {
            // 1. Calm, unified summary strip (one card, 4 clean columns)
            _statCh = new TextBlock(); _statChSub = new TextBlock();
            _statMix = new TextBlock(); _statMixSub = new TextBlock();
            _statPatch = new TextBlock(); _statPatchSub = new TextBlock();
            _statGrp = new TextBlock(); _statGrpSub = new TextBlock();

            _patchProgress = new Grid { Height = 6, ColumnDefinitions = new ColumnDefinitions("0*,1*") };
            _patchProgress.Children.Add(new Border { Background = Ui.Cyan, CornerRadius = new CornerRadius(3) });
            var patchTrack = new Border { Background = Ui.Raised, CornerRadius = new CornerRadius(3), Height = 6, Margin = new Thickness(0, 8, 12, 0), ClipToBounds = true, Child = _patchProgress };

            Func<string, TextBlock, TextBlock, Control, Control> metric = (label, big, sub, extra) =>
            {
                big.FontSize = 26; big.FontFamily = Ui.Tight; big.FontWeight = FontWeight.Bold; big.Foreground = Ui.Ink; big.Margin = new Thickness(0, 3, 0, 2);
                sub.FontSize = 12.5; sub.Foreground = Ui.Dim; sub.TextWrapping = TextWrapping.Wrap;
                var col = Ui.Col(0, Ui.Text(label, "label"), big, sub);
                if (extra != null) col.Children.Add(extra);
                return col;
            };

            var summaryGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,1,*,1,*,1,*"), ColumnSpacing = 16 };
            Func<Border> sep = () => new Border { Width = 1, Background = Ui.Line, Margin = new Thickness(0, 4) };
            var m0 = metric("Inputs", _statCh, _statChSub, null);
            var m1 = metric("Monitor mixes", _statMix, _statMixSub, null);
            var m2 = metric("Patched sockets", _statPatch, _statPatchSub, patchTrack);
            var m3 = metric("Groups & rate", _statGrp, _statGrpSub, null);
            Grid.SetColumn(m0, 0);
            var s1 = sep(); Grid.SetColumn(s1, 1);
            Grid.SetColumn(m1, 2);
            var s2 = sep(); Grid.SetColumn(s2, 3);
            Grid.SetColumn(m2, 4);
            var s3 = sep(); Grid.SetColumn(s3, 5);
            Grid.SetColumn(m3, 6);
            summaryGrid.Children.Add(m0); summaryGrid.Children.Add(s1);
            summaryGrid.Children.Add(m1); summaryGrid.Children.Add(s2);
            summaryGrid.Children.Add(m2); summaryGrid.Children.Add(s3);
            summaryGrid.Children.Add(m3);
            var summaryCard = Ui.Card(summaryGrid);

            // 2. Left card: clean grouped showfile checklist + primary Export CTA
            Action<StackPanel, string, string, string> addOpt = (host, key, text, sub) =>
            {
                var cb = new CheckBox
                {
                    IsChecked = true, Cursor = new Cursor(StandardCursorType.Hand),
                    Content = Ui.Col(1,
                        new TextBlock { Text = text, FontSize = 14, FontWeight = FontWeight.Bold, Foreground = Ui.Ink },
                        new TextBlock { Text = sub, FontSize = 12, Foreground = Ui.Dim, TextWrapping = TextWrapping.Wrap }),
                    Margin = new Thickness(0, 2, 0, 4)
                };
                _opt[key] = cb;
                host.Children.Add(cb);
            };

            var grpInputs = Ui.Col(4, Ui.Text("Inputs & patch", "label"));
            addOpt(grpInputs, "names", "Channel names", "Write channel names onto strips");
            addOpt(grpInputs, "eq", "HPF & EQ", "Write filters and 4-band EQ settings");
            addOpt(grpInputs, "patch", "Socket patch", "Patch input and output sockets");
            addOpt(grpInputs, "preamp", "Preamp gain & 48V", "Set analog gain and phantom on patched sockets");
            addOpt(grpInputs, "pan", "Pan L / R pairs", "Hard-pan mono channels ending in L / R");

            var grpConsole = Ui.Col(4, Ui.Text("Mixes & console", "label"));
            addOpt(grpConsole, "auxnames", "Aux names & widths", "Write mix names and mono/stereo widths");
            addOpt(grpConsole, "sends", "Monitor mix sends", "Write all levels from the Mixes page");
            addOpt(grpConsole, "faders", "Faders at 0 dB", "Set input and aux faders to 0 dB");
            addOpt(grpConsole, "title", "Session title", "Write title from Session Structure");

            var cols2 = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 22 };
            Grid.SetColumn(grpConsole, 1);
            cols2.Children.Add(grpInputs); cols2.Children.Add(grpConsole);

            var allNone = Ui.Row(4,
                Ui.Key("All", () => { foreach (var t in _opt.Values) t.IsChecked = true; }, "Include everything", "quiet iconbtn"),
                Ui.Key("None", () => { foreach (var t in _opt.Values) t.IsChecked = false; }, "Uncheck all", "quiet iconbtn"));
            var writeHead = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            Grid.SetColumn(allNone, 1);
            writeHead.Children.Add(Ui.Text("Showfile export", "h"));
            writeHead.Children.Add(allNone);

            var save = Ui.Key("Save showfile (.ses)…", SaveShowfile, "Ctrl+E", "go");
            save.HorizontalAlignment = HorizontalAlignment.Stretch; save.HorizontalContentAlignment = HorizontalAlignment.Center;
            save.Height = 46; save.FontSize = 15; save.Margin = new Thickness(0, 6, 0, 0);
            var writeCard = Ui.Card(Ui.Col(Ui.Space, writeHead, cols2, save));

            // 3. Right card: unified Session & Project settings (1 clean card with dividers)
            _lblStructure = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Ui.Cyan, FontSize = 13 };
            _lblTemplate = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Ui.Ink, FontSize = 13 };
            Func<Border> hdiv = () => new Border { Height = 1, Background = Ui.Line, Margin = new Thickness(0, 4) };

            var secStruct = Ui.Col(8,
                Ui.Text("Session structure", "label"),
                _lblStructure,
                Ui.Key("Edit structure…", EditStructure, "Channel/bus counts, sample rate, title (Ctrl+T)"));
            var secTpl = Ui.Col(8,
                Ui.Text("Base template", "label"),
                _lblTemplate,
                Ui.Row(8, Ui.Key("Choose template…", PickTemplate), Ui.Key("Built-in default", () => { _templatePath = Paths.TemplatePath; TemplateChanged(); }, null, "quiet")));
            var secProj = Ui.Col(8,
                Ui.Text("Project file (.l2dg)", "label"),
                new TextBlock { Text = "Saves your lists, mixes, groups, matrix, and stageboxes to reopen later.", TextWrapping = TextWrapping.Wrap, Foreground = Ui.Dim, FontSize = 12.5 },
                Ui.Row(8,
                    Ui.Key("Save project", () => SaveProject(false), "Ctrl+S", "lav"),
                    Ui.Key("Save as…", () => SaveProject(true)),
                    Ui.Key("Open…", () => ImportFile(null), "Ctrl+O", "quiet")));

            var setupCard = Ui.Card(Ui.Col(Ui.Space - 2, Ui.Text("Session & project", "h"), secStruct, hdiv(), secTpl, hdiv(), secProj));

            var mid = new Grid { ColumnDefinitions = new ColumnDefinitions("1.2*,1*"), ColumnSpacing = Ui.Space };
            Grid.SetColumn(setupCard, 1);
            mid.Children.Add(writeCard); mid.Children.Add(setupCard);

            // 4. Collapsible write log (quiet until you export a showfile)
            _log = new TextBox
            {
                IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap,
                FontFamily = Ui.Mono, FontSize = 12.5,
                Foreground = new SolidColorBrush(Color.Parse("#A8E8BA")), BorderThickness = new Thickness(0),
                Background = Ui.Field, Height = 200, Watermark = "Save a showfile to inspect the detailed write log."
            };
            _logExpander = new Expander
            {
                Header = Ui.Text("Write log", "h"),
                IsExpanded = false,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                Padding = new Thickness(Ui.Space, 0, Ui.Space, Ui.Space),
                Content = _log
            };

            var page = Ui.Col(Ui.Space, summaryCard, mid, Ui.Card(_logExpander, 0));
            page.Margin = new Thickness(0, 0, 0, Ui.Space);   // shadows need the bottom room inside the scroller
            page.HorizontalAlignment = HorizontalAlignment.Stretch;   // full width from the same left edge as the page title (no centring)
            return new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }

        TextBlock _statCh, _statChSub, _statMix, _statMixSub, _statPatch, _statPatchSub, _statGrp, _statGrpSub;

        /// <summary>Updates the Build page summary strip.</summary>
        void UpdateStats()
        {
            if (_statCh == null) return;
            int st = _inputs.Count(r => r.Stereo), ph = _inputs.Count(r => r.Phantom);
            _statCh.Text = _inputs.Count.ToString();
            // a stereo channel takes two of the console's channel paths
            int over = _inputs.Count + st - Q3Session.MaxChannelPaths;
            var plan = CurrentPlan();
            // the writer gives each row a channel of the structure; rows past its input count get none (an opened show keeps its own count)
            int chOver = Math.Max(0, _inputs.Count - plan.Inputs);
            _statChSub.Text = over > 0 ? over + " over the console's " + Q3Session.MaxChannelPaths + " channel paths"
                : chOver > 0 ? chOver + " don't fit the session structure (" + plan.Inputs + " inputs)"
                : st + " stereo · " + ph + " with 48V";
            if (over > 0 || chOver > 0) _statChSub.Foreground = Ui.Amber; else _statChSub.ClearValue(TextBlock.ForegroundProperty);
            _statMix.Text = _outputs.Count.ToString();
            // the writer gives each mix an aux of its width; past the structure's count it writes nothing for that mix
            int mixOver = Math.Max(0, _outputs.Count(o => !o.Stereo) - plan.MonoAux) + Math.Max(0, _outputs.Count(o => o.Stereo) - plan.StereoAux);
            _statMixSub.Text = mixOver > 0 ? mixOver + " don't fit the session structure (" + plan.MonoAux + " mono + " + plan.StereoAux + " stereo auxes)"
                : _outputs.Count(o => o.Stereo) + " stereo · " + (_pre.IsChecked == true ? "pre-fader" : "post-fader");
            if (mixOver > 0) _statMixSub.Foreground = Ui.Amber; else _statMixSub.ClearValue(TextBlock.ForegroundProperty);
            int need = _inputs.Count + _outputs.Sum(o => o.Stereo ? 2 : 1);
            int done = _inputs.Count(r => r.Socket.Length > 0) + _outputs.Sum(o => o.Sockets.Take(o.Stereo ? 2 : 1).Count(x => x.Length > 0));
            _statPatch.Text = need == 0 ? "–" : done + " / " + need;
            _statPatchSub.Text = need == 0 ? "nothing to patch yet" : need - done == 0 ? "all sockets patched" : (need - done) + " remaining";
            if (_patchProgress != null)
            {
                _patchProgress.ColumnDefinitions[0].Width = new GridLength(need == 0 ? 0 : done, GridUnitType.Star);
                _patchProgress.ColumnDefinitions[1].Width = new GridLength(need == 0 ? 1 : Math.Max(0, need - done), GridUnitType.Star);
            }
            _statGrp.Text = _groups.Count + "  ·  " + (Rate() / 1000) + " kHz";
            _statGrpSub.Text = _groups.Count(g => g.Master) > 0 ? "Master + " + (_groups.Count - 1) + " sub-groups" : "groups";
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

        /// <summary>A document opened from outside: macOS Finder / Dock, or dropped on the window.</summary>
        public async void OpenFromSystem(string path)
        {
            Activate();
            if (_writing) { Status("Wait a moment: the showfile is still being written. Then open " + Path.GetFileName(path) + " again.", true); return; }
            // a dialog (import, PDF picker, structure...) is waiting for an answer: importing underneath it would mix two edits
            if (OwnedWindows.Count > 0) { Status("Close the open window first, then open " + Path.GetFileName(path) + " again.", true); return; }
            // a folder dropped on the Dock icon reaches us too: reading it would fail as "access denied"
            if (!File.Exists(path)) { Status(Directory.Exists(path) ? "Open a list, project or showfile file, not a folder." : Path.GetFileName(path) + " no longer exists.", true); return; }
            if (StartVisible) HideStart();
            await ImportAsync(path);
        }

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
                        new FilePickerFileType("Lists, projects, showfiles") { Patterns = new[] { "*.pdf", "*.xlsx", "*.xlsm", "*.csv", "*.tsv", "*.txt", "*" + ProjectExt, "*" + OldProjectExt, "*" + LegacyProjectExt, "*.ses" } },
                        new FilePickerFileType("List2DiGiCo project") { Patterns = new[] { "*" + ProjectExt, "*" + OldProjectExt, "*" + LegacyProjectExt } },
                        new FilePickerFileType("Quantum3 showfile") { Patterns = new[] { "*.ses" } },
                        FilePickerFileTypes.All
                    }
                });
                if (files == null || files.Count == 0) return false;
                f = files[0].TryGetLocalPath();
                if (f == null) return false;
            }
            // a project or showfile replaces everything: unsaved work is asked about first, as on quit
            if ((IsProjectFile(f) || f.EndsWith(".ses", StringComparison.OrdinalIgnoreCase)) && !await MayReplaceProject(Path.GetFileName(f))) return false;
            if (IsProjectFile(f)) { await OpenProject(f); return true; }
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
                    // no page at all is a broken or half-downloaded file, not a scanned one (that has pages, only no text)
                    if (doc.Pages.Count == 0)
                    {
                        Status(Path.GetFileName(f) + " has no readable pages: the PDF looks damaged or incomplete. Download or export it again.", true);
                        return false;
                    }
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
            string text;
            // another program can hold the clipboard open; async void would turn that into a crash report
            try { text = Clipboard == null ? null : await Clipboard.GetTextAsync(); }
            catch (Exception ex) { AppLog.Error("clipboard", ex); Status("The clipboard is busy (another program has it open). Try Paste again.", true); return; }
            if (string.IsNullOrWhiteSpace(text)) { Status("The clipboard has no text. Copy the list cells in Excel or Sheets first.", true); return; }
            try { await Take(SectionSplitter.SplitRows(TableReader.Parse(text, null)), "clipboard"); }
            catch (Exception ex) { await Error(ex); }
        }

        /// <summary>Imports a split file; asks only when it holds both lists (or nothing was recognised).</summary>
        async Task<bool> Take(SplitResult split, string source)
        {
            // always show the import window: column mapping, in / out / skip per row, and cell fixes happen there
            var d = new ImportDialog(split, source);
            if (!await d.ShowDialog<bool>(this)) { Status("Import cancelled."); return false; }
            // a header with no rows under it (an empty template) must not replace the current list with nothing
            bool useIn = d.ImportInputs && split.Inputs.Count > 0 && ListParser.ParseInputs(split.Inputs, d.InCols, d.Renumber, d.LowPairs).Count > 0;
            bool useOut = d.ImportOutputs && split.Outputs.Count > 0 && ListParser.ParseOutputs(split.Outputs, d.OutCols).Count > 0;
            if (!useIn && !useOut) { Status(source + ": no channels or mixes found under the header. Nothing was changed.", true); return false; }
            bool hadBoth = _inputs.Count > 0 && _outputs.Count > 0;
            var snap = hadBoth && !(useIn && useOut) ? SnapshotMix() : null;
            if (useIn) LoadInputs(split.Inputs, d.InCols, d.JoinPairs, d.Renumber, d.LowPairs);
            if (useOut) LoadOutputs(split.Outputs, d.OutCols, d.JoinPairs);
            _plan = null;
            if (snap != null) BuildMixFromSnapshot(snap, false);
            else { BuildMix(); _mixEdited = _inputs.Count > 0 && _outputs.Count > 0; }
            BuildPatch();
            UpdateSummary();
            ShowPage(0);   // nothing selected: a freshly imported list shows no ticked row
            Status(string.Format("{0}: {1} inputs, {2} output mixes. {3} channel(s) need a look (Check column).", source, _inputs.Count, _outputs.Count, _inputs.Count(r => r.Check.Length > 0)));
            return true;
        }

        public void LoadInputs(List<string[]> rows, int[] cols = null, bool join = false, bool renumber = false, bool? lowPairs = null)
        {
            _inputs = ListParser.ParseInputs(rows, cols, renumber, lowPairs);
            foreach (var r in _inputs) Analyzer.Apply(r, _lib);
            Analyzer.ApplyContext(_inputs, _lib);
            Patcher.AutoInputs(_inputs, _inSock, Math.Max(0, _cbInStart.SelectedIndex));
            _pairs.Clear();
            if (join) StereoPairs.JoinInputs(_inputs);   // after patching: each channel keeps the input its list row had
            RebuildInputRows();
        }

        public void LoadOutputs(List<string[]> rows, int[] cols = null, bool join = false)
        {
            var before = _outputs;
            _outputs = ListParser.ParseOutputs(rows, cols);
            RemapMatrixMixes(before);
            Patcher.AutoOutputs(_outputs, _outSock, Math.Max(0, _cbOutStart.SelectedIndex));
            _outPairs.Clear();
            if (join) StereoPairs.JoinOutputs(_outputs);
            RebuildOutputRows();
        }

        void Reanalyze()
        {
            var snap = SnapshotMix();
            foreach (var r in _inputs) Analyzer.Apply(r, _lib);
            Analyzer.ApplyContext(_inputs, _lib);
            RefreshInputs();
            BuildMixFromSnapshot(snap, false);
            BuildPatch();
            Status("Mic and EQ rules re-applied (monitor mixes kept).");
        }

        // ------------------------------------------------------------ rows

        void RebuildRows() { RebuildInputRows(); RebuildOutputRows(); }

        void RebuildInputRows()
        {
            var sel = _gIn.SelectedIndex;
            _inRows.Clear();
            _gIn.ItemsSource = null;
            if (_gPatchIn != null) _gPatchIn.ItemsSource = null;
            foreach (var r in _inputs) { var v = new InRow(r); v.Edited += InputEdited; _inRows.Add(v); }
            _gIn.ItemsSource = _inRows;
            if (_gPatchIn != null) _gPatchIn.ItemsSource = _inRows;
            // keep the selection the user had; never invent one (a ticked first row looks like a mistake)
            if (_inRows.Count > 0 && sel >= 0) { _gIn.SelectedIndex = Math.Min(_inRows.Count - 1, sel); _gIn.ScrollIntoView(_gIn.SelectedItem, null); }
            _strip.Bind(_gIn.SelectedItem as InRow);
        }

        void RebuildOutputRows()
        {
            _outRows.Clear();
            _gOut.ItemsSource = null;
            if (_gPatchOut != null) _gPatchOut.ItemsSource = null;
            foreach (var o in _outputs) { var v = new OutRow(o) { Kind = KindOf(o) }; v.Edited += OutputEdited; _outRows.Add(v); }
            _gOut.ItemsSource = _outRows;
            if (_gPatchOut != null) _gPatchOut.ItemsSource = _outRows;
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
            _allBox = new CheckBox { IsThreeState = false, MinWidth = 0, Width = 20, Padding = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Left };
            ToolTip.SetTip(_allBox, "Select all channels / none");
            _allBox.Click += (s, e) =>
            {
                if (_gIn.SelectedItems.Count == _inRows.Count) _gIn.SelectedItem = null; else _gIn.SelectAll();
            };
            var c = new DataGridTemplateColumn
            {
                // wrapped: a bare CheckBox as the header content was never laid out (zero size, so the select-all box was missing)
                Header = new Panel { Children = { _allBox }, Width = 36, Margin = new Thickness(22, 0, 0, 0) }, Width = new DataGridLength(44), CanUserSort = false, CanUserResize = false,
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
            Func<string, double, string, bool, Action<InRow, string>, TextBox> box = (text, w, tip, allowEmpty, set) =>
            {
                var tb = new TextBox { Text = text ?? "", Width = w, Watermark = text == null ? "mixed" : null, VerticalAlignment = VerticalAlignment.Center };
                ToolTip.SetTip(tb, tip + ". Enter sets it on every selected channel.");
                bool committed = false;
                Action commit = () =>
                {
                    if (committed) return;
                    var v = (tb.Text ?? "").Trim();
                    if ((!allowEmpty && v.Length == 0) || v == (text ?? "")) return;
                    committed = true;
                    _fanning = true;
                    try { foreach (var r in SelectedIns()) set(r, v); } finally { _fanning = false; }
                    Status(sel.Count + " channels updated.");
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

            var gain = box(same(r => r.Gain), 64, "Analog gain, -20 to +60 dB", false, (r, v) => r.Gain = v);
            var hpf = box(same(r => r.Hpf), 64, "HPF, 20 to 1000 Hz, or off", false, (r, v) => r.Hpf = v);
            var notes = box(same(r => r.Notes), 180, "Notes (clear and press Enter to remove)", true, (r, v) => r.Notes = v);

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
            if (prop == "Name" || prop == "Role" || prop == "Ch") BuildMixFromSnapshot(SnapshotMix(), false);
            if (prop == "Socket" || prop == "Stereo") BuildPatch();
            UpdateSummary();
        }

        void OutputEdited(OutRow row, string prop)
        {
            if (prop == "Stereo") StereoOutToggled(row);
            if (prop == "Name") row.Kind = KindOf(row.R);
            if (prop == "Name" || prop == "Stereo") BuildMixFromSnapshot(SnapshotMix(), false);
            if (prop == "OutL" || prop == "OutR" || prop == "Stereo") BuildPatch();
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
            var snap = SnapshotMix();
            int ch = _inputs.Count == 0 ? 1 : _inputs.Max(x => x.Ch) + 1;
            // past the console's last channel (Ch 128 in use): the lowest free number instead of 129
            if (ch > Q3Session.MaxChannelPaths) ch = Enumerable.Range(1, Q3Session.MaxChannelPaths).Where(c => !_inputs.Any(x => x.Ch == c)).DefaultIfEmpty(ch).First();
            var r = new InputRow { Ch = ch, Name = "Ch " + ch };
            var used = new HashSet<string>(_inputs.Where(x => x.Socket.Length > 0).Select(x => x.Socket));
            foreach (var x in _inputs.Where(x => x.Stereo && x.Socket.Length > 0)) used.Add(SocketInfo.RightOf(x.Socket));
            var free = _inSock.FirstOrDefault(s => !used.Contains(s.Name));
            if (free != null) r.Socket = free.Name;
            Analyzer.Apply(r, _lib);
            _inputs.Add(r);
            var v = new InRow(r); v.Edited += InputEdited;
            _inRows.Add(v);
            _gIn.SelectedItem = v;
            _gIn.ScrollIntoView(v, null);
            if (_gPatchIn != null && _gPatchIn.IsEffectivelyVisible) { _gPatchIn.SelectedItem = v; _gPatchIn.ScrollIntoView(v, null); }
            BuildMixFromSnapshot(snap, false);
            BuildPatch();
            UpdateSummary();
        }

        void DeleteChannels(DataGrid from = null)
        {
            var g = from ?? _gIn;
            var sel = g.SelectedItems.OfType<InRow>().ToList();
            if (sel.Count == 0) return;
            var snap = SnapshotMix();
            // remove in place: the list keeps its scroll position and the next row takes the selection
            int at = sel.Select(r => _inRows.IndexOf(r)).Where(k => k >= 0).DefaultIfEmpty(0).Min();
            foreach (var r in sel) { _inputs.Remove(r.R); _inRows.Remove(r); }
            if (_inRows.Count > 0) g.SelectedIndex = Math.Min(at, _inRows.Count - 1);
            _strip.Bind(_gIn.SelectedItem as InRow);
            UpdateBulkBar();
            BuildMixFromSnapshot(snap, false);
            BuildPatch();
            UpdateSummary();
            Status(sel.Count + " channel(s) deleted.");
        }

        async Task<string> ChannelOrder()
        {
            if (_inputs.Count == 0) return "Import an input list first.";
            var d = new OrderDialog("Channel order", _inputs.Count, i => "Ch " + _inputs[i].Ch + "    " + _inputs[i].Name, "Select a source and move it (Alt+Up / Alt+Down). Channel numbers stay in sequence.");
            if (!await d.ShowDialog<bool>(this)) return "Channel order unchanged.";
            var snap = SnapshotMix();
            var chans = _inputs.Select(r => r.Ch).OrderBy(c => c).ToList();
            var re = d.Order.Select(i => _inputs[i]).ToList();
            for (int k = 0; k < re.Count; k++) re[k].Ch = chans[k];
            _inputs = re;
            RebuildInputRows(); BuildMixFromSnapshot(snap, false); BuildPatch();
            return "Channel order changed (monitor mixes kept).";
        }

        void AddMix()
        {
            var snap = SnapshotMix();
            int mix = _outputs.Count == 0 ? 1 : _outputs.Max(x => x.Mix) + 1;
            var o = new OutputRow { Mix = mix, Name = "Mix " + mix };
            // like a new channel: the first output socket no mix, group or matrix output uses yet
            var used = new HashSet<string>(_outputs.SelectMany(x => x.Sockets)
                .Concat(_groups.SelectMany(g => g.Sockets))
                .Concat(_matrix.Outputs.Select(m => m.Socket))
                .Where(x => !string.IsNullOrEmpty(x)));
            var free = _outSock.FirstOrDefault(s => !used.Contains(s.Name));
            if (free != null) o.Sockets = new List<string> { free.Name };
            _outputs.Add(o);
            var v = new OutRow(o) { Kind = KindOf(o) }; v.Edited += OutputEdited;
            _outRows.Add(v);
            _gOut.SelectedItem = v;
            _gOut.ScrollIntoView(v, null);
            if (_gPatchOut != null && _gPatchOut.IsEffectivelyVisible) { _gPatchOut.SelectedItem = v; _gPatchOut.ScrollIntoView(v, null); }
            BuildMixFromSnapshot(snap, false); BuildPatch(); UpdateSummary();
        }

        void DeleteMixes(DataGrid from = null)
        {
            var g = from ?? _gOut;
            var sel = g.SelectedItems.OfType<OutRow>().ToList();
            if (sel.Count == 0) return;
            var snap = SnapshotMix();
            int at = sel.Select(o => _outRows.IndexOf(o)).Where(k => k >= 0).DefaultIfEmpty(0).Min();
            var before = _outputs.ToList();
            foreach (var o in sel) { _outputs.Remove(o.R); _outRows.Remove(o); }
            RemapMatrixMixes(before);
            if (_outRows.Count > 0) g.SelectedIndex = Math.Min(at, _outRows.Count - 1);
            BuildMixFromSnapshot(snap, false); BuildPatch(); UpdateSummary();
            Status(sel.Count + " mix(es) deleted.");
        }

        async Task<string> AuxOrder()
        {
            if (_outputs.Count == 0) return "Import an output list first.";
            var d = new OrderDialog("Aux order", _outputs.Count, i => _outputs[i].Name + (_outputs[i].Stereo ? "   (stereo)" : ""), "The console shows the auxes in this order (stereo and mono can be mixed in any order).");
            if (!await d.ShowDialog<bool>(this)) return "Aux order unchanged.";
            var snap = SnapshotMix();
            var before = _outputs;
            _outputs = d.Order.Select(i => _outputs[i]).ToList();
            RemapMatrixMixes(before);
            for (int k = 0; k < _outputs.Count; k++) _outputs[k].Mix = k + 1;
            RebuildOutputRows(); BuildMixFromSnapshot(snap, false); BuildPatch();
            return "Aux order changed (monitor mixes kept).";
        }

        /// <summary>Drag / Alt+arrow move on Inputs: the channels go to the insertion index, the channel numbers stay in sequence
        /// (as Channel order… does), and socket, mic, groups and mix levels travel with each channel.</summary>
        void MoveChannels(List<object> rows, int at)
        {
            var block = new HashSet<InputRow>(rows.OfType<InRow>().Select(r => r.R));
            var next = RowDrag.MoveBlock(_inputs, block, at);
            if (block.Count == 0 || next.SequenceEqual(_inputs)) return;
            var snap = SnapshotMix();
            // only the rows between the first and last changed position are renumbered: a list imported out of
            // channel order (1, 5, 3) keeps the numbers of the rows the move did not touch
            int lo = 0, hi = next.Count - 1;
            while (next[lo] == _inputs[lo]) lo++;
            while (next[hi] == _inputs[hi]) hi--;
            var chans = _inputs.Skip(lo).Take(hi - lo + 1).Select(r => r.Ch).OrderBy(c => c).ToList();
            var from = _inputs.First(block.Contains).Ch;
            for (int k = lo; k <= hi; k++) next[k].Ch = chans[k - lo];
            _inputs = next;
            for (int k = 0; k < next.Count; k++)
            {
                int j = k; while (j < _inRows.Count && _inRows[j].R != next[k]) j++;
                if (j != k && j < _inRows.Count) { var x = _inRows[j]; _inRows.RemoveAt(j); _inRows.Insert(k, x); }   // the DataGrid ignores Move notifications
            }
            foreach (var r in _inRows) r.Refresh();
            ReselectRows(_gIn, _inRows.Where(r => block.Contains(r.R)));
            if (_gPatchIn != null && _gPatchIn.IsEffectivelyVisible) ReselectRows(_gPatchIn, _inRows.Where(r => block.Contains(r.R)));
            _strip.Bind(_gIn.SelectedItem as InRow);
            BuildMixFromSnapshot(snap, false); BuildPatch(); UpdateSummary();
            var first = _inputs.First(block.Contains);
            Status(block.Count == 1 && from == first.Ch ? "'" + first.Name + "' moved; it keeps Ch " + from + " (the list is not in channel order)."
                 : block.Count == 1 ? "Ch " + from + " '" + first.Name + "' moved to Ch " + first.Ch + "; the channels between shifted by one."
                                    : block.Count + " channels moved to Ch " + first.Ch + "–" + _inputs.Last(block.Contains).Ch + ".");
        }

        /// <summary>Drag / Alt+arrow move on Outputs: the mixes go to the insertion index and the aux numbers follow the list.</summary>
        void MoveMixes(List<object> rows, int at)
        {
            var block = new HashSet<OutputRow>(rows.OfType<OutRow>().Select(r => r.R));
            var next = RowDrag.MoveBlock(_outputs, block, at);
            if (block.Count == 0 || next.SequenceEqual(_outputs)) return;
            var snap = SnapshotMix();
            var before = _outputs;
            int from = _outputs.First(block.Contains).Mix;
            _outputs = next;
            RemapMatrixMixes(before);
            for (int k = 0; k < _outputs.Count; k++) _outputs[k].Mix = k + 1;
            for (int k = 0; k < next.Count; k++)
            {
                int j = k; while (j < _outRows.Count && _outRows[j].R != next[k]) j++;
                if (j != k && j < _outRows.Count) { var x = _outRows[j]; _outRows.RemoveAt(j); _outRows.Insert(k, x); }
            }
            foreach (var r in _outRows) r.Refresh();
            ReselectRows(_gOut, _outRows.Where(r => block.Contains(r.R)));
            if (_gPatchOut != null && _gPatchOut.IsEffectivelyVisible) ReselectRows(_gPatchOut, _outRows.Where(r => block.Contains(r.R)));
            BuildMixFromSnapshot(snap, false); BuildPatch(); UpdateSummary();
            var first = _outputs.First(block.Contains);
            Status(block.Count == 1 ? "Aux " + from + " '" + first.Name + "' moved to aux " + first.Mix + "." : block.Count + " mixes moved to aux " + first.Mix + "–" + _outputs.Last(block.Contains).Mix + ".");
        }

        static void ReselectRows(DataGrid g, IEnumerable<object> rows)
        {
            var l = rows.ToList();
            g.SelectedItems.Clear();
            foreach (var r in l) g.SelectedItems.Add(r);
            if (l.Count > 0) g.ScrollIntoView(l[0], null);
        }

        /// <summary>Stereo (or mono) mixes first, each group keeping its order. The showfile's aux display order follows the mix list.</summary>
        string WidthFirst(bool stereo)
        {
            if (_outputs.Count == 0) return "Import an output list first.";
            var next = _outputs.Where(o => o.Stereo == stereo).Concat(_outputs.Where(o => o.Stereo != stereo)).ToList();
            if (next.SequenceEqual(_outputs)) return (stereo ? "Stereo" : "Mono") + " mixes are already first.";
            var snap = SnapshotMix();
            var before = _outputs;
            _outputs = next;
            RemapMatrixMixes(before);
            for (int k = 0; k < _outputs.Count; k++) _outputs[k].Mix = k + 1;
            RebuildOutputRows(); BuildMixFromSnapshot(snap, false); BuildPatch(); UpdateSummary();
            return (stereo ? "Stereo" : "Mono") + " mixes first: the console shows the auxes in this order (monitor mixes kept).";
        }

        // ------------------------------------------------------------ mixes + patch

        /// <summary>Captures current monitor mix levels keyed by exact (InputRow, OutputRow) references so restructuring never resets mixes.</summary>
        Dictionary<Tuple<InputRow, OutputRow>, string> SnapshotMix()
        {
            var map = new Dictionary<Tuple<InputRow, OutputRow>, string>();
            int rc = Math.Min(_mixRows.Count, _mixInRef.Count);
            for (int i = 0; i < rc; i++)
            {
                int cc = Math.Min(_mixRows[i].Count, _mixOutRef.Count);
                for (int m = 0; m < cc; m++)
                    map[Tuple.Create(_mixInRef[i], _mixOutRef[m])] = _mixRows[i][m];
            }
            return map;
        }

        /// <summary>Rebuilds the mix grid while preserving every existing (channel, mix) level. New channels/auxes start at "off" unless newUseRules is true.</summary>
        void BuildMixFromSnapshot(Dictionary<Tuple<InputRow, OutputRow>, string> snap, bool newUseRules)
        {
            if (_mx == null) return;
            var sends = newUseRules ? MixEngine.Generate(_inputs, _outputs, _lib) : null;
            var rows = new ObservableCollection<MixRow>();
            for (int i = 0; i < _inputs.Count; i++)
            {
                var cells = new string[_outputs.Count];
                for (int m = 0; m < _outputs.Count; m++)
                {
                    string v;
                    if (snap != null && snap.TryGetValue(Tuple.Create(_inputs[i], _outputs[m]), out v))
                        cells[m] = v;
                    else if (sends != null)
                        cells[m] = double.IsNegativeInfinity(sends[i, m]) ? "off" : sends[i, m].ToString("0", CultureInfo.InvariantCulture);
                    else
                        cells[m] = "off";
                }
                rows.Add(new MixRow(_inputs[i].Ch, _inputs[i].ConsoleName(), new SolidColorBrush(Ui.RoleColor(_inputs[i].Role)), cells));
            }
            _mixRows = rows;
            _mixInRef = _inputs.ToList();
            _mixOutRef = _outputs.ToList();
            if (_inputs.Count > 0 && _outputs.Count > 0) _mixEdited = true;
            _mx.SetData(rows.ToList(), _outputs.ToList(), _inputs.Select(r => r.Role).ToList());
            _mixEmpty.IsVisible = rows.Count == 0 || _outputs.Count == 0;
            _mx.IsVisible = !_mixEmpty.IsVisible;   // the hint replaces the faders instead of lying on top of them
        }

        /// <param name="keep">typed levels to show instead of the rules' (from a project or undo); used only when its size fits</param>
        void BuildMix(string[][] keep = null, bool allOff = false)
        {
            if (_mx == null) return;
            var sends = allOff ? null : MixEngine.Generate(_inputs, _outputs, _lib);
            if (keep != null && !keep.Any(k => k != null && k.Length == _outputs.Count)) keep = null;
            var rows = new ObservableCollection<MixRow>();
            for (int i = 0; i < _inputs.Count; i++)
            {
                var cells = new string[_outputs.Count];
                bool kept = keep != null && i < keep.Length && keep[i] != null && keep[i].Length == _outputs.Count;
                for (int m = 0; m < _outputs.Count; m++)
                    cells[m] = kept ? keep[i][m] : allOff ? "off" : double.IsNegativeInfinity(sends[i, m]) ? "off" : sends[i, m].ToString("0", CultureInfo.InvariantCulture);
                rows.Add(new MixRow(_inputs[i].Ch, _inputs[i].ConsoleName(), new SolidColorBrush(Ui.RoleColor(_inputs[i].Role)), cells));
            }
            _mixRows = rows;
            _mixInRef = _inputs.ToList();
            _mixOutRef = _outputs.ToList();
            _mx.SetData(rows.ToList(), _outputs.ToList(), _inputs.Select(r => r.Role).ToList());
            _mixEmpty.IsVisible = rows.Count == 0 || _outputs.Count == 0;
            _mx.IsVisible = !_mixEmpty.IsVisible;   // the hint replaces the faders instead of lying on top of them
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
            // compute live duplicate-socket warnings for the split Patch grids (Inputs left, Outputs right)
            var inUsers = new Dictionary<string, List<string>>();
            Action<Dictionary<string, List<string>>, string, string> track = (d, sock, who) =>
            {
                if (string.IsNullOrEmpty(sock)) return;
                List<string> list;
                if (!d.TryGetValue(sock, out list)) d[sock] = list = new List<string>();
                list.Add(who);
            };
            foreach (var r in _inRows)
            {
                var w = "Ch " + r.Ch + " " + r.Name;
                track(inUsers, r.R.Socket, r.Stereo ? w + " L" : w);
                if (r.Stereo) track(inUsers, SocketInfo.RightOf(r.R.Socket), w + " R");
            }
            foreach (var r in _inRows)
            {
                var msgs = new List<string>();
                List<string> u;
                if (r.R.Socket.Length > 0 && inUsers.TryGetValue(r.R.Socket, out u) && u.Count > 1)
                    msgs.Add(SockItem.Label(r.R.Socket) + " used twice (" + string.Join(", ", u) + ")");
                var rs = r.Stereo ? SocketInfo.RightOf(r.R.Socket) : "";
                if (rs.Length > 0 && inUsers.TryGetValue(rs, out u) && u.Count > 1)
                    msgs.Add("R socket " + SockItem.Label(rs) + " used twice (" + string.Join(", ", u) + ")");
                r.PatchWarn = string.Join("\n", msgs);
            }

            var outUsers = new Dictionary<string, List<string>>();
            foreach (var o in _outRows)
            {
                var w = "Aux " + o.Aux + " " + o.Name;
                int legs = o.Stereo ? 2 : 1;
                for (int k = 0; k < legs && k < o.R.Sockets.Count; k++)
                    track(outUsers, o.R.Sockets[k], o.Stereo ? w + (k == 0 ? " L" : " R") : w);
            }
            foreach (var g in _groups)
                for (int k = 0; k < g.Legs() && k < g.Sockets.Count; k++)
                    track(outUsers, g.Sockets[k], "Group " + g.Name + (g.Legs() > 1 ? " #" + (k + 1) : ""));
            foreach (var m in _matrix.Outputs)
                track(outUsers, m.Socket, "Matrix " + m.Name);
            foreach (var o in _outRows)
            {
                var msgs = new List<string>();
                int legs = o.Stereo ? 2 : 1;
                for (int k = 0; k < legs && k < o.R.Sockets.Count; k++)
                {
                    List<string> u;
                    var s = o.R.Sockets[k];
                    if (s.Length > 0 && outUsers.TryGetValue(s, out u) && u.Count > 1)
                        msgs.Add(SockItem.Label(s) + " used twice (" + string.Join(", ", u) + ")");
                }
                o.PatchWarn = string.Join("\n", msgs);
            }
        }

        async void ExportPatch()
        {
            var f = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Patch sheet", SuggestedFileName = Ui.SafeFileName(_title.Length > 0 ? _title : "patch") + " patch.csv", DefaultExtension = "csv",
                FileTypeChoices = new[] { new FilePickerFileType("CSV") { Patterns = new[] { "*.csv" } }, new FilePickerFileType("Excel workbook") { Patterns = new[] { "*.xlsx" } } }
            });
            var path = f == null ? null : f.TryGetLocalPath();
            if (path == null) return;
            bool xlsx = path.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase);
            Func<string, string> csv = v =>
            {
                v = (v ?? "").Replace("\r", " ").Replace("\n", " ");
                // Excel runs "=Sub", "+Click", "-Vox", "@x" as formulas (#NAME? or worse): a leading space keeps them text; numbers like "-3" stay numbers
                double num;
                if (v.Length > 0 && "=+-@".IndexOf(v[0]) >= 0 && !double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out num)) v = " " + v;
                return v.IndexOfAny(new[] { ';', '"', ',' }) >= 0 ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;
            };
            // Excel splits a CSV at the system's list separator: ";" on European systems, "," on English ones (a fixed ";" opened as one column there)
            var sep = CultureInfo.CurrentCulture.TextInfo.ListSeparator;
            if (sep != "," && sep != ";" && sep != "\t") sep = ";";
            var sb = new StringBuilder(string.Join(sep, "Signal", "Socket", "Gain dB", "48V", "Note") + "\r\n");
            var rows = new List<string[]> { new[] { "Signal", "Socket", "Gain dB", "48V", "Note" } };
            foreach (var l in Patcher.Lines(_inputs, _outputs))
            {
                // a stereo R past the rack's last socket ("Mic 49" on a 48-input rack) names no real socket
                var have = l.Output ? SockItem.Out : SockItem.In;
                if (l.Socket.Length > 0 && have.Count > 1 && SockItem.Find(have, l.Socket) == SockItem.None)
                { l.Note = (l.Note.Length > 0 ? l.Note + "; " : "") + "no such socket (" + SocketInfo.Display(l.Socket) + ")"; l.Socket = ""; }
                rows.Add(new[] { l.What, l.Socket.Length > 0 ? SockItem.Label(l.Socket) : "not patched", l.Output ? "" : l.Gain.ToString("0.#", CultureInfo.InvariantCulture), !l.Output && l.Phantom ? "ON" : "", l.Note });
                sb.AppendLine(string.Join(sep,csv(l.What), csv(l.Socket.Length > 0 ? SockItem.Label(l.Socket) : "not patched"), csv(l.Output ? "" : l.Gain.ToString("0.#", CultureInfo.CurrentCulture)), !l.Output && l.Phantom ? "ON" : "", csv(l.Note)));
            }
            // the last export is often still open in Excel, which locks the file
            try { if (xlsx) XlsxWriter.Write(path, "Patch", rows, new[] { 2 }); else File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true)); }
            catch (IOException ex) { await Error(new IOException("Can't write " + Path.GetFileName(path) + ". If it is open in Excel or another program, close it and export again.", ex)); return; }
            catch (UnauthorizedAccessException ex) { await Error(new IOException("No permission to write " + path + ". Choose another folder.", ex)); return; }
            Status("Patch sheet saved: " + path);
        }

        // ------------------------------------------------------------ showfile

        Q3Session LoadTemplate()
        {
            if (!File.Exists(_templatePath)) throw new FileNotFoundException("Template session not found: " + _templatePath);
            var s = Q3Session.Load(_templatePath);
            ApplyPorts(s, _racks, null);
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

        public SessionPlan CurrentPlan() { return _plan ?? SessionPlan.Suggest(_inputs, _outputs, TemplatePlan(), _groups); }

        void UpdateSummary()
        {
            if (_infoPillText == null) return;
            UpdateStats();
            var p = CurrentPlan();
            var session = _title.Length > 0 ? _title : "Untitled";
            var rateKhz = (Rate() / 1000) + " kHz";
            var wide = (p.GroupLcr > 0 ? "+" + p.GroupLcr + " LCR" : "") + (p.GroupLcrs > 0 ? "+" + p.GroupLcrs + " LCRS" : "") + (p.Group51 > 0 ? "+" + p.Group51 + " 5.1" : "");
            bool builtIn = _templatePath == Paths.TemplatePath;
            var tplName = builtIn ? "Built-in default (Quantum3 v22)" : Path.GetFileName(_templatePath);
            _infoPillText.Text = string.Format("{0}  ·  {1} in, {2} mix  ·  {3}", session, _inputs.Count, _outputs.Count, rateKhz);
            var fullTip = string.Format("Session: {0}\nList: {1} inputs, {2} mixes ({3} stereo)\nConsole: {4}, {5} ch, {6}+{7} aux, {8}+{9}{10} grp, {11} spare busses{12}\nTemplate: {13}",
                session, _inputs.Count, _outputs.Count, _outputs.Count(o => o.Stereo),
                rateKhz, p.Inputs, p.MonoAux, p.StereoAux, p.GroupMono, p.GroupStereo, wide, p.SpareBusses(),
                _plan == null ? " (auto)" : " (custom)", tplName);
            ToolTip.SetTip(_infoPill, fullTip);
            if (_lblStructure != null)
            {
                _lblStructure.Text = string.Format("{0}  ·  {1} inputs, {2} mono + {3} stereo auxes, {4}+{5}{6} groups, {7} spare busses{8}",
                    rateKhz, p.Inputs, p.MonoAux, p.StereoAux, p.GroupMono, p.GroupStereo, wide, p.SpareBusses(),
                    _plan == null ? "  (from list)" : "  (custom)");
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
            var suggested = _inputs.Count > 0 || _outputs.Count > 0 ? SessionPlan.Suggest(_inputs, _outputs, tpl, _groups) : null;
            var plan = CurrentPlan();
            var d = new StructureDialog(plan, suggested, _title, Rate(), ChannelItems(plan.Inputs), _outputs.Select((o, i) => new StructItem(i, o.Name, o.Stereo)).ToList(), _structKeys);
            if (!await d.ShowDialog<bool>(this)) return;
            _structKeys = d.Keys;
            _plan = d.Plan;
            _title = d.SessionTitle;
            _rate = d.SampleRate;
            string portNote = "";
            if (_rate == 96000 && _racks.Any(r => r.Rack != "0" && !Q3Ports.Allowed(r.Connection, 96000) && Q3Ports.Uses(r.Connection).Count > 0))
            {
                // 96 kHz: each MADI rack takes two MADI ports, as in Audio I/O
                var moved = Q3Ports.To96(_racks.Select(r => r.Connection).ToList());
                for (int i = 0; i < _racks.Count; i++) if (_racks[i].Rack != "0") _racks[i].Connection = moved[i];
                var stuck = _racks.Where(r => r.Rack != "0" && !Q3Ports.Allowed(r.Connection, 96000) && Q3Ports.Uses(r.Connection).Count > 0).Select(AudioIoDialog.PortName).ToList();
                portNote = " MADI racks now take two ports each (96 kHz)" + (stuck.Count > 0 ? "; no free MADI pair for " + string.Join(", ", stuck) + ": see Audio I/O." : ".");
                TemplateChanged();
            }
            if (d.AuxSendsPre.HasValue) _pre.IsChecked = d.AuxSendsPre.Value;
            var snap = SnapshotMix();
            bool chs = ApplyChannels(d.Channels), auxes = ApplyAuxes(d.Auxes);
            if (chs) RebuildInputRows();
            if (auxes) RebuildOutputRows();
            if (chs || auxes) { BuildMixFromSnapshot(snap, false); BuildPatch(); }
            UpdateSummary();
            Status("Session structure updated." + (chs || auxes ? " Existing monitor mixes preserved." : "") + portNote);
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
            // keep the current width order (stereo first stays stereo first)
            bool stFirst = _outputs.Count > 0 && _outputs[0].Stereo;
            foreach (var stereo in stFirst ? new[] { true, false } : new[] { false, true })
            {
                var part = items.Where(i => i.Stereo == stereo).ToList();
                int last = part.FindLastIndex(i => i.Src >= 0);
                for (int k = 0; k <= last; k++)
                    outs.Add(part[k].Src >= 0 ? _outputs[part[k].Src] : new OutputRow { Name = "Aux " + (items.IndexOf(part[k]) + 1), StereoOverride = stereo });
            }
            // only the widths' own orders count: an interleaved mono / stereo order from "Aux order…" is kept when nothing else changed
            bool changed = outs.Count != _outputs.Count
                || !outs.Where(o => !o.Stereo).SequenceEqual(_outputs.Where(o => !o.Stereo))
                || !outs.Where(o => o.Stereo).SequenceEqual(_outputs.Where(o => o.Stereo));
            if (!changed) return false;
            for (int k = 0; k < outs.Count; k++) outs[k].Mix = k + 1;
            var before = _outputs;
            _outputs = outs;
            RemapMatrixMixes(before);
            return true;
        }

        async void SaveShowfile()
        {
            CommitEdits();
            if (_inputs.Count == 0 && _outputs.Count == 0) { Status("Nothing to write yet: import an input list first.", true); return; }
            var name = Ui.SafeFileName(_title); if (name.Length == 0) name = "showfile";
            var f = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Save Quantum3 showfile", SuggestedFileName = name + ".ses", DefaultExtension = "ses",
                FileTypeChoices = new[] { new FilePickerFileType("Quantum3 session") { Patterns = new[] { "*.ses" } } }
            });
            var path = f == null ? null : f.TryGetLocalPath();
            if (path != null && !path.EndsWith(".ses", StringComparison.OrdinalIgnoreCase) && !File.Exists(path + ".ses")) path += ".ses";   // the console only lists .ses files
            if (path == null) return;
            if (_writing) { Status("A showfile is already being written.", true); return; }
            _writing = true;
            Status("Writing " + Path.GetFileName(path) + "…");
            try
            {
                await WriteShowfileAsync(path);
                Status("Showfile saved: " + path + ". Copy it to the console's Projects folder (or a USB stick) and load it.");
            }
            catch (Exception ex) { await Error(ex); }
            finally { _writing = false; }
        }

        bool _writing;

        Avalonia.Controls.Primitives.ToggleButton _pre;
        HashSet<string> _structKeys = new HashSet<string>();   // Session Structure initial-state keys that are lit
        List<GroupRow> _groups = new List<GroupRow> { new GroupRow { Name = "Master", Stereo = true, Master = true } };
        MatrixSetup _matrix = new MatrixSetup();
        string _matrixKeepPath;   // opened showfile whose matrix the page couldn't hold: while the page stays empty, that matrix is left as is
        string _matrixClearedPath; // template whose matrix the user cleared: the write resets it to factory before applying the page
        string _openedShow;       // the .ses opened for editing (it is the template), null for new shows (kept in the project)

        bool On(string key) { ToggleButton t; return !_opt.TryGetValue(key, out t) || t.IsChecked == true; }

        /// <summary>The Save path without the file picker. Reads the UI here, then loads, writes and checks the session off the UI thread
        /// (a 128-channel show takes seconds), on copies of the lists so edits made meanwhile can't race the writer.</summary>
        public async Task WriteShowfileAsync(string path)
        {
            ReloadLib();
            if (!File.Exists(_templatePath)) throw new FileNotFoundException("Template session not found: " + _templatePath);
            var tplPath = _templatePath;
            var racks = _racks.Select(r => r.Copy()).ToList();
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
                ClearMatrix = _matrixClearedPath != null && _matrixClearedPath == tplPath,
                // an opened untitled show stays untitled (re-saving it must give back the same file); a new show is named after its file
                Title = On("title") ? (_title.Length > 0 ? _title : _openedShow != null && _openedShow == _templatePath ? null : Path.GetFileNameWithoutExtension(path)) : null
            };
            bool hasGrid = _mixRows.Count == _inputs.Count && (_mixRows.Count == 0 || _mixRows[0].Count == _outputs.Count);
            var sends = (_mixEdited || hasGrid) ? ReadMix() : MixEngine.Generate(_inputs, _outputs, _lib);
            var plan = CurrentPlan().Copy();
            var data = ProjectData.FromJson(Capture().ToJson());   // deep copy of inputs, outputs, groups and matrix
            if (_matrixKeepPath != null && _matrixKeepPath == tplPath && !_matrix.InUse) data.Matrix = null;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var log = await Task.Run(() =>
            {
                var s = Q3Session.Load(tplPath);
                var portLog = new StringBuilder();
                ApplyPorts(s, racks, portLog);
                ConformBuiltRacks(s, null, racks);
                if ((opt.SampleRate > 0 ? opt.SampleRate : s.SampleRate) == 96000)
                    foreach (var r in racks.Where(x => x.Used && x.Rack != "0" && !Q3Ports.Allowed(x.Connection, 96000) && Q3Ports.Uses(x.Connection).Count > 0))
                        portLog.AppendLine("Port " + r.Rack + ": " + r.Connection + " carries only 32 channels at 96 kHz. A MADI rack needs a pair (MADI 1/2, 3/4 or 5/6): change it in Audio I/O.");
                List<string> l;
                try { l = ShowfileWriter.Apply(s, plan, data.Inputs, data.Outputs, sends, opt, data.Groups, data.Matrix); l.InsertRange(0, portLog.ToString().Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries)); }
                catch (Exception ex) when (ex is InvalidDataException || ex is ArgumentException || ex is IndexOutOfRangeException)
                {
                    // a damaged template parses but fails part way through the write ("Unexpected surface layout at 1234", or a read past
                    // the end of a damaged block): say which file and what to do
                    throw new InvalidDataException(Path.GetFileName(tplPath) + " can't be written onto: part of it is damaged or laid out in a way this app doesn't know (" + ex.Message + "). Nothing was saved. Use the built-in template or another showfile.", ex);
                }
                var tmp = path + ".tmp";
                try
                {
                    s.Save(tmp);
                    Q3Session.Load(tmp);   // re-parse what we wrote before replacing anything
                    File.Move(tmp, path, true);
                }
                finally
                {
                    if (File.Exists(tmp)) try { File.Delete(tmp); } catch { }
                }
                return l;
            });
            AppLog.Info("showfile written in " + sw.ElapsedMilliseconds + " ms");
            Log(new[] { "---- " + path }.Concat(log));
            if (_logExpander != null) _logExpander.IsExpanded = true;
        }

        // ------------------------------------------------------------ misc

        async void OpenLogs()
        {
            try { Directory.CreateDirectory(AppLog.Dir); await Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(AppLog.Dir)); }
            catch (Exception ex) { await Error(ex); }
        }

        async void OpenConfig()
        {
            try { await Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(_configDir)); }
            catch (Exception ex) { await Error(ex); }
        }

        void Log(string s) { Log(new[] { s }); }

        /// <summary>Appends lines to the write log in one go (setting the TextBox once per line re-lays the whole log each time).</summary>
        void Log(IEnumerable<string> lines)
        {
            var sb = new StringBuilder();
            var now = DateTime.Now.ToString("HH:mm:ss");
            foreach (var s in lines) { AppLog.Info("write | " + s); sb.Append(now).Append("  ").Append(s).Append(Environment.NewLine); }
            if (_log == null) return;
            var t = _log.Text ?? "";
            if (t.Length > 400000) t = "";
            _log.Text = t + sb;
            _log.CaretIndex = _log.Text.Length;
        }

        void Status(string s, bool warn = false)
        {
            if (s == null) return;
            if (warn) AppLog.Warn(s); else AppLog.Info(s);
            _status.Text = s;
            _status.Foreground = warn ? Ui.Red : Ui.Ink;
        }

        Task Error(Exception ex)
        {
            AppLog.Error("action", ex);
            Status("Error: " + ex.Message, true);
            return Alert.Show(this, "List2DiGiCo", ex.Message);
        }
    }
}
