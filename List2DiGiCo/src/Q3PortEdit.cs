using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace List2DiGiCo
{
    /// <summary>Adding and removing Audio I/O ports (verified 2026-12-01 against Quantum3 "add port" / "remove port"):
    /// the 210-byte port records in section 3 are pre-allocated (room for 48 ports); a port owns 56 (64 for network DMI cards)
    /// input and output socket objects (types 1C+port / 4E+port, kept in type order), and per direction a 116-byte list header
    /// (the port name record, socket count u32 at +112) plus one 125-byte name record per socket, appended to the name table.</summary>
    public partial class Q3Session
    {
        public const int MaxPorts = 48;   // socket types 1C+port stay below 4D
        const int ListHeader = 116;

        public int PortCount { get { return PortRecords().Count; } }

        /// <summary>Section 3 ends with room for 49 port records (port 1 first), used or not.</summary>
        int PortRecordAt(int port) { return SecEnd(3) - 49 * PortRecordSize + (port - 1) * PortRecordSize; }

        int PortSockets(int port, bool outputs)
        {
            byte t = (byte)((outputs ? 0x4E : 0x1C) + port);
            return Objects.Count(o => o.Type == t);
        }

        /// <summary>Inserts bytes that belong to the section ending at or after `at`: section ends equal to `at` move with the insert.</summary>
        void Grow(int at, byte[] bytes)
        {
            var ends = new List<int>();
            for (int t = SecTable; t <= SecTableEnd; t += 4) if (BitConverter.ToInt32(Data, t) == at) ends.Add(t);
            Splice(at, 0, bytes);
            foreach (int t in ends) Buffer.BlockCopy(BitConverter.GetBytes(at + bytes.Length), 0, Data, t, 4);
        }

        static void ClearName(byte[] b, int at) { for (int k = 0; k < NameField; k++) b[at + k] = 0; }

        static byte[] SocketObjects(byte type, int n, bool outputs)
        {
            var one = Hex(outputs ? SockOutHex : SockInHex);
            var all = new byte[one.Length * n];
            int tr = one.Length - 41;
            for (int i = 0; i < n; i++)
            {
                int b = i * one.Length;
                Buffer.BlockCopy(one, 0, all, b, one.Length);
                ClearName(all, b + 17);                                   // block name
                all[b + tr + 2] = (byte)i; all[b + tr + 3] = type;        // trailer idx / type
                ClearName(all, b + tr + 4);                               // trailer name
            }
            return all;
        }

        static byte[] SocketList(byte type, int n, bool outputs, string portName)
        {
            var head = Hex(outputs ? ListOutHex : ListInHex);
            var rec = Hex(NameRecHex);
            var all = new byte[head.Length + rec.Length * n];
            Buffer.BlockCopy(head, 0, all, 0, head.Length);
            all[4] = type;
            ClearName(all, 5);
            var nm = ToAscii(portName);
            all[5] = (byte)nm.Length;
            Buffer.BlockCopy(nm, 0, all, 6, nm.Length);
            Buffer.BlockCopy(BitConverter.GetBytes(n), 0, all, 112, 4);
            for (int i = 0; i < n; i++)
            {
                int b = head.Length + i * rec.Length;
                Buffer.BlockCopy(rec, 0, all, b, rec.Length);
                all[b + 4] = (byte)i; all[b + 5] = type;
                Buffer.BlockCopy(BitConverter.GetBytes((ushort)(i + 1)), 0, all, b + 6, 2);
                ClearName(all, b + 8);
                Buffer.BlockCopy(BitConverter.GetBytes((ushort)i), 0, all, b + 84, 2);
            }
            return all;
        }

        /// <summary>The name table starts with a u32 count of its lists (each list = a CA header + CB records); +2 per port.</summary>
        void AdjustNameListCount(int delta)
        {
            if (NameTable.Count == 0) throw new InvalidOperationException("Name table not found");
            int h = NameTable.Min() - ListHeader;
            if (h < 4 || Data[h] != 0xCA || Data[h + 2] != 0x6C) throw new InvalidOperationException("Name list count not found");
            Buffer.BlockCopy(BitConverter.GetBytes(BitConverter.ToInt32(Data, h - 4) + delta), 0, Data, h - 4, 4);
        }

        /// <summary>Each card group text list (inputs, outputs) is followed by one 4-byte entry per line, [0][first socket][socket type][0];
        /// Quantum3 pads both for 6 ports and adds 8 lines + 8 entries per port past that.</summary>
        void EnsureGroupSlots(int port)
        {
            var head = Encoding.ASCII.GetBytes(GroupListHead);
            int from = 0;
            for (int k = 0; k < 2; k++)
            {
                int at = IndexOf(Data, head, from);
                if (at < 4) return;
                int len = BitConverter.ToInt32(Data, at - 4);
                var lines = Encoding.ASCII.GetString(Data, at, len - 2).Split(new[] { "\r\n" }, StringSplitOptions.None).ToList();
                int first = lines.FindLastIndex(l => l.StartsWith("Local ", StringComparison.OrdinalIgnoreCase)) + 1;
                if (first <= 0) return;
                int have = (lines.Count - first) / RackSideSlots;
                if (have < port)
                {
                    int addPorts = port - have, tableAt = at + len + 4 * lines.Count;
                    var entries = new byte[4 * RackSideSlots * addPorts];
                    for (int q = 0; q < addPorts; q++)
                        for (int s = 0; s < RackSideSlots; s++)
                        {
                            int e = 4 * (q * RackSideSlots + s);
                            entries[e + 1] = (byte)(8 * s);
                            entries[e + 2] = (byte)((k == 0 ? 0x1C : 0x4E) + have + q + 1);
                        }
                    Splice(tableAt, 0, entries);
                    var blank = new byte[2 * RackSideSlots * addPorts];
                    for (int i = 0; i < blank.Length; i += 2) { blank[i] = 0x0D; blank[i + 1] = 0x0A; }
                    Splice(at + len, 0, blank);
                    Buffer.BlockCopy(BitConverter.GetBytes(len + blank.Length), 0, Data, at - 4, 4);
                    len += blank.Length;
                    Reparse();
                }
                from = at + len;
            }
        }

        /// <summary>Gives a port n socket objects per direction (56 or 64), unnamed. Nothing is patched to new sockets.</summary>
        void BuildPortSockets(int port, int n, string portName)
        {
            foreach (bool outputs in new[] { false, true })
            {
                byte type = (byte)((outputs ? 0x4E : 0x1C) + port), lo = (byte)(outputs ? 0x4E : 0x1C);
                // objects: right after the socket objects of the ports before it (same direction)
                var prev = Objects.Where(o => o.Type >= lo && o.Type < type).LastOrDefault();
                if (prev == null) throw new InvalidOperationException("No socket objects to place port " + port + " after");
                Grow(prev.TrailerOffset + 41, SocketObjects(type, n, outputs));
                Reparse();
                // its name list: appended to the name table
                Grow(SecEnd(5), SocketList(type, n, outputs, portName));
                Reparse();
                AdjustNameListCount(1);
            }
            AdjustObjectCount(2 * n);
            Reparse();
        }

        /// <summary>Removes a port's socket objects and name lists (both directions).</summary>
        void DropPortSockets(int port)
        {
            foreach (bool outputs in new[] { false, true })
            {
                byte type = (byte)((outputs ? 0x4E : 0x1C) + port);
                var objs = Objects.Where(o => o.Type == type).ToList();
                if (objs.Count > 0)
                {
                    int st = ObjStart(objs[0]), en = objs[objs.Count - 1].TrailerOffset + 41;
                    AdjustObjectCount(-objs.Count);   // the count marker sits before the first object, ahead of the cut
                    Splice(st, en - st, null);
                    Reparse();
                }
                var recs = NameTable.Where(o => Data[o + 5] == type).ToList();
                if (recs.Count > 0)
                {
                    int ls = recs[0] - ListHeader, le = recs[recs.Count - 1] + 125;
                    if (ls >= 0 && Data[ls] == 0xCA && Data[ls + 4] == type) { Splice(ls, le - ls, null); Reparse(); AdjustNameListCount(-1); }
                }
            }
        }

        /// <summary>Adds a port after the last one (Audio I/O "add port"): record, sockets named after the device's cards, connection and name.
        /// Returns the new port's number, or 0 when it can't be added (nothing changed then).</summary>
        public int AddPort(string device, string connection, string name, StringBuilder log)
        {
            var recs = PortRecords();
            int p = recs.Count + 1;
            var dev = Q3Ports.Device(device);
            byte code, kind, index; bool red;
            string conn = string.IsNullOrEmpty(connection) ? "MADI 1" : connection.Trim();
            string why = dev == null ? "unknown device type '" + device + "'"
                : p > MaxPorts ? "Quantum3 has at most " + MaxPorts + " ports" : (recs.Count > 0 && recs[0] != PortRecordAt(1)) || PortRecordAt(p) < 2 ? "the port records aren't where expected"
                : !Q3Ports.Parse(conn, out code, out red, out kind, out index) ? "unknown connection '" + conn + "'" : !Q3Ports.Fits(dev, conn) ? "a " + dev.Name + " can't use " + conn : null;
            if (why != null) { if (log != null) log.AppendLine("Port " + p + ": not added, " + why + "."); return 0; }
            int r = PortRecordAt(p);
            for (int k = 0; k < PortRecordSize; k++) Data[r + k] = 0;
            // after the card slots every port record holds 42 zero bytes, 32 x FF, 32 zero bytes
            for (int k = 42; k < 74; k++) Data[r + 6 + PortSlotBytes + k] = 0xFF;
            Data[r] = dev.Code; Data[r + 1] = 1; Data[r + 2] = (byte)(dev.Sockets == 64 ? 0x40 : 0x39); Data[r + 3] = 0x02;
            Data[r + PortRecordSize - 2] = 2;   // a valid link until SetPort writes the real one
            var slots = Hex(dev.Slots);
            if (slots.Length == PortSlotBytes) Buffer.BlockCopy(slots, 0, Data, r + 6, PortSlotBytes);
            EnsureGroupSlots(p);
            BuildPortSockets(p, dev.Sockets, Q3Ports.DefaultName(dev, conn));
            NameSockets(p, false, dev.Kinds(false));
            NameSockets(p, true, dev.Kinds(true));
            if (log != null) log.AppendLine("Port " + p + ": added, " + dev.Name);
            SetPort(p, null, conn, name, log);
            return p;
        }

        /// <summary>Removes the last port (Audio I/O "remove port"): sockets, name lists, card group names and record.</summary>
        public bool RemoveLastPort(StringBuilder log)
        {
            if (PortCount == 0) return false;
            UnpatchPort(PortCount);
            var recs = PortRecords();
            int p = recs.Count, r = recs[p - 1];   // section 3 comes before everything that moves
            SetRackGroupNames(p, false, new string[RackSideSlots]);
            SetRackGroupNames(p, true, new string[RackSideSlots]);
            DropPortSockets(p);
            for (int k = 0; k < PortRecordSize; k++) Data[r + k] = 0;
            Data[r + 3] = 0x02;   // what Quantum3 leaves in a removed port's record
            if (log != null) log.AppendLine("Port " + p + ": removed");
            return true;
        }

        /// <summary>Drops every patch into or out of a port's sockets: channel sources, output-socket sources and bus claims.
        /// Patches are kept by socket number, so a port that is replaced, re-carded or removed would otherwise hand them to whatever comes next.</summary>
        public void UnpatchPort(int port)
        {
            byte tin = (byte)(0x1C + port), tout = (byte)(0x4E + port);
            foreach (int ch in Objects.Where(o => o.Type == TypeInput).Select(o => (int)o.Index).Distinct().ToList())
            {
                var r = GetRaw(TypeInput, ch, 1, SourceId, 0);
                if (r.HasValue && (byte)(r.Value >> 24) == tin) UnpatchInput(ch);
            }
            foreach (var s in Sockets(true).Where(x => x.Type == tout)) UnpatchOutput(s);
        }

        /// <summary>Makes a port a device type with Quantum3's default cards for it, and names its sockets after them.</summary>
        public bool DefaultPortCards(int port, PortDevice dev)
        {
            var recs = PortRecords();
            if (dev == null || port < 1 || port > recs.Count) return false;
            UnpatchPort(port);
            recs = PortRecords();
            int r = recs[port - 1];
            Data[r] = dev.Code;
            Data[r + 2] = (byte)(dev.Sockets == 64 ? 0x40 : 0x39);
            ResizePortSockets(port, dev.Sockets);   // section 3 (the record) comes before the sockets, so r stays valid
            var slots = Hex(dev.Slots);
            if (slots.Length == PortSlotBytes) Buffer.BlockCopy(slots, 0, Data, r + 6, PortSlotBytes);
            NameSockets(port, false, dev.Kinds(false));
            NameSockets(port, true, dev.Kinds(true));
            return true;
        }

        /// <summary>Gives a port another session's port: device, cards and socket kinds (connection and name stay). Used to reorder ports.</summary>
        public bool CopyPortFrom(Q3Session src, int from, int to)
        {
            var sr = src.PortRecords(); var dr = PortRecords();
            if (from < 1 || from > sr.Count || to < 1 || to > dr.Count) return false;
            UnpatchPort(to);
            dr = PortRecords();
            int a = sr[from - 1], b = dr[to - 1];
            Data[b] = src.Data[a]; Data[b + 2] = src.Data[a + 2];
            ResizePortSockets(to, src.PortSockets(from, false));
            Buffer.BlockCopy(src.Data, a + 6, Data, b + 6, PortSlotBytes);
            foreach (bool outputs in new[] { false, true })
            {
                byte type = (byte)((outputs ? 0x4E : 0x1C) + from);
                var kinds = src.Objects.Where(o => o.Type == type && o.Blocks.Count > 0).OrderBy(o => o.Index)
                    .Select(o => System.Text.RegularExpressions.Regex.Replace(o.Name ?? "", @"^\d+:|\s*\d+\s*$", "").Trim()).ToList();
                NameSockets(to, outputs, kinds);
            }
            return true;
        }

        /// <summary>Gives a port the socket count of its new device type (56 / 64), keeping the port name.</summary>
        void ResizePortSockets(int port, int n)
        {
            if (PortSockets(port, false) == n && PortSockets(port, true) == n) return;
            string name = PortName(port) ?? "";
            DropPortSockets(port);
            BuildPortSockets(port, n, name);
        }

        /// <summary>A port's name as stored in its input list header; null when there is none.</summary>
        public string PortName(int port)
        {
            byte type = (byte)(0x1C + port);
            int first = NameTable.FirstOrDefault(o => Data[o + 5] == type);
            int h = first - ListHeader;
            if (first == 0 || h < 0 || Data[h] != 0xCA || Data[h + 4] != type) return null;
            return ReadName(h + 5);
        }
    }
}
