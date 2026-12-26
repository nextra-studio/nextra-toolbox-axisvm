using System;
using System.Collections.Generic;
using System.Linq;

namespace AxisVM_plugin.Core
{
    /// <summary>
    /// Connections, notches and bearing by EN 1995-1-1:2025 (second generation), characteristic values. mm, N, N/mm², kg/m³, degrees.
    /// Three formulas of the text at hand are damaged and are taken here as in the edition of 2004, which they repeat: mode c of (11.14), the notch (8.79), and n_ef of nails, where the smaller of both readings counts.
    /// </summary>
    public static class ConnectionMath25
    {
        // ------------------------------------------------------------------ one fastener in shear, 11.2.3

        /// <summary>k_plt of a steel plate, Table 11.6 (1).</summary>
        public static double PlateFactor(double t, double d, bool inner) { return inner ? 1 : Math.Max(0.5, Math.Min(1, t / d)); }

        /// <summary>Embedment strength, Table 11.6 (2), (4), (20), (21), (28), softwood and the wide face of LVL-P. alpha: force to grain; eps: axis of the fastener to grain. d: outer diameter.</summary>
        public static double Embedment(FastenerKind kind, double d, double rho, double alpha, bool predrilled, double eps, bool lvl)
        {
            if (kind == FastenerKind.Screw) { double e = eps * Math.PI / 180, turn = 2.5 * Math.Cos(e) * Math.Cos(e) + Math.Sin(e) * Math.Sin(e); return 0.082 * rho * (predrilled ? 1 - 0.01 * d : Math.Pow(d, -0.3)) / turn; }
            if (kind != FastenerKind.Bolt && kind != FastenerKind.Dowel) return 0.082 * rho * (predrilled ? 1 - 0.01 * d : Math.Pow(d, -0.3));
            double a = alpha * Math.PI / 180, k90 = d <= 8 ? 1 : (lvl ? 1.15 : 1.35) + 0.015 * d; return 0.082 * (1 - 0.01 * d) * rho / (k90 * Math.Sin(a) * Math.Sin(a) + Math.Cos(a) * Math.Cos(a));
        }

        /// <summary>k_rp,1 of Table 11.8. k_rp,2 of Table 11.9 is <see cref="ConnectionMath.RopeLimit"/>.</summary>
        public static double RopeShare(FastenerKind kind) { return kind == FastenerKind.RingNail ? 0.4 : 0.25; }

        /// <summary>
        /// The modes of (11.14) for two embedment depths. Double shear: a, b, d, f only, and th2 is half the inner member.
        /// </summary>
        public static List<KeyValuePair<string, double>> Modes(double f1, double f2, double t1, double t2, double d, double My, bool twice)
        {
            double b = f2 / f1, t = t2 / t1; List<KeyValuePair<string, double>> m = new List<KeyValuePair<string, double>>(); Action<string, double> add = (n, v) => m.Add(new KeyValuePair<string, double>(n, v)); add("a", f1 * t1 * d); add("b", f2 * t2 * d);
            if (!twice) add("c", f1 * t1 * d / (1 + b) * (Math.Sqrt(b + 2 * b * b * (1 + t + t * t) + b * b * b * t * t) - b * (1 + t))); add("d", 1.05 * f1 * t1 * d / (2 + b) * (Math.Sqrt(2 * b * (1 + b) + 4 * b * (2 + b) * My / (f1 * d * t1 * t1)) - b));
            if (!twice) add("e", 1.05 * f1 * t2 * d / (1 + 2 * b) * (Math.Sqrt(2 * b * b * (1 + b) + 4 * b * (1 + 2 * b) * My / (f1 * d * t2 * t2)) - b)); add("f", 1.15 * Math.Sqrt(2 * b / (1 + b)) * Math.Sqrt(2 * My * f1 * d)); return m;
        }

