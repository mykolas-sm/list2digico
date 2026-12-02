using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace List2DiGiCo.App
{
    /// <summary>The top bar: brand, a File / Edit / View / Tools / Help menu, and the three file actions. It is also the window's
    /// title bar (caption buttons on the right on Windows, traffic lights on the left on macOS).</summary>
    public partial class MainWindow
    {
        const double TopBarHeight = 48;
        Grid _root;
        Control _topActions;

        Control TopBar()
        {
            var logo = Ui.Logo("logo-mark.png", 26);
            var name = new TextBlock { Text = "List2DiGiCo", FontFamily = Ui.Tight, FontSize = 15, FontWeight = FontWeight.Bold, Foreground = Ui.Lavender, VerticalAlignment = VerticalAlignment.Center };
            var brand = logo != null ? Ui.Row(9, logo, name) : Ui.Row(9, name);
            brand.VerticalAlignment = VerticalAlignment.Center;
            brand.Margin = new Thickness(0, 0, 18, 0);
            ToolTip.SetTip(brand, "List2DiGiCo V" + BootScreen.AppVersion + ": input / output list to Quantum showfile");

            var menu = new Menu { VerticalAlignment = VerticalAlignment.Center };
            menu.Classes.Add("addon-top");
            menu.Items.Add(Top("_File",
                Item("New project…", () => { ShowStart(); StartNew(null); }),
                Item("Open project…", () => { ShowStart(); StartOpenView(); }),
                Item("Open Quantum showfile…", async () => await PickAndOpen(true)),
                null,
                Item("Import input / output list…", () => ImportFile(null), "Ctrl+O"),
                Item("Paste from spreadsheet", PasteAny, "Ctrl+Shift+V"),
                null,
                Item("Save project", () => SaveProject(false), "Ctrl+S"),
                Item("Save project as…", () => SaveProject(true), "Ctrl+Shift+S"),
                Item("Save showfile…", SaveShowfile, "Ctrl+E"),
                Item("Export patch sheet…", ExportPatch),
                null,
                Item("Start screen", ShowStart),
                Item("Exit", Close)));
            menu.Items.Add(Top("_Edit",
                Item("Undo", () => Undo(false), "Ctrl+Z"),
                Item("Redo", () => Undo(true), Ui.Mac ? "Ctrl+Shift+Z" : "Ctrl+Y"),
                null,
                Item("Add channel", () => { HideStart(); ShowPage(0); AddChannel(); }),
                Item("Add mix", () => { HideStart(); ShowPage(1); AddMix(); }),
                Item("Channel order…", async () => { HideStart(); Status(await ChannelOrder()); })));
            var view = Top("_View");
            string[] names = { "Inputs", "Outputs", "Mixes", "Groups", "Matrix", "Patch", "Build" };
            for (int i = 0; i < names.Length; i++) { int at = i; view.Items.Add(Item(names[i], () => { HideStart(); ShowPage(at); }, "Ctrl+" + (i + 1))); }
            view.Items.Add(new Separator());
            view.Items.Add(Item("Channel strip", () => { HideStart(); ShowPage(0); ShowStrip(_stripKey == null || _stripKey.IsChecked != true); }));
            var infoItem = Item("Info view", () => { });
            infoItem.ToggleType = MenuItemToggleType.CheckBox; infoItem.IsChecked = true;
            infoItem.Click += (s, e) => ShowInfo(infoItem.IsChecked);
            view.Items.Add(infoItem);
            menu.Items.Add(view);
            menu.Items.Add(Top("_Tools",
                Item("Session structure…", EditStructure, "Ctrl+T"),
                Item("Audio I/O…", EditAudioIo),
                Item("Build stageboxes…", () => { ShowStart(); StartBoxes(); }),
                Item("Microphone / DI database…", () => { ShowStart(); StartMics(); }),
                null,
                Item("Re-apply rules from config", () => { ReloadLib(); Reanalyze(); }),
                Item("Open rules folder", OpenConfig),
                Item("Open log folder", OpenLogs)));
            menu.Items.Add(Top("_Help",
                Item("Keyboard shortcuts", async () => await Alert.Show(this, "Keyboard shortcuts",
                    Ui.KeyText("Ctrl+O  Import a list, project or showfile\nCtrl+S  Save project\nCtrl+Shift+S  Save project as\nCtrl+E  Save showfile\nCtrl+Shift+V  Paste from a spreadsheet\n" +
                    (Ui.Mac ? "Ctrl+Z / Ctrl+Shift+Z" : "Ctrl+Z / Ctrl+Y") + "  Undo / redo\nCtrl+T  Session structure\nCtrl+1 … Ctrl+7  Pages\nDelete  Delete the selected channels or mixes"))),
                Item("About List2DiGiCo", async () => await Alert.Show(this, "List2DiGiCo", "Version " + BootScreen.AppVersion + "\nFrom a band's input / output list to a DiGiCo Quantum showfile."))));

            if (Ui.Mac) { NativeMenu.SetMenu(this, MacMenu.From(menu)); menu.IsVisible = false; }   // macOS: menus live in the system menu bar

            var actions = Ui.Row(8,
                Ui.Key("Import list…", () => ImportFile(null), "A list (PDF, Excel, CSV, TSV), a project (.l2dg) or an existing showfile (.ses) (Ctrl+O). You can also drop a file on the window.", "bar"),
                Ui.Key("Save project", () => SaveProject(false), "Save the project (.l2dg) (Ctrl+S)", "bar"),
                Ui.Key("Save showfile", SaveShowfile, "Write the Quantum3 .ses file (Ctrl+E)", "lav bar"));
            actions.VerticalAlignment = VerticalAlignment.Center;
            _topActions = actions;

            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto"), Height = TopBarHeight,
                Margin = new Thickness(OperatingSystem.IsMacOS() ? 80 : 18, 0, OperatingSystem.IsWindows() ? 150 : 18, 0) };
            Grid.SetColumn(menu, 1); Grid.SetColumn(actions, 3);
            row.Children.Add(brand); row.Children.Add(menu); row.Children.Add(actions);
            // the fill is a separate, click-through layer: empty parts of the bar must stay draggable as the title bar
            var fill = new Border { Background = Ui.Panel, BorderBrush = Ui.Line, BorderThickness = new Thickness(0, 0, 0, 1), IsHitTestVisible = false };
            var g = new Grid();
            g.Children.Add(fill); g.Children.Add(row);
            return g;
        }

        static MenuItem Top(string header, params Control[] items)
        {
            var m = new MenuItem { Header = header };
            foreach (var i in items) m.Items.Add(i ?? (Control)new Separator());
            return m;
        }

        MenuItem Item(string header, Action click, string gesture = null)
        {
            var m = new MenuItem { Header = header };
            if (gesture != null) m.InputGesture = KeyGesture.Parse(Ui.Gesture(gesture));   // shown only; OnKey handles the keys
            m.Click += (s, e) =>
            {
                try { click(); }
                catch (Exception ex) { MenuFailed(header, ex); }
            };
            return m;
        }

        /// <summary>Async actions: an exception would otherwise escape an async void handler and end the app.</summary>
        MenuItem Item(string header, Func<System.Threading.Tasks.Task> click, string gesture = null)
        {
            var m = new MenuItem { Header = header };
            if (gesture != null) m.InputGesture = KeyGesture.Parse(Ui.Gesture(gesture));
            m.Click += async (s, e) =>
            {
                try { await click(); }
                catch (Exception ex) { MenuFailed(header, ex); }
            };
            return m;
        }

        void MenuFailed(string header, Exception ex)
        {
            AppLog.Error("menu " + header, ex);
            Status(header.TrimEnd('…') + " failed: " + ex.Message, true);
        }

        /// <summary>A maximized window with a custom title bar reaches past the screen edges by the frame width; pad the content
        /// back in so the top bar, the rail's bottom keys and the status line are not cut off.</summary>
        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (_root != null && (change.Property == WindowStateProperty || change.Property == OffScreenMarginProperty))
                _root.Margin = WindowState == WindowState.Maximized ? OffScreenMargin : default(Thickness);
        }
    }
}
