using System.Globalization;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using List2DiGiCo;

/// <summary>Regression check: each fixture's import, PDF picker proposal and written showfile (regular and Pulse) as text, compared with
/// tests/golden/&lt;fixture&gt;.txt. "--update" rewrites the golden files. Exit code 1 when anything differs or a golden file is missing.</summary>
static class Regression
{
    static int Main(string[] args)
    {
        bool update = args.Contains("--update");
        // --culture=tr-TR: the same goldens must hold whatever the machine's language (dotless i, decimal comma)
        var cul = args.FirstOrDefault(a => a.StartsWith("--culture="));
        if (cul != null) CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = new CultureInfo(cul.Substring(10));
        var tests = FindTests();
        string fixtures = Path.Combine(tests, "fixtures"), golden = Path.Combine(tests, "golden");
        string core = Path.Combine(tests, "..", "List2DiGiCo");
        var lib = Library.Load(Path.Combine(core, "config"));
        var template = Path.Combine(core, "templates", "default.ses");
        Directory.CreateDirectory(golden);
        int same = 0, changed = 0, added = 0;
        foreach (var f in Directory.GetFiles(fixtures).OrderBy(x => x, StringComparer.Ordinal))
        {
            var text = Describe(f, lib, template).Replace("\r\n", "\n");
            var g = Path.Combine(golden, Path.GetFileName(f) + ".txt");
            var old = File.Exists(g) ? File.ReadAllText(g).Replace("\r\n", "\n") : null;
            if (old == text) { same++; continue; }
            if (old == null) added++; else changed++;
            Console.WriteLine((old == null ? "NEW  " : "DIFF ") + Path.GetFileName(f));
            if (old != null) PrintDiff(old, text);
            if (update) File.WriteAllText(g, text, new UTF8Encoding(false));
        }
        foreach (var g in Directory.GetFiles(golden, "*.txt"))
            if (!File.Exists(Path.Combine(fixtures, Path.GetFileNameWithoutExtension(g))))
            {
                Console.WriteLine("GONE " + Path.GetFileName(g) + (update ? " (removed)" : ""));
                changed++;
                if (update) File.Delete(g);
            }
        if (!XlsxRoundTrip()) changed++;
        if (!PortsCheck(template)) changed++;
        if (!ProjectCheck()) changed++;
        Console.WriteLine(same + " unchanged, " + changed + " changed, " + added + " new" + (update ? " - golden files updated" : ""));
        return update || changed + added == 0 ? 0 : 1;
    }

    /// <summary>The patch sheet workbook reads back cell for cell through the app's own .xlsx reader (formula-like text, XML characters, a control character, emoji, numbers).</summary>
    static bool XlsxRoundTrip()
    {
        var rows = new List<string[]> {
            new[] { "Signal", "Socket", "Gain dB", "48V", "Note" },
            new[] { "=Sub <L> & \"R\"", "Mic 1", "-3.5", "ON", "+Click" },
            new[] { "Vox\u0001 Ω 🎤", "", "", "", "@x; a,b" },
            new[] { "Kick", "Mic 27", "40", "", "" } };
        var tmp = Path.Combine(Path.GetTempPath(), "l2dg-regression-" + Guid.NewGuid().ToString("N") + ".xlsx");
        try
        {
            XlsxWriter.Write(tmp, "Patch: [x]", rows, new[] { 2 });
            var back = TableReader.ReadXlsx(tmp);
            var want = rows.Select(r => string.Join("|", r.Select(c => c.Replace("\u0001", "")))).ToList();
            var got = back.Select(r => string.Join("|", r).TrimEnd('|')).ToList();
            for (int i = 0; i < want.Count; i++) want[i] = want[i].TrimEnd('|');
            if (want.SequenceEqual(got)) return true;
            Console.WriteLine("DIFF xlsx round trip");
            PrintDiff(string.Join("\n", want), string.Join("\n", got));
            return false;
        }
        catch (Exception ex) { Console.WriteLine("FAIL xlsx round trip: " + ex.Message); return false; }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }

    /// <summary>A hand-edited .l2dg (nulls, channel 0, gain out of range, a group loop) opens cleaned up, and saving it again gives the same file.
    /// Rule files are replaced whole, never left half written.</summary>
    static bool ProjectCheck()
    {
        var bad = new List<string>();
        var json = "{\"Version\":1,\"Inputs\":[{\"Ch\":3,\"Name\":\"Kick\",\"Gain\":99,\"Socket\":\"1:Mic 1\"},{\"Ch\":0,\"Name\":null,\"Groups\":[0,7]},null]," +
                   "\"Groups\":[{\"Name\":\"Master\",\"Stereo\":true,\"Master\":true},{\"Name\":\"A\",\"Into\":2},{\"Name\":\"B\",\"Into\":1}]," +
                   "\"Racks\":[{\"Rack\":\"1\",\"Label\":null,\"Device\":\"SD Rack\"}],\"Rate\":96000,\"Options\":{\"eq\":false},\"Unknown\":5}";
        var tmp = Path.Combine(Path.GetTempPath(), "l2dg-regression-" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            var p = List2DiGiCo.App.ProjectData.FromJson(json);
            if (p.Inputs.Count != 2) bad.Add("null input row kept");
            if (p.Inputs[0].Gain != 60) bad.Add("gain 99 not clamped to 60");
            if (p.Inputs[1].Ch != 4 || p.Inputs[1].Name != "") bad.Add("channel 0 / null name not fixed: " + p.Inputs[1].Ch);
            if (!p.Inputs[1].Groups.SequenceEqual(new[] { 0 })) bad.Add("group 7 of 3 kept");
            if (p.Groups[1].Into >= 0 && p.Groups[2].Into >= 0) bad.Add("group loop A -> B -> A kept");
            if (p.Racks[0].Label != "" || p.Rate != 96000) bad.Add("rack label / rate");
            if (p.Inputs[0].Socket != "1:Mic 1" || p.Options.Count != 1 || p.Options["eq"]) bad.Add("socket / options not read");
            var once = p.ToJson();
            if (List2DiGiCo.App.ProjectData.FromJson(once).ToJson() != once) bad.Add("save -> open -> save changes the file");

            TableReader.WriteLinesSafe(tmp, new[] { "old", "file" });
            TableReader.WriteLinesSafe(tmp, new[] { "new" });
            if (!File.ReadAllLines(tmp).SequenceEqual(new[] { "new" }) || File.Exists(tmp + ".tmp")) bad.Add("rule file replace");
        }
        catch (Exception ex) { bad.Add(ex.GetType().Name + ": " + ex.Message); }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
        foreach (var b in bad) Console.WriteLine("FAIL project: " + b);
        return bad.Count == 0;
    }

