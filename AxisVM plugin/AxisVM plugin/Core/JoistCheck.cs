using System;
using System.Collections.Generic;
using System.Linq;

namespace AxisVM_plugin.Core
{
    /// <summary>Load-duration classes, longest first.</summary>
    public enum LoadDuration { Permanent, LongTerm, MediumTerm, ShortTerm, Instantaneous }

    public enum JoistMethod { Approval, Eurocode2026 }

    /// <summary>How the joist is used. mm.</summary>
    public sealed class JoistUse
    {
        public Joist Joist; public int ServiceClass = 1;
        /// <summary>Distance between the places where the compressed flange is held sideways.</summary>
        public double Restraint = 300;
        /// <summary>For the declared resistances; the approval leaves it to the country.</summary>
        public double GammaM = 1.2;
        public double EndLength = 45, InnerLength = 89; public bool Stiffeners;
    }

    /// <summary>Design forces at one place. kNm, kN; N above 0 is tension. The bearing forces are reactions.</summary>
    public struct JoistForces { public double M, V, N, End, Inner; }

    /// <summary>One printed formula with its numbers; was: what the tool has. The report takes them, see ReportPaper.Step.</summary>
    public delegate double WorkStep(string formula, string unit, string clause, double was, params object[] values);

    /// <summary>One check: effect, resistance, use. Eta is NaN and Note says why when the method cannot give it.</summary>
    public sealed class CheckRow
    {
        /// <summary>The way to effect and resistance, formula by formula; null: there is nothing to show.</summary>
        public Action<WorkStep> Work;
        public string Name = "", Clause = "", Unit = "", Note = ""; public double Ed, Rd = double.NaN, Eta = double.NaN;
        public bool Done { get { return !double.IsNaN(Eta); } }
    }

    /// <summary>
    /// An I-joist in bending, shear and bearing, two ways: with the resistances its approval declares, and with the stresses of
    /// EN 1995-1-1:2025, 8.4.1 (glued thin-web beams) from the strengths of flange and web.
    /// </summary>
    public static class JoistDesign
    {
        private static readonly double[] Wood = { 0.6, 0.7, 0.8, 0.9, 1.1 }, Board1 = { 0.4, 0.5, 0.7, 0.9, 1.1 }, Board2 = { 0.3, 0.4, 0.55, 0.7, 0.9 };

        /// <summary>k_mod of flange (timber, glulam, LVL) or web (OSB/3, OSB/4), Table 5.4. The approval of the Finnish joists has the same values, bearing like the flange.</summary>
        public static double Kmod(bool web, int serviceClass, LoadDuration d)
        {
            if (serviceClass != 1 && serviceClass != 2) throw new ArgumentException("I-joists are for service classes 1 and 2."); return (web ? serviceClass == 1 ? Board1 : Board2 : Wood)[(int)d];
        }
        /// <summary>k_def of bending (flange) or shear (web), Table 5.5.</summary>
        public static double Kdef(bool web, int serviceClass) { return web ? serviceClass == 1 ? 1.5 : 2.25 : serviceClass == 1 ? 0.6 : 0.8; }

        public static List<CheckRow> Check(JoistMethod method, JoistUse u, JoistForces f, LoadDuration d) { List<CheckRow> all = method == JoistMethod.Approval ? Approval(u, f, d) : Eurocode(u, f, d); all.AddRange(Bearing(u, f, d)); return all; }

        private static CheckRow Row(string name, string clause, string unit, double ed, double rd, string note, Action<WorkStep> work = null)
        {
            CheckRow r = new CheckRow { Name = name, Clause = clause, Unit = unit, Ed = Math.Abs(ed), Rd = rd, Note = note }; if (rd > 0) { r.Eta = r.Ed / rd; r.Work = work; } return r;
        }

        // ------------------------------------------------------------------ declared resistances

        /// <summary>Largest distance between side restraints the declared moment is meant for.</summary>
        public const double DeclaredRestraint = 300;

