using System;
using System.Collections.Generic;
using System.Linq;

namespace AxisVM_plugin.Core
{
    /// <summary>
    /// The formulas behind the checks of a joint, for the report. Each method gives the way to one row. A step in between has no value of the tool to be compared with
    /// (Open); the last one has, so a formula that is not the calculated one stops the report.
    /// </summary>
    public static partial class JointDesign
    {
        private const double Open = double.NaN;

        // ------------------------------------------------------------------ parts that several checks need

        private static string Dia(FastenerKind k) { return k == FastenerKind.Screw ? "d_ef" : "d"; }
        private static bool Thin(FastenerKind kind, double d) { return kind == FastenerKind.Screw ? d <= 6 : kind != FastenerKind.Bolt && kind != FastenerKind.Dowel && d <= 8; }

        /// <summary>Embedment strength of member i.</summary>
        private static double EmbedSteps(WorkStep s, string i, FastenerKind kind, double d, double rho, double angle, bool drilled)
        {
            string name = "f_h." + i + ".k = ", r = "rho_k." + i, D = Dia(kind); double was = ConnectionMath.Embedment(kind, d, rho, angle, drilled); if (Thin(kind, d)) return drilled ? s(name + "0.082*(1 - 0.01*" + D + ")*" + r, "N/mm²", "(8.16)", was, D, d, r, rho) : s(name + "0.082*" + r + "*" + D + "^(-0.3)", "N/mm²", "(8.15)", was, D, d, r, rho);
            if (Math.Abs(Math.Sin(angle * Math.PI / 180)) < 1e-6) return s(name + "0.082*(1 - 0.01*" + D + ")*" + r, "N/mm²", "(8.32)", was, D, d, r, rho); double k90 = s("k_90 = 1.35 + 0.015*" + D, "", "(8.33), softwood", Open, D, d);
            return s(name + "0.082*(1 - 0.01*" + D + ")*" + r + "/(k_90*sin(alpha_" + i + "*pi/180)^2 + cos(alpha_" + i + "*pi/180)^2)", "N/mm²", "(8.31), α in degrees", was, D, d, r, rho, "k_90", k90, "alpha_" + i, angle);
        }

        /// <summary>Diameter that counts and yield moment.</summary>
        private static void PinSteps(WorkStep s, Fastener f)
        {
            if (f.Screw) s("d_ef = 1.1*d_1", "mm", "8.7.1(3)", Effective(f), "d_1", f.DInner); if (!double.IsNaN(f.My)) { s("M_y.Rk = M_y.decl", "Nmm", "declared", f.My, "M_y.decl", f.My); return; }
            string D = Dia(KindOf(f)); s("M_y.Rk = 0.3*f_u*" + D + "^2.6", "Nmm", f.Type == "Bolt" || f.Type == "Dowel" ? "(8.30)" : "(8.14)", Bending(f), "f_u", f.Fu, D, Effective(f));
        }

        /// <summary>One fastener in one shear plane, all modes with the rope effect, down to F_v,Rk.</summary>
        private static double ShearSteps(WorkStep s, JointResult j, Fastener f, ShearInput i, Action<WorkStep> rope)
        {
            if (i.New) return Shear25Steps(s, j, f, i, rope);
            ShearResult r = ConnectionMath.Shear(i); PinSteps(s, f); string D = Dia(i.Kind); double d = i.D, M = r.My, limit = ConnectionMath.RopeLimit(i.Kind), fax = Math.Max(0, i.FaxRk); bool tied = limit > 0 && fax > 0, timber = i.Joint == ShearJoint.TimberTimber || i.Joint == ShearJoint.TimberTimberTimber, outside = i.Joint == ShearJoint.SteelOutside; double f1 = 0, f2 = 0;
            if (!outside) f1 = EmbedSteps(s, "1", i.Kind, d, i.Rho1, i.Angle1, i.Predrilled); if (timber || outside) f2 = EmbedSteps(s, "2", i.Kind, d, i.Rho2, i.Angle2, i.Predrilled); double b = timber ? s("beta = f_h.2.k/f_h.1.k", "", "(8.8)", Open, "f_h.1.k", f1, "f_h.2.k", f2) : 0; if (tied && rope != null) rope(s);
            List<string> names = new List<string>(); List<object> found = new List<object>();
            Action<string, string, string, bool, object[]> mode = (key, formula, clause, pulls, more) =>
            {
                string n = "F_" + key; double v = s(n + " = " + formula, "N", clause, Open, new object[] { D, d, "M_y.Rk", M, "f_h.1.k", f1, "f_h.2.k", f2, "beta", b, "t_1", i.T1, "t_2", i.T2 }.Concat(more ?? new object[0]).ToArray());
                if (pulls && tied) { v = s(n + ".r = " + n + " + min(" + limit.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "*" + n + ", F_ax.Rk/4)", "N", "8.2.2(2), rope effect", Open, n, v, "F_ax.Rk", fax); n += ".r"; } names.Add(n); found.Add(n); found.Add(v);
            };
            Func<string, double, double> least = (name, was) => { double v = names.Count == 1 ? s(name + " = " + names[0], "N", "", was, found.ToArray()) : s(name + " = min(" + string.Join(", ", names) + ")", "N", "", was, found.ToArray()); names.Clear(); found.Clear(); return v; };
            if (timber)
            {
                string hinge = "1.05*f_h.1.k*t_1*" + D + "/(2 + beta)*(sqrt(2*beta*(1 + beta) + 4*beta*(2 + beta)*M_y.Rk/(f_h.1.k*" + D + "*t_1^2)) - beta)", both = "1.15*sqrt(2*beta/(1 + beta))*sqrt(2*M_y.Rk*f_h.1.k*" + D + ")";
                if (i.Joint == ShearJoint.TimberTimber)
                {
                    mode("a", "f_h.1.k*t_1*" + D, "(8.6a)", false, null); mode("b", "f_h.2.k*t_2*" + D, "(8.6b)", false, null); mode("c", "f_h.1.k*t_1*" + D + "/(1 + beta)*(sqrt(beta + 2*beta^2*(1 + t_2/t_1 + (t_2/t_1)^2) + beta^3*(t_2/t_1)^2) - beta*(1 + t_2/t_1))", "(8.6c)", true, null); mode("d", hinge, "(8.6d)", true, null);
                    mode("e", "1.05*f_h.1.k*t_2*" + D + "/(1 + 2*beta)*(sqrt(2*beta^2*(1 + beta) + 4*beta*(1 + 2*beta)*M_y.Rk/(f_h.1.k*" + D + "*t_2^2)) - beta)", "(8.6e)", true, null); mode("f", both, "(8.6f)", true, null);
                }
                else { mode("g", "f_h.1.k*t_1*" + D, "(8.7g)", false, null); mode("h", "0.5*f_h.2.k*t_2*" + D, "(8.7h)", false, null); mode("j", hinge, "(8.7j)", true, null); mode("k", both, "(8.7k)", true, null); }
                return least("F_v.Rk", r.Rk);
            }
            string e = outside ? "f_h.2.k" : "f_h.1.k", t = outside ? "t_2" : "t_1", one = e + "*" + t + "*" + D + "*(sqrt(2 + 4*M_y.Rk/(" + e + "*" + D + "*" + t + "^2)) - 1)", soft = "1.15*sqrt(2*M_y.Rk*" + e + "*" + D + ")", stiff = "2.3*sqrt(M_y.Rk*" + e + "*" + D + ")";
            if (i.Joint == ShearJoint.SteelInside) { mode("f", e + "*" + t + "*" + D, "(8.11f)", false, null); mode("g", one, "(8.11g)", true, null); mode("h", stiff, "(8.11h)", true, null); return least("F_v.Rk", r.Rk); }
            double w = (i.Steel - 0.5 * d) / (0.5 * d), a = 0, c = 0; string last = w <= 0 || w >= 1 ? "F_v.Rk" : ""; if (w < 1) { if (outside) { mode("j", "0.5*" + e + "*" + t + "*" + D, "(8.12j), thin plate", false, null); mode("k", soft, "(8.12k)", true, null); } else { mode("a", "0.4*" + e + "*" + t + "*" + D, "(8.9a), thin plate", false, null); mode("b", soft, "(8.9b)", true, null); } a = least(last.Length > 0 ? last : "F_thin", last.Length > 0 ? r.Rk : Open); }
            if (w > 0) { if (outside) { mode("l", "0.5*" + e + "*" + t + "*" + D, "(8.13l), thick plate", false, null); mode("m", stiff, "(8.13m)", true, null); } else { mode("c", one, "(8.10c), thick plate", true, null); mode("d", stiff, "(8.10d)", true, null); mode("e", e + "*" + t + "*" + D, "(8.10e)", false, null); } c = least(last.Length > 0 ? last : "F_thick", last.Length > 0 ? r.Rk : Open); }
            return last.Length > 0 ? r.Rk : s("F_v.Rk = F_thin + (t_s - 0.5*" + D + ")/(0.5*" + D + ")*(F_thick - F_thin)", "N", "8.2.3(1)", r.Rk, "F_thin", a, "F_thick", c, "t_s", i.Steel, D, d);
        }

