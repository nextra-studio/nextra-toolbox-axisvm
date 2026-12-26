using System;
using System.Collections.Generic;
using System.Linq;

namespace AxisVM_plugin.Core
{
    /// <summary>One mode of the model: Hz, kg, and how far every point moves up or down (any scale, the same as in the modal mass).</summary>
    public sealed class FloorMode { public double F, Mass; public double[] Shape; }

    public sealed class WalkInput { public double Zeta = 0.02, Fw = 2, Span = 5, Stride = 0.7, Weight = 700; public bool BuildUp = true; /// <summary>The short method of 9.3.2 on the modes, as in RFEM (FloorWalk), instead of Annex E.3.</summary>
        public bool Simple; }

    /// <summary>What a person feels who stands where another one walks.</summary>
    public struct WalkResult { public double V, A, Rv, Ra; /// <summary>Walking frequency of the largest acceleration.</summary>
        public double AtFw; }

    /// <summary>
    /// Floor response from the model's own modes: EN 1995-1-1:2025, Annex E.3. Transient (E.1) to (E.6) for every floor, resonant (E.7) to (E.20) when a mode lies below four times the walking frequency.
    /// Walker and receiver stand at the same point.
    /// </summary>
    public static class FloorModes
    {
        /// <summary>v_rms at a point, m/s: the impulse of the fastest walk in every mode up to 2 f1 or 25 Hz, over one step.</summary>
        public static double Velocity(IList<FloorMode> modes, int point, WalkInput w)
        {
            double f1 = modes.Min(m => m.F), top = Math.Min(2 * f1, 25), T = 1 / w.Fw; List<double[]> use = new List<double[]>();
            foreach (FloorMode m in modes) if (m.F <= Math.Max(top, f1) + 1e-9) { double mu = m.Shape[point]; use.Add(new[] { mu * mu * 54 * Math.Pow(w.Fw, 1.43) / Math.Pow(m.F, 1.3) / m.Mass, 2 * Math.PI * m.F }); }
            // the square of the sum of damped sines integrates in closed form, pair by pair
            double sum = 0; foreach (double[] a in use) foreach (double[] b in use) sum += a[0] * b[0] * Pair(w.Zeta * (a[1] + b[1]), a[1], b[1], T); return Math.Sqrt(Math.Max(0, sum / T));
        }
        /// <summary>∫ e^(−d t) sin(p t) sin(q t) dt from 0 to T.</summary>
        private static double Pair(double d, double p, double q, double T) { return (Cos(d, p - q, T) - Cos(d, p + q, T)) / 2; }
        /// <summary>∫ e^(−d t) cos(p t) cos(q t) dt from 0 to T.</summary>
        internal static double PairCos(double d, double p, double q, double T) { return (Cos(d, p - q, T) + Cos(d, p + q, T)) / 2; }
        private static double Cos(double d, double w, double T) { double n = d * d + w * w; return n < 1e-18 ? T : (d + Math.Exp(-d * T) * (w * Math.Sin(w * T) - d * Math.Cos(w * T))) / n; }

        /// <summary>Load of a harmonic of the steps as a part of the walker's weight.</summary>
        internal static double Load(int h, double fh) { return h == 1 ? Math.Min(0.41 * (fh - 0.95), 0.56) : h == 2 ? 0.069 + 0.0056 * fh : h == 3 ? 0.033 + 0.0064 * fh : 0.013 + 0.0065 * fh; }

        /// <summary>R of the resonant response at a point for one walking frequency, (E.19).</summary>
        public static double Resonance(IList<FloorMode> modes, int point, WalkInput w, double fw) { return Math.Sqrt(Harmonics(modes, point, w, fw).Sum(R => R * R)); }
        /// <summary>The same for each of the four harmonics of the steps.</summary>
        internal static double[] Harmonics(IList<FloorMode> modes, int point, WalkInput w, double fw)
        {
            double[] all = new double[4];
            for (int h = 1; h <= 4; h++)
            {
                double fh = h * fw, dlf = Load(h, fh), grown = w.BuildUp ? 1 - Math.Exp(-2 * Math.PI * w.Zeta * 0.55 * h * w.Span / w.Stride) : 1, re = 0, im = 0;
                foreach (FloorMode m in modes) if (m.F <= 15) { double x = fh / m.F, a = 1 - x * x, b = 2 * w.Zeta * x, mu = m.Shape[point], s = x * x * dlf * w.Weight * mu * mu * grown / m.Mass / (a * a + b * b); re += s * a; im += s * b; }
                double one = fh < 4 ? 0.0141 / Math.Sqrt(fh) : fh <= 8 ? 0.0071 : 2.82 * Math.PI * fh * 1e-4, R = Math.Sqrt(re * re + im * im) / one; all[h - 1] = R;
            }
            return all;
        }

        /// <summary>Walking frequencies of E.3.2(4) up to the one of this floor.</summary>
        public static double[] Paces(double fw) { return new[] { 1.5, 2.0, 2.5 }.Where(x => x < fw - 1e-9).Concat(new[] { fw }).ToArray(); }

        public static WalkResult At(IList<FloorMode> modes, int point, WalkInput w)
        {
            if (w.Simple) return FloorWalk.At(modes, point, w); double f1 = modes.Min(m => m.F); WalkResult r = new WalkResult { V = Velocity(modes, point, w) }; r.Rv = r.V / (f1 < 8 ? 5e-3 / (2 * Math.PI * f1) : 1e-4);
            if (f1 < Math.Max(8, 4 * w.Fw)) foreach (double fw in Paces(w.Fw)) { double R = Resonance(modes, point, w, fw); if (R > r.Ra) { r.Ra = R; r.A = 0.005 * R; r.AtFw = fw; } }
            return r;
        }

        /// <summary>Best level for the deflection under 1 kN; span in m.</summary>
        public static int Stiff(double mm, double span) { TimberSlsMath.Table91 t = new TimberSlsMath.Table91(); for (int k = 0; k < 8; k++) if (mm <= t.WLim(k, span)) return k; return 8; }

        /// <summary>Uses of Table 9.2 (a national annex may change it) and the lowest level of each choice: premium, standard, base.</summary>
        public static readonly string[] Uses = { "Several homes", "One home", "Office" }, Choices = { "premium", "standard", "base" };
        public static readonly int[][] Last = { new[] { 2, 4, 6 }, new[] { 3, 4, 7 }, new[] { 1, 2, 4 } };
        /// <summary>The choice that a level belongs to for a use; empty: too low for it.</summary>
        public static string ChoiceOf(int use, int level) { for (int c = 0; c < 3; c++) if (level <= Last[use][c]) return Choices[c]; return ""; }

        /// <summary>Best level of Table 9.1 (0 = I … 7 = VIII, 8 = none): velocity, acceleration and lowest frequency. The stiffness criterion falls away with this method, E.3.2(7).</summary>
        public static int Level(double f1, double v, double a, double fw, bool homes)
        {
            TimberSlsMath.Table91 t = new TimberSlsMath.Table91();
            for (int k = 0; k < 8; k++)
            {
                double lim = 4 * fw; if (homes || k <= 1) lim = Math.Max(lim, 8); bool resonant = f1 < lim; if (f1 < (k <= t.LastFixedFrequency ? t.F1Min : lim) || v > t.VRmsLim[k]) continue; if (resonant && (double.IsNaN(t.ARmsLim[k]) || a > t.ARmsLim[k])) continue; return k;
            }
            return 8;
        }
    }
}