        public static List<CheckRow> Approval(JoistUse u, JoistForces f, LoadDuration d)
        {
            Joist j = u.Joist; List<CheckRow> all = new List<CheckRow>(); double kb = Kmod(false, u.ServiceClass, d), kv = Kmod(true, u.ServiceClass, d); bool held = u.Restraint <= DeclaredRestraint;
            all.Add(Row("Bending", "approval, M_k", "kNm", f.M, held ? j.Mk * kb / u.GammaM : double.NaN, double.IsNaN(j.Mk) ? "No moment is declared for this joist." : held ? "" : "The declared moment is for side restraints at 300 mm at most.", s => s("M_R.d = k_mod*M_k/gamma_M", "kNm", "approval", j.Mk * kb / u.GammaM, "k_mod", kb, "M_k", j.Mk, "gamma_M", u.GammaM)));
            all.Add(Row("Shear", "approval, V_k", "kN", f.V, j.Vk * kv / u.GammaM, double.IsNaN(j.Vk) ? "No shear force is declared for this joist." : "", s => s("V_R.d = k_mod*V_k/gamma_M", "kN", "approval, k_mod of the web", j.Vk * kv / u.GammaM, "k_mod", kv, "V_k", j.Vk, "gamma_M", u.GammaM)));
            if (Math.Abs(f.N) > 0.05) all.Add(Row("Axial force", "", "kN", f.N, double.NaN, "The approval has no rule for bending with axial force. Use Eurocode 5 for it."));
            return all;
        }

        /// <summary>Declared bearing resistance; between two lengths the shorter one counts. Eurocode 5 has no rule for the web over a support, so both methods use it.</summary>
        public static List<CheckRow> Bearing(JoistUse u, JoistForces f, LoadDuration d)
        {
            List<CheckRow> all = new List<CheckRow>(); double k = Kmod(false, u.ServiceClass, d) / u.GammaM;
            foreach (bool end in new[] { true, false })
            {
                double r = end ? f.End : f.Inner, length = end ? u.EndLength : u.InnerLength; if (Math.Abs(r) < 1e-9) continue; List<double[]> t = end ? u.Joist.End : u.Joist.Inner; string name = end ? "Bearing at an end" : "Bearing at an inner support"; double[] row = t.LastOrDefault(x => x[0] <= length + 1e-6);
                string note = t.Count == 0 ? "No bearing resistance is declared for this joist." : row == null ? "The shortest declared bearing is " + t[0][0].ToString("0") + " mm." : u.Stiffeners && double.IsNaN(row[2]) ? "No value with web stiffeners is declared." : row[0] < length - 1e-6 ? "Value for " + row[0].ToString("0") + " mm." : "";
                all.Add(Row(name, "approval, " + length.ToString("0") + " mm" + (u.Stiffeners ? ", web stiffeners" : ""), "kN", r, row == null ? double.NaN : row[u.Stiffeners ? 2 : 1] * k, note, s => s("F_R.d = k_mod*F_k/gamma_M", "kN", "approval", row[u.Stiffeners ? 2 : 1] * k, "k_mod", Kmod(false, u.ServiceClass, d), "F_k", row[u.Stiffeners ? 2 : 1], "gamma_M", u.GammaM)));
            }
            return all;
        }

        // ------------------------------------------------------------------ EN 1995-1-1:2025, 8.4.1

        internal static bool IsLvl(Joist j) { string s = (j.FlangeMaterial ?? "").ToUpperInvariant(); return s.Length == 0 || s.Contains("LVL") || s.Contains("KERTO"); }
        private static bool IsGlulam(Joist j) { return (j.FlangeMaterial ?? "").ToUpperInvariant().StartsWith("GL"); }
        /// <summary>Table 4.3: LVL 1.20, glulam 1.25, structural timber 1.30.</summary>
        internal static double GammaFlange(Joist j) { return IsLvl(j) ? 1.2 : IsGlulam(j) ? 1.25 : 1.3; }
        internal const double GammaWeb = 1.2, GammaBond = 1.3;

        /// <summary>f_c,0,k with 5.2.1: 1.2 for timber and glulam in service class 1, 0.83 for LVL in service class 2.</summary>
        internal static double Fc(Joist j, int serviceClass) { return j.Fc * (IsLvl(j) ? serviceClass == 2 ? 0.83 : 1 : serviceClass == 1 ? 1.2 : 1); }