        /// <summary>Withdrawal of the thread, as ConnectionMath.Withdrawal.</summary>
        private static double HoldSteps(WorkStep s, string name, JointResult r, Fastener f, double lef, double rho, double angle, string where)
        {
            if (r.New) return Hold25Steps(s, name, r, f, lef, rho, angle, where);
            double fax = double.IsNaN(f.Fax) ? 0 : f.Fax, ra = double.IsNaN(f.RhoA) ? 350 : f.RhoA, was = ConnectionMath.Withdrawal(f.D, f.DInner, lef, rho, angle, fax, ra); bool square = Math.Abs(angle - 90) < 1e-9; string turn = square ? "" : "/(1.2*cos(alpha*pi/180)^2 + sin(alpha*pi/180)^2)"; if (where.Length > 0) where = ", " + where;
            if (fax > 0) return s(name + " = f_ax.k*d*l_ef" + turn + "*(rho_k/rho_a)^0.8", "N", "(8.40a)" + where, was, "f_ax.k", fax, "d", f.D, "l_ef", lef, "rho_k", rho, "rho_a", ra, "alpha", angle);
            double own = s("f_ax.k = 0.52*d^(-0.5)*l_ef^(-0.1)*rho_k^0.8", "N/mm²", "(8.39)", Open, "d", f.D, "l_ef", lef, "rho_k", rho); return s(name + " = f_ax.k*d*l_ef*min(d/8, 1)" + turn, "N", "(8.38)" + where, was, "f_ax.k", own, "d", f.D, "l_ef", lef, "alpha", angle);
        }
        private static double PullSteps(WorkStep s, string name, JointResult r, Fastener f, double rho, double fc90, bool lvl) { if (r.New) return Head25Steps(s, name, f, rho, fc90, lvl); double ra = double.IsNaN(f.RhoA) ? 350 : f.RhoA; return s(name + " = f_head.k*d_h^2*(rho_k/rho_a)^0.8", "N", "(8.40b), head", ConnectionMath.PullThrough(f.DHead, f.Fhead, rho, ra), "f_head.k", f.Fhead, "d_h", f.DHead, "rho_k", rho, "rho_a", ra); }

