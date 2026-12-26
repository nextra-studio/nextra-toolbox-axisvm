using System;
using System.Collections.Generic;
using System.Linq;

namespace AxisVM_plugin.Core
{
    public enum ShearJoint { TimberTimber, TimberTimberTimber, SteelTimber, SteelInside, SteelOutside }
    public enum FastenerKind { RoundNail, SquareNail, RingNail, Screw, Bolt, Dowel }

    /// <summary>One fastener in one shear plane. mm, N, N/mm², kg/m³, degrees between force and grain.</summary>
    public sealed class ShearInput
    {
        public ShearInput Copy() { return (ShearInput)MemberwiseClone(); }
        public ShearJoint Joint; public FastenerKind Kind; public double D, T1, T2, Rho1, Rho2, Angle1, Angle2, Steel, Fu, FaxRk; public bool Predrilled;
        /// <summary>Given instead of calculated: embedment strengths, yield moment (Nmm).</summary>
        public double Fh1 = double.NaN, Fh2 = double.NaN, My = double.NaN;
        /// <summary>By EN 1995-1-1:2025; then D is the outer diameter of a screw, and Eps the angle between its axis and the grain.</summary>
        public bool New, Lvl1, Lvl2; public double Eps1 = 90, Eps2 = 90;
    }
    public sealed class ShearResult { public double Rk, Fh1, Fh2, My; public string Mode = ""; }

    /// <summary>Connections, notches and bearing by EN 1995-1-1:2004 + A1:2008 + A2:2014, characteristic values.</summary>
    public static class ConnectionMath
    {
        // ------------------------------------------------------------------ one fastener in shear, 8.2

        /// <summary>Embedment strength: nails and screws up to 6 mm (8.15), (8.16); thicker ones, bolts and dowels (8.31) to (8.33), softwood.</summary>
        public static double Embedment(FastenerKind kind, double d, double rho, double angle, bool predrilled)
        {
            bool thin = kind == FastenerKind.Screw ? d <= 6 : kind != FastenerKind.Bolt && kind != FastenerKind.Dowel && d <= 8; if (thin) return predrilled ? 0.082 * (1 - 0.01 * d) * rho : 0.082 * rho * Math.Pow(d, -0.3);
            double a = angle * Math.PI / 180, s = Math.Sin(a), c = Math.Cos(a); return 0.082 * (1 - 0.01 * d) * rho / ((1.35 + 0.015 * d) * s * s + c * c);
        }
        /// <summary>(8.14), (8.30).</summary>
        public static double YieldMoment(FastenerKind kind, double d, double fu) { return (kind == FastenerKind.SquareNail ? 0.45 : 0.3) * fu * Math.Pow(d, 2.6); }
        /// <summary>8.2.2(2): largest rope effect as a share of the Johansen part.</summary>
        public static double RopeLimit(FastenerKind kind) { return kind == FastenerKind.RoundNail ? 0.15 : kind == FastenerKind.SquareNail || kind == FastenerKind.Bolt ? 0.25 : kind == FastenerKind.RingNail ? 0.5 : kind == FastenerKind.Screw ? 1 : 0; }

