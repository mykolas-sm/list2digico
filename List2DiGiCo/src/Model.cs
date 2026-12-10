using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace List2DiGiCo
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

        /// <summary>The name the console gets: a stereo channel drops the L of its list name ("Guit L" -> "Guit"), and a pair
        /// joined R first ("Keys R" + "Keys L") gets the shared part too.</summary>
        public string ConsoleName()
        {
            return Stereo ? StereoPairs.Joined(Name, NameR) : Name ?? "";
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
        static readonly Regex Side = new Regex(@"^(.*?)[\s_\-\.]*[\(\[]?\b(L|R|Left|Right|Lt|Rt|Lft|Rgt)[\)\]]?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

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

        /// <summary>Console name of a joined pair: the shared part when the two lines are the L and R of one source, in either order
        /// ("Keys R" + "Keys L" -> "Keys"); otherwise as Stem.</summary>
        public static string Joined(string name, string nameR)
        {
            string a, b; bool ra, rb;
            if (SideOf(name, out a, out ra) && SideOf(nameR, out b, out rb) && ra != rb && string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return a;
            return Stem(name);
        }

        /// <summary>l = "X R" and r = "X L": a pair listed R first.</summary>
        public static bool IsReversedPair(string l, string r) { return IsPair(r, l); }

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
            var b = ReadShared(path);
            // by content, not name: a dropped .xls / .docx / .ods / image used to come through the text reader as rows of garbage
            if (StartsWith(b, 0x50, 0x4B, 0x03, 0x04)) return ReadXlsx(path);   // a workbook under another name (.docx / .ods get ReadSheets' message)
            if (StartsWith(b, 0x25, 0x50, 0x44, 0x46)) return PdfText.ReadTable(path);   // "%PDF"
            var name = Path.GetFileName(path);
            if (StartsWith(b, 0xD0, 0xCF, 0x11, 0xE0))
                throw new InvalidDataException(name + " is an old Office 97-2003 file (.xls / .doc). Open it and save it as .xlsx (Excel) or CSV, then import that.");
            bool utf16 = StartsWith(b, 0xFF, 0xFE) || StartsWith(b, 0xFE, 0xFF);
            if (!utf16 && Array.IndexOf(b, (byte)0, 0, Math.Min(b.Length, 8192)) >= 0)
                throw new InvalidDataException(name + " isn't a list this app can read. Use a PDF, an Excel .xlsx, or a CSV / text export.");
            var text = DecodeText(b);
            return Parse(text, ext == ".csv" ? (char?)null : null);
        }

        /// <summary>All bytes of a file another program still has open (Excel keeps an open list locked for writing; a plain read then fails).</summary>
        public static byte[] ReadShared(string path)
        {
            using (var f = OpenShared(path))
            using (var m = new MemoryStream())
            {
                f.CopyTo(m);
                return m.ToArray();
            }
        }

        public static FileStream OpenShared(string path)
        {
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        }

        /// <summary>Puts a finished temp file in place of path in one step: a crash or a locked file never leaves the old one deleted or half written.</summary>
        public static void ReplaceWith(string tmp, string path)
        {
            try { if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path); }
            finally { if (File.Exists(tmp)) try { File.Delete(tmp); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }

        public static void WriteLinesSafe(string path, IEnumerable<string> lines)
        {
            var tmp = path + ".tmp";
            File.WriteAllLines(tmp, lines);
            ReplaceWith(tmp, path);
        }

        /// <summary>The file is a zip (an .xlsx saved or renamed under another extension).</summary>
        public static bool IsZip(string path)
        {
            var b = new byte[4];
            using (var f = OpenShared(path)) { int n = 0, k; while (n < 4 && (k = f.Read(b, n, 4 - n)) > 0) n += k; if (n < 4) return false; }
            return StartsWith(b, 0x50, 0x4B, 0x03, 0x04);
        }

        static bool StartsWith(byte[] b, params int[] sig)
        {
            if (b.Length < sig.Length) return false;
            for (int i = 0; i < sig.Length; i++) if (b[i] != sig[i]) return false;
            return true;
        }

        /// <summary>Text file bytes to a string: BOM (UTF-8 / UTF-16) when there is one, else UTF-8 when the bytes are valid UTF-8,
        /// else the system's ANSI code page, which is what Excel's plain "CSV (Comma delimited)" writes (accented letters would otherwise be lost).</summary>
        public static string DecodeText(byte[] b)
        {
            if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) return Encoding.UTF8.GetString(b, 3, b.Length - 3);
            if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE) return Encoding.Unicode.GetString(b, 2, b.Length - 2);
            if (b.Length >= 2 && b[0] == 0xFE && b[1] == 0xFF) return Encoding.BigEndianUnicode.GetString(b, 2, b.Length - 2);
            try { return new UTF8Encoding(false, true).GetString(b); }
            catch (DecoderFallbackException) { }
            var enc = AnsiEncoding();
            var s = enc.GetString(b);
            // a Baltic (Windows-1257) list read on a Western (1252) PC: its s-caron / z-caron land on Icelandic-only eth / thorn,
            // which real Western lists don't have (escapes: the legacy CLI compiler mangles non-ASCII source)
            if (enc.CodePage == 1252 && s.IndexOfAny(new[] { (char)0xF0, (char)0xFE, (char)0xD0, (char)0xDE }) >= 0)
                try { return Encoding.GetEncoding(1257).GetString(b); } catch { }
            return s;
        }

        static Encoding AnsiEncoding()
        {
            // .NET Core / 5+ only knows the legacy code pages once their provider is registered (the .NET Framework CLI has them built in)
            try
            {
                var t = Type.GetType("System.Text.CodePagesEncodingProvider, System.Text.Encoding.CodePages");
                var inst = t == null ? null : t.GetProperty("Instance").GetValue(null) as EncodingProvider;
                if (inst != null) Encoding.RegisterProvider(inst);
            }
            catch { }
            int cp = System.Globalization.CultureInfo.CurrentCulture.TextInfo.ANSICodePage;
            if (cp != 65001) try { return Encoding.GetEncoding(cp); } catch { }   // 65001 = UTF-8, which just failed
            try { return Encoding.GetEncoding(1252); }
            catch { return Encoding.GetEncoding("iso-8859-1"); }
        }

        /// <summary>Parses pasted Excel/Sheets data (tab separated) or CSV (comma/semicolon).</summary>
        public static List<string[]> Parse(string text, char? forced)
        {
            var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            char sep = forced ?? DetectSep(lines);
            var cuts = sep == ' ' ? AlignedCuts(lines) : null;
            var rows = new List<string[]>();
            for (int i = 0; i < lines.Length; i++)
            {
                // Excel writes a cell with line breaks (Alt+Enter, common in Notes) as one quoted value over several lines;
                // read on to the closing quote, but only for a quote that opens a field, and give up (line by line, as before)
                // if it doesn't close within 20 lines: a stray inch mark (Wedge 15") must not swallow the rest of the list
                string rec = lines[i];
                int j = i;
                while (QuoteOpen(rec, sep) && j + 1 < lines.Length && j - i < 20) rec += "\n" + lines[++j];
                if (j > i && QuoteOpen(rec, sep)) { rec = lines[i]; j = i; }
                if (sep == '|')
                {
                    // markdown / ASCII table pasted from an email or a chat: drop the outer bars and the |---|---| rule rows
                    var tr = rec.Trim();
                    if (Regex.IsMatch(tr, @"^[\s|:+=-]+$")) { i = j; continue; }
                    rec = tr.Trim('|');
                }
                rows.Add(sep == ' ' ? SplitAligned(rec, cuts) : SplitCsv(rec, sep));
                i = j;
            }
            return rows;
        }

        /// <summary>Column starts of a space-aligned list: positions after a run of 2+ columns that are blank on every line.
        /// Null when the lines are not lined up (each line is then split at its own wide gaps).</summary>
        static List<int> AlignedCuts(string[] lines)
        {
            var ls = lines.Select(l => l.TrimEnd()).Where(l => l.Length > 0).ToList();
            if (ls.Count < 2) return null;
            int w = ls.Max(l => l.Length), run = 0;
            var cuts = new List<int> { 0 };
            for (int c = 0; c < w; c++)
            {
                bool blank = ls.All(l => c >= l.Length || l[c] == ' ');
                if (blank) run++;
                else { if (run >= 2 && c - run > 0) cuts.Add(c); run = 0; }
            }
            // lined-up columns must give at least as many cells as the widest line split at its gaps, or they are not real
            int most = ls.Max(l => Regex.Split(l.Trim(), @"\s{2,}").Length);
            return cuts.Count >= most && cuts.Count > 1 ? cuts : null;
        }

        static string[] SplitAligned(string line, List<int> cuts)
        {
            if (cuts == null) return Regex.Split(line.Trim(), @"\s{2,}");
            var res = new string[cuts.Count];
            for (int k = 0; k < cuts.Count; k++)
            {
                int a = Math.Min(cuts[k], line.Length), b = k + 1 < cuts.Count ? Math.Min(cuts[k + 1], line.Length) : line.Length;
                res[k] = line.Substring(a, b - a).Trim();
            }
            return res;
        }

        /// <summary>The text ends inside a quoted field that opened at the start of a field.</summary>
        static bool QuoteOpen(string s, char sep)
        {
            bool q = false, start = true;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (q)
                {
                    if (c == '"' && i + 1 < s.Length && s[i + 1] == '"') i++;
                    else if (c == '"') { q = false; start = false; }
                }
                else if (c == '"' && start) q = true;
                else if (c == sep) start = true;
                else if (c != ' ' && c != '\t') start = false;
            }
            return q;
        }

        static char DetectSep(string[] lines)
        {
            int tabs = 0, semis = 0, commas = 0, tabLines = 0, n = 0, pipes = 0, pipeLines = 0, gapLines = 0, commaLines = 0;
            foreach (var l in lines.Where(x => x.Trim().Length > 0).Take(20))
            {
                int t = l.Count(c => c == '\t');
                tabs += t; if (t > 0) tabLines++; n++;
                semis += l.Count(c => c == ';');
                commas += l.Count(c => c == ',');
                int p = l.Count(c => c == '|'); pipes += p; if (p >= 2) pipeLines++;
                // two wide gaps, or one after a channel number: a names-only list typed with a double space ("Kick  In") is not columns
                if (Regex.IsMatch(l.Trim(), @"\S {2,}\S.* {2,}\S|^\d+[a-z]?\.? {2,}\S", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) gapLines++;
                if (l.Contains(',') || l.Contains(';')) commaLines++;
            }
            // "| Ch | Name | Mic |" (markdown) and columns lined up with spaces (copied from a plain-text email)
            if (pipeLines * 2 >= n && pipes > commas + semis && tabLines * 2 < n) return '|';
            if (tabLines == 0 && commaLines * 2 < n && gapLines * 2 >= n) return ' ';
            // tab wins when it is the file's layout, not one stray tab typed into a cell of a CSV (that put whole rows into the name)
            if (tabs > 0 && (tabLines * 2 >= n || tabs >= commas + semis)) return '\t';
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
                // a quote opens a quoted value only at the start of a field; mid-field it's an inch mark ("Wedge 15\"") that
                // used to swallow the rest of the row, and the short row then ended the whole input list there
                else if (c == '"' && sb.ToString().Trim().Length == 0) { sb.Clear(); q = true; }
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
            // a renamed CSV or a half-downloaded file otherwise surfaces as a raw zip / XML error
            try { return ReadSheetsRaw(path); }
            catch (InvalidDataException ex) { throw new InvalidDataException(Path.GetFileName(path) + " isn't a readable Excel workbook (" + ex.Message + "). Save it again from Excel as .xlsx, or export it as CSV.", ex); }
            catch (XmlException ex) { throw new InvalidDataException(Path.GetFileName(path) + " has a damaged sheet (" + ex.Message + "). Save it again from Excel as .xlsx, or export it as CSV.", ex); }
        }

        static List<KeyValuePair<string, List<string[]>>> ReadSheetsRaw(string path)
        {
            var res = new List<KeyValuePair<string, List<string[]>>>();
            using (var zip = new ZipArchive(new MemoryStream(ReadShared(path)), ZipArchiveMode.Read))
            {
                var shared = SharedStrings(zip);
                var dates = DateStyles(zip);
                var targets = new List<KeyValuePair<string, string>>();
                var wb = zip.GetEntry("xl/workbook.xml");
                var rels = zip.GetEntry("xl/_rels/workbook.xml.rels");
                if (wb != null && rels != null)
                {
                    var relMap = new Dictionary<string, string>();
                    foreach (XmlElement r in LoadXml(rels).GetElementsByTagName("Relationship", "*"))
                        relMap[r.GetAttribute("Id")] = r.GetAttribute("Target");
                    var all = LoadXml(wb).GetElementsByTagName("sheet", "*").Cast<XmlElement>().ToList();
                    // a hidden sheet (lookup lists for drop-downs, an old version of the list) is not part of the list
                    if (all.Any(s => !Hidden(s))) all = all.Where(s => !Hidden(s)).ToList();
                    foreach (XmlElement s in all)
                    {
                        string rid = s.GetAttribute("id", "http://schemas.openxmlformats.org/officeDocument/2006/relationships"), t;
                        if (relMap.TryGetValue(rid, out t))
                            targets.Add(new KeyValuePair<string, string>(s.GetAttribute("name"), t.StartsWith("/") ? t.TrimStart('/') : "xl/" + Regex.Replace(t.Replace('\\', '/'), @"^(\./)+", "")));
                    }
                }
                // links that lead nowhere (an exporter's odd paths) must not lose the whole workbook: read the worksheets in order
                if (targets.All(x => zip.GetEntry(x.Value) == null))
                    foreach (var e in zip.Entries.Where(e => e.FullName.StartsWith("xl/worksheets/sheet") && e.FullName.EndsWith(".xml")).OrderBy(e => e.FullName.Length).ThenBy(e => e.FullName))
                        targets.Add(new KeyValuePair<string, string>(Path.GetFileNameWithoutExtension(e.FullName), e.FullName));
                // a LibreOffice .ods, a Word .docx or a Numbers file is a zip too: say what it is instead of importing nothing
                if (targets.Count == 0)
                    throw new InvalidDataException(zip.GetEntry("content.xml") != null ? "it is an OpenDocument (LibreOffice) file" : zip.GetEntry("word/document.xml") != null ? "it is a Word document" : "it has no worksheets");
                foreach (var t in targets)
                {
                    var e = zip.GetEntry(t.Value);
                    if (e != null) res.Add(new KeyValuePair<string, List<string[]>>(t.Key, ReadSheet(e, shared, dates)));
                }
            }
            return res;
        }

        static bool Hidden(XmlElement sheet) { var st = sheet.GetAttribute("state"); return st == "hidden" || st == "veryHidden"; }

        static List<string> SharedStrings(ZipArchive zip)
        {
            var shared = new List<string>();
            var ss = zip.GetEntry("xl/sharedStrings.xml");
            if (ss != null)
                foreach (XmlNode si in LoadXml(ss).GetElementsByTagName("si", "*")) shared.Add(Text((XmlElement)si));
            return shared;
        }

        /// <summary>The text runs of a string item, without the phonetic reading (rPh) a Japanese Excel adds to each name.</summary>
        static string Text(XmlElement si)
        {
            var sb = new StringBuilder();
            foreach (XmlNode t in si.GetElementsByTagName("t", "*"))
                if (t.ParentNode == null || t.ParentNode.LocalName != "rPh") sb.Append(t.InnerText);
            return sb.ToString();
        }

        /// <summary>Cell style indexes whose number format is a date: Excel turns a typed stereo pair "7-8" into 8 July.</summary>
        static HashSet<int> DateStyles(ZipArchive zip)
        {
            var res = new HashSet<int>();
            var e = zip.GetEntry("xl/styles.xml");
            if (e == null) return res;
            try
            {
                var doc = LoadXml(e);
                var custom = new Dictionary<int, string>();
                foreach (XmlElement f in doc.GetElementsByTagName("numFmt", "*"))
                {
                    int id;
                    if (int.TryParse(f.GetAttribute("numFmtId"), out id)) custom[id] = f.GetAttribute("formatCode");
                }
                var xfs = doc.GetElementsByTagName("cellXfs", "*");
                if (xfs.Count == 0) return res;
                int k = 0;
                foreach (XmlNode n in xfs[0].ChildNodes)
                {
                    var x = n as XmlElement;
                    if (x == null || x.LocalName != "xf") continue;
                    int id; string code;
                    if (int.TryParse(x.GetAttribute("numFmtId"), out id)
                        && (id >= 14 && id <= 17 || custom.TryGetValue(id, out code) && Regex.IsMatch(Regex.Replace(code, "\"[^\"]*\"|\\[[^\\]]*\\]", ""), "[dmy]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) && !Regex.IsMatch(code, "[hs]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)))
                        res.Add(k);
                    k++;
                }
            }
            catch (XmlException) { }
            return res;
        }

        static List<string[]> ReadSheet(ZipArchiveEntry sheet, List<string> shared, HashSet<int> dates)
        {
            {
                var rows = new List<string[]>();
                var sd = LoadXml(sheet);
                // hidden rows and columns (unused channels, filtered-out rows, helper columns) are not what the user sees: read them as blank
                var hiddenCols = new HashSet<int>();
                foreach (XmlElement hc in sd.GetElementsByTagName("col", "*"))
                {
                    int lo, hi;
                    if ((hc.GetAttribute("hidden") == "1" || hc.GetAttribute("hidden") == "true") && int.TryParse(hc.GetAttribute("min"), out lo) && int.TryParse(hc.GetAttribute("max"), out hi))
                        for (int k = Math.Max(lo, 1); k <= Math.Min(hi, 16384); k++) hiddenCols.Add(k - 1);
                }
                foreach (XmlElement row in sd.GetElementsByTagName("row", "*"))
                {
                    // "r" is optional (some exporters leave it out): then the row follows the previous one
                    int r;
                    if (!int.TryParse(row.GetAttribute("r"), out r) || r < 1) r = rows.Count + 1;
                    // one blank row stands for a long gap (a formatted row far down the sheet must not add a million blanks)
                    if (r - 1 - rows.Count > 1000) rows.Add(new string[0]);
                    else while (rows.Count < r - 1) rows.Add(new string[0]);
                    var cells = new List<string>();
                    if (row.GetAttribute("hidden") == "1" || row.GetAttribute("hidden") == "true") { rows.Add(new string[0]); continue; }
                    foreach (XmlElement c in row.GetElementsByTagName("c", "*"))
                    {
                        int col = ColIndex(c.GetAttribute("r"));
                        while (cells.Count < col) cells.Add("");
                        string t = c.GetAttribute("t");
                        string v = "";
                        var vn = c.GetElementsByTagName("v", "*");
                        int si;
                        if (t == "s" && vn.Count > 0) v = int.TryParse(vn[0].InnerText, out si) && si >= 0 && si < shared.Count ? shared[si] : "";
                        else if (t == "inlineStr") v = Text(c);
                        else if (t == "e") v = "";     // a formula error (#N/A from a VLOOKUP, #REF!) is no value
                        else if (vn.Count > 0) v = vn[0].InnerText;
                        // a date whose day and month are neighbours was typed as a stereo pair ("7-8" / "8/7" became 8 July): give the pair back
                        int st; double serial;
                        if (t.Length == 0 && int.TryParse(c.GetAttribute("s"), out st) && dates.Contains(st)
                            && double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out serial) && serial >= 1 && serial < 2958466)
                        {
                            var d = DateTime.FromOADate(serial);
                            if (Math.Abs(d.Day - d.Month) == 1) v = Math.Min(d.Day, d.Month) + "-" + Math.Max(d.Day, d.Month);
                        }
                        cells.Add(hiddenCols.Contains(cells.Count) ? "" : v.Trim());
                    }
                    rows.Add(cells.ToArray());
                }
                // a cell merged down over several rows ("Keys" | "DI" over channels 7 and 8) belongs to each of those rows;
                // a merge across columns only (a title over the table) stays in its first cell
                foreach (XmlElement mc in sd.GetElementsByTagName("mergeCell", "*"))
                {
                    var m = Regex.Match(mc.GetAttribute("ref") ?? "", @"^([A-Z]+)(\d+):[A-Z]+(\d+)$");
                    int r1, r2, col = m.Success ? ColIndex(m.Groups[1].Value + "1") : -1;
                    if (col < 0 || !int.TryParse(m.Groups[2].Value, out r1) || !int.TryParse(m.Groups[3].Value, out r2) || r1 < 1 || r2 > rows.Count || r2 - r1 > 50) continue;
                    var top = rows[r1 - 1];
                    if (col >= top.Length || top[col].Length == 0) continue;
                    for (int k = r1; k < r2; k++)
                    {
                        var cells = rows[k].ToList();
                        if (cells.Count == 0) continue;     // a hidden row stays blank
                        while (cells.Count <= col) cells.Add("");
                        if (cells[col].Length == 0) cells[col] = top[col];
                        rows[k] = cells.ToArray();
                    }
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

        /// <summary>Column of a cell reference ("C7" -> 2); -1 (the cell goes in the next column) when it is missing or past Excel's last
        /// column XFD: a damaged "ZZZZZ1" would otherwise pad the row with millions of cells.</summary>
        static int ColIndex(string cellRef)
        {
            int n = 0;
            foreach (char ch in cellRef ?? "")
            {
                char u = char.ToUpperInvariant(ch);
                if (u < 'A' || u > 'Z') break;
                n = n * 26 + (u - 'A' + 1);
                if (n > 16384) return -1;
            }
            return n - 1;
        }
    }

    /// <summary>Header words, one table for spreadsheets / CSV (ListParser) and the PDF column picker (PdfLayout), so a header reads the same in both.</summary>
    public static class HeaderWords
    {
        static readonly Regex Channel = new Regex(@"^(ch|chan|channel|kanal|canal|nr|no|#)\.? ?#?$");
        static readonly Regex Name = new Regex(@"^(name|what|source|sour|inst|signal|quelle|fuente|nom\b)|\bname\b");
        static readonly Regex Mic = new Regex(@"^(mic|mikro|micro|di\b|di/|type)");
        static readonly Regex Notes = new Regex(@"^(notes?|comments?|remarks?|stand|info|bemerk)");
        static readonly Regex Box = new Regex(@"^(stage|box|rack|sd|patch|socket|sb|split|d2|in ?nr|input ?nr|line ?in|inputs?$|in$)");
        static readonly Regex OutMix = new Regex(@"^(mix|aux|bus|iem|nr|no\.?$|#)");
        static readonly Regex OutName = new Regex(@"^(name|who|what|musician|description|function|destination|source|for\b)");
        static readonly Regex OutBox = new Regex(@"^(stage|box|out|socket|sb|rack|patch|split)");

        static string Key(string cell) { var h = Library.Norm(cell).Replace(" / ", "/"); return h.Length > 24 ? "" : h; }

        /// <summary>Input header cell: 0 channel, 1 name, 2 mic, 3 notes, 4 stagebox input ("Input" alone too); -1 nothing known.</summary>
        public static int Input(string cell)
        {
            var h = Key(cell);
            if (h.Length == 0) return -1;
            if (Name.IsMatch(h)) return 1;
            if (Channel.IsMatch(h)) return 0;
            if (Mic.IsMatch(h)) return 2;
            if (Notes.IsMatch(h)) return 3;
            if (Box.IsMatch(h)) return 4;
            return -1;
        }

        /// <summary>Output header cell: 0 stagebox out, 1 mix, 2 name; -1 nothing known.</summary>
        public static int Output(string cell)
        {
            var h = Key(cell);
            if (h.Length == 0) return -1;
            if (OutMix.IsMatch(h)) return 1;
            if (OutName.IsMatch(h)) return 2;
            if (OutBox.IsMatch(h)) return 0;
            return -1;
        }
    }

    public static class ListParser
    {
        // a line break inside a cell (Excel Alt+Enter, a quoted CSV field) reads as a space: names are one line on the console
        // a spreadsheet formula error saved into a CSV ("#N/A" from a VLOOKUP) is no value
        static string Cell(string[] r, int i) { var v = i >= 0 && i < r.Length ? Regex.Replace((r[i] ?? "").Trim(), @"\s*[\r\n]+\s*", " ") : ""; return Regex.IsMatch(v, @"^#(N/A|REF!|VALUE!|DIV/0!|NAME\?|NULL!|NUM!)$") ? "" : v; }

        /// <summary>At least half the filled cells of the column are bare numbers ("12", "12."); true for an empty column (keeps the old layout).</summary>
        static bool MostlyNumbers(List<string[]> rows, int col)
        {
            int filled = 0, numbered = 0;
            foreach (var r in rows) { var t = Cell(r, col); if (t.Length == 0) continue; filled++; if (Regex.IsMatch(t, @"^\s*\d{1,3}\s*\.?\s*$")) numbered++; }
            return filled == 0 || numbered * 2 >= filled;
        }

        /// <summary>First column whose header names the field (HeaderWords); -1 none.</summary>
        static int FindField(string[] header, int field, Func<string, int> fieldOf)
        {
            for (int i = 0; i < header.Length; i++) if (fieldOf(header[i]) == field) return i;
            return -1;
        }

        static bool IsInputWord(string c) { return Regex.IsMatch(Library.Norm(c), @"^inputs?$"); }

        /// <summary>Input list columns found from the header: {channel, name, mic, notes} (-1 = none); hdr = header row or -1.</summary>
        public static int[] InputColumns(List<string[]> rows, out int hdr)
        {
            hdr = rows.FindIndex(r => r.Any(c => HeaderWords.Input(c) == 0) && r.Any(c => HeaderWords.Input(c) == 1 || IsInputWord(c)));
            if (hdr < 0)
            {
                // no header: "12 | Kick | Beta 91"; but a pasted column of names (or name | mic) has no numbers: name first, numbered in order
                if (!MostlyNumbers(rows, 0)) return new[] { -1, 0, 1, 2, -1 };
                // a header in other words ("Input | Instrument | Mic/DI", "Kanal | Instrument | Mikrofon"): the first row, without a number, naming a mic or name column
                hdr = rows.FindIndex(r => r.Count(c => !string.IsNullOrWhiteSpace(c)) >= 2);   // past a title ("INPUT LIST")
                if (hdr >= 0 && (Regex.IsMatch(Cell(rows[hdr], 0), @"\d") || !rows[hdr].Any(c => HeaderWords.Input(c) == 1 || HeaderWords.Input(c) == 2))) hdr = -1;
                if (hdr < 0) return new[] { 0, 1, 2, 3, -1 };
                // channel, name, mic by position; a stagebox and a notes column by their header, as below
                var hf = rows[hdr];
                var fc = new[] { 0, 1, 2, -1, -1 };
                for (int i = 3; i < hf.Length && fc[4] < 0; i++)
                    if (HeaderWords.Input(hf[i]) == 4) fc[4] = i;
                fc[3] = FindField(hf, 3, HeaderWords.Input);
                if (fc[3] < 0 && fc[4] != 3) fc[3] = 3;
                return fc;
            }
            var h = rows[hdr];
            var cols = new[] { FindField(h, 0, HeaderWords.Input), FindField(h, 1, HeaderWords.Input), FindField(h, 2, HeaderWords.Input), FindField(h, 3, HeaderWords.Input), -1 };
            if (cols[1] < 0) cols[1] = Array.FindIndex(h, IsInputWord);   // "Ch | Input | Mic": the input is the source's name
            // the list's own input column: stagebox / rack / patch ("SD12", "2SD5", "SD2-5", "34")
            for (int i = 0; i < h.Length && cols[4] < 0; i++)
                if (Array.IndexOf(cols, i) < 0 && HeaderWords.Input(h[i]) == 4) cols[4] = i;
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
                else if (LowPair(t, "")) continue;   // "3-4": a stereo channel as often as an address (LowPairs decides)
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
            // "SD2-5", "Rack 2 In 5", "Stage 1/7", "Stagebox 2 Ch 5", "SD 2 5"
            if ((m = Regex.Match(t, @"^(?:sd|rack|r|box|sb|d2|stage ?box|stage)\s*(\d)\s*(?:[-./:]|\s(?:(?:in|ch|input)\b)?)\s*(\d{1,3})$")).Success || (m = Regex.Match(t, @"^(\d)\s*[-./:]\s*(\d{1,3})$")).Success)
            { rack = int.Parse(m.Groups[1].Value); return int.TryParse(m.Groups[2].Value, out n) && n > 0; }
            if ((m = Regex.Match(t, @"^(?:sd|rack|r|box|sb|stage ?box|stage)\s*#?\s*(\d{1,3})$")).Success) return int.TryParse(m.Groups[1].Value, out n) && n > 0;
            rack = -1;   // a bare number: counted from the rack auto patch starts at
            if ((m = Regex.Match(t, @"^(?:in|mic|input|#)?\s*(\d{1,3})$")).Success) return int.TryParse(m.Groups[1].Value, out n) && n > 0;
            // a stereo pair of sockets ("SD12-13", "2SD5-6"): its first socket. A bare "11-12" stays a stereo channel (ParseInputs), not an address
            if ((m = Regex.Match(t, @"^(.*?[a-z].*?)(\d{1,3})\s*[-/+&]\s*(\d{1,3})$")).Success && int.Parse(m.Groups[3].Value) == int.Parse(m.Groups[2].Value) + 1)
                return ParseAddress(m.Groups[1].Value + m.Groups[2].Value, out rack, out n);
            return false;
        }

        /// <summary>The number after the last row's channel, skipping numbers already taken; past the console's last channel, the lowest free one.</summary>
        static int NextFreeCh(int after, HashSet<int> used)
        {
            for (int c = after + 1; c <= Q3Session.MaxChannelPaths; c++) if (!used.Contains(c)) return c;
            for (int c = 1; c <= Q3Session.MaxChannelPaths; c++) if (!used.Contains(c)) return c;
            return Math.Max(after, used.Count == 0 ? 0 : used.Max()) + 1;   // all 128 taken: the rest overflow and the app flags them
        }

        /// <summary>Section label text: capitals ("DRUMS", "IEM MIXES") or a known group word ("Drums", "Vocals"); a forgotten number on a real name is not one.</summary>
        /// <summary>Page furniture under or between tables: "Page 1 of 2", "Total: 24 channels", a date, a version, a web or mail address.</summary>
        internal static readonly Regex FooterText = new Regex(@"^\s*(page\s*\d+(\s*(of|/)\s*\d+)?|total\b.*|\d+\s*(channels?|inputs?|ch)\s*(total)?)\s*$|\bpage\s*\d+\s*(of|/)\s*\d+\b|\b(updated|revised|last\s*change[ds]?)\b|\brev\.?\s*\d|\bv\d+(\.\d+)+\b|\u00a9|\(c\)\s*\d{4}|www\.|https?://|\S+@\S+\.\w+|\b\d{4}-\d{2}-\d{2}\b|\b\d{1,2}[./]\d{1,2}[./]\d{2,4}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        static bool IsLabel(string s)
        {
            return Regex.IsMatch(s, @"^[^a-z0-9]*[A-Z][^a-z0-9]*$") || Regex.IsMatch(Library.Norm(s), @"^(drums?|percussion|perc|bass|guitars?|keys|keyboards?|vocals?|vox|brass|horns|strings|fx|effects|returns?|playback|wireless|rf|iems?|in ears?|wedges?|monitors?|sidefills?|misc|spares?)$");
        }
        /// <param name="cols">column override {channel, name, mic, notes} chosen by the user; null = from the header</param>
        /// <param name="renumber">auto-enumerate: channels 1, 2, 3… in list order, whatever the channel column says (addresses there still patch)</param>

        static readonly Regex ChNumber = new Regex(@"^\s*(?:ch(?:an(?:nel)?)?\.?|#)?\s*(\d{1,3})\s*\.?\s*(?:([-/+&])\s*(\d{1,3}))?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex ChSide = new Regex(@"^\s*(\d{1,3})\s*\(?([lr])\)?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>The channel cell, with a stereo pair "7-8" that Excel made a date ("08-Jul" / "Jul-8") put back.</summary>
        static string ChText(string[] r, int cCh)
        {
            var t = Cell(r, cCh);
            var dm = Regex.Match(t, @"^\s*(?:(\d{1,2})[-/. ]?([a-z]{3})|([a-z]{3})[-/. ]?(\d{1,2}))\.?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!dm.Success) return t;
            int mon = Array.IndexOf(new[] { "jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec" }, (dm.Groups[2].Value + dm.Groups[3].Value).ToLowerInvariant()) + 1;
            int day = int.Parse(dm.Groups[1].Success ? dm.Groups[1].Value : dm.Groups[4].Value);
            return mon > 0 && Math.Abs(day - mon) == 1 ? Math.Min(day, mon) + "-" + Math.Max(day, mon) : t;
        }

        /// <summary>"3-4" / "5/6" under 10 with no stagebox cell beside it: stereo channel 3, or rack 3 input 4. Either way round is common.</summary>
        static bool LowPair(string chText, string inCell)
        {
            var m = ChNumber.Match(chText);
            if (!m.Success || !m.Groups[3].Success || inCell.Length > 0 || "-/".IndexOf(m.Groups[2].Value) < 0) return false;
            int a = int.Parse(m.Groups[1].Value);
            return a < 10 && int.Parse(m.Groups[3].Value) == a + 1;
        }

        /// <summary>First and last channel number of a numbered cell ("5", "3-4", "7L"); null when it is not one.</summary>
        static int[] ChSpan(string chText)
        {
            var m = ChNumber.Match(chText);
            if (m.Success) { int a = int.Parse(m.Groups[1].Value); return new[] { a, m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : a }; }
            m = ChSide.Match(chText);
            return m.Success ? new[] { int.Parse(m.Groups[1].Value), int.Parse(m.Groups[1].Value) } : null;
        }

        /// <summary>The list's ambiguous channel cells ("3-4", "5/6"), and whether they read as stereo channels: true when most of them
        /// continue the numbering around them (2, "3-4", 5); false (rack 3 input 4) when they don't ("1-1", "1-2", "1-3").</summary>
        public static List<string> LowPairs(List<string[]> rows, int[] cols, out bool stereo)
        {
            int hdr;
            var found = InputColumns(rows, out hdr);
            var c4 = cols ?? found;
            int cCh = c4[0], cIn = c4.Length > 4 ? c4[4] : -1;
            var cells = new List<string>();
            int fit = 0;
            if (cCh >= 0)
                for (int i = hdr + 1; i < rows.Count; i++)
                {
                    var t = ChText(rows[i], cCh);
                    if (!LowPair(t, Cell(rows[i], cIn))) continue;
                    cells.Add(t);
                    var me = ChSpan(t);
                    int[] prev = null, next = null;
                    for (int j = i - 1; j > hdr && prev == null; j--) prev = ChSpan(ChText(rows[j], cCh));
                    for (int j = i + 1; j < rows.Count && next == null; j++) next = ChSpan(ChText(rows[j], cCh));
                    if (prev != null && prev[1] == me[0] - 1 || next != null && next[0] == me[1] + 1) fit++;
                }
            stereo = cells.Count > 0 && fit * 2 > cells.Count;
            return cells;
        }

        /// <param name="lowPairs">"3-4" / "5/6" as stereo channels (true) or stagebox addresses (false); null = from the numbering around them (LowPairs)</param>
        public static List<InputRow> ParseInputs(List<string[]> rows, int[] cols = null, bool renumber = false, bool? lowPairs = null)
        {
            int hdr;
            var found = InputColumns(rows, out hdr);
            var c4 = cols ?? found;
            int cCh = c4[0], cName = c4[1], cMic = c4[2], cNotes = c4[3], cIn = c4.Length > 4 ? c4[4] : -1;
            bool lowStereo;
            LowPairs(rows, cols, out lowStereo);
            if (lowPairs.HasValue) lowStereo = lowPairs.Value;
            string mergedPair = null;
            var list = new List<InputRow>();
            var claimed = new HashSet<int>();
            // a numbered list: a row with only a name ("DRUMS", "Vocals") and no number, mic or notes is a section label, not a channel
            int numberedRows = rows.Skip(hdr + 1).Count(r => Cell(r, cName).Length > 0 && Regex.IsMatch(Cell(r, cCh), @"^\d{1,3}\.?$"));
            int namedRows = rows.Skip(hdr + 1).Count(r => Cell(r, cName).Length > 0);
            bool labelsPossible = cCh >= 0 && cCh != cName && numberedRows >= 2 && numberedRows * 2 >= namedRows;
            for (int i = hdr + 1; i < rows.Count; i++)
            {
                var r = rows[i];
                var name = Cell(r, cName);
                if (labelsPossible && name.Length > 0 && Cell(r, cCh).Length == 0 && Cell(r, cMic).Length == 0 && Cell(r, cNotes).Length == 0 && Cell(r, cIn).Length == 0
                    && r.Count(c => !string.IsNullOrWhiteSpace(c)) == 1 && IsLabel(name)) continue;
                // "Total: 24 channels", "Page 1 of 2" under the list: not a channel
                if (name.Length > 0 && Cell(r, cMic).Length == 0 && !Regex.IsMatch(Cell(r, cCh), @"^\d{1,3}\.?$") && r.Count(c => !string.IsNullOrWhiteSpace(c)) == 1 && FooterText.IsMatch(name)) continue;
                // no name: a spare or a wrapped line, unless it has a plain channel number and a mic ("3, , SM58" is still a channel to patch)
                if (name.Length == 0 && (Cell(r, cMic).Length == 0 || !Regex.IsMatch(Cell(r, cCh), @"^\d{1,3}$"))) continue;
                // the header again at the top of the next page (PDF, printed sheet): not a channel named "Name"
                if (hdr >= 0 && string.Equals(name, Cell(rows[hdr], cName), StringComparison.OrdinalIgnoreCase)
                    && string.Equals(Cell(r, cCh), Cell(rows[hdr], cCh), StringComparison.OrdinalIgnoreCase)) continue;
                int ch;
                // the channel is a bare number ("12", "12."); "SD2-5" there is a stagebox address, not channel 2.
                // 0, negatives, numbers past the console's channel count and repeats are not usable: 0 here, numbered below
                var chText = ChText(r, cCh);
                // "2L" / "2R" (or "4 L", "4 (R)"): the two sides of stereo channel 2 on two rows; a lone side is just channel 2
                bool lrPair = false;
                var lr = ChSide.Match(chText);
                if (lr.Success)
                {
                    chText = lr.Groups[1].Value;
                    int j = i + 1;
                    while (j < rows.Count && rows[j].All(c => string.IsNullOrWhiteSpace(c))) j++;
                    var lr2 = j < rows.Count ? ChSide.Match(Cell(rows[j], cCh)) : Match.Empty;
                    if (char.ToLowerInvariant(lr.Groups[2].Value[0]) == 'l' && lr2.Success && lr2.Groups[1].Value == lr.Groups[1].Value && char.ToLowerInvariant(lr2.Groups[2].Value[0]) == 'r')
                    {
                        lrPair = true; i = j;
                        name = Regex.Replace(name, @"\s*[-(]?\s*\b(l|left)\)?$", "", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                    }
                }
                // "Ch 10", "CH.10", "#10", "010" are channel 10; "11-12" / "13/14" / "5+6" is one stereo channel on 11 / 13 / 5
                // ("3-4" / "5/6" under 10 with no stagebox cell: the whole list reads them one way, see LowPairs)
                var cm = ChNumber.Match(chText);
                bool pair = cm.Success && cm.Groups[3].Success && int.Parse(cm.Groups[3].Value) == int.Parse(cm.Groups[1].Value) + 1
                    && (!LowPair(chText, Cell(r, cIn)) || lowStereo);
                bool numbered = cm.Success && (!cm.Groups[3].Success || pair);
                // a merged "2/3" cell over two rows ("Keys L", "Keys R") repeats on both: one side per row, channel 2 then 3
                var chNum = cm.Groups[1].Value;
                if (pair && mergedPair == chText) { pair = false; chNum = cm.Groups[3].Value; mergedPair = null; }
                else if (pair)
                {
                    int j = i + 1;
                    while (j < rows.Count && rows[j].All(c => string.IsNullOrWhiteSpace(c))) j++;
                    if (j < rows.Count && ChText(rows[j], cCh) == chText) { pair = false; mergedPair = chText; }
                }
                else mergedPair = null;
                if (renumber || !numbered || !int.TryParse(chNum, out ch) || ch < 1 || ch > Q3Session.MaxChannelPaths || !claimed.Add(ch))
                    ch = 0;
                var listIn = Cell(r, cIn);
                int rk, n;
                if (listIn.Length == 0 && !numbered && ParseAddress(chText, out rk, out n)) listIn = chText;
                list.Add(new InputRow { Ch = ch, Name = name, Mic = Cell(r, cMic), Notes = Cell(r, cNotes), ListInput = listIn, Stereo = pair || lrPair });
            }
            // rows without a usable number take the next number nobody else has, after the row above them
            for (int i = 0; i < list.Count; i++)
                if (list[i].Ch == 0) { list[i].Ch = NextFreeCh(i == 0 ? 0 : list[i - 1].Ch, claimed); claimed.Add(list[i].Ch); }
            return list;
        }

        /// <summary>Output list: STAGEBOX | MIX NR | NAME. Merged cells (stereo pairs) arrive as rows with only a stagebox number.</summary>
        /// <summary>Output list columns found from the header: {stagebox out, mix nr, name} (-1 = none); hdr = header row or -1.</summary>
        public static int[] OutputColumns(List<string[]> rows, out int hdr)
        {
            // a row holding a plain number is data ("1 | IEM Drums L"), not the header: that row used to be taken as one and the whole list came out empty
            hdr = rows.FindIndex(r => !r.Any(c => Regex.IsMatch((c ?? "").Trim(), @"^\d+$")) &&
                (r.Any(c => Regex.IsMatch(Library.Norm(c), @"^(mix|aux|iem)")) || r.Any(c => Library.Norm(c) == "name") || r.Count(c => HeaderWords.Output(c) >= 0) >= 2));
            int cBox = -1, cMix = 0, cName = 1;
            if (hdr >= 0)
            {
                var h = rows[hdr];
                // two-row headers ("STAGEBOX" above, "MIX NR | NAME" below): fill missing columns from the row above
                // (a title there is not a column: "OUTPUT LIST" above "Mix | Name" made the mix numbers stagebox outs)
                var above = (hdr > 0 ? rows[hdr - 1] : new string[0]).Select(c => Regex.IsMatch(Library.Norm(c), @"\blist\b|^(outputs?|monitors?|iems?|mixes)$") ? "" : c).ToArray();
                Func<int, int> pick = field => { int c = FindField(h, field, HeaderWords.Output); return c >= 0 ? c : FindField(above, field, HeaderWords.Output); };
                cBox = pick(0);
                cMix = pick(1);
                cName = pick(2);
                if (cMix == cBox) cMix = -1;
                if (cMix < 0) cMix = cBox >= 0 ? cBox + 1 : 0;
                if (cName < 0) cName = cMix + 1;
                // nothing under that "header" lands in its name / mix columns while there are rows: it was the first mix ("IEM Drums L"), not a header
                var below = rows.Skip(hdr + 1).Where(r => r.Any(c => !string.IsNullOrWhiteSpace(c))).ToList();
                if (below.Count > 0 && !below.Any(r => Cell(r, cName).Length > 0 || Regex.IsMatch(Cell(r, cMix), @"^\d+")))
                {
                    hdr = -1; cBox = -1; cMix = 0; cName = 1;
                }
            }
            if (hdr < 0 && !MostlyNumbers(rows, 0)) { cMix = -1; cName = 0; }   // no header, no mix numbers (a pasted column of mix names): numbered in order
            else if (hdr < 0)
            {
                // numbered mixes under a header in other words ("Monitor | Who", "Output | Destination"): a first row with words in both columns
                hdr = rows.FindIndex(r => r.Count(c => !string.IsNullOrWhiteSpace(c)) >= 2);   // past a title ("MONITOR LIST")
                if (hdr >= 0 && (Cell(rows[hdr], 0).Length == 0 || Regex.IsMatch(Cell(rows[hdr], 0), @"\d") || Cell(rows[hdr], 1).Length == 0)) hdr = -1;
            }
            return new[] { cBox, cMix, cName };
        }

        /// <summary>Stagebox outs in one cell: "13", "13-14", "15/16", "17+18", "19, 20", "21 - 22" (a stereo pair is often one cell).
        /// Only the leading run of numbers counts ("5 (2 wedges)" is out 5); outs below 1 are ignored, a range spans at most 8.</summary>
        public static List<int> BoxOuts(string cell)
        {
            var l = new List<int>();
            var m = Regex.Match(cell ?? "", @"^\s*\d{1,4}(?:\s*-\s*\d{1,4})?(?:\s*[,/+;&\s]\s*\d{1,4}(?:\s*-\s*\d{1,4})?)*");
            foreach (Match p in Regex.Matches(m.Value, @"(\d{1,4})(?:\s*-\s*(\d{1,4}))?"))
            {
                int a = int.Parse(p.Groups[1].Value), b = p.Groups[2].Success ? int.Parse(p.Groups[2].Value) : a;
                if (b < a || b - a > 7) b = a;
                for (int k = a; k <= b; k++) if (k >= 1 && !l.Contains(k)) l.Add(k);
            }
            return l;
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
                int mix;
                var boxes = BoxOuts(Cell(r, cBox));
                bool hasBox = boxes.Count > 0;
                // "9", "Mix 9", "Aux 10", "Out 3", "#4" all number the mix
                bool hasMix = int.TryParse(Regex.Match(Cell(r, cMix), @"^(?:(?:mix|aux|out(?:put)?)\s*\.?\s*|#\s*)?(\d+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).Groups[1].Value, out mix);
                var name = Cell(r, cName);
                if (hasMix && name.Length == 0 && !hasBox && cName >= 0) continue;   // a numbered line with nothing on it: an unused output
                if (hdr >= 0 && !hasMix && !hasBox && name.Length > 0 && string.Equals(name, Cell(rows[hdr], cName), StringComparison.OrdinalIgnoreCase)) continue;   // header repeated on the next page
                // a numbered list: a name alone on its row ("IEMS", "WEDGES") is a section label, not a mix
                if (!hasMix && !hasBox && name.Length > 0 && cMix >= 0 && r.Count(c => !string.IsNullOrWhiteSpace(c)) == 1 && IsLabel(name)
                    && rows.Skip(hdr + 1).Count(x => Regex.IsMatch(Cell(x, cMix), @"^\d+$")) * 2 >= rows.Skip(hdr + 1).Count(x => Cell(x, cName).Length > 0)) continue;
                // "2L" then "2R": the two sides of stereo mix 2 on two rows
                var prevRow = list.Count > 0 ? list[list.Count - 1] : null;
                if (hasMix && prevRow != null && prevRow.Mix == mix && mixAt.Count > 0
                    && Regex.IsMatch(Cell(rows[mixAt[mixAt.Count - 1]], cMix), @"\d\s*\(?l\)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) && Regex.IsMatch(Cell(r, cMix), @"\d\s*\(?r\)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                {
                    prevRow.StereoOverride = true; prevRow.NameR = name;
                    prevRow.Name = Regex.Replace(prevRow.Name, @"\s*[-(]?\s*\b(l|left)\)?$", "", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                    prevRow.BoxOuts.AddRange(boxes.Where(b => !prevRow.BoxOuts.Contains(b)));
                    continue;
                }
                if (hasMix || name.Length > 0)
                {
                    var cur = new OutputRow { Mix = hasMix ? mix : (list.Count + 1), Name = name };
                    cur.BoxOuts.AddRange(boxes);
                    list.Add(cur); mixAt.Add(i);
                }
                else foreach (var box in boxes) boxOnly.Add(new[] { i, box });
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
                while (nums.Count < want)
                {
                    // a stereo mix with one listed out ("13"): its R goes next door (14) when free, not to the lowest free socket
                    int c = nums.Count > 0 && !used.Contains(nums[nums.Count - 1] + 1) ? nums[nums.Count - 1] + 1 : -1;
                    if (c < 0) { while (used.Contains(next)) next++; c = next; }
                    used.Add(c); nums.Add(c);
                }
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
                list.Add(new PatchLine { What = "In " + r.Ch + (r.Stereo ? " L" : "") + "  " + r.Name, Socket = r.Socket, Gain = r.Gain, Phantom = r.Phantom, Note = note });
                // a stereo channel's R comes from the input after L: the stage crew patches two cables
                if (r.Stereo)
                    list.Add(new PatchLine { What = "In " + r.Ch + " R  " + (string.IsNullOrEmpty(r.NameR) ? r.Name : r.NameR), Socket = SocketInfo.RightOf(r.Socket), Gain = r.Gain, Phantom = r.Phantom, Note = note });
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
