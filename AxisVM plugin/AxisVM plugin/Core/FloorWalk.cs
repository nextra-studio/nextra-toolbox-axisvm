using System;
using System.Collections.Generic;
using System.Linq;

namespace AxisVM_plugin.Core
{
    /// <summary>A line to draw: values over time or frequency, with levels to mark (peak, r.m.s., limit).</summary>
    public sealed class WalkCurve
    {
        public string Title = "", Across = "", Unit = ""; public double[] X = new double[0], Y = new double[0]; public readonly List<KeyValuePair<double, string>> Marks = new List<KeyValuePair<double, string>>();
        public double Peak { get { return Y.Length == 0 ? 0 : Y.Max(y => Math.Abs(y)); } }
    }

    /// <summary>
    /// Walking as a time history on the modes of the model. Two ways: Annex E.3 (FloorModes), and the short method of EN 1995-1-1:2025, 9.3.2, put on the modes the way Dlubal's article 001975 does it in RFEM 6:
    /// a sine of k_res μ_res F_dyn at the lowest frequency, and one impulse with the 70 kg of the walker in the mass. k_res = 1, because the modes hold what the factor stands for.
    /// </summary>
    public static class FloorWalk
    {
        public const double Force = 0.4 * 50, Walker = 70, Reduced = 0.7, Top = 25;   // N, kg, k_red, Hz

        private static IEnumerable<FloorMode> Low(IList<FloorMode> modes) { double f1 = modes.Min(m => m.F); return modes.Where(m => m.F <= Math.Max(f1, Top) + 1e-9); }

        /// <summary>I_mod,mean with k_red, Ns: (9.21).</summary>
        public static double Impulse(double f1, double fw) { return Reduced * 42 * Math.Pow(fw, 1.43) / Math.Pow(f1, 1.3); }

        /// <summary>Speed that the impulse gives each mode at the point (m/s) and its circular frequency.</summary>
        private static List<double[]> Kicks(IList<FloorMode> modes, int point, WalkInput w)
        {
            double push = Impulse(modes.Min(m => m.F), w.Fw); return Low(modes).Select(m => { double mu = m.Shape[point]; return new[] { push * mu * mu / (m.Mass + Walker * mu * mu), 2 * Math.PI * m.F }; }).ToList();
        }

        /// <summary>v_rms over one step, m/s.</summary>
        public static double Velocity(IList<FloorMode> modes, int point, WalkInput w)
        {
            double T = 1 / w.Fw, sum = 0; List<double[]> use = Kicks(modes, point, w); foreach (double[] a in use) foreach (double[] b in use) sum += a[0] * b[0] * FloorModes.PairCos(w.Zeta * (a[1] + b[1]), a[1], b[1], T); return Math.Sqrt(Math.Max(0, sum / T));
        }

        /// <summary>Largest acceleration under the sine at a frequency once it has built up, m/s².</summary>
        public static double Sine(IList<FloorMode> modes, int point, WalkInput w, double at)
        {
            double re = 0, im = 0; foreach (FloorMode m in Low(modes)) { double x = at / m.F, a = 1 - x * x, b = 2 * w.Zeta * x, s = x * x * Force * m.Shape[point] * m.Shape[point] / m.Mass / (a * a + b * b); re += s * a; im += s * b; } return Math.Sqrt(re * re + im * im);
        }

        public static WalkResult At(IList<FloorMode> modes, int point, WalkInput w)
        {
            double f1 = modes.Min(m => m.F); WalkResult r = new WalkResult { V = Velocity(modes, point, w) }; r.Rv = r.V / (f1 < 8 ? 5e-3 / (2 * Math.PI * f1) : 1e-4); if (f1 < Math.Max(8, 4 * w.Fw)) { r.A = Sine(modes, point, w, f1) / Math.Sqrt(2); r.Ra = r.A / 0.005; r.AtFw = w.Fw; } return r;
        }

        // ------------------------------------------------------------------ lines to draw

