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
using Avalonia.Data;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;

namespace Rider2Q3.Mac
{
    /// <summary>Cross-platform main window; same flow as the Windows MainForm (import → review tabs → structure → save .ses).</summary>
    public class MainWindow : Window
    {
        Library _lib;
        readonly string _configDir;
        List<InputRow> _inputs = new List<InputRow>();
        List<OutputRow> _outputs = new List<OutputRow>();

        readonly ObservableCollection<InRow> _inRows = new ObservableCollection<InRow>();
        readonly ObservableCollection<OutRow> _outRows = new ObservableCollection<OutRow>();
        ObservableCollection<MixRow> _mixRows;
        DataGrid _gIn, _gOut, _gMix, _gPatch;
        ComboBox _cbBox;
        NumericUpDown _numStart;
        TextBox _txtLog;
        CheckBox _chkNames, _chkEq, _chkFaders, _chkAuxNames, _chkAuxSends, _chkPan;
        TextBlock _status, _lblStructure, _lblTemplate;
        string _templatePath = Paths.TemplatePath;
        SessionPlan _plan;          // null = follow the imported list

        static readonly IBrush Panel2 = new SolidColorBrush(Color.FromRgb(40, 43, 48)), Dim = new SolidColorBrush(Color.FromRgb(170, 175, 182)),
            Accent = new SolidColorBrush(Color.FromRgb(255, 140, 0)), Warn = new SolidColorBrush(Color.FromRgb(230, 120, 30));

        public MainWindow()
        {
            Title = "Rider → Quantum3   ·   input/output list to DiGiCo showfile";
            Width = 1400; Height = 900;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            _configDir = Paths.UserConfigDir();
            _lib = Library.Load(_configDir);

            var top = new WrapPanel { Background = Panel2, Margin = new Thickness(0) };
            top.Children.Add(Btn("Import input list…", async () => await ImportInputs()));
            top.Children.Add(Btn("Paste inputs", async () => await PasteInputs()));
            top.Children.Add(Btn("Import output list…", async () => await ImportOutputs()));
            top.Children.Add(Btn("Paste outputs", async () => await PasteOutputs()));
            top.Children.Add(Btn("Re-apply rules", () => { ReloadLib(); Reanalyze(); }));
            top.Children.Add(Btn("Rebuild monitor mixes", () => { PullTables(); BuildMix(); }));
            top.Children.Add(Btn("Open config folder", async () => await OpenConfigFolder()));

            _status = new TextBlock { Text = "Import an input list (.xlsx / .csv / paste from Excel) to start.", Margin = new Thickness(8, 4) };
            var statusBar = new Border { Background = Panel2, Child = _status };

            var tabs = new TabControl();
            tabs.Items.Add(InputsPage());
            tabs.Items.Add(OutputsPage());
            tabs.Items.Add(MixPage());
            tabs.Items.Add(PatchPage());
            tabs.Items.Add(ConsolePage());
            tabs.SelectionChanged += (s, e) => { if (e.Source == tabs) UpdateStructureLabel(); };

            var dock = new DockPanel();
            DockPanel.SetDock(top, Dock.Top); dock.Children.Add(top);
            DockPanel.SetDock(statusBar, Dock.Bottom); dock.Children.Add(statusBar);
            dock.Children.Add(tabs);
            Content = dock;
        }

        // ------------------------------------------------------------ widgets

        static Button Btn(string text, Action click)
        {
            var b = new Button { Content = text, Margin = new Thickness(3), Padding = new Thickness(10, 5) };
            b.Click += (s, e) => click();
            return b;
        }

        static Button Btn(string text, Func<Task> click)
        {
            var b = new Button { Content = text, Margin = new Thickness(3), Padding = new Thickness(10, 5) };
            b.Click += async (s, e) => await click();
            return b;
        }

        static DataGrid Grid()
        {
            return new DataGrid
            {
                AutoGenerateColumns = false, CanUserReorderColumns = false, CanUserSortColumns = false,
                GridLinesVisibility = DataGridGridLinesVisibility.All, SelectionMode = DataGridSelectionMode.Extended,
                HeadersVisibility = DataGridHeadersVisibility.Column, RowHeight = 26
            };
        }