        /// <summary>Both sides of one shear plane: embedment strengths and depths; steel is a member with 600 N/mm² times k_plt.</summary>
        public static void Sides(ShearInput i, out double f1, out double f2, out double t1, out double t2)
        {
            Func<double, double, double, bool, double> wood = (rho, a, e, lvl) => Embedment(i.Kind, i.D, rho, a, i.Predrilled, e, lvl); t1 = i.T1; t2 = i.T2; f1 = double.IsNaN(i.Fh1) ? wood(i.Rho1, i.Angle1, i.Eps1, i.Lvl1) : i.Fh1; f2 = double.IsNaN(i.Fh2) ? wood(i.Rho2, i.Angle2, i.Eps2, i.Lvl2) : i.Fh2;
            if (i.Joint == ShearJoint.TimberTimberTimber) t2 = i.T2 / 2; else if (i.Joint == ShearJoint.SteelTimber) { f2 = f1; t2 = i.T1; f1 = 600 * PlateFactor(i.Steel, i.D, false); t1 = i.Steel; } else if (i.Joint == ShearJoint.SteelInside) { f2 = 600; t2 = i.Steel / 2; } else if (i.Joint == ShearJoint.SteelOutside) { t2 = i.T2 / 2; f1 = 600 * PlateFactor(i.Steel, i.D, false); t1 = i.Steel; }
        }

        /// <summary>F_v per shear plane, (11.13) to (11.19). i.FaxRk is F_ax,t,d / (k_mod / gamma_R), so that the result times k_mod / gamma_R is F_v,d exactly. Modes a and b also limit the sum of both parts, on the safe side.</summary>
        public static ShearResult Shear(ShearInput i)
        {
            if (!(i.D > 0)) throw new ArgumentException("The diameter must be above 0."); double f1, f2, t1, t2; Sides(i, out f1, out f2, out t1, out t2); double My = double.IsNaN(i.My) ? ConnectionMath.YieldMoment(i.Kind, i.D, i.Fu) : i.My, share = RopeShare(i.Kind) * Math.Max(0, i.FaxRk), limit = ConnectionMath.RopeLimit(i.Kind);
            KeyValuePair<string, double> least = Modes(f1, f2, t1, t2, i.D, My, i.Joint != ShearJoint.TimberTimber && i.Joint != ShearJoint.SteelTimber).Select(m => m.Key == "a" || m.Key == "b" ? m : new KeyValuePair<string, double>(m.Key, m.Value + Math.Min(share, limit * m.Value))).OrderBy(m => m.Value).First(); return new ShearResult { Fh1 = f1, Fh2 = f2, My = My, Rk = least.Value, Mode = least.Key };
        }

        // ------------------------------------------------------------------ groups

        /// <summary>Table 11.10, in a row along the grain; towards n when the force turns to 90°. ta: t a of (7) in LVL, 0: other timber.</summary>
        public static double RowNumber(FastenerKind kind, double d, int n, double a1, double angle, bool predrilled, double ta)
        {
            if (n <= 1) return n; double along;
            if (kind != FastenerKind.Bolt && kind != FastenerKind.Dowel && !(kind == FastenerKind.Screw && d >= 12)) { double k = ThinRow(a1 / d, predrilled); along = Math.Min(n * k, Math.Pow(n, k)); }
            else along = Math.Min(n, Math.Pow(n, 0.9) * Math.Pow(ta > 0 ? ta / (50 * d * d) : a1 / (13 * d), 0.25)); double t = Math.Abs(angle) % 180; if (t > 90) t = 180 - t; return along + (n - along) * t / 90;
        }
        /// <summary>k_ef of nails and thin screws at a1 = x d.</summary>
        public static double ThinRow(double x, bool predrilled)
        {
            if (x >= 14) return 1; if (x < (predrilled ? 4 : 7) - 1e-9) throw new ArgumentException("The spacing along the grain is below " + (predrilled ? 4 : 7) + " d."); double[] at = { 4, 7, 10, 14 }, k = { 0.5, 0.7, 0.85, 1 }; int i = x < 7 ? 0 : x < 10 ? 1 : 2; return k[i] + (x - at[i]) / (at[i + 1] - at[i]) * (k[i + 1] - k[i]);
        }
        /// <summary>11.3.4. joined: screws from timber to timber.</summary>
        public static double AxialNumber(int n, bool joined) { return joined ? n <= 10 ? n : 0.9 * n : Math.Pow(n, 0.9); }

        // ------------------------------------------------------------------ along the axis, 11.2.2

