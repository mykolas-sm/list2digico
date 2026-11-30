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

namespace Rider2Q3.App
{
    /// <summary>Everything the user has set up, as saved in a .r2q project (JSON) and kept for undo.</summary>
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

        public static readonly JsonSerializerOptions Json = new JsonSerializerOptions { IncludeFields = true, WriteIndented = true };
        public string ToJson() { return JsonSerializer.Serialize(this, Json); }
        public static ProjectData FromJson(string s) { return JsonSerializer.Deserialize<ProjectData>(s, Json); }
    }

    public partial class MainWindow
    {
        const string ProjectExt = ".r2q";
        string _projectPath;

        // ------------------------------------------------------------ capture / restore

        ProjectData Capture()
        {
            return new ProjectData
            {
                Inputs = _inputs, Outputs = _outputs, Groups = _groups, Matrix = _matrix, Plan = _plan,
                StructKeys = _structKeys.OrderBy(k => k).ToList(), Title = _title, Rate = _rate, PreFader = _pre.IsChecked == true,
                Mix = _mixEdited ? MixCells() : null,
                Template = _templatePath == Paths.TemplatePath ? null : _templatePath,
                Options = _opt.ToDictionary(kv => kv.Key, kv => kv.Value.IsChecked == true),
                Racks = _racks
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
                _pre.IsChecked = p.PreFader;
                foreach (var kv in p.Options ?? new Dictionary<string, bool>()) { ToggleButton t; if (_opt.TryGetValue(kv.Key, out t)) t.IsChecked = kv.Value; }

                var tpl = !string.IsNullOrEmpty(p.Template) && File.Exists(p.Template) ? p.Template : Paths.TemplatePath;
                var racks = p.Racks ?? new List<RackSetup>();
                bool racksChanged = JsonSerializer.Serialize(racks, ProjectData.Json) != JsonSerializer.Serialize(_racks, ProjectData.Json);
                _racks = racks.Select(r => r.Copy()).ToList();
                if (tpl != _templatePath || racksChanged) { _templatePath = tpl; LoadSockets(); FillStarts(); _strip.SetSockets(SockItem.In); }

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

        async void SaveProject(bool askPath)
        {
            var path = _projectPath;
            if (askPath || path == null)
            {
                var f = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = "Save project", DefaultExtension = "r2q",
                    SuggestedFileName = (string.IsNullOrEmpty(_title) ? "show" : _title) + ProjectExt,
                    FileTypeChoices = new[] { new FilePickerFileType("Rider2Q3 project") { Patterns = new[] { "*" + ProjectExt } } }
                });
                path = f == null ? null : f.TryGetLocalPath();
                if (path == null) return;
            }
            if (!WriteProject(path)) await Error(_writeError);
        }

        Exception _writeError;

        /// <summary>Writes the project file and remembers it in the recent list.</summary>
        bool WriteProject(string path)
        {
            try
            {
                File.WriteAllText(path, Capture().ToJson());
                _projectPath = path;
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
                var p = ProjectData.FromJson(File.ReadAllText(path));
                if (p == null) throw new InvalidDataException("Not a Rider2Q3 project: " + Path.GetFileName(path));
                Restore(p);
                _projectPath = path;
                Recents.Add(path);
                ResetUndo();
                ShowPage(0);
                Status("Project opened: " + Path.GetFileName(path) + (p.Template != null && !File.Exists(p.Template) ? ". Its template is missing: using the built-in default." : ""), p.Template != null && !File.Exists(p.Template));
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
                var r = await Task.Run(() => s.ReadShow());
                _templatePath = path;
                _racks = new List<RackSetup>();
                _tplPlan = null; _tplRatePath = null;
                LoadSockets(); FillStarts(); _strip.SetSockets(SockItem.In);
                _inputs = r.Inputs; _outputs = r.Mixes;
                _groups = r.Groups.Count > 0 ? r.Groups : new List<GroupRow> { new GroupRow { Name = "Master", Stereo = true, Master = true } };
                _matrix = new MatrixSetup();
                _plan = ShowfileWriter.PlanOf(s);
                _title = s.Title ?? Path.GetFileNameWithoutExtension(path);
                _rate = 0;
                _structKeys = new HashSet<string>();
                // everything read back is written back unchanged; faders and pan are not read, so those two stay as in the file
                foreach (var k in _opt.Keys.ToList()) _opt[k].IsChecked = k != "faders" && k != "pan";
                _pre.IsChecked = r.PreFader;
                _projectPath = null;
                RebuildRows(); BuildGroups(); BuildMatrix();
                _mixEdited = r.Sends != null && r.Sends.Length > 0;
                BuildMix(r.Sends); BuildPatch(); UpdateSummary();
                ResetUndo();
                ShowPage(0);
                Status(string.Format("Opened {0} for editing: {1} channels, {2} auxes, {3} groups. Saving without changes gives back the same file. Faders and pan are kept as in the file.",
                    Path.GetFileName(path), _inputs.Count, _outputs.Count, _groups.Count));
            }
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
    }
}
