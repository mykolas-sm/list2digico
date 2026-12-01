using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace List2DiGiCo
{
    public class OscMessage
    {
        public string Address;
        public List<object> Args = new List<object>();

        public OscMessage(string address, params object[] args)
        {
            Address = address;
            if (args != null) Args.AddRange(args);
        }

        public override string ToString()
        {
            var sb = new StringBuilder(Address);
            foreach (var a in Args)
            {
                sb.Append(' ');
                if (a is string) sb.Append('"').Append(a).Append('"');
                else if (a is float) sb.Append(((float)a).ToString("0.###", CultureInfo.InvariantCulture));
                else sb.Append(Convert.ToString(a, CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }
    }

    /// <summary>Minimal OSC 1.0 encoder/decoder (int32, float32, string, blob; bundles on receive).</summary>
    public static class Osc
    {
        public static byte[] Encode(OscMessage m)
        {
            var buf = new List<byte>();
            WriteString(buf, m.Address);
            var tags = new StringBuilder(",");
            foreach (var a in m.Args)
            {
                if (a is int || a is bool) tags.Append('i');
                else if (a is float || a is double) tags.Append('f');
                else tags.Append('s');
            }
            WriteString(buf, tags.ToString());
            foreach (var a in m.Args)
            {
                if (a is bool) WriteInt(buf, (bool)a ? 1 : 0);
                else if (a is int) WriteInt(buf, (int)a);
                else if (a is float) WriteFloat(buf, (float)a);
                else if (a is double) WriteFloat(buf, (float)(double)a);
                else WriteString(buf, Convert.ToString(a, CultureInfo.InvariantCulture));
            }
            return buf.ToArray();
        }

        static void WriteString(List<byte> buf, string s)
        {
            var b = Encoding.UTF8.GetBytes(s);
            buf.AddRange(b);
            int pad = 4 - (b.Length % 4);
            for (int i = 0; i < pad; i++) buf.Add(0);
        }

        static void WriteInt(List<byte> buf, int v)
        {
            var b = BitConverter.GetBytes(v);
            if (BitConverter.IsLittleEndian) Array.Reverse(b);
            buf.AddRange(b);
        }

        static void WriteFloat(List<byte> buf, float v)
        {
            var b = BitConverter.GetBytes(v);
            if (BitConverter.IsLittleEndian) Array.Reverse(b);
            buf.AddRange(b);
        }

        public static List<OscMessage> Decode(byte[] d, int offset, int len)
        {
            var result = new List<OscMessage>();
            try { DecodeInto(d, offset, len, result); } catch { }
            return result;
        }

        static void DecodeInto(byte[] d, int offset, int len, List<OscMessage> result)
        {
            int end = offset + len;
            int p = offset;
            string first = ReadString(d, ref p, end);
            if (first == "#bundle")
            {
                p += 8; // time tag
                while (p + 4 <= end)
                {
                    int size = ReadInt(d, ref p);
                    if (size <= 0 || p + size > end) break;
                    DecodeInto(d, p, size, result);
                    p += size;
                }
                return;
            }
            var msg = new OscMessage(first);
            if (p < end && d[p] == (byte)',')
            {
                string tags = ReadString(d, ref p, end);
                for (int i = 1; i < tags.Length && p <= end; i++)
                {
                    switch (tags[i])
                    {
                        case 'i': msg.Args.Add(ReadInt(d, ref p)); break;
                        case 'f': msg.Args.Add(ReadFloat(d, ref p)); break;
                        case 's': msg.Args.Add(ReadString(d, ref p, end)); break;
                        case 'b': { int n = ReadInt(d, ref p); msg.Args.Add("<blob " + n + ">"); p += (n + 3) & ~3; break; }
                        case 'T': msg.Args.Add(true); break;
                        case 'F': msg.Args.Add(false); break;
                        default: break;
                    }
                }
            }
            result.Add(msg);
        }

        static string ReadString(byte[] d, ref int p, int end)
        {
            int start = p;
            while (p < end && d[p] != 0) p++;
            string s = Encoding.UTF8.GetString(d, start, p - start);
            p = start + (((p - start) / 4) + 1) * 4;
            return s;
        }

        static int ReadInt(byte[] d, ref int p)
        {
            int v = (d[p] << 24) | (d[p + 1] << 16) | (d[p + 2] << 8) | d[p + 3];
            p += 4;
            return v;
        }

        static float ReadFloat(byte[] d, ref int p)
        {
            var b = new byte[] { d[p + 3], d[p + 2], d[p + 1], d[p] };
            p += 4;
            return BitConverter.ToSingle(b, 0);
        }
    }

    /// <summary>UDP OSC endpoint: sends to the console and listens for its replies.</summary>
    public class OscLink : IDisposable
    {
        UdpClient _rx;
        UdpClient _tx;
        IPEndPoint _target;
        Thread _thread;
        volatile bool _running;

        public event Action<OscMessage, IPEndPoint> Received;

        public OscLink(string consoleIp, int consolePort, int listenPort)
        {
            _target = new IPEndPoint(IPAddress.Parse(consoleIp), consolePort);
            _tx = new UdpClient();
            if (listenPort > 0)
            {
                _rx = new UdpClient();
                _rx.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                _rx.Client.Bind(new IPEndPoint(IPAddress.Any, listenPort));
                _running = true;
                _thread = new Thread(Loop);
                _thread.IsBackground = true;
                _thread.Start();
            }
        }

        void Loop()
        {
            while (_running)
            {
                try
                {
                    var from = new IPEndPoint(IPAddress.Any, 0);
                    var data = _rx.Receive(ref from);
                    var h = Received;
                    if (h != null)
                        foreach (var m in Osc.Decode(data, 0, data.Length)) h(m, from);
                }
                catch (SocketException) { if (!_running) return; }
                catch (ObjectDisposedException) { return; }
            }
        }

        public void Send(OscMessage m)
        {
            var b = Osc.Encode(m);
            _tx.Send(b, b.Length, _target);
        }

        public void Dispose()
        {
            _running = false;
            try { if (_rx != null) _rx.Close(); } catch { }
            try { _tx.Close(); } catch { }
        }
    }
}
