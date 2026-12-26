using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using AxisVM_plugin.Functions;
using AxisVM_plugin.UI;
using Nextra.Report;

namespace AxisVM_plugin.Core
{
    /// <summary>The report of "I-joist check". Every check brings its own formulas (CheckRow.Work); this puts them in order.</summary>
    internal static class JoistCheckReport
    {
        private static string N(double v, string f = "0.##") { return double.IsNaN(v) ? "" : v.ToString(f, CultureInfo.InvariantCulture); }
        private static string Use(double v) { return double.IsNaN(v) ? "open" : (100 * v).ToString("0.0", CultureInfo.InvariantCulture) + " %"; }

        public static ReportPaper Build(JoistModel m, IList<JoistResult> all, JoistOptions o, IEnumerable<string> notes, bool every)
        {
            bool approval = o.Method == JoistMethod.Approval; ReportPaper p = new ReportPaper("I-joist check", approval ? "Bending, shear, bearing and deflection with the resistances that the approval of the joist declares" : "Bending, shear, bearing and deflection by EN 1995-1-1:2025, 8.4.1 (glued thin-web beams)", m.Path);
            List<JoistResult> order = all.OrderByDescending(r => double.IsNaN(r.Eta) ? -1 : r.Eta).ToList(); p.Chapter("Summary");
            p.Table(new[] { "Span", "Lines", "Joist", "Length", "Governing check", "Use" }, order.Select(r => new[] { r.Span.Label, string.Join(", ", r.Span.Lines), r.Span.Joist.Name, N(r.Span.Length) + " m", r.Governing == null ? "" : r.Governing.Row.Name + (r.Open ? "; some checks open" : ""), Use(r.Eta) }), "lllrlu"); p.Notes(notes);
            p.Chapter("Basis"); p.Facts("Resistances", approval ? "Approval of the joist, R_d = k_mod R_k / γ_M" : "EN 1995-1-1:2025, 8.4.1; bearing by the approval, because there is no rule for the web over a support", "$gamma_M", approval ? N(o.GammaM) : "flange as listed per check, bearing " + N(o.GammaM), "Side restraints of the compressed flange", N(o.Restraint) + " mm apart", "Bearing length", N(o.EndLength) + " mm at ends, " + N(o.InnerLength) + " mm at inner supports" + (o.Stiffeners ? ", with web stiffeners" : ""), "Deflection limits", "l/" + N(o.Instant) + " at once, l/" + N(o.Final) + " final");
            p.Table(new[] { "Load case", "Kind", "Load duration" }, m.Cases.Values.Where(c => c.Load.Role != LoadRole.Ignore).Select(c => new[] { c.Load.Name, c.Load.Role == LoadRole.Permanent ? "permanent" : "variable", DesignCombinations.Names[(int)c.Duration] }), "lll");
            foreach (JoistResult r in every ? order : order.Take(1)) One(p, r, approval); return p;
        }

        private static void One(ReportPaper p, JoistResult r, bool approval)
        {
            Joist j = r.Span.Joist; int sc = r.Use.ServiceClass; p.Chapter(r.Span.Label + ", " + j.Name); p.Picture(JoistCheckForm.Picture(r), "The span, bent as it sags (not to scale), and the use along it");
            List<string> f = new List<string> { "Joist", j.Name + (j.Source.Length > 0 ? ", " + j.Source : ""), "Lines in the model", string.Join(", ", r.Span.Lines), "Length", N(r.Span.Length, "0.###") + " m" + (r.Span.FreeStart || r.Span.FreeEnd ? ", cantilever: l_rep = 2 l" : ""), "Service class", sc.ToString(), "Flanges, web, depth", N(j.Bf) + " x " + N(j.Hf) + ", " + N(j.Bw) + ", " + N(j.H) + " mm" };
            if (approval) f.AddRange(new[] { "$M_k", double.IsNaN(j.Mk) ? "" : N(j.Mk) + " kNm", "$V_k", double.IsNaN(j.Vk) ? "" : N(j.Vk) + " kN" });
            else f.AddRange(new[] { "Material of flange and web", string.Join(", ", new[] { j.FlangeMaterial, j.WebMaterial }.Where(x => !string.IsNullOrEmpty(x))), "Flange", "E " + N(j.E) + ", E_0,05 " + N(j.E05) + ", f_m,k " + N(j.Fm) + ", f_t,0,k " + N(j.Ft) + ", f_c,0,k " + N(j.Fc) + " N/mm²", "Web", "E " + N(j.Ew) + (double.IsNaN(j.Gw) ? "" : ", G " + N(j.Gw)) + ", f_m,k " + N(j.Fwm) + ", f_v,k " + N(j.Fv) + ", rolling shear " + N(j.Fvp) + " N/mm²" });
            JoistSectionValues v = JoistSectionValues.Of(j); f.AddRange(new[] { "$EI", N(v["EIy"]) + " kNm²", "$GA", N(v["GAz"]) + " kN" }); p.Facts(f.ToArray());
            foreach (JoistWorst w in r.Rows)
            {
                p.Section(w.Row.Name); bool sag = w.Row.Unit == "mm"; JoistForces x = w.Forces; p.Text("Combination " + w.Combination + ", x = " + N(w.X) + " m" + (sag ? "." : ", " + DesignCombinations.Names[(int)w.Duration].ToLowerInvariant() + ": k_mod " + N(JoistDesign.Kmod(false, sc, w.Duration)) + " flange and bearing, " + N(JoistDesign.Kmod(true, sc, w.Duration)) + " web. M " + N(x.M) + " kNm, V " + N(x.V) + " kN" + (Math.Abs(x.N) > 0.005 ? ", N " + N(x.N) + " kN" : "") + (x.End != 0 ? ", reaction " + N(x.End) + " kN" : x.Inner != 0 ? ", reaction " + N(x.Inner) + " kN" : "") + "."));
                if (w.Row.Work != null) w.Row.Work(p.Step); p.Check(w.Row.Name, w.Row.Clause, w.Row.Ed, w.Row.Rd, w.Row.Unit, w.Row.Note);
            }
            if (r.Rows.Any(w => w.Row.Unit == "mm")) p.Note("Deflections: from the moments and shear forces of the model and the mean stiffnesses of the joist, against the line between the supports. w_M and w_V: bending and shear part at x; with qp: the part that creeps. Bending creeps with k_def of the flange, shear with that of the web.");
        }
    }
}