        /// <summary>The resistance along the axis of one fastener, as Axial.</summary>
        private static Action<WorkStep> AxialWork(JointResult r, Fastener f, double pen, double thread, double rhoPoint, double angle, double rhoHead, double headThickness, double fc90, double steel, bool drilled = false, bool lvl = false)
        {
            return s =>
            {
                if (r.New) { Axial25Steps(s, r, f, pen, thread, rhoPoint, angle, rhoHead, headThickness, fc90, steel, drilled, lvl); return; } double was = Axial(r, f, pen, thread, rhoPoint, angle, rhoHead, headThickness, fc90, steel); if (double.IsNaN(was)) return; bool onSteel = double.IsNaN(rhoHead);
                if (f.Nail)
                {
                    bool smooth = f.Shank == "smooth"; double fax = !double.IsNaN(f.Fax) ? f.Fax : s("f_ax.k = 20*10^(-6)*rho_k^2", "N/mm²", "(8.25)", Open, "rho_k", rhoPoint), pull = s("F_ax.p = f_ax.k*d*t_pen", "N", "withdrawal", Open, "f_ax.k", fax, "d", f.D, "t_pen", pen), k = smooth ? pen >= 12 * f.D ? 1 : Math.Max(0, pen / (4 * f.D) - 2) : pen >= 8 * f.D ? 1 : Math.Max(0, pen / (2 * f.D) - 3);
                    if (onSteel) { s("F_ax.Rk = k_pen*F_ax.p", "N", "8.3.2(7), penetration", was, "k_pen", k, "F_ax.p", pull); return; } double fh = !double.IsNaN(f.Fhead) ? f.Fhead : s("f_head.k = 70*10^(-6)*rho_k^2", "N/mm²", "(8.26)", Open, "rho_k", rhoHead);
                    double head = s("F_ax.h = " + (smooth ? "f_ax.k*d*t + " : "") + "f_head.k*d_h^2", "N", "head", Open, "f_ax.k", fax, "d", f.D, "t", headThickness, "f_head.k", fh, "d_h", f.DHead); s("F_ax.Rk = k_pen*min(F_ax.p, F_ax.h)", "N", smooth ? "(8.24)" : "(8.23)", was, "k_pen", k, "F_ax.p", pull, "F_ax.h", head); return;
                }
                if (f.Screw) { double a = HoldSteps(s, "F_ax.p", r, f, thread, rhoPoint, angle, "point"); if (onSteel) s("F_ax.Rk = min(F_ax.p, f_tens.k)", "N", "", was, "F_ax.p", a, "f_tens.k", f.Ftens); else s("F_ax.Rk = min(F_ax.p, F_ax.h, f_tens.k)", "N", "", was, "F_ax.p", a, "F_ax.h", PullSteps(s, "F_ax.h", r, f, rhoHead, fc90, false), "f_tens.k", f.Ftens); return; }
                double area = StressArea(f.D), washer = onSteel ? Math.Min(12 * steel, 4 * f.D) : f.DHead, t = s("F_t.Rk = 0.9*f_u*A_s", "N", "bolt", Open, "f_u", f.Fu, "A_s", area), c = s("F_c.90.Rk = 3*f_c.90.k*pi/4*(d_w^2 - (d + 1)^2)", "N", "8.5.2, washer", Open, "f_c.90.k", fc90, "d_w", washer, "d", f.D); s("F_ax.Rk = min(F_t.Rk, F_c.90.Rk)", "N", "", was, "F_t.Rk", t, "F_c.90.Rk", c);
            };
        }
        private static Action<WorkStep> RopeWork(JointResult r, Fastener f, double pen, double thread, JointMember point, JointMember head, double steel, bool drilled = false) { return AxialWork(r, f, pen, thread, point.RhoK, 90, head == null ? double.NaN : head.RhoK, Under(r, head, pen), point.Fc90, steel, drilled, head != null && head.Lvl); }

        /// <summary>n_ef of a row, as ConnectionMath.RowNumber.</summary>
        private static double RowSteps(WorkStep s, JointResult r, Fastener f, int n, double a1, double angle, bool drilled, double thick)
        {
            FastenerKind kind = KindOf(f); double d = Dia(r, f), outer = f.D, was = InRow(r, f, n, a1, angle, drilled, thick); if (n <= 1) return n;
            if (r.New && (f.Nail || f.Screw && f.D < 12)) { double k = ConnectionMath25.ThinRow(a1 / f.D, drilled); return s("n_ef = min(n*k_ef, n^k_ef)", "", "Table 11.10, k_ef at a_1 = " + (a1 / outer).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " d", was, "n", n, "k_ef", k); }
            if (r.New) return s("n_ef = min(n, n^0.9*(" + (thick > 0 ? "t*a_1/(50*d^2)" : "a_1/(13*d)") + ")^0.25)", "", "Table 11.10 " + (thick > 0 ? "(7)" : "(6)"), was, "n", n, "a_1", a1, "d", outer, "t", thick);
            if (Thin(kind, d)) return s("n_ef = n^k_ef", "", "(8.17), Table 8.1 at a_1 = " + (a1 / outer).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " d", was, "n", n, "k_ef", Math.Log(was) / Math.Log(n));
            double t = Math.Abs(angle) % 180; if (t > 90) t = 180 - t; if (t < 1e-9) return s("n_ef = min(n, n^0.9*(a_1/(13*d))^0.25)", "", "(8.34)", was, "n", n, "a_1", a1, "d", outer); double along = s("n_ef.0 = min(n, n^0.9*(a_1/(13*d))^0.25)", "", "(8.34)", Open, "n", n, "a_1", a1, "d", outer); return s("n_ef = n_ef.0 + (n - n_ef.0)*alpha/90", "", "8.5.1.1(4)", was, "n", n, "n_ef.0", along, "alpha", t);
        }

        private static double Down(WorkStep s, JointResult r, string left, string factor, string symbol, double value, double was, string clause, params object[] more) { if (r.New) { string n = symbol.Replace(".Rk", ".d"); return s(left + " = " + factor + n + "/1000", "kN", clause, was, new object[] { n, value * r.Kc }.Concat(more).ToArray()); } return s(left + " = " + factor + "k_mod*" + symbol + "/(gamma_M*1000)", "kN", clause, was, new object[] { "k_mod", r.Kmod, "gamma_M", r.GammaM, symbol, value }.Concat(more).ToArray()); }

        // ------------------------------------------------------------------ a group in shear

        private sealed partial class Group
        {
            public Action<WorkStep> FaxWork; /// <summary>N on a hanger, of which its seat takes the share of two nails; 0: no hanger.</summary>
            public double Hung;

            private double CapSteps(WorkStep s, JointResult r, ShearInput i)
            {
                double a = ShearSteps(s, r, F, i, FaxWork); if (Inner <= 0) return a; string n = r.New ? "F_v.d" : "F_v.Rk"; double c = r.New ? r.Kc : 1; double x = s("F_out = " + n, "N", "outer planes: t_1 beside a plate", a * c, n, a * c), b = ShearSteps(s, r, F, Between(i), FaxWork), y = s("F_in = " + n, "N", "inner planes: t_2 between the plates", b * c, n, b * c); return s(n + " = (F_out + F_in)/2", "N", "mean of the four planes", (a + b) / 2 * c, "F_out", x, "F_in", y) / c;
            }

