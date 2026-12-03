using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace List2DiGiCo
{
    /// <summary>A stagebox type from Quantum3's Audio I/O "Device Type" list, with the card layout Quantum3 gives a port when it is set to that type.
    /// Codes, slot blocks and socket names read from sessions saved by Quantum3 v22 (2026-12-01, see docs/Q3_SES_FORMAT.md "Ports").</summary>
    public class PortDevice
    {
        public string Name;
        public byte Code;
        public bool Madi, Opto;          // connections it can use (MADI also means a DMI MADI card)
        public bool SdCards;             // SD Rack: the cards are chosen (Stagebox builder); others have fixed I/O
        public string Slots;             // the 16 x 6-byte slot entries Quantum3 writes for a new port of this type (hex)
        public string In = "", Out = ""; // sockets it names: "Mic*32" / "Line out*24,AES out*8"; "" = none until the console reads the rack
        public string About;
        public bool Dmi;                 // a DMI card: only on DMI 1 / DMI 2, the port is named after it ("Dante D1")
        public int Sockets = 56;         // socket objects a side (64 for network DMI cards)
        public string Label = "Rack";    // default port name before the connection
        public string Model;             // the Build page rack model whose layouts fit it ("SD-MiNi Rack"); null = none

        public List<string> Kinds(bool outputs)
        {
            var r = new List<string>();
            foreach (var part in (outputs ? Out : In).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var f = part.Split('*');
                int n;
                if (f.Length == 2 && int.TryParse(f[1], out n)) for (int i = 0; i < n; i++) r.Add(f[0].Trim());
            }
            return r;
        }

        public override string ToString() { return Name; }
    }

    /// <summary>Port types and connections offered for a port rack; what Quantum3 allows, and how it stores them.</summary>
    public static class Q3Ports
    {
        public const int Ports = 3;   // port racks in the built-in session (Audio I/O ports 1-3)

        public static readonly PortDevice[] Devices =
        {
            new PortDevice { Name = "SD Rack", Model = "SD-Rack", Code = 0x02, Madi = true, Opto = true, SdCards = true,
                Slots = "000016000000000016000000000016000000000016000000000016000000000016000000000016000000000000000000000001000000000001000000000001000000000001000000000001000000000003000000000003000000000000000000",
                In = "Mic*56", Out = "Line out*40,AES out*16", About = "14 card slots: 7 input, 7 output, 8 channels each (up to 56 in / 56 out)." },
            new PortDevice { Name = "D-Rack", Model = "D-Rack", Code = 0x04, Madi = true, Opto = true,
                Slots = "000016000000000016000000000016000000000016000000000000000000800000000000800000000000800000000000000001000000000000000000800000000000800000000000800000000000800000000000800000000000800000000000",
                In = "Mic*32", Out = "Line out*8", About = "32 mic/line inputs, 8 line outputs (fixed)." },
            new PortDevice { Name = "D2-Rack", Model = "D2-Rack", Code = 0x07, Madi = true,
                Slots = "000016000000000016000000000016000000000016000000000016000000800016000000800000000000800000000000000001000000000001000000800000000000800000000000800000000000800000000000800000000000800000000000",
                In = "Mic*48", Out = "Line out*16", About = "48 mic/line inputs, 16 line outputs (fixed). MADI only." },
            new PortDevice { Name = "MQ-Rack", Model = "MQ-Rack", Code = 0x0B, Madi = true,
                Slots = "000016000000000016000000000016000000000016000000000016000000800016000000800000000000800000000000000001000000000001000000800001000000800003000000800000000000800000000000800000000000800000000000",
                In = "Mic*48", Out = "Line out*24,AES out*8", About = "48 mic inputs, 24 line + 8 AES outputs (fixed). MADI only." },
            new PortDevice { Name = "SD MiniRack", Model = "SD-MiNi Rack", Code = 0x05, Madi = true, Opto = true,
                Slots = "000000000000800000000000800000000000800000000000800000000000800000000000800000000000800000000000000000000000800000000000800000000000800000000000800000000000800000000000800000000000800000000000",
                About = "4 card slots. Pick an SD-MiNi layout you built to name and patch its sockets; without one the console reads the cards when the rack is connected (Conform) and nothing is patched to it." },
            new PortDevice { Name = "SD NanoRack", Model = "SD-Nano Rack", Code = 0x06, Opto = true,
                Slots = "00000000000080000000000080ff0000000080ff0000000080ff0000000080ff0000000080ff0000000080ff00000000000000000000800000000000800000000000800000000000800000000000800000000000800000000000800000000000",
                About = "2 card slots, Optocore only. Pick an SD-Nano layout you built to name and patch its sockets; without one the console reads the cards when the rack is connected (Conform) and nothing is patched to it." },
            // DMI cards in the console's two DMI slots (DMI 1 / DMI 2). Network cards (Waves, Dante, Dante64, AMM, KLANG, AVB) have 64 sockets a side.
            Dmi("DMI ADC", 0x29, "Line in", 56, "000015000000800015000000800000000000800000000000800000000000800000000000800000000000800000000000000000000000800000000000800000000000800000000000800000000000800000000000800000000000800000000000", "Line in*16", "", "16 line inputs."),
            Dmi("DMI DAC", 0x2A, "Line out", 56, "000000000000800000000000800000000000800000000000800000000000800000000000800000000000800000000000000001000000800001000000800000000000800000000000800000000000800000000000800000000000800000000000", "", "Line out*16", "16 line outputs."),
            Dmi("DMI AES", 0x2B, "AES", 56, "000007000000800007000000800000000000800000000000800000000000800000000000800000000000800000000000800007000000800007000000800000000000800000000000800000000000800000000000800000000000800000000000", "AES i/o*16", "AES i/o*16", "16 AES inputs and outputs (8 AES pairs)."),
            Dmi("DMI Waves", 0x2D, "Waves", 64, "00001C00000000001C00000000001C00000000001C00000000001C00000000001C00000000001C00000000001C00000000001C00000000001C00000000001C00000000001C00000000001C00000000001C00000000001C00000000001C000000", "Waves*64", "Waves*64", "64 SoundGrid channels each way."),
            Dmi("DMI Aviom", 0x2E, "Aviom", 56, "000000000000800000000000800000000000800000000000800000000000800000000000800000000000800000000000000008000000800008000000800000000000800000000000800000000000800000000000800000000000800000000000", "", "Aviom*16", "16 Aviom personal-mixer outputs."),
            Dmi("DMI Dante", 0x2F, "Dante", 64, "00000C00000080000C00000080000C00000080000C00000080000C00000080000C00000080000C00000080000C00000080000C00000080000C00000080000C00000080000C00000080000C00000080000C00000080000C00000080000C000000", "Dante*64", "Dante*64", "64 Dante channels each way."),
            Dmi("DMI Hydra", 0x31, "Hydra", 56, "000022000000800022000000800022000000800022000000800022000000800022000000800022000000800000000000800022000000800022000000800022000000800022000000800022000000800022000000800022000000800000000000", "Hydra*56", "Hydra*56", "56 Hydra2 channels each way."),
            Dmi("DMI Mic", 0x32, "Mic", 56, "000016000000800000000000800000000000800000000000800000000000800000000000800000000000800000000000800000000000800000000000800000000000800000000000800000000000800000000000800000000000800000000000", "Mic*8", "", "8 mic/line inputs."),
            Dmi("DMI Dante64", 0x33, "Dnt64", 64, "000033000000800033000000800033000000800033000000800033000000800033000000800033000000800033000000800033000000800033000000800033000000800033000000800033000000800033000000800033000000800033000000", "Dnt64*64", "Dnt64*64", "64 Dante channels each way."),
            Dmi("DMI AMM", 0x35, "AMM", 64, "000035000000800035000000800035000000800035000000800035000000800035000000800035000000800035000000800035000000800035000000800035000000800035000000800035000000800035000000800035000000800035000000", "AMM*64", "AMM*64", "Automatic mic mixer card, 64 channels each way."),
            Dmi("DMI ME", 0x36, "ME", 56, "000000000000800000000000800000000000800000000000800000000000800000000000800000000000800000000000800036000000800036000000800036000000800036000000800036000000800000000000800000000000800000000000", "", "ME*40", "40 outputs to Allen & Heath ME personal mixers."),
            Dmi("DMI KLANG", 0x38, "KLANG", 64, "000038000000800038000000800038000000800038000000800038000000800000000000800000000000800000000000800038000000800038000000800038000000800038000000800038000000800038000000800038000000800038000000", "KLANG*40", "KLANG*64", "KLANG immersive in-ear mixing: 40 returns, 64 sends."),
            Dmi("DMI AVB", 0x39, "AVB", 64, "000039000000800039000000800039000000800039000000800039000000800039000000800039000000800039000000800039000000800039000000800039000000800039000000800039000000800039000000800039000000800039000000", "AVB*64", "AVB*64", "64 AVB channels each way."),
        };

        static PortDevice Dmi(string name, byte code, string label, int sockets, string slots, string ins, string outs, string about)
        {
            return new PortDevice { Name = name, Code = code, Dmi = true, Label = label, Sockets = sockets, Slots = slots, In = ins, Out = outs, About = "DMI card. " + about };
        }

        public static PortDevice Device(string name) { return Devices.FirstOrDefault(d => string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase)); }
        /// <summary>Whether a Build page layout of this rack model can go on the device: the same model ("SD-MiNi Rack" = SD MiniRack).
        /// A model no device has (one the user added) fits an SD Rack, as before models were matched.</summary>
        public static bool Takes(PortDevice d, string model)
        {
            if (d == null || d.Dmi || d.Model == null) return false;
            var m = Key(model);
            if (m == Key(d.Model)) return true;
            return d.SdCards && !Devices.Any(x => x.Model != null && Key(x.Model) == m);
        }

        static string Key(string s) { return new string((s ?? "").Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant(); }

        public static PortDevice Device(byte code) { return Devices.FirstOrDefault(d => d.Code == code); }

        /// <summary>Every connection Quantum3 offers a port: MADI 1-6 (1R/3R/5R = a redundant pair), DMI 1-2, Optocore loop 1-2 IDs 11-24.</summary>
        public static List<string> Connections()
        {
            var r = new List<string>();
            for (int m = 1; m <= 6; m++) { r.Add("MADI " + m); if (m % 2 == 1) r.Add("MADI " + m + "R"); }
            r.Add("DMI 1"); r.Add("DMI 2");
            for (int l = 1; l <= 2; l++) for (int id = 11; id <= 24; id++) r.Add("Opto " + l + "." + id);
            return r;
        }

        /// <summary>The connections a rack can take at this sample rate. At 96 kHz a MADI link carries 32 channels, so a MADI rack takes two ports
        /// (two in, two out): only the pairs MADI 1R / 3R / 5R are offered.</summary>
        public static List<string> Connections(int rate) { return Connections().Where(c => Allowed(c, rate)).ToList(); }

        public static bool Allowed(string conn, int rate)
        {
            byte code, kind, index; bool red;
            return Parse(conn, out code, out red, out kind, out index) && (rate != 96000 || kind != 2 || red);
        }

        /// <summary>A single MADI port as the 96 kHz pair it falls in ("MADI 4" -> "MADI 3R"); other connections as they are.</summary>
        public static string At96(string conn)
        {
            byte code, kind, index; bool red;
            if (!Parse(conn, out code, out red, out kind, out index) || kind != 2 || red) return conn;
            return "MADI " + (code % 2 == 1 ? code : code - 1) + "R";
        }

        /// <summary>The connection as Quantum3's Audio I/O shows it: at 96 kHz a MADI pair is "MADI 1/2" (checked 2026-12-03).</summary>
        public static string Label(string conn, int rate)
        {
            byte code, kind, index; bool red;
            if (rate != 96000 || !Parse(conn, out code, out red, out kind, out index) || kind != 2 || !red) return conn;
            return "MADI " + code + "/" + (code + 1);
        }

        /// <summary>For 96 kHz: each single MADI port moves to a free pair, its own pair first ("MADI 4" -> "MADI 3R"). One left with no free pair stays as it is.</summary>
        public static List<string> To96(IList<string> conns)
        {
            var r = conns.ToList();
            var taken = new HashSet<string>(r.Where(c => Allowed(c, 96000)).SelectMany(Uses), StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < r.Count; i++)
            {
                if (Allowed(r[i], 96000) || Uses(r[i]).Count == 0) continue;
                var c = new[] { At96(r[i]) }.Concat(Connections(96000)).FirstOrDefault(x => x.StartsWith("MADI", StringComparison.OrdinalIgnoreCase) && !Uses(x).Any(taken.Contains));
                if (c == null) continue;
                r[i] = c;
                taken.UnionWith(Uses(c));
            }
            return r;
        }

        /// <summary>A connection as Quantum3 stores it: code in the record, redundant pair, and the [kind][index] link after the record.</summary>
        public static bool Parse(string conn, out byte code, out bool redundant, out byte kind, out byte index)
        {
            code = 0; redundant = false; kind = 0; index = 0;
            var c = (conn ?? "").Trim();
            int n, l;
            if (c.StartsWith("MADI ", StringComparison.OrdinalIgnoreCase))
            {
                var t = c.Substring(5).Trim();
                redundant = t.EndsWith("R", StringComparison.OrdinalIgnoreCase);
                if (redundant) t = t.Substring(0, t.Length - 1);
                if (!int.TryParse(t, out n) || n < 1 || n > 6 || (redundant && n % 2 == 0)) return false;
                code = (byte)n; kind = 2; index = (byte)(n - 1);
                return true;
            }
            if (c.StartsWith("DMI ", StringComparison.OrdinalIgnoreCase))
            {
                if (!int.TryParse(c.Substring(4).Trim(), out n) || n < 1 || n > 2) return false;
                code = (byte)(0x1F + n); kind = 5; index = (byte)(n - 1);
                return true;
            }
            if (c.StartsWith("Opto ", StringComparison.OrdinalIgnoreCase))
            {
                var f = c.Substring(5).Trim().Split('.');
                if (f.Length != 2 || !int.TryParse(f[0], out l) || !int.TryParse(f[1], out n) || l < 1 || l > 2 || n < 11 || n > 24) return false;
                code = (byte)(0x80 + 0x40 * (l - 1) + (n - 1)); kind = (byte)(5 + l); index = (byte)(n - 1);
                return true;
            }
            return false;
        }

        /// <summary>The stored code back as text ("MADI 3R", "DMI 1", "Opto 2.24"); null for one this app doesn't know.</summary>
        public static string Name(byte code, bool redundant)
        {
            if (code >= 1 && code <= 6) return "MADI " + code + (redundant && code % 2 == 1 ? "R" : "");
            if (code == 0x20 || code == 0x21) return "DMI " + (code - 0x1F);
            if (code >= 0x80)
            {
                int l = (code - 0x80) / 0x40 + 1, id = (code - 0x80) % 0x40 + 1;
                if (l <= 2 && id >= 11 && id <= 24) return "Opto " + l + "." + id;
            }
            return null;
        }

        public static bool Fits(PortDevice d, string conn)
        {
            if (d == null) return false;
            var c = (conn ?? "").Trim();
            if (d.Dmi) return c.StartsWith("DMI", StringComparison.OrdinalIgnoreCase);
            if (c.StartsWith("Opto", StringComparison.OrdinalIgnoreCase)) return d.Opto;
            return d.Madi;   // MADI ports, and DMI (a MADI card in the console)
        }

        /// <summary>The console ports a connection takes: "MADI 1R" takes MADI 1 and 2.</summary>
        public static List<string> Uses(string conn)
        {
            byte code, kind, index; bool red;
            if (!Parse(conn, out code, out red, out kind, out index)) return new List<string>();
            if (kind == 2) return red ? new List<string> { "MADI " + code, "MADI " + (code + 1) } : new List<string> { "MADI " + code };
            return new List<string> { conn.Trim() };
        }

        /// <summary>The name Quantum3 gives a port on that connection: "Rack 6", "Rack 1" (MADI 1R), "Rack D1", "Rack 1.11".</summary>
        /// <summary>The name Quantum3 gives a new port of this device: DMI cards are named after the card ("Dante D1"), racks after the connection.</summary>
        public static string DefaultName(PortDevice d, string conn)
        {
            var c = (conn ?? "").Trim();
            if (d != null && d.Dmi && c.StartsWith("DMI ", StringComparison.OrdinalIgnoreCase)) return d.Label + " D" + c.Substring(4).Trim();
            return DefaultName(conn);
        }

        public static string DefaultName(string conn)
        {
            var c = (conn ?? "").Trim();
            if (c.StartsWith("MADI ", StringComparison.OrdinalIgnoreCase)) return "Rack " + c.Substring(5).TrimEnd('R', 'r').Trim();
            if (c.StartsWith("DMI ", StringComparison.OrdinalIgnoreCase)) return "Rack D" + c.Substring(4).Trim();
            if (c.StartsWith("Opto ", StringComparison.OrdinalIgnoreCase)) return "Rack " + c.Substring(5).Trim();
            return "Rack";
        }
    }

    /// <summary>Port rack records (Audio I/O ports 1, 2, 3...). Section 3 holds one 210-byte record per port:
    /// [device][connection] 39 02 [u16 MADI channels: 64 at 48k / 32 at 96k on a redundant pair, else 0] [16 x 6-byte card slots] ... [link kind][link index].
    /// Verified 2026-12-01 by changing device and connection in Quantum3's Audio I/O and diffing the saved sessions.</summary>
    public partial class Q3Session
    {
        public const int PortRecordSize = 210, PortSlotBytes = 96;

        /// <summary>Offset of the device byte of each port rack's record, in port order (port 1 first).</summary>
        public List<int> PortRecords()
        {
            var r = new List<int>();
            int s0 = Math.Max(2, SecEnd(2)), s1 = Math.Min(SecEnd(3), Data.Length);
            for (int i = s0; i + PortRecordSize <= s1; i++)
            {
                if (!IsPortRecord(i)) continue;
                for (int p = i; p + PortRecordSize <= s1 && IsPortRecord(p); p += PortRecordSize) r.Add(p);
                break;
            }
            return r;
        }

        bool IsPortRecord(int i)
        {
            if ((Data[i + 2] != 0x39 && Data[i + 2] != 0x40) || Data[i + 3] != 0x02) return false;   // 0x40 = 64-socket network DMI cards
            byte link = Data[i - 2];   // the previous record's (or Local I/O's) connection kind
            if (link != 1 && link != 2 && link != 5 && link != 6 && link != 7) return false;
            ushort ch = BitConverter.ToUInt16(Data, i + 4);
            return ch == 0 || ch == 32 || ch == 64;
        }

        /// <summary>A port's device type and connection as stored; null when the session has no such port or the code is unknown.</summary>
        public string PortDeviceName(int port)
        {
            var recs = PortRecords();
            if (port < 1 || port > recs.Count) return null;
            var d = Q3Ports.Device(Data[recs[port - 1]]);
            return d == null ? null : d.Name;
        }

        public string PortConnection(int port)
        {
            var recs = PortRecords();
            if (port < 1 || port > recs.Count) return null;
            int r = recs[port - 1];
            return Q3Ports.Name(Data[r + 1], BitConverter.ToUInt16(Data, r + 4) != 0);
        }

        /// <summary>Sets a port's device type, connection and name the way Quantum3's Audio I/O does. A new device type gets Quantum3's
        /// default cards for it, and the port's sockets are renamed to match ("2:Mic 1".."2:Mic 32"; sockets past the cards lose their name).
        /// null / "" leaves that part as it is. Returns false when the port or the value is unknown (and changes nothing).</summary>
        public bool SetPort(int port, string device, string connection, string name, StringBuilder log)
        {
            var recs = PortRecords();
            if (port < 1 || port > recs.Count) { if (log != null) log.AppendLine("Port " + port + ": not in the template (it has " + recs.Count + " port racks)."); return false; }
            int r = recs[port - 1];
            PortDevice dev = string.IsNullOrEmpty(device) ? Q3Ports.Device(Data[r]) : Q3Ports.Device(device);
            if (!string.IsNullOrEmpty(device) && dev == null) { if (log != null) log.AppendLine("Port " + port + ": unknown device type '" + device + "'."); return false; }

            byte code = 0, kind = 0, index = 0; bool red = false;
            bool setConn = !string.IsNullOrEmpty(connection);
            if (setConn && !Q3Ports.Parse(connection, out code, out red, out kind, out index)) { if (log != null) log.AppendLine("Port " + port + ": unknown connection '" + connection + "'."); return false; }
            if (setConn && dev != null && !Q3Ports.Fits(dev, connection)) { if (log != null) log.AppendLine("Port " + port + ": a " + dev.Name + " can't use " + connection + "."); return false; }

            if (dev != null && Data[r] != dev.Code)
            {
                DefaultPortCards(port, dev);
                if (log != null) log.AppendLine("Port " + port + ": " + dev.Name);
            }
            if (setConn)
            {
                Data[r + 1] = code;
                ushort ch = (ushort)(red ? (SampleRate == 96000 ? 32 : 64) : 0);
                Buffer.BlockCopy(BitConverter.GetBytes(ch), 0, Data, r + 4, 2);
                Data[r + PortRecordSize - 2] = kind;
                Data[r + PortRecordSize - 1] = index;
                if (log != null) log.AppendLine("Port " + port + ": on " + connection.Trim());
            }
            if (!string.IsNullOrEmpty(name) || setConn) SetPortName(port, string.IsNullOrEmpty(name) ? Q3Ports.DefaultName(dev, setConn ? connection : PortConnection(port)) : name);
            return true;
        }

        /// <summary>Names a port's sockets after its cards and sets the card group names; sockets past the list get no name.</summary>
        void NameSockets(int port, bool outputs, IList<string> kinds)
        {
            byte type = (byte)((outputs ? 0x4E : 0x1C) + port);
            var socks = Objects.Where(o => o.Type == type && o.Blocks.Count > 0).OrderBy(o => o.Index).ToList();
            var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var groups = new string[RackSideSlots];
            for (int i = 0; i < socks.Count; i++)
            {
                if (i >= kinds.Count || string.IsNullOrEmpty(kinds[i])) { RenameSocket(socks[i], ""); continue; }
                int n; seen.TryGetValue(kinds[i], out n); seen[kinds[i]] = ++n;
                RenameSocket(socks[i], port + ":" + kinds[i] + " " + n);
                if (i % 8 == 0 && i / 8 < RackSideSlots) groups[i / 8] = GroupLabel(kinds[i], outputs) + " " + n + "-" + (n + 7);
            }
            SetRackGroupNames(port, outputs, groups);
        }

        /// <summary>The port's name (Audio I/O "Port Name"): kept in a "CA 00 6C 00 [type]" record before its input and its output sockets.</summary>
        public bool SetPortName(int port, string name)
        {
            bool any = false;
            foreach (byte type in new[] { (byte)(0x1C + port), (byte)(0x4E + port) })
                for (int i = 0; i + 6 + NameField < Data.Length; i++)
                    if (Data[i] == 0xCA && Data[i + 1] == 0 && Data[i + 2] == 0x6C && Data[i + 3] == 0 && Data[i + 4] == type && Data[i + 5] < NameField)
                    {
                        WriteName(i + 5, name);
                        any = true;
                        break;
                    }
            return any;
        }

        static byte[] Hex(string s)
        {
            if (string.IsNullOrEmpty(s)) return new byte[0];
            var b = new byte[s.Length / 2];
            for (int i = 0; i < b.Length; i++) b[i] = Convert.ToByte(s.Substring(2 * i, 2), 16);
            return b;
        }
    }
}
