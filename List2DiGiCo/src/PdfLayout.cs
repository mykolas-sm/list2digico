using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace List2DiGiCo
{
    /// <summary>One table marked on a PDF page: its box (PDF units, y up), whether it is the input or the output list,
    /// the x positions between its columns, and what each column holds.</summary>
    public class PdfRegion
    {
        public int Page;
        public double X0, X1, Bottom, Top;
        public bool Out;
        /// <summary>x between columns, ascending; columns = dividers + 1.</summary>
        public List<double> Dividers = new List<double>();
        /// <summary>Per column: the field it holds (inputs: 0 channel, 1 name, 2 mic, 3 notes, 4 input; outputs: 0 stagebox out, 1 mix, 2 name), -1 = not imported.</summary>
        public List<int> Roles = new List<int>();
        /// <summary>Lines at the top of the box that are titles or the header (not imported).</summary>
        public int HeaderLines;
        /// <summary>The roles came from a header row (not guessed from the contents).</summary>
        public bool HeaderFound;

        public int Columns { get { return Dividers.Count + 1; } }
        public int RoleOf(int col) { return col < Roles.Count ? Roles[col] : -1; }

        public PdfRegion Clone()
        {
            return new PdfRegion { Page = Page, X0 = X0, X1 = X1, Bottom = Bottom, Top = Top, Out = Out, Dividers = new List<double>(Dividers), Roles = new List<int>(Roles), HeaderLines = HeaderLines, HeaderFound = HeaderFound };
        }

        /// <summary>Column under x (0 .. Columns-1).</summary>
        public int ColumnAt(double x) { int c = 0; while (c < Dividers.Count && x >= Dividers[c]) c++; return c; }
    }

    /// <summary>A word on a PDF page with an estimated box: PDF runs are split at spaces, and zero widths are estimated from the font size.</summary>
    public class PdfTok
    {
        public double X, W, Y, Size; public string Text; public int Run;
        public double Mid { get { return X + W / 2; } }
        /// <summary>The point that decides a word's column: just after its start, so text running past a cell rule stays in its cell.</summary>
        public double Anchor { get { return X + Math.Min(W / 2, 0.5 * Size); } }
    }

    public class PdfLine
    {
        public double Y, Size;
        public List<PdfTok> Toks = new List<PdfTok>();
        public string Text { get { return PdfLayout.Join(Toks); } }
    }

    /// <summary>Turns marked PDF tables into list rows. Also guesses the tables, their columns and what each column holds,
    /// so the column picker opens with a proposal the user only corrects.</summary>
    public static class PdfLayout
    {
        public static readonly string[] InFields = { "Channel", "Name", "Mic / DI", "Notes", "Input" };
        public static readonly string[] OutFields = { "Stagebox out", "Mix", "Name" };

        // ------------------------------------------------------------ words and lines

        public static List<PdfTok> Tokens(PdfDoc doc, int page)
        {
            var list = new List<PdfTok>();
            for (int i = 0; i < doc.Runs.Count; i++)
            {
                var r = doc.Runs[i];
                if (r.Page != page || r.Text.Trim().Length == 0) continue;
                var text = r.Text;
                double w = r.Width >= 0.25 * r.Size * text.Trim().Length ? r.Width : 0.55 * r.Size * text.Length;
                foreach (Match m in Regex.Matches(text, @"\S+"))
                    list.Add(new PdfTok { X = r.X + w * m.Index / text.Length, W = w * m.Length / text.Length, Y = r.Y, Size = r.Size, Text = m.Value, Run = i });
            }
            return list;
        }

        /// <summary>Words grouped into lines (top to bottom), each line left to right.</summary>
        public static List<PdfLine> Lines(IEnumerable<PdfTok> toks)
        {
            var lines = new List<PdfLine>();
            foreach (var t in toks.OrderByDescending(t => t.Y).ThenBy(t => t.X))
            {
                var l = lines.LastOrDefault();
                if (l != null && Math.Abs(l.Y - t.Y) <= Math.Max(2, 0.4 * Math.Max(l.Size, t.Size))) l.Toks.Add(t);
                else lines.Add(new PdfLine { Y = t.Y, Size = t.Size, Toks = new List<PdfTok> { t } });
            }
            foreach (var l in lines) l.Toks.Sort((a, b) => a.X.CompareTo(b.X));
            return lines;
        }

        /// <summary>Words of one cell into text: words of one run keep their space; separate runs get one when the gap is wider than a sliver.</summary>
        public static string Join(IEnumerable<PdfTok> toks)
        {
            var sb = new StringBuilder();
            PdfTok prev = null;
            foreach (var t in toks.OrderBy(t => t.X))
            {
                if (prev != null && (t.Run == prev.Run || t.X - (prev.X + prev.W) > 0.15 * Math.Max(t.Size, prev.Size))) sb.Append(' ');
                sb.Append(t.Text);
                prev = t;
            }
            return sb.ToString().Trim();
        }

        static bool Inside(PdfTok t, PdfRegion r)
        {
            double cy = t.Y + 0.3 * t.Size;
            return t.Mid >= r.X0 && t.Mid <= r.X1 && cy >= r.Bottom && cy <= r.Top;
        }

        public static List<PdfLine> LinesIn(PdfDoc doc, PdfRegion r) { return Lines(Tokens(doc, r.Page).Where(t => Inside(t, r))); }

        /// <summary>The region's lines split into its columns (header lines included).</summary>
        public static List<string[]> Cells(PdfDoc doc, PdfRegion r)
        {
            var rows = new List<string[]>();
            foreach (var l in LinesIn(doc, r))
            {
                var cells = new string[r.Columns];
                for (int c = 0; c < cells.Length; c++) { int cc = c; cells[c] = Join(l.Toks.Where(t => r.ColumnAt(t.Anchor) == cc)); }
                rows.Add(cells);
            }
            return rows;
        }

        // ------------------------------------------------------------ into list rows

        /// <summary>All marked tables as one split: input rows (Ch, Name, Mic, Notes, Input) then output rows (Stagebox out, Mix, Name), each list led by its own header row.</summary>
        public static SplitResult ToSplit(PdfDoc doc, List<PdfRegion> regions)
        {
            var s = new SplitResult();
            foreach (var isOut in new[] { false, true })
            {
                var fields = isOut ? OutFields : InFields;
                var mine = regions.Where(r => r.Out == isOut).OrderBy(r => r.Page).ThenByDescending(r => r.Top).ThenBy(r => r.X0).ToList();
                if (mine.Count == 0) continue;
                var head = isOut ? new[] { "Stagebox", "Mix", "Name" } : new[] { "Ch", "Name", "Mic / DI", "Notes", "Stagebox" };
                s.All.Add(head); s.IsOutput.Add(isOut);
                foreach (var r in mine)
                {
                    var rows = Cells(doc, r);
                    var drop = JoinWrapped(rows, LinesIn(doc, r), Math.Max(0, r.HeaderLines));
                    for (int i = Math.Max(0, r.HeaderLines); i < rows.Count; i++)
                    {
                        if (drop.Contains(i)) continue;
                        var row = new string[fields.Length];
                        for (int f = 0; f < fields.Length; f++)
                        {
                            int ff = f;
                            row[f] = string.Join(" ", Enumerable.Range(0, r.Columns).Where(c => r.RoleOf(c) == ff).Select(c => rows[i][c]).Where(x => x.Length > 0));
                        }
                        if (row.Any(x => x.Length > 0)) { s.All.Add(row); s.IsOutput.Add(isOut); }
                    }
                }
            }
            s.Rebuild();
            return s;
        }

        /// <summary>A cell's text wrapped onto a second line ("Acoustic" / "Guitar Left") is a line holding only that cell, closer to its row
        /// than rows are to each other: its text joins the nearer row (filling an empty cell when the row's number sits centred between the two
        /// lines). Returns the lines joined away. Lines before <paramref name="from"/> (title, header) are left alone.</summary>
        static HashSet<int> JoinWrapped(List<string[]> rows, List<PdfLine> lines, int from)
        {
            var drop = new HashSet<int>();
            if (lines.Count != rows.Count) return drop;
            Func<int, int> filled = i => rows[i].Count(c => c.Length > 0);
            var multi = Enumerable.Range(from, rows.Count - from).Where(i => filled(i) >= 2).ToList();
            var gaps = new List<double>();
            for (int k = 1; k < multi.Count; k++) gaps.Add(lines[multi[k - 1]].Y - lines[multi[k]].Y);
            if (gaps.Count < 2) return drop;
            double pitch = gaps.OrderBy(g => g).ElementAt(gaps.Count / 4);
            for (int i = from; i < rows.Count; i++)
            {
                if (filled(i) != 1) continue;
                int col = Array.FindIndex(rows[i], c => c.Length > 0);
                if (col <= 0 || Number.IsMatch(rows[i][col].Trim())) continue;
                double up = i - 1 >= from && !drop.Contains(i - 1) && filled(i - 1) >= 2 ? lines[i - 1].Y - lines[i].Y : 1e9;
                double down = i + 1 < rows.Count && filled(i + 1) >= 2 ? lines[i].Y - lines[i + 1].Y : 1e9;
                if (Math.Min(up, down) >= 0.75 * pitch) continue;
                int to = up <= down ? i - 1 : i + 1;
                rows[to][col] = (up <= down ? rows[to][col] + " " + rows[i][col] : rows[i][col] + " " + rows[to][col]).Trim();
                drop.Add(i);
            }
            return drop;
        }

        // ------------------------------------------------------------ guesses

        static readonly Regex OutWords = new Regex(@"\b(outputs?|monitors?|mix(es)?|aux|iems?|wedges?|in.?ears?)\b", RegexOptions.IgnoreCase);
        static readonly Regex InWords = new Regex(@"\b(ch|chan|channel|inputs?|source|mic|mic/di|di|rack|stage ?box)\b", RegexOptions.IgnoreCase);
        static readonly Regex OutTitle = new Regex(@"^\W*(output|monitor|mix|iem|in.?ear|wedge)s?\b(\s*(list|sheet|plan))?\W*$|\boutput\s*list\b|\bmonitor\s*list\b", RegexOptions.IgnoreCase);
        static readonly Regex InTitle = new Regex(@"^\W*input\s*(list|sheet)\W*$|\binput\s*list\b", RegexOptions.IgnoreCase);

        /// <summary>Proposed tables for every page: side-by-side tables split at the gap between them, an output list under an input list split at its title,
        /// a page with no header continuing the table above it (same kind, columns and roles).</summary>
        public static List<PdfRegion> Auto(PdfDoc doc)
        {
            var all = new List<PdfRegion>();
            for (int page = 1; page <= doc.Pages.Count; page++)
            {
                var toks = Tokens(doc, page);
                if (toks.Count == 0) continue;
                foreach (var xr in XRanges(toks))
                {
                    var part = toks.Where(t => t.Mid >= xr[0] && t.Mid <= xr[1]).ToList();
                    foreach (var block in Blocks(Lines(part)))
                    {
                        var r = Fit(doc, page, block);
                        var first = string.Join(" ", block.Take(3).Select(l => l.Text));
                        bool outTitle = block.Take(2).Any(l => OutTitle.IsMatch(l.Text)), inTitle = block.Take(2).Any(l => InTitle.IsMatch(l.Text));
                        var prev = all.LastOrDefault(p => p.X0 < r.X1 && r.X0 < p.X1) ?? all.LastOrDefault();
                        if (outTitle) r.Out = true;
                        else if (inTitle) r.Out = false;
                        else if (OutWords.IsMatch(first) && !Regex.IsMatch(first, @"\b(ch|chan|channel)\b", RegexOptions.IgnoreCase)) r.Out = true;
                        else if (InWords.IsMatch(first)) r.Out = false;
                        else if (prev != null) r.Out = prev.Out;
                        // a footer ("Page 1 of 2", "Rider v3 - updated 2026-11-30") is not a table
                        if (block.Count <= 3 && block.All(l => ListParser.FooterText.IsMatch(l.Text))) continue;
                        Suggest(doc, r);
                        // a second titled table counting from 1 again after an input list: the output list (its title may still say "Input")
                        if (!r.Out && !outTitle && !inTitle && r.HeaderLines > 0 && FirstNumber(doc, r) == 1 && all.Any(p => !p.Out && LastNumber(doc, p) >= 8))
                        {
                            r.Out = true;
                            Suggest(doc, r);
                        }
                        // no header of its own: continues the table above (columns and roles as there)
                        if (!r.HeaderFound && prev != null && prev.Out == r.Out && prev.Roles.Any(x => x >= 0) && prev.X0 < r.X1 && r.X0 < prev.X1)
                        {
                            // each column takes the role of the column above it whose span holds its centre
                            var cells = Cells(doc, r).Skip(r.HeaderLines).ToList();
                            for (int c = 0; c < r.Columns; c++)
                            {
                                double lo = c == 0 ? r.X0 : r.Dividers[c - 1], hi = c == r.Dividers.Count ? r.X1 : r.Dividers[c];
                                int above = prev.ColumnAt((lo + hi) / 2);
                                int role = (lo + hi) / 2 > prev.X1 ? -1 : prev.RoleOf(above);
                                r.Roles[c] = role >= 0 && !r.Roles.Take(c).Contains(role) ? role : -1;
                            }
                            FillByContent(cells, r, true);
                        }
                        all.Add(r);
                    }
                }
            }
            return all;
        }

        static List<int> Numbers(PdfDoc doc, PdfRegion r)
        {
            var list = new List<int>();
            foreach (var row in Cells(doc, r).Skip(r.HeaderLines))
            {
                var c = row.FirstOrDefault(x => Number.IsMatch(x.Trim()));
                if (c != null) list.Add(int.Parse(c.Trim()));
            }
            return list;
        }
        static int FirstNumber(PdfDoc doc, PdfRegion r) { var n = Numbers(doc, r); return n.Count == 0 ? -1 : n[0]; }
        static int LastNumber(PdfDoc doc, PdfRegion r) { var n = Numbers(doc, r); return n.Count == 0 ? -1 : n.Max(); }

        /// <summary>Left / right halves when a header line holds an input header left of an output header (inputs and outputs side by side).</summary>
        static List<double[]> XRanges(List<PdfTok> toks)
        {
            var whole = new List<double[]> { new[] { double.MinValue, double.MaxValue } };
            foreach (var l in Lines(toks).Take(12))
            {
                var inT = l.Toks.Where(t => InWords.IsMatch(t.Text)).ToList();
                var outT = l.Toks.Where(t => OutWords.IsMatch(t.Text) && (inT.Count == 0 || t.X > inT.Max(x => x.X))).ToList();
                if (inT.Count == 0 || outT.Count == 0) continue;
                double a = inT.Max(t => t.X), b = outT.Min(t => t.X);
                // the widest empty stretch between them, over the whole page
                double best = -1, at = 0;
                var spans = toks.Select(t => new[] { t.X, t.X + t.W }).OrderBy(s => s[0]).ToList();
                double reach = a;
                foreach (var s in spans)
                {
                    if (s[1] <= a) continue;
                    if (s[0] >= b) { if (b - reach > best) { best = b - reach; at = (reach + b) / 2; } break; }
                    if (s[0] > reach && s[0] - reach > best) { best = s[0] - reach; at = (reach + s[0]) / 2; }
                    reach = Math.Max(reach, s[1]);
                }
                if (best >= 8) return new List<double[]> { new[] { double.MinValue, at }, new[] { at, double.MaxValue } };
            }
            return whole;
        }

        /// <summary>Lines into tables: a break at a big vertical gap, or at an input / output list title.</summary>
        static List<List<PdfLine>> Blocks(List<PdfLine> lines)
        {
            var blocks = new List<List<PdfLine>>();
            var steps = new List<double>();
            for (int i = 1; i < lines.Count; i++) steps.Add(lines[i - 1].Y - lines[i].Y);
            double step = steps.Count == 0 ? 12 : steps.OrderBy(x => x).ElementAt(steps.Count / 2);
            List<PdfLine> cur = null;
            for (int i = 0; i < lines.Count; i++)
            {
                bool title = OutTitle.IsMatch(lines[i].Text) || InTitle.IsMatch(lines[i].Text);
                bool gap = i > 0 && lines[i - 1].Y - lines[i].Y > Math.Max(3 * step, 2.5 * lines[i].Size + 6);
                if (cur == null || gap || title && cur.Count > 2) { cur = new List<PdfLine>(); blocks.Add(cur); }
                cur.Add(lines[i]);
            }
            // a title or a stray line alone joins the table below it
            for (int i = blocks.Count - 2; i >= 0; i--)
                if (blocks[i].Count <= 2) { blocks[i + 1].InsertRange(0, blocks[i]); blocks.RemoveAt(i); }
            return blocks;
        }

        static PdfRegion Fit(PdfDoc doc, int page, List<PdfLine> block)
        {
            var toks = block.SelectMany(l => l.Toks).ToList();
            return new PdfRegion
            {
                Page = page,
                X0 = toks.Min(t => t.X) - 4, X1 = toks.Max(t => t.X + t.W) + 4,
                Top = block.First().Y + block.First().Size + 3, Bottom = block.Last().Y - 0.35 * block.Last().Size - 2
            };
        }

        /// <summary>Column dividers for a region (from vertical rules and from empty vertical stretches), then roles and header lines from the header text.</summary>
        public static void Suggest(PdfDoc doc, PdfRegion r)
        {
            var lines = LinesIn(doc, r);
            var divs = new List<double>();
            // 1. vertical rules crossing most of the box
            double h = r.Top - r.Bottom;
            foreach (var s in doc.Rules.Where(s => s.Page == r.Page && s.X > r.X0 + 3 && s.X < r.X1 - 3))
                if (Math.Min(s.Y1, r.Top) - Math.Max(s.Y0, r.Bottom) > 0.4 * h && !divs.Any(d => Math.Abs(d - s.X) < 3)) divs.Add(s.X);
            // 2. empty vertical stretches (titles spanning several columns are ignored: at most 1 in 12 lines may cross a gap)
            int n = (int)Math.Ceiling(r.X1 - r.X0) + 1;
            if (n > 1 && n < 5000 && lines.Count > 0)
            {
                var cover = new int[n];
                foreach (var l in lines)
                    foreach (var t in Spans(l))
                        for (int x = Math.Max(0, (int)(t[0] - r.X0)); x < Math.Min(n, (int)Math.Ceiling(t[1] - r.X0)); x++) cover[x]++;
                int allow = lines.Count / 12;
                int start = -1;
                bool seen = false;
                for (int x = 0; x < n; x++)
                {
                    bool empty = cover[x] <= allow;
                    if (empty && start < 0 && seen) start = x;
                    if (!empty)
                    {
                        if (start >= 0 && x - start >= 3)
                        {
                            double mid = r.X0 + (start + x) / 2.0;
                            if (!divs.Any(d => Math.Abs(d - mid) < 8)) divs.Add(mid);
                        }
                        start = -1; seen = true;
                    }
                }
            }
            divs.Sort();
            // no empty columns
            var toks = lines.SelectMany(l => l.Toks).ToList();
            for (int i = divs.Count - 1; i >= 0; i--)
            {
                double lo = i == 0 ? double.MinValue : divs[i - 1];
                if (!toks.Any(t => t.Anchor >= lo && t.Anchor < divs[i])) divs.RemoveAt(i);
            }
            while (divs.Count > 0 && !toks.Any(t => t.Anchor >= divs[divs.Count - 1])) divs.RemoveAt(divs.Count - 1);
            // a gap that only one line has words past ("Rack 2 In  5" wider than every other cell) is a space inside that cell, not a column
            var rules = doc.Rules.Where(s => s.Page == r.Page).Select(s => s.X).ToList();
            if (lines.Count >= 3)
                for (int i = divs.Count - 1; i >= 0; i--)
                {
                    double lo = divs[i], hi = i + 1 < divs.Count ? divs[i + 1] : double.MaxValue;
                    if (rules.Any(x => Math.Abs(x - lo) < 3)) continue;
                    var hitting = lines.Where(l => l.Toks.Any(t => t.Anchor >= lo && t.Anchor < hi)).ToList();
                    if (hitting.Count != 1) continue;
                    // ... and only when the word there is drawn in one piece with the word before it (one cell's text, not "Mix   Name   Out")
                    var ws = hitting[0].Toks;
                    int k = ws.FindIndex(t => t.Anchor >= lo);
                    if (k > 0 && ws[k].Run == ws[k - 1].Run) divs.RemoveAt(i);
                }
            r.Dividers = divs;
            GuessRoles(doc, r);
        }

/// <summary>A line's words merged into cells (gap under ~half a character): {x0, x1} each. Column gaps are looked for between these,
        /// so a word drawn in pieces ("No" "tes") never gets a divider through it.</summary>
        static List<double[]> Spans(PdfLine l)
        {
            var spans = new List<double[]>();
            foreach (var t in l.Toks)
            {
                var s = spans.LastOrDefault();
                if (s != null && t.X - s[1] < Math.Max(1.5, 0.45 * t.Size)) s[1] = Math.Max(s[1], t.X + t.W);
                else spans.Add(new[] { t.X, t.X + t.W });
            }
            return spans;
        }

        static readonly Regex Address = new Regex(@"^(\d\s*sd\s*\d{1,3}|sd\s*\d{0,2}\s*[-./:]?\s*\d{1,3}|(rack|box|sb)\s*\d.*|\d\s*[-./:]\s*\d{1,3}|(local|lcl)\s*\d{1,3})$", RegexOptions.IgnoreCase);
        static readonly Regex Number = new Regex(@"^[0-9]{1,3}$");   // ASCII only: \d also takes other scripts' digits, which int.Parse rejects

        /// <summary>What a header cell names: inputs 0 channel, 1 name, 2 mic, 3 notes, 4 input; outputs 0 stagebox out, 1 mix, 2 name; -1 = nothing known.</summary>
        public static int FieldOf(string cell, bool isOut)
        {
            var h = Regex.Replace((cell ?? "").ToLowerInvariant(), @"\s+", "");
            if (h.Length == 0 || h.Length > 24) return -1;
            if (isOut)
            {
                if (Regex.IsMatch(h, @"^(mix|aux|bus|iem|nr|no\.?|#)")) return 1;
                if (Regex.IsMatch(h, @"name|who|what|musician|description|function|destination|source|for")) return 2;
                if (Regex.IsMatch(h, @"stage|box|out|socket|^sb|rack|patch|split")) return 0;
                return -1;
            }
            if (Regex.IsMatch(h, @"name|source|what|instrument|signal|sour")) return 1;
            if (Regex.IsMatch(h, @"^(ch|ch\.|chan|channel|nr|no\.?|#)$")) return 0;
            if (Regex.IsMatch(h, @"^(mic|di|microphone|type)|mic/di|di/mic")) return 2;
            if (Regex.IsMatch(h, @"^(notes?|comments?|remarks?|stand|info)")) return 3;
            if (Regex.IsMatch(h, @"stage|box|rack|^sd|patch|socket|^sb|split|^inputs?$|^in$|^d2")) return 4;
            return -1;
        }

        /// <summary>Roles and header lines: from a header row near the top (a row naming at least two known fields and holding no bare numbers),
        /// otherwise from the contents (numbers, stagebox addresses, text).</summary>
        public static void GuessRoles(PdfDoc doc, PdfRegion r)
        {
            var rows = Cells(doc, r);
            r.Roles = Enumerable.Repeat(-1, r.Columns).ToList();
            r.HeaderLines = 0;
            var single = new List<int[]>();   // {column, field} named by a lone header word ("STAGEBOX" above "MIX NR | NAME"): used only under a real header
            for (int i = 0; i < Math.Min(5, rows.Count); i++)
            {
                var row = rows[i];
                if (row.Any(c => Number.IsMatch(c.Trim()) || Address.IsMatch(c.Trim()))) break;   // data starts
                var f = row.Select(c => FieldOf(c, r.Out)).ToList();
                int named = f.Count(x => x >= 0), filled = row.Count(c => c.Length > 0);
                if (named >= 2 || named == 1 && filled >= 2)
                {
                    for (int c = 0; c < f.Count; c++) if (f[c] >= 0 && !r.Roles.Contains(f[c])) r.Roles[c] = f[c];
                    foreach (var s in single) if (r.Roles[s[0]] < 0 && !r.Roles.Contains(s[1])) r.Roles[s[0]] = s[1];
                    r.HeaderLines = i + 1;
                }
                else if (filled <= 1 || OutTitle.IsMatch(string.Concat(row)) || InTitle.IsMatch(string.Concat(row)))
                {
                    // a title, or one header word on a line of its own
                    int c = f.FindIndex(x => x >= 0);
                    if (c >= 0 && !OutTitle.IsMatch(row[c]) && !InTitle.IsMatch(row[c])) single.Add(new[] { c, f[c] });
                    r.HeaderLines = i + 1;
                }
                else break;
            }
            // "Input | Instrument | Mic/DI | Stagebox": an "Input" column of plain numbers is the channel, and the stagebox column the address
            int inCol = r.Roles.IndexOf(4);
            if (!r.Out && !r.Roles.Contains(0) && inCol >= 0)
            {
                // one header line's cell (a title above may be cut into the same column: "INPUT" of "INPUT LIST")
                Func<int, string, bool> head = (c, rx) => rows.Take(r.HeaderLines).Any(x => c < x.Length && Regex.IsMatch(x[c].Trim().ToLowerInvariant(), rx));
                var vals = rows.Skip(r.HeaderLines).Select(x => inCol < x.Length ? x[inCol].Trim() : "").Where(v => v.Length > 0).ToList();
                if (head(inCol, @"^(inputs?|in)$") && vals.Count > 0 && vals.Count(v => Number.IsMatch(v)) * 10 > vals.Count * 7)
                {
                    r.Roles[inCol] = 0;
                    for (int c = 0; c < r.Columns; c++) if (r.Roles[c] < 0 && head(c, @"stage|box|rack|^sd|patch|socket|^sb|split")) { r.Roles[c] = 4; break; }
                }
            }
            r.HeaderFound = r.Roles.Any(x => x >= 0);
            FillByContent(rows.Skip(r.HeaderLines).ToList(), r, r.HeaderFound);
        }

        /// <summary>Columns no header named: a column of numbers is the channel (inputs) or mix (outputs), one of stagebox addresses the input,
        /// the first text column the name, the next the mic. With <paramref name="onlyMissing"/> only fields still unassigned are filled.</summary>
        static void FillByContent(List<string[]> data, PdfRegion r, bool onlyMissing)
        {
            Func<int, Func<string, bool>, double> share = (c, test) =>
            {
                var vals = data.Select(x => c < x.Length ? x[c].Trim() : "").Where(v => v.Length > 0).ToList();
                return vals.Count == 0 ? 0 : (double)vals.Count(test) / vals.Count;
            };
            Action<int, int> set = (c, f) => { if (c >= 0 && r.Roles[c] < 0 && !r.Roles.Contains(f)) r.Roles[c] = f; };
            var free = Enumerable.Range(0, r.Columns).Where(c => r.Roles[c] < 0 && share(c, v => true) > 0).ToList();
            int num = free.FirstOrDefault(c => share(c, v => Number.IsMatch(v)) > 0.7);
            bool hasNum = free.Any(c => share(c, v => Number.IsMatch(v)) > 0.7);
            int addr = free.Where(c => share(c, v => Address.IsMatch(v)) > 0.5).DefaultIfEmpty(-1).First();
            Func<int, int> fill = c => data.Count(x => c < x.Length && x[c].Trim().Length > 0);
            // text columns; the name is the fullest one (a column holding only "AES 1..4" is not it), the mic the next fullest to its right
            var txt = free.Where(c => r.Roles[c] < 0 && c != addr && share(c, v => !Number.IsMatch(v)) > 0.6).ToList();
            int name = txt.OrderByDescending(fill).ThenBy(c => c).DefaultIfEmpty(-1).First();
            if (r.Out)
            {
                if (hasNum) set(num, 1);
                if (name >= 0) set(name, 2);
                return;
            }
            if (addr >= 0) set(addr, 4);
            if (hasNum && num != addr) set(num, 0);
            if (name >= 0) set(name, 1);
            int mic = txt.Where(c => c > name).OrderByDescending(fill).ThenBy(c => c).DefaultIfEmpty(-1).First();
            if (mic >= 0) set(mic, 2);
            if (!onlyMissing) { int notes = txt.Where(c => c > Math.Max(name, mic) && r.Roles[c] < 0).DefaultIfEmpty(-1).First(); if (notes >= 0) set(notes, 3); }
        }
    }
}
