using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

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

    /// <summary>One Audio I/O port of the project (or "0" = the console's local I/O): name, device on a connection, stagebox layout.</summary>
    public class RackSetup
    {
        public string Rack = "";                 // "0" = local, "1".. = port number (the prefix of the socket names)
        public string Label = "";                // the port name on the console; "" = "Rack" + the connection
        public string Device = "";               // Audio I/O device type ("SD Rack", "DMI Dante"...)
        public string Connection = "";           // "MADI 1R", "DMI 1", "Opto 1.11"...
        public string Box = "";                  // built stagebox for an SD Rack; "" = default cards (or the template's, for a template port)
        public bool Used = true;
        public int From;                         // template port it came from; 0 = its own number (older projects), -1 = added
        public Dictionary<string, int> Counts = new Dictionary<string, int>();   // older projects only; no longer used

        public RackSetup Copy() { return new RackSetup { Rack = Rack, Label = Label, Device = Device, Connection = Connection, Box = Box, Used = Used, From = From, Counts = new Dictionary<string, int>(Counts) }; }
        public string Title { get { return Label.Length > 0 ? Label : Rack == "0" ? "Local" : "Rack " + Rack; } }
        public int Port { get { int n; return int.TryParse(Rack, out n) ? n : 0; } }
        /// <summary>The template port whose cards it keeps (0 = none).</summary>
        public int Source { get { return From < 0 ? 0 : From == 0 ? Port : From; } }
    }
}
