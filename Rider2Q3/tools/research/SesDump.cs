using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

// sesdump <file> [blocks|params|find <float>|diff <file2>]
class SesDump
{
    class Entry { public int Off; public ushort Id; public ushort Idx; public float V; }
    class Block { public int Off; public uint Section; public string Name; public byte[] Hdr; public List<Entry> E = new List<Entry>(); public int End; }

    static List<Block> Parse(byte[] b)
    {
        var res = new List<Block>();
        for (int i = 0; i + 62 < b.Length; i++)
        {
            if (b[i] != 0xDA || b[i + 1] != 0 || b[i + 2] != 0x3A || b[i + 3] != 0) continue;
            int p = i + 4;
            var blk = new Block { Off = i, Section = BitConverter.ToUInt32(b, p) };
            int nl = b[p + 4];
            if (nl > 31) continue;
            blk.Name = Encoding.ASCII.GetString(b, p + 5, nl);
            blk.Hdr = b.Skip(p).Take(58).ToArray();
            uint count = BitConverter.ToUInt32(b, p + 44);
            int q = p + 58;
            bool ok = true;
            for (int k = 0; k < count; k++)
            {
                if (q + 8 > b.Length) { ok = false; break; }
                blk.E.Add(new Entry { Off = q, Id = BitConverter.ToUInt16(b, q), Idx = BitConverter.ToUInt16(b, q + 2), V = BitConverter.ToSingle(b, q + 4) });
                q += 8;
            }
            if (!ok) continue;
            blk.End = q;
            res.Add(blk);
            i = q - 1;
        }
        return res;
    }

    class Seg { public int Start, End; public string Kind; public string Key; }

    // Split file into object segments (D5 header .. trailer+flag) and gaps.
    static List<Seg> Segs(byte[] b)
    {
        var blocks = Parse(b);
        foreach (var bl in blocks) for (int k = 0; k < 8; k++) b[bl.Off + 4 + 36 + k] = 0;   // mask timestamps
        var segs = new List<Seg>();
        int pos = 0; int objStart = -1;
        int bi = 0;
        for (int i = 0; i + 41 < b.Length; i++)
        {
            if (bi < blocks.Count && blocks[bi].Off == i)
            {
                if (objStart < 0) objStart = i - 9;
                i = blocks[bi].End + 8 - 1; bi++; continue;
            }
            if (objStart >= 0 && b[i] == 0x27 && b[i + 1] == 0 && b[i + 4] < 32)
            {
                int end = i + 4 + 32 + 4 + 1;
                if (objStart > pos) segs.Add(new Seg { Start = pos, End = objStart, Kind = "gap", Key = "gap" });
                string nm = Encoding.ASCII.GetString(b, i + 5, b[i + 4]);
                segs.Add(new Seg { Start = objStart, End = end, Kind = "obj", Key = string.Format("obj {0:X2}.{1}", b[i + 3], b[i + 2]) + " " + nm });
                pos = end; objStart = -1; i = end - 1;
            }
        }
        segs.Add(new Seg { Start = pos, End = b.Length, Kind = "gap", Key = "gap" });
        return segs;
    }

    // resyncing byte diff of two regions
    static void RDiff(byte[] x, int xs, int xl, byte[] y, int ys, int yl)
    {
        int i = 0, j = 0, shown = 0;
        while (i < xl && j < yl && shown < 60)
        {
            if (x[xs + i] == y[ys + j]) { i++; j++; continue; }
            // find resync: smallest d = di+dj such that 24 bytes match
            int bi = -1, bj = -1;
            for (int d = 1; d < 8000 && bi < 0; d++)
                for (int di = 0; di <= d; di++)
                {
                    int dj = d - di;
                    if (i + di + 24 > xl || j + dj + 24 > yl) continue;
                    bool ok = true;
                    for (int k = 0; k < 24; k++) if (x[xs + i + di + k] != y[ys + j + dj + k]) { ok = false; break; }
                    if (ok) { bi = di; bj = dj; break; }
                }
            if (bi < 0) { Console.WriteLine("no resync at A+{0} B+{1}", i, j); return; }
            Console.WriteLine("A+{0} (@{1}) -{2}  B+{3} (@{4}) +{5}", i, xs + i, bi, j, ys + j, bj);
            int c = Math.Max(0, Math.Min(8, i));
            Console.WriteLine("   ctx: " + BitConverter.ToString(x, xs + i - c, c));
            if (bi > 0) Console.WriteLine("   A: " + BitConverter.ToString(x, xs + i, Math.Min(bi, 160)));
            if (bj > 0) Console.WriteLine("   B: " + BitConverter.ToString(y, ys + j, Math.Min(bj, 160)));
            i += bi; j += bj; shown++;
        }
    }