    /// <summary>A Build page layout on an SD MiniRack port names its sockets and fills its slots; at 96 kHz MADI racks move to two-port pairs.</summary>
    static bool PortsCheck(string template)
    {
        var bad = new List<string>();
        var dir = Path.Combine(Path.GetTempPath(), "l2dg-regression-" + Guid.NewGuid().ToString("N"));
        var tmp = dir + ".ses";
        try
        {
            Directory.CreateDirectory(dir);
            File.WriteAllLines(Path.Combine(dir, "racks.txt"), new[] { "Mini | SD-MiNi Rack | Mic / line in; Mic / line in; Line out; AES out" });
            var rl = RackLibrary.Load(dir);
            var io = rl.Placed(rl.Rack("Mini"));
            var s = Q3Session.Load(template);
            if (!s.SetPort(1, "SD MiniRack", "MADI 1", null, null)) bad.Add("SetPort MiniRack refused");
            s.ConformRack(1, false, io.In, null); s.ConformRack(1, true, io.Out, null);
            s.Save(tmp);
            var t = Q3Session.Load(tmp);
            var ins = t.Sockets(false).Where(x => x.Name.StartsWith("1:")).Select(x => x.Name).ToList();
            var outs = t.Sockets(true).Where(x => x.Name.StartsWith("1:")).Select(x => x.Name).ToList();
            if (t.PortDeviceName(1) != "SD MiniRack") bad.Add("device " + t.PortDeviceName(1));
            if (ins.Count != 16 || ins[15] != "1:Mic 16") bad.Add("inputs " + ins.Count + " " + ins.LastOrDefault());
            if (outs.Count != 16 || !outs.Contains("1:Line out 8") || !outs.Contains("1:AES out 8")) bad.Add("outputs " + string.Join(",", outs));
            // each card at its own slot, as Quantum3 stores it: outputs of slots 3 and 4 are output entries 3 and 4 and sockets 17-32
            var inC = t.RackCards(1, false); var outC = t.RackCards(1, true);
            if (inC[0] != 0x16 || inC[1] != 0x16 || inC[2] != 0 || outC[0] != 0 || outC[1] != 0 || outC[2] != 0x01 || outC[3] != 0x03) bad.Add("slot codes " + BitConverter.ToString(inC) + " / " + BitConverter.ToString(outC));
            var outAll = t.Sockets(true).Where(x => x.Type == 0x4F).OrderBy(x => x.Index).Select(x => x.Name).ToList();
            if (outAll.Count < 32 || outAll[16] != "1:Line out 1" || outAll[24] != "1:AES out 1" || outAll[0].Length > 0) bad.Add("output socket places " + string.Join(",", outAll.Take(33)));
            if (!Q3Ports.Takes(Q3Ports.Device("SD MiniRack"), "SD-MiNi Rack") || Q3Ports.Takes(Q3Ports.Device("SD Rack"), "SD-Nano Rack") || !Q3Ports.Takes(Q3Ports.Device("SD Rack"), "My rack") || Q3Ports.Takes(Q3Ports.Device("DMI Dante"), "SD-Rack"))
                bad.Add("Takes");
        }
        catch (Exception ex) { bad.Add(ex.GetType().Name + ": " + ex.Message); }
        finally { if (File.Exists(tmp)) File.Delete(tmp); if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        var moved = string.Join(",", Q3Ports.To96(new[] { "", "MADI 1", "MADI 2", "Opto 1.11", "MADI 4", "MADI 5R" }));
        if (moved != ",MADI 1R,MADI 3R,Opto 1.11,MADI 4,MADI 5R") bad.Add("To96: " + moved);
        if (Q3Ports.Connections(96000).Any(c => c.StartsWith("MADI") && !c.EndsWith("R")) || Q3Ports.Allowed("MADI 2", 96000) || !Q3Ports.Allowed("MADI 2", 48000)) bad.Add("96 kHz connections");
        foreach (var b in bad) Console.WriteLine("DIFF ports: " + b);
        return bad.Count == 0;
    }

    static string FindTests()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (Directory.Exists(Path.Combine(d.FullName, "fixtures")) && Directory.Exists(Path.Combine(d.FullName, "Regression"))) return d.FullName;
        throw new DirectoryNotFoundException("tests folder (with fixtures/ and Regression/) not found above " + AppContext.BaseDirectory);
    }

    static void PrintDiff(string a, string b)
    {
        var x = a.Split('\n'); var y = b.Split('\n');
        int shown = 0;
        for (int i = 0; i < Math.Max(x.Length, y.Length) && shown < 12; i++)
        {
            var l = i < x.Length ? x[i] : "<none>"; var r = i < y.Length ? y[i] : "<none>";
            if (l == r) continue;
            Console.WriteLine("   - " + l); Console.WriteLine("   + " + r); shown++;
        }
    }