        public static ShearResult Shear(ShearInput i)
        {
            if (i.New) return ConnectionMath25.Shear(i); if (!(i.D > 0)) throw new ArgumentException("The diameter must be above 0."); ShearResult r = new ShearResult { Fh1 = double.IsNaN(i.Fh1) ? Embedment(i.Kind, i.D, i.Rho1, i.Angle1, i.Predrilled) : i.Fh1, Fh2 = double.IsNaN(i.Fh2) ? Embedment(i.Kind, i.D, i.Rho2, i.Angle2, i.Predrilled) : i.Fh2, My = double.IsNaN(i.My) ? YieldMoment(i.Kind, i.D, i.Fu) : i.My };
            double d = i.D, M = r.My, limit = RopeLimit(i.Kind), quarter = Math.Max(0, i.FaxRk) / 4; Func<double, double> rope = f => f + Math.Min(limit * f, quarter); List<KeyValuePair<string, double>> m = new List<KeyValuePair<string, double>>(); Action<string, double> add = (n, v) => m.Add(new KeyValuePair<string, double>(n, v));
            if (i.Joint == ShearJoint.TimberTimber || i.Joint == ShearJoint.TimberTimberTimber)
            {
                double f1 = r.Fh1, t1 = i.T1, t2 = i.T2, b = r.Fh2 / f1, t = t2 / t1; Func<double, double> hinge = x => 1.05 * f1 * x * d / (2 + b) * (Math.Sqrt(2 * b * (1 + b) + 4 * b * (2 + b) * M / (f1 * d * x * x)) - b); double both = 1.15 * Math.Sqrt(2 * b / (1 + b)) * Math.Sqrt(2 * M * f1 * d);
                if (i.Joint == ShearJoint.TimberTimber)
                {
                    add("a", f1 * t1 * d); add("b", r.Fh2 * t2 * d); add("c", rope(f1 * t1 * d / (1 + b) * (Math.Sqrt(b + 2 * b * b * (1 + t + t * t) + b * b * b * t * t) - b * (1 + t)))); add("d", rope(hinge(t1)));
                    add("e", rope(1.05 * f1 * t2 * d / (1 + 2 * b) * (Math.Sqrt(2 * b * b * (1 + b) + 4 * b * (1 + 2 * b) * M / (f1 * d * t2 * t2)) - b))); add("f", rope(both));
                }
                else { add("g", f1 * t1 * d); add("h", 0.5 * r.Fh2 * t2 * d); add("j", rope(hinge(t1))); add("k", rope(both)); }
            }
            else
            {
                bool outside = i.Joint == ShearJoint.SteelOutside; double f = outside ? r.Fh2 : r.Fh1, t1 = outside ? i.T2 : i.T1; Func<double> hinge = () => rope(f * t1 * d * (Math.Sqrt(2 + 4 * M / (f * d * t1 * t1)) - 1)); double soft = rope(1.15 * Math.Sqrt(2 * M * f * d)), stiff = rope(2.3 * Math.Sqrt(M * f * d));
                if (i.Joint == ShearJoint.SteelInside) { add("f", f * t1 * d); add("g", hinge()); add("h", stiff); }
                else
                {
                    // thin plate up to d / 2, thick from d on, in between a straight line, 8.2.3(1)
                    double[] thin = outside ? new[] { 0.5 * f * t1 * d, soft } : new[] { 0.4 * f * t1 * d, soft }, thick = outside ? new[] { 0.5 * f * t1 * d, stiff } : new[] { hinge(), stiff, f * t1 * d }; double w = Math.Max(0, Math.Min(1, (i.Steel - 0.5 * d) / (0.5 * d))), a = thin.Min(), b = thick.Min();
                    string[] nThin = outside ? new[] { "j", "k" } : new[] { "a", "b" }, nThick = outside ? new[] { "l", "m" } : new[] { "c", "d", "e" }; r.Rk = a + w * (b - a); r.Mode = w <= 0 ? nThin[Array.IndexOf(thin, a)] : w >= 1 ? nThick[Array.IndexOf(thick, b)] : nThin[Array.IndexOf(thin, a)] + "/" + nThick[Array.IndexOf(thick, b)]; return r;
                }
            }
            KeyValuePair<string, double> least = m.OrderBy(x => x.Value).First(); r.Rk = least.Value; r.Mode = least.Key; return r;
        }

        /// <summary>One shear plane inside a stack of members, only the modes with hinges in the fastener, (8.7) j and k: j where a member lies at the outside. Embedment of whole members is checked apart.</summary>
        public static double Plane(ShearInput i, bool firstOutside, bool secondOutside)
        {
            double f1 = Embedment(i.Kind, i.D, i.Rho1, i.Angle1, i.Predrilled), f2 = Embedment(i.Kind, i.D, i.Rho2, i.Angle2, i.Predrilled), M = double.IsNaN(i.My) ? YieldMoment(i.Kind, i.D, i.Fu) : i.My, d = i.D, b = f2 / f1, least = 1.15 * Math.Sqrt(2 * b / (1 + b)) * Math.Sqrt(2 * M * f1 * d);
            Func<double, double, double> hinge = (f, x) => { double c = f1 * f2 / (f * f); return 1.05 * f * x * d / (2 + c) * (Math.Sqrt(2 * c * (1 + c) + 4 * c * (2 + c) * M / (f * d * x * x)) - c); }; if (firstOutside) least = Math.Min(least, hinge(f1, i.T1)); if (secondOutside) least = Math.Min(least, hinge(f2, i.T2)); return least + Math.Min(RopeLimit(i.Kind) * least, Math.Max(0, i.FaxRk) / 4);
        }

