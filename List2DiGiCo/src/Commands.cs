using System;
using System.Collections.Generic;
using System.Linq;

namespace List2DiGiCo
{
    public class SendOptions
    {
        public bool Names = true, Gains = true, Eq = true, Faders = true, AuxNames = true, AuxSends = true;
        public double FaderDb = 0;       // 0 dB unity, or double.NegativeInfinity for -inf
        public double AuxFaderDb = 0;
        public bool ResetEqFirst = true;
    }

    /// <summary>Turns the edited show data into the list of OSC messages for Quantum3.</summary>
    public static class CommandBuilder
    {
        const float MinusInf = -150f;   // DiGiCo fader floor per DOSC table

        public static List<OscMessage> Build(List<InputRow> inputs, List<OutputRow> mixes, double[,] sends, Library lib, SendOptions o)
        {
            var list = new List<OscMessage>();
            string prefix = lib.Addr("prefix");

            Func<string, int, int, int, string> path = (key, ch, aux, band) =>
            {
                var t = lib.Addr(key);
                if (string.IsNullOrEmpty(t)) return null;
                return prefix + t.Replace("{ch}", ch.ToString()).Replace("{aux}", aux.ToString()).Replace("{band}", band.ToString());
            };
            Action<string, object> emit = (p, v) => { if (p != null) list.Add(new OscMessage(p, v)); };

            int nBands = (int)Library.Num(lib.Addr("eq.bands"));
            if (nBands < 1) nBands = 4;

            foreach (var r in inputs)
            {
                if (o.Names) emit(path("input.name", r.Ch, 0, 0), Truncate(r.Name, 32));
                if (o.Gains)
                {
                    emit(path("input.phantom", r.Ch, 0, 0), Sw(r.Phantom));
                    emit(path("input.gain", r.Ch, 0, 0), (float)Clamp(r.Gain, -20, 60));
                }
                if (o.Eq)
                {
                    emit(path("input.hpf_in", r.Ch, 0, 0), Sw(r.Hpf > 0));
                    if (r.Hpf > 0) emit(path("input.hpf_freq", r.Ch, 0, 0), (float)Clamp(r.Hpf, 16, 16000));
                    // Quantum3 numbers EQ bands from the top: band 1 = high, band N = low.
                    // Bands are sorted low->high, so the lowest lands on band N.
                    var bands = Library.ParseEq(r.Eq);
                    var used = new bool[nBands + 1];
                    for (int i = 0; i < bands.Count && i < nBands; i++)
                    {
                        int b = nBands - i;
                        used[b] = true;
                        var eb = bands[i];
                        emit(path("input.eq_freq", r.Ch, 0, b), (float)Clamp(eb.Freq, 20, 20000));
                        emit(path("input.eq_gain", r.Ch, 0, b), (float)Clamp(eb.Gain, -18, 18));
                        emit(path("input.eq_q", r.Ch, 0, b), (float)Clamp(eb.Q, 0.1, 20));
                    }
                    if (o.ResetEqFirst)
                        for (int b = 1; b <= nBands; b++)
                            if (!used[b]) emit(path("input.eq_gain", r.Ch, 0, b), 0f);
                    emit(path("input.eq_in", r.Ch, 0, 0), Sw(bands.Count > 0));
                }
                if (o.Faders) emit(path("input.fader", r.Ch, 0, 0), Db(o.FaderDb));
            }

            for (int m = 0; m < mixes.Count; m++)
            {
                var mx = mixes[m];
                if (o.AuxNames) emit(path("aux.name", 0, mx.Mix, 0), Truncate(mx.Name, 32));
                if (o.Faders) emit(path("aux.fader", 0, mx.Mix, 0), Db(o.AuxFaderDb));
                if (o.AuxSends && sends != null)
                    for (int i = 0; i < inputs.Count; i++)
                    {
                        double v = sends[i, m];
                        bool on = !double.IsNegativeInfinity(v);
                        emit(path("input.aux_on", inputs[i].Ch, mx.Mix, 0), Sw(on));
                        if (on) emit(path("input.aux_level", inputs[i].Ch, mx.Mix, 0), (float)Clamp(v, -150, 10));
                    }
            }
            return list;
        }

        // Quantum3 only accepts on/off switches as float 0/1.
        static float Sw(bool on) { return on ? 1f : 0f; }

        static float Db(double v) { return double.IsNegativeInfinity(v) ? MinusInf : (float)Clamp(v, -150, 10); }
        static double Clamp(double v, double lo, double hi) { return Math.Max(lo, Math.Min(hi, v)); }
        static string Truncate(string s, int n) { s = s ?? ""; return s.Length > n ? s.Substring(0, n) : s; }
    }
}