        /// <summary>
        /// k_c of the compressed flange between side restraints, (8.40) and (8.41). (8.121) gives √12 a / b and calls it the relative slenderness; that is the
        /// geometric one, so it is put into (8.38) with E and f_c.
        /// </summary>
        internal static double Kc(Joist j, int serviceClass, double restraint)
        {
            double fc = Fc(j, serviceClass), rel = Math.Sqrt(12) * restraint / j.Bf / Math.PI * Math.Sqrt(fc / j.E05); if (rel <= 0.3) return 1;
            double bow = IsLvl(j) || IsGlulam(j) ? 1 / 1000.0 : 1 / 400.0, beta = bow * Math.PI * Math.Sqrt(3 * j.E05 / fc) * fc / j.Fm, phi = 0.5 * (1 + beta * (rel - 0.3) + rel * rel); return Math.Min(1, 1 / (phi + Math.Sqrt(phi * phi - rel * rel)));
        }

        public static List<CheckRow> Eurocode(JoistUse u, JoistForces f, LoadDuration d) { return Eurocode(u, f, d, true); }

        /// <summary>later: also with the final stiffnesses E / (1 + k_def), when the web has crept more than the flange and the flange carries its share.</summary>
        internal static List<CheckRow> Eurocode(JoistUse u, JoistForces f, LoadDuration d, bool later)
        {
            Joist j = u.Joist; List<CheckRow> all = new List<CheckRow>(); double hw = j.H - 2 * j.Hf, a = (j.H - j.Hf) / 2, A1 = j.Bf * j.Hf, kf = Kmod(false, u.ServiceClass, d), kw = Kmod(true, u.ServiceClass, d), M = Math.Abs(f.M) * 1e6, V = Math.Abs(f.V) * 1e3, N = f.N * 1e3;
            double top = 0, mean = 0, web = 0, bond = 0;
            foreach (bool crept in later ? new[] { false, true } : new[] { false })
            {
                double Ef = j.E / (crept ? 1 + Kdef(false, u.ServiceClass) : 1), Ew = j.Ew / (crept ? 1 + Kdef(true, u.ServiceClass) : 1), EI = Ef * 2 * (j.Bf * Math.Pow(j.Hf, 3) / 12 + A1 * a * a) + Ew * j.Bw * Math.Pow(hw, 3) / 12;
                top = Math.Max(top, M * Ef * j.H / 2 / EI); mean = Math.Max(mean, M * Ef * a / EI); web = Math.Max(web, M * Ew * hw / 2 / EI); bond = Math.Max(bond, V * Ef * A1 * a / (EI * 2 * j.Hf));
            }
            // for the report: the stiffnesses at the time that gives the larger stress
            Func<bool, double[]> at = crept => { double Ef = j.E / (crept ? 1 + Kdef(false, u.ServiceClass) : 1), Ew = j.Ew / (crept ? 1 + Kdef(true, u.ServiceClass) : 1); return new[] { Ef, Ew, Ef * 2 * (j.Bf * Math.Pow(j.Hf, 3) / 12 + A1 * a * a) + Ew * j.Bw * Math.Pow(hw, 3) / 12 }; };
            Func<WorkStep, bool, double[]> stiff = (s, flange) =>
            {
                double[] now = at(false), end = at(true); bool crept = later && end[flange ? 0 : 1] / end[2] > now[flange ? 0 : 1] / now[2]; double[] x = crept ? end : now; if (crept) { s("E_f = E_f.mean/(1 + k_def.f)", "N/mm²", "final, Table 5.5", x[0], "E_f.mean", j.E, "k_def.f", Kdef(false, u.ServiceClass)); s("E_w = E_w.mean/(1 + k_def.w)", "N/mm²", "final, Table 5.5", x[1], "E_w.mean", j.Ew, "k_def.w", Kdef(true, u.ServiceClass)); }
                s("EI = (2*E_f*(b_f*h_f^3/12 + b_f*h_f*a^2) + E_w*b_w*h_w^3/12)/10^9", "kNm²", crept ? "final" : "initial", x[2] / 1e9, "E_f", x[0], "E_w", x[1], "b_f", j.Bf, "h_f", j.Hf, "a", a, "b_w", j.Bw, "h_w", hw); return x;
            };
            double axial = N / (2 * A1), gf = GammaFlange(j), kc = Kc(j, u.ServiceClass, u.Restraint), fm = kf * j.Fm / gf, fc = kf * Fc(j, u.ServiceClass) / gf, ft = kf * j.Ft / gf;   // the flanges carry the axial force; the web is left out
            all.Add(Row("Flange, outer fibre", "(8.117), (8.118)", "N/mm²", top + Math.Abs(axial), fm, "", s => { double[] x = stiff(s, true); s("sigma_f = M_d*E_f*h/(2*EI*1000)" + (N != 0 ? " + abs(N_d)*1000/(2*b_f*h_f)" : ""), "N/mm²", "(8.117), (8.118)", top + Math.Abs(axial), "M_d", M / 1e6, "E_f", x[0], "h", j.H, "EI", x[2] / 1e9, "N_d", N / 1e3, "b_f", j.Bf, "h_f", j.Hf); s("f_m.d = k_mod*f_m.k/gamma_M", "N/mm²", "(4.5)", fm, "k_mod", kf, "f_m.k", j.Fm, "gamma_M", gf); }));
            all.Add(Row("Flange in compression", "(8.119), k_c " + kc.ToString("0.00"), "N/mm²", Math.Max(0, mean - axial), kc * fc, "k_c with side restraints at " + u.Restraint.ToString("0") + " mm.", s =>
            {
                double[] x = stiff(s, true); double k = Fc(j, u.ServiceClass), rel = Math.Sqrt(12) * u.Restraint / j.Bf / Math.PI * Math.Sqrt(k / j.E05); s("sigma_f.c = max(M_d*E_f*a/(EI*1000)" + (N != 0 ? " - N_d*1000/(2*b_f*h_f)" : "") + ", 0)", "N/mm²", "(8.119)", Math.Max(0, mean - axial), "M_d", M / 1e6, "E_f", x[0], "a", a, "EI", x[2] / 1e9, "N_d", N / 1e3, "b_f", j.Bf, "h_f", j.Hf);
                if (Math.Abs(k / j.Fc - 1) > 1e-9) s("f_c.0.k = k_sc*f_c.k", "N/mm²", "5.2.1, service class " + u.ServiceClass, k, "k_sc", k / j.Fc, "f_c.k", j.Fc); s("lambda_rel = sqrt(12)*l_c/(pi*b_f)*sqrt(f_c.0.k/E_0.05)", "", "(8.38), (8.121)", rel, "l_c", u.Restraint, "b_f", j.Bf, "f_c.0.k", k, "E_0.05", j.E05);
                if (rel > 0.3) { double over = IsLvl(j) || IsGlulam(j) ? 1000 : 400, beta = 1 / over * Math.PI * Math.Sqrt(3 * j.E05 / k) * k / j.Fm, phi = 0.5 * (1 + beta * (rel - 0.3) + rel * rel); s("beta_c = pi/n_bow*sqrt(3*E_0.05/f_c.0.k)*f_c.0.k/f_m.k", "", "bow l/" + over.ToString("0"), beta, "n_bow", over, "E_0.05", j.E05, "f_c.0.k", k, "f_m.k", j.Fm); s("phi = 0.5*(1 + beta_c*(lambda_rel - 0.3) + lambda_rel^2)", "", "(8.41)", phi, "beta_c", beta, "lambda_rel", rel); s("k_c = min(1/(phi + sqrt(phi^2 - lambda_rel^2)), 1)", "", "(8.40)", kc, "phi", phi, "lambda_rel", rel); }
                s("f_c.d = k_c*k_mod*f_c.0.k/gamma_M", "N/mm²", rel > 0.3 ? "" : "slenderness up to 0.3: k_c = 1", kc * fc, "k_c", kc, "k_mod", kf, "f_c.0.k", k, "gamma_M", gf);
            }));
            all.Add(Row("Flange in tension", "(8.120)", "N/mm²", Math.Max(0, mean + axial), ft, "", s => { double[] x = stiff(s, true); s("sigma_f.t = max(M_d*E_f*a/(EI*1000)" + (N != 0 ? " + N_d*1000/(2*b_f*h_f)" : "") + ", 0)", "N/mm²", "(8.120)", Math.Max(0, mean + axial), "M_d", M / 1e6, "E_f", x[0], "a", a, "EI", x[2] / 1e9, "N_d", N / 1e3, "b_f", j.Bf, "h_f", j.Hf); s("f_t.d = k_mod*f_t.0.k/gamma_M", "N/mm²", "(4.5)", ft, "k_mod", kf, "f_t.0.k", j.Ft, "gamma_M", gf); }));
            all.Add(Row("Web, bending stress", "(8.122), (8.123)", "N/mm²", web, kw * j.Fwm / GammaWeb, double.IsNaN(j.Fwm) ? "The bending strength of the web is not known." : "", s => { double[] x = stiff(s, false); s("sigma_w = M_d*E_w*h_w/(2*EI*1000)", "N/mm²", "(8.122), (8.123)", web, "M_d", M / 1e6, "E_w", x[1], "h_w", hw, "EI", x[2] / 1e9); s("f_m.w.d = k_mod*f_m.w.k/gamma_M", "N/mm²", "(4.5)", kw * j.Fwm / GammaWeb, "k_mod", kw, "f_m.w.k", j.Fwm, "gamma_M", GammaWeb); }));
            bool slim = hw <= 70 * j.Bw; double part = Math.Min(hw, 35 * j.Bw) * j.Bw * (1 + j.Hf / hw) * kw * j.Fv / GammaWeb / 1e3;
            all.Add(Row("Web in shear", slim ? "(8.125)" : "(8.124)", "kN", f.V, slim ? part : double.NaN, !slim ? "The web is higher than 70 times its thickness: it needs a buckling analysis." : double.IsNaN(j.Fv) ? "The panel shear strength of the web is not known." : "", s => { s("f_v.d = k_mod*f_v.k/gamma_M", "N/mm²", "(4.5)", kw * j.Fv / GammaWeb, "k_mod", kw, "f_v.k", j.Fv, "gamma_M", GammaWeb); s("V_R.d = b_w*min(h_w, 35*b_w)*(1 + h_f/h_w)*f_v.d/1000", "kN", "(8.125)", part, "b_w", j.Bw, "h_w", hw, "h_f", j.Hf, "f_v.d", kw * j.Fv / GammaWeb); }));
            double bef = j.Bw / 2, thin = j.Hf > 4 * bef ? Math.Pow(4 * bef / j.Hf, 0.8) : 1;
            all.Add(Row("Glue line of web and flange", "(8.126)", "N/mm²", bond, thin * kw * j.Fvp / GammaBond, double.IsNaN(j.Fvp) ? "The rolling shear strength of the web is not known." : "", s => { double[] x = stiff(s, true); s("tau_d = V_d*1000*E_f*b_f*h_f*a/(EI*10^9*2*h_f)", "N/mm²", "both sides of the web", bond, "V_d", V / 1e3, "E_f", x[0], "b_f", j.Bf, "h_f", j.Hf, "a", a, "EI", x[2] / 1e9); bool less = j.Hf > 4 * bef; s("f_v.90.d = " + (less ? "(4*b_ef/h_f)^0.8*" : "") + "k_mod*f_v.90.k/gamma_M", "N/mm²", "(8.126), b_ef = b_w/2", thin * kw * j.Fvp / GammaBond, "b_ef", bef, "h_f", j.Hf, "k_mod", kw, "f_v.90.k", j.Fvp, "gamma_M", GammaBond); }));
            return all;
        }

