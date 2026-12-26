using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using AxisVM_plugin.Functions;
using AxisVM_plugin.UI;
using Nextra.Report;

namespace AxisVM_plugin.Core
{
    /// <summary>The report of "Stud wall brace".</summary>
    internal static class WallBraceReport
    {
        private const double Open = double.NaN;
        private static string N(double v, string f = "0.##") { return double.IsNaN(v) ? "" : v.ToString(f, CultureInfo.InvariantCulture); }
        private static string Cap(string s) { return s.Length == 0 ? s : char.ToUpper(s[0]) + s.Substring(1); }

        public static ReportPaper Build(SlipBasis b, StudWall like, double sheetG, BraceChoice c, IList<WallBraceFunction.Found> walls, string path, IEnumerable<string> notes, bool every)
        {
            ReportPaper p = new ReportPaper("Stud wall brace", "Sway stiffness of a sheathed stud wall, and the diagonals that have the same", path); List<StudWall> each = walls.Select(f => WallBraceFunction.Sized(like, f)).ToList(); double part = c.One || c.TensionOnly ? 1 : 0.5; Func<StudWall, double> used = w => c.Foot == FootIn.Brace ? w.Total : w.Racking;
            p.Chapter("Summary"); p.Table(new[] { "Wall", "Size", "Sheets, fasteners", "With hold-downs", c.One ? "EA of the diagonal" : "EA of each diagonal" }, walls.Select((f, i) => new[] { Cap(f.Name), N(f.B) + " x " + N(f.H) + " m", N(each[i].Racking / 1000, "0.00") + " kN/mm", N(each[i].Total / 1000, "0.00") + " kN/mm", N(each[i].EA(used(each[i])) * part, "0") + " kN" }), "llrrr"); p.Notes(notes);
            p.Chapter("Basis"); FastenerWork.Facts(p, b); HoldDown d = like.Foot;
            p.Facts("Sheets on", like.Sides == 2 ? "both sides" : "one side", "Sheet width", N(like.SheetWidth * 1000) + " mm", "Stud spacing", N(like.StudSpacing * 1000) + " mm", "Diagonals", c.One ? "one" : c.TensionOnly ? "two, tension only" : "two crossing, half of the stiffness each", "Hold-downs", c.Foot == FootIn.Nowhere ? "stiff" : c.Foot == FootIn.Brace ? "in the diagonals" : "springs under the end studs");
            p.Text("The sheet is taken as rigid on a hinged frame. It turns until the energy in its fasteners is smallest (Källsner and Girhammar, elastic model). In series with that comes the shear of the sheet itself; sheets and sides stand beside each other.");
            p.Section("One fastener"); FastenerWork.Steps(p.Step, b); if (b.Rows > 1) p.Step("K = n*" + FastenerWork.Name(b.Use), "N/mm", "rows", like.K, "n", b.Rows, FastenerWork.Name(b.Use), b.K);
            p.Section("Shear modulus of the sheet"); if (b.Use == SlipFor.Final) p.Step("G = G_mean/(1 + k_def)", "N/mm²", "with creep, Table 5.5", like.G, "G_mean", sheetG, "k_def", Creep.Of(b.SheetKind, b.ServiceClass)); else p.Step("G = G_mean", "N/mm²", "", like.G, "G_mean", sheetG);
            if (c.Foot != FootIn.Nowhere) Hold(p, d, b);
            IEnumerable<int> order = Enumerable.Range(0, walls.Count).OrderBy(i => each[i].Total); foreach (int i in every ? order : order.Take(1)) One(p, walls[i], each[i], c, used(each[i]), part); return p;
        }

        private static void Hold(ReportPaper p, HoldDown d, SlipBasis b)
        {
            p.Section("Hold-down"); if (d.Pin == null) { if (!double.IsNaN(d.Tension)) p.Step("k_t = k_typed", "kN/m", "typed value", d.Tension, "k_typed", d.Tension); }
            else
            {
                p.Facts("Fastener into the stud", d.N + " x " + d.Pin.Id, "Rod", d.Rod > 0 ? "M" + N(d.Rod) + ", tensile stress area " + N(HoldDown.StressArea(d.Rod)) + " mm², free length " + N(d.RodLength) + " mm" : "stiff");
                FastenerWork.Steps(p.Step, d.Pin, Open, d.Rho, d.Rho, b.Use, 0, Creep.Of(0, b.ServiceClass), d.K); string k = FastenerWork.Name(b.Use);
                if (d.Rod > 0) p.Step("k_t = 1/(1/(n*2*" + k + ") + l/(E*A_s))", "kN/m", "steel plate: 2 K, 11.3.8.2(5); rod", d.Tension, "n", d.N, k, d.K, "l", d.RodLength, "E", 210000, "A_s", HoldDown.StressArea(d.Rod)); else p.Step("k_t = n*2*" + k, "kN/m", "steel plate: 2 K, 11.3.8.2(5)", d.Tension, "n", d.N, k, d.K);
            }
            if (!double.IsNaN(d.Compression)) p.Step("k_c = k_typed", "kN/m", "end stud on the rail, typed", d.Compression, "k_typed", d.Compression);
        }

