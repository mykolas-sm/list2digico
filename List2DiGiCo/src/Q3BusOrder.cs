using System;
using System.Collections.Generic;
using System.Linq;

namespace List2DiGiCo
{
    /// <summary>Bus display order (verified 2026-11-30 against Quantum3 Session Structure "aux order", file o_ax_st.ses; see docs/Q3_SES_FORMAT.md
    /// "Aux display order"). Quantum3 allows any order of mono and stereo auxes. Reordering changes only:
    /// the order of the bus name records (and of their R records), the order of every bus-keyed entry run (sends, section 33),
    /// then the numbers, default names, slots and banks, which <see cref="FinalizeBuses"/> derives from the record order.
    /// Internal indexes, objects and parameter values stay as they are.</summary>
    public partial class Q3Session
    {
        /// <summary>Puts the auxes in this display order: internal aux indexes, every aux exactly once.</summary>
        public void SetAuxDisplayOrder(IList<int> order) { SetBusDisplayOrder(AuxKind, order); }

        void SetBusDisplayOrder(BusKind k, IList<int> order)
        {
            var cur = BusOrder(k);
            if (order == null || order.Count != cur.Count || order.Distinct().Count() != order.Count || cur.Any(a => !order.Contains(a.Index)))
                throw new ArgumentException("The new order must list every " + k.Prefix + " bus once.", "order");
            if (cur.Select(a => a.Index).SequenceEqual(order)) return;
            var rank = new Dictionary<int, int>();
            for (int i = 0; i < order.Count; i++) rank[order[i]] = i;

            // 1. main name records: same slots in the list, new contents
            var recs = Records(k.Type).ToList();
            var body = recs.ToDictionary(r => (int)Data[r + 4], r => Slice(r, RecSize));
            for (int n = 0; n < recs.Count; n++) Buffer.BlockCopy(body[order[n]], 0, Data, recs[n], RecSize);

            // 2. this kind's R / leg records, in the order of their mains (legs keep their own order)
            var legPos = new Dictionary<int, Tuple<int, int>>();   // leg idx -> (rank of main, leg number)
            foreach (var a in cur) for (int j = 0; j < a.Legs.Count; j++) legPos[a.Legs[j]] = Tuple.Create(rank[a.Index], j);
            var rRecs = Records(TypeBusRight).Where(r => legPos.ContainsKey(Data[r + 4]) && Data[r + 55] == k.Type).ToList();
            var rSorted = rRecs.Select(r => new { Key = legPos[Data[r + 4]], Bytes = Slice(r, RecSize) })
                               .OrderBy(x => x.Key.Item1).ThenBy(x => x.Key.Item2).Select(x => x.Bytes).ToList();
            for (int n = 0; n < rRecs.Count; n++) Buffer.BlockCopy(rSorted[n], 0, Data, rRecs[n], RecSize);

            // 3. keyed entries: each contiguous run is regrouped by the new rank (a bus's own entries keep their order)
            foreach (var o in Objects)
                foreach (var b in o.Blocks)
                {
                    var run = new List<Entry>();
                    Action flush = () =>
                    {
                        if (run.Count > 1)
                        {
                            var sorted = run.Select((e, i) => new { e, i }).OrderBy(x => rank.ContainsKey(x.e.Index) ? rank[x.e.Index] : int.MaxValue).ThenBy(x => x.i)
                                            .Select(x => Slice(x.e.Offset, 8)).ToList();
                            for (int i = 0; i < run.Count; i++) Buffer.BlockCopy(sorted[i], 0, Data, run[0].Offset + 8 * i, 8);
                        }
                        run.Clear();
                    };
                    foreach (var e in b.Entries)
                    {
                        bool keyed = k.Keyed(b.Section, e.Id);
                        if (!keyed || (run.Count > 0 && e.Offset != run[run.Count - 1].Offset + 8)) flush();
                        if (keyed) run.Add(e);
                    }
                    flush();
                }
            Reparse();
            FinalizeBuses(k);
        }

        const int RecSize = 125;

        byte[] Slice(int at, int len)
        {
            var r = new byte[len];
            Buffer.BlockCopy(Data, at, r, 0, len);
            return r;
        }
    }
}