        /// <summary>k_w of Table 11.2 (5).</summary>
        public static double GrainFactor(double eps) { return eps >= 30 - 1e-9 ? 1 : 0.3 + 0.7 * eps / 30; }
        /// <summary>Withdrawal strength of the thread, Table 11.2 (4) for softwood, k_mat 1. It works on pi d l_w.</summary>
        public static double ThreadStrength(double d, double rho, double eps) { return 8.2 * GrainFactor(eps) * Math.Pow(d, -0.33) * Math.Pow(rho / 350, eps > 5 ? 1.1 : 0.7); }
        /// <summary>What a declared f_ax,k is multiplied by at an angle to the grain: 1 / (1.2 cos² + sin²) of 2004, and below 45° not more than 0.3 + 0.7 eps / 45 of the approvals.</summary>
        public static double DeclaredFactor(double eps) { double k = DeclaredTurn(eps); return eps < 45 ? Math.Min(k, 0.3 + 0.7 * eps / 45) : k; }
        public static double DeclaredTurn(double eps) { double e = Math.Max(30, eps) * Math.PI / 180; return GrainFactor(eps) / (1.2 * Math.Cos(e) * Math.Cos(e) + Math.Sin(e) * Math.Sin(e)); }
        /// <summary>Thread of one screw, N. A declared f_ax,k (at rhoA) keeps the rule of the approvals, f_ax d l; below 30° to the grain the smaller of both counts.</summary>
        public static double Withdrawal(double d, double inner, double lw, double rho, double eps, double fax, double rhoA)
        {
            bool rule = d >= 3.5 && d <= 22 && inner >= 0.55 * d && inner <= 0.76 * d; double table = Math.PI * d * lw * ThreadStrength(d, rho, eps); if (!(fax > 0)) { if (!rule) throw new ArgumentException("Table 11.2 is for screws of 3.5 to 22 mm with a core of 0.55 to 0.76 d. Give the declared f_ax of this screw."); return table; }
            double own = fax * d * lw * Math.Pow(rho / rhoA, 0.8) * DeclaredFactor(eps); return eps < 30 - 1e-9 && rule ? Math.Min(table, own) : own;
        }
        /// <summary>Withdrawal strength of a nail, Table 11.2 (1), (2), (13), (14); 0 below the smallest length.</summary>
        public static double NailStrength(bool smooth, double d, double lw, double rho) { double x = lw / d; return smooth ? 0.78 * Math.Pow(rho / 350, 2) * (x >= 12 ? 1 : x >= 8 ? x / 4 - 2 : 0) : 2 * Math.Pow(rho / 350, 1.25) * (x >= 8 ? 1 : x >= 6 ? x / 2 - 3 : 0); }
        /// <summary>Head of a screw or washer in solid timber, glulam, Table 11.1 (1); wide face of LVL (3). Above 72 mm the table jumps up, so (1) goes on where it is lower.</summary>
        public static double HeadPull(double head, double rho, double fc90, bool lvl) { if (lvl) return Math.Min(NailHead(head, rho), 15 * head * head * Math.Pow(rho / 350, 0.8)); double small = 15 * Math.Exp(-head / 50) * head * head * Math.Pow(rho / 350, 0.8); return head <= 72 ? small : Math.Min(small, 2.4 * fc90 * head * head); }
        /// <summary>Head of a nail, Table 11.1 (3).</summary>
        public static double NailHead(double head, double rho) { return head * head * (rho >= 730 ? 70 - 0.8 * head : 70e-6 * rho * rho); }
        /// <summary>A screw pressed along its axis, (11.5) to (11.12): it buckles in the wood. Not clamped at its entrance.</summary>
        public static double Buckling(double d, double d1, double fy, double rho, double eps)
        {
            double Npl = Math.PI * d1 * d1 / 4 * fy, ch = (0.19 + 0.012 * d) * rho * (90 + eps) / 180, Nki = Math.Sqrt(ch * 210000 * Math.PI * Math.Pow(d1, 4) / 64), l = Math.Sqrt(Npl / Nki), f = 0.5 * (1 + 0.49 * (l - 0.2) + l * l); return Npl * (l <= 0.2 ? 1 : 1 / (f + Math.Sqrt(f * f - l * l)));
        }
        /// <summary>Exponent of (11.22), Table 11.11.</summary>
        public static double Power(FastenerKind kind, string mode) { return kind == FastenerKind.RoundNail || kind == FastenerKind.SquareNail || kind == FastenerKind.Dowel ? 1 : kind == FastenerKind.RingNail || mode == "f" ? 2 : mode == "d" || mode == "e" ? 1.5 : 1; }

        // ------------------------------------------------------------------ the wood around them