    static string Describe(string f, Library lib, string template)
    {
        var sb = new StringBuilder();
        List<InputRow> ins = null; List<OutputRow> outs = null;
        try
        {
            var split = SectionSplitter.Split(f);
            ins = ListParser.ParseInputs(split.Inputs);
            outs = ListParser.ParseOutputs(split.Outputs);
            foreach (var r in ins) Analyzer.Apply(r, lib);
            Analyzer.ApplyContext(ins, lib);
            sb.AppendLine("[import]");
            foreach (var r in ins) sb.AppendLine(string.Format("in  {0,3} {1,-22} mic={2,-12} role={3,-9} g={4} 48V={5} st={6} li={7}", r.Ch, r.Name, r.Mic, r.Role, r.Gain, r.Phantom, r.Stereo, r.ListInput));
            foreach (var o in outs) sb.AppendLine(string.Format("out {0,3} {1,-22} box={2} st={3}", o.Mix, o.Name, string.Join(",", o.BoxOuts), o.Stereo));
        }
        catch (Exception ex) { sb.AppendLine("[import] refused: " + ex.GetType().Name + ": " + ex.Message.Split('\n')[0]); }

        if (f.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            sb.AppendLine("[picker]");
            try
            {
                var doc = PdfText.Read(f);
                var regions = PdfLayout.Auto(doc);
                foreach (var r in regions) sb.AppendLine("region p" + r.Page + (r.Out ? " out" : " in") + " columns=" + r.Columns + " roles=" + string.Join(",", r.Roles.Select(x => x.ToString(CultureInfo.InvariantCulture))) + " header=" + r.HeaderLines);
                var res = PdfLayout.ToSplit(doc, regions);
                foreach (var row in res.Inputs) sb.AppendLine("in  " + string.Join(" | ", row));
                foreach (var row in res.Outputs) sb.AppendLine("out " + string.Join(" | ", row));
            }
            catch (Exception ex) { sb.AppendLine("refused: " + ex.GetType().Name + ": " + ex.Message.Split('\n')[0]); }
        }

        if (ins != null && ins.Count + outs.Count > 0)
            foreach (var pulse in new[] { false, true })
            {
                sb.AppendLine(pulse ? "[showfile pulse]" : "[showfile]");
                try { Write(sb, ins, outs, lib, template, pulse); }
                catch (Exception ex) { sb.AppendLine("failed: " + ex.GetType().Name + ": " + ex.Message.Split('\n')[0]); }
                finally { SessionPlan.Pulse = false; }
            }
        return sb.ToString();
    }

    /// <summary>As the app does it: auto patch from the template's sockets, mixes, plan, write, save, read back.</summary>
    static void Write(StringBuilder sb, List<InputRow> ins0, List<OutputRow> outs0, Library lib, string template, bool pulse)
    {
        SessionPlan.Pulse = pulse;
        var ins = ins0.Select(Copy).ToList(); var outs = outs0.Select(Copy).ToList();
        var s = Q3Session.Load(template);
        Patcher.AutoInputs(ins, Patcher.InputOrder(s.Sockets(false)), 0);
        Patcher.AutoOutputs(outs, Patcher.OutputOrder(s.Sockets(true)), 0);
        var sends = MixEngine.Generate(ins, outs, lib);
        var groups = new List<GroupRow> { new GroupRow { Name = "Master", Stereo = true, Master = true } };
        var plan = SessionPlan.Suggest(ins, outs, ShowfileWriter.PlanOf(s), groups);
        var log = ShowfileWriter.Apply(s, plan, ins, outs, sends, new WriteOptions(), groups);
        var tmp = Path.Combine(Path.GetTempPath(), "l2dg-regression-" + Guid.NewGuid().ToString("N") + ".ses");
        try
        {
            s.Save(tmp);
            var t = Q3Session.Load(tmp);
            sb.AppendLine("pulse=" + t.Pulse + " inputs=" + t.Count(Q3Session.TypeInput) + " auxes=" + t.AuxOrder().Count);
            var names = t.Objects.Where(o => o.Type == Q3Session.TypeInput && o.Blocks.Count > 0).ToDictionary(o => (int)o.Index, o => o.Name);
            foreach (var c in names.Keys.OrderBy(k => k).Take(24))
            {
                var p = t.InputPatch(c);
                sb.AppendLine("ch" + (c + 1) + " " + names[c] + " <- " + (p == null ? "-" : p.Name));
            }
            foreach (var a in t.AuxOrder().Take(12)) sb.AppendLine("aux " + a.Name);
            foreach (var l in log.Where(l => l.Contains("No channel left") || l.Contains("left mono") || l.Contains("No mono") || l.Contains("No stereo") || l.Contains("failed") || l.Contains("rror")).Take(5))
                sb.AppendLine("log: " + l);
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }

    static InputRow Copy(InputRow r) { return (InputRow)typeof(InputRow).GetMethod("MemberwiseClone", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(r, null); }
    static OutputRow Copy(OutputRow r)
    {
        var c = (OutputRow)typeof(OutputRow).GetMethod("MemberwiseClone", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(r, null);
        c.BoxOuts = new List<int>(r.BoxOuts); c.Sockets = new List<string>(r.Sockets);
        return c;
    }
}
