using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace List2DiGiCo
{
    /// <summary>LCR / LCRS / 5.1 groups (verified 2026-11-30, docs/Q3_SES_FORMAT.md "LCR / LCRS / 5.1 groups").
    /// A wide bus is a type-06 main (the L leg) plus width-1 consecutive type-07 legs (C, R, then S or Sl, Sr, LFE). Its name record
    /// holds the width (+41) and the first leg (+54/+55); the legs' records point back at the main. No 0514 links, 1D3F = 0.
    /// Master takes the widest format in use; the other wide groups follow the stereo groups, LCR first, then LCRS, then 5.1.</summary>
    public partial class Q3Session
    {
        const int HdrLcr = 74, HdrLcrs = 76, Hdr51 = 80;
        const uint SecLink = 5, SecStereoLink = 29;
        const ushort StereoLinkId = 0x1D3F;

        /// <summary>Leg names after the main (L) leg, by width.</summary>
        public static string[] LegNames(int width)
        {
            switch (width)
            {
                case 2: return new[] { "R" };
                case 3: return new[] { "C", "R" };
                case 4: return new[] { "C", "R", "S" };
                case 6: return new[] { "C", "R", "Sl", "Sr", "LFE" };
                default: return new string[0];
            }
        }

        public static bool IsMasterBus(AuxInfo a) { return a != null && IsMaster(a); }

        /// <summary>Group structure as in the Session Structure dialog: mono, stereo (Master included only while it is stereo),
        /// and the LCR / LCRS / 5.1 counts (Master included when it has that format).</summary>
        public void SetGroupLayout(int mono, int stereo, int lcr, int lcrs, int five)
        {
            if (mono < 0 || stereo < 0 || lcr < 0 || lcrs < 0 || five < 0) throw new ArgumentOutOfRangeException("mono", "Negative group count");
            int masterWidth = five > 0 ? 6 : lcrs > 0 ? 4 : lcr > 0 ? 3 : 2;
            if (masterWidth == 2 && stereo < 1) throw new ArgumentOutOfRangeException("stereo", "Stereo groups include Master, so at least 1");

            // 1. drop wide groups other than Master (re-added below in console order)
            for (int guard = 0; guard < 64; guard++)
            {
                var wide = BusOrder(GroupKind).LastOrDefault(a => a.Width > 2 && !IsMaster(a));
                if (wide == null) break;
                RemoveBus(GroupKind, wide);
            }
            // 2. Master's format
            var master = BusOrder(GroupKind).FirstOrDefault(IsMaster);
            if (master == null) throw new InvalidDataException("Template has no Master group");
            if (master.Width != masterWidth)
            {
                UnpatchBus(TypeGroup, master);
                if (master.Width > 2) Narrow(GroupKind, master);
                if (masterWidth > 2) Widen(GroupKind, BusOrder(GroupKind).First(IsMaster), masterWidth);
            }
            // 3. wide groups after the stereo ones, copied from a stereo group (before stereo groups may be removed)
            foreach (var f in new[] { Tuple.Create(3, lcr), Tuple.Create(4, lcrs), Tuple.Create(6, five) })
                for (int n = f.Item2 - (masterWidth == f.Item1 ? 1 : 0); n > 0; n--)
                {
                    int idx = AddBus(GroupKind, true, true);
                    Widen(GroupKind, BusOrder(GroupKind).First(a => a.Index == idx), f.Item1);
                }
            // 4. mono / stereo counts, then numbering, slots, header and banks
            SetBusCount(GroupKind, mono, stereo);
        }

        /// <summary>Stereo bus -> wider bus: the R leg becomes C and the other legs are new consecutive type-07 objects after it.</summary>
        void Widen(BusKind k, AuxInfo a, int width)
        {
            if (a.Width != 2) throw new InvalidOperationException("Only a stereo bus can be widened");
            int first = a.Legs[0], extra = width - 2;
            for (int j = 1; j <= extra; j++)
                if (Objects.Any(o => o.Type == TypeBusRight && o.Index == first + j) || Records(TypeBusRight).Any(r => Data[r + 4] == first + j))
                    throw new InvalidDataException("No room for the " + a.Name + " legs (type-07 index " + (first + j) + " is in use)");
            if (first + extra > 255) throw new InvalidDataException("Out of bus indexes");
            string baseName = a.Name;
            var names = LegNames(width);
            var protoObj = Find(TypeBusRight, first);
            var rRecs = Records(TypeBusRight).ToList();
            int firstRec = rRecs.First(r => Data[r + 4] == first);

            var objs = new List<byte>(); var recs = new List<byte>();
            for (int j = 1; j <= extra; j++)
            {
                string nm = baseName + " " + names[j];
                objs.AddRange(CloneObject(protoObj, first + j, nm, -1, 0));
                recs.AddRange(CloneRecord(firstRec, first + j, nm, a.Index, k.Type));
            }
            // objects stay sorted by index: after the last type-07 object below the new ones
            var before = Objects.Where(o => o.Type == TypeBusRight && o.Blocks.Count > 0 && o.Index <= first).OrderBy(o => o.Index).Last();
            var edits = new List<Tuple<int, int, byte[]>>
            {
                Tuple.Create(ObjEnd(before), 0, objs.ToArray()),
                Tuple.Create(firstRec + 125, 0, recs.ToArray())
            };
            AdjustObjectCount(extra);
            BumpListCount(rRecs[0], extra);
            ApplyEdits(edits);

            RenameRaw(TypeBusRight, first, baseName + " " + names[0]);
            SetRaw(k.Type, a.Index, SecLink, LinkId, 0, 0);
            for (int j = 0; j <= extra; j++)
            {
                SetRaw(TypeBusRight, first + j, SecLink, LinkId, 0, 0);
                SetParam(TypeBusRight, first + j, SecStereoLink, StereoLinkId, 0, 0f);
            }
            SetParam(k.Type, a.Index, SecStereoLink, StereoLinkId, 0, 0f);
            int mainRec = Records(k.Type).First(r => Data[r + 4] == a.Index);
            Data[mainRec + 41] = (byte)width; Data[mainRec + 54] = (byte)first; Data[mainRec + 55] = TypeBusRight;
            Reparse();
        }

        /// <summary>Wider bus -> stereo: keeps the R leg (relinked to the main), removes the others.</summary>
        void Narrow(BusKind k, AuxInfo a)
        {
            if (a.Width <= 2) return;
            int r = a.Legs[1];
            var gone = a.Legs.Where(x => x != r).ToList();
            var edits = new List<Tuple<int, int, byte[]>>();
            var rRecs = Records(TypeBusRight).ToList();
            foreach (var leg in gone)
            {
                var o = Find(TypeBusRight, leg);
                if (o != null) edits.Add(Tuple.Create(ObjStart(o), ObjEnd(o) - ObjStart(o), (byte[])null));
                int rr = rRecs.FirstOrDefault(x => Data[x + 4] == leg);
                if (rr > 0) { BumpListCount(rRecs[0], -1); edits.Add(Tuple.Create(rr, 125, (byte[])null)); }
            }
            AdjustObjectCount(-gone.Count(leg => Find(TypeBusRight, leg) != null));
            ApplyEdits(edits);
            SetRaw(k.Type, a.Index, SecLink, LinkId, 0, (uint)(TypeBusRight << 24 | r << 16));
            SetRaw(TypeBusRight, r, SecLink, LinkId, 0, (uint)(k.Type << 24 | a.Index << 16));
            SetParam(k.Type, a.Index, SecStereoLink, StereoLinkId, 0, 1f);
            SetParam(TypeBusRight, r, SecStereoLink, StereoLinkId, 0, 1f);
            int mainRec = Records(k.Type).First(x => Data[x + 4] == a.Index);
            Data[mainRec + 41] = 2; Data[mainRec + 54] = (byte)r; Data[mainRec + 55] = TypeBusRight;
            RenameRaw(TypeBusRight, r, a.Name + " R");
            Reparse();
        }

        /// <summary>Removes every output patch fed by the bus or its legs, as Quantum3 does when a bus changes format.</summary>
        void UnpatchBus(byte type, AuxInfo a)
        {
            var refs = new HashSet<uint> { Ref(type, a.Index) };
            foreach (var leg in a.Legs) refs.Add(Ref(TypeBusRight, leg));
            foreach (var s in Sockets(true))
            {
                var v = GetRaw(s.Type, s.Index, SecSocketOut, OutSourceId, 0);
                if (v.HasValue && refs.Contains(v.Value)) SetRaw(s.Type, s.Index, SecSocketOut, OutSourceId, 0, 0);
            }
            SetRaw(type, a.Index, SecOutputs, ClaimId, 0, 0);
            foreach (var leg in a.Legs) SetRaw(TypeBusRight, leg, SecOutputs, ClaimId, 0, 0);
        }
    }
}
