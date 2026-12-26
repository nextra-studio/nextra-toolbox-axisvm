using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Nextra.Report;

namespace AxisVM_plugin.Core
{
    /// <summary>The report of "I-joist section": stiffness of the joist, and the rectangle that AxisVM gets for it.</summary>
    internal static class JoistSectionReport
    {
        private const double Open = double.NaN;
        private static string N(double v, string f = "0.##") { return double.IsNaN(v) ? "" : v.ToString(f, CultureInfo.InvariantCulture); }

        public static ReportPaper Build(Joist j, int serviceClass, string path, System.Drawing.Bitmap picture, IEnumerable<string> notes)
        {
            JoistSectionValues v = JoistSectionValues.Of(j); ReportPaper p = new ReportPaper("I-joist section", j.Name + (j.Source.Length > 0 ? ", " + j.Source : ""), path); double G = JoistSectionValues.G, bending = JoistDesign.RectangleBending(j), shear = JoistDesign.RectangleShear(j, serviceClass);
            p.Chapter("Summary"); if (picture != null) p.Picture(picture, "The I-joist, and the rectangle with the same stiffness", 0.75);
            p.Table(new[] { "Stiffness", "Value", "Unit", "From" }, v.Values.Select(x => new[] { x.Name, Formula.Number(x.Value), x.Unit, x.From }).Concat(new[] { new[] { "Mass", Formula.Number(v.Mass), "kg/m", j.Weight > 0 ? "declared" : "calculated: flanges and web by their densities" } }), "lrll");
            p.Text("Flange and web have different stiffness, so no real rectangle has the right EA, EI, GA and torsion at once. AxisVM gets the outline b x h, and each section value is set by itself: the wanted stiffness divided by E or G of the material."); p.Notes(notes);

            p.Chapter("The joist"); p.Facts("Flanges", N(j.Bf) + " x " + N(j.Hf) + " mm" + (string.IsNullOrEmpty(j.FlangeMaterial) ? "" : ", " + j.FlangeMaterial), "Web", N(j.Bw) + " mm" + (string.IsNullOrEmpty(j.WebMaterial) ? "" : ", " + j.WebMaterial), "Depth", N(j.H) + " mm", "$E_f", N(j.E) + " N/mm²", "$E_w", N(j.Ew) + (double.IsNaN(j.Ew) ? "" : " N/mm²"), "$G_w", N(j.Gw) + (double.IsNaN(j.Gw) ? "" : " N/mm²"), "$M_k", N(j.Mk) + (double.IsNaN(j.Mk) ? "" : " kNm"), "$V_k", N(j.Vk) + (double.IsNaN(j.Vk) ? "" : " kN"), "Service class", serviceClass.ToString());
            p.Chapter("Stiffness of the joist"); double af = double.IsNaN(j.AF) ? j.Bf * j.Hf : j.AF, gf = double.IsNaN(j.Gf) ? G : j.Gf; Func<string, JoistValue> of = key => v.Values.First(x => x.Key == key);
            Action<string, Action> one = (key, work) => { JoistValue x = of(key); p.Section(x.Name); string name = Names[Array.IndexOf(Keys, key)]; if (!x.Declared) work(); else if (key == "EA" || key == "EIz" || key == "GAy") p.Step(name + " = 2*" + name + ".f", x.Unit, "declared per flange", x.Value, name + ".f", x.Value / 2); else p.Step(name + " = " + name + ".decl", x.Unit, "declared", x.Value, name + ".decl", x.Value); };
            one("EIy", () =>
            {
                double e = p.Step("e = (h - h_f)/2", "mm", "flange to the middle", Open, "h", j.H, "h_f", j.Hf), hw = p.Step("h_w = h - 2*h_f", "mm", "", Open, "h", j.H, "h_f", j.Hf), i = p.Step("I_f = 2*(b*h_f^3/12 + b*h_f*e^2)", "mm⁴", "both flanges", Open, "b", j.Bf, "h_f", j.Hf, "e", e), w = p.Step("I_w = b_w*h_w^3/12", "mm⁴", "web", Open, "b_w", j.Bw, "h_w", hw);
                p.Step("EI_y = (E_f*I_f + E_w*I_w)/10^9", "kNm²", "", of("EIy").Value, "E_f", j.E, "I_f", i, "E_w", j.Ew, "I_w", w);
            });
            one("GAz", () => p.Step("GA_z = G_w*b_w*h/10^3", "kN", "web", of("GAz").Value, "G_w", j.Gw, "b_w", j.Bw, "h", j.H));
            one("EA", () => p.Step("EA = 2*E_f*A_f/10^3", "kN", "the web is left out", of("EA").Value, "E_f", j.E, "A_f", af));
            one("EIz", () => p.Step("EI_z = 2*E_f*h_f*b^3/(12*10^9)", "kNm²", "both flanges", of("EIz").Value, "E_f", j.E, "h_f", j.Hf, "b", j.Bf));
            one("GAy", () => p.Step("GA_y = 2*G_f*A_f/10^3", "kN", "both flanges", of("GAy").Value, "G_f", gf, "A_f", af));
            one("GIt", () => { double a = Math.Max(j.Bf, j.Hf), t = Math.Min(j.Bf, j.Hf), i = p.Step("I_t.f = a*t^3*(1/3 - 0.21*t/a*(1 - t^4/(12*a^4)))", "mm⁴", "one flange, a x t", JoistSectionValues.Torsion(j.Bf, j.Hf), "a", a, "t", t); p.Step("GI_t = 2*G_f*I_t.f/10^9", "kNm²", "", of("GIt").Value, "G_f", gf, "I_t.f", i); });
            if (!(j.Weight > 0)) { p.Section("Mass"); p.Step("m = (2*b*h_f*rho_f + b_w*(h - 2*h_f)*rho_w)/10^6", "kg/m", "", v.Mass, "b", j.Bf, "h_f", j.Hf, "rho_f", j.RhoF, "b_w", j.Bw, "h", j.H, "rho_w", j.RhoW); }

            p.Chapter("What AxisVM gets"); p.Facts("Outline", N(j.Bf) + " x " + N(j.H) + " mm, rectangle", "$E", N(j.E) + " N/mm², that of the flange", "$G", N(G) + " N/mm². Any G gives the same GA and torsion, because the areas are made with it.");
            p.Step("A = 10^3*EA/E", "mm²", "", v.A, "EA", v["EA"], "E", j.E); p.Step("I_y = 10^9*EI_y/E", "mm⁴", "", v.Iy, "EI_y", v["EIy"], "E", j.E); p.Step("I_z = 10^9*EI_z/E", "mm⁴", "", v.Iz, "EI_z", v["EIz"], "E", j.E); p.Step("A_z = 10^3*GA_z/G", "mm²", "shear area", v.Az, "GA_z", v["GAz"], "G", G); p.Step("A_y = 10^3*GA_y/G", "mm²", "shear area", v.Ay, "GA_y", v["GAy"], "G", G); p.Step("I_t = 10^9*GI_t/G", "mm⁴", "", v.It, "GI_t", v["GIt"], "G", G);
            p.Step("W_y = 2*I_y/h", "mm³", "stress at the outer edge", v.Iy / (j.H / 2), "I_y", v.Iy, "h", j.H); p.Step("W_z = 2*I_z/b", "mm³", "", v.Iz / (j.Bf / 2), "I_z", v.Iz, "b", j.Bf); p.Step("rho = 10^6*m/A", "kg/m³", "so that the mass per metre is right", v.Density, "m", v.Mass, "A", v.A);

            p.Chapter("Strengths for the timber design of AxisVM"); p.Text("Set so that AxisVM reaches 100 % in bending and in shear at the resistance of the joist. They hold for this rectangle only.");
            if (double.IsNaN(bending)) p.Text("Bending: neither M_k nor f_m,k of the flange is known, so the strength is not set."); else if (double.IsNaN(j.Mk)) p.Step("f_m.k = f_m.k.f", "N/mm²", "of the flange", bending, "f_m.k.f", j.Fm); else p.Step("f_m.k = 10^6*M_k/W_y", "N/mm²", "", bending, "M_k", j.Mk, "W_y", v.Iy / (j.H / 2));
            double web = j.H - 2 * j.Hf, force = !double.IsNaN(j.Vk) ? j.Vk : j.Bw * Math.Min(web, 35 * j.Bw) * (1 + j.Hf / web) * j.Fv / 1e3;
            if (double.IsNaN(force)) p.Text("Shear: no resistance is known. The strength is set to almost nothing, so that the missing check is seen.");
            else
            {
                if (double.IsNaN(j.Vk)) p.Step("V_k = b_w*min(h_w, 35*b_w)*(1 + h_f/h_w)*f_v.k/10^3", "kN", "(8.125)", force, "b_w", j.Bw, "h_w", web, "h_f", j.Hf, "f_v.k", j.Fv); LoadDuration worst = Enumerable.Range(0, 5).Select(d => (LoadDuration)d).OrderBy(d => JoistDesign.Kmod(true, serviceClass, d) / JoistDesign.Kmod(false, serviceClass, d)).First();
                p.Step("f_v.k = 1.5*10^3*V_k*k_mod.w/(b*h*k_mod.f)", "N/mm²", "", shear, "V_k", force, "k_mod.w", JoistDesign.Kmod(true, serviceClass, worst), "b", j.Bf, "h", j.H, "k_mod.f", JoistDesign.Kmod(false, serviceClass, worst)); p.Note("The web has a smaller k_mod than the flange, and AxisVM takes that of the flange. The load duration with the largest difference is used here for all.");
            }
            p.Note("Not in AxisVM's design of this rectangle: lateral buckling of the real shape, bearing, web stiffeners. The tool I-joist check has the full design."); return p;
        }
        private static readonly string[] Keys = { "EIy", "GAz", "EA", "EIz", "GAy", "GIt" }, Names = { "EI_y", "GA_z", "EA", "EI_z", "GA_y", "GI_t" };
    }
}
