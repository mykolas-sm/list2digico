using System;
using System.Collections.Generic;
using System.Linq;

namespace List2DiGiCo
{
    /// <summary>Session Structure "initial state" keys, as Quantum3 applies them on Restructure
    /// (oracle diffs 2026-11-30, docs/Q3_SES_FORMAT.md "What the Session Structure options do to the file").
    /// Each clear only writes factory values, so running it twice gives the same file.</summary>
    public partial class Q3Session
    {
        static readonly float[] EqBandFreq = { 6300f, 1600f, 300f, 100f };   // band 1..4 factory frequencies (Hz)

        /// <summary>Sets every existing entry of one parameter (all sub-indexes, or one) in one object.</summary>
        int SetAll(Obj o, uint section, ushort id, float value, int sub = -1)
        {
            int n = 0;
            foreach (var b in o.Blocks)
                if (b.Section == section)
                    foreach (var e in b.Entries)
                        if (e.Id == id && (sub < 0 || e.Index == sub)) { SetEntry(e, value); n++; }
            return n;
        }

        void ClearName(Obj o)
        {
            SetName(o.Type, o.Index, "");
            foreach (var b in o.Blocks)
                foreach (var e in b.Entries)
                    if ((e.Id & 0xFF) == 0xFF && (e.Id >> 8) == b.Section) SetEntry(e, 0f);
        }

        /// <summary>input channels "clear all": name, patch, fader, pan, EQ, HPF and every aux send back to factory.</summary>
        public void ClearInputChannels()
        {
            foreach (var o in Objects.Where(x => x.Type == TypeInput && x.Blocks.Count > 0).ToList())
            {
                ClearName(o);
                SetAll(o, 1, SourceId, 0f, 0);
                SetAll(o, 12, 0x0C21, -150f);
                SetAll(o, 13, 0x0D23, 0f);
                SetAll(o, 4, 0x0402, 0f);
                for (int k = 0; k < EqBandFreq.Length; k++) SetAll(o, 4, 0x0405, EqBandFreq[k], k);
                SetAll(o, 4, 0x0406, 0.71f);
                SetAll(o, 4, 0x0407, 0f);
                SetAll(o, 7, 0x0703, 0f, 1);
                SetAll(o, 7, 0x0705, 16f, 1);
                SetAll(o, 2, 0x0201, -150f);
                SetAll(o, 2, 0x0202, 0f);
                SetAll(o, 2, 0x0203, 0f);
            }
        }

        /// <summary>input "auto-route": channel n is patched to rack input n (Quantum3's input order). Channels in skip (object indexes) are left alone.</summary>
        public int AutoPatchInputs(ICollection<int> skip)
        {
            var order = Patcher.InputOrder(Sockets(false));
            var objs = ChannelObjects();
            int n = 0;
            for (int c = 0; c < objs.Count && c < order.Count; c++)
                if ((skip == null || !skip.Contains(objs[c])) && PatchInput(objs[c], order[c])) n++;
            return n;
        }

        /// <summary>aux / group busses "clear all": output patches and bus claims removed; auxes also lose names and go to -inf.</summary>
        public void ClearBusses(byte type)
        {
            var refs = new HashSet<uint>();
            foreach (var a in type == TypeAux ? AuxOrder() : GroupOrder())
            {
                refs.Add(Ref(type, a.Index));
                foreach (var leg in a.Legs) refs.Add(Ref(TypeBusRight, leg));
                var main = Find(type, a.Index);
                if (main != null) SetAll(main, SecOutputs, ClaimId, 0f);
                foreach (var leg in a.Legs) { var lo = Find(TypeBusRight, leg); if (lo != null) SetAll(lo, SecOutputs, ClaimId, 0f); }
                if (type != TypeAux || main == null) continue;
                ClearName(main);
                foreach (var leg in a.Legs) { var lo = Find(TypeBusRight, leg); if (lo != null) ClearName(lo); }
                SetAll(main, 12, 0x0C21, -150f);
            }
            foreach (var s in Sockets(true))
            {
                var v = GetRaw(s.Type, s.Index, SecSocketOut, OutSourceId, 0);
                if (v.HasValue && refs.Contains(v.Value)) SetRaw(s.Type, s.Index, SecSocketOut, OutSourceId, 0, 0);
            }
        }

        /// <summary>Matrix "clear": every matrix input's source none, every send off (-150), output claims removed, and the matrix
        /// output names back to "Matrix n" with the user-named flag off, as the built-in (DEFAULT ALL) template has them.</summary>
        public void ClearMatrix()
        {
            int ins = Count(TypeMatrixIn), outs = Count(TypeMatrixOut);
            for (int k = 0; k < ins; k++)
            {
                SetMatrixSource(k, 0, 0, 0);
                for (int j = 0; j < outs; j++) SetMatrixSend(k, j, null);
            }
            for (int j = 0; j < outs; j++)
            {
                var o = Find(TypeMatrixOut, j);
                if (o == null) continue;
                SetName(TypeMatrixOut, j, "Matrix " + (j + 1));
                foreach (var b in o.Blocks)
                    foreach (var e in b.Entries)
                        if ((e.Id & 0xFF) == 0xFF && (e.Id >> 8) == b.Section) SetEntry(e, 0f);
                SetAll(o, SecOutputs, ClaimId, 0f);
            }
        }

        /// <summary>"SD Rack Default" (preamp part): every mic / line input socket to 0 dB and 48V off (matches Quantum3 exactly).
        /// Not written: Quantum3 also sets MADI 1181 to 0, adds parameter blocks for MADI 57+, and rebuilds the rack's default
        /// output patch. Our parser doesn't attach the MADI blocks to objects.</summary>
        public void ResetRackPreamps()
        {
            foreach (var s in Sockets(false))
            {
                var o = Find(s.Type, s.Index);
                if (o == null) continue;
                SetAll(o, SecSocketIn, GainId, 0f);
                SetAll(o, SecSocketIn, PhantomId, 0f);
            }
        }
    }
}
