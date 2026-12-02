using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace List2DiGiCo
{
    /// <summary>
    /// Reader/editor for DiGiCo Quantum3 session files (.ses), reverse engineered from Quantum3 v22.
    ///
    /// Layout (little endian):
    ///   - Records are [u16 type][u16 length][payload].
    ///   - A console object (input channel, aux, matrix, FX preset, socket...) is:
    ///       D5 00 01 00 01 [u32 blockCount]
    ///       blockCount x parameter block:
    ///           DA 00 3A 00  [u32 section][u8 nameLen][31 bytes name][f64 timestamp][u32 entryCount][10 bytes]
    ///           entryCount x [u16 paramId][u16 index][f32 value]
    ///           FF x8, 00 00 00 00
    ///       trailer: 27 00 [u8 index][u8 objectType][u8 nameLen][31 bytes name] FF FF FF FF ...
    ///   - A name table of CB records (one per channel/bus): CB 00 79 00 [u8 index][u8 objectType][u16 number][u8 nameLen][31 name]...
    ///
    /// Editing is done in place on a template session so the file layout never moves.
    /// </summary>
    public partial class Q3Session
    {
        public const byte TypeInput = 0x01, TypeAux = 0x05, TypeGroup = 0x06, TypeBusRight = 0x07, TypeMatrix = 0x10;
        public const int NameField = 32;   // length byte + 31 chars

        public class Entry { public int Offset; public ushort Id; public ushort Index; public float Value; }
        public class Block { public int Offset; public uint Section; public int NameOffset; public List<Entry> Entries = new List<Entry>(); }
        public class Obj
        {
            public int TrailerOffset; public byte Index; public byte Type; public string Name;
            public List<Block> Blocks = new List<Block>();
        }

        public byte[] Data;
        public List<Obj> Objects = new List<Obj>();
        public List<int> NameTable = new List<int>();   // offsets of CB records

        public static Q3Session Load(string path) { return FromBytes(TableReader.ReadShared(path)); }

        public static Q3Session FromBytes(byte[] data)
        {
            var s = new Q3Session { Data = data };
            s.Parse();
            return s;
        }

        public void Save(string path) { File.WriteAllBytes(path, Data); }

        void Parse()
        {
            var b = Data;
            if (b.Length < 32 || Encoding.ASCII.GetString(b, 0, 6) != "DiGiCo")
                throw new InvalidDataException("Not a DiGiCo session file");
            var pending = new List<Block>();
            int i = 0;
            while (i + 8 < b.Length)
            {
                // parameter block
                if (b[i] == 0xDA && b[i + 1] == 0 && b[i + 2] == 0x3A && b[i + 3] == 0 && i + 62 < b.Length && b[i + 8] < NameField)
                {
                    int p = i + 4;
                    uint count = BitConverter.ToUInt32(b, p + 44);
                    int end = p + 58 + (int)count * 8;
                    if (count < 4096 && end + 8 <= b.Length && IsFF(b, end, 8))
                    {
                        var blk = new Block { Offset = i, Section = BitConverter.ToUInt32(b, p), NameOffset = p + 4 };
                        for (int k = 0, q = p + 58; k < count; k++, q += 8)
                            blk.Entries.Add(new Entry { Offset = q, Id = BitConverter.ToUInt16(b, q), Index = BitConverter.ToUInt16(b, q + 2), Value = BitConverter.ToSingle(b, q + 4) });
                        pending.Add(blk);
                        i = end + 8;
                        continue;
                    }
                }
                // object trailer: FF x8 00 00 00 00 27 00 idx type name ... FF FF FF FF
                if (b[i] == 0x27 && b[i + 1] == 0 && i >= 12 && IsFF(b, i - 12, 8) && i + 4 + NameField + 4 <= b.Length
                    && b[i + 4] < NameField && IsFF(b, i + 4 + NameField, 4))
                {
                    var o = new Obj { TrailerOffset = i, Index = b[i + 2], Type = b[i + 3], Name = ReadName(i + 4), Blocks = pending };
                    Objects.Add(o);
                    pending = new List<Block>();
                    i += 4 + NameField;
                    continue;
                }
                // name table record
                if (b[i] == 0xCB && b[i + 1] == 0 && b[i + 2] == 0x79 && b[i + 3] == 0 && i + 125 <= b.Length && b[i + 8] < NameField)
                {
                    NameTable.Add(i);
                    i += 125;
                    continue;
                }
                i++;
            }
            // A cut-short file still starts with "DiGiCo" and parses part way; writing onto it would give the console a broken show.
            // Every complete session seen holds at least the objects its D3 00 count field declares.
            if (Objects.Count == 0 || !Objects.Any(o => o.Type == TypeInput))
                throw new InvalidDataException("Not a complete DiGiCo session file: no input channels found");
            int declared = ObjectCountField;
            if (Objects.Count < declared)
                throw new InvalidDataException("This session file is cut short or damaged: it declares " + declared + " console objects but holds " + Objects.Count);
        }

        static bool IsFF(byte[] b, int at, int n)
        {
            if (at < 0 || at + n > b.Length) return false;
            for (int k = 0; k < n; k++) if (b[at + k] != 0xFF) return false;
            return true;
        }

        string ReadName(int at)
        {
            int n = Math.Min((int)Data[at], NameField - 1);
            return Encoding.ASCII.GetString(Data, at + 1, n);
        }

        void WriteName(int at, string name)
        {
            var bytes = ToAscii(name);
            Data[at] = (byte)bytes.Length;
            for (int k = 1; k < NameField; k++) Data[at + k] = k - 1 < bytes.Length ? bytes[k - 1] : (byte)0;
        }

        /// <summary>Console names are 8-bit ASCII; strip accents (Lithuanian etc.) and limit to 31 chars.</summary>
        public static byte[] ToAscii(string s)
        {
            s = s ?? "";
            // half an emoji (a lone surrogate, e.g. from a damaged PDF / sheet or a cut name) makes Normalize throw: drop it
            var clean = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                if (char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) { clean.Append(s[i]).Append(s[++i]); continue; }
                if (!char.IsSurrogate(s[i])) clean.Append(s[i]);
            }
            s = clean.ToString();
            var d = s.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder();
            foreach (var c in d)
            {
                var cat = System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c);
                if (cat == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
                if (c >= 32 && c < 127) { sb.Append(c); continue; }
                string sub = AsciiFor(c);
                if (sub != null) sb.Append(sub);
                else if (char.IsWhiteSpace(c)) sb.Append(' ');
                else if (char.IsLetterOrDigit(c)) sb.Append('_');
                // emoji (surrogates), symbols and control characters are dropped
            }
            var t = System.Text.RegularExpressions.Regex.Replace(sb.ToString(), " {2,}", " ").Trim();
            // trim after the cut too: a name cut at a space kept it, and opening that show and saving it again then changed the file
            if (t.Length > NameField - 1) t = t.Substring(0, NameField - 1).TrimEnd();
            return Encoding.ASCII.GetBytes(t);
        }

        /// <summary>ASCII stand-ins for letters and punctuation that have no accent-free decomposition.</summary>
        static string AsciiFor(char c)
        {
            switch (c)
            {
                case 'ß': return "ss";
                case 'ø': return "o"; case 'Ø': return "O";
                case 'æ': return "ae"; case 'Æ': return "AE";
                case 'œ': return "oe"; case 'Œ': return "OE";
                case 'ł': return "l"; case 'Ł': return "L";
                case 'đ': return "d"; case 'Đ': return "D";
                case 'þ': return "th"; case 'Þ': return "TH";
                case 'ı': return "i";
                case '‘': case '’': case '‚': case '′': return "'";
                case '“': case '”': case '„': case '″': return "\"";
                case '–': case '—': case '−': case '‐': return "-";
                case '×': return "x";
                case '…': return "...";
                case '°': return "deg";
                case '½': return "1/2";
                case 'Ω': case '\u2126': return "Ohm";
                case 'µ': return "u";
                case '≈': case '∼': return "~";
                case '±': return "+/-";
                case '√': return "v";
                case '♯': return "#"; case '♭': return "b";
                case '→': return "->"; case '←': return "<-";
                case '•': case '·': return "-";
                case '€': return "EUR"; case '£': return "GBP";
            }
            // Greek and Cyrillic letters (Russian, Ukrainian, Bulgarian, Serbian riders) by sound, keeping the case
            int g = c >= 'α' && c <= 'ω' ? c - 'α' : c >= 'Α' && c <= 'Ω' ? c - 'Α' : -1;
            if (g >= 0 && g < Greek.Length && Greek[g].Length > 0) return Case(Greek[g], char.IsUpper(c));
            int y = c >= 'а' && c <= 'я' ? c - 'а' : c >= 'А' && c <= 'Я' ? c - 'А' : -1;
            if (y >= 0) return Case(Cyrillic[y], char.IsUpper(c));
            switch (char.ToLowerInvariant(c))
            {
                case 'ё': return Case("e", char.IsUpper(c));
                case 'є': return Case("ye", char.IsUpper(c));
                case 'і': return Case("i", char.IsUpper(c));
                case 'ї': return Case("yi", char.IsUpper(c));
                case 'ґ': return Case("g", char.IsUpper(c));
                case 'ј': return Case("j", char.IsUpper(c));
                case 'љ': return Case("lj", char.IsUpper(c));
                case 'њ': return Case("nj", char.IsUpper(c));
                case 'ћ': return Case("c", char.IsUpper(c));
                case 'џ': return Case("dz", char.IsUpper(c));
                case 'ђ': return Case("dj", char.IsUpper(c));
                default: return null;
            }
        }

        static string Case(string s, bool upper) { return upper && s.Length > 0 ? char.ToUpperInvariant(s[0]) + s.Substring(1) : s; }
        // α..ω (ς at 17 is the final sigma; capitals have no letter there)
        static readonly string[] Greek = { "a", "v", "g", "d", "e", "z", "i", "th", "i", "k", "l", "m", "n", "x", "o", "p", "r", "s", "s", "t", "y", "f", "ch", "ps", "o" };
        // а..я
        static readonly string[] Cyrillic = { "a", "b", "v", "g", "d", "e", "zh", "z", "i", "y", "k", "l", "m", "n", "o", "p", "r", "s", "t", "u", "f", "kh", "ts", "ch", "sh", "shch", "", "y", "", "e", "yu", "ya" };

        // ------------------------------------------------------------------ queries

        public Obj Find(byte type, int index0)
        {
            return Objects.FirstOrDefault(o => o.Type == type && o.Index == index0 && o.Blocks.Count > 0);
        }

        public int Count(byte type) { return Objects.Count(o => o.Type == type && o.Blocks.Count > 0); }

        public bool IsStereo(int aux0) { return Find(TypeBusRight, aux0 + AuxRightBase()) != null; }

        int _rightBase = -1;
        /// <summary>Right halves of stereo buses share type 07; index = position in master/aux/group order. Found by name "Aux n R".</summary>
        int AuxRightBase()
        {
            if (_rightBase >= 0) return _rightBase;
            _rightBase = 0;
            foreach (var o in Objects.Where(x => x.Type == TypeBusRight))
            {
                var parts = o.Name.Split(' ');
                int n;
                if (parts.Length == 3 && parts[0] == "Aux" && parts[2] == "R" && int.TryParse(parts[1], out n)) { _rightBase = o.Index - (n - 1); break; }
            }
            return _rightBase;
        }

        // ------------------------------------------------------------------ edits

        /// <summary>Renames an object everywhere it is stored (block headers, trailer, name table).</summary>
        public void SetName(byte type, int index0, string name)
        {
            var o = Find(type, index0);
            if (o == null) throw new ArgumentException("No object type " + type + " index " + index0 + " in this session");
            if (o.Name == Encoding.ASCII.GetString(ToAscii(name))) return;   // unchanged: leave the name and its "user named" flag alone
            foreach (var blk in o.Blocks) WriteName(blk.NameOffset, name);
            WriteName(o.TrailerOffset + 4, name);
            foreach (var cb in NameTable)
                if (Data[cb + 4] == index0 && Data[cb + 5] == type) WriteName(cb + 8, name);
            o.Name = Encoding.ASCII.GetString(ToAscii(name));
            // "user named" flag: param xxFF in the object's first section (01FF for inputs, 0BFF for buses)
            foreach (var blk in o.Blocks)
                foreach (var e in blk.Entries)
                    if ((e.Id & 0xFF) == 0xFF && (e.Id >> 8) == blk.Section) SetEntry(e, 1f);
        }

        public bool SetParam(byte type, int index0, uint section, ushort id, int subIndex, float value)
        {
            var o = Find(type, index0);
            if (o == null) return false;
            bool hit = false;
            foreach (var blk in o.Blocks)
            {
                if (blk.Section != section) continue;
                foreach (var e in blk.Entries)
                    if (e.Id == id && e.Index == subIndex) { SetEntry(e, value); hit = true; }
            }
            return hit;
        }

        public float? GetParam(byte type, int index0, uint section, ushort id, int subIndex)
        {
            var o = Find(type, index0);
            if (o == null) return null;
            foreach (var blk in o.Blocks)
                if (blk.Section == section)
                    foreach (var e in blk.Entries)
                        if (e.Id == id && e.Index == subIndex) return e.Value;
            return null;
        }

        void SetEntry(Entry e, float v)
        {
            e.Value = v;
            var bytes = BitConverter.GetBytes(v);
            Buffer.BlockCopy(bytes, 0, Data, e.Offset + 4, 4);
        }

        // ------------------------------------------------------------------ structure
        //
        // The header holds a table of section end offsets (u32 at 256, 260 ... 368; the last one = file length).
        // Any insert/remove must shift the entries behind it; nothing else in the file stores absolute offsets.
        //   section ending at table[8] (offset 288) = console objects
        //   section ending at table[9] (offset 292) = channel banks: F3 00 [u16 count] 00 00, then count x 361-byte bank records
        //   section ending at table[10] (offset 296) = surface layout: 27 03, 8 slots x (42 x u16 bank index + 15 bytes), tail
        // Header u16 at 38 = number of input channels.

        const int SecTable = 256, SecTableEnd = 368;
        const int BankSize = 361, BankNameField = 22, LayoutSlots = 8, LayoutSlotSize = 99, LayoutSlotEntries = 42;

        int SecEnd(int k) { return BitConverter.ToInt32(Data, SecTable + 4 * k); }

        void Reparse() { Objects = new List<Obj>(); NameTable = new List<int>(); _rightBase = -1; Parse(); }

        /// <summary>Replaces removeLen bytes at 'at' with 'insert' and shifts the header's section table.</summary>
        void Splice(int at, int removeLen, byte[] insert)
        {
            insert = insert ?? new byte[0];
            int delta = insert.Length - removeLen;
            var nd = new byte[Data.Length + delta];
            Buffer.BlockCopy(Data, 0, nd, 0, at);
            Buffer.BlockCopy(insert, 0, nd, at, insert.Length);
            Buffer.BlockCopy(Data, at + removeLen, nd, at + insert.Length, Data.Length - at - removeLen);
            for (int t = SecTable; t <= SecTableEnd; t += 4)
            {
                int v = BitConverter.ToInt32(nd, t);
                if (v > at) { v = Math.Max(at, v + delta); Buffer.BlockCopy(BitConverter.GetBytes(v), 0, nd, t, 4); }
            }
            Data = nd;
        }

        static int ObjStart(Obj o) { return o.Blocks[0].Offset - 9; }

        /// <summary>The console object list starts with D3 00 [u32 count]; Quantum3 reads exactly that many objects.</summary>
        void AdjustObjectCount(int delta)
        {
            int at = CountMarker();
            if (Data[at] != 0xD3 || Data[at + 1] != 0) throw new InvalidDataException("Object count marker not found");
            int c = BitConverter.ToInt32(Data, at + 2) + delta;
            Buffer.BlockCopy(BitConverter.GetBytes(c), 0, Data, at + 2, 4);
        }

        int CountMarker()
        {
            foreach (var o in Objects)
            {
                if (o.Blocks.Count == 0) continue;
                int at = ObjStart(o) - 6;
                if (at >= 0 && Data[at] == 0xD3 && Data[at + 1] == 0) return at;
            }
            throw new InvalidDataException("Object count marker (D3 00) not found");
        }

        public int ObjectCountField { get { return BitConverter.ToInt32(Data, CountMarker() + 2); } }
        static int ObjEnd(Obj o) { return o.TrailerOffset + 4 + NameField + 4 + 1; }

        static void PutName(byte[] b, int at, string name) { PutName(b, at, NameField, name); }
        static void PutName(byte[] b, int at, int field, string name)
        {
            var bytes = ToAscii(name);
            if (bytes.Length > field - 1) Array.Resize(ref bytes, field - 1);
            b[at] = (byte)bytes.Length;
            for (int k = 1; k < field; k++) b[at + k] = k - 1 < bytes.Length ? bytes[k - 1] : (byte)0;
        }

        /// <summary>Changes the number of input channels (1..128, 156 on Pulse). New channels are copies of the last existing one, renamed "Ch n".</summary>
        public void SetInputCount(int n)
        {
            if (n < 1 || n > MaxChannelPaths) throw new ArgumentOutOfRangeException("n", "Quantum 338 supports 1.." + MaxChannelPaths + " input channels");
            int m = Count(TypeInput);
            if (n == m) return;

            // 1. console objects (the object list is preceded by D3 00 [u32 object count])
            AdjustObjectCount(n - m);
            var inputs = Objects.Where(o => o.Type == TypeInput && o.Blocks.Count > 0).OrderBy(o => o.Index).ToList();
            if (n > m)
            {
                var last = inputs[m - 1];
                int s = ObjStart(last), e = ObjEnd(last);
                var proto = new byte[e - s];
                Buffer.BlockCopy(Data, s, proto, 0, proto.Length);
                var all = new List<byte>();
                for (int k = m; k < n; k++)
                {
                    var c = (byte[])proto.Clone();
                    foreach (var blk in last.Blocks) PutName(c, blk.NameOffset - s, "Ch " + (k + 1));
                    c[last.TrailerOffset - s + 2] = (byte)k;
                    PutName(c, last.TrailerOffset - s + 4, "Ch " + (k + 1));
                    all.AddRange(c);
                }
                Splice(e, 0, all.ToArray());
            }
            else
            {
                int s = ObjStart(inputs[n]), e = ObjEnd(inputs[m - 1]);
                Splice(s, e - s, null);
            }
            Reparse();

            // 2. name table (CB records, preceded by a u32 count)
            var recs = NameTable.Where(r => Data[r + 5] == TypeInput).OrderBy(r => Data[r + 4]).ToList();
            int countAt = recs[0] - 4;
            if (n > m)
            {
                int lastRec = recs[m - 1];
                var all = new List<byte>();
                for (int k = m; k < n; k++)
                {
                    var c = new byte[125];
                    Buffer.BlockCopy(Data, lastRec, c, 0, 125);
                    c[4] = (byte)k;
                    c[6] = (byte)((k + 1) & 0xFF); c[7] = (byte)((k + 1) >> 8);
                    PutName(c, 8, "Ch " + (k + 1));
                    c[84] = (byte)k; c[85] = (byte)(k >> 8);
                    all.AddRange(c);
                }
                Splice(lastRec + 125, 0, all.ToArray());
            }
            else Splice(recs[n], (m - n) * 125, null);
            Buffer.BlockCopy(BitConverter.GetBytes(n), 0, Data, countAt, 4);
            Reparse();

            // 3. header summary
            Data[38] = (byte)n; Data[39] = 0;

            // 4. banks + surface layout
            RebuildBanks(TypeInput, Enumerable.Range(0, n).ToList(), "Ch");
            Reparse();
        }

        /// <summary>Replaces all banks showing objects of 'type' with fresh banks of 12 strips (in the given order).</summary>
        void RebuildBanks(byte type, IList<int> strips, string prefix)
        {
            int bs = SecEnd(8), be = SecEnd(9);
            int count = BitConverter.ToUInt16(Data, bs + 2);
            if (Data[bs] != 0xF3 || 6 + count * BankSize != be - bs) throw new InvalidDataException("Unexpected bank section layout");
            var banks = new List<byte[]>();
            for (int k = 0; k < count; k++) { var r = new byte[BankSize]; Buffer.BlockCopy(Data, bs + 6 + k * BankSize, r, 0, BankSize); banks.Add(r); }
            // bank record: 69 01 [u16 index][name 22][u32 colour][u32 flags][u8 1][12 x (u8 chan, u8 type)][12 x u32 runtime ptr]
            //              [12 x 16 strip settings][12 x u8 strip kind][name 32 "Input Channels"]...
            Func<byte[], bool> isKind = r => r[36] == type;
            var proto = banks.FirstOrDefault(r => isKind(r));
            if (proto == null) throw new InvalidDataException("Template has no bank for object type " + type);
            int firstPos = banks.FindIndex(r => isKind(r));
            var others = banks.Where(r => !isKind(r)).ToList();
            var oldIndexOf = new Dictionary<byte[], int>();
            for (int k = 0; k < banks.Count; k++) oldIndexOf[banks[k]] = k;
            var oldKind = new HashSet<int>(Enumerable.Range(0, banks.Count).Where(k => isKind(banks[k])));

            var fresh = new List<byte[]>();
            for (int first = 0; first < strips.Count; first += 12)
            {
                int cnt = Math.Min(12, strips.Count - first);
                var r = (byte[])proto.Clone();
                PutName(r, 4, BankNameField, cnt == 1 ? prefix + " " + (first + 1) : prefix + " " + (first + 1) + "-" + (first + cnt));
                for (int s = 0; s < 12; s++)
                {
                    bool used = s < cnt;
                    r[35 + 2 * s] = used ? (byte)strips[first + s] : (byte)0;
                    r[36 + 2 * s] = used ? type : (byte)0;
                    for (int q = 0; q < 16; q++) r[107 + 16 * s + q] = used ? proto[107 + q] : (byte)0;
                    r[299 + s] = used ? proto[299] : (byte)0;
                }
                fresh.Add(r);
            }
            var list = others.ToList();
            list.InsertRange(Math.Min(firstPos, list.Count), fresh);
            var freshIndex = new List<int>();
            var newIndex = new Dictionary<int, int>();
            for (int k = 0; k < list.Count; k++)
            {
                var r = list[k];
                r[2] = (byte)k; r[3] = 0;
                Buffer.BlockCopy(BitConverter.GetBytes((k * 170 + 1) % 850), 0, r, 26, 4);
                if (oldIndexOf.ContainsKey(r)) newIndex[oldIndexOf[r]] = k; else freshIndex.Add(k);
            }
            var sec = new byte[6 + list.Count * BankSize];
            Buffer.BlockCopy(Data, bs, sec, 0, 6);
            sec[2] = (byte)list.Count; sec[3] = 0;
            for (int k = 0; k < list.Count; k++) Buffer.BlockCopy(list[k], 0, sec, 6 + k * BankSize, BankSize);

            // surface layouts (one after the banks, a second copy just before them)
            RemapLayout(SecEnd(9), oldKind, newIndex, freshIndex);
            int copy = FindLayout(Math.Max(0, bs - 4000), bs);
            if (copy >= 0) RemapLayout(copy, oldKind, newIndex, freshIndex);

            Splice(bs, be - bs, sec);
        }

        bool IsLayout(int at)
        {
            if (at + 2 + LayoutSlots * LayoutSlotSize > Data.Length || Data[at] != 0x27 || Data[at + 1] != 0x03) return false;
            for (int sl = 0; sl < LayoutSlots; sl++)
                for (int q = 0; q < 7; q++) if (Data[at + 2 + sl * LayoutSlotSize + 2 * LayoutSlotEntries + q] != 1) return false;
            return true;
        }

        int FindLayout(int from, int to)
        {
            for (int i = to - 2 - LayoutSlots * LayoutSlotSize; i >= from; i--) if (IsLayout(i)) return i;
            return -1;
        }

        /// <summary>Layout = 27 03, then 8 slots (surface/layer) of 42 u16 bank indexes (FFFF = gap) + 15 bytes.
        /// Slots that held the replaced banks get the fresh banks round-robin, at the place the old ones were;
        /// other bank numbers are remapped.</summary>
        void RemapLayout(int ls, HashSet<int> oldKind, Dictionary<int, int> newIndex, IList<int> freshBanks)
        {
            if (!IsLayout(ls)) throw new InvalidDataException("Unexpected surface layout at " + ls);
            var slots = new List<List<int>>();
            var kindSlots = new List<int>();
            var insertAt = new Dictionary<int, int>();
            for (int sl = 0; sl < LayoutSlots; sl++)
            {
                var l = new List<int>();
                for (int q = 0; q < LayoutSlotEntries; q++)
                {
                    int v = BitConverter.ToUInt16(Data, ls + 2 + sl * LayoutSlotSize + 2 * q);
                    if (v == 0xFFFF) { l.Add(-1); continue; }
                    if (oldKind.Contains(v)) { if (!insertAt.ContainsKey(sl)) { insertAt[sl] = l.Count; kindSlots.Add(sl); } continue; }
                    l.Add(newIndex.ContainsKey(v) ? newIndex[v] : -1);
                }
                while (l.Count > 0 && l[l.Count - 1] == -1) l.RemoveAt(l.Count - 1);
                slots.Add(l);
            }
            if (kindSlots.Count == 0) { kindSlots.Add(2); insertAt[2] = 0; }
            var add = kindSlots.ToDictionary(x => x, x => new List<int>());
            for (int k = 0; k < freshBanks.Count; k++) add[kindSlots[k % kindSlots.Count]].Add(freshBanks[k]);
            foreach (var kv in add) slots[kv.Key].InsertRange(Math.Min(insertAt[kv.Key], slots[kv.Key].Count), kv.Value);
            for (int sl = 0; sl < LayoutSlots; sl++)
                for (int q = 0; q < LayoutSlotEntries; q++)
                {
                    int v = q < slots[sl].Count ? slots[sl][q] : -1;
                    var bytes = BitConverter.GetBytes((ushort)(v < 0 ? 0xFFFF : v));
                    Buffer.BlockCopy(bytes, 0, Data, ls + 2 + sl * LayoutSlotSize + 2 * q, 2);
                }
        }

        // ------------------------------------------------------------------ buses (auxes and groups)
        //
        // A bus has a stable internal index (object index, routing-entry index); display order and numbering come from the
        // name table's list for its type. A stereo bus has a type-07 right half; both store their partner in param 0x0514
        // (value bytes [0 0 partnerIdx partnerType], 0 for mono). Display order is mono first, then stereo.
        // Per bus, routing entries keyed by the bus index sit in other objects' blocks, in display order:
        //   aux:   section 2 (12 send entries per aux, contiguous) and section 33 (one 0x21EA entry)
        //   group: section 3 (0x0309 routing in inputs/groups/group R/TB In; TB In also 0x0324 level), one run per id
        // Name-table record: +4 idx, +5 type, +6 u16 number, +8 name, +41 width (1/2), +54/+55 partner idx/type, +84 u16 bus slot
        // (slots run groups first then auxes, display order, a stereo bus's R taking the next slot).
        // Header u16: 54/56 = mono/stereo auxes, 70/72 = mono/stereo groups (Master counts as a stereo group).

        /// <summary>A bus in display order. Width: 1 mono, 2 stereo, 3 LCR, 4 LCRS, 6 5.1. Legs: the type-07 objects after the main
        /// one (R for stereo; C, R, S / Sl, Sr, LFE for wider buses). RightIndex is the R leg (-1 for mono).</summary>
        public class AuxInfo
        {
            public int Index; public bool Stereo; public int RightIndex = -1; public string Name;
            public int Width = 1;
            public List<int> Legs = new List<int>();
        }

        const ushort LinkId = 0x0514, Sec33Id = 0x21EA, GroupRouteId = 0x0309, GroupLevelId = 0x0324;
        static readonly HashSet<ushort> SendIds = new HashSet<ushort> { 0x0201, 0x0202, 0x0203, 0x0204, 0x02F2, 0x020B, 0x020C, 0x020D, 0x020E, 0x020F, 0x0210, 0x0211 };

        class BusKind
        {
            public byte Type; public string Prefix; public int HdrMono, HdrStereo;
            public Func<uint, ushort, bool> Keyed;        // routing entry keyed by this kind's bus index
            public bool Interleaved;                      // all of one bus's entries contiguous (aux sends) vs one run per id (groups)
            public bool Compact;                          // renumber indexes after a removal (Quantum3 does not for groups)
            public Func<Obj, Entry, float> NewValue;      // value for a new bus's copied entry
            public System.Text.RegularExpressions.Regex DefaultName;
        }

        static readonly BusKind AuxKind = new BusKind
        {
            Type = TypeAux, Prefix = "Aux", HdrMono = 54, HdrStereo = 56, Interleaved = true, Compact = true,
            Keyed = (sec, id) => (sec == 2 && SendIds.Contains(id)) || (sec == 33 && id == Sec33Id),
            NewValue = (o, e) => e.Id == 0x0201 && o.Type != 0x0C ? Q3Params.MinusInf : e.Id == 0x0202 || e.Id == Sec33Id ? 0f : e.Value,
            DefaultName = new System.Text.RegularExpressions.Regex(@"^Aux \d+( R)?$")
        };

        static readonly BusKind GroupKind = new BusKind
        {
            Type = TypeGroup, Prefix = "Grp", HdrMono = 70, HdrStereo = 72, Interleaved = false, Compact = false,
            Keyed = (sec, id) => sec == 3 && (id == GroupRouteId || id == GroupLevelId),
            NewValue = (o, e) => e.Id == GroupRouteId ? 0f : e.Value,
            DefaultName = new System.Text.RegularExpressions.Regex(@"^Grp \d+( (R|C|S|Sl|Sr|LFE))?$")
        };

        IEnumerable<int> Records(byte type) { return NameTable.Where(r => Data[r + 5] == type).OrderBy(r => r); }

        int PartnerOf(Obj o)
        {
            foreach (var b in o.Blocks) foreach (var e in b.Entries)
                    if (e.Id == LinkId && e.Index == 0) { int v = BitConverter.ToInt32(Data, e.Offset + 4); return v == 0 ? -1 : (v >> 16) & 0xFF; }
            return -1;
        }

        void SetPartner(byte[] buf, int bufBase, Obj proto, int idx, byte type)
        {
            foreach (var b in proto.Blocks) foreach (var e in b.Entries)
                    if (e.Id == LinkId && e.Index == 0)
                    {
                        int at = e.Offset + 4 - bufBase;
                        buf[at] = 0; buf[at + 1] = 0; buf[at + 2] = (byte)(idx < 0 ? 0 : idx); buf[at + 3] = idx < 0 ? (byte)0 : type;
                    }
        }

        List<AuxInfo> BusOrder(BusKind k)
        {
            var res = new List<AuxInfo>();
            foreach (var r in Records(k.Type))
            {
                var o = Find(k.Type, Data[r + 4]);
                if (o == null) continue;
                var a = new AuxInfo { Index = o.Index, Name = o.Name, Width = Data[r + 41] };
                if (a.Width == 2)
                {
                    int ri = PartnerOf(o);
                    if (ri >= 0) a.Legs.Add(ri); else a.Width = 1;
                }
                else if (a.Width > 2)
                {
                    // wider buses: no 0514 link; the record points at the first of width-1 consecutive type-07 legs
                    int first = Data[r + 55] == TypeBusRight ? Data[r + 54] : -1;
                    for (int j = 0; j < a.Width - 1 && first >= 0; j++) { if (Find(TypeBusRight, first + j) == null) { a.Legs.Clear(); break; } a.Legs.Add(first + j); }
                    if (a.Legs.Count != a.Width - 1) { a.Legs.Clear(); a.Width = 1; }
                }
                else a.Width = 1;
                a.Stereo = a.Width == 2;
                a.RightIndex = a.Width == 2 ? a.Legs[0] : a.Width > 2 ? a.Legs[1] : -1;
                res.Add(a);
            }
            return res;
        }

        /// <summary>Auxes in display order (Aux 1, Aux 2, ...).</summary>
        public List<AuxInfo> AuxOrder() { return BusOrder(AuxKind); }

        /// <summary>Groups in display order; includes Master (the first stereo group).</summary>
        public List<AuxInfo> GroupOrder() { return BusOrder(GroupKind); }

        /// <summary>Master is a type-06 group that must never be removed or used as a copy source.</summary>
        static bool IsMaster(AuxInfo a) { return a.Name == "Master"; }

        /// <summary>Sets the number of mono and stereo aux buses. Auxes are added after the last mono / last stereo aux
        /// and removed from the end; default "Aux n" names are renumbered.</summary>
        public void SetAuxCount(int mono, int stereo)
        {
            if (mono < 0 || stereo < 0 || mono + stereo < 1 || mono + 2 * stereo > SessionPlan.MaxAuxMono) throw new ArgumentOutOfRangeException("mono", "Unsupported aux configuration");
            SetBusCount(AuxKind, mono, stereo);
        }

        /// <summary>Sets the number of mono and stereo groups. Stereo includes Master, so it is at least 1.
        /// Like Quantum3, removed groups leave their index unused (no renumbering of internal indexes).</summary>
        public void SetGroupCount(int mono, int stereo)
        {
            if (mono < 0 || stereo < 1 || mono + 2 * stereo > SessionPlan.MaxAuxMono) throw new ArgumentOutOfRangeException("stereo", "Unsupported group configuration (stereo includes Master)");
            SetBusCount(GroupKind, mono, stereo);
        }

        void SetBusCount(BusKind k, int mono, int stereo)
        {
            for (int guard = 0; guard < 200; guard++)
            {
                var order = BusOrder(k);
                var m = order.Where(a => a.Width == 1).ToList(); var s = order.Where(a => a.Width == 2).ToList();
                var removableS = s.Where(a => !IsMaster(a)).ToList();
                if (m.Count < mono) AddBus(k, false);
                else if (s.Count < stereo) AddBus(k, true);
                else if (m.Count > mono) RemoveBus(k, m[m.Count - 1]);
                else if (s.Count > stereo && removableS.Count > 0) RemoveBus(k, removableS[removableS.Count - 1]);
                else break;
            }
            FinalizeBuses(k);
        }

        /// <summary>Applies a list of (offset, bytes) insertions and (offset, length) removals, highest offset first.</summary>
        void ApplyEdits(List<Tuple<int, int, byte[]>> edits)
        {
            if (!SpliceAll(edits))
                foreach (var ed in edits.OrderByDescending(t => t.Item1)) Splice(ed.Item1, ed.Item2, ed.Item3);
            Reparse();
        }

        /// <summary>The same bytes as splicing the edits one by one, highest offset first, but in one copy of the file: a new aux adds
        /// hundreds of routing entries and one full copy per entry made a 64-aux show take ~10 s. Returns false (nothing changed) for
        /// overlapping edits or edits in the header, which the one-by-one path handles.</summary>
        bool SpliceAll(List<Tuple<int, int, byte[]>> edits)
        {
            // one-by-one order: highest offset first, ties in list order, so at equal offsets the later edit's bytes end up first
            var ord = edits.Select((e, i) => new { e, i }).OrderBy(x => x.e.Item1).ThenByDescending(x => x.i).Select(x => x.e).ToList();
            int src = 0; long len = Data.Length;
            foreach (var ed in ord)
            {
                if (ed.Item1 < src || ed.Item1 <= SecTableEnd + 4 || ed.Item1 + ed.Item2 > Data.Length) return false;
                src = ed.Item1 + ed.Item2;
                len += (ed.Item3 == null ? 0 : ed.Item3.Length) - ed.Item2;
            }
            var nd = new byte[len];
            int s = 0, d = 0;
            foreach (var ed in ord)
            {
                int n = ed.Item1 - s;
                Buffer.BlockCopy(Data, s, nd, d, n); d += n;
                if (ed.Item3 != null) { Buffer.BlockCopy(ed.Item3, 0, nd, d, ed.Item3.Length); d += ed.Item3.Length; }
                s = ed.Item1 + ed.Item2;
            }
            Buffer.BlockCopy(Data, s, nd, d, Data.Length - s);
            // section table: the same shifts Splice makes, edit by edit
            var desc = edits.OrderByDescending(t => t.Item1).ToList();
            for (int t = SecTable; t <= SecTableEnd; t += 4)
            {
                int v = BitConverter.ToInt32(Data, t);
                foreach (var ed in desc)
                {
                    int delta = (ed.Item3 == null ? 0 : ed.Item3.Length) - ed.Item2;
                    if (v > ed.Item1) v = Math.Max(ed.Item1, v + delta);
                }
                Buffer.BlockCopy(BitConverter.GetBytes(v), 0, nd, t, 4);
            }
            Data = nd;
            return true;
        }

        void SetBlockCount(Block b, int newCount) { Buffer.BlockCopy(BitConverter.GetBytes(newCount), 0, Data, b.Offset + 4 + 44, 4); }

        static byte[] EntryBytes(ushort id, int idx, float v)
        {
            var r = new byte[8];
            Buffer.BlockCopy(BitConverter.GetBytes(id), 0, r, 0, 2);
            Buffer.BlockCopy(BitConverter.GetBytes((ushort)idx), 0, r, 2, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(v), 0, r, 4, 4);
            return r;
        }

        /// <summary>Adds a mono or stereo bus. Mono goes after the last mono bus, stereo after the last stereo bus (or Master);
        /// atEnd puts it after everything (a stereo bus about to be widened to LCR / LCRS / 5.1).</summary>
        int AddBus(BusKind k, bool stereo, bool atEnd = false)
        {
            var order = BusOrder(k);
            var proto = order.FirstOrDefault(a => a.Width == (stereo ? 2 : 1) && !IsMaster(a));
            if (proto == null) throw new InvalidDataException("Template has no " + (stereo ? "stereo" : "mono") + " " + k.Prefix + " bus to copy");
            int pos = atEnd ? order.Count : stereo ? order.FindLastIndex(a => a.Width <= 2 || IsMaster(a)) + 1 : order.FindLastIndex(a => a.Width == 1) + 1;
            int pred = pos > 0 ? order[pos - 1].Index : -1;
            int newIdx = Objects.Where(o => o.Type == k.Type).Max(o => (int)o.Index) + 1;
            int newR = stereo ? Objects.Where(o => o.Type == TypeBusRight).Max(o => (int)o.Index) + 1 : -1;
            if (newIdx > 255 || newR > 255) throw new InvalidDataException("Out of bus indexes");
            string name = k.Prefix + " " + (newIdx + 1);

            var edits = new List<Tuple<int, int, byte[]>>();
            // 1. objects (cloned before any count changes): bus after the last object of its type, R after the last type-07 object
            var po = Find(k.Type, proto.Index);
            edits.Add(Tuple.Create(ObjEnd(Objects.Where(o => o.Type == k.Type && o.Blocks.Count > 0).OrderBy(o => o.TrailerOffset).Last()), 0,
                CloneObject(po, newIdx, name, newR, TypeBusRight)));
            if (stereo)
            {
                var pr = Find(TypeBusRight, proto.RightIndex);
                edits.Add(Tuple.Create(ObjEnd(Objects.Where(o => o.Type == TypeBusRight && o.Blocks.Count > 0).OrderBy(o => o.TrailerOffset).Last()), 0,
                    CloneObject(pr, newR, name + " R", newIdx, k.Type)));
            }
            AdjustObjectCount(stereo ? 2 : 1);
            // 2. name table: record at its display position, R record after the last R record of this kind
            var recs = Records(k.Type).ToList();
            int protoRec = recs.First(r => Data[r + 4] == proto.Index);
            edits.Add(Tuple.Create(pos < recs.Count ? recs[pos] : recs[recs.Count - 1] + 125, 0, CloneRecord(protoRec, newIdx, name, newR, TypeBusRight)));
            BumpListCount(recs[0], 1);
            if (stereo)
            {
                var rRecs = Records(TypeBusRight).ToList();
                var mine = new HashSet<int>(order.SelectMany(a => a.Legs));
                int lastR = rRecs.LastOrDefault(r => mine.Contains(Data[r + 4]));
                int protoR = rRecs.First(r => Data[r + 4] == proto.RightIndex);
                edits.Add(Tuple.Create(lastR > 0 ? lastR + 125 : rRecs[0], 0, CloneRecord(protoR, newR, name + " R", newIdx, k.Type)));
                BumpListCount(rRecs[0], 1);
            }
            ApplyEdits(edits);
            // 3. routing entries keyed by bus index, in every object (the new ones included, so a new group routes to itself like in Quantum3)
            edits = new List<Tuple<int, int, byte[]>>();
            foreach (var o in Objects)
                foreach (var b in o.Blocks)
                {
                    var tmpl = b.Entries.Where(e => k.Keyed(b.Section, e.Id) && e.Index == proto.Index).ToList();
                    if (tmpl.Count == 0) continue;
                    if (k.Interleaved)
                    {
                        var bytes = new List<byte>();
                        foreach (var e in tmpl) bytes.AddRange(EntryBytes(e.Id, newIdx, k.NewValue(o, e)));
                        edits.Add(Tuple.Create(InsertPoint(b, e => k.Keyed(b.Section, e.Id), pred), 0, bytes.ToArray()));
                    }
                    else
                        foreach (var e in tmpl)
                        {
                            var id = e.Id;
                            edits.Add(Tuple.Create(InsertPoint(b, x => x.Id == id, pred), 0, EntryBytes(id, newIdx, k.NewValue(o, e))));
                        }
                    SetBlockCount(b, b.Entries.Count + tmpl.Count);
                }
            ApplyEdits(edits);
            return newIdx;
        }

        /// <summary>Offset just after the matching entries of bus 'pred' (or before the first matching entry when pred = -1).</summary>
        static int InsertPoint(Block b, Func<Entry, bool> match, int pred)
        {
            var m = b.Entries.Where(match).ToList();
            if (pred < 0) return m[0].Offset;
            var last = m.LastOrDefault(e => e.Index == pred);
            return last != null ? last.Offset + 8 : m[m.Count - 1].Offset + 8;
        }

        byte[] CloneObject(Obj proto, int idx, string name, int partnerIdx, byte partnerType)
        {
            int s = ObjStart(proto), e = ObjEnd(proto);
            var c = new byte[e - s];
            Buffer.BlockCopy(Data, s, c, 0, c.Length);
            foreach (var blk in proto.Blocks) PutName(c, blk.NameOffset - s, name);
            c[proto.TrailerOffset - s + 2] = (byte)idx;
            PutName(c, proto.TrailerOffset - s + 4, name);
            SetPartner(c, s, proto, partnerIdx, partnerType);
            // a copy starts with the default (not user-named) flag
            foreach (var blk in proto.Blocks) foreach (var en in blk.Entries)
                    if ((en.Id & 0xFF) == 0xFF && (en.Id >> 8) == blk.Section) Buffer.BlockCopy(BitConverter.GetBytes(0f), 0, c, en.Offset + 4 - s, 4);
            return c;
        }

        byte[] CloneRecord(int rec, int idx, string name, int partnerIdx, byte partnerType)
        {
            var c = new byte[125];
            Buffer.BlockCopy(Data, rec, c, 0, 125);
            c[4] = (byte)idx;
            PutName(c, 8, name);
            c[54] = partnerIdx < 0 ? (byte)0 : (byte)partnerIdx;
            c[55] = partnerIdx < 0 ? (byte)0 : partnerType;
            return c;
        }

        /// <summary>Name-table lists are preceded by a u32 count.</summary>
        void BumpListCount(int firstRec, int delta)
        {
            int at = firstRec - 4;
            Buffer.BlockCopy(BitConverter.GetBytes(BitConverter.ToInt32(Data, at) + delta), 0, Data, at, 4);
        }

        void RemoveBus(BusKind k, AuxInfo a)
        {
            var edits = new List<Tuple<int, int, byte[]>>();
            foreach (var o in Objects)
            {
                // entries inside the objects being deleted go with them; cutting them too would overlap (a group routes to itself)
                if ((o.Type == k.Type && o.Index == a.Index) || (o.Type == TypeBusRight && a.Legs.Contains(o.Index))) continue;
                foreach (var b in o.Blocks)
                {
                    var gone = b.Entries.Where(e => k.Keyed(b.Section, e.Id) && e.Index == a.Index).ToList();
                    if (gone.Count == 0) continue;
                    SetBlockCount(b, b.Entries.Count - gone.Count);
                    foreach (var e in gone) edits.Add(Tuple.Create(e.Offset, 8, (byte[])null));
                }
            }
            var ao = Find(k.Type, a.Index);
            edits.Add(Tuple.Create(ObjStart(ao), ObjEnd(ao) - ObjStart(ao), (byte[])null));
            int removed = 1;
            if (a.Legs.Count > 0)
            {
                var rRecs = Records(TypeBusRight).ToList();
                foreach (var leg in a.Legs)
                {
                    var ro = Find(TypeBusRight, leg);
                    if (ro != null) { edits.Add(Tuple.Create(ObjStart(ro), ObjEnd(ro) - ObjStart(ro), (byte[])null)); removed++; }
                    int rr = rRecs.FirstOrDefault(r => Data[r + 4] == leg);
                    if (rr > 0) { BumpListCount(rRecs[0], -1); edits.Add(Tuple.Create(rr, 125, (byte[])null)); }
                }
            }
            AdjustObjectCount(-removed);
            var recs = Records(k.Type).ToList();
            int ar = recs.First(r => Data[r + 4] == a.Index);
            BumpListCount(recs[0], -1);
            edits.Add(Tuple.Create(ar, 125, (byte[])null));
            ApplyEdits(edits);
            if (k.Compact) CompactIndexes(k, a.Index);
        }

        /// <summary>After removing bus 'gone', moves every index of that kind above it down by one (routing entries,
        /// objects, name table, R-half links).</summary>
        void CompactIndexes(BusKind k, int gone)
        {
            Action<int> dec = at => { Data[at] = (byte)(Data[at] - 1); };
            foreach (var o in Objects)
            {
                foreach (var b in o.Blocks)
                    foreach (var e in b.Entries)
                    {
                        if (k.Keyed(b.Section, e.Id) && e.Index > gone)
                            Buffer.BlockCopy(BitConverter.GetBytes((ushort)(e.Index - 1)), 0, Data, e.Offset + 2, 2);
                        if (o.Type == TypeBusRight && e.Id == LinkId && e.Index == 0 && Data[e.Offset + 7] == k.Type && Data[e.Offset + 6] > gone)
                            dec(e.Offset + 6);
                    }
                if (o.Type == k.Type && o.Index > gone) dec(o.TrailerOffset + 2);
            }
            foreach (var r in Records(k.Type)) if (Data[r + 4] > gone) dec(r + 4);
            foreach (var r in Records(TypeBusRight)) if (Data[r + 55] == k.Type && Data[r + 54] > gone) dec(r + 54);
            Reparse();
        }

        /// <summary>Renumbers default names, name-table numbers/widths, all bus slots, header counts and the kind's banks.</summary>
        void FinalizeBuses(BusKind k)
        {
            var order = BusOrder(k);
            for (int n = 0; n < order.Count; n++)
            {
                var a = order[n];
                bool dflt = k.DefaultName.IsMatch(a.Name);
                if (dflt) RenameRaw(k.Type, a.Index, k.Prefix + " " + (n + 1));
                var legNames = LegNames(a.Width);
                for (int j = 0; j < a.Legs.Count && j < legNames.Length; j++)
                {
                    var ro = Find(TypeBusRight, a.Legs[j]);
                    if (ro != null && (k.DefaultName.IsMatch(ro.Name) || (dflt && ro.Name.StartsWith(k.Prefix + " "))))
                        RenameRaw(TypeBusRight, a.Legs[j], k.Prefix + " " + (n + 1) + " " + legNames[j]);
                }
            }
            // numbers and widths
            var recs = Records(k.Type).ToList();
            for (int n = 0; n < recs.Count; n++)
            {
                PutU16(recs[n] + 6, n + 1);
                var a = order.FirstOrDefault(x => x.Index == Data[recs[n] + 4]);
                if (a != null) Data[recs[n] + 41] = (byte)a.Width;
            }
            var rRecs = Records(TypeBusRight).ToList();
            for (int n = 0; n < rRecs.Count; n++) PutU16(rRecs[n] + 6, n + 1);
            // bus slots: groups then auxes, display order; R gets the next slot
            var rRecByIdx = rRecs.ToDictionary(r => (int)Data[r + 4], r => r);
            int slot = 0;
            foreach (var kind in new[] { GroupKind, AuxKind })
            {
                var ord = BusOrder(kind);
                foreach (var r in Records(kind.Type).ToList())
                {
                    PutU16(r + 84, slot++);
                    var a = ord.FirstOrDefault(x => x.Index == Data[r + 4]);
                    if (a != null) foreach (var leg in a.Legs) if (rRecByIdx.ContainsKey(leg)) PutU16(rRecByIdx[leg] + 84, slot++);
                }
            }
            // solo buses (type 0B, 8 slots each) follow the auxes in the slot sequence
            var solo = Records(0x0B).ToList();
            if (solo.Count > 0)
            {
                int first = solo.Min(r => (int)BitConverter.ToUInt16(Data, r + 84));
                foreach (var r in solo) PutU16(r + 84, BitConverter.ToUInt16(Data, r + 84) - first + slot);
            }
            PutU16(k.HdrMono, order.Count(a => a.Width == 1));
            PutU16(k.HdrStereo, order.Count(a => a.Width == 2));
            if (k.Type == TypeGroup) { PutU16(HdrLcr, order.Count(a => a.Width == 3)); PutU16(HdrLcrs, order.Count(a => a.Width == 4)); PutU16(Hdr51, order.Count(a => a.Width == 6)); }
            RebuildBanks(k.Type, order.Select(a => a.Index).ToList(), k.Prefix);
            Reparse();
        }

        void PutU16(int at, int v) { Data[at] = (byte)(v & 0xFF); Data[at + 1] = (byte)((v >> 8) & 0xFF); }

        /// <summary>Renames an object without marking it user-named.</summary>
        void RenameRaw(byte type, int index0, string name)
        {
            var o = Find(type, index0);
            if (o == null) return;
            foreach (var blk in o.Blocks) WriteName(blk.NameOffset, name);
            WriteName(o.TrailerOffset + 4, name);
            foreach (var cb in NameTable) if (Data[cb + 4] == index0 && Data[cb + 5] == type) WriteName(cb + 8, name);
            o.Name = Encoding.ASCII.GetString(ToAscii(name));
        }

        /// <summary>Sets the session title shown in Quantum3 (header area) if present.</summary>
        public string Describe()
        {
            var order = AuxOrder();
            return string.Format("{0} inputs, {1} auxes ({2} stereo), {3} matrix outs, {4} objects",
                Count(TypeInput), order.Count, order.Count(a => a.Stereo), Count(TypeMatrix), ObjectCountField);
        }
    }

    /// <summary>Known Quantum3 parameters: (section, paramId, value transform).</summary>
    public static class Q3Params
    {
        // input channel
        public const uint SecInput = 1, SecAuxSends = 2, SecEq = 4, SecFilters = 7, SecFader = 12, SecPan = 13;
        public const ushort Trim = 0x0101;
        public const ushort FilterIn = 0x0703, FilterFreq = 0x0705;    // index 0 = LPF, 1 = HPF
        public const ushort EqIn = 0x0402, EqFreq = 0x0405, EqQ = 0x0406, EqGain = 0x0407;   // index 0..3 = band 1..4 (band 1 = high)
        public const ushort Fader = 0x0C21, Mute = 0x0C22;
        public const ushort SendLevel = 0x0201, SendOn = 0x0202, SendPan = 0x0203;          // index = aux-1
        public const ushort SendPre = 0x0204;                                                // 1 = pre-fader (Session Structure "aux sends Pre-Fader")
        public const ushort Pan = 0x0D23;

        // stored values differ from the OSC/display values for some params
        public static float HpfStore(double hz) { return (float)(hz * 0.8); }
        public static float LpfStore(double hz) { return (float)(hz * 1.25); }
        public static float PanStore(double p01) { return (float)((p01 - 0.5) * 2); }
        public const float MinusInf = -150f;
    }
}