            private Action<WorkStep> WorstWork(int i, double cx, double cz, double polar, double res, JointResult r)
            {
                return s =>
                {
                    if (Hung != 0) s("F_z = V*n_j/(n_j + 2)", "kN", "G.3.5(3), seat as 2 nails", Fz / 1e3, "V", Hung / 1e3, "n_j", 2 * At.Count); int n = At.Count; double ed = Math.Sqrt(X[i] * X[i] + Z[i] * Z[i]) / 1e3; if (polar > 0 && Math.Abs(M) > 1)
                    {
                        double x = s("F_x.i = F_x/n - 1000*M*z_i/I_p", "kN", "I_p = Σ r² in mm²", X[i] / 1e3, "F_x", Fx / 1e3, "n", n, "M", M / 1e6, "z_i", At[i][1] - cz, "I_p", polar), z = s("F_z.i = F_z/n + 1000*M*x_i/I_p", "kN", "", Z[i] / 1e3, "F_z", Fz / 1e3, "n", n, "M", M / 1e6, "x_i", At[i][0] - cx, "I_p", polar); s("F_v.Ed = sqrt(F_x.i^2 + F_z.i^2)", "kN", "", ed, "F_x.i", x, "F_z.i", z);
                    }
                    else s("F_v.Ed = sqrt(F_x^2 + F_z^2)/n", "kN", "", ed, "F_x", Fx / 1e3, "F_z", Fz / 1e3, "n", n);
                    double one = CapSteps(s, r, Input(Angle(X[i], Z[i], Up1), Angle(X[i], Z[i], Up2))), alone = Lone(r, F, n); Down(s, r, "F_v.Rd", (alone < 1 ? "k_1*" : "") + (Planes > 1 ? "n_v*" : ""), "F_v.Rk", one, res / 1e3, (Planes > 1 ? "n_v shear planes" : "") + (alone < 1 ? (Planes > 1 ? ", " : "") + "k_1: a single one, 11.3.9.1(3)" : ""), "n_v", Planes, "k_1", alone);
                };
            }

            private Action<WorkStep> RowWork(int[] row, bool up, double pitch, int count, ShearInput one, double most, double rd, bool same, JointResult r)
            {
                return s =>
                {
                    double[] v = row.Select(i => Math.Abs(up ? Z[i] : X[i]) / 1e3).ToArray(); if (v.Length <= 6) s("F_row.Ed = " + string.Join(" + ", v.Select((x, k) => "F_" + (k + 1))), "kN", "along the grain", most / 1e3, v.SelectMany((x, k) => new object[] { "F_" + (k + 1), x }).ToArray()); else s("F_row.Ed = n*F_mean", "kN", "along the grain", most / 1e3, "n", v.Length, "F_mean", v.Average());
                    double ne = RowSteps(s, r, F, count, pitch, 0, Predrilled, LvlThick(M1, M2)), rk = same ? r.New ? s("F_v.0.d = F_v.d", "N", "as for the most loaded one", Cap(one).Rk * r.Kc, "F_v.d", Cap(one).Rk * r.Kc) / r.Kc : s("F_v.0.Rk = F_v.Rk", "N", "as for the most loaded one", Cap(one).Rk, "F_v.Rk", Cap(one).Rk) : CapSteps(s, r, one); string symbol = same ? "F_v.0.Rk" : "F_v.Rk"; Down(s, r, "F_row.Rd", "n_ef*" + (Planes > 1 ? "n_v*" : ""), symbol, rk, rd / 1e3, C(r, "(8.1)", "(11.21)"), "n_ef", ne, "n_v", Planes);
                };
            }
        }

        // ------------------------------------------------------------------ timber around the fasteners

        private static Action<WorkStep> SplitWork(JointResult r, double b, double h, double he, double was) { return s => s("F_90.Rd = 14*b*sqrt(h_e/(1 - h_e/h))*k_mod/(gamma_M*1000)", "kN", "(8.4)", was, "b", b, "h_e", he, "h", h, "k_mod", r.Kmod, "gamma_M", r.GammaM); }
        private static Action<WorkStep> NetWork(JointResult r, double area, JointMember m, double was) { return s => s("N_Rd = A_net*f_t.0.k*k_mod/(gamma_M*1000)", "kN", "(6.1), γ_M of the member", was, "A_net", area, "f_t.0.k", m.Ft, "k_mod", r.Kmod, "gamma_M", m.GammaM); }
        private static Action<WorkStep> NetWork(JointResult r, double wide, double h, int rows, double hole, JointMember m, double was) { return s => { double a = s("A_net = b_net*(h - n_r*d_0)", "mm²", "", Open, "b_net", wide, "h", h, "n_r", rows, "d_0", hole); NetWork(r, a, m, was)(s); }; }

        /// <summary>Annex A, for the modes that govern the fastener (two with a plate between thin and thick).</summary>
        private static Action<WorkStep> BlockWork(JointInput q, JointMember a, Group g, double t, double hole, string[] modes, bool inside, double w, double was, JointResult r)
        {
            return s =>
            {
                Fastener f = q.First; double lv = s("L_net.v = 2*((n_c - 1)*(a_1 - d_0) + a_3 - d_0/2)", "mm", "(A.4)", Open, "n_c", q.Columns, "a_1", q.A1, "d_0", hole, "a_3", q.A3), lt = s("L_net.t = (n_r - 1)*(a_2 - d_0)", "mm", "(A.5)", Open, "n_r", q.Rows, "a_2", q.A2, "d_0", hole), M = Bending(f), fh = 0; bool plug = false; Func<string, bool> full = m => g.Joint == ShearJoint.SteelOutside || (inside ? m == "f" : m == "e");
                if (modes.Any(m => !full(m) && !(m == "a" && !inside))) { PinSteps(s, f); fh = EmbedSteps(s, "1", KindOf(f), f.D, a.RhoK, 0, false); plug = true; } List<double> found = new List<double>();
                for (int k = 0; k < modes.Length; k++)
                {
                    string m = modes[k], left = modes.Length == 1 ? "F_bs.Rk" : k == 0 ? "F_bs.thin" : "F_bs.thick"; if (full(m)) { found.Add(s(left + " = max(1.5*L_net.t*t_1*f_t.0.k, 0.7*L_net.v*t_1*f_v.k)", "N", "(A.1), mode " + m, Open, "L_net.t", lt, "L_net.v", lv, "t_1", t, "f_t.0.k", a.Ft, "f_v.k", a.Fv)); continue; }
                    string way = !inside && m == "a" ? "0.4*t_1" : !inside && m == "b" ? "1.4*sqrt(M_y.Rk/(f_h.1.k*d))" : m == (inside ? "g" : "c") ? "t_1*(sqrt(2 + 4*M_y.Rk/(f_h.1.k*d*t_1^2)) - 1)" : "2*sqrt(M_y.Rk/(f_h.1.k*d))"; double ef = s("t_ef = " + way, "mm", way.StartsWith("0.4") || way.StartsWith("1.4") ? "(A.6)" : "(A.7), mode " + m, Open, "t_1", t, "d", f.D, "M_y.Rk", M, "f_h.1.k", plug ? fh : 1);
                    found.Add(s(left + " = max(1.5*L_net.t*t_1*f_t.0.k, 0.7*L_net.v/2*(L_net.t + 2*t_ef)*f_v.k)", "N", "(A.1), (A.3)", Open, "L_net.t", lt, "L_net.v", lv, "t_1", t, "t_ef", ef, "f_t.0.k", a.Ft, "f_v.k", a.Fv));
                }
                double rk = found.Count == 1 ? found[0] : s("F_bs.Rk = F_bs.thin + w_s*(F_bs.thick - F_bs.thin)", "N", "between thin and thick", Open, "F_bs.thin", found[0], "F_bs.thick", found[1], "w_s", w); Down(s, r, "F_bs.Rd", inside ? "2*" : "", "F_bs.Rk", rk, was, inside ? "both sides of the plate" : "");
            };
        }