        static DataGridTextColumn Col(string header, string path, bool readOnly = false)
        {
            return new DataGridTextColumn { Header = header, Binding = new Binding(path) { Mode = readOnly ? BindingMode.OneWay : BindingMode.TwoWay }, IsReadOnly = readOnly };
        }

        static TextBlock Hint(string t)
        {
            return new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap, Foreground = Dim, Margin = new Thickness(8, 6, 8, 6) };
        }

        static TabItem Page(string header, Control hint, Control body, Control bar = null)
        {
            var d = new DockPanel();
            DockPanel.SetDock(hint, Dock.Top); d.Children.Add(hint);
            if (bar != null) { DockPanel.SetDock(bar, Dock.Top); d.Children.Add(bar); }
            d.Children.Add(body);
            return new TabItem { Header = header, Content = d };
        }

        // ------------------------------------------------------------ pages

        TabItem InputsPage()
        {
            _gIn = Grid();
            _gIn.Columns.Add(Col("Ch", "Ch"));
            _gIn.Columns.Add(Col("Name", "Name"));
            _gIn.Columns.Add(Col("Mic", "Mic"));
            _gIn.Columns.Add(Col("Notes", "Notes"));
            _gIn.Columns.Add(Col("Role", "Role"));
            _gIn.Columns.Add(Col("Gain dB", "Gain"));
            _gIn.Columns.Add(new DataGridCheckBoxColumn { Header = "48V", Binding = new Binding("Phantom") { Mode = BindingMode.TwoWay } });
            _gIn.Columns.Add(Col("HPF Hz", "Hpf"));
            _gIn.Columns.Add(Col("EQ (freq/gain/Q …)", "Eq"));
            var check = Col("Check", "Check");
            check.Foreground = Warn;
            _gIn.Columns.Add(check);
            _gIn.ItemsSource = _inRows;
            return Page("1 · Inputs", Hint("Everything is editable. Role, gain, 48V, HPF and EQ come from config/mics.txt and config/instruments.txt — edit those to teach the app your mics. EQ format: \"350/-4/2\" = 350 Hz, -4 dB, Q 2."), _gIn);
        }

        TabItem OutputsPage()
        {
            _gOut = Grid();
            _gOut.Columns.Add(Col("Aux", "Aux"));
            _gOut.Columns.Add(Col("Name", "Name"));
            _gOut.Columns.Add(Col("Stagebox outs", "Outs"));
            _gOut.Columns.Add(Col("Mix type", "Kind", true));
            _gOut.ItemsSource = _outRows;
            return Page("2 · Outputs / Auxes", Hint("Stagebox outs: \"1,2\" = stereo IEM pair. Mix type is detected from the name (drummer / bass / horn / person / wedge…) and drives the monitor mix."), _gOut);
        }

        TabItem MixPage()
        {
            _gMix = Grid();
            _gMix.FrozenColumnCount = 2;
            return Page("3 · Monitor mixes", Hint("Send levels in dB (\"off\" = send off). Generated from names: each musician gets their own source up front, drummer gets kit + click, bass gets kick, horns hear the section, singers hear themselves over the other vocals. Timecode is never sent."), _gMix);
        }

