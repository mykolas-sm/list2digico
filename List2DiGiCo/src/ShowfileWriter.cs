using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace List2DiGiCo
{
    /// <summary>Console structure to build (Session Structure window).</summary>
    public class SessionPlan
    {
        public int Inputs = 48, MonoAux = 6, StereoAux = 6;
        public int GroupMono = 6, GroupStereo = 6;     // stereo includes Master while Master is stereo
        public int GroupLcr, GroupLcrs, Group51;       // include Master when it has that format (Master takes the widest in use)

        /// <summary>Quantum 338 Pulse (verified in Quantum3 2026-12-01: Session Structure allows 156 channel paths and 74 bus paths).
        /// One console per app session: set when a project opens or its console changes; the writer marks the file with it.</summary>
        public static bool Pulse;
        // Quantum 338: 128 channels, 66 bus paths (aux + group, stereo = 2); Pulse: 156 and 74. Surround group limits scale with the busses.
        public static int MaxInputs { get { return Pulse ? 156 : 128; } }
        public static int MaxAuxMono { get { return Pulse ? 72 : 64; } }
        public static int BusBudget { get { return Pulse ? 74 : 66; } }
        public static int MaxLcr { get { return Pulse ? 24 : 21; } }
        public static int MaxLcrs { get { return Pulse ? 18 : 16; } }
        public static int Max51 { get { return Pulse ? 12 : 10; } }

        /// <summary>Master's width: 6 with any 5.1, else 4 with any LCRS, else 3 with any LCR, else stereo.</summary>
        public int MasterWidth() { return Group51 > 0 ? 6 : GroupLcrs > 0 ? 4 : GroupLcr > 0 ? 3 : 2; }

        /// <summary>As Quantum3's Session Structure counter: Master always costs 2 whatever its format.</summary>
        public int SpareBusses()
        {
            return BusBudget - (MonoAux + 2 * StereoAux + GroupMono + 2 * GroupStereo + 3 * GroupLcr + 4 * GroupLcrs + 6 * Group51
                - (MasterWidth() > 2 ? MasterWidth() - 2 : 0));
        }

        /// <summary>Stereo channels (1-based) that have no input row, e.g. added with "add stereo" in Session Structure.</summary>
        public List<int> StereoChannels = new List<int>();

        public SessionPlan Copy() { var p = (SessionPlan)MemberwiseClone(); p.StereoChannels = new List<int>(StereoChannels ?? new List<int>()); return p; }

        /// <summary>Counts suggested by an imported list; falls back to the template's counts where the list says nothing.</summary>
        /// <param name="groups">the show's groups when known: template groups beyond these are given up first when the mixes don't fit the bus budget</param>
        public static SessionPlan Suggest(List<InputRow> inputs, List<OutputRow> outputs, SessionPlan fallback, List<GroupRow> groups = null)
        {
            var p = fallback.Copy();
            if (inputs != null && inputs.Count > 0)
            {
                // Highest valid channel number (an out-of-range number like 999 is moved to a free channel, so it must not
                // grow the structure), capped so stereo channels (two processing paths each) still fit.
                int byNumber = inputs.Select(r => r.Ch).Where(c => c >= 1 && c <= MaxInputs).DefaultIfEmpty(0).Max();
                int want = Math.Max(inputs.Count, byNumber);
                int room = Q3Session.MaxChannelPaths - inputs.Count(r => r.Stereo);
                if (want > room) want = Math.Max(inputs.Count, room);
                p.Inputs = Clamp(want, 1, MaxInputs);
            }
            if (outputs != null && outputs.Count > 0)
            {
                p.MonoAux = outputs.Count(o => !o.Stereo);
                p.StereoAux = outputs.Count(o => o.Stereo);
            }
            if (groups != null && groups.Count > 0)
            {
                // every group the show uses gets a bus of its width; the template's spare groups are given up first when the mixes need the busses
                int needMono = groups.Count(g => g.Legs() == 1), needSt = Math.Max(1, groups.Count(g => g.Legs() == 2));
                p.GroupMono = Math.Max(p.GroupMono, needMono); p.GroupStereo = Math.Max(p.GroupStereo, needSt);
                p.GroupLcr = Math.Max(p.GroupLcr, groups.Count(g => g.Legs() == 3));
                p.GroupLcrs = Math.Max(p.GroupLcrs, groups.Count(g => g.Legs() == 4));
                p.Group51 = Math.Max(p.Group51, groups.Count(g => g.Legs() == 6));
                while (p.SpareBusses() < 0 && p.GroupMono > needMono) p.GroupMono--;
                while (p.SpareBusses() < 0 && p.GroupStereo > needSt) p.GroupStereo--;
            }
            p.Validate();
            return p;
        }

        public void Validate()
        {
            Inputs = Clamp(Inputs, 1, MaxInputs);
            MonoAux = Math.Max(0, MonoAux); StereoAux = Math.Max(0, StereoAux);
            GroupLcr = Clamp(GroupLcr, 0, MaxLcr); GroupLcrs = Clamp(GroupLcrs, 0, MaxLcrs); Group51 = Clamp(Group51, 0, Max51);
            GroupMono = Math.Max(0, GroupMono); GroupStereo = Math.Max(MasterWidth() > 2 ? 0 : 1, GroupStereo);
            if (MonoAux + StereoAux < 1) MonoAux = 1;
            while ((SpareBusses() < 0 || MonoAux + 2 * StereoAux > MaxAuxMono) && MonoAux + StereoAux > 1) { if (MonoAux > 0) MonoAux--; else StereoAux--; }
        }

        static int Clamp(int v, int lo, int hi) { return Math.Max(lo, Math.Min(hi, v)); }
    }

    public class WriteOptions
    {
        public bool Names = true, Eq = true, Faders = true, AuxNames = true, AuxSends = true, Pan = true;
        public bool Patch = true, Preamp = true;   // socket patch (inputs + aux outputs), analog gain + 48V on the patched socket
        public string Title;                       // session title; null = keep the template's
        public int SampleRate;                     // 48000 / 96000; 0 = keep the template's
        public bool PreFaderSends;                 // every input -> aux send pre-fader (false = post, the console default)
        public bool DirectOutsPre;                 // Session Structure "direct sends Pre-Fader"
        public bool AutoAuxOuts, AutoGroupOuts, AutoMatrixOuts;   // auto-route: unpatched bus legs take the next free outputs (line, AES, Aviom)
        public bool AutoMatrixIns;                 // auto-route: matrix inputs fed from the groups in order (when the show sets none)
        public bool ClearInputs, AutoInputs;       // Session Structure input "clear all" (+ auto-route: channel n <- rack input n)
        public bool ClearAuxes, ClearGroups;       // aux / group "clear all": names (aux), masters (aux) and output patches back to factory
        public bool RackDefault;                   // "SD Rack Default": preamps to 0 dB / 48V off before the list's gains are written
        public bool ClearMatrix;                   // the user cleared the Matrix page: the template's matrix goes back to factory before the page is written
    }

    /// <summary>Applies a parsed input/output list to a Quantum3 template session. Pure data, no UI, no OSC.</summary>
    public static class ShowfileWriter
    {
        public static string DefaultTemplatePath()
        {
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "templates", "default.ses");
        }

        public static SessionPlan PlanOf(Q3Session s)
        {
            var order = s.AuxOrder();
            var grp = s.GroupOrder();
            var chs = s.ChannelObjects();
            return new SessionPlan
            {
                StereoChannels = Enumerable.Range(0, chs.Count).Where(n => s.IsStereoChannel(chs[n])).Select(n => n + 1).ToList(),
                Inputs = s.Count(Q3Session.TypeInput), MonoAux = order.Count(a => !a.Stereo), StereoAux = order.Count(a => a.Stereo),
                GroupMono = grp.Count(g => g.Width == 1), GroupStereo = grp.Count(g => g.Width == 2),
                GroupLcr = grp.Count(g => g.Width == 3), GroupLcrs = grp.Count(g => g.Width == 4), Group51 = grp.Count(g => g.Width == 6)
            };
        }

        /// <summary>Restructures the session, then writes names/filters/EQ/faders/pan/sends. Returns a log of what went where.
        /// Mono mixes take the mono auxes and stereo mixes the stereo ones; the auxes are then shown in the mix list order.</summary>
        public static List<string> Apply(Q3Session s, SessionPlan plan, List<InputRow> inputs, List<OutputRow> mixes, double[,] sends, WriteOptions o,
            List<GroupRow> groups = null, MatrixSetup matrix = null)
        {
            if (s == null) throw new ArgumentNullException("s");
            inputs = inputs ?? new List<InputRow>();
            mixes = mixes ?? new List<OutputRow>();
            o = o ?? new WriteOptions();
            plan.Validate();
            var log = new List<string>();

            if (s.Count(Q3Session.TypeInput) != plan.Inputs) s.SetInputCount(plan.Inputs);
            var cur = PlanOf(s);
            if (cur.MonoAux != plan.MonoAux || cur.StereoAux != plan.StereoAux) s.SetAuxCount(plan.MonoAux, plan.StereoAux);
            if (cur.GroupMono != plan.GroupMono || cur.GroupStereo != plan.GroupStereo || cur.GroupLcr != plan.GroupLcr || cur.GroupLcrs != plan.GroupLcrs || cur.Group51 != plan.Group51)
                s.SetGroupLayout(plan.GroupMono, plan.GroupStereo, plan.GroupLcr, plan.GroupLcrs, plan.Group51);
            log.Add("Structure: " + s.Describe());
            if (o.ClearInputs) { s.ClearInputChannels(); log.Add("Initial state: input channels cleared"); }
            if (o.ClearAuxes) { s.ClearBusses(Q3Session.TypeAux); log.Add("Initial state: aux busses cleared"); }
            if (o.ClearGroups) { s.ClearBusses(Q3Session.TypeGroup); log.Add("Initial state: group busses cleared"); }
            if (o.RackDefault) { s.ResetRackPreamps(); log.Add("Initial state: rack preamps reset (0 dB, 48V off)"); }

            // channel per input row: its own Ch number when valid and unused, else the next free channel
            var chanOf = new int[inputs.Count];
            var used = new HashSet<int>();
            for (int i = 0; i < inputs.Count; i++)
            {
                int c = inputs[i].Ch - 1;
                chanOf[i] = c >= 0 && c < plan.Inputs && used.Add(c) ? c : -1;
            }
            for (int i = 0; i < inputs.Count; i++)
            {
                if (chanOf[i] >= 0) continue;
                int c = Enumerable.Range(0, plan.Inputs).FirstOrDefault(x => !used.Contains(x) && x >= 0);
                if (used.Contains(c)) { log.Add("No channel left for '" + inputs[i].Name + "'"); continue; }
                used.Add(c); chanOf[i] = c;
                log.Add("'" + inputs[i].Name + "' moved to Ch " + (c + 1));
            }
            // stereo channels, then channel -> input object (channel order is the name-record order, not the object index)
            var chObj = s.ChannelObjects();
            var stereoCh = new bool[chObj.Count];
            foreach (int c in plan.StereoChannels ?? new List<int>()) if (c >= 1 && c <= stereoCh.Length) stereoCh[c - 1] = true;
            for (int i = 0; i < inputs.Count; i++) if (chanOf[i] >= 0 && chanOf[i] < stereoCh.Length) stereoCh[chanOf[i]] = inputs[i].Stereo;
            // a stereo channel takes two of the console's processing paths: past the last one, only the last stereo channels go mono, not all
            for (int n = stereoCh.Length - 1, over = stereoCh.Length + stereoCh.Count(x => x) - Q3Session.MaxChannelPaths; n >= 0 && over > 0; n--)
                if (stereoCh[n]) { stereoCh[n] = false; over--; log.Add("Ch " + (n + 1) + " left mono: no processing path left for its right side"); }
            try { s.SetChannelWidths(stereoCh); if (stereoCh.Any(x => x)) log.Add("Stereo input channels: " + string.Join(", ", Enumerable.Range(0, stereoCh.Length).Where(n => stereoCh[n]).Select(n => "Ch " + (n + 1)))); }
            catch (ArgumentOutOfRangeException ex) { log.Add(ex.Message.Split('\n')[0] + " - stereo channels left mono"); s.SetChannelWidths(new bool[chObj.Count]); }
            for (int i = 0; i < inputs.Count; i++) if (chanOf[i] >= 0) chanOf[i] = chanOf[i] < chObj.Count ? chObj[chanOf[i]] : -1;

            // mix -> aux (internal index) in display order: monos first, then stereos
            var order = s.AuxOrder();
            var monos = new Queue<Q3Session.AuxInfo>(order.Where(a => !a.Stereo));
            var stereos = new Queue<Q3Session.AuxInfo>(order.Where(a => a.Stereo));
            var auxOf = new Q3Session.AuxInfo[mixes.Count];
            for (int m = 0; m < mixes.Count; m++)
            {
                var q = mixes[m].Stereo ? stereos : monos;
                if (q.Count == 0) { log.Add("No " + (mixes[m].Stereo ? "stereo" : "mono") + " aux left for mix '" + mixes[m].Name + "'"); continue; }
                auxOf[m] = q.Dequeue();
            }
            // the console shows the auxes in the mix list's order (mono and stereo in any order, as Session Structure "aux order" allows);
            // auxes without a mix keep their place after them
            var want = auxOf.Where(a => a != null).Select(a => a.Index).ToList();
            bool sameOrder = order.Select(a => a.Index).Where(want.Contains).SequenceEqual(want);
            want.AddRange(order.Select(a => a.Index).Where(i => !want.Contains(i)));
            if (!sameOrder)
            {
                s.SetAuxDisplayOrder(want);
                order = s.AuxOrder();
                for (int m = 0; m < mixes.Count; m++) if (auxOf[m] != null) { int ix = auxOf[m].Index; auxOf[m] = order.First(a => a.Index == ix); }
                log.Add("Aux order: " + string.Join(", ", order.Select(a => a.Stereo ? "st" : "mono")));
            }
            for (int m = 0; m < mixes.Count; m++)
                if (auxOf[m] != null)
                    log.Add(string.Format("Mix {0} '{1}' -> Aux {2}{3}", mixes[m].Mix, mixes[m].Name, order.IndexOf(auxOf[m]) + 1, auxOf[m].Stereo ? " (stereo)" : ""));

            const byte IN = Q3Session.TypeInput;
            for (int i = 0; i < inputs.Count; i++)
            {
                var r = inputs[i]; int ch = chanOf[i];
                if (ch < 0) continue;
                if (o.Names && !string.IsNullOrWhiteSpace(r.ConsoleName())) s.SetName(IN, ch, r.ConsoleName().Trim());
                if (o.Eq)
                {
                    bool hpf = r.Hpf > 0;
                    s.SetParam(IN, ch, Q3Params.SecFilters, Q3Params.FilterIn, 1, hpf ? 1f : 0f);
                    if (hpf) s.SetParam(IN, ch, Q3Params.SecFilters, Q3Params.FilterFreq, 1, Q3Params.HpfStore(Clamp(r.Hpf, 20, 1000)));
                    var bands = Library.ParseEq(r.Eq);   // low -> high; Q3 index 0 = high band
                    for (int b = 0; b < bands.Count && b < 4; b++)
                    {
                        int idx = 3 - b;
                        s.SetParam(IN, ch, Q3Params.SecEq, Q3Params.EqFreq, idx, (float)Clamp(bands[b].Freq, 20, 20000));
                        s.SetParam(IN, ch, Q3Params.SecEq, Q3Params.EqGain, idx, (float)Clamp(bands[b].Gain, -18, 18));
                        s.SetParam(IN, ch, Q3Params.SecEq, Q3Params.EqQ, idx, (float)Clamp(bands[b].Q, 0.1, 20));
                    }
                    bool bypassed = (r.Eq ?? "").TrimStart().StartsWith("off", StringComparison.OrdinalIgnoreCase);
                    s.SetParam(IN, ch, Q3Params.SecEq, Q3Params.EqIn, 0, bands.Count > 0 && !bypassed ? 1f : 0f);
                }
                if (o.Faders) s.SetParam(IN, ch, Q3Params.SecFader, Q3Params.Fader, 0, 0f);
                double pan = r.Stereo ? 0.5 : SidePan(r.Name);   // a stereo channel is L and R already
                if (o.Pan && pan != 0.5) s.SetParam(IN, ch, Q3Params.SecPan, Q3Params.Pan, 0, Q3Params.PanStore(pan));

                if (o.AuxSends && sends != null && i < sends.GetLength(0))
                    for (int m = 0; m < mixes.Count && m < sends.GetLength(1); m++)
                    {
                        var a = auxOf[m];
                        if (a == null) continue;
                        double v = sends[i, m];
                        bool on = !double.IsNegativeInfinity(v) && !double.IsNaN(v);
                        s.SetParam(IN, ch, Q3Params.SecAuxSends, Q3Params.SendOn, a.Index, on ? 1f : 0f);
                        s.SetParam(IN, ch, Q3Params.SecAuxSends, Q3Params.SendLevel, a.Index, on ? (float)Clamp(v, -150, 10) : Q3Params.MinusInf);
                        if (a.Stereo && o.Pan && pan != 0.5) s.SetParam(IN, ch, Q3Params.SecAuxSends, Q3Params.SendPan, a.Index, Q3Params.PanStore(pan));
                    }
            }

            if (o.AuxSends)
            {
                float pre = o.PreFaderSends ? 1f : 0f;
                for (int ch = 0; ch < plan.Inputs; ch++)
                    foreach (var a in order) s.SetParam(IN, ch, Q3Params.SecAuxSends, Q3Params.SendPre, a.Index, pre);
                log.Add("Aux sends: " + (o.PreFaderSends ? "pre-fader" : "post-fader"));
            }

            for (int m = 0; m < mixes.Count; m++)
            {
                var a = auxOf[m];
                if (a == null) continue;
                if (o.AuxNames && !string.IsNullOrWhiteSpace(mixes[m].ConsoleName())) s.SetName(Q3Session.TypeAux, a.Index, mixes[m].ConsoleName().Trim());
                if (o.Faders) s.SetParam(Q3Session.TypeAux, a.Index, Q3Params.SecFader, Q3Params.Fader, 0, 0f);
            }
            var fed = new Dictionary<Tuple<byte, int>, HashSet<string>>();   // sockets this write patched, per aux leg
            if (o.Patch || o.Preamp) PatchAndPreamp(s, inputs, chanOf, mixes, auxOf, o, log, fed);
            // unused channels stay unpatched (as after Quantum3's input "clear all"); input auto-route never patches channels the list does not use
            if (o.Patch) UnpatchUnused(s, chanOf, log);
            var gslot = groups != null && groups.Count > 0 ? ApplyGroups(s, inputs, chanOf, groups, o, log) : null;
            if (o.ClearMatrix) { s.ClearMatrix(); log.Add("Matrix cleared: sources, sends and output names back to factory"); }
            if (matrix != null && matrix.InUse) ApplyMatrix(s, matrix, gslot, auxOf, o, log);
            else if (o.AutoMatrixIns) AutoMatrixInputs(s, log);
            if (o.DirectOutsPre) log.Add("Direct outs pre-fader on " + s.SetDirectOutsPre(true) + " channels");
            if (o.Patch) AutoRoute(s, o, log, auxOf, gslot, matrix);
            if (o.Patch) UnpatchUnusedOutputs(s, fed, auxOf, gslot, matrix, log);
            if (s.Pulse != SessionPlan.Pulse) { s.SetPulse(SessionPlan.Pulse); log.Add("Console: Quantum 338" + (SessionPlan.Pulse ? " Pulse (loads only with the Pulse extension)" : " (not Pulse)")); }
            if (o.SampleRate > 0) log.Add(s.SetSampleRate(o.SampleRate) ? "Sample rate: " + (s.SampleRate / 1000) + " kHz" : "Sample rate not written: unexpected header layout");
            if (o.Title != null) log.Add(s.SetTitle(o.Title) ? "Session title: " + s.Title : "Session title not written: unexpected header layout");
            return log;
        }

        /// <summary>Input patch + analog gain/48V on the patched socket, and aux outputs onto their sockets.
        /// Rows without a socket take the default order (mic sockets of rack 1, 2, 3 ..., then line, then AES) by channel number.</summary>
        /// <summary>Input auto-route: channels the list leaves empty get rack input n (Quantum3's input order).</summary>

        static void PatchAndPreamp(Q3Session s, List<InputRow> inputs, int[] chanOf, List<OutputRow> mixes, Q3Session.AuxInfo[] auxOf, WriteOptions o, List<string> log,
            Dictionary<Tuple<byte, int>, HashSet<string>> fed)
        {
            var ins = s.Sockets(false);
            var byName = new Dictionary<string, SocketInfo>();
            foreach (var x in ins) if (!byName.ContainsKey(x.Name)) byName[x.Name] = x;
            var order = Patcher.InputOrder(ins);
            var taken = new Dictionary<string, string>();
            int patched = 0, preamps = 0;
            for (int i = 0; i < inputs.Count; i++)
            {
                int ch = chanOf[i];
                if (ch < 0) continue;
                var r = inputs[i];
                SocketInfo sock = null;
                if (!string.IsNullOrEmpty(r.Socket) && !byName.TryGetValue(r.Socket, out sock))
                    log.Add("Ch " + (ch + 1) + ": socket '" + r.Socket + "' is not in this template");
                if (sock == null && string.IsNullOrEmpty(r.Socket))
                {
                    // no socket given: channel n → nth socket, shifted by the R legs of stereo channels before it
                    int k = ch + Enumerable.Range(0, inputs.Count).Count(j => inputs[j].Stereo && chanOf[j] >= 0 && chanOf[j] < ch);
                    sock = k < order.Count ? order[k] : null;
                }
                if (sock == null) { log.Add("Ch " + (ch + 1) + " '" + r.Name + "': no socket"); continue; }
                string other;
                if (taken.TryGetValue(sock.Name, out other)) log.Add("Ch " + (ch + 1) + " '" + r.Name + "' shares " + SocketInfo.Display(sock.Name) + " with " + other + " (one preamp: last gain wins)");
                taken[sock.Name] = "'" + r.Name + "'";
                if (o.Patch && s.PatchInput(ch, sock)) patched++;
                if (o.Preamp && s.SetPreamp(sock, r.Gain, r.Phantom)) preamps++;
                if (r.Stereo)
                {
                    // R is always the socket after L: only L is stored, the gain / 48V go to both sockets
                    string rName = SocketInfo.RightOf(sock.Name);
                    SocketInfo sr;
                    if (!byName.TryGetValue(rName, out sr)) { log.Add("Ch " + (ch + 1) + " '" + r.Name + "': no socket after " + SocketInfo.Display(sock.Name) + " for R"); continue; }
                    if (taken.TryGetValue(sr.Name, out other)) log.Add("Ch " + (ch + 1) + " '" + r.Name + "' R " + SocketInfo.Display(sr.Name) + " is also used by " + other);
                    if (o.Preamp && s.SetPreamp(sr, r.Gain, r.Phantom)) preamps++;
                    taken[sr.Name] = "'" + r.Name + " R'";
                }
            }
            log.Add(string.Format("Patch: {0} inputs patched, gain/48V set on {1} sockets", patched, preamps));

            if (!o.Patch) return;
            var outs = s.Sockets(true);
            var outByName = new Dictionary<string, SocketInfo>();
            foreach (var x in outs) if (!outByName.ContainsKey(x.Name)) outByName[x.Name] = x;
            int n = 0;
            for (int m = 0; m < mixes.Count; m++)
            {
                var a = auxOf[m];
                if (a == null) continue;
                var socks = mixes[m].Sockets;
                if (socks.Count == 0 && mixes[m].BoxOuts.Count > 0)
                {
                    var oo = Patcher.OutputOrder(outs);
                    socks = mixes[m].BoxOuts.Take(a.Stereo ? 2 : 1).Select(b => b > 0 && b <= oo.Count ? oo[b - 1].Name : "").ToList();
                }
                for (int k = 0; k < socks.Count && k < (a.Stereo ? 2 : 1); k++)
                {
                    SocketInfo so;
                    if (string.IsNullOrEmpty(socks[k])) continue;
                    if (!outByName.TryGetValue(socks[k], out so)) { log.Add("Mix '" + mixes[m].Name + "': output socket '" + socks[k] + "' is not in this template"); continue; }
                    bool right = k == 1 && a.Stereo;
                    var key = Tuple.Create(right ? Q3Session.TypeBusRight : Q3Session.TypeAux, right ? a.RightIndex : a.Index);
                    if (s.PatchOutput(so, key.Item1, key.Item2))
                    {
                        n++;
                        HashSet<string> set;
                        if (!fed.TryGetValue(key, out set)) fed[key] = set = new HashSet<string>();
                        set.Add(so.Name);
                    }
                }
            }
            log.Add("Patch: " + n + " output sockets fed from auxes");
        }

        /// <summary>Group rows onto the session's groups (Master -> Master, mono rows -> mono groups, stereo rows -> the stereo groups after Master),
        /// names, faders, output sockets and input routing. Returns the group per row (null = no room).</summary>
        static Q3Session.AuxInfo[] ApplyGroups(Q3Session s, List<InputRow> inputs, int[] chanOf, List<GroupRow> groups, WriteOptions o, List<string> log)
        {
            var order = s.GroupOrder();
            var master = order.FirstOrDefault(Q3Session.IsMasterBus);
            var free = order.Where(g => g != master).GroupBy(g => g.Width).ToDictionary(x => x.Key, x => new Queue<Q3Session.AuxInfo>(x));
            var slot = new Q3Session.AuxInfo[groups.Count];
            for (int g = 0; g < groups.Count; g++)
            {
                if (groups[g].Master) { slot[g] = master; continue; }
                int w = groups[g].Legs();
                Queue<Q3Session.AuxInfo> q;
                if (!free.TryGetValue(w, out q) || q.Count == 0) { log.Add("No " + GroupRow.Format(w) + " group left for '" + groups[g].Name + "'"); continue; }
                slot[g] = q.Dequeue();
                if (!string.IsNullOrWhiteSpace(groups[g].Name)) s.NameBus(Q3Session.TypeGroup, slot[g], groups[g].Name.Trim());
                if (o.Faders) s.SetParam(Q3Session.TypeGroup, slot[g].Index, Q3Params.SecFader, Q3Params.Fader, 0, 0f);
                log.Add(string.Format("Group '{0}' -> Group {1}{2}", groups[g].Name, order.IndexOf(slot[g]) + 1, w > 1 ? " (" + GroupRow.Format(w) + ")" : ""));
            }

            int routed = 0;
            for (int i = 0; i < inputs.Count; i++)
            {
                int ch = chanOf[i];
                if (ch < 0) continue;
                foreach (var a in order) s.RouteToGroup(ch, a.Index, false);
                foreach (var g in inputs[i].Groups ?? new List<int>())
                    if (g >= 0 && g < slot.Length && slot[g] != null && s.RouteToGroup(ch, slot[g].Index, true)) routed++;
            }
            log.Add("Group routing: " + routed + " channel -> group assignments");

            // group -> group (e.g. Drums -> Master): the group and each of its legs route into the target only
            for (int g = 0; g < groups.Count; g++)
            {
                int t = groups[g].Into;
                var a = slot[g];
                if (a == null || t < 0 || t >= slot.Length || t == g || slot[t] == null || groups[g].Master) continue;
                bool ok = true;
                foreach (var target in order) ok &= s.RouteBusToGroup(Q3Session.TypeGroup, a.Index, target.Index, target == slot[t]);
                foreach (var leg in a.Legs)
                    foreach (var target in order) s.RouteBusToGroup(Q3Session.TypeBusRight, leg, target.Index, target == slot[t]);
                log.Add(ok ? "Group '" + groups[g].Name + "' -> group '" + groups[t].Name + "'" : "Group '" + groups[g].Name + "': this template has no group -> group routing slots");
            }

            if (o.Patch)
            {
                var outByName = s.Sockets(true).GroupBy(x => x.Name).ToDictionary(x => x.Key, x => x.First());
                for (int g = 0; g < groups.Count; g++)
                {
                    var a = slot[g];
                    if (a == null) continue;
                    for (int k = 0; k < groups[g].Sockets.Count && k <= a.Legs.Count; k++)
                    {
                        SocketInfo so;
                        if (string.IsNullOrEmpty(groups[g].Sockets[k])) continue;
                        if (!outByName.TryGetValue(groups[g].Sockets[k], out so)) { log.Add("Group '" + groups[g].Name + "': output socket '" + groups[g].Sockets[k] + "' is not in this template"); continue; }
                        // socket k = leg k: 0 = main (L), then the type-07 legs in order
                        s.PatchOutput(so, k == 0 ? Q3Session.TypeGroup : Q3Session.TypeBusRight, k == 0 ? a.Index : a.Legs[k - 1]);
                    }
                }
            }
            return slot;
        }

        static void ApplyMatrix(Q3Session s, MatrixSetup m, Q3Session.AuxInfo[] gslot, Q3Session.AuxInfo[] auxOf, WriteOptions o, List<string> log)
        {
            int ins = Math.Min(MatrixSetup.Size, s.Count(Q3Session.TypeMatrixIn)), outs = Math.Min(MatrixSetup.Size, s.Count(Q3Session.TypeMatrixOut));
            int fed = 0, sendsOn = 0;
            for (int k = 0; k < ins; k++)
            {
                var r = m.Inputs[k];
                Q3Session.AuxInfo a = null; byte type = 0;
                if (r != null && r.Kind == 'G' && gslot != null && r.Row >= 0 && r.Row < gslot.Length) { a = gslot[r.Row]; type = Q3Session.TypeGroup; }
                if (r != null && r.Kind == 'A' && auxOf != null && r.Row >= 0 && r.Row < auxOf.Length) { a = auxOf[r.Row]; type = Q3Session.TypeAux; }
                if (a == null) { s.SetMatrixSource(k, 0, 0, 0); continue; }
                if (s.SetMatrixSource(k, type, a.Index, a.Stereo ? r.Leg : 0)) fed++;
            }
            var outByName = s.Sockets(true).GroupBy(x => x.Name).ToDictionary(x => x.Key, x => x.First());
            for (int j = 0; j < outs && j < m.Outputs.Count; j++)
            {
                var mo = m.Outputs[j];
                if (!string.IsNullOrWhiteSpace(mo.Name)) s.SetName(Q3Session.TypeMatrixOut, j, mo.Name.Trim());
                bool used = mo.Sends.Count > 0 || mo.Name.Trim().Length > 0;
                if (used && o.Faders) s.SetParam(Q3Session.TypeMatrixOut, j, Q3Params.SecFader, Q3Params.Fader, 0, 0f);
                for (int k = 0; k < ins; k++)
                {
                    double v;
                    bool on = mo.Sends.TryGetValue(k, out v) && !double.IsNegativeInfinity(v) && !double.IsNaN(v);
                    if (s.SetMatrixSend(k, j, on ? v : (double?)null) && on) sendsOn++;
                }
                SocketInfo so;
                if (o.Patch && !string.IsNullOrEmpty(mo.Socket))
                {
                    if (outByName.TryGetValue(mo.Socket, out so)) s.PatchOutput(so, Q3Session.TypeMatrixOut, j);
                    else log.Add("Matrix '" + mo.Name + "': output socket '" + mo.Socket + "' is not in this template");
                }
            }
            log.Add(string.Format("Matrix: {0} inputs fed, {1} sends on", fed, sendsOn));
        }

        /// <summary>Output sockets fed (or claimed) by a bus the show does not use are emptied: auxes without a mix, matrix outputs without a
        /// name or sends (only when a matrix is given), and groups missing from the Groups page (only when the page has groups). Quantum3 keeps unused busses unpatched
        /// after "clear all"; this keeps a template's or an earlier auto-route's leftovers out of the show.</summary>
        static void UnpatchUnusedOutputs(Q3Session s, Dictionary<Tuple<byte, int>, HashSet<string>> only, Q3Session.AuxInfo[] auxOf, Q3Session.AuxInfo[] gslot, MatrixSetup matrix, List<string> log)
        {
            var keep = new HashSet<Tuple<byte, int>>();
            var known = new HashSet<Tuple<byte, int>>();   // existing busses this check decides on
            var open = new HashSet<Tuple<byte, int>>();    // groups and their legs when the Groups page is empty: left as they are
            if (gslot == null) foreach (var g in s.GroupOrder()) { open.Add(Tuple.Create(Q3Session.TypeGroup, g.Index)); foreach (var l in g.Legs) open.Add(Tuple.Create(Q3Session.TypeBusRight, l)); }
            var busTypes = new HashSet<byte> { Q3Session.TypeAux, Q3Session.TypeGroup, Q3Session.TypeBusRight, Q3Session.TypeMatrixOut };
            // a source or claim is dropped when it names a bus type we know, is not kept and is not left open (this also drops busses a restructure removed)
            Func<Tuple<byte, int>, bool> gone = k => k != null && busTypes.Contains(k.Item1) && !keep.Contains(k) && !open.Contains(k);
            Action<IEnumerable<Q3Session.AuxInfo>, byte, HashSet<int>> mark = (all, type, used) =>
            {
                foreach (var a in all)
                {
                    bool u = used.Contains(a.Index);
                    foreach (var k in new[] { Tuple.Create(type, a.Index) }.Concat(a.Legs.Select(l => Tuple.Create(Q3Session.TypeBusRight, l))))
                    { known.Add(k); if (u) keep.Add(k); }
                }
            };
            Func<Q3Session.AuxInfo[], HashSet<int>> idx = arr => new HashSet<int>(arr == null ? Enumerable.Empty<int>() : arr.Where(a => a != null).Select(a => a.Index));
            mark(s.AuxOrder(), Q3Session.TypeAux, idx(auxOf));
            if (gslot != null) mark(s.GroupOrder(), Q3Session.TypeGroup, idx(gslot));
            bool matrixOpen = matrix == null;   // no matrix given (an opened show whose matrix the page doesn't hold): sockets stay as in the file
            for (int j = 0; j < s.Count(Q3Session.TypeMatrixOut); j++)
            {
                var k = Tuple.Create(Q3Session.TypeMatrixOut, j);
                if (matrixOpen) { open.Add(k); continue; }
                known.Add(k);
                if (matrix != null && j < matrix.Outputs.Count && (matrix.Outputs[j].Sends.Count > 0 || matrix.Outputs[j].Name.Trim().Length > 0 || matrix.Outputs[j].Socket.Length > 0)) keep.Add(k);
            }
            // an aux leg this write patched feeds only those sockets (the template's other sockets for it are emptied)
            var claims = s.OutputClaims();
            int n = 0;
            foreach (var so in s.Sockets(true))
            {
                Tuple<byte, int> src = s.OutputSource(so), claim;
                claims.TryGetValue(Q3Session.Ref(so.Type, so.Index), out claim);
                HashSet<string> allowed;
                bool stray = src != null && only.TryGetValue(src, out allowed) && !allowed.Contains(so.Name);
                bool drop = gone(src) || gone(claim) || stray;
                if (drop && s.UnpatchOutput(so)) n++;
            }
            if (n > 0) log.Add("Patch: " + n + " output sockets of unused busses emptied");
        }

        /// <summary>Channels no list row uses lose their input patch (the template's default "channel n &lt;- rack input n" included).</summary>
        static void UnpatchUnused(Q3Session s, int[] chanOf, List<string> log)
        {
            var keep = new HashSet<int>(chanOf.Where(c => c >= 0));
            int n = 0;
            for (int ch = 0; ch < s.Count(Q3Session.TypeInput); ch++)
                if (!keep.Contains(ch) && s.InputPatch(ch) != null && s.UnpatchInput(ch)) n++;
            if (n > 0) log.Add("Patch: " + n + " unused channels left unpatched");
        }

        /// <summary>Quantum3 auto-route of matrix inputs: the groups in order, both legs of a stereo group.</summary>
        static void AutoMatrixInputs(Q3Session s, List<string> log)
        {
            int k = 0, ins = s.Count(Q3Session.TypeMatrixIn);
            foreach (var g in s.GroupOrder())
                for (int leg = 0; leg < (g.Stereo ? 2 : 1) && k < ins; leg++) s.SetMatrixSource(k++, Q3Session.TypeGroup, g.Index, leg);
            log.Add("Matrix inputs auto-routed from " + k + " group legs");
        }

        /// <summary>Auto-route of outputs: each bus leg the show uses (an aux with a mix, a group on the Groups page, a matrix output with a
        /// name or sends) that feeds no socket yet takes the next free output (line, AES, Aviom). Quantum3's own auto-route patches every
        /// leg, used or not; unused busses stay unpatched here.</summary>
        static void AutoRoute(Q3Session s, WriteOptions o, List<string> log, Q3Session.AuxInfo[] auxOf, Q3Session.AuxInfo[] gslot, MatrixSetup matrix)
        {
            if (!o.AutoAuxOuts && !o.AutoGroupOuts && !o.AutoMatrixOuts) return;
            var free = new Queue<SocketInfo>(Patcher.OutputOrder(s.Sockets(true)).Where(x => !x.Name.StartsWith("0:") && s.IsOutputFree(x)));
            int n = 0;
            Action<byte, int> take = (type, idx) =>
            {
                if (idx < 0 || s.FeedsAnySocket(type, idx) || free.Count == 0) return;
                if (s.PatchOutput(free.Dequeue(), type, idx)) n++;
            };
            Action<List<Q3Session.AuxInfo>, byte> legs = (list, type) =>
            {
                foreach (var a in list) { take(type, a.Index); foreach (var leg in a.Legs) take(Q3Session.TypeBusRight, leg); }
            };
            Func<Q3Session.AuxInfo[], HashSet<int>> used = arr => new HashSet<int>(arr == null ? Enumerable.Empty<int>() : arr.Where(a => a != null).Select(a => a.Index));
            var auxUsed = used(auxOf); var grpUsed = used(gslot);
            if (o.AutoAuxOuts) legs(s.AuxOrder().Where(a => auxUsed.Contains(a.Index)).ToList(), Q3Session.TypeAux);
            if (o.AutoGroupOuts) legs(s.GroupOrder().Where(a => grpUsed.Contains(a.Index)).ToList(), Q3Session.TypeGroup);
            if (o.AutoMatrixOuts && matrix != null)
                for (int j = 0; j < s.Count(Q3Session.TypeMatrixOut) && j < matrix.Outputs.Count; j++)
                    if (matrix.Outputs[j].Sends.Count > 0 || matrix.Outputs[j].Name.Trim().Length > 0) take(Q3Session.TypeMatrixOut, j);
            log.Add("Auto-route: " + n + " outputs patched" + (free.Count == 0 ? " (no free outputs left)" : ""));
        }

        /// <summary>0 = hard left, 1 = hard right, 0.5 = centre, from a trailing L/R/Left/Right in the channel name.</summary>
        public static double SidePan(string name)
        {
            var n = (name ?? "").Trim().ToLowerInvariant();
            if (Regex.IsMatch(n, @"(\b|\d)(l|left)$")) return 0;
            if (Regex.IsMatch(n, @"(\b|\d)(r|right)$")) return 1;
            return 0.5;
        }

        static double Clamp(double v, double lo, double hi) { return double.IsNaN(v) ? lo : Math.Max(lo, Math.Min(hi, v)); }
    }
}