        private static Action<WorkStep> Both(double first, double second, double was, string clause, bool line, string one = "eta_ax", string two = "eta_v") { return s => s(line ? "eta = " + one + " + " + two : clause == "(G.3)" ? "eta = sqrt(" + one + "^2 + " + two + "^2)" : "eta = " + one + "^2 + " + two + "^2", "", clause, was, one, first, two, second); }

        /// <summary>Pull on the fasteners in the face of the receiving member.</summary>
        private static Action<WorkStep> PullWork(JointResult r, Fastener p, int n, bool eachOne, Action<WorkStep> axial, double rk, double was, double moment, double zmax, double sum, double N, double pull)
        {
            return s =>
            {
                if (eachOne) s("F_ax.Ed = 1000*M*z_max/S_z + N/n", "kN", "G.3.5(4), S_z = Σ z² in mm²", pull / 1e3, "M", moment / 1e3, "z_max", zmax, "S_z", sum, "N", N / 1e3, "n", n); axial(s); double ne = ManySteps(s, r, p, n, false); bool less = p.Screw || r.New;
                if (eachOne) Down(s, r, "F_ax.Rd", less ? "n_ef/n*" : "", "F_ax.Rk", rk, was, "per fastener", "n_ef", ne, "n", n); else Down(s, r, "F_ax.Rd", less ? "n_ef*" : "n*", "F_ax.Rk", rk, was, "all fasteners", "n_ef", ne, "n", n);
            };
        }

        // ------------------------------------------------------------------ tenon, notch, bearing

        private static double NotchSteps(WorkStep s, string name, double kn, double h, double hef, double x, string clause = "(6.62), square notch") { double was = ConnectionMath.NotchFactor(kn, h, hef, x, 0); return hef >= h ? 1 : s(name + " = min(1, k_n/(sqrt(h)*(sqrt(h_ef/h*(1 - h_ef/h)) + 0.8*x/h*sqrt(h/h_ef - (h_ef/h)^2))))", "", clause, was, "k_n", kn, "h", h, "h_ef", hef, "x", x); }

        private static Action<WorkStep> TenonWork(JointInput q, JointResult r, double he, double kn, double x, double kh, double kv, double was)
        {
            return s =>
            {
                JointMember a = q.A; double kz = s(r.New && q.TenonH / he < 0.5 ? "k_z = h_t/h_e*(1 + 2*(h_t/h_e)^2)*(2 - h_e/h)" : "k_z = h_t/h_e*(1 + 2*(1 - h_t/h_e)^2)*(2 - h_e/h)", "", r.New ? "(11.109), the lower of the printed form and DIN NA.164" : "DIN NA.164", Open, "h_t", q.TenonH, "h_e", he, "h", a.H), kvn = NotchSteps(s, "k_v.n", kn, a.H, he, x); if (kvn >= 1) s("k_v.n = 1", "", "", 1); if (!a.Lvl && !r.New) s("k_v = 0.67", "", "k_cr, 6.1.7(2)", kv); else if (!a.Lvl) s("k_v = min(1, k_h*" + (a.Glulam ? "2.75" : "2.3") + "/f_v.k)", "", "", kv, "k_h", kh, "f_v.k", a.Fv);
                s("F_t.Rd = 2/3*b_t*h_e*k_v.n*k_z*k_v*f_v.k*k_mod/(gamma_M*1000)", "kN", "(11.108)", was, "b_t", q.TenonB, "h_e", he, "k_v.n", kvn, "k_z", kz, "k_v", kv, "f_v.k", a.Fv, "k_mod", r.Kmod, "gamma_M", r.GammaM);
            };
        }
        private static Action<WorkStep> TenonBearingWork(JointInput q, JointResult r, double fc, double was) { return s => { double l = s("l_ef = min(l_t + 30, 2*l_t)", "mm", "", Open, "l_t", q.TenonL); s("F_t.Rd = 1.7*b_t*l_ef*f_c.90.k*k_mod/(gamma_M*1000)", "kN", "(11.108)", was, "b_t", q.TenonB, "l_ef", l, "f_c.90.k", fc, "k_mod", r.Kmod, "gamma_M", r.GammaM); }; }
        private static Action<WorkStep> TenonSplitWork(JointInput q, JointResult r, double low, double was) { return s => { JointMember b = q.B; double c = b.Lvl ? 1 : b.Glulam ? 0.8 : 0.6; double kn = NearSteps(s, r, b.Glulam || b.Lvl ? low : b.Face); s("F_90.Rd = " + (kn < 1 ? "k_n*" : "") + "c_m*(0.05*rho_k + 2)*l_t*sqrt(h_e/(1 - h_e/h))*k_mod/(gamma_M*1000)", "kN", "(11.54)", was, "k_n", kn, "c_m", c, "rho_k", b.RhoK, "l_t", q.TenonL, "h_e", low, "h", b.Face, "k_mod", r.Kmod, "gamma_M", r.GammaM); }; }