        // ------------------------------------------------------------------ forces of ribs

        /// <summary>
        /// AxisVM gives a rib a straight moment line per mesh piece, and shear forces averaged between the pieces (measured, checks, part "joistcheck"): at a support
        /// the shear is too small by half the load of the piece. The slope of the moment line is the mean shear of the piece. The load of a piece shows as the step of the shear to its neighbours; with it the forces at the ends of the
        /// piece are V ± q h / 2 and M - q h² / 12, exact for uniform load. Between two different steps the smaller counts, so that a point load is not taken for a line load.
        /// from[k], to[k]: first and last station of piece k. False when there is only one piece, so nothing to see.
        /// </summary>
        public static bool Recover(double[] x, double[] M, double[] V, int[] from, int[] to, out double[] M2, out double[] V2)
        {
            int n = from.Length; M2 = (double[])M.Clone(); V2 = (double[])V.Clone(); if (n < 2) return false; double[] h = from.Select((a, k) => x[to[k]] - x[a]).ToArray(), v = from.Select((a, k) => (M[to[k]] - M[a]) / h[k]).ToArray();
            for (int k = 0; k < n; k++)
            {
                double before = k > 0 ? (v[k - 1] - v[k]) / ((h[k - 1] + h[k]) / 2) : double.NaN, after = k + 1 < n ? (v[k] - v[k + 1]) / ((h[k] + h[k + 1]) / 2) : double.NaN, q = double.IsNaN(before) ? after : double.IsNaN(after) ? before : before * after <= 0 ? 0 : Math.Abs(before) < Math.Abs(after) ? before : after;
                for (int i = from[k]; i <= to[k]; i++) { double t = x[i] - x[from[k]]; V2[i] = v[k] + q * (h[k] / 2 - t); M2[i] = M[i] - q * h[k] * h[k] / 12 + q * t * (h[k] - t) / 2; }
            }
            return true;
        }

