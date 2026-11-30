using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace Rider2Q3
{
    public class InputRow
    {
        public int Ch;
        public string Name = "", Mic = "", Notes = "";
        public string Role = "";
        public double Gain;
        public bool Phantom;
        public double Hpf;
        public string Eq = "";
        public string Check = "";   // warnings for the engineer
        public string Socket = "";  // rack socket name as in the session, e.g. "1:Mic 6"
        public string ListInput = "";   // the list's own input column ("SD12", "2SD5", "SD2-5"); auto patch uses it when it resolves
        public bool Stereo;          // one stereo input channel (L = Socket, R = SocketR); costs two channel processing paths
        public string SocketR = "";
        public string NameR = "";    // R line of a stereo channel as the list names it ("Guit R"); not written

        /// <summary>The name the console gets: a stereo channel drops the L of its list name ("Guit L" -> "Guit").</summary>
        public string ConsoleName()
        {
            return Stereo ? StereoPairs.Stem(Name) : Name ?? "";
        }
        public List<int> Groups = new List<int> { 0 };   // indexes into the show's group list; 0 = Master
    }

    /// <summary>A group buss of the show. Row 0 of the list is always Master (stereo).</summary>
    public class GroupRow
    {
        public string Name = "";
        public bool Stereo;
        public bool Master;
        public int Width;                                   // 3 LCR, 4 LCRS, 6 5.1; 0 = from Stereo (1 or 2)
        public List<string> Sockets = new List<string>();   // output sockets, one per leg (L, R / L, C, R, ...)
        public int Into = -1;                               // group row this group is routed into (e.g. Drums -> Master); -1 = left as the template has it
        public int Legs() { return Width > 2 ? Width : Stereo ? 2 : 1; }
        public static string Format(int legs) { return legs == 6 ? "5.1" : legs == 4 ? "LCRS" : legs == 3 ? "LCR" : legs == 2 ? "stereo" : "mono"; }
    }

    /// <summary>A bus leg feeding a matrix input. Kind 'G' = group row, 'A' = mix (output list row); Leg 1 = right half.</summary>
    public class BusRef
    {
        public char Kind; public int Row; public int Leg;
        public BusRef() { }
        public BusRef(char kind, int row, int leg) { Kind = kind; Row = row; Leg = leg; }
    }

    public class MatrixOut
    {
        public string Name = "";
        public string Socket = "";
        public Dictionary<int, double> Sends = new Dictionary<int, double>();   // matrix input index -> dB (absent = off)
    }

    /// <summary>24 matrix inputs (each fed by a bus leg or nothing) and 24 matrix outputs.</summary>
    public class MatrixSetup
    {
        public const int Size = 24;
        public BusRef[] Inputs = new BusRef[Size];
        public List<MatrixOut> Outputs = new List<MatrixOut>();
        public bool InUse { get { return Inputs.Any(i => i != null) || Outputs.Any(o => o.Name.Length > 0 || o.Socket.Length > 0 || o.Sends.Count > 0); } }
    }

    public class OutputRow
    {
        public int Mix;
        public string Name = "";
        public List<int> BoxOuts = new List<int>();
        public List<string> Sockets = new List<string>();   // output socket names (L, R)
        public bool? StereoOverride;   // set from the Outputs page; otherwise two stagebox outs = stereo
        public bool Stereo { get { return StereoOverride ?? BoxOuts.Count > 1; } }
        public string NameR = "";      // R line of a stereo mix as the list names it ("Drums R"); not written
        public string Notes = "";      // engineer notes (editable on Patch page & exported to patch sheet)

        /// <summary>The aux name the console gets: a stereo mix drops the L of its list name ("Drums L" -> "Drums").</summary>
        public string ConsoleName() { return Stereo ? StereoPairs.Stem(Name) : Name ?? ""; }
    }

    /// <summary>L / R pairs in band lists: "Keys L" + "Keys R", "OH (L)", "Gtr Left"... Joined pairs become one stereo channel or mix.</summary>
    public static class StereoPairs
    {
        static readonly Regex Side = new Regex(@"^(.*?)[\s_\-\.]*[\(\[]?\b(L|R|Left|Right|Lt|Rt|Lft|Rgt)[\)\]]?\s*$", RegexOptions.IgnoreCase);

        public static bool SideOf(string name, out string stem, out bool right)
        {
            stem = ""; right = false;
            var m = Side.Match((name ?? "").Trim());
            if (!m.Success || m.Groups[1].Value.Trim().Length == 0) return false;
            stem = m.Groups[1].Value.Trim();
            right = char.ToUpperInvariant(m.Groups[2].Value[0]) == 'R';
            return true;
        }

        /// <summary>l = "X L" and r = "X R".</summary>
        public static bool IsPair(string l, string r)
        {
            string sl, sr; bool rl, rr;
            return SideOf(l, out sl, out rl) && SideOf(r, out sr, out rr) && !rl && rr && string.Equals(sl, sr, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>"Guit L" -> "Guit"; other names unchanged.</summary>
        public static string Stem(string name)
        {
            string s; bool r;
            return SideOf(name, out s, out r) && !r ? s : (name ?? "");
        }

        /// <summary>Joins neighbouring "X L" / "X R" inputs into stereo channels; the channels after each pair move up one. Returns the pairs joined.</summary>
        public static int JoinInputs(List<InputRow> rows)
        {
            int n = 0;
            for (int i = 0; i + 1 < rows.Count; i++)
            {
                var a = rows[i]; var b = rows[i + 1];
                if (a.Stereo || b.Stereo || !IsPair(a.Name, b.Name)) continue;
                a.Stereo = true; a.NameR = b.Name;
                if (a.Socket.Length == 0) a.Socket = b.Socket.Length > 0 ? b.Socket : a.Socket;
                rows.RemoveAt(i + 1);
                for (int k = i + 1; k < rows.Count; k++) if (rows[k].Ch > a.Ch) rows[k].Ch--;
                n++;
            }
            return n;
        }

        /// <summary>Joins neighbouring L / R mixes (or the same name twice, e.g. "Bvox 1" / "Bvox 1") into stereo mixes; later mixes move up one.</summary>
        public static int JoinOutputs(List<OutputRow> rows)
        {
            int n = 0;
            for (int i = 0; i + 1 < rows.Count; i++)
            {
                var a = rows[i]; var b = rows[i + 1];
                bool same = a.Name.Trim().Length > 0 && string.Equals(a.Name.Trim(), b.Name.Trim(), StringComparison.OrdinalIgnoreCase);
                if (a.Stereo || b.Stereo || !(IsPair(a.Name, b.Name) || same)) continue;
                a.StereoOverride = true; a.NameR = b.Name;
                a.BoxOuts.AddRange(b.BoxOuts); a.BoxOuts.Sort();
                var l = a.Sockets.Count > 0 ? a.Sockets[0] : ""; var r = b.Sockets.Count > 0 ? b.Sockets[0] : "";
                a.Sockets = l.Length > 0 || r.Length > 0 ? new List<string> { l, r } : new List<string>();
                rows.RemoveAt(i + 1);
                for (int k = i + 1; k < rows.Count; k++) if (rows[k].Mix > a.Mix) rows[k].Mix--;
                n++;
            }
            return n;
        }
    }

    // ------------------------------------------------------------------ import

    public static class TableReader
    {
        public static List<string[]> Read(string path)
        {
            var ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".xlsx" || ext == ".xlsm") return ReadXlsx(path);
            if (ext == ".pdf") return PdfText.ReadTable(path);
            var text = File.ReadAllText(path, Encoding.UTF8);
            return Parse(text, ext == ".csv" ? (char?)null : null);
        }

        /// <summary>Parses pasted Excel/Sheets data (tab separated) or CSV (comma/semicolon).</summary>
        public static List<string[]> Parse(string text, char? forced)
        {
            var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            char sep = forced ?? DetectSep(lines);
            var rows = new List<string[]>();
            foreach (var l in lines)
                rows.Add(SplitCsv(l, sep));
            return rows;
        }

        static char DetectSep(string[] lines)
        {
            int tabs = 0, semis = 0, commas = 0;
            foreach (var l in lines.Take(20))
            {
                tabs += l.Count(c => c == '\t');
                semis += l.Count(c => c == ';');
                commas += l.Count(c => c == ',');
            }
            if (tabs > 0) return '\t';
            return semis > commas ? ';' : ',';
        }

        static string[] SplitCsv(string line, char sep)
        {
            var res = new List<string>();
            var sb = new StringBuilder();
            bool q = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (q)
                {
                    if (c == '"' && i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                    else if (c == '"') q = false;
                    else sb.Append(c);
                }
                else if (c == '"') q = true;
                else if (c == sep) { res.Add(sb.ToString().Trim()); sb.Clear(); }
                else sb.Append(c);
            }
            res.Add(sb.ToString().Trim());
            return res.ToArray();
        }

        /// <summary>Reads the first worksheet of an .xlsx (no Excel needed).</summary>
        public static List<string[]> ReadXlsx(string path)
        {
            var all = ReadSheets(path);
            return all.Count > 0 ? all[0].Value : new List<string[]>();
        }

        /// <summary>Every worksheet in workbook order, with its tab name.</summary>
        public static List<KeyValuePair<string, List<string[]>>> ReadSheets(string path)
        {
            var res = new List<KeyValuePair<string, List<string[]>>>();
            using (var zip = ZipFile.OpenRead(path))
            {
                var shared = SharedStrings(zip);
                var targets = new List<KeyValuePair<string, string>>();
                var wb = zip.GetEntry("xl/workbook.xml");
                var rels = zip.GetEntry("xl/_rels/workbook.xml.rels");
                if (wb != null && rels != null)
                {
                    var relMap = new Dictionary<string, string>();
                    foreach (XmlElement r in LoadXml(rels).GetElementsByTagName("Relationship"))
                        relMap[r.GetAttribute("Id")] = r.GetAttribute("Target");
                    foreach (XmlElement s in LoadXml(wb).GetElementsByTagName("sheet"))
                    {
                        string rid = s.GetAttribute("id", "http://schemas.openxmlformats.org/officeDocument/2006/relationships"), t;
                        if (relMap.TryGetValue(rid, out t))
                            targets.Add(new KeyValuePair<string, string>(s.GetAttribute("name"), t.StartsWith("/") ? t.TrimStart('/') : "xl/" + t));
                    }
                }
                if (targets.Count == 0)
                    foreach (var e in zip.Entries.Where(e => e.FullName.StartsWith("xl/worksheets/sheet") && e.FullName.EndsWith(".xml")).OrderBy(e => e.FullName.Length).ThenBy(e => e.FullName))
                        targets.Add(new KeyValuePair<string, string>(Path.GetFileNameWithoutExtension(e.FullName), e.FullName));
                foreach (var t in targets)
                {
                    var e = zip.GetEntry(t.Value);
                    if (e != null) res.Add(new KeyValuePair<string, List<string[]>>(t.Key, ReadSheet(e, shared)));
                }
            }
            return res;
        }

        static List<string> SharedStrings(ZipArchive zip)
        {
            var shared = new List<string>();
            var ss = zip.GetEntry("xl/sharedStrings.xml");
            if (ss != null)
                foreach (XmlNode si in LoadXml(ss).GetElementsByTagName("si"))
                {
                    var sb = new StringBuilder();
                    foreach (XmlNode t in ((XmlElement)si).GetElementsByTagName("t")) sb.Append(t.InnerText);
                    shared.Add(sb.ToString());
                }
            return shared;
        }

        static List<string[]> ReadSheet(ZipArchiveEntry sheet, List<string> shared)
        {
            {
                var rows = new List<string[]>();
                var sd = LoadXml(sheet);
                foreach (XmlElement row in sd.GetElementsByTagName("row"))
                {
                    int r = int.Parse(row.GetAttribute("r"));
                    while (rows.Count < r - 1) rows.Add(new string[0]);
                    var cells = new List<string>();
                    foreach (XmlElement c in row.GetElementsByTagName("c"))
                    {
                        int col = ColIndex(c.GetAttribute("r"));
                        while (cells.Count < col) cells.Add("");
                        string t = c.GetAttribute("t");
                        string v = "";
                        var vn = c.GetElementsByTagName("v");
                        if (t == "s" && vn.Count > 0) v = shared[int.Parse(vn[0].InnerText)];
                        else if (t == "inlineStr") v = c.InnerText;
                        else if (vn.Count > 0) v = vn[0].InnerText;
                        cells.Add(v.Trim());
                    }
                    rows.Add(cells.ToArray());
                }
                return rows;
            }
        }

        static XmlDocument LoadXml(ZipArchiveEntry e)
        {
            var doc = new XmlDocument();
            using (var s = e.Open()) doc.Load(s);
            return doc;
        }

        static int ColIndex(string cellRef)
        {
            int n = 0;
            foreach (char ch in cellRef)
            {
                if (!char.IsLetter(ch)) break;
                n = n * 26 + (char.ToUpperInvariant(ch) - 'A' + 1);
            }
            return n - 1;
        }
    }

    public static class ListParser
    {
        static string Cell(string[] r, int i) { return i >= 0 && i < r.Length ? (r[i] ?? "").Trim() : ""; }

        static int FindCol(string[] header, params string[] names)
        {
            for (int i = 0; i < header.Length; i++)
            {
                var h = Library.Norm(header[i]);
                foreach (var n in names) if (h == n || h.StartsWith(n)) return i;
            }
            return -1;
        }

        /// <summary>Input list columns found from the header: {channel, name, mic, notes} (-1 = none); hdr = header row or -1.</summary>
        public static int[] InputColumns(List<string[]> rows, out int hdr)
        {
            hdr = rows.FindIndex(r => r.Any(c => Regex.IsMatch(Library.Norm(c), @"^(ch|ch\.|chan|channel|nr|#|no)$"))
                                   && r.Any(c => Regex.IsMatch(Library.Norm(c), @"^(what|name|source|instrument|input|signal)")));
            if (hdr < 0) return new[] { 0, 1, 2, 3, -1 };
            var h = rows[hdr];
            var cols = new[] { FindCol(h, "ch", "chan", "channel", "nr", "#", "no"), FindCol(h, "what", "name", "source", "instrument", "input", "signal"),
                               FindCol(h, "mic", "di/mic", "mic/di", "microphone", "type"), FindCol(h, "notes", "note", "comment", "remarks", "stand"), -1 };
            // the list's own input column: stagebox / rack / patch ("SD12", "2SD5", "SD2-5", "34")
            for (int i = 0; i < h.Length && cols[4] < 0; i++)
                if (Array.IndexOf(cols, i) < 0 && Regex.IsMatch(Library.Norm(h[i]), @"^(stage ?bo|box|rack|sd|patch|socket|sb|split|d2|in ?nr|input ?nr|line ?in)")) cols[4] = i;
            return cols;
        }

        /// <summary>A list's input address -> rack and input number: "SD12" (rack 1), "12" (rack -1: from the auto patch start), "2SD5" / "SD2-5" / "2-5" / "2.5" (rack 2), "Local 3" / "L3" (rack 0). False when it is not an address.</summary>
        /// <summary>True when the channel column holds stagebox addresses ("SD1-15", "2SD22") rather than plain numbers: channels should be auto-numbered.</summary>
        public static bool ChannelsAreAddresses(List<string[]> rows, int col)
        {
            if (col < 0) return false;
            int addr = 0, num = 0, rk, n;
            foreach (var r in rows)
            {
                var t = Cell(r, col);
                if (Regex.IsMatch(t, @"^\s*\d{1,3}\s*\.?\s*$")) num++;
                else if (ParseAddress(t, out rk, out n)) addr++;
            }
            return addr > 0 && addr >= num / 4;
        }

        public static bool ParseAddress(string text, out int rack, out int n)
        {
            rack = 1; n = 0;
            var t = Regex.Replace((text ?? "").Trim().ToLowerInvariant(), @"\s+", " ");
            if (t.Length == 0) return false;
            Match m;
            if ((m = Regex.Match(t, @"^(?:local|loc|lcl|l)\s*(?:in)?\s*(\d{1,3})$")).Success) { rack = 0; return int.TryParse(m.Groups[1].Value, out n) && n > 0; }
            if ((m = Regex.Match(t, @"^(\d)\s*sd\s*(\d{1,3})$")).Success) { rack = int.Parse(m.Groups[1].Value); return int.TryParse(m.Groups[2].Value, out n) && n > 0; }
            if ((m = Regex.Match(t, @"^(?:sd|rack|r|box|sb|d2)\s*(\d)\s*[-./:]\s*(\d{1,3})$")).Success || (m = Regex.Match(t, @"^(\d)\s*[-./:]\s*(\d{1,3})$")).Success)
            { rack = int.Parse(m.Groups[1].Value); return int.TryParse(m.Groups[2].Value, out n) && n > 0; }
            if ((m = Regex.Match(t, @"^(?:sd|rack|r|box|sb)\s*#?\s*(\d{1,3})$")).Success) return int.TryParse(m.Groups[1].Value, out n) && n > 0;
            rack = -1;   // a bare number: counted from the rack auto patch starts at
            if ((m = Regex.Match(t, @"^(?:in|mic|input|#)?\s*(\d{1,3})$")).Success) return int.TryParse(m.Groups[1].Value, out n) && n > 0;
            return false;
        }

        /// <param name="cols">column override {channel, name, mic, notes} chosen by the user; null = from the header</param>
        /// <param name="renumber">auto-enumerate: channels 1, 2, 3… in list order, whatever the channel column says (addresses there still patch)</param>
        public static List<InputRow> ParseInputs(List<string[]> rows, int[] cols = null, bool renumber = false)
        {
            int hdr;
            var found = InputColumns(rows, out hdr);
            var c4 = cols ?? found;
            int cCh = c4[0], cName = c4[1], cMic = c4[2], cNotes = c4[3], cIn = c4.Length > 4 ? c4[4] : -1;
            var list = new List<InputRow>();
            for (int i = hdr + 1; i < rows.Count; i++)
            {
                var r = rows[i];
                var name = Cell(r, cName);
                if (name.Length == 0) continue;
                int ch;
                // the channel is a bare number ("12", "12."); "SD2-5" there is a stagebox address, not channel 2
                var chText = Cell(r, cCh);
                if (renumber || !int.TryParse(Regex.Match(chText, @"^\s*(\d{1,3})\s*\.?\s*$").Groups[1].Value, out ch)) ch = list.Count == 0 ? 1 : list.Last().Ch + 1;
                var listIn = Cell(r, cIn);
                int rk, n;
                if (listIn.Length == 0 && !Regex.IsMatch(chText, @"^\s*\d+\s*\.?\s*$") && ParseAddress(chText, out rk, out n)) listIn = chText;
                list.Add(new InputRow { Ch = ch, Name = name, Mic = Cell(r, cMic), Notes = Cell(r, cNotes), ListInput = listIn });
            }
            return list;
        }

        /// <summary>Output list: STAGEBOX | MIX NR | NAME. Merged cells (stereo pairs) arrive as rows with only a stagebox number.</summary>
        /// <summary>Output list columns found from the header: {stagebox out, mix nr, name} (-1 = none); hdr = header row or -1.</summary>
        public static int[] OutputColumns(List<string[]> rows, out int hdr)
        {
            hdr = rows.FindIndex(r => r.Any(c => Regex.IsMatch(Library.Norm(c), @"^(mix|aux|iem)")) || r.Any(c => Library.Norm(c) == "name"));
            int cBox = -1, cMix = 0, cName = 1;
            if (hdr >= 0)
            {
                var h = rows[hdr];
                // two-row headers ("STAGEBOX" above, "MIX NR | NAME" below): fill missing columns from the row above
                var above = hdr > 0 ? rows[hdr - 1] : new string[0];
                Func<string[], int> pick = names => { int c = FindCol(h, names); return c >= 0 ? c : FindCol(above, names); };
                cBox = pick(new[] { "stagebo", "stage", "box", "out", "socket", "sb" });
                cMix = pick(new[] { "mix", "aux", "bus", "iem", "nr" });
                cName = pick(new[] { "name", "who", "what", "musician", "description" });
                if (cMix == cBox) cMix = -1;
                if (cMix < 0) cMix = cBox >= 0 ? cBox + 1 : 0;
                if (cName < 0) cName = cMix + 1;
            }
            return new[] { cBox, cMix, cName };
        }

        /// <param name="cols">column override {stagebox out, mix nr, name} chosen by the user; null = from the header</param>
        public static List<OutputRow> ParseOutputs(List<string[]> rows, int[] cols = null)
        {
            int hdr;
            var found = OutputColumns(rows, out hdr);
            var c3 = cols ?? found;
            int cBox = c3[0], cMix = c3[1], cName = c3[2];
            // pass 1: mix rows and box-only rows (stereo pairs as merged cells leave rows holding just a socket number)
            var list = new List<OutputRow>();
            var mixAt = new List<int>();          // row index of each mix
            var boxOnly = new List<int[]>();       // {row index, socket}
            for (int i = hdr + 1; i < rows.Count; i++)
            {
                var r = rows[i];
                int box, mix;
                bool hasBox = int.TryParse(Regex.Match(Cell(r, cBox), @"^\d+").Value, out box);
                bool hasMix = int.TryParse(Regex.Match(Cell(r, cMix), @"^\d+").Value, out mix);
                var name = Cell(r, cName);
                if (hasMix && name.Length == 0 && !hasBox && cName >= 0) continue;   // a numbered line with nothing on it: an unused output
                if (hasMix || name.Length > 0)
                {
                    var cur = new OutputRow { Mix = hasMix ? mix : (list.Count + 1), Name = name };
                    if (hasBox) cur.BoxOuts.Add(box);
                    list.Add(cur); mixAt.Add(i);
                }
                else if (hasBox) boxOnly.Add(new[] { i, box });
            }
            // pass 2: each socket-only row joins the nearest mix row; ties go to the mix above (spreadsheet merged cells keep the value on top,
            // PDFs centre it between the two rows)
            foreach (var b in boxOnly)
            {
                int best = -1, dist = int.MaxValue;
                for (int m = 0; m < mixAt.Count; m++)
                {
                    int d = Math.Abs(mixAt[m] - b[0]);
                    if (d < dist || d == dist && mixAt[m] < b[0]) { dist = d; best = m; }
                }
                if (best >= 0 && dist <= 2) list[best].BoxOuts.Add(b[1]);
            }
            foreach (var o in list) o.BoxOuts.Sort();
            return list;
        }
    }

    // ------------------------------------------------------------------ rules

    public static class Analyzer
    {
        public static void Apply(InputRow r, Library lib)
        {
            var role = lib.Classify(r.Name);
            r.Role = role.Role;
            r.Hpf = role.Hpf;
            r.Eq = role.Eq;
            var mic = lib.MatchMic(r.Mic);
            var warn = new List<string>();
            if (mic != null)
            {
                r.Gain = mic.Gain;
                r.Phantom = mic.Phantom;
            }
            else
            {
                r.Gain = role.DefaultGain;
                r.Phantom = role.DefaultPhantom;
                if (r.Mic.Length == 0) warn.Add("no mic given - gain from instrument default");
                else warn.Add("unknown mic '" + r.Mic + "' - add it to mics.txt");
            }
            if (role.Role == "default") warn.Add("instrument not recognised");
            r.Check = string.Join("; ", warn);
        }

        static readonly string[] DrumKit = { "kick", "snare", "tom", "hihat", "ride", "overhead" };

        /// <summary>Second pass over a whole list for channels whose name alone was not recognised: short drum names
        /// ("IN", "OUT", "TOP", "BOT", "T1", "FT") and drum-specific mics ("kick" / "tom" in mics.txt) give the role,
        /// using the neighbouring channels as context. Only rows still at "default" are touched.</summary>
        public static int ApplyContext(List<InputRow> rows, Library lib)
        {
            int changed = 0;
            for (int pass = 0; pass < 3; pass++)   // a guess can make its neighbour's guess possible (IN/OUT → kick, then TOP/BOT → snare)
            {
                bool any = false;
                for (int i = 0; i < rows.Count; i++)
                {
                    var r = rows[i];
                    if (r.Role != "default") continue;
                    var guess = Guess(rows, i, lib);
                    if (guess == null) continue;
                    var rule = lib.Role(guess);
                    if (rule == null || rule.Role != guess) continue;
                    r.Role = rule.Role; r.Hpf = rule.Hpf; r.Eq = rule.Eq;
                    if (lib.MatchMic(r.Mic) == null) { r.Gain = rule.DefaultGain; r.Phantom = rule.DefaultPhantom; }
                    r.Check = (r.Check ?? "").Replace("instrument not recognised", "instrument guessed from mic / neighbours");
                    any = true; changed++;
                }
                if (!any) break;
            }
            return changed;
        }

        static string Guess(List<InputRow> rows, int i, Library lib)
        {
            var n = Library.Norm(rows[i].Name).Trim();
            var mic = lib.MatchMic(rows[i].Mic);
            string micRole = mic == null ? null : Regex.IsMatch(Library.Norm(mic.Desc ?? ""), @"\bkick\b") ? "kick" : Regex.IsMatch(Library.Norm(mic.Desc ?? ""), @"\btom\b") ? "tom" : null;
            bool drumsNear = false;
            for (int k = Math.Max(0, i - 2); k <= Math.Min(rows.Count - 1, i + 2); k++)
                if (k != i && Array.IndexOf(DrumKit, rows[k].Role) >= 0) drumsNear = true;
            bool kickNear = (i > 0 && rows[i - 1].Role == "kick") || (i + 1 < rows.Count && rows[i + 1].Role == "kick");

            if (Regex.IsMatch(n, @"^(in|out|inside|outside)$") && (micRole == "kick" || kickNear)) return "kick";
            if (Regex.IsMatch(n, @"^(top|bot|bott?om|btm|up|down|dn)$") && (drumsNear || kickNear)) return "snare";
            if (Regex.IsMatch(n, @"^(t|ft|rt|fl)\s*\d?$") && (drumsNear || micRole == "tom")) return "tom";
            if (n.Length <= 4 && micRole != null) return micRole;   // a short, unrecognised name on a kick / tom mic
            return null;
        }
    }

    public static class MixEngine
    {
        public const double Off = double.NegativeInfinity;

        static readonly string[] DrumRoles = { "kick", "snare", "tom", "hihat", "ride", "overhead", "trig" };
        static readonly string[] HornRoles = { "sax", "trombone", "trumpet" };

        static readonly Dictionary<string, double> Base = new Dictionary<string, double>
        {
            {"vocal",-10},{"kick",-12},{"snare",-14},{"tom",-20},{"hihat",-22},{"ride",-24},{"overhead",-18},{"trig",-20},
            {"perc",-18},{"bass",-12},{"synth",-14},{"guitar",-14},{"acgtr",-14},{"keys",-14},{"accordion",-14},{"banjo",-14},
            {"sax",-14},{"trombone",-14},{"trumpet",-14},{"wind",-14},{"playback",-14},{"talkback",-10},{"default",-16},
            {"click",Off},{"timecode",Off}
        };

        public enum Kind { Drummer, DrumSub, Bass, Guitar, Keys, Horn, Wedge, Person }

        public static Kind ClassifyAux(string auxName, Library lib, out string role, out string number, out List<string> tokens)
        {
            var n = Library.Norm(auxName);
            role = ""; number = ""; tokens = new List<string>();
            var num = Regex.Match(n, @"(\d+)\s*$");
            if (num.Success) number = num.Groups[1].Value;
            if (Regex.IsMatch(n, @"drum|\bdr\b|drm") && Regex.IsMatch(n, @"sub|shaker|thump")) return Kind.DrumSub;
            if (Regex.IsMatch(n, @"drum|\bdr\b|drm")) return Kind.Drummer;
            if (Regex.IsMatch(n, @"wedge|monitor|\bwdg|fill|side")) return Kind.Wedge;
            if (Regex.IsMatch(n, @"bass|\bbas\b")) return Kind.Bass;
            if (Regex.IsMatch(n, @"gtr|guit|gitar")) return Kind.Guitar;
            if (Regex.IsMatch(n, @"key|piano|klav")) return Kind.Keys;
            if (Regex.IsMatch(n, @"\bsax")) { role = "sax"; return Kind.Horn; }
            if (Regex.IsMatch(n, @"tromb|tbn")) { role = "trombone"; return Kind.Horn; }
            if (Regex.IsMatch(n, @"trump|trimit|tpt|trp")) { role = "trumpet"; return Kind.Horn; }
            tokens = Regex.Split(n, @"[^a-z0-9]+").Where(t => t.Length >= 3 && !Regex.IsMatch(t, @"^\d+$") && t != "iem" && t != "mix").ToList();
            return Kind.Person;
        }

        static string Number(string name)
        {
            var m = Regex.Match(Library.Norm(name), @"(\d+)\s*$");
            return m.Success ? m.Groups[1].Value : "";
        }

        static bool Has(string[] arr, string s) { return Array.IndexOf(arr, s) >= 0; }

        /// <summary>Returns send levels in dB [input index, mix index]; Off = send switched off.</summary>
        public static double[,] Generate(List<InputRow> inputs, List<OutputRow> mixes, Library lib)
        {
            var res = new double[inputs.Count, mixes.Count];
            for (int m = 0; m < mixes.Count; m++)
            {
                string auxRole, auxNum; List<string> tokens;
                var kind = ClassifyAux(mixes[m].Name, lib, out auxRole, out auxNum, out tokens);
                for (int i = 0; i < inputs.Count; i++)
                {
                    var inp = inputs[i];
                    var role = inp.Role;
                    var nameN = Library.Norm(inp.Name);
                    double lvl;
                    if (!Base.TryGetValue(role, out lvl)) lvl = Base["default"];
                    bool own = false;

                    switch (kind)
                    {
                        case Kind.Drummer:
                            if (Has(DrumRoles, role)) { lvl = (role == "kick" || role == "snare") ? -2 : role == "trig" ? -8 : -5; }
                            if (role == "click") lvl = 0;
                            if (role == "bass" || role == "synth") lvl = -6;
                            break;
                        case Kind.DrumSub:
                            lvl = role == "kick" ? 0 : (role == "bass" || role == "synth") ? -6 : role == "tom" ? -10 : Off;
                            break;
                        case Kind.Bass:
                            if (role == "bass") own = true;
                            if (role == "kick") lvl = -4;
                            if (role == "snare") lvl = -10;
                            if (role == "hihat") lvl = -14;
                            if (role == "click") lvl = -12;
                            break;
                        case Kind.Guitar:
                            if (role == "guitar" || role == "acgtr") own = true;
                            if (role == "snare") lvl = -10;
                            break;
                        case Kind.Keys:
                            if (role == "keys" || role == "synth") own = true;
                            break;
                        case Kind.Horn:
                            if (role == auxRole && (auxNum == "" || Number(inp.Name) == "" || Number(inp.Name) == auxNum)) own = true;
                            else if (Has(HornRoles, role)) lvl = -8;
                            break;
                        case Kind.Wedge:
                            lvl = role == "vocal" ? -6 : role == "talkback" ? -10 : Off;
                            break;
                        case Kind.Person:
                            if (tokens.Count > 0 && tokens.Any(t => Regex.IsMatch(nameN, @"\b" + Regex.Escape(t) + @"\b"))) own = true;
                            else if (role == "vocal") lvl = -8;
                            break;
                    }
                    if (own) lvl = Math.Max(lvl, -2);
                    if (role == "timecode") lvl = Off;
                    res[i, m] = lvl;
                }
            }
            return res;
        }
    }

    // ------------------------------------------------------------------ patch

    /// <summary>Assigns rack sockets (from the template session) to inputs and outputs.</summary>
    public static class Patcher
    {
        static int Rack(string n) { int c = n.IndexOf(':'), r; return c > 0 && int.TryParse(n.Substring(0, c), out r) ? r : 99; }
        static int RackOrder(string n) { int r = Rack(n); return r == 0 ? 98 : r; }   // local I/O after the racks

        static int InKind(string n)
        {
            var s = n.ToLowerInvariant();
            return s.Contains(":mic") ? 0 : s.Contains("line") ? 1 : s.Contains("aes") ? 2 : 3;
        }

        static int OutKind(string n)
        {
            var s = n.ToLowerInvariant();
            return s.Contains("line") ? 0 : s.Contains("aes") ? 1 : s.Contains("aviom") ? 3 : 2;
        }

        /// <summary>Mic sockets of every rack first (rack 1, 2, 3 ..., local last), then line inputs, then AES.</summary>
        public static List<SocketInfo> InputOrder(List<SocketInfo> all)
        {
            return all.OrderBy(s => InKind(s.Name)).ThenBy(s => RackOrder(s.Name)).ThenBy(s => s.Type).ThenBy(s => s.Index).ToList();
        }

        /// <summary>Line outputs of every rack first, then AES, then Aviom.</summary>
        public static List<SocketInfo> OutputOrder(List<SocketInfo> all)
        {
            return all.OrderBy(s => OutKind(s.Name)).ThenBy(s => RackOrder(s.Name)).ThenBy(s => s.Type).ThenBy(s => s.Index).ToList();
        }

        /// <summary>Channel n goes to the (n-1)th socket after <paramref name="start"/> in <paramref name="order"/>, moved on by one for every
        /// stereo channel before it (its R leg takes the next socket), so channels after a stereo pair do not land on its R socket.</summary>
        public static void AutoInputs(List<InputRow> inputs, List<SocketInfo> order, int start)
        {
            foreach (var r in inputs)
            {
                int k = Math.Max(0, start) + r.Ch - 1 + StereoBefore(inputs, r.Ch);
                r.Socket = k >= 0 && k < order.Count ? order[k].Name : "";
                var s = FromAddress(r.ListInput, order, start);
                if (s.Length > 0) r.Socket = s;
            }
        }

        /// <summary>Stereo channels numbered below <paramref name="ch"/>: each one's R leg uses a socket of its own.</summary>
        public static int StereoBefore(IEnumerable<InputRow> inputs, int ch) { return inputs.Count(x => x.Stereo && x.Ch >= 1 && x.Ch < ch); }

        /// <summary>The socket a list address names ("2SD5" -> rack 2's fifth input), or "" when it names none that exists.</summary>
        public static string FromAddress(string address, List<SocketInfo> order, int start)
        {
            int rack, n;
            if (!ListParser.ParseAddress(address, out rack, out n)) return "";
            if (rack < 0) { int k = Math.Max(0, start) + n - 1; return k < order.Count ? order[k].Name : ""; }
            var onRack = order.Where(o => o.Name.StartsWith(rack + ":")).ToList();
            return n - 1 < onRack.Count ? onRack[n - 1].Name : "";
        }

        /// <summary>Stagebox output n (from the list) goes to the (n-1)th socket after <paramref name="start"/>; mixes without numbers take the next free ones.</summary>
        public static void AutoOutputs(List<OutputRow> outs, List<SocketInfo> order, int start)
        {
            start = Math.Max(0, start);
            var used = new HashSet<int>();
            foreach (var o in outs) foreach (var b in o.BoxOuts) used.Add(b);
            int next = 1;
            foreach (var o in outs)
            {
                var nums = o.BoxOuts.Count > 0 ? new List<int>(o.BoxOuts) : new List<int>();
                int want = o.Stereo ? 2 : 1;
                while (nums.Count < want) { while (used.Contains(next)) next++; used.Add(next); nums.Add(next); }
                o.Sockets = nums.Take(want).Select(b => start + b - 1 < order.Count && b > 0 ? order[start + b - 1].Name : "").ToList();
            }
        }

        public static List<PatchLine> Lines(List<InputRow> inputs, List<OutputRow> outs)
        {
            var list = new List<PatchLine>();
            foreach (var r in inputs)
            {
                var note = r.Notes ?? "";
                if ((r.Role == "playback" || r.Role == "click" || r.Role == "timecode" || Regex.IsMatch(Library.Norm(note), "interface")) && note.IndexOf("line level", StringComparison.OrdinalIgnoreCase) < 0)
                    note = note.Length > 0 ? note + "; line level" : "line level";
                list.Add(new PatchLine { What = "In " + r.Ch + "  " + r.Name, Socket = r.Socket, Gain = r.Gain, Phantom = r.Phantom, Note = note });
            }
            foreach (var o in outs)
                for (int k = 0; k < (o.Stereo ? 2 : 1); k++)
                    list.Add(new PatchLine { What = "Aux " + o.Mix + (o.Stereo ? (k == 0 ? " L" : " R") : "") + "  " + o.Name, Socket = k < o.Sockets.Count ? o.Sockets[k] : "", Output = true, Note = o.Notes ?? "" });
            // the same socket twice is a mistake (one preamp, one gain)
            foreach (var g in list.Where(l => l.Socket.Length > 0).GroupBy(l => (l.Output ? "o" : "i") + l.Socket).Where(g => g.Count() > 1))
                foreach (var l in g) l.Note = (l.Note.Length > 0 ? l.Note + "; " : "") + "socket used twice";
            return list;
        }
    }

    public class PatchLine
    {
        public string What = "", Socket = "", Note = "";
        public double Gain; public bool Phantom, Output;
    }
}
