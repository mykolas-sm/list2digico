using System;
using System.Globalization;
using System.Linq;

namespace List2DiGiCo
{
    /// <summary>Four-band parametric EQ + HPF in the "f/g/q f/g/q ..." text form used by InputRow.Eq. A leading "off" = EQ bypassed.</summary>
    public class EqState
    {
        public static readonly double[] DefaultFreq = { 100, 500, 2000, 8000 };
        public double[] Freq = (double[])DefaultFreq.Clone(), Gain = new double[4], Q = { 1, 1, 1, 1 };
        public bool On = true;

        public static EqState Parse(string s)
        {
            var e = new EqState();
            s = (s ?? "").Trim();
            if (s.StartsWith("off", StringComparison.OrdinalIgnoreCase)) { e.On = false; s = s.Substring(3); }
            var bands = Library.ParseEq(s);
            var used = new bool[4];
            foreach (var b in bands)
            {
                // the slot whose default frequency is closest (in octaves) and still free
                int best = -1; double bd = 1e9;
                for (int k = 0; k < 4; k++)
                {
                    if (used[k]) continue;
                    double d = Math.Abs(Math.Log(Math.Max(20, b.Freq) / DefaultFreq[k]));
                    if (d < bd) { bd = d; best = k; }
                }
                if (best < 0) break;
                used[best] = true;
                e.Freq[best] = b.Freq; e.Gain[best] = b.Gain; e.Q[best] = b.Q > 0 ? b.Q : 1;
            }
            return e;
        }

        public bool Flat { get { return Gain.All(g => Math.Abs(g) < 0.05); } }

        public override string ToString()
        {
            if (Flat) return On ? "" : "off";
            var c = CultureInfo.InvariantCulture;
            var parts = Enumerable.Range(0, 4).OrderBy(k => Freq[k]).Select(k => string.Format(c, "{0:0}/{1:0.#}/{2:0.##}", Freq[k], Gain[k], Q[k]));
            return (On ? "" : "off ") + string.Join(" ", parts);
        }

        /// <summary>Magnitude in dB at f (peaking bands, RBJ cookbook, 48 kHz) plus a 12 dB/oct high-pass when hpf > 0.</summary>
        public double Response(double f, double hpf)
        {
            double db = 0;
            if (On)
                for (int k = 0; k < 4; k++)
                {
                    if (Math.Abs(Gain[k]) < 0.01) continue;
                    double A = Math.Pow(10, Gain[k] / 40), w0 = 2 * Math.PI * Freq[k] / 48000, alpha = Math.Sin(w0) / (2 * Math.Max(0.1, Q[k]));
                    double cw = Math.Cos(w0);
                    db += Mag(1 + alpha * A, -2 * cw, 1 - alpha * A, 1 + alpha / A, -2 * cw, 1 - alpha / A, f);
                }
            if (hpf > 0)
            {
                double w0 = 2 * Math.PI * hpf / 48000, alpha = Math.Sin(w0) / (2 * 0.7071), cw = Math.Cos(w0);
                db += Mag((1 + cw) / 2, -(1 + cw), (1 + cw) / 2, 1 + alpha, -2 * cw, 1 - alpha, f);
            }
            return db;
        }

        static double Mag(double b0, double b1, double b2, double a0, double a1, double a2, double f)
        {
            double w = 2 * Math.PI * f / 48000, c1 = Math.Cos(w), s1 = Math.Sin(w), c2 = Math.Cos(2 * w), s2 = Math.Sin(2 * w);
            double nr = b0 + b1 * c1 + b2 * c2, ni = -(b1 * s1 + b2 * s2), dr = a0 + a1 * c1 + a2 * c2, di = -(a1 * s1 + a2 * s2);
            return 10 * Math.Log10(Math.Max(1e-12, (nr * nr + ni * ni) / (dr * dr + di * di)));
        }
    }
}