        TabItem PatchPage()
        {
            var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6), Spacing = 6 };
            bar.Children.Add(new TextBlock { Text = "Stagebox:", VerticalAlignment = VerticalAlignment.Center });
            _cbBox = new ComboBox { Width = 300, ItemsSource = _lib.Boxes.ToList() };
            if (_lib.Boxes.Count > 0) _cbBox.SelectedIndex = 0;
            _cbBox.SelectionChanged += (s, e) => BuildPatch();
            bar.Children.Add(_cbBox);
            bar.Children.Add(new TextBlock { Text = "First input socket:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) });
            _numStart = new NumericUpDown { Minimum = 1, Maximum = 512, Value = 1, Increment = 1, FormatString = "0", Width = 120 };
            _numStart.ValueChanged += (s, e) => BuildPatch();
            bar.Children.Add(_numStart);
            bar.Children.Add(Btn("Export patch sheet (CSV)…", async () => await ExportPatch()));
            _gPatch = Grid();
            _gPatch.IsReadOnly = true;
            _gPatch.Columns.Add(Col("Signal", "Signal", true));
            _gPatch.Columns.Add(Col("Rack", "Rack", true));
            _gPatch.Columns.Add(Col("Socket", "Socket", true));
            _gPatch.Columns.Add(Col("Note", "Note", true));
            return Page("4 · Stagebox & patch", Hint("Socket assignment for the selected rack(s). Patching is not written into the showfile yet, so this is the patch sheet to apply in Quantum3 (Patch > Inputs/Outputs)."), _gPatch, bar);
        }

        TabItem ConsolePage()
        {
            var left = new StackPanel { Width = 380, Margin = new Thickness(10), Spacing = 2 };
            Func<string, TextBlock> lbl = t => new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(3, 10, 3, 2), FontWeight = FontWeight.SemiBold };
            Func<TextBlock> info = () => new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Dim, Margin = new Thickness(3, 0, 3, 2) };
            left.Children.Add(lbl("Template session"));
            _lblTemplate = info(); left.Children.Add(_lblTemplate);
            left.Children.Add(Btn("Use another template (.ses)…", async () => await PickTemplate()));
            left.Children.Add(lbl("Session structure"));
            _lblStructure = info(); left.Children.Add(_lblStructure);
            left.Children.Add(Btn("Session Structure…", async () => await EditStructure()));

            left.Children.Add(lbl("What to write"));
            _chkNames = Chk("Channel names", left);
            _chkEq = Chk("HPF + EQ", left);
            _chkFaders = Chk("Faders at 0 dB (inputs + auxes)", left);
            _chkPan = Chk("Pan L/R channels (name ends in L / R)", left);
            _chkAuxNames = Chk("Aux names", left);
            _chkAuxSends = Chk("Monitor mix (aux sends)", left);
            var save = Btn("▶  SAVE SHOWFILE (.ses)…", async () => await SaveShowfile());
            save.Background = Accent; save.Foreground = Brushes.Black; save.FontWeight = FontWeight.Bold; save.Margin = new Thickness(3, 14, 3, 3);
            left.Children.Add(save);
            var note = info(); note.Margin = new Thickness(3, 10, 3, 2);
            note.Text = "Analog gain and 48V live on the stagebox sockets and are not written yet; the Inputs tab lists them for setting on the console.";
            left.Children.Add(note);

            _txtLog = new TextBox
            {
                IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap,
                FontFamily = new FontFamily("Menlo, Consolas, monospace"), FontSize = 12,
                Background = new SolidColorBrush(Color.FromRgb(18, 19, 22)), Foreground = new SolidColorBrush(Color.FromRgb(160, 230, 160)),
                VerticalContentAlignment = VerticalAlignment.Top
            };
            ScrollViewer.SetHorizontalScrollBarVisibility(_txtLog, Avalonia.Controls.Primitives.ScrollBarVisibility.Auto);
            var d = new DockPanel();
            var scroll = new ScrollViewer { Content = left };
            DockPanel.SetDock(scroll, Dock.Left); d.Children.Add(scroll);
            d.Children.Add(_txtLog);
            UpdateStructureLabel();
            return new TabItem { Header = "5 · Build showfile", Content = d };
        }

        static CheckBox Chk(string t, Panel parent)
        {
            var c = new CheckBox { Content = t, IsChecked = true };
            parent.Children.Add(c);
            return c;
        }

        // ------------------------------------------------------------ data flow

        void ReloadLib() { _lib = Library.Load(_configDir); }

        async Task<string> PickFile(string title)
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = title, AllowMultiple = false,
                FileTypeFilter = new[] { new FilePickerFileType("Spreadsheets") { Patterns = new[] { "*.xlsx", "*.xlsm", "*.csv", "*.tsv", "*.txt" } }, FilePickerFileTypes.All }
            });
            return files.Count > 0 ? files[0].TryGetLocalPath() : null;
        }

        async Task<string> ClipboardText()
        {
            var cb = Clipboard;
            return cb == null ? null : await cb.TryGetTextAsync();
        }

        async Task ImportInputs()
        {
            var f = await PickFile("Input list");
            if (f == null) return;
            try { LoadInputs(TableReader.Read(f)); } catch (Exception ex) { await Error(ex); }
        }

        async Task PasteInputs()
        {
            var t = await ClipboardText();
            if (string.IsNullOrEmpty(t)) { Status("Clipboard has no text. Copy the input list cells in Excel/Numbers/Sheets first."); return; }
            LoadInputs(TableReader.Parse(t, null));
        }

        async Task ImportOutputs()
        {
            var f = await PickFile("Output list");
            if (f == null) return;
            try { LoadOutputs(TableReader.Read(f)); } catch (Exception ex) { await Error(ex); }
        }

        async Task PasteOutputs()
        {
            var t = await ClipboardText();
            if (string.IsNullOrEmpty(t)) { Status("Clipboard has no text. Copy the output list cells first."); return; }
            LoadOutputs(TableReader.Parse(t, null));
        }

        public void LoadInputs(List<string[]> rows)
        {
            _inputs = ListParser.ParseInputs(rows);
            foreach (var r in _inputs) Analyzer.Apply(r, _lib);
            PushInputs();
            BuildMix();
            BuildPatch();
            Status(_inputs.Count + " inputs imported. " + _inputs.Count(r => r.Check.Length > 0) + " need a look (see Check column).");
        }

        public void LoadOutputs(List<string[]> rows)
        {
            _outputs = ListParser.ParseOutputs(rows);
            PushOutputs();
            BuildMix();
            BuildPatch();
            Status(_outputs.Count + " aux mixes imported.");
        }

        void Reanalyze()
        {
            PullTables();
            foreach (var r in _inputs) Analyzer.Apply(r, _lib);
            PushInputs();
            BuildMix();
            Status("Rules re-applied from config files.");
        }

        void PushInputs()
        {
            _inRows.Clear();
            foreach (var r in _inputs)
                _inRows.Add(new InRow { Ch = r.Ch, Name = r.Name, Mic = r.Mic, Notes = r.Notes, Role = r.Role, Gain = r.Gain, Phantom = r.Phantom, Hpf = r.Hpf, Eq = r.Eq, Check = r.Check });
        }

        void PushOutputs()
        {
            _outRows.Clear();
            foreach (var o in _outputs)
            {
                string role, num; List<string> tok;
                var kind = MixEngine.ClassifyAux(o.Name, _lib, out role, out num, out tok);
                _outRows.Add(new OutRow
                {
                    Aux = o.Mix, Name = o.Name, Outs = string.Join(",", o.BoxOuts),
                    Kind = kind + (role != "" ? " (" + role + (num != "" ? " " + num : "") + ")" : tok.Count > 0 ? " (" + string.Join(" ", tok) + ")" : "")
                });
            }
        }

        /// <summary>Reads user edits back from the grids.</summary>
        void PullTables()
        {
            if (_gIn == null || _gOut == null) return;
            _gIn.CommitEdit(); _gOut.CommitEdit(); if (_gMix != null) _gMix.CommitEdit();
            _inputs = new List<InputRow>();
            foreach (var d in _inRows)
            {
                if (d.Name == null) continue;
                _inputs.Add(new InputRow
                {
                    Ch = d.Ch, Name = d.Name ?? "", Mic = d.Mic ?? "", Notes = d.Notes ?? "", Role = d.Role ?? "",
                    Gain = d.Gain, Phantom = d.Phantom, Hpf = d.Hpf, Eq = d.Eq ?? "", Check = d.Check ?? ""
                });
            }
            _outputs = new List<OutputRow>();
            foreach (var d in _outRows)
            {
                var o = new OutputRow { Mix = d.Aux, Name = d.Name ?? "" };
                foreach (var s in (d.Outs ?? "").Split(new[] { ',', ' ', '/' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    int n; if (int.TryParse(s, out n)) o.BoxOuts.Add(n);
                }
                _outputs.Add(o);
            }
        }

        void BuildMix()
        {
            _gMix.Columns.Clear();
            _gMix.Columns.Add(Col("Ch", "Ch", true));
            _gMix.Columns.Add(Col("Name", "Name", true));
            for (int m = 0; m < _outputs.Count; m++)
                _gMix.Columns.Add(new DataGridTextColumn { Header = _outputs[m].Mix + " " + _outputs[m].Name, Binding = new Binding("[" + m + "]") { Mode = BindingMode.TwoWay } });
            var sends = MixEngine.Generate(_inputs, _outputs, _lib);
            _mixRows = new ObservableCollection<MixRow>();
            for (int i = 0; i < _inputs.Count; i++)
            {
                var cells = new string[_outputs.Count];
                for (int m = 0; m < _outputs.Count; m++)
                    cells[m] = double.IsNegativeInfinity(sends[i, m]) ? "off" : sends[i, m].ToString("0", CultureInfo.InvariantCulture);
                _mixRows.Add(new MixRow(_inputs[i].Ch, _inputs[i].Name, cells));
            }
            _gMix.ItemsSource = _mixRows;
        }

        double[,] ReadMix()
        {
            _gMix.CommitEdit();
            var res = new double[_inputs.Count, _outputs.Count];
            for (int i = 0; i < _inputs.Count; i++)
                for (int m = 0; m < _outputs.Count; m++)
                {
                    double d = MixEngine.Off;
                    if (_mixRows != null && i < _mixRows.Count && m < _mixRows[i].Count)
                    {
                        var v = (_mixRows[i][m] ?? "").Trim().Replace(',', '.');
                        if (!double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) d = MixEngine.Off;
                    }
                    res[i, m] = d;
                }
            return res;
        }

        void BuildPatch()
        {
            var box = _cbBox == null ? null : _cbBox.SelectedItem as StageboxType;
            if (box == null || _gPatch == null) return;
            var rows = new List<PatchRow>();
            var ins = Patcher.Inputs(_inputs, box, (int)(_numStart.Value ?? 1));
            foreach (var l in ins) rows.Add(new PatchRow { Signal = l.What, Rack = l.Rack, Socket = l.Socket, Note = l.Note });
            var outs = Patcher.Outputs(_outputs, box);
            foreach (var l in outs) rows.Add(new PatchRow { Signal = l.What, Rack = l.Rack, Socket = l.Socket, Note = l.Note });
            _gPatch.ItemsSource = rows;
            int racks = Math.Max(ins.Count > 0 ? ins.Max(l => l.Rack) : 0, outs.Count > 0 ? outs.Max(l => l.Rack) : 0);
            if (racks > 1) Status("Needs " + racks + " × " + box.Name + " for " + _inputs.Count + " inputs / " + outs.Count + " outputs.");
        }

        async Task ExportPatch()
        {
            var rows = _gPatch.ItemsSource as List<PatchRow>;
            if (rows == null) { Status("Import a list first."); return; }
            var f = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Export patch sheet", SuggestedFileName = "patch.csv", DefaultExtension = "csv",
                FileTypeChoices = new[] { new FilePickerFileType("CSV") { Patterns = new[] { "*.csv" } } }
            });
            var path = f == null ? null : f.TryGetLocalPath();
            if (path == null) return;
            try
            {
                var sb = new StringBuilder("Signal;Rack;Socket;Note\r\n");
                foreach (var r in rows) sb.Append(r.Signal + ";" + r.Rack + ";" + r.Socket + ";" + r.Note + "\r\n");
                File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
                Status("Patch sheet saved: " + path);
            }
            catch (Exception ex) { await Error(ex); }
        }

        async Task OpenConfigFolder()
        {
            var ok = await Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(_configDir));
            if (!ok) Status("Config folder: " + _configDir);
        }

        // ------------------------------------------------------------ showfile

        Q3Session LoadTemplate()
        {
            if (!File.Exists(_templatePath)) throw new FileNotFoundException("Template session not found: " + _templatePath);
            return Q3Session.Load(_templatePath);
        }

        SessionPlan TemplatePlan()
        {
            try { return ShowfileWriter.PlanOf(LoadTemplate()); }
            catch { return new SessionPlan(); }
        }

        SessionPlan EffectivePlan()
        {
            return _plan ?? SessionPlan.Suggest(_inputs, _outputs, TemplatePlan());
        }

        void UpdateStructureLabel()
        {
            if (_lblStructure == null) return;
            PullTables();
            var p = EffectivePlan();
            _lblStructure.Text = string.Format("{0} inputs, {1} mono + {2} stereo auxes, {3} mono + {4} stereo groups{5}",
                p.Inputs, p.MonoAux, p.StereoAux, p.GroupMono, p.GroupStereo, _plan == null ? "  (from the list)" : "  (set by you)");
            _lblTemplate.Text = _templatePath;
        }

        async Task PickTemplate()
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Template session", AllowMultiple = false,
                FileTypeFilter = new[] { new FilePickerFileType("Quantum3 session") { Patterns = new[] { "*.ses" } } }
            });
            var path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
            if (path == null) return;
            try { Q3Session.Load(path); _templatePath = path; UpdateStructureLabel(); }
            catch (Exception ex) { await Error(ex); }
        }

        async Task EditStructure()
        {
            PullTables();
            var tpl = TemplatePlan();
            var suggested = _inputs.Count > 0 || _outputs.Count > 0 ? SessionPlan.Suggest(_inputs, _outputs, tpl) : null;
            var dlg = new SessionStructureWindow(EffectivePlan(), suggested, Path.GetFileName(_templatePath));
            var p = await dlg.ShowDialog<SessionPlan>(this);
            if (p == null) return;
            _plan = p;
            UpdateStructureLabel();
        }

        async Task SaveShowfile()
        {
            ReloadLib();
            PullTables();
            if (_inputs.Count == 0 && _outputs.Count == 0) { Status("Nothing to write — import an input list first."); return; }
            var f = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Save Quantum3 showfile", SuggestedFileName = "showfile.ses", DefaultExtension = "ses",
                FileTypeChoices = new[] { new FilePickerFileType("Quantum3 session") { Patterns = new[] { "*.ses" } } }
            });
            var path = f == null ? null : f.TryGetLocalPath();
            if (path == null) return;
            try { WriteShowfile(path); }
            catch (Exception ex) { await Error(ex); }
        }

        /// <summary>The Save button's work after the file picker: grids → ShowfileWriter.Apply → verified .ses at <paramref name="path"/>.</summary>
        internal void WriteShowfile(string path)
        {
            PullTables();
            var s = LoadTemplate();
            var opt = new WriteOptions
            {
                Names = _chkNames.IsChecked == true, Eq = _chkEq.IsChecked == true, Faders = _chkFaders.IsChecked == true, Pan = _chkPan.IsChecked == true,
                AuxNames = _chkAuxNames.IsChecked == true, AuxSends = _chkAuxSends.IsChecked == true
            };
            var log = ShowfileWriter.Apply(s, EffectivePlan(), _inputs, _outputs, _mixRows != null ? ReadMix() : MixEngine.Generate(_inputs, _outputs, _lib), opt);
            var tmp = path + ".tmp";
            s.Save(tmp);
            Q3Session.Load(tmp);   // re-parse what we wrote before replacing anything
            File.Move(tmp, path, true);
            Log("---- " + path);
            foreach (var l in log) Log(l);
            Status("Showfile saved: " + path + "  — copy it to the console's Projects folder (or USB) and load it.");
        }

        /// <summary>Test hook: the structure the next save would build.</summary>
        internal SessionPlan CurrentPlan() { PullTables(); return EffectivePlan(); }

        // ------------------------------------------------------------ misc

        void Log(string s)
        {
            var t = _txtLog.Text ?? "";
            if (t.Length > 400000) t = "";
            _txtLog.Text = t + DateTime.Now.ToString("HH:mm:ss.fff") + "  " + s + Environment.NewLine;
            _txtLog.CaretIndex = _txtLog.Text.Length;
        }

        void Status(string s) { _status.Text = s; }

        async Task Error(Exception ex)
        {
            Status("Error: " + ex.Message);
            await MessageDialog.Show(this, "Rider → Quantum3", ex.Message);
        }
    }
}
