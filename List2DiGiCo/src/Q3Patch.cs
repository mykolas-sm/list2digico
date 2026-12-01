using System;
using System.Collections.Generic;
using System.Linq;

namespace List2DiGiCo
{
    /// <summary>A physical socket object (rack input or output). Name as Quantum3 stores it, e.g. "1:Mic 6" = rack/port 1, Mic 6.</summary>
    public class SocketInfo
    {
        public byte Type; public int Index; public string Name; public bool Output;
        public override string ToString() { return Display(Name); }

        /// <summary>"1:Mic 6" -> "Rack 1 · Mic 6", "0:Mic 2" -> "Local · Mic 2".</summary>
        public static string Display(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            int c = name.IndexOf(':');
            if (c <= 0) return name;
            var rack = name.Substring(0, c);
            return (rack == "0" ? "Local" : "Rack " + rack) + " · " + name.Substring(c + 1);
        }

        /// <summary>A stereo input's R socket: the one after L on the same rack ("1:Mic 39" -> "1:Mic 40").
        /// Quantum3 stores only L (it discards any R value written), so R always follows L.</summary>
        public static string RightOf(string left)
        {
            if (string.IsNullOrEmpty(left)) return "";
            var m = System.Text.RegularExpressions.Regex.Match(left, @"^(.*?)(\d+)\s*$");
            return m.Success ? m.Groups[1].Value + (int.Parse(m.Groups[2].Value) + 1) : "";
        }
    }

    /// <summary>Patching and preamp settings. Verified against Quantum3 saves (2026-11-30):
    /// - channel source = input param sec 1 id 0100.0, raw u32 (socketType &lt;&lt; 24 | socketIndex &lt;&lt; 16)
    /// - output socket source = socket param sec 18 id 1200.0, raw u32 (busType &lt;&lt; 24 | busIndex &lt;&lt; 16); 0 = unpatched
    /// - analog gain = socket sec 17 id 1186 (dB), 48V = sec 17 id 1183 (0/1).</summary>
    public partial class Q3Session
    {
        public static readonly byte[] InputSocketTypes = { 0x1C, 0x1D, 0x1E, 0x1F }, OutputSocketTypes = { 0x4E, 0x4F, 0x50, 0x51 };
        public const uint SecSocketIn = 17, SecSocketOut = 18;
        public const ushort SourceId = 0x0100, OutSourceId = 0x1200, GainId = 0x1186, PhantomId = 0x1183;

        public List<SocketInfo> Sockets(bool outputs)
        {
            var types = outputs ? OutputSocketTypes : InputSocketTypes;
            return Objects.Where(o => o.Blocks.Count > 0 && Array.IndexOf(types, o.Type) >= 0)
                          .Select(o => new SocketInfo { Type = o.Type, Index = o.Index, Name = o.Name, Output = outputs }).ToList();
        }

        public static uint Ref(byte type, int index) { return (uint)(type << 24 | (index & 0xFF) << 16); }

        bool SetRaw(byte type, int index0, uint section, ushort id, int sub, uint raw)
        {
            return SetParam(type, index0, section, id, sub, BitConverter.ToSingle(BitConverter.GetBytes(raw), 0));
        }

        uint? GetRaw(byte type, int index0, uint section, ushort id, int sub)
        {
            var v = GetParam(type, index0, section, id, sub);
            return v.HasValue ? BitConverter.ToUInt32(BitConverter.GetBytes(v.Value), 0) : (uint?)null;
        }

        /// <summary>The socket an input channel is patched from (null if unpatched or unknown).</summary>
        public SocketInfo InputPatch(int ch0)
        {
            var r = GetRaw(TypeInput, ch0, 1, SourceId, 0);
            if (!r.HasValue || r.Value == 0) return null;
            byte t = (byte)(r.Value >> 24); int i = (int)(r.Value >> 16) & 0xFF;
            var o = Find(t, i);
            return o == null ? null : new SocketInfo { Type = t, Index = i, Name = o.Name };
        }

        public bool PatchInput(int ch0, SocketInfo s)
        {
            return s != null && Find(s.Type, s.Index) != null && SetRaw(TypeInput, ch0, 1, SourceId, 0, Ref(s.Type, s.Index));
        }

        /// <summary>Removes a channel's input patch (source 0, as Quantum3 writes for an unpatched channel).</summary>
        public bool UnpatchInput(int ch0) { return SetRaw(TypeInput, ch0, 1, SourceId, 0, 0); }

        /// <summary>Empties an output socket: no source, and no bus claims it.</summary>
        public bool UnpatchOutput(SocketInfo s)
        {
            if (s == null) return false;
            ReleaseClaims(s);
            return SetRaw(s.Type, s.Index, SecSocketOut, OutSourceId, 0, 0);
        }

        /// <summary>Bus claims on output sockets (sec 14 0EFE): socket ref -> claiming bus (type, index).</summary>
        public Dictionary<uint, Tuple<byte, int>> OutputClaims()
        {
            var d = new Dictionary<uint, Tuple<byte, int>>();
            foreach (var o in Objects)
                foreach (var b in o.Blocks)
                    if (b.Section == 14)
                        foreach (var e in b.Entries)
                            if (e.Id == ClaimId)
                            {
                                uint r = BitConverter.ToUInt32(BitConverter.GetBytes(e.Value), 0);
                                if (r != 0) d[r] = Tuple.Create(o.Type, (int)o.Index);
                            }
            return d;
        }

        /// <summary>The bus feeding an output socket as (type, index), or null when it is unpatched.</summary>
        public Tuple<byte, int> OutputSource(SocketInfo s)
        {
            var r = GetRaw(s.Type, s.Index, SecSocketOut, OutSourceId, 0);
            if (!r.HasValue || r.Value == 0) return null;
            return Tuple.Create((byte)(r.Value >> 24), (int)(r.Value >> 16) & 0xFF);
        }

        /// <summary>Feeds an output socket from a bus (aux 05, aux/group right half 07, group 06).</summary>
        public bool PatchOutput(SocketInfo s, byte busType, int busIndex)
        {
            if (s == null) return false;
            ReleaseClaims(s);
            return SetRaw(s.Type, s.Index, SecSocketOut, OutSourceId, 0, Ref(busType, busIndex));
        }

        /// <summary>A bus can claim an output socket in sec 14 id 0EFE (the template's Master holds rack 1 Line out 1/2 this way);
        /// Quantum3 re-applies that claim on load, overriding the socket's own source. Drop claims on a socket we re-patch.</summary>
        void ReleaseClaims(SocketInfo s)
        {
            uint r = Ref(s.Type, s.Index);
            foreach (var o in Objects)
                foreach (var b in o.Blocks)
                    if (b.Section == 14)
                        foreach (var e in b.Entries)
                            if (e.Id == ClaimId && BitConverter.ToUInt32(BitConverter.GetBytes(e.Value), 0) == r) SetEntry(e, 0f);
        }

        public const ushort ClaimId = 0x0EFE;

        public bool SetPreamp(SocketInfo s, double gainDb, bool phantom)
        {
            if (s == null) return false;
            bool a = SetParam(s.Type, s.Index, SecSocketIn, GainId, 0, (float)(double.IsNaN(gainDb) ? 0 : Math.Max(-20, Math.Min(60, gainDb))));
            bool b = SetParam(s.Type, s.Index, SecSocketIn, PhantomId, 0, phantom ? 1f : 0f);
            return a && b;
        }
    }
}