        /// <summary>Velocity after one step of the walker.</summary>
        public static WalkCurve Step(IList<FloorMode> modes, int point, WalkInput w)
        {
            double T = 1 / w.Fw, f1 = modes.Min(m => m.F); WalkCurve c = new WalkCurve { Title = "Velocity after one step", Across = "s", Unit = "mm/s" }; int n = 600; c.X = Enumerable.Range(0, n + 1).Select(i => T * i / n).ToArray();
            List<double[]> use = w.Simple ? Kicks(modes, point, w) : modes.Where(m => m.F <= Math.Max(Math.Min(2 * f1, 25), f1) + 1e-9).Select(m => new[] { m.Shape[point] * m.Shape[point] * 54 * Math.Pow(w.Fw, 1.43) / Math.Pow(m.F, 1.3) / m.Mass, 2 * Math.PI * m.F }).ToList();
            c.Y = c.X.Select(t => 1000 * use.Sum(k => k[0] * Math.Exp(-w.Zeta * k[1] * t) * (w.Simple ? Math.Cos(k[1] * t) : Math.Sin(k[1] * t)))).ToArray(); double v = 1000 * (w.Simple ? Velocity(modes, point, w) : FloorModes.Velocity(modes, point, w)); c.Marks.Add(new KeyValuePair<double, string>(v, "v_rms " + v.ToString("0.00"))); return c;
        }

        /// <summary>Acceleration from standing still while somebody walks: grows when a harmonic of the steps meets a mode.</summary>
        public static WalkCurve Walk(IList<FloorMode> modes, int point, WalkInput w, double fw)
        {
            List<double[]> push = new List<double[]>(); List<FloorMode> use; double f1 = modes.Min(m => m.F), time;
            if (w.Simple) { push.Add(new[] { Force, f1 }); use = Low(modes).ToList(); time = 10; } else { for (int h = 1; h <= 4; h++) push.Add(new[] { FloorModes.Load(h, h * fw) * w.Weight, h * fw }); use = modes.Where(m => m.F <= 15).ToList(); time = Math.Max(4, Math.Min(12, 2 * w.Span / w.Stride / fw)); }
            WalkCurve c = new WalkCurve { Title = w.Simple ? "Acceleration under a sine at " + f1.ToString("0.0") + " Hz" : "Acceleration while walking at " + fw.ToString("0.0") + " Hz", Across = "s", Unit = "m/s²" }; int n = (int)(time * 200); c.X = Enumerable.Range(0, n + 1).Select(i => time * i / n).ToArray(); c.Y = new double[n + 1];
            foreach (FloorMode m in use) foreach (double[] p in push)
            {
                // q'' + 2 ζ ω q' + ω² q = p sin Ω t, from rest, in closed form
                double o = 2 * Math.PI * m.F, W = 2 * Math.PI * p[1], z = w.Zeta, mu = m.Shape[point], f = p[0] * mu * mu / m.Mass, D = Math.Pow(o * o - W * W, 2) + Math.Pow(2 * z * o * W, 2), A = f * (o * o - W * W) / D, B = -f * 2 * z * o * W / D, od = o * Math.Sqrt(1 - z * z), C = -B, S = (z * o * C - A * W) / od;
                for (int i = 0; i <= n; i++) { double t = c.X[i], e = Math.Exp(-z * o * t), cs = Math.Cos(od * t), sn = Math.Sin(od * t), q = A * Math.Sin(W * t) + B * Math.Cos(W * t) + e * (C * cs + S * sn), v = A * W * Math.Cos(W * t) - B * W * Math.Sin(W * t) + e * ((od * S - z * o * C) * cs - (od * C + z * o * S) * sn); c.Y[i] += f * Math.Sin(W * t) - 2 * z * o * v - o * o * q; }
            }
            double peak = c.Peak; c.Marks.Add(new KeyValuePair<double, string>(peak, "peak " + peak.ToString("0.000"))); return c;
        }

        /// <summary>Resonance: acceleration against the walking frequency, or against the frequency of the sine.</summary>
        public static WalkCurve Resonance(IList<FloorMode> modes, int point, WalkInput w)
        {
            double from = w.Simple ? 1 : 1.2, to = w.Simple ? Top : 2.5; int n = w.Simple ? 960 : 520; WalkCurve c = new WalkCurve { Title = w.Simple ? "Acceleration a_rms by frequency of the sine" : "Acceleration a_rms by walking frequency", Across = "Hz", Unit = "m/s²" }; c.X = Enumerable.Range(0, n + 1).Select(i => from + (to - from) * i / n).ToArray();
            List<FloorMode> low = modes.Where(m => m.F <= 15).ToList(); c.Y = c.X.Select(x => w.Simple ? Sine(modes, point, w, x) / Math.Sqrt(2) : low.Count == 0 ? 0 : 0.005 * FloorModes.Resonance(low, point, w, x)).ToArray(); return c;
        }
    }
}