        // ------------------------------------------------------------------ for the timber design of AxisVM

        // Measured in X8, December 2026: that design takes N / A and M / W with the values of the section, but shear with width x depth, whatever the shear area is;
        // without f_v or γ_M it shows 0 % or nothing. So the material gets strengths that give the resistances of the joist on the full rectangle.

        /// <summary>f_m,k so that f_m W is the declared moment; without one the strength of the flange. N/mm².</summary>
        public static double RectangleBending(Joist j) { return double.IsNaN(j.Mk) ? j.Fm : j.Mk * 1e6 * j.H / 2 / JoistSectionValues.Of(j).Iy; }

        /// <summary>f_v,k so that 1.5 V / (b h) reaches it at the declared shear force, or at (8.125) of the web. The web has a smaller k_mod than the flange, which AxisVM uses; the worst ratio of all durations is in it. Without a value: almost nothing, so that a missing check is seen.</summary>
        public static double RectangleShear(Joist j, int serviceClass)
        {
            double web = j.H - 2 * j.Hf, v = !double.IsNaN(j.Vk) ? j.Vk * 1e3 : j.Bw * Math.Min(web, 35 * j.Bw) * (1 + j.Hf / web) * j.Fv; if (double.IsNaN(v)) return 0.001; int sc = serviceClass == 1 ? 1 : 2; double ratio = Enumerable.Range(0, 5).Min(d => Kmod(true, sc, (LoadDuration)d) / Kmod(false, sc, (LoadDuration)d)); return 1.5 * v * ratio / (j.Bf * j.H);
        }