    static void Main(string[] a)
    {
        if (a.Length > 1 && a[1] == "growth")
        {
            // growth A B newIdx : per object/block, entries in B not in A (by id.index) and position
            var x = File.ReadAllBytes(a[0]); var y = File.ReadAllBytes(a[2]);
            var bx = Parse(x); var by = Parse(y);
            Func<List<Block>, byte[], Dictionary<string, Block>> key = (bl, d) =>
            {
                var m = new Dictionary<string, Block>();
                // object key = following trailer name; use block name + section + occurrence
                var occ = new Dictionary<string, int>();
                foreach (var k in bl)
                {
                    string kk = k.Name + "/" + k.Section; int n; occ.TryGetValue(kk, out n); occ[kk] = n + 1;
                    m[kk + "#" + n] = k;
                }
                return m;
            };
            var mx = key(bx, x); var my = key(by, y);
            var summary = new Dictionary<string, int>();
            foreach (var kv in my)
            {
                Block old;
                if (!mx.TryGetValue(kv.Key, out old)) { Console.WriteLine("NEWBLOCK " + kv.Key + " n=" + kv.Value.E.Count); continue; }
                if (old.E.Count == kv.Value.E.Count) continue;
                var have = new HashSet<string>(old.E.Select(e => e.Id.ToString("X4") + "." + e.Idx));
                var added = kv.Value.E.Select((e, i) => new { e, i }).Where(t => !have.Contains(t.e.Id.ToString("X4") + "." + t.e.Idx)).ToList();
                string sig = "sec " + kv.Value.Section + " +" + (kv.Value.E.Count - old.E.Count) + " ids " + string.Join(",", added.Select(t => t.e.Id.ToString("X4") + "." + t.e.Idx + "=" + t.e.V + "@" + t.i));
                int c; summary.TryGetValue(sig, out c); summary[sig] = c + 1;
                if (c == 0) Console.WriteLine(kv.Key + ": " + sig);
            }
            foreach (var kv in summary) Console.WriteLine("x{0}  {1}", kv.Value, kv.Key.Length > 140 ? kv.Key.Substring(0, 140) : kv.Key);
            return;
        }
        if (a.Length > 1 && a[1] == "hex")
        {
            var x = File.ReadAllBytes(a[0]);
            int st = int.Parse(a[2]), en = int.Parse(a[3]), w = a.Length > 4 ? int.Parse(a[4]) : 40;
            for (int o = st; o < en; o += w)
            {
                int l = Math.Min(w, en - o); string t = "";
                for (int k = 0; k < l; k++) { byte c = x[o + k]; t += (c >= 32 && c < 127) ? (char)c : '.'; }
                Console.WriteLine("{0,5} {1}  {2}", o - st, BitConverter.ToString(x, o, l), t);
            }
            return;
        }
        if (a.Length > 1 && a[1] == "tlv")
        {
            // walk [u16 type][u16 len][payload] from offset, print, stop when implausible
            var x = File.ReadAllBytes(a[0]);
            int p = int.Parse(a[2]); int max = a.Length > 3 ? int.Parse(a[3]) : 200;
            for (int n = 0; n < max && p + 4 <= x.Length; n++)
            {
                int t = BitConverter.ToUInt16(x, p), l = BitConverter.ToUInt16(x, p + 2);
                string s = BitConverter.ToString(x, p + 4, Math.Min(l, 48));
                string nm = "";
                for (int k = 0; k < Math.Min(l, 40); k++) { byte c = x[p + 4 + k]; nm += (c >= 32 && c < 127) ? (char)c : '.'; }
                Console.WriteLine("{0,7} t {1:X4} len {2,5}  {3}  |{4}", p, t, l, s, nm);
                p += 4 + l;
            }
            Console.WriteLine("end at " + p);
            return;
        }
        if (a.Length > 1 && a[1] == "rdiff")
        {
            var x = File.ReadAllBytes(a[0]); var y = File.ReadAllBytes(a[2]);
            RDiff(x, int.Parse(a[3]), int.Parse(a[4]), y, int.Parse(a[5]), int.Parse(a[6]));
            return;
        }
        if (a.Length > 1 && a[1] == "segs")
        {
            var x = File.ReadAllBytes(a[0]);
            var sx = Segs(x);
            if (a.Length > 2)
            {
                var y = File.ReadAllBytes(a[2]);
                var sy = Segs(y);
                Console.WriteLine("segments {0} vs {1}", sx.Count, sy.Count);
                // align by sequence: walk both, report differences in kind/len/content
                int i = 0, j = 0;
                while (i < sx.Count || j < sy.Count)
                {
                    var p = i < sx.Count ? sx[i] : null; var q = j < sy.Count ? sy[j] : null;
                    if (p != null && q != null && p.Key.Split(' ')[0] == q.Key.Split(' ')[0] && (p.Kind == "gap" || p.Key.Substring(0, 9) == q.Key.Substring(0, 9)))
                    {
                        int lp = p.End - p.Start, lq = q.End - q.Start;
                        bool same = lp == lq;
                        if (same) for (int k = 0; k < lp; k++) if (x[p.Start + k] != y[q.Start + k]) { same = false; break; }
                        if (!same) Console.WriteLine("DIFF {0,-28} A@{1} len {2}   B@{3} len {4}", p.Key, p.Start, lp, q.Start, lq);
                        i++; j++;
                    }
                    else if (q != null && (p == null || sy.Skip(j).Take(80).Any(s => s.Key == p.Key)))
                    { Console.WriteLine("ONLY B {0,-26} B@{1} len {2}", q.Key, q.Start, q.End - q.Start); j++; }
                    else { Console.WriteLine("ONLY A {0,-26} A@{1} len {2}", p.Key, p.Start, p.End - p.Start); i++; }
                }
                return;
            }
            foreach (var s in sx) Console.WriteLine("{0,7} {1,7} {2}", s.Start, s.End - s.Start, s.Key);
            return;
        }
        var b = File.ReadAllBytes(a[0]);
        var blocks = Parse(b);
        string mode = a.Length > 1 ? a[1] : "blocks";
        if (mode == "blocks")
        {
            foreach (var k in blocks)
            {
                Console.WriteLine("{0,7} sec {1,3} n {2,3} name {3,-12} end {4,7} next {5} hdr+48 {6}", k.Off, k.Section, k.E.Count, k.Name, k.End,
                    BitConverter.ToString(b, k.End, Math.Min(16, b.Length - k.End)), BitConverter.ToString(k.Hdr, 48, 10));
            }
            Console.WriteLine("blocks: " + blocks.Count);
        }
        else if (mode == "params")
        {
            foreach (var k in blocks)
            {
                Console.Write("{0,7} sec {1,3} {2,-10}:", k.Off, k.Section, k.Name);
                foreach (var e in k.E) Console.Write(" {0:X4}.{1}={2}", e.Id, e.Idx, e.V.ToString("0.###"));
                Console.WriteLine();
            }
        }
        else if (mode == "find")
        {
            float v = float.Parse(a[2], System.Globalization.CultureInfo.InvariantCulture);
            foreach (var k in blocks) foreach (var e in k.E) if (Math.Abs(e.V - v) < 1e-4)
                Console.WriteLine("{0,7} block@{1} sec {2} {3}: id {4:X4}.{5} = {6}", e.Off, k.Off, k.Section, k.Name, e.Id, e.Idx, e.V);
        }
        else if (mode == "diff")
        {
            var b2 = File.ReadAllBytes(a[2]);
            var o2 = Parse(b2);
            var map = new Dictionary<string, float>();
            foreach (var k in blocks) for (int j = 0; j < k.E.Count; j++) map[k.Section + "/" + blocks.IndexOf(k) + "/" + k.E[j].Id.ToString("X4") + "." + k.E[j].Idx] = k.E[j].V;
            for (int bi = 0; bi < o2.Count; bi++)
            {
                var k = o2[bi];
                foreach (var e in k.E)
                {
                    float old;
                    string key = k.Section + "/" + bi + "/" + e.Id.ToString("X4") + "." + e.Idx;
                    if (!map.TryGetValue(key, out old)) Console.WriteLine("NEW  blk#{0} sec {1} {2} {3:X4}.{4} = {5}", bi, k.Section, k.Name, e.Id, e.Idx, e.V);
                    else if (old != e.V) Console.WriteLine("CHG  blk#{0} sec {1} {2,-8} {3:X4}.{4}: {5} -> {6}", bi, k.Section, k.Name, e.Id, e.Idx, old, e.V);
                }
            }
            Console.WriteLine("blocks {0} vs {1}", blocks.Count, o2.Count);
        }
    }
}