        /// <summary>Pressure on an area: f k_mod / gamma_M A. factor: k_c,90 or 1.</summary>
        private static Action<WorkStep> PressWork(JointResult r, string strength, double f, double factor, double wide, double length, double gm, string clause, double was, Action<WorkStep> before = null)
        {
            return s => { if (before != null) before(s); s("F_c.Rd = " + (factor != 1 ? "k_c.90*" : "") + "b*l*" + strength + "*k_mod/(gamma_M*1000)", "kN", clause, was, "k_c.90", factor, "b", wide, "l", length, strength, f, "k_mod", r.Kmod, "gamma_M", gm); };
        }
        private static Action<WorkStep> AngleWork(double fc0, double fc90, double angle) { return s => s("f_c.alpha.k = f_c.0.k/(f_c.0.k/f_c.90.k*sin(alpha*pi/180)^2 + cos(alpha*pi/180)^2)", "N/mm²", "(6.16), α in degrees", AtAngle(fc0, fc90, angle), "f_c.0.k", fc0, "f_c.90.k", fc90, "alpha", angle); }
        private static Action<WorkStep> LengthWork(double rest, double behind, double was) { return s => s("l = l_b + min(30, l_b) + min(30, a, l_b)", "mm", "6.1.5(1)", was, "l_b", rest, "a", behind); }
        private static Action<WorkStep> ShearAtNotchWork(JointResult r, JointMember a, double hef, double x, double kcr, bool notched, double was)
        {
            return s => { double kv = notched ? NotchSteps(s, "k_v", a.Lvl ? 4.5 : a.Glulam ? 6.5 : 5, a.H, hef, x) : 1; bool less = notched && hef < a.H; s("V_Rd = " + (less ? "k_v*" : "") + "f_v.k*k_cr*b*h_ef/1.5*k_mod/(gamma_M*1000)", "kN", notched ? "(6.60)" : "(6.13)", was, "k_v", kv, "f_v.k", a.Fv, "k_cr", kcr, "b", a.B, "h_ef", hef, "k_mod", r.Kmod, "gamma_M", a.GammaM); };
        }
        private static Action<WorkStep> UpliftWork(JointResult r, Fastener p, Action<WorkStep> axial, double one, int n, double was) { return s => { axial(s); double ne = ManySteps(s, r, p, n, true); Down(s, r, "F_ax.Rd", "n_ef*", "F_ax.Rk", one, was, "", "n_ef", ne); }; }
        private static Action<WorkStep> SlideWork(JointResult r, JointInput q, ShearInput i, Action<WorkStep> axial, double was)
        {
            return s => { double one = ShearSteps(s, r, q.First, i, axial), ne = q.Columns > 1 ? RowSteps(s, r, q.First, q.Columns, q.A1, 0, q.Predrilled1, LvlThick(q.A, q.B)) : 1, alone = Lone(r, q.First, q.Rows * q.Columns); Down(s, r, "F_v.Rd", (alone < 1 ? "k_1*" : "") + "n_r*" + (q.Columns > 1 ? "n_ef*" : ""), "F_v.Rk", one, was, alone < 1 ? "k_1: a single one, 11.3.9.1(3)" : "", "k_1", alone, "n_r", q.Rows, "n_ef", ne); };
        }

        // ------------------------------------------------------------------ inclined screws

        private static Action<WorkStep> PairForceWork(double V, double N, double angle, bool pair, bool pressed, double was)
        {
            return s => { if (pair) s((pressed ? "C_Ed" : "T_Ed") + " = V/(2*sin(alpha*pi/180)) " + (pressed ? "-" : "+") + " N/(2*cos(alpha*pi/180))", "kN", "crossed pair", was, "V", V / 1e3, "N", N / 1e3, "alpha", angle); else s("T_Ed = abs(V)/sin(alpha*pi/180)", "kN", "α in degrees", was, "V", V / 1e3, "alpha", angle); };
        }
        /// <summary>One screw through two members: withdrawal at the point; thread or head on the other side.</summary>
        private static double ScrewSteps(WorkStep s, JointResult r, Fastener p, double atPoint, double atHead, JointMember point, JointMember head, double pAngle, double hAngle, string limit, double most, double was)
        {
            double a = HoldSteps(s, "F_ax.1", r, p, Used(r, p, atPoint, true), point.RhoK, pAngle, "at the point"), b = 0; string other = "F_ax.2"; bool thread = atHead > 0, plate = !double.IsNaN(HeadOn(r, p, head)); double t = thread ? HoldSteps(s, "F_ax.2", r, p, atHead, head.RhoK, hAngle, "at the head") : 0, h = plate ? PullSteps(s, "F_ax.h", r, p, head.RhoK, head.Fc90, head.Lvl) : 0;
            if (thread && plate) { other = "max(F_ax.2, F_ax.h)"; b = Math.Max(t, h); } else if (plate) other = "F_ax.h"; else if (!thread) return s("F_ax.Rk = 0", "N", "no thread and no head value", was); if (r.New) return Least(s, r, p, "min(F_ax.1, " + other + ")", new object[] { "F_ax.1", a, "F_ax.2", t, "F_ax.h", h }, was, limit, most); return s("F_ax.Rk = min(F_ax.1, " + other + (limit == null ? "" : ", " + limit) + ")", "N", "", was, "F_ax.1", a, "F_ax.2", t, "F_ax.h", h, limit ?? "F_x", most);
        }
        private static Action<WorkStep> ScrewsWork(JointResult r, Action<WorkStep> force, Fastener p, int n, double atPoint, double atHead, JointMember point, JointMember head, double pAngle, double hAngle, string limit, double most, double one, double was)
        {
            return s => { if (force != null) force(s); ScrewSteps(s, r, p, atPoint, atHead, point, head, pAngle, hAngle, limit, most, one); double ne = ManySteps(s, r, p, n, true); Down(s, r, "F_Rd", "n_ef*", r.New ? "F_ax.d" : "F_ax.Rk", one, was, "", "n_ef", ne); };
        }
        private static Action<WorkStep> SteelWork(JointResult r, Action<WorkStep> force, Fastener p, int n, double was, bool share = false) { return s => { if (force != null) force(s); if (r.New) { double t = TensionSteps(s, p), ns = ManySteps(s, r, p, n, true); s("F_t.Rd = " + (share ? "n_ef/n*" : "n_ef*") + "F_t.k/(gamma_M2*1000)", "kN", "(11.1)", was, "n_ef", ns, "n", n, "F_t.k", t, "gamma_M2", SteelTension); return; } double ne = s("n_ef = n^0.9", "", "(8.41)", Open, "n", n); Down(s, r, "F_t.Rd", share ? "n_ef/n*" : "n_ef*", "f_tens.k", p.Ftens, was, "(8.40c)", "n_ef", ne, "n", n); }; }

        // ------------------------------------------------------------------ along each other

