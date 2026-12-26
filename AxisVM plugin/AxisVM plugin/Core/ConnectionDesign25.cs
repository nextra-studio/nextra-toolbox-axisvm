using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AxisVM_plugin.Core
{
    /// <summary>Which Eurocode 5 a joint is checked by: the second generation, or EN 1995-1-1:2004 + A1 + A2.</summary>
    public enum Edition { Ec2025, Ec2004 }

    /// <summary>What the second generation does otherwise, and the way to it for the report. Resistances stay "characteristic value times k_mod / γ_R"; the steel, which has no k_mod, is brought to that form.</summary>
    public static partial class JointDesign
    {
        private static readonly double[][] KmodNew = { new[] { 0.6, 0.7, 0.8, 0.9, 1.1 }, new[] { 0.6, 0.7, 0.8, 0.9, 1.1 }, new[] { 0.55, 0.6, 0.7, 0.8, 1.0 }, new[] { 0.5, 0.55, 0.65, 0.7, 0.9 } };
        public static double Kmod(JointInput q, LoadDuration d) { if (!q.New && q.ServiceClass > 3) throw new ArgumentException("EN 1995-1-1:2004 has service classes 1 to 3."); return q.New ? KmodNew[q.ServiceClass - 1][(int)d] : Kmod(q.ServiceClass, d); }

        private const double SteelTension = 1.25, SteelPressed = 1.1; public const double AssumedScrew = 920;
        /// <summary>The rule of the edition that is used.</summary>
        private static string C(JointResult r, string old, string now) { return r.New ? now : old; }
        /// <summary>Diameter for embedment: the outer one, in 2004 that of 8.7.1(3).</summary>
        private static double Dia(JointResult r, Fastener f) { return r.New ? f.D : Effective(f); }
        /// <summary>f_u, or that of a hardened screw of Table 11.3 where the list has none.</summary>
        private static double Fu(Fastener f) { return !double.IsNaN(f.Fu) ? f.Fu : f.Screw ? AssumedScrew : f.Nail ? 600 : double.NaN; }
        private static double Bend(JointResult r, Fastener f) { if (!r.New) return Bending(f); if (!double.IsNaN(f.My)) return f.My; if (double.IsNaN(Fu(f))) throw new ArgumentException(f.Id + ": the list has neither M_y,Rk nor f_u for it."); return 0.3 * Fu(f) * Math.Pow(f.Inner, 2.6); }
        /// <summary>Tension of the steel, (11.4), in the form that is multiplied by k_mod / γ_R.</summary>
        private static double Tension(JointResult r, Fastener f) { return !r.New ? f.Ftens : TensionK(f) / (SteelTension * r.Kc); }
        private static double TensionK(Fastener f) { return !double.IsNaN(f.Ftens) ? f.Ftens : 0.9 * Fu(f) * (f.Type == "Bolt" ? StressArea(f.D) : Math.PI / 4 * f.Inner * f.Inner); }

        /// <summary>The thread in one member; point: the tip lies in it, its last d does not count in the new edition. NaN: no rule.</summary>
        private static double Hold(JointResult r, Fastener f, double length, double rho, double angle, bool point)
        {
            double fax = double.IsNaN(f.Fax) ? 0 : f.Fax, ra = double.IsNaN(f.RhoA) ? 350 : f.RhoA; return r.New ? ConnectionMath25.Withdrawal(f.D, f.Inner, Used(r, f, length, point), rho, angle, fax, ra) : ConnectionMath.Withdrawal(f.D, f.DInner, length, rho, angle, fax, ra);
        }
        private static double Used(JointResult r, Fastener f, double length, bool point) { return Math.Max(0, length - (r.New && point ? f.D : 0)); }
        /// <summary>The head on a member, NaN: nothing known.</summary>
        private static double HeadOn(JointResult r, Fastener f, JointMember m)
        {
            if (double.IsNaN(f.DHead)) return double.NaN; double ra = double.IsNaN(f.RhoA) ? 350 : f.RhoA; if (!double.IsNaN(f.Fhead)) return ConnectionMath.PullThrough(f.DHead, f.Fhead, m.RhoK, ra); return r.New && f.DHead >= 1.8 * f.D - 1e-9 ? ConnectionMath25.HeadPull(f.DHead, m.RhoK, m.Fc90, m.Lvl) : double.NaN;
        }
        /// <summary>Number that counts along the axis. joined: from timber to timber.</summary>
        private static double Many(JointResult r, Fastener p, int n, bool joined) { return !r.New ? p.Screw ? ConnectionMath.AxialNumber(n) : n : n == 1 && !p.Nail ? 0.5 : ConnectionMath25.AxialNumber(n, joined && p.Screw); }
        private static double ManySteps(WorkStep s, JointResult r, Fastener p, int n, bool joined)
        {
            double was = Many(r, p, n, joined); if (!r.New) return p.Screw ? s("n_ef = n^0.9", "", "(8.41)", was, "n", n) : n; if (n == 1 && !p.Nail) return s("n_ef = 0.5", "", "11.3.9.1(3), a single one", was); return !(joined && p.Screw) ? s("n_ef = n^0.9", "", "11.3.4", was, "n", n) : n <= 10 ? s("n_ef = n", "", "11.3.4, up to 10 screws", was, "n", n) : s("n_ef = 0.9*n", "", "11.3.4", was, "n", n);
        }
        /// <summary>A single bolt or screw counts half, 11.3.9.1(3).</summary>
        private static double Lone(JointResult r, Fastener p, int n) { return r.New && n == 1 && (p.Type == "Bolt" || p.Screw) ? 0.5 : 1; }
        private static double InRow(JointResult r, Fastener f, int n, double a1, double angle, bool drilled, double thick) { return r.New ? ConnectionMath25.RowNumber(KindOf(f), f.D, n, a1, angle, drilled, thick * a1) : ConnectionMath.RowNumber(KindOf(f), Effective(f), f.D, n, a1, angle, drilled); }
        private static double LvlThick(params JointMember[] m) { return m.Any(x => x != null && x.Lvl) ? m.Where(x => x != null && x.Lvl).Min(x => Math.Min(x.B, x.H)) : 0; }

        /// <summary>Exponent for pull and shear together: (8.27), (8.28) or (11.22).</summary>
        private static double Power(JointResult r, Fastener p, string mode) { return r.New ? ConnectionMath25.Power(KindOf(p), mode) : p.Nail && p.Shank == "smooth" ? 1 : 2; }
        private static string Rule(JointResult r, double p) { return r.New ? "(11.22), p " + p.ToString("0.#", CultureInfo.InvariantCulture) : p == 1 ? "(8.27)" : "(8.28)"; }
        private static double Sum(double a, double b, double p) { return Math.Pow(a, p) + Math.Pow(b, p); }
        private static Action<WorkStep> SumWork(double a, double b, double p, double was, string clause) { return s => s("eta = eta_ax^p + eta_v^p", "", clause, was, "eta_ax", a, "eta_v", b, "p", p); }

        /// <summary>Resistance along the axis, (11.1): the thread or nail in the member at the point; the head on the other one; the steel. NaN: no rule for it.</summary>
        private static double Axial25(JointResult r, Fastener f, double pen, double thread, double rho, double angle, double rhoHead, double under, double fc90, double steel, bool drilled, bool lvlHead)
        {
            double tens = Tension(r, f), wood; bool onSteel = double.IsNaN(rhoHead); JointMember head = new JointMember { RhoK = rhoHead, Fc90 = fc90, Lvl = lvlHead };
            if (f.Nail)
            {
                bool smooth = f.Shank == "smooth"; double lw = pen - 2.5 * f.D; if (drilled) return double.NaN; if (smooth && r.Duration <= LoadDuration.LongTerm) return 0; wood = !double.IsNaN(f.Fax) ? f.Fax * f.D * lw * NailShare(smooth, lw / f.D) * Math.Pow(rho / (double.IsNaN(f.RhoA) ? 350 : f.RhoA), 0.8) : Math.PI * f.D * lw * ConnectionMath25.NailStrength(smooth, f.D, lw, rho);
                if (!onSteel) { double h = NailHeadOn(f, rhoHead, under); if (double.IsNaN(h)) return double.NaN; wood = Math.Min(wood, h); } return Math.Min(Math.Max(0, wood), tens);
            }
            if (f.Screw)
            {
                if (pen < 6 * f.D || double.IsNaN(f.Fax) && !(f.D >= 3.5 && f.D <= 22 && f.Inner >= 0.55 * f.D && f.Inner <= 0.76 * f.D)) return double.NaN; wood = Hold(r, f, thread, rho, angle, true); if (!onSteel) { double h = under < (lvlHead ? LvlHead(f, rhoHead) : 4 * f.D) - 1e-9 && double.IsNaN(f.Fhead) ? double.NaN : HeadOn(r, f, head); if (double.IsNaN(h)) return double.NaN; wood = Math.Min(wood, h); } return Math.Min(wood, tens);
            }
            if (f.Type != "Bolt" || double.IsNaN(tens) || double.IsNaN(fc90) || pen < 4 * f.D) return double.NaN; return Math.Min(tens, ConnectionMath25.HeadPull(Washer(f, onSteel ? steel : 0), rho, fc90, false));
        }
        private static double NailShare(bool smooth, double x) { return smooth ? x >= 12 ? 1 : x >= 8 ? x / 4 - 2 : 0 : x >= 8 ? 1 : x >= 6 ? x / 2 - 3 : 0; }
        /// <summary>Thickness that LVL needs under a head, Table 11.1 (3).</summary>
        private static double LvlHead(Fastener f, double rho) { return Math.Max(5 * f.D, (10 * f.D - 30) * rho / 400); }
        private static double NailHeadOn(Fastener f, double rho, double under) { return !double.IsNaN(f.Fhead) ? f.Fhead * f.DHead * f.DHead : double.IsNaN(f.DHead) || f.DHead < 1.8 * f.D || under < Math.Max(5 * f.D, (10 * f.D - 30) * rho / 400) ? double.NaN : ConnectionMath25.NailHead(f.DHead, rho); }
        /// <summary>Washer of a bolt: that of the list, else the smallest one of 11.2.2.2(4); under steel the equivalent one of (3).</summary>
        private static double Washer(Fastener f, double steel) { return steel > 0 ? Math.Min(12 * steel, 4.8 * f.D) : double.IsNaN(f.DHead) ? 3.4 * f.D : Math.Min(f.DHead, 4.8 * f.D); }

        private static void Axial25Steps(WorkStep s, JointResult r, Fastener f, double pen, double thread, double rho, double angle, double rhoHead, double under, double fc90, double steel, bool drilled, bool lvlHead)
        {
            double was = Axial25(r, f, pen, thread, rho, angle, rhoHead, under, fc90, steel, drilled, lvlHead); if (double.IsNaN(was) || was <= 0) return; bool onSteel = double.IsNaN(rhoHead); string wood; double w, h = 0;
            if (f.Nail)
            {
                bool smooth = f.Shank == "smooth"; double lw = s("l_w = t_pen - 2.5*d", "mm", "11.2.2.3(7)", Open, "t_pen", pen, "d", f.D), k = NailShare(smooth, lw / f.D); if (double.IsNaN(f.Fax)) { double fw = s(smooth ? "f_w.k = 0.78*k_l*(rho_k/350)^2" : "f_w.k = 2*k_l*(rho_k/350)^1.25", "N/mm²", "Table 11.2, k_l for the length", Open, "k_l", k, "rho_k", rho); w = s("F_w.k = pi*d*l_w*f_w.k", "N", "(11.3)", Open, "d", f.D, "l_w", lw, "f_w.k", fw); }
                else w = s("F_w.k = f_ax.k*d*l_w*k_l*(rho_k/rho_a)^0.8", "N", "declared f_ax.k", Open, "f_ax.k", f.Fax, "d", f.D, "l_w", lw, "k_l", k, "rho_k", rho, "rho_a", double.IsNaN(f.RhoA) ? 350 : f.RhoA); wood = "F_w.k";
                if (!onSteel) { h = !double.IsNaN(f.Fhead) ? s("F_pull.k = f_head.k*d_h^2", "N", "declared", Open, "f_head.k", f.Fhead, "d_h", f.DHead) : s(rhoHead >= 730 ? "F_pull.k = (70 - 0.8*d_h)*d_h^2" : "F_pull.k = 70*10^(-6)*rho_k^2*d_h^2", "N", "Table 11.1 (3)", Open, "rho_k", rhoHead, "d_h", f.DHead); wood = "min(F_w.k, F_pull.k)"; }
            }
            else if (f.Screw) { w = Hold25Steps(s, "F_w.k", r, f, Used(r, f, thread, true), rho, angle, "point"); wood = "F_w.k"; if (!onSteel) { h = Head25Steps(s, "F_pull.k", f, rhoHead, fc90, lvlHead); wood = "min(F_w.k, F_pull.k)"; } }
            else { w = 0; h = Wash(s, "F_pull.k", Washer(f, onSteel ? steel : 0), rho, fc90, false, "washer"); wood = "F_pull.k"; }
            double t = TensionSteps(s, f); s("F_ax.t.d = min(k_mod*" + wood + "/gamma_M, F_t.k/gamma_M2)", "N", "(11.1)", was * r.Kc, "k_mod", r.Kmod, "gamma_M", r.GammaM, "F_w.k", w, "F_pull.k", h, "F_t.k", t, "gamma_M2", SteelTension);
        }
        private static double TensionSteps(WorkStep s, Fastener f) { double was = TensionK(f); if (!double.IsNaN(f.Ftens)) return s("F_t.k = f_tens.k", "N", "declared", was, "f_tens.k", f.Ftens); if (f.Type == "Bolt") return s("F_t.k = 0.9*A_s*f_u.k", "N", "(11.4)", was, "A_s", StressArea(f.D), "f_u.k", Fu(f)); return s("F_t.k = 0.9*pi*d_1^2/4*f_u.k", "N", "(11.4)" + (double.IsNaN(f.Fu) ? ", f_u of Table 11.3" : ""), was, "d_1", f.Inner, "f_u.k", Fu(f)); }
        private static double Hold25Steps(WorkStep s, string name, JointResult r, Fastener f, double lw, double rho, double eps, string where)
        {
            double fax = double.IsNaN(f.Fax) ? 0 : f.Fax, ra = double.IsNaN(f.RhoA) ? 350 : f.RhoA, was = ConnectionMath25.Withdrawal(f.D, f.Inner, lw, rho, eps, fax, ra), kw = ConnectionMath25.GrainFactor(eps), table = Math.PI * f.D * lw * ConnectionMath25.ThreadStrength(f.D, rho, eps); if (where.Length > 0) where = ", " + where;
            if (fax <= 0 || eps < 30 - 1e-9 && Math.Abs(was - table) < 1e-6 * was) { double fw = s("f_w.k = 8.2*k_w*d^(-0.33)*(rho_k/350)^k_p", "N/mm²", "Table 11.2 (4)" + where, Open, "k_w", kw, "d", f.D, "rho_k", rho, "k_p", eps > 5 ? 1.1 : 0.7); return s(name + " = pi*d*l_w*f_w.k", "N", "(11.3)", was, "d", f.D, "l_w", lw, "f_w.k", fw); }
            if (eps < 45 && ConnectionMath25.DeclaredFactor(eps) < ConnectionMath25.DeclaredTurn(eps) - 1e-12) { double ka = s("k_ax = 0.3 + 0.7*epsilon/45", "", "as in approvals, below 45°", Open, "epsilon", eps); return s(name + " = k_ax*f_ax.k*d*l_w*(rho_k/rho_a)^0.8", "N", "declared f_ax.k" + where, was, "k_ax", ka, "f_ax.k", fax, "d", f.D, "l_w", lw, "rho_k", rho, "rho_a", ra); }
            double e = Math.Max(30, eps); bool square = Math.Abs(e - 90) < 1e-9; return s(name + " = " + (kw < 1 ? "k_w*" : "") + "f_ax.k*d*l_w*(rho_k/rho_a)^0.8" + (square ? "" : "/(1.2*cos(epsilon*pi/180)^2 + sin(epsilon*pi/180)^2)"), "N", "declared f_ax.k" + where, was, "k_w", kw, "f_ax.k", fax, "d", f.D, "l_w", lw, "rho_k", rho, "rho_a", ra, "epsilon", e);
        }
        private static double Head25Steps(WorkStep s, string name, Fastener f, double rho, double fc90, bool lvl) { double ra = double.IsNaN(f.RhoA) ? 350 : f.RhoA; return !double.IsNaN(f.Fhead) ? s(name + " = f_head.k*d_h^2*(rho_k/rho_a)^0.8", "N", "declared, head", ConnectionMath.PullThrough(f.DHead, f.Fhead, rho, ra), "f_head.k", f.Fhead, "d_h", f.DHead, "rho_k", rho, "rho_a", ra) : Wash(s, name, f.DHead, rho, fc90, lvl, "head"); }
        private static double Wash(WorkStep s, string name, double dh, double rho, double fc90, bool lvl, string what) { double was = ConnectionMath25.HeadPull(dh, rho, fc90, lvl); if (lvl && was < 15 * dh * dh * Math.Pow(rho / 350, 0.8) - 1e-9) return s(name + (rho >= 730 ? " = (70 - 0.8*d_h)*d_h^2" : " = 70*10^(-6)*rho_k^2*d_h^2"), "N", "Table 11.1 (3), " + what, was, "rho_k", rho, "d_h", dh); return !lvl && dh > 72 && was < 15 * Math.Exp(-dh / 50) * dh * dh * Math.Pow(rho / 350, 0.8) - 1e-9 ? s(name + " = 2.4*f_c.90.k*d_h^2", "N", "Table 11.1 (1), " + what, was, "f_c.90.k", fc90, "d_h", dh) : s(name + " = 15*" + (lvl ? "" : "exp(-d_h/50)*") + "d_h^2*(rho_k/350)^0.8", "N", "Table 11.1 " + (lvl ? "(2), " : "(1), ") + what, was, "d_h", dh, "rho_k", rho); }

        /// <summary>A screw pressed along its axis, (11.2): what it buckles at, in the form that is multiplied by k_mod / γ_R. A declared value is taken as it is. 0: unknown or not in the 2004 edition.</summary>
        private static double Pressed(JointResult r, JointInput q, double rho, double eps)
        {
            if (q.Compression > 0) return q.Compression; Fastener p = q.First; if (!r.New || p.D < 6 || p.D > 22 || p.Inner < 0.55 * p.D || p.Inner > 0.76 * p.D) return 0; return ConnectionMath25.Buckling(p.D, p.Inner, Yield(p), rho, eps) / (SteelPressed * r.Kc);
        }
        private static double Yield(Fastener p) { return (Fu(p) >= 800 ? 0.9 : 0.6) * Fu(p); }
        private static double PressedSteps(WorkStep s, JointResult r, JointInput q, double rho, double eps)
        {
            Fastener p = q.First; double was = Pressed(r, q, rho, eps); double N = s("N_pl.k = pi*d_1^2/4*f_y.k", "N", "(11.9)", Open, "d_1", p.Inner, "f_y.k", Yield(p)), c = s("c_h = (0.19 + 0.012*d)*rho_k*(90 + epsilon)/180", "N/mm²", "(11.11)", Open, "d", p.D, "rho_k", rho, "epsilon", eps), ki = s("N_ki.k = sqrt(c_h*210000*pi*d_1^4/64)", "N", "(11.10), not clamped", Open, "c_h", c, "d_1", p.Inner), l = s("lambda_k = sqrt(N_pl.k/N_ki.k)", "", "(11.8)", Open, "N_pl.k", N, "N_ki.k", ki), one = N;
            if (l > 0.2) { double f = s("phi = 0.5*(1 + 0.49*(lambda_k - 0.2) + lambda_k^2)", "", "(11.7)", Open, "lambda_k", l); one = s("F_c.k = N_pl.k/(phi + sqrt(phi^2 - lambda_k^2))", "N", "(11.5), (11.6)", Open, "N_pl.k", N, "phi", f, "lambda_k", l); } else one = s("F_c.k = N_pl.k", "N", "(11.5)", Open, "N_pl.k", N); s("F_c.d = F_c.k/gamma_M1", "N", "(11.2)", was * r.Kc, "F_c.k", one, "gamma_M1", SteelPressed); return was;
        }

        // ------------------------------------------------------------------ shear, step by step

        private static double Embed25(WorkStep s, string n, ShearInput i, double rho, double alpha, double eps, bool lvl)
        {
            double was = ConnectionMath25.Embedment(i.Kind, i.D, rho, alpha, i.Predrilled, eps, lvl); string name = "f_h." + n + ".k = ", r = "rho_k." + n, drill = "0.082*(1 - 0.01*d)*" + r, plain = "0.082*" + r + "*d^(-0.3)"; bool pin = i.Kind == FastenerKind.Bolt || i.Kind == FastenerKind.Dowel, screw = i.Kind == FastenerKind.Screw; string basic = pin || i.Predrilled ? drill : plain;
            if (screw && Math.Abs(eps - 90) > 1e-9) return s(name + basic + "/(2.5*cos(epsilon_" + n + "*pi/180)^2 + sin(epsilon_" + n + "*pi/180)^2)", "N/mm²", "Table 11.6 " + (i.Predrilled ? "(21)" : "(20)"), was, "d", i.D, r, rho, "epsilon_" + n, eps); if (!pin || i.D <= 8 || Math.Abs(Math.Sin(alpha * Math.PI / 180)) < 1e-6) return s(name + basic, "N/mm²", "Table 11.6 " + (screw ? i.Predrilled ? "(21)" : "(20)" : pin ? i.D <= 8 ? "(4)" : "(28)" : i.Predrilled ? "(4)" : "(2)"), was, "d", i.D, r, rho);
            double k = s("k_90 = " + (lvl ? "1.15" : "1.35") + " + 0.015*d", "", "Table 11.6 (30)", Open, "d", i.D); return s(name + basic + "/(k_90*sin(alpha_" + n + "*pi/180)^2 + cos(alpha_" + n + "*pi/180)^2)", "N/mm²", "Table 11.6 (28), α in degrees", was, "d", i.D, r, rho, "k_90", k, "alpha_" + n, alpha);
        }
        private static double PlateEmbed(WorkStep s, string n, double t, double d, bool inner) { double k = ConnectionMath25.PlateFactor(t, d, inner); return s("f_h." + n + ".k = 600*k_plt", "N/mm²", "Table 11.6 (1), steel plate", 600 * k, "k_plt", k); }
        private static void Pin25(WorkStep s, Fastener f) { if (!double.IsNaN(f.My)) { s("M_y.k = M_y.decl", "Nmm", "declared", f.My, "M_y.decl", f.My); return; } string d = f.Screw ? "d_1" : "d"; s("M_y.k = 0.3*f_u.k*" + d + "^2.6", "Nmm", "Table 11.7" + (f.Screw && double.IsNaN(f.Fu) ? ", f_u of Table 11.3" : ""), Open, "f_u.k", Fu(f), d, f.Inner); }

        private static double Shear25Steps(WorkStep s, JointResult r, Fastener f, ShearInput i, Action<WorkStep> rope)
        {
            ShearResult x = ConnectionMath25.Shear(i); double f1, f2, t1, t2; ConnectionMath25.Sides(i, out f1, out f2, out t1, out t2); bool plate1 = i.Joint == ShearJoint.SteelTimber || i.Joint == ShearJoint.SteelOutside, plate2 = i.Joint == ShearJoint.SteelInside, twice = i.Joint != ShearJoint.TimberTimber && i.Joint != ShearJoint.SteelTimber; Pin25(s, f);
            if (plate1) { PlateEmbed(s, "1", i.Steel, i.D, false); if (i.Joint == ShearJoint.SteelTimber) Embed25(s, "2", i, i.Rho1, i.Angle1, i.Eps1, i.Lvl1); else Embed25(s, "2", i, i.Rho2, i.Angle2, i.Eps2, i.Lvl2); } else { Embed25(s, "1", i, i.Rho1, i.Angle1, i.Eps1, i.Lvl1); if (plate2) PlateEmbed(s, "2", i.Steel, i.D, true); else Embed25(s, "2", i, i.Rho2, i.Angle2, i.Eps2, i.Lvl2); }
            if (twice) s("t_h.2 = t_2/2", "mm", "inner member, half of it", t2, "t_2", 2 * t2); return ModeSteps(s, r, i, ConnectionMath25.Modes(f1, f2, t1, t2, i.D, x.My, twice), f1, f2, t1, t2, x.My, rope, x.Rk);
        }
        /// <summary>From the modes to F_v,d. Returns F_v,d / (k_mod / γ_R).</summary>
        private static double ModeSteps(WorkStep s, JointResult r, ShearInput i, List<KeyValuePair<string, double>> modes, double f1, double f2, double t1, double t2, double My, Action<WorkStep> rope, double was)
        {
            double b = s("beta = f_h.2.k/f_h.1.k", "", "(11.15)", Open, "f_h.1.k", f1, "f_h.2.k", f2), limit = ConnectionMath.RopeLimit(i.Kind), fax = Math.Max(0, i.FaxRk) * r.Kc, share = ConnectionMath25.RopeShare(i.Kind); object[] v = { "f_h.1.k", f1, "f_h.2.k", f2, "t_h.1", t1, "t_h.2", t2, "d", i.D, "beta", b, "M_y.k", My };
            Dictionary<string, string> text = new Dictionary<string, string> { { "a", "f_h.1.k*t_h.1*d" }, { "b", "f_h.2.k*t_h.2*d" }, { "c", "f_h.1.k*t_h.1*d/(1 + beta)*(sqrt(beta + 2*beta^2*(1 + t_h.2/t_h.1 + (t_h.2/t_h.1)^2) + beta^3*(t_h.2/t_h.1)^2) - beta*(1 + t_h.2/t_h.1))" }, { "d", "1.05*f_h.1.k*t_h.1*d/(2 + beta)*(sqrt(2*beta*(1 + beta) + 4*beta*(2 + beta)*M_y.k/(f_h.1.k*d*t_h.1^2)) - beta)" }, { "e", "1.05*f_h.1.k*t_h.2*d/(1 + 2*beta)*(sqrt(2*beta^2*(1 + beta) + 4*beta*(1 + 2*beta)*M_y.k/(f_h.1.k*d*t_h.2^2)) - beta)" }, { "f", "1.15*sqrt(2*beta/(1 + beta))*sqrt(2*M_y.k*f_h.1.k*d)" } };
            List<object> found = new List<object>(); foreach (KeyValuePair<string, double> m in modes) { found.Add("F_" + m.Key); found.Add(s("F_" + m.Key + " = " + text[m.Key], "N", "(11.14), mode " + m.Key, m.Value, v)); } Func<string, string> of = some => { string[] n = modes.Where(m => some.Contains(m.Key)).Select(m => "F_" + m.Key).ToArray(); return n.Length == 1 ? n[0] : "min(" + string.Join(", ", n) + ")"; }; object[] k = { "k_mod", r.Kmod, "gamma_M", r.GammaM };
            if (!(limit > 0 && fax > 0)) { s("F_v.d = k_mod*" + of("abcdef") + "/gamma_M", "N", "(11.13), without rope effect", was * r.Kc, found.Concat(k).ToArray()); return was; }
            double D = s("F_D.d = k_mod*" + of("cdef") + "/gamma_M", "N", "modes with a rope effect", Open, found.Concat(k).ToArray()); if (rope != null) rope(s); double p = s("F_rp.d = min(k_rp.1*F_ax.t.d, k_rp.2*F_D.d)", "N", "(11.19)", Open, "k_rp.1", share, "k_rp.2", limit, "F_ax.t.d", fax, "F_D.d", D); s("F_v.d = " + (modes.Any(m => m.Key == "a") ? "min(k_mod*" + of("ab") + "/gamma_M, F_D.d + F_rp.d)" : "F_D.d + F_rp.d"), "N", "(11.13)", was * r.Kc, found.Concat(k).Concat(new object[] { "F_D.d", D, "F_rp.d", p }).ToArray()); return was;
        }

        /// <summary>One plane in a stack of members: only the modes with hinges in the bolt; d and e where a member lies at the outside.</summary>
        private static List<KeyValuePair<string, double>> PlaneModes(ShearInput i, bool out1, bool out2) { double f1, f2, t1, t2; ConnectionMath25.Sides(i, out f1, out f2, out t1, out t2); return ConnectionMath25.Modes(f1, f2, t1, t2, i.D, i.My, false).Where(m => m.Key == "f" || m.Key == "d" && out1 || m.Key == "e" && out2).ToList(); }
        private static double Plane(ShearInput i, bool out1, bool out2) { if (!i.New) return ConnectionMath.Plane(i, out1, out2); double low = PlaneModes(i, out1, out2).Min(m => m.Value); return low + Math.Min(ConnectionMath25.RopeShare(i.Kind) * Math.Max(0, i.FaxRk), ConnectionMath.RopeLimit(i.Kind) * low); }
        /// <summary>Thickness of the member under the head.</summary>
        private static double Under(JointResult r, JointMember head, double pen) { return r.New && head != null ? head.B : pen; }

        // ------------------------------------------------------------------ the wood around the fasteners

        /// <summary>11.5: row, block or plug shear of a member that is pulled along the grain. pieces: how often it stands beside the fastener group; t: what the fasteners take of one piece.</summary>
        private static void Brittle(JointResult r, string who, JointMember m, double N, int pieces, double t, bool inner, double plate, int n0, int n90, double a1, double a2, double a3, double hole, double d, bool through, bool several = false)
        {
            if (N <= 1) return; if (double.IsNaN(m.Fv) || double.IsNaN(m.Ft)) { Add(r, who + ": row shear", "11.5", "kN", N / 1e3, double.NaN, "The material has no f_t,0,k or f_v,k.", false); return; }
            double clamp = ConnectionMath25.Clamp(plate, d), ef = ConnectionMath25.Thickness(t, d, clamp, inner && through) * (several ? 0.85 : 1), kv = m.Lvl ? 0.7 : 0.75, kt = m.Lvl ? 1.2 : 1.25, l = a1 * (n0 - 1) + a3, k = r.Kmod / m.GammaM, side = kv * ef * l * m.Fv * k, net = Math.Max(0, (a2 - hole) * (n90 - 1)), pull = kt * net * ef * m.Ft * k, under = kv * l * net * m.Fv * k;
            Action<WorkStep> sides = s => { double c = s(plate <= 0 ? "alpha_cl = 0.65" : "alpha_cl = max(0.65, min(1, 0.7*t_s/d + 0.3))", "", "11.5.10", clamp, "t_s", plate, "d", d), te = s(inner && through ? "t_ef = " + (several ? "0.85*" : "") + "min(t_h, alpha_cl*14*t_h/(3 + t_h/d))" : "t_ef = min(alpha_cl*t_h, alpha_cl*7*t_h/(3 + t_h/d))", "mm", inner && through ? "(11.50)" : "(11.51)", ef, "alpha_cl", c, "t_h", t, "d", d), lc = s("l_con = a_1*(n_0 - 1) + a_3.t", "mm", "(11.45)", l, "a_1", a1, "n_0", n0, "a_3.t", a3); s("F_v.la.d = k_br.v*t_ef*l_con*f_v.k*k_mod/(gamma_M*1000)", "kN", "(11.44)", side / 1e3, "k_br.v", kv, "t_ef", te, "l_con", lc, "f_v.k", m.Fv, "k_mod", r.Kmod, "gamma_M", m.GammaM); };
            double row = 2 * n90 * side * pieces / 1e3; Add(r, who + ": row shear", "(11.40)", "kN", N / 1e3, row, "", false, s => { sides(s); s("F_rs.Rd = 2*n_90*n_m*F_v.la.d", "kN", "(11.40), n_m pieces", row, "n_90", n90, "n_m", pieces, "F_v.la.d", side / 1e3); }); if (n90 < 2) return;
            double block = Math.Max(2 * side, pull + (through ? 0 : under)) * pieces / 1e3; Add(r, who + (through ? ": block shear" : ": plug shear"), through ? "(11.41)" : "(11.43)", "kN", N / 1e3, block, "", false, s =>
            {
                sides(s); double b = s("b_net = (a_2 - d_hole)*(n_90 - 1)", "mm", "(11.49)", net, "a_2", a2, "d_hole", hole, "n_90", n90), ft = s("F_t.d = k_br.t*b_net*t_ef*f_t.0.k*k_mod/(gamma_M*1000)", "kN", "(11.48)", pull / 1e3, "k_br.t", kt, "b_net", b, "t_ef", ef, "f_t.0.k", m.Ft, "k_mod", r.Kmod, "gamma_M", m.GammaM);
                if (through) { s("F_bs.Rd = n_m*max(2*F_v.la.d, F_t.d)", "kN", "(11.41)", block, "n_m", pieces, "F_v.la.d", side / 1e3, "F_t.d", ft); return; } double bot = s("F_v.bot.d = k_br.v*l_con*b_net*f_v.k*k_mod/(gamma_M*1000)", "kN", "(11.46)", under / 1e3, "k_br.v", kv, "l_con", l, "b_net", b, "f_v.k", m.Fv, "k_mod", r.Kmod, "gamma_M", m.GammaM); s("F_ps.Rd = n_m*max(2*F_v.la.d, F_t.d + F_v.bot.d)", "kN", "(11.43)", block, "n_m", pieces, "F_v.la.d", side / 1e3, "F_t.d", ft, "F_v.bot.d", bot);
            });
        }

        /// <summary>The receiving member near its end, (11.61), and with the same joint again and again, (11.60). hn: h, or h_e for glulam and LVL.</summary>
        private static double Near(JointResult r, double hn) { return Math.Min(1, double.IsNaN(r.EndB) ? 1 : r.EndB / hn) * ConnectionMath25.Again(r.NextAt, r.Alike, hn); }
        private static double NearSteps(WorkStep s, JointResult r, double hn)
        {
            if (Near(r, hn) >= 1) return 1; double e = double.IsNaN(r.EndB) || r.EndB >= hn ? 1 : s("k_n.1 = l_1/h_n", "", "(11.61), to the end", Open, "l_1", r.EndB, "h_n", hn), l = r.NextAt, m = 1; if (!double.IsNaN(l) && l < 8 * hn) { string root = "sqrt(1/n_con)"; m = s("k_n.2 = " + (l < 2 * hn ? "0.5 + (" + root + " - 0.5)*l_2/(2*h_n)" : l <= 6 * hn ? root : root + " + (1 - " + root + ")*(l_2 - 6*h_n)/(2*h_n)"), "", "(11.60), Figure 11.32, to the next joint", ConnectionMath25.Again(l, r.Alike, hn), "n_con", r.Alike, "l_2", l, "h_n", hn); }
            return s("k_n = k_n.1*k_n.2", "", "both together", Near(r, hn), "k_n.1", e, "k_n.2", m);
        }
        /// <summary>Screws or nails that are pulled out across the grain split the wood below the end of their thread, Figure 11.31 b). wide: of the member, square to the fasteners; deep: along them.</summary>
        private static void PullSplit(JointResult r, string who, double force, double wide, double deep, double pen, double thread, Fastener p, double kc, JointMember m)
        {
            Split(r, who, force, Math.Min(wide, 2 * Used(r, p, thread, true) * Math.Tan(Math.PI / 12)), deep, pen - (p.Screw ? p.D : 0), kc, m);
        }

        /// <summary>11.6.1(7): more than two pulled fasteners in a row along the grain. The standard asks for rolling shear around the group and gives no formula and no strength for it, so the area is told and nothing is passed. thread: what is counted of it.</summary>
        private static void Rolling(JointResult r, string who, int along, double pitch, int across, double apart, double thread, double d)
        {
            if (!r.New || along <= 2 || thread <= 0) return; double area = 2 * ((along - 1) * pitch + d + (across - 1) * apart + d) * thread;
            r.Notes.Add(who + ": " + along + " pulled fasteners in a row along the grain. For more than two, 11.6.1(7) asks for the rolling shear around the group as well. It gives no formula, so this is not in the checks: divide the pull by about " + (Math.Floor(area / 100) / 10).ToString("0.0", CultureInfo.InvariantCulture) + " thousand mm² (around the group, over the thread) and compare with f_r,d of your wood.");
        }

        private static void Split25(JointResult r, string who, double force, double b, double h, double he, double kc, JointMember m, double end)
        {
            if (who.StartsWith("Receiving member")) { double all = ConnectionMath25.Splitting(m.RhoK, m.Glulam, m.Lvl, b, he, h, double.NaN) * Near(r, m.Glulam || m.Lvl ? he : h) * kc / 1e3; if (double.IsNaN(all)) return; Add(r, who + ": splitting", "(11.54), h_e " + he.ToString("0") + " mm", "kN", force / 1e3, all, "", false, s => { double kn = NearSteps(s, r, m.Glulam || m.Lvl ? he : h); s("F_sp.Rd = " + (kn < 1 ? "k_n*" : "") + "k_mat*(0.05*rho_k + 2)*b_ef*sqrt(h_e/(1 - h_e/h))*k_mod/(gamma_M*1000)", "kN", "(11.54)", all, "k_n", kn, "k_mat", ConnectionMath25.SplitMaterial(m.Glulam, m.Lvl), "rho_k", m.RhoK, "b_ef", b, "h_e", he, "h", h, "k_mod", r.Kmod, "gamma_M", r.GammaM); }); return; }
            double rk = ConnectionMath25.Splitting(m.RhoK, m.Glulam, m.Lvl, b, he, h, end); if (double.IsNaN(rk)) return; double was = rk * kc / 1e3, km = ConnectionMath25.SplitMaterial(m.Glulam, m.Lvl), hn = m.Glulam || m.Lvl ? he : h; bool near = !double.IsNaN(end) && end < hn;
            Add(r, who + ": splitting", "(11.54), h_e " + he.ToString("0") + " mm" + (near ? ", near the end" : ""), "kN", force / 1e3, was, "", false, s => { double n = near ? s("k_n.1 = l_1/h_n", "", "(11.61)", Open, "l_1", end, "h_n", hn) : 1; s("F_sp.Rd = " + (near ? "k_n.1*" : "") + "k_mat*(0.05*rho_k + 2)*b_ef*sqrt(h_e/(1 - h_e/h))*k_mod/(gamma_M*1000)", "kN", "(11.54)", was, "k_n.1", n, "k_mat", km, "rho_k", m.RhoK, "b_ef", b, "h_e", he, "h", h, "k_mod", r.Kmod, "gamma_M", r.GammaM); });
            if (force / 1e3 > was) r.Notes.Add(who + ": splitting is not to be checked once a fastener reaches " + Math.Ceiling(0.7 * h).ToString("0") + " mm (0.7 h) from the edge the force points to, 11.6.1(3)" + (near ? "; the short distance to the end lowers it here" : "") + ".");
        }

        // ------------------------------------------------------------------ bearing and shear at a support

        /// <summary>k_c,90 k_mat f_c,90 on an area, 8.1.6: the pressure spreads at 45° along and 15° across the grain.</summary>
        private static void Bearing25(JointResult r, string who, JointMember m, double force, double along, double across, double before, double after, double beside, double full, double depth, double k)
        {
            double h = ConnectionMath25.SpreadDepth(depth, m.Lvl), l = along + Math.Min(before, h) + Math.Min(after, h), b = Math.Min(full, across + beside * h * Math.Tan(Math.PI / 12)), kc = Math.Min(4, Math.Sqrt(l * b / (along * across))), km = ConnectionMath25.BearingMaterial(m.Lvl), rd = km * kc * along * across * m.Fc90 * k / m.GammaM / 1e3;
            Add(r, who + ": bearing", "(8.5), k_mat " + km.ToString("0.0") + ", k_c,90 " + kc.ToString("0.00"), "kN", force / 1e3, rd, double.IsNaN(m.Fc90) ? "The material has no f_c,90,k." : "", false, s => { double ke = s("k_c.90 = min(4, sqrt(l_ef*b_ef/(l*b)))", "", "(8.7), spread over h_ef = " + h.ToString("0", CultureInfo.InvariantCulture) + " mm", kc, "l_ef", l, "b_ef", b, "l", along, "b", across); s("F_c.Rd = k_mat*k_c.90*l*b*f_c.90.k*k_mod/(gamma_M*1000)", "kN", "(8.5), case A of Table 8.1", rd, "k_mat", km, "k_c.90", ke, "l", along, "b", across, "f_c.90.k", m.Fc90, "k_mod", r.Kmod, "gamma_M", m.GammaM); });
        }
        /// <summary>Compression at an angle to the grain, (8.19), for LVL (8.20), with k_mat 1.</summary>
        private static double Slanted(JointMember m, double angle, double kmat) { double s = Math.Sin(angle * Math.PI / 180), c = Math.Cos(angle * Math.PI / 180); return m.Fc / (m.Fc / (kmat * m.Fc90) * s * s + (m.Lvl ? m.Fc / m.Fv * s * c : 0) + c * c); }
        private static double SlantedSteps(WorkStep s, JointMember m, double angle, double kmat) { return s("f_c.alpha.k = f_c.0.k/(f_c.0.k/(k_mat*f_c.90.k)*sin(alpha*pi/180)^2 + " + (m.Lvl ? "f_c.0.k/f_v.k*sin(alpha*pi/180)*cos(alpha*pi/180) + " : "") + "cos(alpha*pi/180)^2)", "N/mm²", m.Lvl ? "(8.20)" : "(8.19)", Slanted(m, angle, kmat), "f_c.0.k", m.Fc, "f_c.90.k", m.Fc90, "f_v.k", m.Fv, "k_mat", kmat, "alpha", angle); }

        private static void Shear25(JointResult r, JointMember a, double down, double hef, double x, bool notched, double k)
        {
            double kn = a.Glulam ? 6.5 : 5, kv = ConnectionMath25.ShearFactor(a.Glulam, a.Lvl, a.H, a.Fv), kvn = notched ? ConnectionMath.NotchFactor(kn, a.H, hef, x, 0) : 1, rd = kvn * kv * a.Fv * a.B * hef / 1.5 * k / a.GammaM / 1e3;
            Add(r, notched ? "First member: notch" : "First member: shear", notched ? "(8.77), k_v,n " + kvn.ToString("0.00") + ", k_v " + kv.ToString("0.00") : "(8.28), k_v " + kv.ToString("0.00"), "kN", down / 1e3, rd, double.IsNaN(a.Fv) ? "The material has no f_v,k." : "", false, s => { double kk = ShearFactorSteps(s, a, a.H), n = notched ? NotchSteps(s, "k_v.n", kn, a.H, hef, x, "(8.79), square notch") : 1; s("V_Rd = " + (notched && hef < a.H ? "k_v.n*" : "") + "k_v*f_v.k*b*h_ef/1.5*k_mod/(gamma_M*1000)", "kN", notched ? "(8.77)" : "(8.28)", rd, "k_v.n", n, "k_v", kk, "f_v.k", a.Fv, "b", a.B, "h_ef", hef, "k_mod", r.Kmod, "gamma_M", a.GammaM); });
        }
        private static double ShearFactorSteps(WorkStep s, JointMember m, double h) { double was = ConnectionMath25.ShearFactor(m.Glulam, m.Lvl, h, m.Fv); if (m.Lvl) return s("k_v = 1", "", "8.1.11.1(3)", was); double kh = m.Glulam ? Math.Max(0.9, Math.Min(1.1, Math.Pow(600 / h, 0.1))) : Math.Max(1, Math.Min(1.3, Math.Pow(150 / h, 0.2))); return s("k_v = min(1, k_h.v*f_v.ref/f_v.k)", "", "(8.30)", was, "k_h.v", kh, "f_v.ref", m.Glulam ? 2.75 : 2.3, "f_v.k", m.Fv); }

        // ------------------------------------------------------------------ step joint, 11.11.1

        private static void Step25(JointInput q, double S, double k, double kc, JointResult r)
        {
            JointMember a = q.A, b = q.B; double g = q.Gamma, rad = g * Math.PI / 180, cg = Math.Cos(rad), w = Math.Min(a.B, b.Face), h = b.Into, hs = a.H, t1 = q.Depth1, t2 = q.Depth2, H = S * cg; bool two = q.Step == StepKind.Double, front = q.Step != StepKind.Heel; double deep = two ? t2 : t1; string none = double.IsNaN(b.Fc) || double.IsNaN(b.Fc90) || double.IsNaN(a.Fc) || double.IsNaN(a.Fc90) ? "The material has no f_c,0,k or f_c,90,k." : "";
            Func<double, double> face = angle => Math.Min(Slanted(b, angle, 1), angle < g ? Slanted(a, angle, 1) : double.MaxValue); double alpha = front ? g / 2 : g, F1 = face(alpha) * w * t1 / (Math.Cos(alpha * Math.PI / 180) * Math.Cos((g - alpha) * Math.PI / 180)) * kc, F2 = two ? face(g) * w * t2 / cg * kc : 0, part = two ? F1 / (F1 + F2) : 1;
            Func<double, double, double, double, Action<WorkStep>> way = (angle, t, share, rd) => s =>
            {
                if (share < 1) s("F_Ed = c_1*S_Ed", "kN", "(11.105), share of this face", S * share / 1e3, "c_1", share, "S_Ed", S / 1e3); double f = SlantedSteps(s, b, angle, 1); if (angle < g) f = Math.Min(f, SlantedSteps(s, a, angle, 1)); s("F_Rd = b*t_v*f_c.alpha.k/(cos(alpha*pi/180)*cos((beta - alpha)*pi/180))*k_mod/(gamma_M*1000)", "kN", angle < g || front && !two ? "(11.99)" : "(11.100)", rd / 1e3, "b", w, "t_v", t, "f_c.alpha.k", f, "alpha", angle, "beta", g, "k_mod", r.Kmod, "gamma_M", r.GammaM);
            };
            Add(r, front ? "Front face" : "Heel face", (front ? "(11.99)" : "(11.100)") + ", 8.1.7 at " + alpha.ToString("0") + "°", "kN", S * part / 1e3, F1 / 1e3, none, false, way(alpha, t1, part, F1)); if (two) Add(r, "Heel face", "(11.100), 8.1.7 at " + g.ToString("0") + "°", "kN", S * (1 - part) / 1e3, F2 / 1e3, none, false, way(g, t2, 1 - part, F2));
            if (!two && g > 50)
            {
                double l = hs / Math.Sin(rad) - t1 * Math.Tan(alpha * Math.PI / 180), e = ConnectionMath25.SpreadDepth(h, b.Lvl), kc90 = Math.Min(4, Math.Sqrt((l + 2 * e) / l)), rd = kc90 * b.Fc90 * w * l * kc / Math.Sin(rad) / 1e3; if (l > 1) Add(r, "Back face", "(11.101), k_c,90 " + kc90.ToString("0.00"), "kN", S / 1e3, rd, none, false, s => { double len = s("l = h_s/sin(beta*pi/180) - t_v*tan_a", "mm", "(11.102), tan_a = tan α", l, "h_s", hs, "beta", g, "t_v", t1, "tan_a", Math.Tan(alpha * Math.PI / 180)), kk = s("k_c.90 = min(4, sqrt((l + 2*h_ef)/l))", "", "(8.7)", kc90, "l", len, "h_ef", e); s("F_Rd = k_c.90*f_c.90.k*b*l/sin(beta*pi/180)*k_mod/(gamma_M*1000)", "kN", "(11.101)", rd, "k_c.90", kk, "f_c.90.k", b.Fc90, "b", w, "l", len, "beta", g, "k_mod", r.Kmod, "gamma_M", r.GammaM); });
            }
            double kv = ConnectionMath25.ShearFactor(b.Glulam, b.Lvl, h, b.Fv); Action<string, double, double, bool, double> shear = (name, len, t, rear, share) =>
            {
                double l = rear ? 0.7 * len : Math.Min(len, 8 * t), rd = 0.8 * kv * b.Fv * w * l * kc / 1e3, ed = H * share / 1e3; Add(r, name, rear ? "(11.103), 0.7 l_v" : "(11.103), at most 8 t_v", "kN", ed, rd, double.IsNaN(b.Fv) ? "The material has no f_v,k." : "", false, s => { s("H_Ed = " + (share < 1 ? "c_1*" : "") + "S_Ed*cos(beta*pi/180)", "kN", "along the member", ed, "c_1", share, "S_Ed", S / 1e3, "beta", g); double kk = ShearFactorSteps(s, b, h), le = rear ? s("l_v.ef = 0.7*l_v", "mm", "(11.107)", l, "l_v", len) : s("l_v.ef = min(l_v, 8*t_v)", "mm", "(11.107)", l, "l_v", len, "t_v", t); s("V_Rd = 0.8*k_v*f_v.k*b*l_v.ef*k_mod/(gamma_M*1000)", "kN", "(11.103)", rd, "k_v", kk, "f_v.k", b.Fv, "b", w, "l_v.ef", le, "k_mod", r.Kmod, "gamma_M", r.GammaM); });
            };
            shear("Shear in front of the " + (two ? "front notch" : "notch"), q.Front1, t1, !front, part); if (two) shear("Shear in front of the rear notch", q.Front2, t2, true, 1);
            if (g <= 60 + 1e-9) Add(r, "Depth of the notch, at most", "(11.96)", "mm", front ? t1 : deep, g <= 50 ? h / 4 : h / 4 - (h / 4 - h / 6) * (g - 50) / 10, "", true); else Add(r, "Depth of the notch", "(11.96)", "", 1, double.NaN, "The rule for the depth ends at 60° between both members.", false); if (front) Add(r, "Length in front of the notch", "(11.95)", "mm", 150, q.Front1, "", true); if (two) Add(r, "Rear notch deeper by", "(11.97)", "mm", 10, t2 - t1, "", true); if (q.ServiceClass > 2) Add(r, "Service class", "11.11.1.1(1)", "", 1, double.NaN, "Step joints are for service classes 1 and 2.", false);
        }

        // ------------------------------------------------------------------ screws or bolts that hold the strut in its notch

        /// <summary>What pulls the strut out of its notch, across it or sideways goes to the fasteners alone, 11.11.1.1(3). They stand square to the strut or, HoldUpright, square to the other member, near the heel. Contact is not used to make the forces smaller.</summary>
        private static void Holding(JointInput q, JointForce f, double kc, JointResult r)
        {
            JointMember a = q.A, b = q.B; Fastener p = q.First; double N = Math.Max(0, f.N) * 1e3, V = f.V * 1e3, side = Math.Abs(f.Side) * 1e3, small = 0.05 * Math.Abs(f.N) * 1e3 + 50, away = Math.Sqrt(N * N + V * V + side * side); if (p == null) { if (N > 1 || Math.Abs(V) > small || side > small) Add(r, "Strut held in its notch", "11.11.1.1(3)", "kN", away / 1e3, double.NaN, "The notch takes compression only. Choose screws or a bolt for the pull, or the force across or sideways.", false); else r.Notes.Add("Fix the strut with a screw or bolt, so that it cannot leave its notch."); return; }
            if (!p.Screw && p.Type != "Bolt") throw new ArgumentException("Hold the strut with screws or bolts."); double g = q.Gamma * Math.PI / 180, sg = Math.Sin(g), cg = Math.Cos(g), ex = q.HoldUpright ? 0 : sg, ez = q.HoldUpright ? -1 : -cg, wide = a.H / sg; Func<double, double> path = x => q.HoldUpright ? (wide - x) * sg / cg : a.H - x * sg; double step = q.HoldUpright ? q.A1 * cg : q.A1 / cg, x0 = 2 * p.D, xn = x0 + (q.Columns - 1) * step, most = path(x0), least = path(xn), room = b.Into / Math.Abs(ez), pen = p.Type == "Bolt" ? room : p.L - most;
            if (least <= 2 * p.D) throw new ArgumentException("There is no room for so many fasteners along the strut."); if (pen <= 0) throw new ArgumentException(p.Id + " does not reach the other member."); if (pen > room + 1e-6) throw new ArgumentException(p.Id + " comes out of the other member: it is " + (pen - room).ToString("0") + " mm too long.");
            double Fx = N * cg + V * sg, Fz = N * sg - V * cg, along = Fx * ex + Fz * ez, T = Math.Max(0, -along), lx = Fx - along * ex, lz = Fz - along * ez, L = Math.Sqrt(lx * lx + lz * lz + side * side), epsA = q.HoldUpright ? 90 - q.Gamma : 90, epsB = q.HoldUpright ? 90 : 90 - q.Gamma; int n = q.Rows * q.Columns; bool bolt = p.Type == "Bolt"; string word = "Holding " + Word(p) + "s: ";
            double thread = double.IsNaN(p.LThread) ? 0.6 * pen : Math.Min(p.LThread, pen), upper = double.IsNaN(p.LThread) ? 0 : Math.Max(0, p.LThread - pen), point = double.NaN, head = double.NaN, one = double.NaN, washed = bolt ? Axial(r, p, room, room, Math.Min(a.RhoK, b.RhoK), 90, 0, room, Math.Min(a.Fc90, b.Fc90), 0) : double.NaN; bool known = r.New || !double.IsNaN(p.Fax) || !double.IsNaN(p.DInner);
            if (!bolt && known && (r.New || epsB >= 30 && epsA >= 30)) { point = Hold(r, p, thread, b.RhoK, epsB, true); head = HeadOn(r, p, a); double inA = upper > 0 ? Hold(r, p, upper, a.RhoK, epsA, false) : 0; one = Math.Min(point, double.IsNaN(head) ? inA > 0 ? inA : double.NaN : Math.Max(head, inA)); one = Math.Min(one, Tension(r, p)); } else if (bolt) one = washed;
            double ne = Many(r, p, n, true), used = 0; Action<WorkStep> split = s => { double x = s("F_x = N*cos(beta*pi/180) + V*sin(beta*pi/180)", "kN", "along the other member; N only if it pulls", Fx / 1e3, "N", N / 1e3, "V", V / 1e3, "beta", q.Gamma), z = s("F_z = N*sin(beta*pi/180) - V*cos(beta*pi/180)", "kN", "away from it", Fz / 1e3, "N", N / 1e3, "V", V / 1e3, "beta", q.Gamma); s("T_Ed = max(0, " + (q.HoldUpright ? "F_z" : "F_z*cos(beta*pi/180) - F_x*sin(beta*pi/180)") + ")", "kN", "along the fasteners", T / 1e3, "F_x", x, "F_z", z, "beta", q.Gamma); };
            if (T > 1)
            {
                double rd = one * ne * kc; Add(r, word + "pulled out", C(r, bolt ? "8.5.2" : "(8.40)", "(11.1)"), "kN", T / 1e3, rd / 1e3, double.IsNaN(one) ? "No value for the thread, the head or the steel of " + p.Id + " here." : "", false, s =>
                {
                    split(s); if (bolt) AxialWork(r, p, room, room, Math.Min(a.RhoK, b.RhoK), 90, 0, room, Math.Min(a.Fc90, b.Fc90), 0)(s); else { double w = HoldSteps(s, "F_ax.1", r, p, Used(r, p, thread, true), b.RhoK, epsB, "at the point"), u = upper > 0 ? HoldSteps(s, "F_ax.2", r, p, upper, a.RhoK, epsA, "in the strut") : 0, h = double.IsNaN(head) ? 0 : PullSteps(s, "F_ax.h", r, p, a.RhoK, a.Fc90, a.Lvl); Least(s, r, p, "min(F_ax.1, max(F_ax.2, F_ax.h))", new object[] { "F_ax.1", w, "F_ax.2", u, "F_ax.h", h }, one, null, 0); }
                    double m = ManySteps(s, r, p, n, true); Down(s, r, "F_ax.Rd", "n_ef*", "F_ax.Rk", one, rd / 1e3, "", "n_ef", m);
                }); used = T / rd;
            }
            double lone = Lone(r, p, n), row = q.Columns > 1 ? InRow(r, p, q.Columns, q.A1, 0, q.Predrilled1, LvlThick(a, b)) : 1, both = double.NaN;
            if (L > 1)
            {
                ShearInput i = new ShearInput { New = r.New, Joint = ShearJoint.TimberTimber, Kind = KindOf(p), D = Dia(r, p), T1 = least, T2 = pen, Rho1 = a.RhoK, Rho2 = b.RhoK, Angle1 = 90, Angle2 = 90, Eps1 = epsA, Eps2 = epsB, Lvl1 = a.Lvl, Lvl2 = b.Lvl, Fu = Fu(p), My = Bend(r, p), Predrilled = q.Predrilled1 }; ShearResult v = ConnectionMath.Shear(i); double rd = q.Rows * row * lone * v.Rk * kc, eta = L / rd;
                Add(r, word + "shear", C(r, "(8.6)", "(11.13)") + ", mode " + v.Mode, "kN", L / 1e3, rd / 1e3, "", false, s => { split(s); s("F_v.Ed = sqrt(F_x^2 + F_z^2 - F_a^2 + S^2)", "kN", "square to the fasteners; S sideways", L / 1e3, "F_x", Fx / 1e3, "F_z", Fz / 1e3, "F_a", along / 1e3, "S", side / 1e3); ShearSteps(s, r, p, i, null); double nn = q.Columns > 1 ? RowSteps(s, r, p, q.Columns, q.A1, 0, q.Predrilled1, LvlThick(a, b)) : 1; Down(s, r, "F_v.Rd", "k_1*n_r*n_ef*", "F_v.Rk", v.Rk, rd / 1e3, lone < 1 ? "k_1: a single one, 11.3.9.1(3)" : "", "k_1", lone, "n_r", q.Rows, "n_ef", nn); });
                if (T > 1 && !double.IsNaN(used)) { double pw = Power(r, p, v.Mode); both = Sum(used, eta, pw); Add(r, word + "pull and shear", Rule(r, pw), "", both, 1, "", false, SumWork(used, eta, pw, both, Rule(r, pw))); } used = Math.Max(used, double.IsNaN(both) ? eta : both);
            }
            // the wood of both members across their grain; x = 0 is the front of the notch
            double front = q.Step == StepKind.Heel ? q.Front1 - (wide - q.Depth1 / Math.Tan(g) - q.Depth1 * Math.Tan(g)) : q.Front1, toEnd = Math.Max(1, front + x0 + (q.HoldUpright ? 0 : least * sg)), into = pen * Math.Abs(ez), band = (q.Rows - 1) * q.A2;
            if (Fz > 1 && !bolt) Split(r, "Other member, lifted", Fz, Math.Min(b.Face, 2 * Used(r, p, thread, true) * Math.Tan(Math.PI / 12)), b.Into, into - (r.New ? p.D * Math.Abs(ez) : 0), kc, b, toEnd);
            Split(r, "Other member, sideways", side, into, b.Face, (b.Face + band) / 2, kc, b, toEnd); Split(r, "Strut, sideways", side, a.H, a.B, (a.B + band) / 2, kc, a, least / 2 * Math.Abs(ez) / sg);
            if (r.New && n > 1) Brittle(r, "Strut, pulled", a, N, 1, least, false, 0, q.Columns, q.Rows, q.A1, q.A2, least / 2 * Math.Abs(ez) / sg, bolt ? p.D + 1 : p.D, p.D, true);
            JointSpacing z1 = Gaps(r, p, Math.Max(a.RhoK, b.RhoK), 0, q.Predrilled1, a.Lvl || b.Lvl, false); double pull1 = p.Screw && T > 1 ? 1 : 0; string table = C(r, "Tables 8.2, 8.4, 8.6", "Tables 11.16, 11.22"); if (q.Columns > 1) Add(r, word + "along the strut, a1", table, "mm", Math.Max(z1.Along, 7 * p.D * pull1), q.A1, "", true); if (q.Rows > 1) Add(r, word + "across the strut, a2", table, "mm", Math.Max(z1.Across, 5 * p.D * pull1), q.A2, "", true);
            Add(r, word + "to the end of the strut, a3", table, "mm", N > 1 ? z1.EndLoaded : z1.EndFree, least / 2 * Math.Abs(ez) / sg, "", true); Add(r, word + "to the side, a4", table, "mm", Math.Max(side > 1 ? z1.EdgeLoaded : z1.EdgeFree, 4 * p.D * pull1), (Math.Min(a.B, b.Face) - (q.Rows - 1) * q.A2) / 2, "", true); if (p.Screw) Penetration(r, "Other member", p, pen);
            foreach (double y in Line(q.Rows, q.A2)) for (int c = 0; c < q.Columns; c++) { double x = x0 + c * step, l1 = path(x), at = wide - x; r.Pins.Add(new JointPin { P = new[] { at - ex * l1, y, -ez * l1 }, Q = new[] { at + ex * (bolt ? room : p.L - l1), y, ez * (bolt ? room : p.L - l1) }, D = p.D, Head = Head(p), HeadBoth = bolt, Use = used }); }
            if (bolt) r.Notes.Add("The washers need a level seat, cut square to the bolt.");
        }
        private static JointSpacing Gaps(JointResult r, Fastener f, double rho, double angle, bool drilled, bool lvl, bool steel) { return r.New ? ConnectionMath25.Spacing(KindOf(f), f.D, f.Inner, rho, drilled, lvl, steel) : Spacing(KindOf(f), f.D, rho, angle, drilled, f.Screw ? Effective(f) : f.D); }

        /// <summary>The smallest of the ways a screw lets go, down to F_ax,Rk or, in the new edition, F_ax,t,d. limit: a further one, such as buckling.</summary>
        private static double Least(WorkStep s, JointResult r, Fastener p, string wood, object[] v, double was, string limit, double most)
        {
            if (!r.New) { bool steel = limit == null && !double.IsNaN(p.Ftens) && Math.Abs(was - p.Ftens) < 1e-9; return s("F_ax.Rk = " + (steel ? "min(" + wood + ", f_tens.k)" : limit == null ? wood : "min(" + wood + ", " + limit + ")"), "N", "", was, v.Concat(new object[] { "f_tens.k", double.IsNaN(p.Ftens) ? 0 : p.Ftens, limit ?? "F_x", most }).ToArray()); }
            double t = limit == null ? TensionSteps(s, p) : 0; return s("F_ax.d = min(k_mod*" + wood + "/gamma_M, " + (limit == null ? "F_t.k/gamma_M2" : limit) + ")", "N", limit == null ? "(11.1)" : "(11.2)", was * r.Kc, v.Concat(new object[] { "k_mod", r.Kmod, "gamma_M", r.GammaM, "F_t.k", t, "gamma_M2", SteelTension, limit ?? "F_x", most * r.Kc }).ToArray());
        }

        // ------------------------------------------------------------------ forces sideways and pull beside shear

        private static double Little(JointForce f) { return 0.05 * Math.Sqrt(f.N * f.N + f.V * f.V) + 0.05; }
        /// <summary>A force sideways has no sign that the slope and turn of the members know, so both ways are checked where it matters.</summary>
        private static IEnumerable<JointForce> BothWays(JointInput q, JointForce f)
        {
            yield return f; if (Math.Abs(f.Side) > 0.001 && f.Layers == null && (Math.Abs(q.Skew) > 0.01 || Math.Abs(q.Slope2) > 0.01)) yield return new JointForce { Name = f.Name, Duration = f.Duration, N = f.N, V = f.V, Side = -f.Side, Twist = f.Twist, Moment = f.Moment };
        }
        /// <summary>Steel parts: what is sideways bends the steel; only a declared value covers that.</summary>
        private static void Sideways(JointInput q, JointForce f, JointResult r, bool strap)
        {
            double side = strap ? Math.Sqrt(f.V * f.V + f.Side * f.Side) : Math.Abs(f.Side); if (side <= Little(f)) return; bool splice = q.Kind == JointKind.SpliceBoards || q.Kind == JointKind.Splice || q.Kind == JointKind.SplicePlates; Add(r, "Connector: force sideways", "declared", "kN", side, q.DeclaredSide, double.IsNaN(q.DeclaredSide) ? splice ? "The splice bends about its weak axis. Enter a design value for it, or hold the joint sideways." : "Enter the design value sideways from the approval of the connector, or hold the member sideways." : "", false);
            if (double.IsNaN(q.DeclaredSide) || double.IsNaN(q.Declared) || splice) return; double main = strap ? Math.Max(0, f.N) : Math.Sqrt(f.V * f.V + f.N * f.N), a = main / q.Declared, b = side / q.DeclaredSide; if (main > 0.001) Add(r, "Connector: both directions together", "sum of squares", "", a * a + b * b, 1, "", false, SumWork(a, b, 2, a * a + b * b, "usual rule of the approvals"));
        }

        /// <summary>Members side by side that are pulled apart: the fasteners along their axis, and together with their shear.</summary>
        private static void Apart(JointInput q, JointResult r, Group g, double apart, double pen, double kc)
        {
            if (q.First.Screw || q.First.Nail) Rolling(r, "Receiving member", q.B.Upright ? q.Rows : q.Columns, q.B.Upright ? q.A2 : q.A1, q.B.Upright ? q.Columns : q.Rows, q.B.Upright ? q.A1 : q.A2, Used(r, q.First, Thread(q.First, pen), true), q.First.D);
            JointMember a = q.A, b = q.B; Fastener p = q.First; int n = g.At.Count; double thread = Thread(p, pen), one = p.Type == "Dowel" ? double.NaN : Axial(r, p, pen, thread, b.RhoK, 90, a.RhoK, Under(r, a, pen), Math.Min(a.Fc90, b.Fc90), 0, q.Predrilled1, a.Lvl), rd = one * Many(r, p, n, true) * kc; Action<WorkStep> way = AxialWork(r, p, pen, thread, b.RhoK, 90, a.RhoK, Under(r, a, pen), Math.Min(a.Fc90, b.Fc90), 0, q.Predrilled1, a.Lvl);
            Add(r, "Joint: pulled apart sideways", C(r, p.Type == "Bolt" ? "8.5.2" : "(8.23) to (8.40)", "(11.1)"), "kN", apart / 1e3, rd / 1e3, double.IsNaN(one) ? p.Type == "Dowel" ? "Dowels do not hold members together. Use bolts or screws." : "No value along the axis of " + p.Id + ", or too little of it in the wood." : "", false, UpliftWork(r, p, way, one, n, rd / 1e3)); if (double.IsNaN(rd)) return;
            double t = apart / rd, v = r.Rows.Where(x => !x.Distance && x.Row.Name.StartsWith("Joint: ") && !x.Row.Name.Contains("apart") && x.Row.Done).Select(x => x.Row.Eta).DefaultIfEmpty(0).Max(), pw = Power(r, p, g.Mode), sum = Sum(t, v, pw); Add(r, "Joint: shear and pull", Rule(r, pw), "", sum, 1, "", false, SumWork(t, v, pw, sum, Rule(r, pw))); for (int i = 0; i < g.Use.Length; i++) g.Use[i] = Math.Max(g.Use[i], sum);
        }

        /// <summary>Inclined screws: a force square to the upright plane they stand in is shear for all of them.</summary>
        private static void Across(JointInput q, JointForce f, JointResult r, int count, double half, double axial, double kc)
        {
            JointMember a = q.A, b = q.B; double side = Math.Abs(f.Side) * 1e3, spread = (q.Columns - 1) * q.A2, high = half * Math.Sin(q.Angle * Math.PI / 180); Split(r, "First member, sideways", side, high, a.B, (a.B + spread) / 2, kc, a, half * Math.Cos(q.Angle * Math.PI / 180) / 2); if (b.Upright) Split(r, "Receiving member, sideways", side, half * Math.Cos(q.Angle * Math.PI / 180), b.Face, (b.Face + spread) / 2, kc, b);
            SideShear(r, q, "Screws: force sideways", side, count, half, half, Math.Min(90, q.Angle), 90 - (q.B.Upright ? q.Angle : 0), axial, kc);
        }
        private static double AlongSide(JointInput q, JointResult r, double side, int count, double l1, double l2, double angle, double axial, double kc) { return SideShear(r, q, "Screws: force sideways", side, count, l1, l2, angle, angle, axial, kc); }
        /// <summary>Returns the use together with the force along the screws.</summary>
        private static double SideShear(JointResult r, JointInput q, string name, double side, int count, double t1, double t2, double eps1, double eps2, double axial, double kc)
        {
            Fastener p = q.First; JointMember a = q.A, b = q.B; ShearInput i = new ShearInput { New = r.New, Joint = ShearJoint.TimberTimber, Kind = FastenerKind.Screw, D = Dia(r, p), T1 = t1, T2 = t2, Rho1 = a.RhoK, Rho2 = b.RhoK, Angle1 = 90, Angle2 = 90, Eps1 = eps1, Eps2 = eps2, Lvl1 = a.Lvl, Lvl2 = b.Lvl, Fu = Fu(p), My = Bend(r, p), Predrilled = q.Predrilled1 }; ShearResult v = ConnectionMath.Shear(i);
            double alone = Lone(r, p, count), rd = count * alone * v.Rk * kc, eta = side / rd, pw = Power(r, p, v.Mode), sum = Sum(axial, eta, pw); Add(r, name, C(r, "(8.6)", "(11.13)") + ", mode " + v.Mode, "kN", side / 1e3, rd / 1e3, "", false, s => { double one = ShearSteps(s, r, p, i, null); Down(s, r, "F_v.Rd", "k_1*n*", "F_v.Rk", one, rd / 1e3, alone < 1 ? "k_1: a single one, 11.3.9.1(3)" : "", "k_1", alone, "n", count); });
            if (axial > 0) Add(r, name + " and along them", Rule(r, pw), "", sum, 1, "", false, SumWork(axial, eta, pw, sum, Rule(r, pw))); return axial > 0 ? sum : eta;
        }

        /// <summary>Screws pulled out of end grain, 11.3.12 with k_w of Table 11.2 at 0°.</summary>
        private static void OutOfEnd(JointInput q, JointResult r, double N, double shear, string mode, double pen, int n, double kc)
        {
            Fastener p = q.First; JointMember a = q.A, b = q.B; double thread = Thread(p, pen), head = HeadOn(r, p, b), one = double.NaN; if (pen >= 10 * p.D && !double.IsNaN(head)) one = Math.Min(Math.Min(Hold(r, p, thread, a.RhoK, 0, true), head), Tension(r, p)); double rd = one * Many(r, p, n, true) * kc, t = N / rd;
            Add(r, "First member pulled away", "(11.1), k_w 0.3 in end grain", "kN", N / 1e3, rd / 1e3, double.IsNaN(one) ? "Less than 10 d in the end grain, or no value for the head of " + p.Id + "." : "", false, s => { double w = HoldSteps(s, "F_ax.1", r, p, Used(r, p, thread, true), a.RhoK, 0, "end grain"), h = PullSteps(s, "F_ax.h", r, p, b.RhoK, b.Fc90, b.Lvl); Least(s, r, p, "min(F_ax.1, F_ax.h)", new object[] { "F_ax.1", w, "F_ax.h", h }, one, null, 0); double m = ManySteps(s, r, p, n, true); Down(s, r, "F_ax.Rd", "n_ef*", "F_ax.d", one, rd / 1e3, "", "n_ef", m); });
            if (!double.IsNaN(t) && shear > 0) { double pw = Power(r, p, mode), sum = Sum(t, shear, pw); Add(r, "Fasteners in end grain: shear and pull", Rule(r, pw), "", sum, 1, "", false, SumWork(t, shear, pw, sum, Rule(r, pw))); }
        }

        /// <summary>Smallest distances of a screw that works along its axis, Table 8.6 or 11.22: a1, a2, to the side.</summary>
        private static double[] Pull(JointResult r, Fastener p, bool drilled, double a1 = 0) { return r.New && drilled && p.Inner > 6 ? new[] { 5 * p.D, a1 > 0 ? Math.Max(2.5 * p.D, 25 * p.D * p.D / a1) : a1 == 0 ? 5 * p.D : 2.5 * p.D, 2 * p.D } : new[] { 7 * p.D, 5 * p.D, 4 * p.D }; }

        // ------------------------------------------------------------------ members that are pulled

        private static void Pulled25(JointInput q, JointMember a, double N, double k, bool inside, bool through, bool strap, double t, string who, JointResult r)
        {
            Fastener p = q.First; double hole = p.Type == "Bolt" ? p.D + 1 : p.D; if (through) Net(r, who + ": net section", N, (a.B - (inside ? q.Steel : 0)) * (a.H - q.Rows * hole), a, k); Brittle(r, who, a, N, inside || !through && !strap ? 2 : 1, t, through && !inside && !strap, q.Steel, q.Columns, q.Rows, q.A1, q.A2, q.A3, hole, p.D, through);
        }
        /// <summary>A member on through bolts that is pulled towards its end.</summary>
        private static void Torn(JointResult r, JointLayer l, List<int> stack, List<JointLayer> all, double[] u, double[] w, double N, double hole, double d)
        {
            List<List<int>> lines = new List<List<int>>(); foreach (int i in Enumerable.Range(0, w.Length).OrderBy(i => w[i])) { if (lines.Count == 0 || w[i] - w[lines[lines.Count - 1][0]] > d / 2) lines.Add(new List<int>()); lines[lines.Count - 1].Add(i); }
            int n0 = lines.Min(x => x.Count); double a1 = n0 < 2 ? 0 : lines.Select(x => { double[] s = x.Select(i => u[i]).OrderBy(v => v).ToArray(); return Enumerable.Range(1, s.Length - 1).Min(i => s[i] - s[i - 1]); }).Min(), a2 = lines.Count < 2 ? 0 : Enumerable.Range(1, lines.Count - 1).Min(i => w[lines[i][0]] - w[lines[i - 1][0]]); int me = all.IndexOf(l); bool inner = stack[0] != me && stack[stack.Count - 1] != me; Brittle(r, l.Name, l.M, N, l.Pieces, l.M.B, inner, 0, n0, lines.Count, a1, a2, l.End, hole, d, true, inner && stack.Count > 3);
        }

        /// <summary>What is left of the step joint: net section of the chord and the end of the strut.</summary>
        private static void StepRest(JointInput q, double S, double k, JointResult r)
        {
            JointMember a = q.A, b = q.B; double rad = q.Gamma * Math.PI / 180, cg = Math.Cos(rad), w = Math.Min(a.B, b.Face), h = b.Into, hs = a.H, H = S * cg, deep = q.Step == StepKind.Double ? q.Depth2 : q.Depth1, net = h - deep, ft = b.Ft * k / b.GammaM, fm = b.Fm * k / b.GammaM * SizeFactor(b, h), fms = a.Fm * k / a.GammaM, use = H / (w * net) / ft + H * deep / 2 / (w * net * net / 6) / fm;
            Add(r, "Receiving member: net section, tension and bending", "(8.24)", "", use, 1, double.IsNaN(b.Ft) || double.IsNaN(b.Fm) ? "The material has no f_t,0,k or f_m,k." : "", false, StepNetWork(r, b, H, deep, w, net, h, use)); bool front = q.Step != StepKind.Heel; double e1 = front ? (hs - q.Depth1) / 2 : (hs - q.Depth1 / cg) / 2, e = q.Step == StepKind.Double ? Math.Max(Math.Abs(e1), Math.Abs((hs - q.Depth2 / cg) / 2)) : Math.Abs(e1), end = Math.Pow(S / (w * hs) / (a.Fc * k / a.GammaM), 2) + S * e / (w * hs * hs / 6) / fms;
            Add(r, "Strut at its end, compression and bending", "(8.26)", "", end, 1, double.IsNaN(a.Fm) || double.IsNaN(a.Fc) ? "The material has no f_c,0,k or f_m,k." : "", false, StrutWork(r, a, S, w, hs, e, end)); r.Notes.Add("Step joint by EN 1995-1-1:2025, 11.11.1. The chord is taken to pull with the force of the strut alone; its own force and bending come on top. Buckling of the strut is not checked.");
        }

        /// <summary>What the check had to assume, said once.</summary>
        private static void Assumed(JointInput q, JointResult r)
        {
            if (!r.New) return; if (r.Rows.Any(x => x.Row.Name.StartsWith("Receiving member") && x.Row.Name.EndsWith("splitting")) && double.IsNaN(q.EndB) && double.IsNaN(q.NextAt)) r.Notes.Add("Splitting of the receiving member is that of one joint alone, far from its end. Closer to the end than its depth, or with the next joint within 8 times its depth, enter these distances.");
            if (q.Kind == JointKind.Along && r.Rows.Any(x => x.Row.Name.StartsWith("Screw")) && q.A1 > 0) r.Notes.Add("Splitting by a force that pulls the members apart is not checked.");
            foreach (Fastener p in new[] { q.First, q.Second }.Where(p => p != null).Distinct())
            {
                if (p.Screw && double.IsNaN(p.Fu) && (double.IsNaN(p.My) || double.IsNaN(p.Ftens))) r.Notes.Add(p.Id + ": f_u of a hardened screw, 920 N/mm², is taken from Table 11.3."); if (p.Screw && double.IsNaN(p.DInner)) r.Notes.Add(p.Id + ": core diameter " + p.Inner.ToString("0.0") + " mm by 11.2.3.6."); if (p.Screw && double.IsNaN(p.LThread)) r.Notes.Add(p.Id + ": thread length not known, 60 % of what is in the member at the point is counted.");
            }
            if (new[] { q.A, q.B }.Any(m => m != null && m.Lvl)) r.Notes.Add("LVL: taken with parallel veneers and fasteners in the wide face; distances are those of the edge face, which are larger."); if (new[] { q.A, q.B }.Any(m => m != null && m.Lvl) && q.ServiceClass == 4) Add(r, "Service class", "Table 5.4", "", 1, double.NaN, "LVL is not for service class 4.", false);
        }

        // ------------------------------------------------------------------ slip

        /// <summary>K_ser of a group, N/mm: Table 7.1 of 2004; or Table 11.12 with (11.26), at most six in a row, and half across the grain.</summary>
        private static double Stiffness(JointResult r, Fastener p, double rho1, double rho2, bool drilled, bool steel, int planes, int inRow, int rows, double angle)
        {
            if (!r.New) return p.Kser2004(rho1, rho2, drilled) * (steel ? 2 : 1) * planes * inRow * rows; double t = Math.Abs(angle) % 180; if (t > 90) t = 180 - t; return p.Kser(rho1, rho2) * (steel ? 2 : 1) * planes * Math.Min(6, inRow) * rows * (1 - t / 180);
        }
    }
}
