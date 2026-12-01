using System;
using System.Text;

namespace List2DiGiCo
{
    /// <summary>Session title (Session Structure "session title", shown as "Session:" on the Master screen).
    /// Verified 2026-11-30: u16 length @458, then that many ASCII bytes, then the header's closing `DB 00`.</summary>
    public partial class Q3Session
    {
        public const int TitleAt = 458, TitleMax = 31;

        /// <summary>Sample rate (verified 2026-11-30 by restructuring 48k -> 96k in Quantum3): f32 Hz @119, code byte @135 (1 = 48k, 4 = 96k),
        /// and per rack link in section 3 a record "02 xx 39 02 [u16 channels]" with 64 channels at 48k, 32 at 96k. Quantum3 does not recompute those on load.</summary>
        public const int RateAt = 119, RateCodeAt = 135;

        public int SampleRate
        {
            get
            {
                if (Data.Length < 140) return 0;
                float f = BitConverter.ToSingle(Data, RateAt);
                return f == 48000f ? 48000 : f == 96000f ? 96000 : 0;
            }
        }

        public bool SetSampleRate(int hz)
        {
            if (hz != 48000 && hz != 96000) return false;
            if (SampleRate == 0 || (Data[RateCodeAt] != 1 && Data[RateCodeAt] != 4)) return false;
            Buffer.BlockCopy(BitConverter.GetBytes((float)hz), 0, Data, RateAt, 4);
            Data[RateCodeAt] = (byte)(hz == 96000 ? 4 : 1);
            ushort from = (ushort)(hz == 96000 ? 64 : 32), to = (ushort)(hz == 96000 ? 32 : 64);
            foreach (int r in PortRecords())
                if (BitConverter.ToUInt16(Data, r + 4) == from)
                    Buffer.BlockCopy(BitConverter.GetBytes(to), 0, Data, r + 4, 2);
            return true;
        }

        /// <summary>Quantum 338 Pulse session (156 channels, 74 bus paths): bit 0x10 of header byte 37 (verified 2026-12-01: the only
        /// change when Quantum3 with the Pulse extension saves a regular session). A Pulse session needs the Pulse extension to load.</summary>
        public const int PulseAt = 37;
        public const byte PulseBit = 0x10;
        public bool Pulse { get { return Data.Length > PulseAt && (Data[PulseAt] & PulseBit) != 0; } }
        public void SetPulse(bool on) { if (Data.Length > PulseAt) Data[PulseAt] = (byte)(on ? Data[PulseAt] | PulseBit : Data[PulseAt] & ~PulseBit); }

        bool TitleLayoutOk(out int len)
        {
            len = Data.Length > TitleAt + 2 ? BitConverter.ToUInt16(Data, TitleAt) : -1;
            return len >= 0 && len <= 255 && TitleAt + 3 + len < Data.Length && Data[TitleAt + 2 + len] == 0xDB && Data[TitleAt + 3 + len] == 0;
        }

        public string Title
        {
            get { int n; return TitleLayoutOk(out n) ? Encoding.ASCII.GetString(Data, TitleAt + 2, n) : null; }
        }

        /// <summary>Writes the title (printable ASCII, max 31 chars). False if the header is not laid out as expected.</summary>
        public bool SetTitle(string title)
        {
            int n;
            if (!TitleLayoutOk(out n)) return false;
            var sb = new StringBuilder();
            // accented letters lose the accent like channel names do ("Žalgiris" -> "Zalgiris", was "algiris"); plain ASCII is kept exactly
            foreach (var c in (title ?? "").Trim())
            {
                string add = c >= 32 && c < 127 ? c.ToString() : char.IsWhiteSpace(c) ? " " : Encoding.ASCII.GetString(Q3Session.ToAscii(c.ToString()));
                foreach (var a in add) if (sb.Length < TitleMax) sb.Append(a);
            }
            var t = Encoding.ASCII.GetBytes(sb.ToString().Trim());   // a dropped emoji can leave an edge space (ASCII titles are trimmed already)
            int oldEnd = TitleAt + 2 + n;
            Splice(TitleAt + 2, n, t);
            Buffer.BlockCopy(BitConverter.GetBytes((ushort)t.Length), 0, Data, TitleAt, 2);
            // the title section's own end entry (== old end) is not moved by Splice (it only shifts entries past the edit)
            for (int s = SecTable; s <= SecTableEnd; s += 4)
                if (BitConverter.ToInt32(Data, s) == oldEnd) Buffer.BlockCopy(BitConverter.GetBytes(TitleAt + 2 + t.Length), 0, Data, s, 4);
            Reparse();
            return true;
        }
    }
}
