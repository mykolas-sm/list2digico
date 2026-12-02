using System;
using System.Collections.Generic;
using System.Linq;

namespace List2DiGiCo
{
    /// <summary>Reads an existing showfile back into list rows, so a .ses can be opened, edited and saved again.
    /// Only what the writer itself knows how to write is read: names, input patch, stereo width, preamps,
    /// aux / group output patches and input-to-group routing. EQ, filters, faders and sends are left in the file.</summary>
    public partial class Q3Session
    {
        public class ShowRead
        {
            public List<InputRow> Inputs = new List<InputRow>();
            public List<OutputRow> Mixes = new List<OutputRow>();
            public List<GroupRow> Groups = new List<GroupRow>();   // Master first
            public string[][] Sends;                               // [input row][mix] dB as typed in the mix grid, "off" = send off
            public bool PreFader;                                  // aux sends pre-fader (any send set pre)
            public MatrixSetup Matrix;                             // null = empty or not representable: left as in the file
        }

        static string Db(float v) { return v.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture); }

        /// <summary>The channel's EQ in the list format ("freq/gain/q" per band, low to high; "off" first when bypassed). Exact inverse of the writer.</summary>
        string ReadEq(int obj)
        {
            var bands = new List<string>();
            for (int idx = 3; idx >= 0; idx--)   // Q3 index 0 = high band
            {
                var f = GetParam(TypeInput, obj, Q3Params.SecEq, Q3Params.EqFreq, idx);
                var g = GetParam(TypeInput, obj, Q3Params.SecEq, Q3Params.EqGain, idx);
                var q = GetParam(TypeInput, obj, Q3Params.SecEq, Q3Params.EqQ, idx);
                if (f.HasValue && g.HasValue && q.HasValue) bands.Add(Db(f.Value) + "/" + Db(g.Value) + "/" + q.Value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
            }
            var on = GetParam(TypeInput, obj, Q3Params.SecEq, Q3Params.EqIn, 0);
            if (bands.Count == 0) return "";
            return (on.HasValue && on.Value < 0.5f ? "off " : "") + string.Join(" ", bands);
        }

        double ReadHpf(int obj)
        {
            var on = GetParam(TypeInput, obj, Q3Params.SecFilters, Q3Params.FilterIn, 1);
            var f = GetParam(TypeInput, obj, Q3Params.SecFilters, Q3Params.FilterFreq, 1);
            return on.HasValue && on.Value >= 0.5f && f.HasValue ? Math.Round(f.Value / 0.8) : 0;
        }

        // The "user named" flags (01FF / 0BFF) are cleared by a plain Quantum3 Save As, so a name counts as the user's
        // unless it is a console default ("Ch 4", "Aux 3", "Grp 2", ...).
        static readonly System.Text.RegularExpressions.Regex DefaultName =
            new System.Text.RegularExpressions.Regex(@"^\s*(Ch|Aux|Grp|Group|Input|Matrix|St Ch)\s?\d+( (R|C|S|Sl|Sr|LFE))?\s*$", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        static string UserName(string n) { return string.IsNullOrWhiteSpace(n) || DefaultName.IsMatch(n) ? "" : n.Trim(); }

        /// <summary>Output sockets fed by a bus: one name per leg (main first), "" where a leg is not patched.</summary>
        List<string> FedSockets(byte type, AuxInfo a, List<SocketInfo> outs)
        {
            var refs = new List<uint> { Ref(type, a.Index) };
            refs.AddRange(a.Legs.Select(l => Ref(TypeBusRight, l)));
            var res = new List<string>();
            foreach (var r in refs)
            {
                var hit = outs.FirstOrDefault(s => { var v = GetRaw(s.Type, s.Index, SecSocketOut, OutSourceId, 0); return v.HasValue && v.Value == r; });
                res.Add(hit != null ? hit.Name : "");
            }
            while (res.Count > 0 && res[res.Count - 1].Length == 0) res.RemoveAt(res.Count - 1);
            return res;
        }

        public ShowRead ReadShow()
        {
            var r = new ShowRead();
            var ins = Sockets(false); var outs = Sockets(true);
            var byRef = new Dictionary<uint, SocketInfo>();
            foreach (var s in ins) { uint k = Ref(s.Type, s.Index); if (!byRef.ContainsKey(k)) byRef[k] = s; }

            // groups: Master first, then console order
            var grp = GroupOrder();
            var master = grp.FirstOrDefault(IsMasterBus);
            var ordered = (master != null ? new[] { master } : new AuxInfo[0]).Concat(grp.Where(g => g != master)).ToList();
            foreach (var g in ordered)
                r.Groups.Add(new GroupRow
                {
                    Name = g == master ? "Master" : g.Name ?? "", Master = g == master,
                    Stereo = g.Width == 2, Width = g.Width > 2 ? g.Width : 0,
                    Sockets = FedSockets(TypeGroup, g, outs)
                });

            // auxes in console order (mono first); unnamed ones are kept so every mix keeps its aux number
            var aux = AuxOrder();
            for (int k = 0; k < aux.Count; k++)
            {
                var a = aux[k];
                r.Mixes.Add(new OutputRow
                {
                    Mix = k + 1, Name = UserName(a.Name),
                    StereoOverride = a.Stereo, Sockets = FedSockets(TypeAux, a, outs)
                });
            }

            // channels that are named or patched
            var objs = ChannelObjects();
            var sends = new List<string[]>();
            for (int n = 0; n < objs.Count; n++)
            {
                int obj = objs[n];
                var o = Find(TypeInput, obj);
                if (o == null) continue;
                string name = UserName(o.Name);
                bool named = name.Length > 0;
                var src = GetRaw(TypeInput, obj, 1, SourceId, 0);
                SocketInfo sock = null;
                if (src.HasValue && src.Value != 0) byRef.TryGetValue(src.Value, out sock);
                if (!named && sock == null) continue;
                var row = new InputRow { Ch = n + 1, Name = name, Socket = sock != null ? sock.Name : "", Stereo = IsStereoChannel(obj), Eq = ReadEq(obj), Hpf = ReadHpf(obj) };
                var cells = new string[aux.Count];
                for (int k = 0; k < aux.Count; k++)
                {
                    var lv = GetParam(TypeInput, obj, Q3Params.SecAuxSends, Q3Params.SendLevel, aux[k].Index);
                    var sw = GetParam(TypeInput, obj, Q3Params.SecAuxSends, Q3Params.SendOn, aux[k].Index);
                    var pre = GetParam(TypeInput, obj, Q3Params.SecAuxSends, Q3Params.SendPre, aux[k].Index);
                    cells[k] = sw.HasValue && sw.Value >= 0.5f && lv.HasValue && lv.Value > Q3Params.MinusInf ? Db(lv.Value) : "off";
                    if (pre.HasValue && pre.Value >= 0.5f) r.PreFader = true;
                }
                sends.Add(cells);
                if (sock != null)
                {
                    var g = GetParam(sock.Type, sock.Index, SecSocketIn, GainId, 0);
                    var p = GetParam(sock.Type, sock.Index, SecSocketIn, PhantomId, 0);
                    row.Gain = g.HasValue ? g.Value : 0;
                    row.Phantom = p.HasValue && p.Value >= 0.5f;
                }
                row.Groups = new List<int>();
                for (int gi = 0; gi < ordered.Count; gi++)
                {
                    var v = GetParam(TypeInput, obj, SecRouting, 0x0309, ordered[gi].Index);
                    if (v.HasValue && v.Value >= 0.5f) row.Groups.Add(gi);
                }
                r.Inputs.Add(row);
            }
            r.Sends = sends.ToArray();
            r.Matrix = ReadMatrix(aux, ordered, outs);
            return r;
        }

        /// <summary>The matrix as the Matrix page shows it, or null when it is empty or uses a source the page can't show (the file's
        /// matrix is then left exactly as it is). Inputs fed by an aux map to that mix row, groups to their Groups-page row.</summary>
        MatrixSetup ReadMatrix(List<AuxInfo> aux, List<AuxInfo> groups, List<SocketInfo> outs)
        {
            int ins = Math.Min(MatrixSetup.Size, Count(TypeMatrixIn)), nOut = Math.Min(MatrixSetup.Size, Count(TypeMatrixOut));
            if (ins == 0 || nOut == 0) return null;
            var m = new MatrixSetup();
            for (int k = 0; k < ins; k++)
            {
                var v = GetRaw(TypeMatrixIn, k, 1, SourceId, 0);
                uint raw = v.HasValue ? v.Value : 0;
                if (raw == 0) continue;
                byte type = (byte)(raw >> 24); int idx = (int)((raw >> 16) & 0xFF), leg = (int)((raw >> 8) & 0xFF);
                if ((raw & 0xFF) != 0 || leg > 1) return null;
                int row = -1; char kind = ' ';
                if (type == TypeAux) { row = aux.FindIndex(a => a.Index == idx); kind = 'A'; }
                else if (type == TypeGroup) { row = groups.FindIndex(g => g.Index == idx); kind = 'G'; }
                if (row < 0) return null;
                var bus = kind == 'A' ? aux[row] : groups[row];
                if (leg == 1 && !bus.Stereo) return null;
                m.Inputs[k] = new BusRef(kind, row, leg);
            }
            for (int j = 0; j < nOut; j++)
            {
                var o = Find(TypeMatrixOut, j);
                var mo = new MatrixOut { Name = o != null ? UserName(o.Name) : "" };
                uint me = Ref(TypeMatrixOut, j);
                var hit = outs.FirstOrDefault(s => { var v = GetRaw(s.Type, s.Index, SecSocketOut, OutSourceId, 0); return v.HasValue && v.Value == me; });
                if (hit != null) mo.Socket = hit.Name;
                for (int k = 0; k < ins; k++)
                {
                    var on = GetParam(TypeMatrixIn, k, SecMatrixSends, MatrixOnId, j);
                    var lv = GetParam(TypeMatrixIn, k, SecMatrixSends, MatrixLevelId, j);
                    if (on.HasValue && on.Value >= 0.5f && lv.HasValue) mo.Sends[k] = lv.Value;
                    else if (lv.HasValue && lv.Value != -150f) return null;   // an off send keeping a level can't be written back as it is
                }
                m.Outputs.Add(mo);
            }
            while (m.Outputs.Count > 0) { var l = m.Outputs[m.Outputs.Count - 1]; if (l.Name.Length > 0 || l.Socket.Length > 0 || l.Sends.Count > 0) break; m.Outputs.RemoveAt(m.Outputs.Count - 1); }
            return m.InUse ? m : null;
        }
    }
}