        private static void One(ReportPaper p, WallBraceFunction.Found f, StudWall w, BraceChoice c, double used, double part)
        {
            p.Chapter(Cap(f.Name) + ", " + N(w.B) + " x " + N(w.H) + " m"); p.Picture(WallBraceForm.Picture(w, c), "The wall and its brace; 10 kN at the top. The sway is not to scale", 0.8);
            List<double> cuts = w.Sheets, studs = w.Studs; List<KeyValuePair<double, int>> widths = new List<KeyValuePair<double, int>>(); List<double[]> of = new List<double[]>();
            for (int i = 0; i + 1 < cuts.Count; i++)
            {
                double a = cuts[i], b = cuts[i + 1] - a; List<double[]> q = StudWall.Points(b, w.H, w.AtEdges, w.Inside, studs.Where(u => u > a + 1e-6 && u < a + b - 1e-6).Select(u => u - a)); double sx = q.Sum(x => x[0] * x[0]), sz = q.Sum(x => x[1] * x[1]);
                int k = of.FindIndex(o => Math.Abs(o[0] - b) < 1e-6 && Math.Abs(o[1] - sx) < 1e-9 && Math.Abs(o[2] - sz) < 1e-9); if (k < 0) of.Add(new[] { b, sx, sz, q.Count, 1 }); else of[k][4]++;
            }
            List<string> sum = new List<string>(); List<object> found = new List<object> { "n_side", w.Sides };
            for (int i = 0; i < of.Count; i++)
            {
                double[] o = of[i]; string s = of.Count == 1 ? "" : "." + (i + 1); p.Section((o[4] > 1 ? N(o[4]) + " sheets" : "Sheet") + " of " + N(o[0] * 1000) + " x " + N(w.H * 1000) + " mm");
                p.Text(N(o[3]) + " fasteners per sheet; x and z are measured from the middle of the sheet. Σ x² = " + Formula.Number(o[1]) + " m², Σ z² = " + Formula.Number(o[2]) + " m²."); double fast = p.Step("k_f" + s + " = K*S_x*S_z/((S_x + S_z)*h^2)", "kN/m", "fasteners, S = Σ x², Σ z²", Open, "K", w.K, "S_x", o[1], "S_z", o[2], "h", w.H), sheet = p.Step("k_s" + s + " = G*t*b/h", "kN/m", "shear of the sheet", Open, "G", w.G, "t", w.T, "b", o[0], "h", w.H);
                double one = p.Step("k_" + (i + 1) + " = 1/(1/k_f" + s + " + 1/k_s" + s + ")", "kN/m", "one sheet", Open, "k_f" + s, fast, "k_s" + s, sheet); sum.Add((o[4] > 1 ? N(o[4]) + "*" : "") + "k_" + (i + 1)); found.Add("k_" + (i + 1)); found.Add(one);
            }
            p.Section("The wall"); p.Step("k_wall = n_side*" + (sum.Count > 1 ? "(" + string.Join(" + ", sum) + ")" : sum[0]), "kN/m", "sheets and sides", w.Racking, found.ToArray());
            HoldDown d = w.Foot; bool t = !double.IsNaN(d.Tension), r = !double.IsNaN(d.Compression); if (t || r) p.Step("k_tot = 1/(1/k_wall + h^2/b^2*(" + (t ? "1/k_t" : "") + (t && r ? " + " : "") + (r ? "1/k_c" : "") + "))", "kN/m", "the wall turns on its feet", w.Total, "k_wall", w.Racking, "h", w.H, "b", w.B, "k_t", d.Tension, "k_c", d.Compression);
            string k0 = used == w.Racking && !(c.Foot == FootIn.Brace && (t || r)) ? "k_wall" : "k_tot"; p.Section("The brace"); double l = p.Step("L = sqrt(b^2 + h^2)", "m", "diagonal", w.Diagonal, "b", w.B, "h", w.H); p.Step("EA = " + (part == 1 ? "" : "0.5*") + k0 + "*L^3/b^2", "kN", part == 1 ? "" : "each of the two diagonals", w.EA(used) * part, k0, used, "L", l, "b", w.B);
            if (c.Foot == FootIn.Springs && !double.IsNaN(d.Spring)) p.Step("k_spring = 2/(" + (t ? "1/k_t" : "") + (t && r ? " + " : "") + (r ? "1/k_c" : "") + ")", "kN/m", "under each end stud, both directions", d.Spring, "k_t", d.Tension, "k_c", d.Compression);
            double all = 1 / w.Total; p.Table(new[] { "Part of the sway", "Per kN", "Share" }, new[] { new[] { "Fasteners", Formula.Number(w.FromFasteners * 1000) + " mm", N(100 * w.FromFasteners / all, "0") + " %" }, new[] { "Sheet", Formula.Number(w.FromSheet * 1000) + " mm", N(100 * w.FromSheet / all, "0") + " %" }, new[] { "Hold-downs", Formula.Number(w.FromFoot * 1000) + " mm", N(100 * w.FromFoot / all, "0") + " %" } }, "lrr");
        }
    }
}
