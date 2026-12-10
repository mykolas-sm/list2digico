using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace List2DiGiCo
{
    /// <summary>A piece of text placed on a PDF page (PDF units, origin bottom-left).</summary>
    public class PdfRun
    {
        public int Page;
        public double X, Y, Width, Size;
        public string Text;
        /// <summary>Reading direction in quarter turns counter-clockwise (0 = normal, 1 = text running up a landscape page).</summary>
        public int Dir;
        public override string ToString() { return string.Format(CultureInfo.InvariantCulture, "p{0} {1:0.0},{2:0.0} w{3:0.0} '{4}'", Page, X, Y, Width, Text); }
    }

    /// <summary>A vertical rule drawn on a PDF page (table column line or cell edge).</summary>
    public class PdfSeg { public int Page; public double X, Y0, Y1; }

    /// <summary>A whole PDF for the column picker: text runs, vertical rules, and each page's box {x0, y0, x1, y1} (index = page - 1).</summary>
    public class PdfDoc
    {
        public List<PdfRun> Runs = new List<PdfRun>();
        public List<PdfSeg> Rules = new List<PdfSeg>();
        public List<double[]> Pages = new List<double[]>();
    }

    /// <summary>Minimal text-layer reader for table-like PDFs (exports from Excel, Sheets, Word, browsers).
    /// Handles uncompressed and Flate streams, object streams, simple and Type0 fonts with ToUnicode. No OCR: scanned PDFs have no text.</summary>
    public static class PdfText
    {
        class Obj { public string Dict = ""; public byte[] Stream; }

        class Font
        {
            public bool TwoByte;
            public Dictionary<int, string> Map = new Dictionary<int, string>();
            public Dictionary<int, double> Widths = new Dictionary<int, double>();
            public double DefaultWidth = 500;
        }

        // ------------------------------------------------------------ public

        public static List<PdfRun> ReadRuns(string path)
        {
            CheckEncrypted(path);
            return Guard(path, () => ReadRunsRaw(path));
        }

        /// <summary>Checked outside Guard so the message isn't replaced by the generic "damaged" one.</summary>
        static void CheckEncrypted(string path)
        {
            if (Encrypted(TableReader.ReadShared(path)))
                throw new InvalidDataException(Path.GetFileName(path) + " is a protected (encrypted) PDF, so its text can't be read. Open it in a PDF viewer and print it to a new PDF (Microsoft Print to PDF), or export the list from Excel / Sheets.");
        }

        /// <summary>The trailer (or xref stream) names an /Encrypt dictionary: strings and streams are encrypted, even with an empty password.</summary>
        static bool Encrypted(byte[] data)
        {
            var s = Encoding.GetEncoding(28591).GetString(data);
            return Regex.IsMatch(s, @"/Encrypt\s*(\d+\s+\d+\s+R|<<)");
        }

        static List<PdfRun> ReadRunsRaw(string path)
        {
            var data = TableReader.ReadShared(path);
            var objs = ParseObjects(data);
            var runs = new List<PdfRun>();
            int page = 0;
            foreach (var p in Pages(objs))
            {
                page++;
                var res = Resolve(objs, Get(objs, p, "Resources"), p, true);
                var fonts = new Dictionary<string, Font>();
                var fontDict = Resolve(objs, GetIn(res, "Font"), null, false);
                foreach (Match m in Regex.Matches(fontDict ?? "", @"/([^\s/<>\[\]()]+)\s+(\d+)\s+\d+\s+R"))
                    fonts[m.Groups[1].Value] = LoadFont(objs, int.Parse(m.Groups[2].Value));
                var content = new MemoryStream();
                foreach (var id in Refs(Get(objs, p, "Contents")))
                {
                    Obj o;
                    if (objs.TryGetValue(id, out o) && o.Stream != null) { content.Write(o.Stream, 0, o.Stream.Length); content.WriteByte(10); }
                }
                int from = runs.Count, segFrom = _segs != null ? _segs.Count : 0;
                RunContent(content.ToArray(), fonts, page, runs, objs, res, 0);
                Upright(runs, from, segFrom);
            }
            return runs;
        }

        /// <summary>A page whose text mostly runs sideways or upside down (a landscape list drawn on a portrait page and turned with /Rotate):
        /// its runs are turned upright so rows and columns read as on screen. Its vertical rules were horizontal on the page: dropped.</summary>
        static void Upright(List<PdfRun> runs, int from, int segFrom)
        {
            var page = runs.Skip(from).ToList();
            if (page.Count == 0) return;
            int dir = page.GroupBy(r => r.Dir).OrderByDescending(g => g.Count()).First().Key;
            if (dir == 0 || page.Count(r => r.Dir == dir) * 2 < page.Count) return;
            double kx = page.Max(r => r.X) + 1, ky = page.Max(r => r.Y) + 1;
            foreach (var r in page)
            {
                double x = r.X, y = r.Y;
                if (dir == 1) { r.X = y; r.Y = kx - x; }
                else if (dir == 3) { r.X = ky - y; r.Y = x; }
                else { r.X = kx - x; r.Y = ky - y; }
                r.Dir = 0;
            }
            if (_segs != null && _segs.Count > segFrom) _segs.RemoveRange(segFrom, _segs.Count - segFrom);
        }

        /// <summary>Rebuilds table rows from the text layer: lines by Y, cells by gaps, columns by shared left edges.</summary>
        public static List<string[]> ReadTable(string path)
        {
            return ToRows(ReadRuns(path));
        }

        public static List<string[]> ToRows(List<PdfRun> runs)
        {
            var rows = new List<string[]>();
            foreach (var pg in runs.GroupBy(r => r.Page).OrderBy(g => g.Key))
            {
                // lines: runs whose baselines are within ~40% of the font size
                var lines = new List<List<PdfRun>>();
                foreach (var r in pg.Where(r => r.Text.Trim().Length > 0).OrderByDescending(r => r.Y).ThenBy(r => r.X))
                {
                    var line = lines.LastOrDefault();
                    if (line != null && Math.Abs(line[0].Y - r.Y) <= Math.Max(2, 0.4 * Math.Max(r.Size, line[0].Size))) line.Add(r);
                    else lines.Add(new List<PdfRun> { r });
                }
                // cells: merge runs on a line when the gap is smaller than ~one space
                var cellLines = new List<List<PdfRun>>();
                foreach (var line in lines)
                {
                    var cells = new List<PdfRun>();
                    foreach (var r in line.OrderBy(x => x.X))
                    {
                        var c = cells.LastOrDefault();
                        double gap = c == null ? 1e9 : r.X - (c.X + c.Width);
                        if (c != null && gap < Math.Max(1.5, 0.45 * r.Size))
                        {
                            c.Text += (gap > 0.12 * r.Size && !c.Text.EndsWith(" ") && !r.Text.StartsWith(" ") ? " " : "") + r.Text;
                            c.Width = Math.Max(c.Width, r.X + r.Width - c.X);
                        }
                        else cells.Add(new PdfRun { Page = r.Page, X = r.X, Y = r.Y, Width = r.Width, Size = r.Size, Text = r.Text });
                    }
                    cellLines.Add(cells);
                }
                if (Debug != null) foreach (var l in cellLines) Debug.Add(string.Join("  ", l.Select(c => string.Format(CultureInfo.InvariantCulture, "[{0:0}-{1:0} {2}]", c.X, c.X + c.Width, c.Text))));
                // Blocks: a run of lines whose vertical gap stays below ~2.5 line heights. Each block (one table) gets its own columns,
                // so an input list and an output list on the same page do not share column bands.
                var block = new List<List<PdfRun>>();
                for (int k = 0; k <= cellLines.Count; k++)
                {
                    bool brk = k == cellLines.Count || block.Count > 0 && block[block.Count - 1][0].Y - cellLines[k][0].Y > 2.5 * Math.Max(8, cellLines[k][0].Size) + 6;
                    if (brk && block.Count > 0) { rows.AddRange(Grid(block)); rows.Add(new string[0]); block.Clear(); }
                    if (k < cellLines.Count) block.Add(cellLines[k]);
                }
            }
            return rows;
        }

        public static List<string> Debug;

        /// <summary>Columns = x ranges covered by cells of multi-cell lines (centred text and right-aligned numbers still share a band);
        /// a cell goes to the band its centre falls in.</summary>
        static List<string[]> Grid(List<List<PdfRun>> lines)
        {
            var spans = lines.Where(l => l.Count >= 2).SelectMany(l => l).Select(c => new[] { c.X, c.X + c.Width }).OrderBy(s => s[0]).ToList();
            if (spans.Count == 0) spans = lines.SelectMany(l => l).Select(c => new[] { c.X, c.X + c.Width }).OrderBy(s => s[0]).ToList();
            var bands = new List<double[]>();
            foreach (var s in spans)
            {
                var b = bands.LastOrDefault();
                if (b != null && s[0] <= b[1] + 2) b[1] = Math.Max(b[1], s[1]);
                else bands.Add(new[] { s[0], s[1] });
            }
            // A header sitting left of right-aligned numbers ("CH" over " 1") makes two bands that never share a line: merge such neighbours.
            Func<double[], List<PdfRun>, bool> hit = (b, l) => l.Any(c => c.X + c.Width / 2 >= b[0] - 1 && c.X + c.Width / 2 <= b[1] + 1);
            for (int i = 0; i + 1 < bands.Count;)
            {
                if (!lines.Any(l => hit(bands[i], l) && hit(bands[i + 1], l))) { bands[i][1] = bands[i + 1][1]; bands.RemoveAt(i + 1); }
                else i++;
            }
            var rows = new List<string[]>();
            foreach (var cells in lines)
            {
                var arr = Enumerable.Repeat("", bands.Count).ToArray();
                foreach (var c in cells)
                {
                    double mid = c.X + c.Width / 2;
                    int col = 0; double best = 1e9;
                    for (int i = 0; i < bands.Count; i++)
                    {
                        double d = mid < bands[i][0] ? bands[i][0] - mid : mid > bands[i][1] ? mid - bands[i][1] : 0;
                        if (d < best) { best = d; col = i; }
                    }
                    arr[col] = (arr[col] + " " + c.Text.Trim()).Trim();
                }
                rows.Add(arr);
            }
            // A cell's text wrapped onto a second line ("Acoustic" / "Guitar Left") comes out as a line holding that one cell, closer
            // to its row than rows are to each other: join it to the nearer row instead of making a channel of it.
            var pitchGaps = new List<double>();
            var multi = lines.Where(l => l.Count >= 2).ToList();
            for (int i = 1; i < multi.Count; i++) pitchGaps.Add(multi[i - 1][0].Y - multi[i][0].Y);
            if (pitchGaps.Count >= 2)
            {
                // lower quartile: a section label ("DRUMS") between rows makes some gaps double, wrapped rows make none smaller
                double pitch = pitchGaps.OrderBy(g => g).ElementAt(pitchGaps.Count / 4);
                var drop = new HashSet<int>();
                for (int i = 0; i < lines.Count; i++)
                {
                    if (lines[i].Count != 1 || Regex.IsMatch(lines[i][0].Text.Trim(), @"^\d")) continue;
                    int col = Array.FindIndex(rows[i], c => c.Length > 0);
                    if (col <= 0) continue;
                    double up = i > 0 && !drop.Contains(i - 1) && lines[i - 1].Count >= 2 ? lines[i - 1][lines[i - 1].Count - 1].Y - lines[i][0].Y : 1e9;
                    double down = i + 1 < lines.Count && lines[i + 1].Count >= 2 ? lines[i][0].Y - lines[i + 1][0].Y : 1e9;
                    int to = up <= down ? i - 1 : i + 1;
                    if (Math.Min(up, down) >= 0.75 * pitch) continue;
                    // (an empty cell there: the row's number sits centred between the two lines of its name)
                    rows[to][col] = (up <= down ? rows[to][col] + " " + rows[i][col] : rows[i][col] + " " + rows[to][col]).Trim();
                    drop.Add(i);
                }
                rows = rows.Where((r, i) => !drop.Contains(i)).ToList();
            }
            return rows;
        }

        // ------------------------------------------------------------ objects

        static Dictionary<int, Obj> ParseObjects(byte[] data)
        {
            var objs = new Dictionary<int, Obj>();
            long left = 256L << 20;   // unpacked bytes for the whole file: a rider is a few pages, more is a zip bomb
            var text = Encoding.GetEncoding(28591).GetString(data);   // 1:1 byte <-> char
            foreach (Match m in Regex.Matches(text, @"(?<![0-9])(\d+)\s+(\d+)\s+obj\b"))
            {
                int id = int.Parse(m.Groups[1].Value);
                int start = m.Index + m.Length;
                int end = text.IndexOf("endobj", start, StringComparison.Ordinal);
                if (end < 0) end = text.Length;
                var body = text.Substring(start, end - start);
                var o = new Obj();
                var sm = Regex.Match(body, @"\bstream\r?\n");
                int si = sm.Success ? sm.Index : -1;
                if (si >= 0)
                {
                    o.Dict = body.Substring(0, si);
                    int ds = start + si + sm.Length;
                    int len = -1;
                    var lm = Regex.Match(o.Dict, @"/Length\s+(\d+)(\s+\d+\s+R)?");
                    if (lm.Success && !lm.Groups[2].Success) len = int.Parse(lm.Groups[1].Value);
                    int es = text.IndexOf("endstream", ds, StringComparison.Ordinal);
                    if (len < 0 || ds + len > data.Length) len = (es < 0 ? data.Length : es) - ds;
                    var raw = new byte[Math.Max(0, len)];
                    Array.Copy(data, ds, raw, 0, raw.Length);
                    // images are never read for text: skipping them keeps the budget for content and fonts
                    o.Stream = Regex.IsMatch(o.Dict, @"/Subtype\s*/Image") ? new byte[0] : Decode(o.Dict, raw, ref left);
                    if (es >= 0) end = Math.Max(end, es);
                }
                else o.Dict = body;
                objs[id] = o;   // later revisions win
            }
            // compressed object streams
            foreach (var os in objs.Values.Where(o => o.Stream != null && Regex.IsMatch(o.Dict, @"/Type\s*/ObjStm")).ToList())
            {
                try
                {
                    int n = int.Parse(Regex.Match(os.Dict, @"/N\s+(\d+)").Groups[1].Value);
                    int first = int.Parse(Regex.Match(os.Dict, @"/First\s+(\d+)").Groups[1].Value);
                    var s = Encoding.GetEncoding(28591).GetString(os.Stream);
                    var nums = Regex.Matches(s.Substring(0, first), @"\d+").Cast<Match>().Select(x => int.Parse(x.Value)).ToArray();
                    for (int i = 0; i < n && 2 * i + 1 < nums.Length; i++)
                    {
                        int a = first + nums[2 * i + 1], b = i + 1 < n && 2 * i + 3 < nums.Length ? first + nums[2 * i + 3] : s.Length;
                        if (!objs.ContainsKey(nums[2 * i]) && a <= s.Length) objs[nums[2 * i]] = new Obj { Dict = s.Substring(a, Math.Min(s.Length, b) - a) };
                    }
                }
                catch { }
            }
            return objs;
        }

        static byte[] Decode(string dict, byte[] raw, ref long left)
        {
            if (!dict.Contains("FlateDecode")) return raw;
            try
            {
                using (var ms = new MemoryStream(raw, 2, Math.Max(0, raw.Length - 2)))   // skip zlib header
                using (var z = new DeflateStream(ms, CompressionMode.Decompress))
                using (var outp = new MemoryStream())
                {
                    var buf = new byte[65536];
                    int n;
                    try { while (left > 0 && (n = z.Read(buf, 0, buf.Length)) > 0) { outp.Write(buf, 0, n); left -= n; } } catch (InvalidDataException) { }   // past the budget: keep what came so far
                    return outp.ToArray();
                }
            }
            catch { return new byte[0]; }
        }

        static IEnumerable<int> Refs(string s)
        {
            foreach (Match m in Regex.Matches(s ?? "", @"(\d+)\s+\d+\s+R")) yield return int.Parse(m.Groups[1].Value);
        }

        /// <summary>Value of /Key in an object's dictionary (raw text: a ref, a nested dict, an array or a scalar).</summary>
        static string Get(Dictionary<int, Obj> objs, int id, string key)
        {
            Obj o;
            return objs.TryGetValue(id, out o) ? GetIn(o.Dict, key) : null;
        }

        static string GetIn(string dict, string key)
        {
            if (dict == null) return null;
            var m = Regex.Match(dict, "/" + key + @"(?![A-Za-z0-9])\s*");
            if (!m.Success) return null;
            int i = m.Index + m.Length;
            if (i >= dict.Length) return null;
            if (dict[i] == '<' && i + 1 < dict.Length && dict[i + 1] == '<') return Balanced(dict, i, "<<", ">>");
            if (dict[i] == '[') return Balanced(dict, i, "[", "]");
            var r = Regex.Match(dict.Substring(i), @"^(\d+\s+\d+\s+R|[^\s/<>\[\]]+|/[^\s/<>\[\]]+)");
            return r.Success ? r.Value : null;
        }

        static string Balanced(string s, int i, string open, string close)
        {
            int depth = 0;
            for (int j = i; j < s.Length; j++)
            {
                if (string.CompareOrdinal(s, j, open, 0, open.Length) == 0) { depth++; j += open.Length - 1; }
                else if (string.CompareOrdinal(s, j, close, 0, close.Length) == 0) { depth--; j += close.Length - 1; if (depth == 0) return s.Substring(i, j + 1 - i); }
            }
            return s.Substring(i);
        }

        /// <summary>Follows "N 0 R" to the object's dictionary; walks /Parent for inherited page attributes.</summary>
        static string Resolve(Dictionary<int, Obj> objs, string v, int? pageForInherit, bool inherit)
        {
            if (v == null && inherit && pageForInherit.HasValue)
            {
                var parent = Refs(Get(objs, pageForInherit.Value, "Parent")).FirstOrDefault();
                for (int guard = 0; v == null && parent != 0 && guard < 32; guard++)
                {
                    v = Get(objs, parent, "Resources");
                    parent = Refs(Get(objs, parent, "Parent")).FirstOrDefault();
                }
            }
            for (int guard = 0; v != null && guard < 8; guard++)
            {
                var m = Regex.Match(v.Trim(), @"^(\d+)\s+\d+\s+R$");
                if (!m.Success) break;
                Obj o;
                v = objs.TryGetValue(int.Parse(m.Groups[1].Value), out o) ? o.Dict : null;
            }
            return v;
        }

        static List<int> Pages(Dictionary<int, Obj> objs)
        {
            var list = new List<int>();
            var root = objs.FirstOrDefault(kv => Regex.IsMatch(kv.Value.Dict, @"/Type\s*/Catalog")).Key;
            var pagesRef = root != 0 ? Refs(Get(objs, root, "Pages")).FirstOrDefault() : 0;
            if (pagesRef != 0) Walk(objs, pagesRef, list, 0, new HashSet<int>());
            if (list.Count == 0)
                list = objs.Where(kv => Regex.IsMatch(kv.Value.Dict, @"/Type\s*/Page(?![s])")).Select(kv => kv.Key).OrderBy(k => k).ToList();
            return list;
        }

        static void Walk(Dictionary<int, Obj> objs, int id, List<int> list, int depth, HashSet<int> seen)
        {
            Obj o;
            // each node once: a damaged page tree whose Kids point back at a node (twice) made the walk exponential and froze the import
            if (depth > 32 || !seen.Add(id) || !objs.TryGetValue(id, out o)) return;
            if (Regex.IsMatch(o.Dict, @"/Type\s*/Pages")) { foreach (var k in Refs(GetIn(o.Dict, "Kids"))) Walk(objs, k, list, depth + 1, seen); }
            else if (Regex.IsMatch(o.Dict, @"/Type\s*/Page")) list.Add(id);
        }

        // ------------------------------------------------------------ fonts

        static Font LoadFont(Dictionary<int, Obj> objs, int id)
        {
            var f = new Font();
            Obj o;
            if (!objs.TryGetValue(id, out o)) return f;
            f.TwoByte = Regex.IsMatch(o.Dict, @"/Subtype\s*/Type0") && Regex.IsMatch(o.Dict, @"Identity-[HV]");
            var tu = Refs(GetIn(o.Dict, "ToUnicode")).FirstOrDefault();
            Obj cmap;
            if (tu != 0 && objs.TryGetValue(tu, out cmap) && cmap.Stream != null) ParseCMap(Encoding.GetEncoding(28591).GetString(cmap.Stream), f.Map);

            if (f.TwoByte)
            {
                var desc = Resolve(objs, GetIn(o.Dict, "DescendantFonts"), null, false) ?? "";
                var dref = Refs(desc).FirstOrDefault();
                var dd = dref != 0 && objs.ContainsKey(dref) ? objs[dref].Dict : desc;
                var dw = Regex.Match(dd, @"/DW\s+([\d.]+)");
                if (dw.Success) f.DefaultWidth = Num(dw.Groups[1].Value);
                var w = Resolve(objs, GetIn(dd, "W"), null, false);
                if (w != null) ParseW(w, f.Widths);
            }
            else
            {
                int fc = 0;
                var fcm = Regex.Match(o.Dict, @"/FirstChar\s+(\d+)");
                if (fcm.Success) fc = int.Parse(fcm.Groups[1].Value);
                var w = Resolve(objs, GetIn(o.Dict, "Widths"), null, false);
                if (w != null)
                {
                    int i = 0;
                    foreach (Match m in Regex.Matches(w, @"-?[\d.]+")) f.Widths[fc + i++] = Num(m.Value);
                }
            }
            return f;
        }

        static void ParseW(string w, Dictionary<int, double> widths)
        {
            var toks = Regex.Matches(w.Trim().TrimStart('[').TrimEnd(']'), @"\[[^\]]*\]|-?[\d.]+").Cast<Match>().Select(m => m.Value).ToList();
            for (int i = 0; i + 1 < toks.Count;)
            {
                int c = (int)Num(toks[i]);
                if (toks[i + 1].StartsWith("["))
                {
                    int k = 0;
                    foreach (Match m in Regex.Matches(toks[i + 1], @"-?[\d.]+")) widths[c + k++] = Num(m.Value);
                    i += 2;
                }
                else if (i + 2 < toks.Count)
                {
                    int c2 = (int)Num(toks[i + 1]); double v = Num(toks[i + 2]);
                    for (int k = c; k <= c2 && k - c < 65536; k++) widths[k] = v;
                    i += 3;
                }
                else break;
            }
        }

        static void ParseCMap(string s, Dictionary<int, string> map)
        {
            foreach (Match blk in Regex.Matches(s, @"beginbfchar(.*?)endbfchar", RegexOptions.Singleline))
                foreach (Match m in Regex.Matches(blk.Groups[1].Value, @"<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]*)>"))
                    map[Hex(m.Groups[1].Value)] = Utf16(m.Groups[2].Value);
            foreach (Match blk in Regex.Matches(s, @"beginbfrange(.*?)endbfrange", RegexOptions.Singleline))
                foreach (Match m in Regex.Matches(blk.Groups[1].Value, @"<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>\s*(<[0-9A-Fa-f]*>|\[[^\]]*\])"))
                {
                    int a = Hex(m.Groups[1].Value), b = Hex(m.Groups[2].Value);
                    var dst = m.Groups[3].Value;
                    if (dst.StartsWith("["))
                    {
                        int k = 0;
                        foreach (Match d in Regex.Matches(dst, @"<([0-9A-Fa-f]*)>")) map[a + k++] = Utf16(d.Groups[1].Value);
                    }
                    else
                    {
                        var hex = dst.Trim('<', '>');
                        if (hex.Length == 0) continue;
                        long baseVal = Convert.ToInt64(hex.Length > 8 ? hex.Substring(hex.Length - 4) : hex, 16);
                        string prefix = hex.Length > 8 ? Utf16(hex.Substring(0, hex.Length - 4)) : "";
                        for (int c = a; c <= b && c - a < 65536; c++)
                        {
                            long u = baseVal + (c - a);
                            map[c] = prefix + (u <= 0xFFFF ? ((char)u).ToString() : u <= 0x10FFFF ? char.ConvertFromUtf32((int)u) : "?");
                        }
                    }
                }
        }

        /// <summary>One hex digit; anything else (a damaged file) counts as 0, as PDF readers do.</summary>
        static int HexDigit(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            if (c >= 'A' && c <= 'F') return c - 'A' + 10;
            return 0;
        }

        /// <summary>A CMap code: a damaged file can give more digits than fit an int, so only the last 7 count (always 0..0x0FFFFFFF).</summary>
        static int Hex(string hex)
        {
            int v = 0;
            foreach (char c in hex.Length > 7 ? hex.Substring(hex.Length - 7) : hex) v = v * 16 + HexDigit(c);
            return v;
        }

        static string Utf16(string hex)
        {
            var sb = new StringBuilder();
            for (int i = 0; i + 3 < hex.Length; i += 4) sb.Append((char)Hex(hex.Substring(i, 4)));
            if (hex.Length == 2) sb.Append((char)Hex(hex));
            return sb.ToString();
        }

        // ------------------------------------------------------------ content

        static void RunContent(byte[] content, Dictionary<string, Font> fonts, int page, List<PdfRun> runs, Dictionary<int, Obj> objs, string res, int depth, HashSet<int> forms = null)
        {
            var ops = new List<object>();
            double[] ctm = { 1, 0, 0, 1, 0, 0 }, tm = { 1, 0, 0, 1, 0, 0 }, tlm = { 1, 0, 0, 1, 0, 0 };
            var stack = new Stack<double[]>();
            Font font = new Font(); double size = 10, leading = 0, charSp = 0, wordSp = 0, hscale = 1, rise = 0;
            var path = new List<double[]>(); double[] cur = null, first = null;
            int i = 0;
            while (true)
            {
                var tok = Next(content, ref i);
                if (tok == null) break;
                var op = tok as string;
                if (op == null || op.Length == 0 || op[0] == '/' || !char.IsLetter(op[0]) && op != "'" && op != "\"") { ops.Add(tok); continue; }
                switch (op)
                {
                    case "q": stack.Push((double[])ctm.Clone()); break;
                    case "Q": if (stack.Count > 0) ctm = stack.Pop(); break;
                    case "cm": if (ops.Count >= 6) ctm = Mul(Nums(ops, 6), ctm); break;
                    case "BT": tm = new double[] { 1, 0, 0, 1, 0, 0 }; tlm = (double[])tm.Clone(); break;
                    case "Tf":
                        if (ops.Count >= 2)
                        {
                            size = N(ops[ops.Count - 1]);
                            var name = (ops[ops.Count - 2] as string ?? "").TrimStart('/');
                            if (!fonts.TryGetValue(name, out font)) font = new Font();
                        }
                        break;
                    case "TL": if (ops.Count >= 1) leading = N(ops[ops.Count - 1]); break;
                    case "Tc": if (ops.Count >= 1) charSp = N(ops[ops.Count - 1]); break;
                    case "Tw": if (ops.Count >= 1) wordSp = N(ops[ops.Count - 1]); break;
                    case "Tz": if (ops.Count >= 1) hscale = N(ops[ops.Count - 1]) / 100; break;
                    case "Ts": if (ops.Count >= 1) rise = N(ops[ops.Count - 1]); break;
                    case "Td":
                    case "TD":
                        if (ops.Count >= 2)
                        {
                            double tx = N(ops[ops.Count - 2]), ty = N(ops[ops.Count - 1]);
                            if (op == "TD") leading = -ty;
                            tlm = Mul(new[] { 1, 0, 0, 1, tx, ty }, tlm); tm = (double[])tlm.Clone();
                        }
                        break;
                    case "Tm": if (ops.Count >= 6) { tlm = Nums(ops, 6); tm = (double[])tlm.Clone(); } break;
                    case "T*": tlm = Mul(new[] { 1, 0, 0, 1, 0, -leading }, tlm); tm = (double[])tlm.Clone(); break;
                    case "Tj":
                    case "'":
                    case "\"":
                    case "TJ":
                        if (op == "'" || op == "\"") { tlm = Mul(new[] { 1, 0, 0, 1, 0, -leading }, tlm); tm = (double[])tlm.Clone(); }
                        var items = op == "TJ" && ops.Count > 0 && ops[ops.Count - 1] is List<object> ? (List<object>)ops[ops.Count - 1] : new List<object> { ops.Count > 0 ? ops[ops.Count - 1] : null };
                        var trm = Mul(tm, ctm);
                        double startX = trm[4], startY = trm[5], effSize = size * Math.Sqrt(trm[2] * trm[2] + trm[3] * trm[3]);
                        var sb = new StringBuilder();
                        double adv = 0;   // text-space advance
                        foreach (var it in items)
                        {
                            var bytes = it as byte[];
                            if (bytes != null)
                            {
                                int step = font.TwoByte ? 2 : 1;
                                for (int b = 0; b + step - 1 < bytes.Length; b += step)
                                {
                                    int code = step == 2 ? (bytes[b] << 8) | bytes[b + 1] : bytes[b];
                                    string u;
                                    if (!font.Map.TryGetValue(code, out u)) u = step == 1 ? ((char)code).ToString() : "";
                                    sb.Append(u);
                                    double w;
                                    if (!font.Widths.TryGetValue(code, out w)) w = font.Widths.Count > 0 ? font.DefaultWidth : 500;
                                    adv += (w / 1000 * size + charSp + (code == 32 && step == 1 ? wordSp : 0)) * hscale;
                                }
                            }
                            else if (it != null && !(it is string)) { adv -= N(it) / 1000 * size * hscale; if (N(it) < -200) sb.Append(' '); }
                        }
                        tm = Mul(new[] { 1, 0, 0, 1, adv, 0 }, tm);
                        var end = Mul(tm, ctm);
                        var text = sb.ToString().Replace(' ', ' ');
                        if (text.Length > 0)
                        {
                            int dir = Math.Abs(trm[0]) >= Math.Abs(trm[1]) ? (trm[0] >= 0 ? 0 : 2) : (trm[1] > 0 ? 1 : 3);
                            double dx = end[4] - startX, dy = end[5] - startY;
                            runs.Add(new PdfRun { Page = page, X = startX, Y = startY + rise, Width = Math.Sqrt(dx * dx + dy * dy), Size = Math.Max(1, effSize), Text = text, Dir = dir });
                        }
                        break;
                    case "Do":
                        // form XObjects can carry text too
                        if (depth < 4 && ops.Count > 0)
                        {
                            var xn = (ops[ops.Count - 1] as string ?? "").TrimStart('/');
                            var xo = Resolve(objs, GetIn(res, "XObject"), null, false);
                            var xm = Regex.Match(xo ?? "", "/" + Regex.Escape(xn) + @"\s+(\d+)\s+\d+\s+R");
                            Obj x;
                            int xid;
                            if (!xm.Success || !int.TryParse(xm.Groups[1].Value, out xid)) xid = -1;
                            // a form that (through others) draws itself: skipped, a damaged file did this many times over and the import never finished
                            if (forms == null) forms = new HashSet<int>();
                            if (xid >= 0 && !forms.Contains(xid) && objs.TryGetValue(xid, out x) && x.Stream != null && Regex.IsMatch(x.Dict, @"/Subtype\s*/Form"))
                            {
                                forms.Add(xid);
                                var xres = Resolve(objs, GetIn(x.Dict, "Resources"), null, false) ?? res;
                                var xfonts = new Dictionary<string, Font>(fonts);
                                foreach (Match m in Regex.Matches(Resolve(objs, GetIn(xres, "Font"), null, false) ?? "", @"/([^\s/<>\[\]()]+)\s+(\d+)\s+\d+\s+R"))
                                    xfonts[m.Groups[1].Value] = LoadFont(objs, int.Parse(m.Groups[2].Value));
                                var sub = new List<PdfRun>();
                                int segFrom = _segs != null ? _segs.Count : 0;
                                try { RunContent(x.Stream, xfonts, page, sub, objs, xres, depth + 1, forms); }
                                finally { forms.Remove(xid); }
                                var fm = Regex.Match(x.Dict, @"/Matrix\s*\[([^\]]*)\]");
                                var mat = Mul(fm.Success ? Regex.Matches(fm.Groups[1].Value, @"-?[\d.]+").Cast<Match>().Select(v => Num(v.Value)).ToArray() : new double[] { 1, 0, 0, 1, 0, 0 }, ctm);
                                foreach (var r in sub)
                                {
                                    double nx = r.X * mat[0] + r.Y * mat[2] + mat[4], ny = r.X * mat[1] + r.Y * mat[3] + mat[5];
                                    r.X = nx; r.Y = ny; runs.Add(r);
                                }
                                if (_segs != null)
                                    for (int k = segFrom; k < _segs.Count; k++)
                                    {
                                        var sg = _segs[k];
                                        double y0 = sg.X * mat[1] + sg.Y0 * mat[3] + mat[5], y1 = sg.X * mat[1] + sg.Y1 * mat[3] + mat[5];
                                        sg.X = sg.X * mat[0] + sg.Y0 * mat[2] + mat[4]; sg.Y0 = Math.Min(y0, y1); sg.Y1 = Math.Max(y0, y1);
                                    }
                            }
                        }
                        break;
                    // paths: only vertical rules are kept (table column lines and cell edges), as hints for column dividers
                    case "m": if (ops.Count >= 2) { cur = new[] { N(ops[ops.Count - 2]), N(ops[ops.Count - 1]) }; first = cur; } break;
                    case "l": if (ops.Count >= 2) { var to = new[] { N(ops[ops.Count - 2]), N(ops[ops.Count - 1]) }; if (cur != null) path.Add(new[] { cur[0], cur[1], to[0], to[1] }); cur = to; } break;
                    case "c": case "v": case "y": if (ops.Count >= 2) cur = new[] { N(ops[ops.Count - 2]), N(ops[ops.Count - 1]) }; break;
                    case "h": if (cur != null && first != null) path.Add(new[] { cur[0], cur[1], first[0], first[1] }); cur = first; break;
                    case "re":
                        if (ops.Count >= 4)
                        {
                            var q = Nums(ops, 4);
                            path.Add(new[] { q[0], q[1], q[0], q[1] + q[3] });
                            path.Add(new[] { q[0] + q[2], q[1], q[0] + q[2], q[1] + q[3] });
                        }
                        break;
                    case "S": case "s": case "f": case "F": case "f*": case "B": case "B*": case "b": case "b*":
                        if (_segs != null)
                            foreach (var sg in path)
                            {
                                double x0 = sg[0] * ctm[0] + sg[1] * ctm[2] + ctm[4], y0 = sg[0] * ctm[1] + sg[1] * ctm[3] + ctm[5];
                                double x1 = sg[2] * ctm[0] + sg[3] * ctm[2] + ctm[4], y1 = sg[2] * ctm[1] + sg[3] * ctm[3] + ctm[5];
                                if (Math.Abs(x1 - x0) < 1.5 && Math.Abs(y1 - y0) > 4) _segs.Add(new PdfSeg { Page = page, X = (x0 + x1) / 2, Y0 = Math.Min(y0, y1), Y1 = Math.Max(y0, y1) });
                            }
                        path.Clear(); cur = first = null;
                        break;
                    case "n": path.Clear(); cur = first = null; break;
                }
                ops.Clear();
            }
        }

        [ThreadStatic] static List<PdfSeg> _segs;

        /// <summary>Text, vertical rules and page sizes of every page: what the column picker draws.</summary>
        public static PdfDoc Read(string path) { CheckEncrypted(path); return Guard(path, () => ReadDoc(path)); }

        /// <summary>A damaged PDF throws whatever the parser trips on (bad hex, huge numbers, missing objects): reported as one readable message.</summary>
        static T Guard<T>(string path, Func<T> read)
        {
            try { return read(); }
            catch (Exception ex)
            {
                if (ex is IOException || ex is UnauthorizedAccessException || ex is OutOfMemoryException) throw;   // InvalidDataException is not an IOException: those (and Deflate errors) get the message below
                throw new InvalidDataException(Path.GetFileName(path) + " can't be read: the PDF looks damaged or uses a structure this app doesn't understand (" + ex.GetType().Name + "). Re-save it from the original program, or export the list as Excel / CSV.", ex);
            }
        }

        static PdfDoc ReadDoc(string path)
        {
            var doc = new PdfDoc();
            _segs = doc.Rules;
            try { doc.Runs = ReadRuns(path); }
            finally { _segs = null; }
            var objs = ParseObjects(TableReader.ReadShared(path));
            double[] inherited = null;
            foreach (var kv in objs)
                if (Regex.IsMatch(kv.Value.Dict, @"/Type\s*/Pages")) { var mb = Box(GetIn(kv.Value.Dict, "MediaBox")); if (mb != null) { inherited = mb; break; } }
            foreach (var p in Pages(objs))
            {
                var mb = Box(Get(objs, p, "MediaBox")) ?? inherited ?? new double[] { 0, 0, 595, 842 };
                doc.Pages.Add(new[] { mb[0], mb[1], mb[2], mb[3] });
            }
            // a page whose text falls outside its box (odd producers): grow the box to the text
            for (int i = 0; i < doc.Pages.Count; i++)
                foreach (var r in doc.Runs.Where(r => r.Page == i + 1))
                {
                    var b = doc.Pages[i];
                    b[0] = Math.Min(b[0], r.X); b[1] = Math.Min(b[1], r.Y); b[2] = Math.Max(b[2], r.X + r.Width); b[3] = Math.Max(b[3], r.Y + r.Size);
                }
            return doc;
        }

        static double[] Box(string arr)
        {
            if (arr == null) return null;
            var n = Regex.Matches(arr, @"-?[\d.]+").Cast<Match>().Select(v => Num(v.Value)).ToArray();
            return n.Length >= 4 ? new[] { Math.Min(n[0], n[2]), Math.Min(n[1], n[3]), Math.Max(n[0], n[2]), Math.Max(n[1], n[3]) } : null;
        }

        static double[] Mul(double[] a, double[] b)
        {
            return new[]
            {
                a[0] * b[0] + a[1] * b[2], a[0] * b[1] + a[1] * b[3],
                a[2] * b[0] + a[3] * b[2], a[2] * b[1] + a[3] * b[3],
                a[4] * b[0] + a[5] * b[2] + b[4], a[4] * b[1] + a[5] * b[3] + b[5]
            };
        }

        static double[] Nums(List<object> ops, int n)
        {
            var r = new double[n];
            for (int k = 0; k < n; k++) r[k] = N(ops[ops.Count - n + k]);
            return r;
        }

        static double N(object o) { return o is double ? (double)o : 0; }

        static double Num(string s)
        {
            double d;
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : 0;
        }

        /// <summary>Content tokenizer: returns double, byte[] (string), List&lt;object&gt; (array), "/Name", operator string, or null at end.</summary>
        static object Next(byte[] s, ref int i)
        {
            while (true)
            {
                while (i < s.Length && IsWs(s[i])) i++;
                if (i >= s.Length) return null;
                if (s[i] == '%') { while (i < s.Length && s[i] != '\n' && s[i] != '\r') i++; continue; }
                break;
            }
            byte c = s[i];
            if (c == '(')
            {
                var outp = new List<byte>(); int depth = 1; i++;
                while (i < s.Length)
                {
                    byte b = s[i++];
                    if (b == '\\' && i < s.Length)
                    {
                        byte e = s[i++];
                        switch ((char)e)
                        {
                            case 'n': outp.Add(10); break;
                            case 'r': outp.Add(13); break;
                            case 't': outp.Add(9); break;
                            case 'b': outp.Add(8); break;
                            case 'f': outp.Add(12); break;
                            case '\r': if (i < s.Length && s[i] == '\n') i++; break;
                            case '\n': break;
                            default:
                                if (e >= '0' && e <= '7')
                                {
                                    int v = e - '0';
                                    for (int k = 0; k < 2 && i < s.Length && s[i] >= '0' && s[i] <= '7'; k++) v = v * 8 + (s[i++] - '0');
                                    outp.Add((byte)v);
                                }
                                else outp.Add(e);
                                break;
                        }
                    }
                    else if (b == '(') { depth++; outp.Add(b); }
                    else if (b == ')') { if (--depth == 0) break; outp.Add(b); }
                    else outp.Add(b);
                }
                return outp.ToArray();
            }
            if (c == '<' && i + 1 < s.Length && s[i + 1] == '<')
            {
                int depth = 0;
                while (i < s.Length)
                {
                    if (s[i] == '<' && i + 1 < s.Length && s[i + 1] == '<') { depth++; i += 2; }
                    else if (s[i] == '>' && i + 1 < s.Length && s[i + 1] == '>') { depth--; i += 2; if (depth == 0) break; }
                    else i++;
                }
                return "<<>>";
            }
            if (c == '<')
            {
                i++;
                var hex = new StringBuilder();
                while (i < s.Length && s[i] != '>') { if (!IsWs(s[i])) hex.Append((char)s[i]); i++; }
                i++;
                if (hex.Length % 2 == 1) hex.Append('0');
                var bytes = new byte[hex.Length / 2];
                for (int k = 0; k < bytes.Length; k++) bytes[k] = (byte)(HexDigit(hex[k * 2]) << 4 | HexDigit(hex[k * 2 + 1]));
                return bytes;
            }
            if (c == '[')
            {
                i++;
                var list = new List<object>();
                while (true)
                {
                    while (i < s.Length && IsWs(s[i])) i++;
                    if (i >= s.Length) break;
                    if (s[i] == ']') { i++; break; }
                    var t = Next(s, ref i);
                    if (t == null) break;
                    list.Add(t);
                }
                return list;
            }
            if (c == ']' || c == '>' || c == ')' || c == '{' || c == '}') { i++; return ""; }
            int st = i;
            if (c == '/') i++;
            while (i < s.Length && !IsWs(s[i]) && !IsDelim(s[i])) i++;
            if (i == st) { i++; return ""; }
            var w = Encoding.ASCII.GetString(s, st, i - st);
            double d;
            if (c != '/' && (char.IsDigit((char)c) || c == '-' || c == '+' || c == '.') && double.TryParse(w, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d;
            if (w == "BI")
            {
                // skip inline image data
                int ei = IndexOf(s, " EI", i);
                i = ei < 0 ? s.Length : ei + 3;
                return "";
            }
            return w;
        }

        static int IndexOf(byte[] s, string pat, int from)
        {
            for (int k = from; k + pat.Length <= s.Length; k++)
            {
                int j = 0;
                while (j < pat.Length && (s[k + j] == pat[j] || pat[j] == ' ' && IsWs(s[k + j]))) j++;
                if (j == pat.Length) return k;
            }
            return -1;
        }

        static bool IsWs(byte b) { return b == 32 || b == 10 || b == 13 || b == 9 || b == 12 || b == 0; }
        static bool IsDelim(byte b) { return b == '(' || b == ')' || b == '<' || b == '>' || b == '[' || b == ']' || b == '{' || b == '}' || b == '/' || b == '%'; }
    }
}