        /// <summary>Effective number of fasteners in a row along the grain, (8.17) for thin nails and screws, (8.34) for the others; towards n when the force turns to 90°.</summary>
        public static double RowNumber(FastenerKind kind, double d, double outer, int n, double a1, double angle, bool predrilled)
        {
            if (n <= 1) return n; bool thin = kind == FastenerKind.Screw ? d <= 6 : kind != FastenerKind.Bolt && kind != FastenerKind.Dowel && d <= 8;
            if (thin)
            {
                double x = a1 / outer; if (x >= 14) return n; if (x < (predrilled ? 4 : 7)) throw new ArgumentException("The spacing along the grain is below " + (predrilled ? 4 : 7) + " d.");
                double[] at = { 4, 7, 10, 14 }, k = { 0.5, 0.7, 0.85, 1 }; int i = x < 7 ? 0 : x < 10 ? 1 : 2; return Math.Pow(n, k[i] + (x - at[i]) / (at[i + 1] - at[i]) * (k[i + 1] - k[i]));
            }
            double along = Math.Min(n, Math.Pow(n, 0.9) * Math.Pow(a1 / (13 * outer), 0.25)), t = Math.Abs(angle) % 180; if (t > 90) t = 180 - t; return along + (n - along) * t / 90;
        }

        // ------------------------------------------------------------------ screws along their axis, 8.7.2

        /// <summary>Withdrawal of the thread of one screw, N; angle between axis and grain. With a declared f_ax (at the density rhoA) by (8.40a), else (8.38).</summary>
        public static double Withdrawal(double d, double inner, double lef, double rho, double angle, double fax, double rhoA)
        {
            double a = angle * Math.PI / 180, turn = 1.2 * Math.Cos(a) * Math.Cos(a) + Math.Sin(a) * Math.Sin(a); if (angle < 30 - 1e-9) throw new ArgumentException("The angle between screw and grain is below 30°; EN 1995-1-1 has no rule for that.");
            if (fax > 0) return fax * d * lef / turn * Math.Pow(rho / rhoA, 0.8); double share = inner / d; if (d < 6 || d > 12 || !(share >= 0.6 && share <= 0.75)) throw new ArgumentException("(8.38) is for screws of 6 to 12 mm with a core of 0.6 to 0.75 d. Give the declared f_ax of this screw.");
            return 0.52 * Math.Pow(d, -0.5) * Math.Pow(lef, -0.1) * Math.Pow(rho, 0.8) * d * lef * Math.Min(d / 8, 1) / turn;
        }
        /// <summary>(8.40b).</summary>
        public static double PullThrough(double head, double fhead, double rho, double rhoA) { return fhead * head * head * Math.Pow(rho / rhoA, 0.8); }
        /// <summary>(8.41).</summary>
        public static double AxialNumber(int n) { return Math.Pow(n, 0.9); }

        // ------------------------------------------------------------------ notch and bearing, 6.5.2 and 6.1.5

        /// <summary>k_v of a notch on the side of the support, (6.62). kn 5 timber, 6.5 glulam, 4.5 LVL; slope i = 0 for a square one; x: from the reaction to the corner.</summary>
        public static double NotchFactor(double kn, double h, double hef, double x, double slope)
        {
            if (hef >= h) return 1; double a = hef / h; return Math.Min(1, kn * (1 + 1.1 * Math.Pow(slope, 1.5) / Math.Sqrt(h)) / (Math.Sqrt(h) * (Math.Sqrt(a * (1 - a)) + 0.8 * x / h * Math.Sqrt(1 / a - a * a))));
        }

        /// <summary>k_c,90 and the effective length of 6.1.5. a: beam beyond the support; l1: clear distance to the next load or support.</summary>
        public static double BearingFactor(bool glulam, bool continuous, double h, double l, double l1) { if (l1 < 2 * h) return 1; return continuous ? glulam ? 1.5 : 1.25 : glulam ? l <= 400 ? 1.75 : 1 : 1.5; }
        public static double BearingLength(double l, double a, double l1, bool inner) { return l + Math.Min(30, Math.Min(l, l1 / 2)) + (inner ? Math.Min(30, Math.Min(l, l1 / 2)) : Math.Min(30, Math.Min(a, Math.Min(l, l1 / 2)))); }
    }
}
