using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace List2DiGiCo
{
    public class MicRule
    {
        public Regex Pattern;
        public double Gain;
        public bool Phantom;
        public string Desc;
    }

    public class EqBand
    {
        public double Freq, Gain, Q;
        public EqBand(double f, double g, double q) { Freq = f; Gain = g; Q = q; }
    }

    public class RoleRule
    {
        public string Role;
        public Regex Pattern;
        public double Hpf;            // 0 = off
        public string Eq;             // "f/g/q f/g/q ..." up to 4 bands, low to high
        public double DefaultGain;    // used when the mic column is empty / unknown
        public bool DefaultPhantom;
    }

    public class StageboxType
    {
        public string Name;
        public int Inputs, Outputs;
        public Dictionary<string, int> Kinds;      // built stageboxes: "in:Mic" -> 48 ...; null = only the totals are known
        public string Model;                       // built stageboxes: the Build page rack model ("SD-MiNi Rack")
        public override string ToString() { return Name + "  (" + Inputs + " in / " + Outputs + " out)"; }
    }

    /// <summary>User-editable rule files in the config folder (mics.txt, instruments.txt, stageboxes.txt, addresses.txt).</summary>
    public class Library
    {
        public List<MicRule> Mics = new List<MicRule>();
        public List<RoleRule> Roles = new List<RoleRule>();
        public List<StageboxType> Boxes = new List<StageboxType>();
        public Dictionary<string, string> Addresses = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public string Dir;

        public static Library Load(string dir)
        {
            var lib = new Library();
            lib.Dir = dir;
            // The regex may itself contain '|', so it is "everything before the last N fixed fields".
            foreach (var f in Fields(Path.Combine(dir, "mics.txt"), 4))
            {
                int n = f.Length;
                var rx = lib.Rx(JoinRegex(f, 0, n - 3), "mics.txt");
                if (rx == null) continue;
                lib.Mics.Add(new MicRule
                {
                    Pattern = rx,
                    Gain = Num(f[n - 3]),
                    Phantom = f[n - 2].Trim() == "1",
                    Desc = f[n - 1].Trim()
                });
            }
            foreach (var f in Fields(Path.Combine(dir, "instruments.txt"), 6))
            {
                int n = f.Length;
                var eq = f[n - 3].Trim();
                var rx = lib.Rx(JoinRegex(f, 1, n - 4), "instruments.txt");
                if (rx == null) continue;
                lib.Roles.Add(new RoleRule
                {
                    Role = f[0].Trim(),
                    Pattern = rx,
                    Hpf = Num(f[n - 4]),
                    Eq = eq == "-" ? "" : eq,
                    DefaultGain = Num(f[n - 2]),
                    DefaultPhantom = f[n - 1].Trim() == "1"
                });
            }
            foreach (var f in Fields(Path.Combine(dir, "stageboxes.txt"), 3))
                lib.Boxes.Add(new StageboxType { Name = f[0].Trim(), Inputs = Count(f[1]), Outputs = Count(f[2]) });
            var ap = Path.Combine(dir, "addresses.txt");
            if (File.Exists(ap))
                foreach (var raw in File.ReadAllLines(ap))
                {
                    var line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    int eq = line.IndexOf('=');
                    if (eq < 0) continue;
                    lib.Addresses[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }
            // every channel needs a role: without a "default" rule (file missing or edited) unmatched names would have none
            if (!lib.Roles.Any(r => r.Role == "default"))
                lib.Roles.Add(new RoleRule { Role = "default", Pattern = new Regex(".*"), Hpf = 0, Eq = "", DefaultGain = 25, DefaultPhantom = false });
            return lib;
        }

        /// <summary>Rule lines whose pattern is not a valid regular expression (skipped), e.g. "mics.txt: Beta (91".</summary>
        public List<string> Skipped = new List<string>();

        Regex Rx(string pattern, string file)
        {
            try { return new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant); }
            catch (ArgumentException) { Skipped.Add(file + ": " + pattern.Trim()); return null; }
        }

        /// <summary>A socket count from a hand-edited file: 0..512 ("1e12" used to overflow to a negative int).</summary>
        static int Count(string s)
        {
            var v = Num(s);
            return double.IsNaN(v) ? 0 : (int)Math.Max(0, Math.Min(512, v));
        }

        static IEnumerable<string[]> Fields(string path, int min)
        {
            if (!File.Exists(path)) yield break;
            foreach (var raw in File.ReadAllLines(path))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                var parts = line.Split('|').ToList();
                if (parts.Count < min) continue;
                yield return parts.ToArray();
            }
        }

        static string JoinRegex(string[] f, int from, int toExclusive)
        {
            var s = string.Join("|", f, from, toExclusive - from);
            // trim only the outer padding used for column alignment
            return s.Trim();
        }

        public static double Num(string s)
        {
            double d;
            if (double.TryParse((s ?? "").Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out d) && !double.IsNaN(d) && !double.IsInfinity(d)) return d;
            return 0;
        }

        public static string Norm(string s)
        {
            if (s == null) return "";
            // a lone surrogate (damaged PDF text) makes Normalize throw
            var ok = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                if (char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) { ok.Append(s[i]).Append(s[i + 1]); i++; }
                else if (!char.IsSurrogate(s[i])) ok.Append(s[i]);
            }
            var formD = ok.ToString().Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder();
            foreach (var c in formD)
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
            return Regex.Replace(sb.ToString().ToLowerInvariant(), @"\s+", " ").Trim();
        }

        public RoleRule Classify(string name)
        {
            var n = Norm(name);
            foreach (var r in Roles)
                if (r.Pattern.IsMatch(n)) return r;
            return Roles.FirstOrDefault(r => r.Role == "default");
        }

        public RoleRule Role(string role)
        {
            return Roles.FirstOrDefault(r => r.Role == role) ?? Roles.FirstOrDefault(r => r.Role == "default");
        }

        public MicRule MatchMic(string mic)
        {
            var m = Norm(mic);
            if (m.Length == 0) return null;
            // "Beta 91A + Beta 52", "SM57 / e906": the mic named first decides (rule order would pick the 52 and lose 48V)
            var parts = System.Text.RegularExpressions.Regex.Split(mic, @"\s*(?:\+|/|&|\bor\b|\band\b)\s*", System.Text.RegularExpressions.RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (parts.Length > 1)
                foreach (var p in parts)
                {
                    var pm = Norm(p);
                    if (pm.Length > 0) foreach (var r in Mics) if (r.Pattern.IsMatch(pm)) return r;
                }
            foreach (var r in Mics)
                if (r.Pattern.IsMatch(m)) return r;
            return null;
        }

        public string Addr(string key)
        {
            string v;
            return Addresses.TryGetValue(key, out v) ? v : "";
        }

        public static List<EqBand> ParseEq(string s)
        {
            var list = new List<EqBand>();
            if (string.IsNullOrWhiteSpace(s)) return list;
            foreach (var tok in s.Split(new[] { ' ', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var p = tok.Split('/');
                if (p.Length < 2) continue;
                list.Add(new EqBand(Num(p[0]), Num(p[1]), p.Length > 2 ? Num(p[2]) : 1.0));
            }
            // four bands = one per console band, kept in place (low band first) even when the frequencies cross, as a showfile may have them;
            // fewer bands (the rules) are sorted so they land on the bands nearest their frequency
            return list.Count == 4 ? list : list.OrderBy(b => b.Freq).Take(4).ToList();
        }
    }
}
