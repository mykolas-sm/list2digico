using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace List2DiGiCo
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--selftest") { SelfTest.Run(args); return; }
            if (args.Length > 0 && args[0] == "--sestest") { SelfTest.SesTest(args); return; }
            if (args.Length > 4 && args[0] == "--aux")
            {
                // --aux in.ses out.ses MONO STEREO
                try
                {
                    var s = Q3Session.Load(args[1]);
                    s.SetAuxCount(int.Parse(args[3]), int.Parse(args[4]));
                    s.Save(args[2]);
                    var sb = new System.Text.StringBuilder("OK " + s.Describe() + "\r\n");
                    foreach (var a in s.AuxOrder()) sb.AppendLine(a.Index + " " + a.Name + (a.Stereo ? " stereo R=" + a.RightIndex : ""));
                    System.IO.File.WriteAllText(args[2] + ".txt", sb.ToString());
                }
                catch (Exception ex) { System.IO.File.WriteAllText(args[2] + ".txt", ex.ToString()); }
                return;
            }
            if (args.Length > 4 && args[0] == "--groups")
            {
                // --groups in.ses out.ses MONO STEREO   (stereo includes Master)
                try
                {
                    var s = Q3Session.Load(args[1]);
                    s.SetGroupCount(int.Parse(args[3]), int.Parse(args[4]));
                    s.Save(args[2]);
                    var sb = new System.Text.StringBuilder("OK " + s.Describe() + "\r\n");
                    foreach (var g in s.GroupOrder()) sb.AppendLine(g.Index + " " + g.Name + (g.Stereo ? " stereo R=" + g.RightIndex : ""));
                    System.IO.File.WriteAllText(args[2] + ".txt", sb.ToString());
                }
                catch (Exception ex) { System.IO.File.WriteAllText(args[2] + ".txt", ex.ToString()); }
                return;
            }
            if (args.Length > 4 && args[0] == "--write")
            {
                // --write template.ses out.ses inputs.tsv outputs.tsv [IN MONO STEREO [GRPMONO GRPSTEREO]]
                try
                {
                    var lib = Library.Load(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config"));
                    var ins = ListParser.ParseInputs(TableReader.Read(args[3]));
                    foreach (var r in ins) Analyzer.Apply(r, lib);
                    Analyzer.ApplyContext(ins, lib);
                    var outs = ListParser.ParseOutputs(TableReader.Read(args[4]));
                    StereoPairs.JoinInputs(ins); StereoPairs.JoinOutputs(outs);   // as the app imports with "Join L / R pairs"
                    var s = Q3Session.Load(args[1]);
                    var plan = SessionPlan.Suggest(ins, outs, ShowfileWriter.PlanOf(s));
                    if (args.Length > 7) { plan.Inputs = int.Parse(args[5]); plan.MonoAux = int.Parse(args[6]); plan.StereoAux = int.Parse(args[7]); }
                    if (args.Length > 9) { plan.GroupMono = int.Parse(args[8]); plan.GroupStereo = int.Parse(args[9]); }
                    var log = ShowfileWriter.Apply(s, plan, ins, outs, MixEngine.Generate(ins, outs, lib), new WriteOptions());
                    s.Save(args[2]);
                    System.IO.File.WriteAllText(args[2] + ".txt", "OK\r\n" + string.Join("\r\n", log));
                }
                catch (Exception ex) { System.IO.File.WriteAllText(args[2] + ".txt", ex.ToString()); }
                return;
            }
            if (args.Length > 2 && args[0] == "--objs")
            {
                // --objs in.ses out.txt [hexTypes,comma]  : object list; params for the listed types
                var sb = new System.Text.StringBuilder();
                try
                {
                    var s = Q3Session.Load(args[1]);
                    var want = args.Length > 3 ? new HashSet<string>(args[3].ToLowerInvariant().Split(',')) : new HashSet<string>();
                    foreach (var o in s.Objects)
                    {
                        sb.AppendLine(string.Format("type {0:x2} idx {1} '{2}' blocks {3} trailer@{4}", o.Type, o.Index, o.Name, o.Blocks.Count, o.TrailerOffset));
                        if (!want.Contains(o.Type.ToString("x2"))) continue;
                        foreach (var b in o.Blocks)
                            foreach (var e in b.Entries)
                                sb.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture, "   sec {0} id {1:x4}.{2} = {3}  [{4:x8}]", b.Section, e.Id, e.Index, e.Value, BitConverter.ToUInt32(BitConverter.GetBytes(e.Value), 0)));
                    }
                }
                catch (Exception ex) { sb.AppendLine(ex.ToString()); }
                System.IO.File.WriteAllText(args[2], sb.ToString());
                return;
            }
            if (args.Length > 2 && args[0] == "--pdfmap")
            {
                // --pdfmap in.pdf out.txt : the column picker's proposal (tables, dividers, roles) and the rows it gives
                var sb = new System.Text.StringBuilder();
                try
                {
                    var doc = PdfText.Read(args[1]);
                    var regions = PdfLayout.Auto(doc);
                    sb.AppendLine(doc.Pages.Count + " pages, " + doc.Runs.Count + " runs, " + doc.Rules.Count + " rules");
                    foreach (var g in regions)
                    {
                        sb.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture, "== p{0} {1} x {2:0}-{3:0} y {4:0}-{5:0} header {6} | divs {7} | roles {8}",
                            g.Page, g.Out ? "OUT" : "IN", g.X0, g.X1, g.Bottom, g.Top, g.HeaderLines, string.Join(",", System.Linq.Enumerable.Select(g.Dividers, d => d.ToString("0"))), string.Join(",", g.Roles)));
                        foreach (var c in System.Linq.Enumerable.Take(PdfLayout.Cells(doc, g), 8)) sb.AppendLine("   " + string.Join(" | ", c));
                    }
                    var split = PdfLayout.ToSplit(doc, regions);
                    sb.AppendLine("==== inputs");
                    foreach (var r in ListParser.ParseInputs(split.Inputs)) sb.AppendLine(r.Ch + " | " + r.Name + " | " + r.Mic + " | " + r.Notes + " | " + r.ListInput);
                    sb.AppendLine("==== outputs");
                    foreach (var o in ListParser.ParseOutputs(split.Outputs)) sb.AppendLine(o.Mix + " | " + o.Name + " | " + string.Join(",", o.BoxOuts));
                }
                catch (Exception ex) { sb.AppendLine(ex.ToString()); }
                System.IO.File.WriteAllText(args[2], sb.ToString());
                return;
            }
            if (args.Length > 2 && args[0] == "--pdf")
            {
                // --pdf in.(pdf|xlsx|csv) out.txt : dump text runs, rebuilt rows and the input/output split
                var sb = new System.Text.StringBuilder();
                try
                {
                    PdfText.Debug = new List<string>();
                    if (args[1].EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                        foreach (var r in PdfText.ReadRuns(args[1])) sb.AppendLine(r.ToString());
                    var rows = TableReader.Read(args[1]);
                    foreach (var l in PdfText.Debug) sb.AppendLine(l);
                    sb.AppendLine("==== rows");
                    foreach (var r in rows) sb.AppendLine(string.Join(" | ", r));
                    var split = SectionSplitter.Split(args[1]);
                    sb.AppendLine("==== split: " + split.Describe());
                    var lib = Library.Load(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config"));
                    foreach (var r in ListParser.ParseInputs(split.Inputs)) { Analyzer.Apply(r, lib); sb.AppendLine("IN " + r.Ch + " | " + r.Name + " | " + r.Mic + " | " + r.Notes + " | " + r.Role); }
                    foreach (var o in ListParser.ParseOutputs(split.Outputs)) sb.AppendLine("OUT " + o.Mix + " | " + o.Name + " | " + string.Join(",", o.BoxOuts));
                }
                catch (Exception ex) { sb.AppendLine(ex.ToString()); }
                System.IO.File.WriteAllText(args[2], sb.ToString());
                return;
            }
            if (args.Length > 3 && args[0] == "--title")
            {
                // --title in.ses out.ses "Title"
                try
                {
                    var s = Q3Session.Load(args[1]);
                    var ok = s.SetTitle(args[3]);
                    s.Save(args[2]);
                    System.IO.File.WriteAllText(args[2] + ".txt", (ok ? "OK '" : "FAIL '") + Q3Session.Load(args[2]).Title + "'");
                }
                catch (Exception ex) { System.IO.File.WriteAllText(args[2] + ".txt", ex.ToString()); }
                return;
            }
            if (args.Length > 8 && args[0] == "--setraw")
            {
                // --setraw in.ses out.ses TYPEhex IDX SEC IDhex SUB VALUEhex : research helper, one raw u32 parameter
                try
                {
                    var s = Q3Session.Load(args[1]);
                    bool ok = s.SetParam(Convert.ToByte(args[3], 16), int.Parse(args[4]), uint.Parse(args[5]), Convert.ToUInt16(args[6], 16), int.Parse(args[7]),
                        BitConverter.ToSingle(BitConverter.GetBytes(Convert.ToUInt32(args[8], 16)), 0));
                    s.Save(args[2]);
                    System.IO.File.WriteAllText(args[2] + ".txt", ok ? "OK" : "NOT FOUND");
                }
                catch (Exception ex) { System.IO.File.WriteAllText(args[2] + ".txt", ex.ToString()); }
                return;
            }
            if (args.Length > 7 && args[0] == "--layout")
            {
                // --layout in.ses out.ses MONO STEREO LCR LCRS 5.1 : group structure as in the Session Structure dialog
                try
                {
                    var s = Q3Session.Load(args[1]);
                    s.SetGroupLayout(int.Parse(args[3]), int.Parse(args[4]), int.Parse(args[5]), int.Parse(args[6]), int.Parse(args[7]));
                    s.Save(args[2]);
                    var sb = new System.Text.StringBuilder("OK " + s.Describe() + "\r\n");
                    foreach (var g in Q3Session.Load(args[2]).GroupOrder()) sb.AppendLine(g.Index + " " + g.Name + " w" + g.Width + " legs " + string.Join(",", g.Legs));
                    System.IO.File.WriteAllText(args[2] + ".txt", sb.ToString());
                }
                catch (Exception ex) { System.IO.File.WriteAllText(args[2] + ".txt", ex.ToString()); }
                return;
            }
            if (args.Length > 2 && args[0] == "--readshow")
            {
                // --readshow in.ses out.txt : what "open existing showfile" reads back
                try
                {
                    var r = Q3Session.Load(args[1]).ReadShow();
                    var l = new List<string>();
                    foreach (var i in r.Inputs) l.Add(string.Format("in  {0,3} {1,-14} {2,-12} st={3} gain={4} 48V={5} grp={6}", i.Ch, i.Name, i.Socket, i.Stereo, i.Gain, i.Phantom, string.Join(",", i.Groups)));
                    foreach (var m in r.Mixes) l.Add(string.Format("aux {0,3} {1,-14} st={2} out={3}", m.Mix, m.Name, m.Stereo, string.Join(",", m.Sockets)));
                    foreach (var g in r.Groups) l.Add(string.Format("grp {0,-14} w={1} out={2}", g.Name, g.Legs(), string.Join(",", g.Sockets)));
                    if (r.Matrix == null) l.Add("matrix: none");
                    else
                    {
                        for (int k = 0; k < MatrixSetup.Size; k++) if (r.Matrix.Inputs[k] != null) l.Add(string.Format("mtx in {0,2} <- {1}{2}.{3}", k + 1, r.Matrix.Inputs[k].Kind, r.Matrix.Inputs[k].Row, r.Matrix.Inputs[k].Leg));
                        for (int j = 0; j < r.Matrix.Outputs.Count; j++) { var mo = r.Matrix.Outputs[j]; l.Add(string.Format("mtx out {0,2} {1,-12} {2,-14} {3}", j + 1, mo.Name, mo.Socket, string.Join(" ", mo.Sends.Select(x => (x.Key + 1) + "=" + x.Value)))); }
                    }
                    System.IO.File.WriteAllLines(args[2], l);
                }
                catch (Exception ex) { System.IO.File.WriteAllText(args[2], ex.ToString()); }
                return;
            }
            if (args.Length > 2 && args[0] == "--roundtrip")
            {
                // --roundtrip in.ses out.ses : read the show back and write it again unchanged (what "open .ses, save" does)
                try
                {
                    var s = Q3Session.Load(args[1]);
                    var r = s.ReadShow();
                    var sends = new double[r.Inputs.Count, r.Mixes.Count];
                    for (int i = 0; i < r.Inputs.Count; i++)
                        for (int m = 0; m < r.Mixes.Count; m++)
                        { double d; sends[i, m] = double.TryParse(r.Sends[i][m], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d) ? d : double.NegativeInfinity; }
                    var o = new WriteOptions { Faders = false, Pan = false, PreFaderSends = r.PreFader };
                    var log = ShowfileWriter.Apply(s, ShowfileWriter.PlanOf(s), r.Inputs, r.Mixes, sends, o, r.Groups, r.Matrix);
                    s.Save(args[2]);
                    System.IO.File.WriteAllText(args[2] + ".txt", string.Join("\r\n", log));
                }
                catch (Exception ex) { System.IO.File.WriteAllText(args[2] + ".txt", ex.ToString()); }
                return;
            }
            if (args.Length > 3 && args[0] == "--initstate")
            {
                // --initstate in.ses out.ses in|aux|grp|sdrack : one Session Structure clear, for diffing against Quantum3's own result
                try
                {
                    var s = Q3Session.Load(args[1]);
                    if (args[3] == "in") s.ClearInputChannels();
                    else if (args[3] == "inauto") { s.ClearInputChannels(); s.AutoPatchInputs(null); }
                    else if (args[3] == "aux") s.ClearBusses(Q3Session.TypeAux);
                    else if (args[3] == "grp") s.ClearBusses(Q3Session.TypeGroup);
                    else if (args[3] == "sdrack") s.ResetRackPreamps();
                    s.Save(args[2]);
                    System.IO.File.WriteAllText(args[2] + ".txt", "OK");
                }
                catch (Exception ex) { System.IO.File.WriteAllText(args[2] + ".txt", ex.ToString()); }
                return;
            }
            if (args.Length > 2 && args[0] == "--busdemo")
            {
                // --busdemo in.ses out.ses : fixed groups / matrix / auto-route / direct-pre set for oracle checks
                try
                {
                    var s = Q3Session.Load(args[1]);
                    var plan = ShowfileWriter.PlanOf(s);
                    var ins = new List<InputRow>();
                    for (int i = 1; i <= 4; i++) ins.Add(new InputRow { Ch = i, Name = "Ch" + i });
                    ins[0].Groups = new List<int> { 1 }; ins[1].Groups = new List<int> { 1, 2 }; ins[2].Groups = new List<int> { 0, 2 }; ins[3].Groups = new List<int> { 3 };
                    plan.GroupLcr = 2;   // Master becomes LCR, plus one LCR group
                    ins[3].Stereo = true; ins[3].Name = "PB St"; ins[3].Socket = "1:Mic 40"; ins[3].SocketR = "1:Mic 41";
                    var groups = new List<GroupRow> {
                        new GroupRow { Name = "Master", Stereo = true, Master = true },
                        new GroupRow { Name = "Drums", Stereo = false },
                        new GroupRow { Name = "Vox St", Stereo = true },
                        new GroupRow { Name = "Fronts", Width = 3, Sockets = new List<string> { "3:Line out 38", "3:Line out 39", "3:Line out 40" } } };
                    var m = new MatrixSetup();
                    m.Inputs[0] = new BusRef('G', 0, 0); m.Inputs[1] = new BusRef('G', 0, 1); m.Inputs[2] = new BusRef('G', 2, 1);
                    var mo = new MatrixOut { Name = "Fill L" }; mo.Sends[0] = -6; mo.Sends[2] = 0; m.Outputs.Add(mo);
                    var o = new WriteOptions { Names = true, Faders = true, Patch = true, AuxNames = true, AuxSends = true, PreFaderSends = true,
                        DirectOutsPre = true, AutoAuxOuts = true, AutoGroupOuts = true, AutoMatrixOuts = true };
                    var mixes = new List<OutputRow> { new OutputRow { Mix = 1, Name = "IEM Test" } };
                    var sends = new double[4, 1]; for (int i = 0; i < 4; i++) sends[i, 0] = -10;
                    var log = ShowfileWriter.Apply(s, plan, ins, mixes, sends, o, groups, m);
                    s.Save(args[2]);
                    System.IO.File.WriteAllText(args[2] + ".txt", string.Join("\r\n", log));
                }
                catch (Exception ex) { System.IO.File.WriteAllText(args[2] + ".txt", ex.ToString()); }
                return;
            }
            if (args.Length > 4 && args[0] == "--rack")
            {
                // --rack in.ses out.ses rack in|out "Kind*cards,Kind*cards"   e.g. 1 out "Line out*7" : sets the cards and renames the sockets
                var log = new System.Text.StringBuilder();
                try
                {
                    var s = Q3Session.Load(args[1]);
                    var kinds = new System.Collections.Generic.List<string>();
                    foreach (var part in (args.Length > 5 ? args[5] : "").Split(','))
                    {
                        var kv = part.Split('*');
                        if (kv[0].Trim().Length == 0) continue;
                        int cards = kv.Length > 1 ? int.Parse(kv[1]) : 1;
                        for (int i = 0; i < cards * 8; i++) kinds.Add(kv[0].Trim());
                    }
                    bool ok = kinds.Count == 0 || s.ConformRack(int.Parse(args[3]), args[4] == "out", kinds, log);   // no kinds: only report
                    s.Save(args[2]);
                    var back = Q3Session.Load(args[2]);
                    var ci = back.RackCards(int.Parse(args[3]), false); var co = back.RackCards(int.Parse(args[3]), true);
                    log.AppendLine((ok ? "OK" : "FAIL") + " in: " + (ci == null ? "-" : string.Join(",", ci)) + " out: " + (co == null ? "-" : string.Join(",", co)));
                }
                catch (Exception ex) { log.AppendLine(ex.ToString()); }
                System.IO.File.WriteAllText(args[2] + ".txt", log.ToString());
                return;
            }
            if (args.Length > 3 && args[0] == "--auxorder")
            {
                // --auxorder in.ses out.ses stereo|mono|idx,idx,...  : aux display order (stereo / mono = that width first)
                try
                {
                    var s = Q3Session.Load(args[1]);
                    var cur = s.AuxOrder();
                    List<int> order = args[3] == "stereo" ? cur.Where(a => a.Stereo).Concat(cur.Where(a => !a.Stereo)).Select(a => a.Index).ToList()
                                    : args[3] == "mono" ? cur.Where(a => !a.Stereo).Concat(cur.Where(a => a.Stereo)).Select(a => a.Index).ToList()
                                    : args[3].Split(',').Select(int.Parse).ToList();
                    s.SetAuxDisplayOrder(order);
                    s.Save(args[2]);
                    System.IO.File.WriteAllText(args[2] + ".txt", string.Join("\r\n", Q3Session.Load(args[2]).AuxOrder().Select(a => a.Index + " " + a.Name + (a.Stereo ? " st" : "")).ToArray()));
                }
                catch (Exception ex) { System.IO.File.WriteAllText(args[2] + ".txt", ex.ToString()); }
                return;
            }
            if (args.Length > 3 && args[0] == "--rate")
            {
                // --rate in.ses out.ses 48000|96000
                try
                {
                    var s = Q3Session.Load(args[1]);
                    var ok = s.SetSampleRate(int.Parse(args[3]));
                    s.Save(args[2]);
                    System.IO.File.WriteAllText(args[2] + ".txt", (ok ? "OK " : "FAIL ") + Q3Session.Load(args[2]).SampleRate);
                }
                catch (Exception ex) { System.IO.File.WriteAllText(args[2] + ".txt", ex.ToString()); }
                return;
            }
            if (args.Length > 2 && args[0] == "--patches")
            {
                // --patches in.ses out.txt : every input patch, output socket source and bus claim on a socket
                var sb = new System.Text.StringBuilder();
                try
                {
                    var s = Q3Session.Load(args[1]);
                    sb.AppendLine(s.Describe());
                    for (int ch = 0; ch < s.Count(Q3Session.TypeInput); ch++) { var p = s.InputPatch(ch); if (p != null) sb.AppendLine("in ch" + (ch + 1) + " <- " + p.Name); }
                    foreach (var so in s.Sockets(true))
                    {
                        var v = s.GetParam(so.Type, so.Index, Q3Session.SecSocketOut, Q3Session.OutSourceId, 0);
                        uint r = v.HasValue ? BitConverter.ToUInt32(BitConverter.GetBytes(v.Value), 0) : 0;
                        if (r != 0) sb.AppendLine("out " + so.Name + " <- type " + (r >> 24).ToString("X2") + " idx " + ((r >> 16) & 0xFF));
                    }
                    foreach (var o in s.Objects)
                        foreach (var b in o.Blocks)
                            if (b.Section == 14)
                                foreach (var e in b.Entries)
                                    if (e.Id == Q3Session.ClaimId)
                                    {
                                        uint r = BitConverter.ToUInt32(BitConverter.GetBytes(e.Value), 0);
                                        if (r != 0) sb.AppendLine("claim " + o.Type.ToString("X2") + ":" + o.Index + " " + o.Name + " -> socket type " + (r >> 24).ToString("X2") + " idx " + ((r >> 16) & 0xFF));
                                    }
                }
                catch (Exception ex) { sb.AppendLine(ex.ToString()); }
                System.IO.File.WriteAllText(args[2], sb.ToString());
                return;
            }
            if (args.Length > 2 && args[0] == "--join")
            {
                // --join list.pdf out.txt : parse the list, join L/R pairs, dump inputs and outputs
                var sb = new System.Text.StringBuilder();
                try
                {
                    var sp = SectionSplitter.Split(args[1]);
                    var ins = ListParser.ParseInputs(sp.Inputs, null, false);
                    var outs = ListParser.ParseOutputs(sp.Outputs, null);
                    sb.AppendLine("joined inputs " + StereoPairs.JoinInputs(ins) + ", outputs " + StereoPairs.JoinOutputs(outs));
                    foreach (var r in ins) sb.AppendLine("in " + r.Ch + " [" + r.Name + "] R=[" + r.NameR + "] st=" + r.Stereo);
                    foreach (var o in outs) sb.AppendLine("out " + o.Mix + " [" + o.Name + "] R=[" + o.NameR + "] st=" + o.Stereo);
                }
                catch (Exception ex) { sb.AppendLine(ex.ToString()); }
                System.IO.File.WriteAllText(args[2], sb.ToString());
                return;
            }
            if (args.Length > 3 && args[0] == "--inputs")
            {
                // --inputs in.ses out.ses N
                try
                {
                    var s = Q3Session.Load(args[1]);
                    s.SetInputCount(int.Parse(args[3]));
                    s.Save(args[2]);
                    System.IO.File.WriteAllText(args[2] + ".txt", "OK " + s.Describe());
                }
                catch (Exception ex) { System.IO.File.WriteAllText(args[2] + ".txt", ex.ToString()); }
                return;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}