        private static Action<WorkStep> AlongForceWork(JointInput q, JointForce f, double angle, bool straight, bool crossed, bool both, bool pressed, double was)
        {
            return s =>
            {
                double v = s("F_1.v = v_Ed*a_1/(1000*n_r)", "kN", "per screw or pair", Open, "v_Ed", Math.Abs(f.N), "a_1", q.A1, "n_r", q.Rows), p = s("F_1.p = p_Ed*a_1/(1000*n_r)", "kN", "pull per screw or pair", Open, "p_Ed", Math.Max(0, f.V), "a_1", q.A1, "n_r", q.Rows);
                if (straight) s("T_Ed = F_1.p", "kN", "", was, "F_1.p", p); else if (both) s((pressed ? "C_Ed" : "T_Ed") + " = F_1.v/(2*cos(alpha*pi/180)) " + (pressed ? "-" : "+") + " F_1.p/(2*sin(alpha*pi/180))", "kN", "crossed pair", was, "F_1.v", v, "F_1.p", p, "alpha", angle); else s("T_Ed = F_1.v/cos(alpha*pi/180)", "kN", "α in degrees", was, "F_1.v", v, "alpha", angle);
            };
        }
        private static Action<WorkStep> AlongHoldWork(JointResult r, Action<WorkStep> force, JointInput q, double in1, double in2, bool head, double angle, int n, string limit, double most, double hold, double was)
        {
            return s =>
            {
                force(s); Fastener p = q.First; string one = "F_ax.1"; double a = in1 > 0 ? HoldSteps(s, "F_ax.1", r, p, in1, q.A.RhoK, angle, "first member") : 0, h = head ? PullSteps(s, "F_ax.h", r, p, q.A.RhoK, q.A.Fc90, q.A.Lvl) : 0, b = HoldSteps(s, "F_ax.2", r, p, Used(r, p, in2, true), q.B.RhoK, angle, "second member"); if (head) one = in1 > 0 ? "max(F_ax.1, F_ax.h)" : "F_ax.h";
                if (r.New) Least(s, r, p, "min(" + one + ", F_ax.2)", new object[] { "F_ax.1", a, "F_ax.h", h, "F_ax.2", b }, hold, limit, most); double rk = r.New ? hold : s("F_ax.Rk = min(" + one + ", F_ax.2" + (limit == null ? "" : ", " + limit) + ")", "N", limit == null ? "" : "declared compression", hold, "F_ax.1", a, "F_ax.h", h, "F_ax.2", b, limit ?? "F_x", most), ne = ManySteps(s, r, p, n, true); Down(s, r, "F_Rd", "n_ef/n*", r.New ? "F_ax.d" : "F_ax.Rk", rk, was, "per screw", "n_ef", ne, "n", n);
            };
        }
        private static Action<WorkStep> AcrossWork(JointResult r, JointInput q, JointForce f, ShearInput i, int along, double was)
        {
            return s => { s("F_v.Ed = v_Ed*a_1/(1000*n_r)", "kN", "per screw", Open, "v_Ed", Math.Sqrt(f.N * f.N + f.Side * f.Side), "a_1", q.A1, "n_r", q.Rows); double one = ShearSteps(s, r, q.First, i, r.New ? (Action<WorkStep>)(k => k("F_ax.t.d = F_ax.min", "N", "smaller of both members and the steel, (11.1)", i.FaxRk * r.Kc, "F_ax.min", i.FaxRk * r.Kc)) : k => k("F_ax.Rk = F_ax.min", "N", "smaller of both members and the steel", i.FaxRk, "F_ax.min", i.FaxRk)), ne = RowSteps(s, r, q.First, along, q.A1, 0, q.Predrilled1, LvlThick(q.A, q.B)); Down(s, r, "F_v.Rd", "n_ef/n*", "F_v.Rk", one, was, "", "n_ef", ne, "n", along); };
        }

        // ------------------------------------------------------------------ end grain

        private static Action<WorkStep> EndGrainWork(JointResult r, JointInput q, ShearInput i, int n, int row, double was)
        {
            return s => { double one = ShearSteps(s, r, q.First, i, null); string third = r.New && q.First.Screw ? "*" : "/3*", clause = C(r, "8.3.1.2(4)", q.First.Screw ? "11.3.12(1)" : "11.3.12(2)"); if (row == 0) { Down(s, r, "F_v.Rd", "n" + third, "F_v.Rk", one, was, clause, "n", n); return; } double ne = RowSteps(s, r, q.First, row, q.B.Upright ? q.A1 : q.A2, 0, q.Predrilled1, LvlThick(q.B)); Down(s, r, "F_v.Rd", "n_l*n_ef" + third, "F_v.Rk", one, was, clause + ", n_l rows", "n_l", n / row, "n_ef", ne); };
        }

        // ------------------------------------------------------------------ step joint