        // ------------------------------------------------------------------ deflection

        /// <summary>
        /// Deflection of one span from its moments and shear forces, mm down, bending and shear apart because they creep differently.
        /// x in m, M in kNm (positive: sagging), EI in kNm², GA in kN. Both ends stay in place; with free = true only the
        /// start does, and the span leaves it with the slope given (bending part, shear part; down along x).
        /// </summary>
        public static void Deflection(double[] x, double[] M, double EI, double GA, bool free, double[] slope, out double[] bending, out double[] shear, out double[] startSlope, out double[] endSlope)
        {
            int n = x.Length; double[] turn = new double[n]; bending = new double[n]; shear = new double[n];   // w'' = -M / EI, w' of shear = V / GA = M' / GA; w down
            for (int i = 1; i < n; i++)
            {
                double h = x[i] - x[i - 1]; turn[i] = turn[i - 1] - (M[i] + M[i - 1]) / 2 / EI * h; bending[i] = bending[i - 1] + turn[i - 1] * h - (2 * M[i - 1] + M[i]) / 6 / EI * h * h; shear[i] = (M[i] - M[0]) / GA;
            }
            double L = x[n - 1] - x[0], sb = free ? slope[0] : -bending[n - 1] / L, ss = free ? slope[1] : -shear[n - 1] / L; for (int i = 0; i < n; i++) { bending[i] = (bending[i] + sb * (x[i] - x[0])) * 1000; shear[i] = (shear[i] + ss * (x[i] - x[0])) * 1000; }
            startSlope = new[] { sb, ss }; endSlope = new[] { turn[n - 1] + sb, ss };
        }
    }
}
