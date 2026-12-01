using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace List2DiGiCo
{
    /// <summary>
    /// Command-line mode for testing without the GUI:
    ///   List2DiGiCo.Cli.exe --selftest inputs.tsv outputs.tsv [report.txt] [send ip port listenPort]
    /// </summary>
    static class SelfTest
    {
        /// <summary>--sestest in.ses out.ses report.txt : small known edit to verify Quantum3 loads our files.</summary>
        public static void SesTest(string[] a)
        {
            var sb = new StringBuilder();
            var s = Q3Session.Load(a[1]);
            sb.AppendLine("objects " + s.Objects.Count + ", name table " + s.NameTable.Count + " : " + s.Describe());
            foreach (var g in s.Objects.GroupBy(o => o.Type)) sb.AppendLine(string.Format("  type {0:X2}: {1} objects, e.g. {2}", g.Key, g.Count(), string.Join(", ", g.Take(3).Select(o => o.Name))));
            s.SetName(Q3Session.TypeInput, 10, "LOADTEST");
            sb.AppendLine("fader " + s.SetParam(Q3Session.TypeInput, 10, Q3Params.SecFader, Q3Params.Fader, 0, -4.5f));
            sb.AppendLine("eq gain b2 " + s.SetParam(Q3Session.TypeInput, 10, Q3Params.SecEq, Q3Params.EqGain, 1, 3.5f));
            sb.AppendLine("hpf in " + s.SetParam(Q3Session.TypeInput, 10, Q3Params.SecFilters, Q3Params.FilterIn, 1, 1f));
            sb.AppendLine("hpf freq " + s.SetParam(Q3Session.TypeInput, 10, Q3Params.SecFilters, Q3Params.FilterFreq, 1, Q3Params.HpfStore(150)));
            sb.AppendLine("send aux2 " + s.SetParam(Q3Session.TypeInput, 10, Q3Params.SecAuxSends, Q3Params.SendLevel, 1, -6f) + s.SetParam(Q3Session.TypeInput, 10, Q3Params.SecAuxSends, Q3Params.SendOn, 1, 1f));
            s.SetName(Q3Session.TypeAux, 1, "AUXLOAD");
            s.Save(a[2]);
            File.WriteAllText(a[3], sb.ToString());
        }

        public static void Run(string[] a)
        {
            var dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config");
            var lib = Library.Load(dir);
            var inputs = ListParser.ParseInputs(TableReader.Read(a[1]));
            foreach (var r in inputs) Analyzer.Apply(r, lib);
            Analyzer.ApplyContext(inputs, lib);
            var outs = ListParser.ParseOutputs(TableReader.Read(a[2]));
            var sends = MixEngine.Generate(inputs, outs, lib);
            var sb = new StringBuilder();
            sb.AppendLine("INPUTS (" + inputs.Count + ")");
            foreach (var r in inputs)
                sb.AppendLine(string.Format("{0,3} {1,-20} {2,-14} {3,-10} gain {4,4} 48V {5} HPF {6,4}  EQ {7}  {8}",
                    r.Ch, r.Name, r.Mic, r.Role, r.Gain, r.Phantom ? "on " : "off", r.Hpf, r.Eq, r.Check));
            sb.AppendLine();
            sb.AppendLine("OUTPUTS (" + outs.Count + ")");
            foreach (var o in outs)
            {
                string role, num; List<string> tok;
                var k = MixEngine.ClassifyAux(o.Name, lib, out role, out num, out tok);
                sb.AppendLine(string.Format("aux {0,2} {1,-20} outs {2,-6} {3} {4} {5} {6}", o.Mix, o.Name, string.Join(",", o.BoxOuts), k, role, num, string.Join(" ", tok)));
            }
            sb.AppendLine();
            sb.Append("MIX     ");
            foreach (var o in outs) sb.Append(o.Name.Length > 6 ? o.Name.Substring(0, 6) : o.Name.PadRight(6)).Append(' ');
            sb.AppendLine();
            for (int i = 0; i < inputs.Count; i++)
            {
                sb.Append(inputs[i].Name.PadRight(8).Substring(0, 8));
                for (int m = 0; m < outs.Count; m++)
                    sb.Append((double.IsNegativeInfinity(sends[i, m]) ? "  -   " : sends[i, m].ToString("0").PadLeft(5) + " ") + " ");
                sb.AppendLine();
            }
            var cmds = CommandBuilder.Build(inputs, outs, sends, lib, new SendOptions());
            sb.AppendLine();
            sb.AppendLine("OSC: " + cmds.Count + " messages; first 40:");
            foreach (var c in cmds.Take(40)) sb.AppendLine("  " + c);

            int sendAt = Array.IndexOf(a, "send");
            if (sendAt > 0)
            {
                var replies = new List<string>();
                using (var link = new OscLink(a[sendAt + 1], int.Parse(a[sendAt + 2]), int.Parse(a[sendAt + 3])))
                {
                    link.Received += (m, f) => { lock (replies) replies.Add(m.ToString()); };
                    link.Send(new OscMessage(lib.Addr("prefix") + lib.Addr("console.query")));
                    link.Send(new OscMessage(lib.Addr("prefix") + lib.Addr("console.channels")));
                    foreach (var c in cmds) { link.Send(c); Thread.Sleep(4); }
                    Thread.Sleep(1500);
                }
                sb.AppendLine();
                sb.AppendLine("REPLIES: " + replies.Count);
                lock (replies) foreach (var r in replies.Take(200)) sb.AppendLine("  " + r);
            }

            var outPath = a.Length > 3 && a[3] != "send" ? a[3] : "selftest.txt";
            File.WriteAllText(outPath, sb.ToString(), Encoding.UTF8);
        }
    }
}
