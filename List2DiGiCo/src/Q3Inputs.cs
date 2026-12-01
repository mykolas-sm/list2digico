using System;
using System.Collections.Generic;
using System.Linq;

namespace List2DiGiCo
{
    /// <summary>Input channel order and stereo inputs (verified 2026-11-30, docs/Q3_SES_FORMAT.md "Stereo input channels").
    /// Channel order is the input name-record order. A stereo input is one object with width 2 in its record and
    /// sec 14 0EE8 = 2, sec 8 08E8.0/.1 = 2, sec 29 1D3F = 1. The R source field is not mapped: Quantum3 discards 0100.1, and 0101 is the alt input.</summary>
    public partial class Q3Session
    {
        const int HdrInputs = 38;
        public static int MaxChannelPaths { get { return SessionPlan.MaxInputs; } }

        /// <summary>Object index of each channel in display order (channel n = list[n-1]).</summary>
        public List<int> ChannelObjects()
        {
            return Records(TypeInput).Select(r => (int)Data[r + 4]).Where(i => Find(TypeInput, i) != null).ToList();
        }

        public bool IsStereoChannel(int obj)
        {
            int r = Records(TypeInput).FirstOrDefault(x => Data[x + 4] == obj);
            return r > 0 && Data[r + 41] == 2;
        }

        /// <summary>Sets mono / stereo per channel (index = channel - 1) and renumbers the processing slots.</summary>
        public void SetChannelWidths(IList<bool> stereo)
        {
            var objs = ChannelObjects();
            int paths = objs.Count + objs.Where((o, n) => n < stereo.Count && stereo[n]).Count();
            if (paths > MaxChannelPaths) throw new ArgumentOutOfRangeException("stereo", "Stereo channels use two processing paths: " + paths + " > " + MaxChannelPaths);
            var recs = Records(TypeInput).ToList();
            int slot = 0;
            foreach (var r in recs)
            {
                int obj = Data[r + 4];
                int n = objs.IndexOf(obj);
                bool st = n >= 0 && n < stereo.Count && stereo[n];
                Data[r + 41] = (byte)(st ? 2 : 1);
                PutU16(r + 84, slot);
                slot += st ? 2 : 1;
                float w = st ? 2f : 1f;
                SetParam(TypeInput, obj, 14, 0x0EE8, 0, w);
                SetParam(TypeInput, obj, 8, 0x08E8, 0, w);
                SetParam(TypeInput, obj, 8, 0x08E8, 1, w);
                SetParam(TypeInput, obj, 29, 0x1D3F, 0, st ? 1f : 0f);
            }
            PutU16(HdrInputs, objs.Count);
        }

    }
}
