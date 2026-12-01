using System;
using System.Linq;

namespace List2DiGiCo
{
    /// <summary>Group routing, matrix, direct outs and output allocation (verified 2026-11-30, see docs/Q3_SES_FORMAT.md
    /// "Routing, groups and matrix").</summary>
    public partial class Q3Session
    {
        public const byte TypeMatrixIn = 0x0F, TypeMatrixOut = 0x10;
        const uint SecRouting = 3, SecMatrixSends = 6, SecOutputs = 14;
        const ushort MatrixLevelId = 0x0624, MatrixOnId = 0x0625, DirectPreId = 0x0E3E;

        /// <summary>Input channel -> group (group = internal group index, Master included).</summary>
        public bool RouteToGroup(int ch0, int group, bool on)
        {
            return SetParam(TypeInput, ch0, SecRouting, GroupRouteId, group, on ? 1f : 0f);
        }

        /// <summary>Group (or one of its legs: type 07) -> group, through the same routing slots inputs use (sec 3 id 0309, index = target group).</summary>
        public bool RouteBusToGroup(byte type, int index, int group, bool on)
        {
            return SetParam(type, index, SecRouting, GroupRouteId, group, on ? 1f : 0f);
        }

        public bool? IsBusRoutedToGroup(byte type, int index, int group)
        {
            var v = GetParam(type, index, SecRouting, GroupRouteId, group);
            return v.HasValue ? v.Value > 0.5f : (bool?)null;
        }

        public bool? IsRoutedToGroup(int ch0, int group)
        {
            var v = GetParam(TypeInput, ch0, SecRouting, GroupRouteId, group);
            return v.HasValue ? v.Value > 0.5f : (bool?)null;
        }

        /// <summary>Names a bus and its legs "&lt;name&gt; R" (or C, R, S / Sl, Sr, LFE) like the console does.</summary>
        public void NameBus(byte type, AuxInfo a, string name)
        {
            SetName(type, a.Index, name);
            var legs = LegNames(a.Width);
            // cut the console (ASCII) form: "ß" -> "ss", "Æ" -> "AE" grow the name, and cutting first let the " R" suffix fall off
            name = System.Text.Encoding.ASCII.GetString(ToAscii(name));
            for (int j = 0; j < a.Legs.Count && j < legs.Length; j++)
            {
                if (Find(TypeBusRight, a.Legs[j]) == null) continue;
                string sfx = " " + legs[j];
                SetName(TypeBusRight, a.Legs[j], name.Length > 31 - sfx.Length ? name.Substring(0, 31 - sfx.Length) + sfx : name + sfx);
            }
        }

        /// <summary>Matrix input source: a bus leg (leg 1 = right half of a stereo bus). busType 0 = no source.</summary>
        public bool SetMatrixSource(int in0, byte busType, int busIndex, int leg)
        {
            uint raw = busType == 0 ? 0u : Ref(busType, busIndex) | (uint)((leg & 0xFF) << 8);
            return SetRaw(TypeMatrixIn, in0, 1, SourceId, 0, raw);
        }

        /// <summary>Matrix input -> matrix output level; null = send off.</summary>
        public bool SetMatrixSend(int in0, int out0, double? db)
        {
            bool a = SetParam(TypeMatrixIn, in0, SecMatrixSends, MatrixOnId, out0, db.HasValue ? 1f : 0f);
            bool b = SetParam(TypeMatrixIn, in0, SecMatrixSends, MatrixLevelId, out0, db.HasValue ? (float)Math.Max(-150, Math.Min(10, db.Value)) : -150f);
            return a && b;
        }

        /// <summary>Direct outputs of every input channel pre-fader (true) or post-fader.</summary>
        public int SetDirectOutsPre(bool pre)
        {
            int n = 0;
            for (int ch = 0; ch < Count(TypeInput); ch++) if (SetParam(TypeInput, ch, SecOutputs, DirectPreId, 0, pre ? 1f : 0f)) n++;
            return n;
        }

        /// <summary>True when some output socket is fed from this bus leg.</summary>
        public bool FeedsAnySocket(byte busType, int busIndex)
        {
            uint r = Ref(busType, busIndex);
            foreach (var s in Sockets(true))
            {
                var v = GetRaw(s.Type, s.Index, SecSocketOut, OutSourceId, 0);
                if (v.HasValue && v.Value == r) return true;
            }
            return false;
        }

        /// <summary>True when nothing feeds the socket and no bus claims it.</summary>
        public bool IsOutputFree(SocketInfo s)
        {
            if (s == null) return false;
            var src = GetRaw(s.Type, s.Index, SecSocketOut, OutSourceId, 0);
            if (src.HasValue && src.Value != 0) return false;
            uint r = Ref(s.Type, s.Index);
            return !Objects.Any(o => o.Blocks.Any(b => b.Section == SecOutputs && b.Entries.Any(e => e.Id == ClaimId && BitConverter.ToUInt32(BitConverter.GetBytes(e.Value), 0) == r)));
        }
    }
}
