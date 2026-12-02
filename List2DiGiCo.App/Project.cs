using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace List2DiGiCo.App
{
    /// <summary>Everything the user has set up, as saved in a .l2dg project (JSON) and kept for undo.</summary>
    public class ProjectData
    {
        public int Version = 1;
        public List<InputRow> Inputs = new List<InputRow>();
        public List<OutputRow> Outputs = new List<OutputRow>();
        public List<GroupRow> Groups;
        public MatrixSetup Matrix;
        public SessionPlan Plan;                     // null = follow the list
        public List<string> StructKeys = new List<string>();
        public string Title = "";
        public int Rate;
        public bool PreFader;
        public string[][] Mix;                       // typed monitor-mix levels; null = built from the rules
        public string Template;                      // null = built-in default
        public Dictionary<string, bool> Options = new Dictionary<string, bool>();
        public List<RackSetup> Racks = new List<RackSetup>();   // Audio I/O: rack names, stagebox types, sockets in use
        public bool Pulse;                                       // Quantum 338 Pulse console (156 channels)
        public bool FromShow;                        // started by opening Template (.ses): an untitled show stays untitled
        public bool KeepMatrix;                      // that show's matrix couldn't be shown: an empty Matrix page leaves it as in the file
        public bool ClearMatrix;                     // the user cleared that show's Matrix page: its matrix goes back to factory on write

        public static readonly JsonSerializerOptions Json = new JsonSerializerOptions { IncludeFields = true, WriteIndented = true };
        public string ToJson() { return JsonSerializer.Serialize(this, Json); }
        public static ProjectData FromJson(string s) { var p = JsonSerializer.Deserialize<ProjectData>(s, Json); if (p != null) p.Sanitize(); return p; }

        /// <summary>A hand-edited or damaged file can hold nulls and out-of-range values the UI never produces: fix them once, here.</summary>
        void Sanitize()
        {
            Func<double, double, double, double, double> clamp = (v, lo, hi, nan) => double.IsNaN(v) ? nan : Math.Max(lo, Math.Min(hi, v));
            Inputs = (Inputs ?? new List<InputRow>()).Where(r => r != null).ToList();
            Outputs = (Outputs ?? new List<OutputRow>()).Where(o => o != null).ToList();
            Groups = (Groups ?? new List<GroupRow>()).Where(g => g != null).ToList();
            // Ch past 128 is kept (the Build page flags it, the writer moves it to a free channel); Ch < 1 gets a unique number.
            // This also runs on every undo step, so it must not renumber anything the app itself produces.
            int topCh = Inputs.Select(r => r.Ch).DefaultIfEmpty(0).Max();
            for (int i = 0; i < Inputs.Count; i++)
            {
                var r = Inputs[i];
                if (r.Ch < 1) r.Ch = ++topCh;
                r.Name = r.Name ?? ""; r.Mic = r.Mic ?? ""; r.Notes = r.Notes ?? ""; r.Role = r.Role ?? ""; r.Eq = r.Eq ?? ""; r.Check = r.Check ?? "";
                r.Socket = r.Socket ?? ""; r.ListInput = r.ListInput ?? ""; r.SocketR = r.SocketR ?? ""; r.NameR = r.NameR ?? "";
                r.Gain = clamp(r.Gain, -20, 60, 0);
                r.Hpf = r.Hpf > 0 ? clamp(r.Hpf, 20, 1000, 0) : 0;
                r.Groups = (r.Groups ?? new List<int> { 0 }).Where(g => g >= 0 && g < Math.Max(1, Groups.Count)).Distinct().ToList();
            }
            int topMix = Outputs.Select(o => o.Mix).DefaultIfEmpty(0).Max();
            foreach (var o in Outputs)
            {
                if (o.Mix < 1) o.Mix = ++topMix;   // like Ch: the app never makes aux 0 or -5, a hand-edited file can
                o.Name = o.Name ?? ""; o.NameR = o.NameR ?? ""; o.Notes = o.Notes ?? "";
                o.BoxOuts = o.BoxOuts ?? new List<int>();
                o.Sockets = (o.Sockets ?? new List<string>()).Select(x => x ?? "").ToList();
            }
            foreach (var g in Groups)
            {
                g.Name = g.Name ?? "";
                g.Sockets = (g.Sockets ?? new List<string>()).Select(x => x ?? "").ToList();
                if (g.Into < -1 || g.Into >= Groups.Count) g.Into = -1;
            }
            // group -> group routing must not loop (A into B into A is a feedback loop on the console); the Groups page prevents it, a file may not
            for (int i = 0; i < Groups.Count; i++)
                for (int g = Groups[i].Into, n = 0; g >= 0 && n <= Groups.Count; g = Groups[g].Into, n++)
                    if (g == i) { Groups[i].Into = -1; break; }
            Matrix = Matrix ?? new MatrixSetup();
            if (Matrix.Inputs != null)
                for (int i = 0; i < Matrix.Inputs.Length; i++)
                {
                    var b = Matrix.Inputs[i];
                    if (b != null && !(b.Kind == 'G' && b.Row >= 0 && b.Row < Groups.Count || b.Kind == 'A' && b.Row >= 0 && b.Row < Outputs.Count) || b != null && (b.Leg < 0 || b.Leg > 5)) Matrix.Inputs[i] = null;
                }
            Matrix.Outputs = (Matrix.Outputs ?? new List<MatrixOut>()).Where(m => m != null).ToList();
            foreach (var m in Matrix.Outputs) { m.Name = m.Name ?? ""; m.Socket = m.Socket ?? ""; m.Sends = m.Sends ?? new Dictionary<int, double>(); }
            if (Mix != null) Mix = Mix.Select(row => row ?? new string[0]).ToArray();
            StructKeys = (StructKeys ?? new List<string>()).Where(k => k != null).ToList();
            Title = Title ?? "";
            Options = Options ?? new Dictionary<string, bool>();
            Racks = (Racks ?? new List<RackSetup>()).Where(r => r != null).ToList();
            foreach (var r in Racks) { r.Rack = r.Rack ?? ""; r.Label = r.Label ?? ""; r.Box = r.Box ?? ""; r.Counts = r.Counts ?? new Dictionary<string, int>(); }
            if (Plan != null) { Plan.StereoChannels = Plan.StereoChannels ?? new List<int>(); Plan.Validate(); }
        }
    }

    public partial class MainWindow
    {
        const string ProjectExt = ".l2dg";
        const string OldProjectExt = ".l2d";      // v1.1.10-1.1.12 projects still open
        const string LegacyProjectExt = ".r2q";   // projects saved before the rename still open
        static bool IsProjectFile(string p) => p != null && (p.EndsWith(ProjectExt, StringComparison.OrdinalIgnoreCase) || p.EndsWith(OldProjectExt, StringComparison.OrdinalIgnoreCase) || p.EndsWith(LegacyProjectExt, StringComparison.OrdinalIgnoreCase));
        string _projectPath;
        string _savedJson;
        bool _allowClose, _closingPrompt;

        // ------------------------------------------------------------ capture / restore

        ProjectData Capture()
        {
            return new ProjectData
            {
                Inputs = _inputs, Outputs = _outputs, Groups = _groups, Matrix = _matrix, Plan = _plan,
                StructKeys = _structKeys.OrderBy(k => k).ToList(), Title = _title, Rate = _rate, PreFader = _pre.IsChecked == true,
                Mix = _mixRows.Count > 0 ? MixCells() : null,
                Template = _templatePath == Paths.TemplatePath ? null : _templatePath,
                Options = _opt.ToDictionary(kv => kv.Key, kv => kv.Value.IsChecked == true),
                Racks = _racks,
                Pulse = SessionPlan.Pulse,
                FromShow = _openedShow != null && _openedShow == _templatePath,
                KeepMatrix = _matrixKeepPath != null && _matrixKeepPath == _templatePath,
                ClearMatrix = _matrixClearedPath != null && _matrixClearedPath == _templatePath
            };
        }

        void Restore(ProjectData p)
        {
            _restoring = true;
            try
            {
                _inputs = p.Inputs ?? new List<InputRow>();
                _outputs = p.Outputs ?? new List<OutputRow>();
                _groups = p.Groups != null && p.Groups.Count > 0 ? p.Groups : new List<GroupRow> { new GroupRow { Name = "Master", Stereo = true, Master = true } };
                _matrix = p.Matrix ?? new MatrixSetup();
                if (_matrix.Inputs == null || _matrix.Inputs.Length != MatrixSetup.Size) { var a = new BusRef[MatrixSetup.Size]; if (_matrix.Inputs != null) Array.Copy(_matrix.Inputs, a, Math.Min(a.Length, _matrix.Inputs.Length)); _matrix.Inputs = a; }
                _plan = p.Plan;
                _structKeys = new HashSet<string>(p.StructKeys ?? new List<string>());
                _title = p.Title ?? "";
                _rate = p.Rate;
                SessionPlan.Pulse = p.Pulse;
                _pre.IsChecked = p.PreFader;
                foreach (var kv in p.Options ?? new Dictionary<string, bool>()) { ToggleButton t; if (_opt.TryGetValue(kv.Key, out t)) t.IsChecked = kv.Value; }

                var tpl = !string.IsNullOrEmpty(p.Template) && File.Exists(p.Template) ? p.Template : Paths.TemplatePath;
                // a template that is there but no longer a readable session (overwritten, damaged) falls back like a missing one
                if (tpl != Paths.TemplatePath && tpl != _templatePath) { try { Q3Session.Load(tpl); } catch (Exception) { tpl = Paths.TemplatePath; } }
                var racks = p.Racks ?? new List<RackSetup>();
                bool racksChanged = JsonSerializer.Serialize(racks, ProjectData.Json) != JsonSerializer.Serialize(_racks, ProjectData.Json);
                _racks = racks.Select(r => r.Copy()).ToList();
                if (tpl != _templatePath || racksChanged) { _templatePath = tpl; LoadSockets(); FillStarts(); _strip.SetSockets(SockItem.In); }
                // only while the project still uses that same .ses (a missing template falls back to the built-in one)
                bool sameShow = p.Template != null && p.Template == _templatePath;
                _openedShow = sameShow && p.FromShow ? _templatePath : null;
                _matrixKeepPath = sameShow && p.KeepMatrix ? _templatePath : null;
                _matrixClearedPath = sameShow && p.ClearMatrix ? _templatePath : null;

                _pairs.Clear();
                _outPairs.Clear();
                RebuildRows();
                BuildGroups();
                BuildMatrix();
                _mixEdited = p.Mix != null;
                BuildMix(p.Mix);
                BuildPatch();
                UpdateSummary();
            }
            finally { _restoring = false; }
        }

        /// <summary>The mix grid as shown (typed or loaded levels).</summary>
        string[][] MixCells() { return _mixRows.Select(r => Enumerable.Range(0, r.Count).Select(m => r[m]).ToArray()).ToArray(); }

        // ------------------------------------------------------------ project files

        async void SaveProject(bool askPath) { await SaveProjectAsync(askPath); }

        async Task<bool> SaveProjectAsync(bool askPath)
        {
            CommitEdits();   // Ctrl+Shift+S while typing a gain used to save the old value
            var path = _projectPath;
            if (askPath || path == null)
            {
                var f = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = "Save project", DefaultExtension = "l2dg",
                    SuggestedFileName = (Ui.SafeFileName(_title).Length == 0 ? "show" : Ui.SafeFileName(_title)) + ProjectExt,
                    FileTypeChoices = new[] { new FilePickerFileType("List2DiGiCo project") { Patterns = new[] { "*" + ProjectExt } } }
                });
                path = f == null ? null : f.TryGetLocalPath();
                if (path != null && !IsProjectFile(path) && !File.Exists(path + ProjectExt)) path += ProjectExt;   // a name typed without the extension would not reopen from Finder (never over a file the dialog did not ask about)
                if (path == null) return false;
            }
            if (WriteProject(path)) return true;
            await Error(_writeError);
            return false;
        }

        Exception _writeError;

        /// <summary>Writes the project file and remembers it in the recent list.</summary>
        bool WriteProject(string path)
        {
            try
            {
                var dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                var tmp = path + ".tmp";
                try
                {
                    File.WriteAllText(tmp, Capture().ToJson());
                    File.Move(tmp, path, true);
                }
                finally
                {
                    if (File.Exists(tmp)) try { File.Delete(tmp); } catch { }
                }
                _projectPath = path;
                _savedJson = SafeJson();
                Recents.Add(path);
                Status("Project saved: " + path);
                return true;
            }
            catch (Exception ex) { _writeError = ex; Status("Could not save the project: " + ex.Message, true); return false; }
        }

        async Task OpenProject(string path)
        {
            try
            {
                ProjectData p;
                string text;
                using (var sr = new StreamReader(TableReader.OpenShared(path))) text = sr.ReadToEnd();   // shared: a sync client or another window may hold it open
                try { p = ProjectData.FromJson(text); }
                catch (System.Text.Json.JsonException jx)
                {
                    AppLog.Warn("project JSON: " + jx.Message);
                    throw new InvalidDataException(Path.GetFileName(path) + " is not a readable List2DiGiCo project. It may be damaged, empty or from another program.");
                }
                if (p == null) throw new InvalidDataException(Path.GetFileName(path) + " is not a List2DiGiCo project.");
                Restore(p);
                _projectPath = path;
                Recents.Add(path);
                ResetUndo();
                _savedJson = _snap;
                ShowPage(0);
                bool tplLost = p.Template != null && _templatePath != p.Template;
                Status("Project opened: " + Path.GetFileName(path) + (!tplLost ? "" : File.Exists(p.Template) ? ". Its template " + Path.GetFileName(p.Template) + " can't be read (damaged or not a showfile): using the built-in default." : ". Its template is missing: using the built-in default."), tplLost);
            }
            catch (Exception ex) { await Error(ex); }
        }

        /// <summary>Opens an existing showfile: it becomes the template, and its channels, auxes, groups, EQ/HPF and sends fill the pages.
        /// Faders and pan are not read, so those write options go off and the file keeps its own.</summary>
        async Task OpenShowfile(string path)
        {
            try
            {
                var s = Q3Session.Load(path);
                SessionPlan.Pulse = s.Pulse;
                var r = await Task.Run(() => s.ReadShow());
                _templatePath = path;
                _racks = new List<RackSetup>();
                _tplPlan = null; _tplRatePath = null;
                LoadSockets(); FillStarts(); _strip.SetSockets(SockItem.In);
                _inputs = r.Inputs; _outputs = r.Mixes;
                _groups = r.Groups.Count > 0 ? r.Groups : new List<GroupRow> { new GroupRow { Name = "Master", Stereo = true, Master = true } };
                _matrix = r.Matrix ?? new MatrixSetup();
                _matrixKeepPath = r.Matrix == null ? path : null;
                _matrixClearedPath = null;
                _openedShow = path;
                _plan = ShowfileWriter.PlanOf(s);
                _title = s.Title ?? Path.GetFileNameWithoutExtension(path);
                _rate = 0;
                _structKeys = new HashSet<string>();
                // everything read back is written back unchanged; faders and pan are not read, so those two stay as in the file
                foreach (var k in _opt.Keys.ToList()) _opt[k].IsChecked = k != "faders" && k != "pan";
                _pre.IsChecked = r.PreFader;
                _projectPath = null;
                _pairs.Clear(); _outPairs.Clear();
                RebuildRows(); BuildGroups(); BuildMatrix();
                _mixEdited = r.Sends != null && r.Sends.Length > 0;
                BuildMix(r.Sends); BuildPatch(); UpdateSummary();
                ResetUndo();
                _savedJson = _snap;
                ShowPage(0);
                Status(string.Format("Opened {0} for editing: {1} channels, {2} auxes, {3} groups. Saving without changes gives back the same file. Faders and pan are kept as in the file.",
                    Path.GetFileName(path), _inputs.Count, _outputs.Count, _groups.Count));
            }
            catch (InvalidDataException ex) { await Error(new InvalidDataException(Path.GetFileName(path) + " can't be opened. " + ex.Message + ".", ex)); }
            catch (Exception ex) { await Error(ex); }
        }

        // ------------------------------------------------------------ undo / redo (snapshots of the whole project)

        readonly List<string> _undo = new List<string>(), _redo = new List<string>();
        string _snap;
        bool _restoring;
        DispatcherTimer _undoTimer;
        const int UndoDepth = 100;

        void StartUndo()
        {
            _undoTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _undoTimer.Tick += (s, e) => TakeSnapshot();
            _undoTimer.Start();
            ResetUndo();
        }

        void ResetUndo() { _undo.Clear(); _redo.Clear(); _snap = SafeJson(); }

        string SafeJson() { try { return Capture().ToJson(); } catch { return null; } }

        /// <summary>Records the current state when it differs from the last one.</summary>
        void TakeSnapshot()
        {
            if (_restoring || _pre == null) return;
            var now = SafeJson();
            if (now == null || now == _snap) return;
            if (_snap != null) { _undo.Add(_snap); if (_undo.Count > UndoDepth) _undo.RemoveAt(0); }
            _redo.Clear();
            _snap = now;
        }

        void Undo(bool redo)
        {
            TakeSnapshot();
            var from = redo ? _redo : _undo; var to = redo ? _undo : _redo;
            if (from.Count == 0) { Status(redo ? "Nothing to redo." : "Nothing to undo."); return; }
            var target = from[from.Count - 1]; from.RemoveAt(from.Count - 1);
            if (_snap != null) to.Add(_snap);
            _snap = target;
            Restore(ProjectData.FromJson(target));
            Status(redo ? "Redone." : "Undone.");
        }

        // ------------------------------------------------------------ close confirmation

        /// <summary>Before something replaces the whole project: false when the user keeps the unsaved work (Cancel, or Save failed).</summary>
        async Task<bool> MayReplaceProject(string opening)
        {
            CommitEdits();   // a value still being typed counts as unsaved work
            if (!HasUnsavedChanges()) return true;
            var choice = await UnsavedDialog.Show(this, _title, _projectPath, opening);
            return choice == UnsavedChoice.Quit || (choice == UnsavedChoice.Save && await SaveProjectAsync(false));
        }

        bool HasUnsavedChanges()
        {
            var now = SafeJson();
            if (now == null) return false;
            if (_savedJson != null && now == _savedJson) return false;
            if (_blankJson != null && now == _blankJson) return false;
            return true;
        }

        /// <summary>Flushes the TextBox / DataGrid cell being typed in (it commits on focus loss), so a save or the dirty check sees it.</summary>
        void CommitEdits()
        {
            if (FocusManager != null) FocusManager.ClearFocus();
            if (_gIn != null) _gIn.CommitEdit();
            if (_gOut != null) _gOut.CommitEdit();
            if (_gPatchIn != null) _gPatchIn.CommitEdit();
            if (_gPatchOut != null) _gPatchOut.CommitEdit();
        }

        async void OnWindowClosing(object sender, WindowClosingEventArgs e)
        {
            if (_allowClose || e.CloseReason == WindowCloseReason.OSShutdown) return;
            // the showfile is written off the UI thread; quitting mid-write would leave a .tmp next to it
            if (_writing) { e.Cancel = true; Status("Wait a moment: the showfile is still being written.", true); return; }
            CommitEdits();
            if (!HasUnsavedChanges()) return;
            e.Cancel = true;
            if (_closingPrompt) return;
            _closingPrompt = true;
            try
            {
                var choice = await UnsavedDialog.Show(this, _title, _projectPath);
                if (choice == UnsavedChoice.Quit)
                {
                    _allowClose = true;
                    Close();
                }
                else if (choice == UnsavedChoice.Save)
                {
                    if (await SaveProjectAsync(false))
                    {
                        _allowClose = true;
                        Close();
                    }
                }
            }
            finally { _closingPrompt = false; }
        }
    }
}