        /// <summary>Tables 11.16 to 11.18: a1, a2, a3,t, a3,c, a4,t, a4,c. LVL: the values of the edge face, on the safe side for the wide one. steel: 11.4.2(5).</summary>
        public static JointSpacing Spacing(FastenerKind kind, double d, double inner, double rho, bool predrilled, bool lvl, bool steel)
        {
            double[] f; bool pin = kind == FastenerKind.Bolt || kind == FastenerKind.Dowel, screw = kind == FastenerKind.Screw;
            if (pin) f = lvl ? new[] { 7, kind == FastenerKind.Bolt ? 4 : 3, Math.Max(7, 105 / d), Math.Max(7, 60 / d), 4, 3 } : new[] { 5, kind == FastenerKind.Bolt ? 4 : 3, Math.Max(7, 80 / d), 4, 4, 3 };
            else if (screw && lvl && d > 12) f = new[] { 7, 4, Math.Max(7, 105 / d), 7, 4, 3 }; else if (predrilled) f = new double[] { lvl && d >= 5 ? 7 : 5, 4, 12, 7, 7, 3 };
            else f = rho <= 430 && !lvl ? new double[] { 10, 5, 15, 10, 7, 5 } : new double[] { 15, 7, 20, 15, 12, 7 };
            if (steel && !pin && !lvl && (!screw || inner <= 6)) { f[0] *= 0.7; f[1] *= 0.7; if (!screw) { f[2] = 12; f[3] = 7; f[4] = 7; f[5] = 3; } } return new JointSpacing { Along = f[0] * d, Across = f[1] * d, EndLoaded = f[2] * d, EndFree = f[3] * d, EdgeLoaded = f[4] * d, EdgeFree = f[5] * d };
        }

        /// <summary>k_mat of (11.55).</summary>
        public static double SplitMaterial(bool glulam, bool lvl) { return lvl ? 1 : glulam ? 0.8 : 0.6; }
        /// <summary>Splitting across the grain, (11.54), with k_con 1. NaN: h_e / h of 0.7 or more, not to be checked. end: from the group to the end of the member, NaN: far away, (11.61).</summary>
        public static double Splitting(double rho, bool glulam, bool lvl, double bef, double he, double h, double end)
        {
            if (he / h >= 0.7 || he <= 0) return double.NaN; return SplitMaterial(glulam, lvl) * (0.05 * rho + 2) * bef * Math.Sqrt(he / (1 - he / h)) * (double.IsNaN(end) ? 1 : Math.Min(1, end / (glulam || lvl ? he : h)));
        }
        /// <summary>k_n,1 of (11.60) and Figure 11.32: the same joint n times, l2 apart; 0.5 at 0, sqrt(1/n) from 2 h to 6 h, 1 from 8 h.</summary>
        public static double Again(double l2, int n, double h) { if (double.IsNaN(l2) || n < 2 || l2 >= 8 * h) return 1; double k = Math.Sqrt(1.0 / n); return l2 < 2 * h ? 0.5 + (k - 0.5) * l2 / (2 * h) : l2 <= 6 * h ? k : k + (1 - k) * (l2 - 6 * h) / (2 * h); }
        /// <summary>Clamping factor and effective thickness of (11.50), (11.51). plate: thickness of the steel, 0: timber to timber.</summary>
        public static double Clamp(double plate, double d) { return plate <= 0 ? 0.65 : Math.Max(0.65, Math.Min(1, 0.7 * plate / d + 0.3)); }
        public static double Thickness(double t, double d, double clamp, bool inner) { return inner ? Math.Min(t, clamp * 14 * t / (3 + t / d)) : Math.Min(clamp * t, clamp * 7 * t / (3 + t / d)); }

        // ------------------------------------------------------------------ bearing and shear, 8.1.6 and 8.1.11

        /// <summary>Spreading along the grain of one side, h_ef tan 45° of (8.11); LVL edgewise up to 100 mm.</summary>
        public static double SpreadDepth(double h, bool lvl) { return Math.Min(0.4 * h, lvl ? 100 : 140); }
        /// <summary>k_mat of Table 8.1, case A.</summary>
        public static double BearingMaterial(bool lvl) { return lvl ? 1 : 1.4; }
        /// <summary>k_v of (8.30) with k_h,v of Table 5.6 and k_var 1.</summary>
        public static double ShearFactor(bool glulam, bool lvl, double h, double fv) { return lvl ? 1 : Math.Min(1, (glulam ? Math.Max(0.9, Math.Min(1.1, Math.Pow(600 / h, 0.1))) * 2.75 : Math.Max(1, Math.Min(1.3, Math.Pow(150 / h, 0.2))) * 2.3) / fv); }
    }
}