        private static Action<WorkStep> FaceWork(JointInput q, JointResult r, double S, double share, bool front, double w, double t, double g, double was, double ed)
        {
            return s =>
            {
                JointMember a = q.A, b = q.B; double angle = front ? g / 2 : g; if (share < 1) s("F_Ed = c_1*S_Ed", "kN", "share of this face", ed, "c_1", share, "S_Ed", S / 1e3); AngleWork(b.Fc, b.Fc90, angle)(s); double f = s("f_d = f_c.alpha.k*k_mod/gamma_M", "N/mm²", "receiving member", Open, "f_c.alpha.k", AtAngle(b.Fc, b.Fc90, angle), "k_mod", r.Kmod, "gamma_M", b.GammaM);
                if (angle < g) { AngleWork(a.Fc, a.Fc90, angle)(s); double fa = s("f_d.s = f_c.alpha.k*k_mod/gamma_M", "N/mm²", "strut", Open, "f_c.alpha.k", AtAngle(a.Fc, a.Fc90, angle), "k_mod", r.Kmod, "gamma_M", a.GammaM); f = s("f_c.d = min(f_d, f_d.s)", "N/mm²", "", Open, "f_d", f, "f_d.s", fa); } else f = s("f_c.d = f_d", "N/mm²", "", Open, "f_d", f);
                s("F_Rd = b*t_v*f_c.d/(1000*cos(beta*pi/180)" + (front ? "^2" : "") + ")", "kN", front ? "β = γ/2" : "β = γ", was, "b", w, "t_v", t, "f_c.d", f, "beta", angle);
            };
        }
        private static Action<WorkStep> FrontWork(JointResult r, JointMember b, double cr, double w, double length, double t, double S, double share, double g, double was, double ed)
        {
            return s => { s("H_Ed = " + (share < 1 ? "c_1*" : "") + "S_Ed*cos(gamma*pi/180)", "kN", "along the member", ed, "c_1", share, "S_Ed", S / 1e3, "gamma", g); s("V_Rd = k_cr*b*min(l_v, 8*t_v)*f_v.k*k_mod/(gamma_M*1000)", "kN", "6.1.7", was, "k_cr", cr, "b", w, "l_v", length, "t_v", t, "f_v.k", b.Fv, "k_mod", r.Kmod, "gamma_M", b.GammaM); };
        }
        private static Action<WorkStep> StepNetWork(JointResult r, JointMember b, double H, double deep, double w, double net, double h, double was)
        {
            return s => { double ft = s("f_t.d = f_t.0.k*k_mod/gamma_M", "N/mm²", "", Open, "f_t.0.k", b.Ft, "k_mod", r.Kmod, "gamma_M", b.GammaM), fm = s("f_m.d = k_h*f_m.k*k_mod/gamma_M", "N/mm²", "", Open, "k_h", SizeFactor(b, h), "f_m.k", b.Fm, "k_mod", r.Kmod, "gamma_M", b.GammaM); s("eta = 1000*H_Ed/(b*h_n)/f_t.d + 1000*H_Ed*t_v/2/(b*h_n^2/6)/f_m.d", "", C(r, "(6.17)", "(8.24)"), was, "H_Ed", H / 1e3, "b", w, "h_n", net, "t_v", deep, "f_t.d", ft, "f_m.d", fm); };
        }
        private static Action<WorkStep> StrutWork(JointResult r, JointMember a, double S, double w, double hs, double e, double was)
        {
            return s => { double fc = s("f_c.d = f_c.0.k*k_mod/gamma_M", "N/mm²", "", Open, "f_c.0.k", a.Fc, "k_mod", r.Kmod, "gamma_M", a.GammaM), fm = s("f_m.d = f_m.k*k_mod/gamma_M", "N/mm²", "", Open, "f_m.k", a.Fm, "k_mod", r.Kmod, "gamma_M", a.GammaM); s("eta = (1000*S_Ed/(b*h_s)/f_c.d)^2 + 1000*S_Ed*e/(b*h_s^2/6)/f_m.d", "", C(r, "(6.19)", "(8.26)"), was, "S_Ed", S / 1e3, "b", w, "h_s", hs, "e", e, "f_c.d", fc, "f_m.d", fm); };
        }

        // ------------------------------------------------------------------ several members on through bolts

        private static Action<WorkStep> MemberBoltWork(JointResult r, FastenerKind kind, double d, JointMember m, double angle, double share, double was) { return s => { double f = r.New ? Embed25(s, "1", new ShearInput { Kind = kind, D = d }, m.RhoK, angle, 90, m.Lvl) : EmbedSteps(s, "1", kind, d, m.RhoK, angle, false); s("F_h.Rd = " + (share < 0.999999 ? "k_n*" : "") + "f_h.1.k*t*d*k_mod/(gamma_M*1000)", "kN", share < 0.999999 ? "per bolt, k_n = n_ef/n" : "per bolt", was, "k_n", share, "f_h.1.k", f, "t", m.B, "d", d, "k_mod", r.Kmod, "gamma_M", r.GammaM); }; }
        private static Action<WorkStep> PlaneWork(JointResult r, Fastener p, ShearInput i, bool only, bool out1, bool out2, double alone, double share, Action<WorkStep> rope, double rk, double was)
        {
            return s =>
            {
                if (only) ShearSteps(s, r, p, i, rope);
                else if (r.New) { Pin25(s, p); double g1 = Embed25(s, "1", i, i.Rho1, i.Angle1, 90, i.Lvl1), g2 = Embed25(s, "2", i, i.Rho2, i.Angle2, 90, i.Lvl2); ModeSteps(s, r, i, PlaneModes(i, out1, out2), g1, g2, i.T1, i.T2, i.My, rope, rk); }
                else
                {
                    PinSteps(s, p); double f1 = EmbedSteps(s, "1", i.Kind, i.D, i.Rho1, i.Angle1, i.Predrilled), f2 = EmbedSteps(s, "2", i.Kind, i.D, i.Rho2, i.Angle2, i.Predrilled), M = i.My, d = i.D, b = s("beta = f_h.2.k/f_h.1.k", "", "(8.8)", Open, "f_h.1.k", f1, "f_h.2.k", f2); List<string> names = new List<string> { "F_k" }; List<object> v = new List<object> { "F_k", s("F_k = 1.15*sqrt(2*beta/(1 + beta))*sqrt(2*M_y.Rk*f_h.1.k*d)", "N", "(8.7k)", Open, "beta", b, "M_y.Rk", M, "f_h.1.k", f1, "d", d) };
                    foreach (bool first in new[] { true, false }) { if (!(first ? out1 : out2)) continue; string n = first ? "1" : "2", c = "beta_" + n; double own = first ? b : 1 / b; own = first ? s("beta_1 = beta", "", "", Open, "beta", b) : s("beta_2 = 1/beta", "", "seen from the second member", Open, "beta", b); names.Add("F_j." + n); v.Add("F_j." + n); v.Add(s("F_j." + n + " = 1.05*f_h." + n + ".k*t_" + n + "*d/(2 + " + c + ")*(sqrt(2*" + c + "*(1 + " + c + ") + 4*" + c + "*(2 + " + c + ")*M_y.Rk/(f_h." + n + ".k*d*t_" + n + "^2)) - " + c + ")", "N", "(8.7j)", Open, "f_h." + n + ".k", first ? f1 : f2, "t_" + n, first ? i.T1 : i.T2, "d", d, c, own, "M_y.Rk", M)); }
                    double limit = ConnectionMath.RopeLimit(i.Kind), fax = Math.Max(0, i.FaxRk); bool tied = limit > 0 && fax > 0; double least = s((tied ? "F_J" : "F_v.Rk") + " = " + (names.Count > 1 ? "min(" + string.Join(", ", names) + ")" : names[0]), "N", "", tied ? Open : rk, v.ToArray()); if (tied) { if (rope != null) rope(s); s("F_v.Rk = F_J + min(" + limit.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "*F_J, F_ax.Rk/4)", "N", "8.2.2(2), rope effect", rk, "F_J", least, "F_ax.Rk", fax); }
                }
                Down(s, r, "F_v.Rd", share < 0.999999 ? "k_n*" : "", "F_v.Rk", rk, was, (share < 0.999999 ? "k_n = n_ef/n of the rows" : "per bolt") + (r.New && alone < 1 ? ", a single one counts half, 11.3.9.1(3)" : ""), "k_n", share);
            };
        }
    }
}
