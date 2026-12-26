using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using Nextra.Report;

namespace AxisVM_plugin.Core
{
    /// <summary>The report of "Connection check". Every check brings its own formulas (ConnectionWork); this puts them in order.</summary>
    internal static class ConnectionReport
    {
        private static string N(double v, string unit = "") { return double.IsNaN(v) ? "" : v.ToString("0.###", CultureInfo.InvariantCulture) + (unit.Length > 0 ? " " + unit : ""); }

        /// <param name="told">the joint in words, as the window has it: name and value</param>
        public static ReportPaper Build(string kind, JointInput q, List<KeyValuePair<JointRow, JointForce>> worst, IEnumerable<KeyValuePair<string, string>> told, IEnumerable<string> notes, Bitmap scene, string path)
        {
            bool second = q.Kind == JointKind.PlateInside || q.Kind == JointKind.Angles || q.Kind == JointKind.Hanger, along = q.Kind == JointKind.Along, plates = q.Kind == JointKind.Plates || q.Kind == JointKind.Butt, bolts = plates || q.Kind == JointKind.Bolts; ReportPaper p = new ReportPaper("Connection check", kind + (q.New ? ", by EN 1995-1-1:2025" : ", by EN 1995-1-1:2004 + A1:2008 + A2:2014") + (q.New ? "" : q.Kind == JointKind.Tenon ? "; the tenon by EN 1995-1-1:2025, 11.11.2" : q.Kind == JointKind.Hanger ? "; the hanger by EN 1995-1-1:2025, G.3.5" : q.Kind == JointKind.Step ? "; limits by DIN EN 1995-1-1/NA:2013" : ""), path);
            List<KeyValuePair<JointRow, JointForce>> strength = worst.Where(x => !x.Key.Distance).ToList(), near = worst.Where(x => x.Key.Distance).ToList(); p.Chapter("Summary"); if (scene != null) p.Picture(scene, "The joint");
            p.Table(new[] { "Check", "Rule", "Combination", "Effect", "Resistance", "Use" }, strength.Select(x => { CheckRow r = x.Key.Row; return new[] { r.Name, r.Done ? r.Clause : r.Note, x.Value.Name, N(r.Ed, r.Unit), N(r.Rd, r.Unit), !r.Done ? "open" : r.Eta >= 9.99 ? "NOT OK" : (100 * r.Eta).ToString("0.0", CultureInfo.InvariantCulture) + " %" }; }), "lllrru");
            if (near.Count > 0) p.Text(near.All(x => x.Key.Row.Done && x.Key.Row.Eta <= 1.0000001) ? "All distances are large enough, see the last chapter." : "Some distances are too small, see the last chapter."); p.Notes(notes.Concat(q.New ? new[] { "Compare these places with your own copy of EN 1995-1-1:2025: mode c of (11.14) and the notch factor (8.79) are taken in their form of 2004, k_z (11.109) as the smaller of the printed form and that of DIN EN 1995-1-1/NA:2013, n_ef of nails (Table 11.10) as the smaller of two readings, compression at an angle by (8.19) for solid timber and glulam and by (8.20) for LVL. Values are the recommended ones, without a National Annex." } : new string[0]));
            p.Chapter("The joint"); List<string> f = new List<string> { "Kind", kind }; foreach (KeyValuePair<string, string> t in told) { f.Add(t.Key); f.Add(t.Value); } f.AddRange(new[] { "$gamma_M", N(q.GammaM) + " for the connection" }); p.Facts(f.ToArray());
            List<JointMember> members = bolts ? q.Layers.Select(l => l.M).ToList() : new[] { q.A, q.B }.Where(m => m != null).ToList(); p.Table(new[] { "Member", "Material", "b x h", "$rho_k", "$rho_m", "$f_m.k", "$f_t.0.k", "$f_c.0.k", "$f_c.90.k", "$f_v.k", "$gamma_M" }, members.Select((m, i) => new[] { bolts ? m.Name : i == 0 ? "first" : "receiving", m.Material, N(m.B) + " x " + N(m.H), N(m.RhoK), N(m.RhoMean), N(m.Fm), N(m.Ft), N(m.Fc), N(m.Fc90), N(m.Fv), N(m.GammaM) }), "llrrrrrrrrr"); p.Text("Sizes in mm, densities in kg/m³, strengths in N/mm².");
            foreach (Fastener x in new[] { q.First, second ? q.Second : null }.Where(x => x != null).Distinct()) p.Facts("Fastener", x.Id + (x.Unverified ? " (its values still have to be compared with the approval)" : ""), "Source", x.Source, "$d", N(x.D, "mm"), "Length", x.L > 0 ? N(x.L, "mm") : "", "$d_1", x.Screw ? N(q.New ? x.Inner : x.DInner, "mm") : "", "$d_h", N(x.DHead, "mm"), "$l_g", N(x.LThread, "mm"), "$f_u", N(x.Fu, "N/mm²"), "$M_y.Rk", N(x.My, "Nmm"), "$f_ax.k", N(x.Fax, "N/mm²"), "$f_head.k", N(x.Fhead, "N/mm²"), "$rho_a", N(x.RhoA, "kg/m³"), "$f_tens.k", N(x.Ftens / 1000, "kN"));
            p.Chapter("Checks");
            foreach (KeyValuePair<JointRow, JointForce> x in strength)
            {
                CheckRow r = x.Key.Row; JointForce w = x.Value; p.Section(r.Name); string load = plates && w.Layers != null && w.Layers.Count == q.Layers.Count ? ": " + string.Join("; ", q.Layers.Select((l, i) => l.Name + " " + N(w.Layers[i][0]) + " kN to the right, " + N(w.Layers[i][1]) + " kN up, " + N(w.Layers[i].Length > 2 ? w.Layers[i][2] : 0) + " kNm")) : bolts ? "" : along ? ": " + N(Math.Abs(w.N)) + " kN/m along the joint, " + N(w.V) + " kN/m pulling it apart" : ": V " + N(w.V) + " kN, N " + N(w.N) + " kN"; if (Math.Abs(w.Side) > 0.001) load += ", sideways " + N(Math.Abs(w.Side)) + (along ? " kN/m" : " kN"); p.Text(w.Name + load + ". " + DesignCombinations.Names[(int)w.Duration] + ", service class " + q.ServiceClass + ": k_mod " + N(JointDesign.Kmod(q, w.Duration)) + ".");
                if (r.Work != null) r.Work(p.Step); p.Check(r.Name, r.Clause, r.Ed, r.Rd, r.Unit, r.Note);
            }
            if (near.Count > 0) { p.Chapter("Distances"); p.Table(new[] { "Distance", "Rule", "Needed", "Present", "" }, near.Select(x => { CheckRow r = x.Key.Row; return new[] { r.Name, r.Clause, N(Math.Round(r.Ed, 1), r.Unit), N(Math.Round(r.Rd, 1), r.Unit), r.Done && r.Eta <= 1.0000001 ? "OK" : "too small" }; }), "llrru"); }
            return p;
        }
    }
}
