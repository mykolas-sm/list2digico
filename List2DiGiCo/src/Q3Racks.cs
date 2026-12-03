using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace List2DiGiCo
{
    /// <summary>Port-rack card layout (template read 2026-11-30, see docs/Q3_SES_FORMAT.md "Racks and cards").
    /// Section 3 holds one record per rack link: "02 [2n-1] 39 02 [u16 ch]", then 6-byte slot entries with the card code at byte 3:
    /// entries 0..7 = input side, 8..15 = output side. A card with both sides (AES i/o) is listed on both.
    /// The rack's socket objects (inputs 1C+n, outputs 4E+n, 56 each) are named after the cards: "1:Mic 1..56", "1:Line out 1..24", "1:AES out 1..16".</summary>
    public partial class Q3Session
    {
        public const int RackSideSlots = 8;

        /// <summary>Card codes seen in Quantum3 sessions, by the socket name they give.</summary>
        public static readonly Dictionary<string, byte> CardCodes = new Dictionary<string, byte>(StringComparer.OrdinalIgnoreCase)
        {
            { "Mic", 0x16 }, { "Line in", 0x15 }, { "AES i/o", 0x07 }, { "Line out", 0x01 }, { "AES out", 0x03 }, { "Aviom", 0x08 }
        };

        /// <summary>Offset of the 0x39 byte of each port rack's record, by rack number (1, 2, 3...).</summary>
        public Dictionary<int, int> RackRecords()
        {
            // by port order: the device and connection bytes before 0x39 change with Audio I/O (Q3Ports.cs)
            var d = new Dictionary<int, int>();
            var recs = PortRecords();
            for (int k = 0; k < recs.Count; k++) d[k + 1] = recs[k] + 2;
            return d;
        }

        /// <summary>Card codes of one side of a rack (0 = empty slot); null when the rack has no record.</summary>
        public byte[] RackCards(int rack, bool outputs)
        {
            int p;
            if (!RackRecords().TryGetValue(rack, out p)) return null;
            var r = new byte[RackSideSlots];
            for (int s = 0; s < RackSideSlots; s++) r[s] = Data[p + 6 + 6 * ((outputs ? RackSideSlots : 0) + s)];
            return r;
        }

        /// <summary>Sets a rack's cards and renames its sockets to match. kinds = one socket kind per socket in order ("Mic", "Mic", ...);
        /// cards are taken 8 sockets at a time. Sockets past the last card keep their names. Returns false when the rack or a card code is unknown.</summary>
        public bool ConformRack(int rack, bool outputs, IList<string> kinds, StringBuilder log)
        {
            int p;
            if (!RackRecords().TryGetValue(rack, out p)) { if (log != null) log.AppendLine("Rack " + rack + ": no rack record in the template."); return false; }
            var codes = new byte[RackSideSlots];
            for (int s = 0; s < RackSideSlots && s * 8 < kinds.Count; s++)
            {
                byte c;
                if (string.IsNullOrEmpty(kinds[s * 8])) continue;   // an empty slot (or one with a card for the other side)
                if (!CardCodes.TryGetValue(kinds[s * 8], out c)) { if (log != null) log.AppendLine("Rack " + rack + ": no card code for '" + kinds[s * 8] + "'."); return false; }
                codes[s] = c;
            }
            byte type = (byte)((outputs ? 0x4E : 0x1C) + rack);
            var socks = Objects.Where(o => o.Type == type && o.Blocks.Count > 0).OrderBy(o => o.Index).ToList();
            // the flag byte before the code stays: Quantum3 keeps 80 on a MiniRack slot it gives a card (checked 2026-12-03)
            for (int s = 0; s < RackSideSlots; s++) Data[p + 6 + 6 * ((outputs ? RackSideSlots : 0) + s)] = codes[s];
            var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var groups = new string[RackSideSlots];
            for (int i = 0; i < socks.Count && i < kinds.Count; i++)
            {
                if (string.IsNullOrEmpty(kinds[i])) { RenameSocket(socks[i], ""); continue; }
                int n; seen.TryGetValue(kinds[i], out n); seen[kinds[i]] = ++n;
                RenameSocket(socks[i], rack + ":" + kinds[i] + " " + n);
                if (i % 8 == 0 && i / 8 < RackSideSlots) groups[i / 8] = GroupLabel(kinds[i], outputs) + " " + n + "-" + (n + 7);
            }
            if (!SetRackGroupNames(rack, outputs, groups) && log != null) log.AppendLine("Rack " + rack + ": card group names not found; the patch screen keeps the old ones.");
            return true;
        }

        /// <summary>Group label Quantum3 gives a card: outputs say "Line" / "AES" where the sockets say "Line out" / "AES out".</summary>
        static string GroupLabel(string kind, bool outputs)
        {
            if (outputs && string.Equals(kind, "Line out", StringComparison.OrdinalIgnoreCase)) return "Line";
            if (string.Equals(kind, "AES out", StringComparison.OrdinalIgnoreCase)) return "AES";
            return kind;
        }

        const string GroupListHead = "Misc\r\nGraphic EQs\r\nEffects\r\nSpice Rack\r\n";

        /// <summary>Card group names ("Mic 1-8") live in two CRLF text lists before the objects, inputs first then outputs:
        /// [u32 length][text]. After the "Local ..." lines come 8 lines per port rack. null / "" = empty slot.</summary>
        bool SetRackGroupNames(int rack, bool outputs, string[] names)
        {
            var head = Encoding.ASCII.GetBytes(GroupListHead);
            int at = -1;
            for (int k = 0, from = 0; k <= (outputs ? 1 : 0); k++)
            {
                at = IndexOf(Data, head, from);
                if (at < 0) return false;
                from = at + head.Length;
            }
            if (at < 4) return false;
            int len = BitConverter.ToInt32(Data, at - 4);
            if (len < head.Length || at + len > Data.Length || Data[at + len - 2] != 0x0D || Data[at + len - 1] != 0x0A) return false;
            var lines = Encoding.ASCII.GetString(Data, at, len - 2).Split(new[] { "\r\n" }, StringSplitOptions.None).ToList();
            int first = lines.FindLastIndex(l => l.StartsWith("Local ", StringComparison.OrdinalIgnoreCase)) + 1;
            int start = first + RackSideSlots * (rack - 1);
            if (first <= 0 || start + RackSideSlots > lines.Count) return false;   // EnsureGroupSlots pads the lists for added ports
            for (int s = 0; s < RackSideSlots; s++) lines[start + s] = names[s] ?? "";
            var text = Encoding.ASCII.GetBytes(string.Join("\r\n", lines) + "\r\n");
            if (text.Length == len) { Buffer.BlockCopy(text, 0, Data, at, len); return true; }
            var block = new byte[4 + text.Length];
            Buffer.BlockCopy(BitConverter.GetBytes(text.Length), 0, block, 0, 4);
            Buffer.BlockCopy(text, 0, block, 4, text.Length);
            Splice(at - 4, 4 + len, block);
            Reparse();
            return true;
        }

        static int IndexOf(byte[] hay, byte[] needle, int from)
        {
            for (int i = Math.Max(0, from); i <= hay.Length - needle.Length; i++)
            {
                int j = 0;
                while (j < needle.Length && hay[i + j] == needle[j]) j++;
                if (j == needle.Length) return i;
            }
            return -1;
        }

        /// <summary>Renames a socket object in its block headers and trailer, leaving its "user named" flag alone.</summary>
        void RenameSocket(Obj o, string name)
        {
            var ascii = Encoding.ASCII.GetString(ToAscii(name));
            if (o.Name == ascii) return;
            foreach (var blk in o.Blocks) WriteName(blk.NameOffset, name);
            WriteName(o.TrailerOffset + 4, name);
            foreach (var cb in NameTable)
                if (Data[cb + 4] == o.Index && Data[cb + 5] == o.Type) WriteName(cb + 8, name);
            o.Name = ascii;
        }
    }
}
