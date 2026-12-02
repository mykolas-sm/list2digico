using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace List2DiGiCo
{
    public class SplitResult
    {
        public List<string[]> Inputs = new List<string[]>(), Outputs = new List<string[]>();
        /// <summary>All rows of the file in reading order and where each one went (for the split preview).</summary>
        public List<string[]> All = new List<string[]>();
        public List<bool> IsOutput = new List<bool>();
        /// <summary>Rows the user left out in the preview (index into All); null = none.</summary>
        public HashSet<int> Skip;
        public string Describe() { return Inputs.Count + " input rows, " + Outputs.Count + " output rows"; }

        /// <summary>Re-split: rows from index <paramref name="firstOutput"/> on are outputs (manual override from the preview).</summary>
        public void SplitAt(int firstOutput)
        {
            for (int i = 0; i < All.Count; i++) IsOutput[i] = i >= firstOutput;
            Rebuild();
        }

        public void Rebuild()
        {
            Inputs.Clear(); Outputs.Clear();
            for (int i = 0; i < All.Count; i++)
                if (Skip == null || !Skip.Contains(i)) (IsOutput[i] ? Outputs : Inputs).Add(All[i]);
        }
    }

    /// <summary>Separates input-list rows from output-list rows when one file (or one sheet, or one PDF page) holds both.
    /// Markers: titles ("INPUT LIST", "OUTPUT LIST", "MONITORS", ...), table headers (CH/NAME vs MIX/AUX/STAGEBOX/NAME),
    /// sheet names, and side-by-side tables (output header to the right of the input header on the same row).</summary>
    public static class SectionSplitter
    {
        enum Kind { None, In, Out }

        public static SplitResult Split(string path)
        {
            var res = new SplitResult();
            var ext = Path.GetExtension(path).ToLowerInvariant();
            var sheets = ext == ".xlsx" || ext == ".xlsm" || (ext != ".pdf" && TableReader.IsZip(path))
                ? TableReader.ReadSheets(path)
                : new List<KeyValuePair<string, List<string[]>>> { new KeyValuePair<string, List<string[]>>("", TableReader.Read(path)) };
            foreach (var sh in sheets)
            {
                var n = Library.Norm(sh.Key);
                // a later tab that is clearly not a list (contacts, stage plot, hospitality) and has no list header: its rows are not channels
                if (sh.Key != sheets[0].Key && Regex.IsMatch(n, @"contact|plot|hospital|cater|crew|schedul|travel|note|info|light|video|power")
                    && !sh.Value.Any(r => Classify(r) != Kind.None)) continue;
                Kind def = Regex.IsMatch(n, @"out|mon|iem|aux|mix|wedge") ? Kind.Out : Kind.In;
                SplitRows(sh.Value, def, res);
            }
            res.Rebuild();
            return res;
        }

        public static SplitResult SplitRows(List<string[]> rows)
        {
            var res = new SplitResult();
            SplitRows(rows, Kind.In, res);
            res.Rebuild();
            return res;
        }

        static void SplitRows(List<string[]> rows, Kind def, SplitResult res)
        {
            Kind cur = def;
            int sideCol = -1;   // >= 0: columns from here on belong to an output table placed right of the input table
            foreach (var r in rows)
            {
                var k = Classify(r);
                int side = SideBySide(r);
                if (side > 0) { sideCol = side; cur = Kind.In; }
                else if (k != Kind.None) { cur = k; if (TitleOnly(r)) sideCol = -1; }

                if (sideCol > 0)
                {
                    res.All.Add(r.Take(sideCol).ToArray()); res.IsOutput.Add(false);
                    var right = r.Skip(sideCol).ToArray();
                    if (right.Any(c => c.Trim().Length > 0)) { res.All.Add(right); res.IsOutput.Add(true); }
                }
                else { res.All.Add(r); res.IsOutput.Add(cur == Kind.Out); }
            }
        }

        static readonly Regex InTitle = new Regex(@"^(input|inputs|input ?list|inputs ?list|channel ?list|channels|ins|patch ?list|input ?patch)\b");
        static readonly Regex OutTitle = new Regex(@"^(output|outputs|output ?list|outputs ?list|monitor|monitors|monitor ?list|monitor ?mixes|mon ?list|iem|iems|iem ?list|aux ?list|auxes|wedges|outs)\b");
        static readonly Regex ChCell = new Regex(@"^(ch|ch\.|chan|channel|nr|#|no|in|input|inp)$");
        static readonly Regex NameCell = new Regex(@"^(what|name|source|instrument|input|signal|description|desc)");
        static readonly Regex OutKey = new Regex(@"^(mix|aux|iem|stagebo|stage ?box|output|out|send|bus|monitor|wedge)");

        static Kind Classify(string[] r)
        {
            var cells = r.Select(Library.Norm).Where(c => c.Length > 0).ToList();
            if (cells.Count == 0) return Kind.None;
            if (cells.Count <= 2)
            {
                if (cells.Any(c => OutTitle.IsMatch(c) && c.Length < 30 && !NameCell.IsMatch(c))) return Kind.Out;
                if (cells.Any(c => InTitle.IsMatch(c) && c.Length < 30)) return Kind.In;
            }
            bool ch = cells.Any(c => ChCell.IsMatch(c)), name = cells.Any(c => NameCell.IsMatch(c) || c == "who" || c == "musician");
            bool outk = cells.Any(c => OutKey.IsMatch(c) && !ChCell.IsMatch(c));
            bool mic = cells.Any(c => Regex.IsMatch(c, @"^(mic|di|48v|phantom|stand)"));
            // "who" / "musician" name people (a monitor list's "Nr | Who | Type") unless the row also has a mic column
            bool inName = cells.Any(c => NameCell.IsMatch(c)) || name && mic;
            if (ch && inName && (mic || !outk)) return Kind.In;
            // a row with a bare number is data ("2 | OUT | Beta 52", "3 | Wedge 15\""), not the output table's header
            // a mic column means an input header ("Channel | Microphone | Stagebox" above "Nr | Name | Type | Box")
            if (outk && !mic && (name || cells.Count >= 2) && !cells.Any(c => Regex.IsMatch(c, @"^\d+\.?$"))) return Kind.Out;
            return Kind.None;
        }

        static bool TitleOnly(string[] r) { return r.Count(c => (c ?? "").Trim().Length > 0) <= 2; }

        /// <summary>Input header with an output header further right on the same row: returns the column where the output table starts.</summary>
        static int SideBySide(string[] r)
        {
            var n = r.Select(Library.Norm).ToArray();
            int chCol = Array.FindIndex(n, c => ChCell.IsMatch(c));
            int nameCol = Array.FindIndex(n, c => NameCell.IsMatch(c));
            if (chCol < 0 || nameCol < 0) return -1;
            int start = Math.Max(chCol, nameCol) + 1;
            for (int j = start; j < n.Length; j++)
                if (Regex.IsMatch(n[j], @"^(mix|aux|iem|stagebo|stage ?box|output|out ?nr|monitor)"))
                {
                    // a stagebox column alone is the input list's own patch column ("Ch | Name | Mic | Stagebox"); it starts an output table only with a mix / name column after it
                    if (Regex.IsMatch(n[j], @"^stage ?bo") && !n.Skip(j + 1).Any(c => Regex.IsMatch(c, @"^(mix|aux|iem|name|who|what|musician|output|monitor|desc)"))) continue;
                    // the output table may begin with an empty spacer or its own number column: back up over empty cells
                    int s = j;
                    while (s - 1 > start && n[s - 1].Length == 0) s--;
                    return s;
                }
            return -1;
        }
    }
}
