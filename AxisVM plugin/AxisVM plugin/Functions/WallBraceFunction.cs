using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using AxisVM;
using AxisVM_plugin.Core;
using AxisVM_plugin.UI;
using Nextra.Ui;

namespace AxisVM_plugin.Functions
{
    public enum FootIn { Brace, Springs, Nowhere }

    /// <summary>What to put in the model for a wall.</summary>
    public sealed class BraceChoice
    {
        /// <summary>Two crossing diagonals with half of EA each, or one with all of it; TensionOnly: two with all of it, for a nonlinear analysis.</summary>
        public bool One, TensionOnly; public FootIn Foot = FootIn.Brace;
        /// <summary>Studs and rails, from the outline of the sheet. mm.</summary>
        public bool Frame; public double Width = 45, Depth = 145; public TimberMaterial Material; public int ServiceClass = 1;
        public bool RemoveSheet;
    }

    /// <summary>"Stud wall brace": sheathing, fasteners and hold-downs of a stud wall as one or two diagonals with the same sway stiffness.</summary>
    public static class WallBraceFunction
    {
        private const string Title = "Stud wall brace"; private const double Rigid = 1e10, BraceE = 210e6;

        /// <summary>A wall found in the model: an upright rectangle, from a domain or from the members around it.</summary>
        internal sealed class Found { public int DomainUid; public string Name = ""; public double[] A, U; public double B, H, T; public string Material = ""; internal double[] At(double u, double z) { return new[] { A[0] + u * U[0], A[1] + u * U[1], A[2] + z }; } }
        internal sealed class Done { public int Braces, Members, Springs; public double EA; public readonly List<string> Notes = new List<string>(); public readonly List<int> Diagonals = new List<int>(); }

        public static int Execute(IAxisVMApplication app)
        {
            Bitmap icon = ModelScene.Icon("WallBrace");
            try
            {
                IAxisVMModel model = app.Models.Item[1]; if (model == null) return -1; List<string> notes = new List<string>(); List<Found> walls = Find(model, PanelFastenerFunction.Selected(model), SectionModifierFunction.SelectedLines(model), notes);
                if (walls.Count == 0) { Kit.Say(null, icon, Title, "No wall is selected", "Select upright rectangular domains, or the studs and rails of one wall. Then start the tool again." + (notes.Count > 0 ? " " + string.Join(" ", notes) : ""), Tone.Info); return 1; }
                using (WallBraceForm f = new WallBraceForm(walls, TimberMaterials.Load(app, model), Fasteners.Load()))
                {
                    f.ModelPath = JoistSectionFunction.PathOf(model); if (f.ShowDialog() != System.Windows.Forms.DialogResult.OK) return 1; Done r = Run(model, walls, f.Wall, f.Choice); r.Notes.InsertRange(0, notes);
                    using (ResultForm done = new ResultForm(icon, Title, Kit.Count(walls.Count, "wall has", "walls have") + " a brace.", r.Braces > 0 ? Tone.Good : Tone.Warn, new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>(r.Braces.ToString(), "diagonals"), new KeyValuePair<string, string>(r.Members.ToString(), "studs and rails made"), new KeyValuePair<string, string>(r.Springs.ToString(), "springs under end studs") }, r.Notes)) done.ShowDialog();
                }
            }
            catch (Exception ex) { Kit.Say(null, icon, Title, "Stud wall brace stopped", ex.Message, Tone.Bad); return 0; }
            return 1;
        }

        internal static List<Found> Find(IAxisVMModel m, List<int> domains, List<int> lines, List<string> notes)
        {
            List<Found> all = new List<Found>();
            foreach (int d in domains)
            {
                List<double[]> p = LinkState.ContourLines(m, d).SelectMany(l => LinkState.LineNodes(m, l)).Distinct().Select(n => LinkState.NodeXyz(m, n)).ToList(); string why; Found f = Rectangle(p, out why);
                if (f != null && Math.Abs(m.Domains.Item[d].Area - f.B * f.H) > 0.01 * f.B * f.H) { f = null; why = "is not a full rectangle; a wall with an opening counts only beside the opening, so draw those pieces as walls"; }
                if (f != null && LinkState.HoleLines(m, d).Count > 0) { f = null; why = "has an opening; a wall counts only beside it, so draw those pieces as walls"; }
                if (f == null) { notes.Add("Domain " + d + " " + why + "."); continue; } f.Name = "domain " + d; f.DomainUid = m.Domains.get_UID(d); f.Material = PanelFastenerFunction.MaterialOf(m, d); f.T = PanelFastenerFunction.ThicknessOf(m, d) * 1000; all.Add(f);
            }
            if (domains.Count == 0 && lines.Count > 1)
            {
                string why; Found f = Rectangle(lines.SelectMany(l => LinkState.LineNodes(m, l)).Distinct().Select(n => LinkState.NodeXyz(m, n)).ToList(), out why); if (f == null) notes.Add("The selected members: the outline " + why + "."); else { f.Name = "the selected members"; all.Add(f); }
            }
            return all;
        }

        private static Found Rectangle(List<double[]> p, out string why)
        {
            why = "is not upright"; if (p.Count < 4) return null; double[] a = p[0], far = p.OrderByDescending(q => Math.Pow(q[0] - a[0], 2) + Math.Pow(q[1] - a[1], 2)).First(); double l = Math.Sqrt(Math.Pow(far[0] - a[0], 2) + Math.Pow(far[1] - a[1], 2)); if (l < 0.1) return null;
            double[] u = { (far[0] - a[0]) / l, (far[1] - a[1]) / l }; if (p.Any(q => Math.Abs((q[0] - a[0]) * u[1] - (q[1] - a[1]) * u[0]) > 0.005)) return null; List<double> s = p.Select(q => (q[0] - a[0]) * u[0] + (q[1] - a[1]) * u[1]).ToList(); double s0 = s.Min(), s1 = s.Max(), z0 = p.Min(q => q[2]), z1 = p.Max(q => q[2]);
            foreach (double x in new[] { s0, s1 }) foreach (double z in new[] { z0, z1 }) if (!p.Where((q, i) => Math.Abs(s[i] - x) < 0.005 && Math.Abs(q[2] - z) < 0.005).Any()) { why = "is not a rectangle with level edges"; return null; }
            if (z1 - z0 < 0.3) return null; return new Found { A = new[] { a[0] + s0 * u[0], a[1] + s0 * u[1], z0 }, U = u, B = s1 - s0, H = z1 - z0 };
        }

        /// <summary>The wall of the window with the size of one in the model.</summary>
        internal static StudWall Sized(StudWall w, Found f) { return new StudWall { B = f.B, H = f.H, SheetWidth = w.SheetWidth, StudSpacing = w.StudSpacing, T = w.T, G = w.G, K = w.K, AtEdges = w.AtEdges, Inside = w.Inside, Sides = w.Sides, Foot = w.Foot }.Solve(); }

        internal static Done Run(IAxisVMModel m, List<Found> walls, StudWall like, BraceChoice c)
        {
            Done r = new Done(); foreach (Found f in walls) Sized(like, f); if (c.Frame && c.Material == null) throw new ArgumentException("Choose the material of the studs."); ModelScene.UndoStep(m, Title); m.BeginUpdate();
            try
            {
                Points points = new Points(m);
                foreach (Found f in walls)
                {
                    StudWall w = Sized(like, f); double k = c.Foot == FootIn.Brace ? w.Total : w.Racking, ea = w.EA(k) * (c.One || c.TensionOnly ? 1 : 0.5); r.EA = ea; int[] corner = { points.At(f.At(0, 0)), points.At(f.At(f.B, 0)), points.At(f.At(f.B, f.H)), points.At(f.At(0, f.H)) };
                    int material, section; Bar(m, ea, out material, out section);   // before anything of the wall is touched
                    if (c.Frame) Frame(m, points, f, w, c, r);
                    if (c.RemoveSheet && f.DomainUid > 0) { int d = m.Domains.get_IndexOfUID(f.DomainUid); if (d > 0) { m.Domains.set_Selected(d, ELongBoolean.lbFalse); m.Domains.Delete(d); points = new Points(m); } }   // deselect first: nothing that is gone stays selected
                    foreach (int[] e in c.One ? new[] { new[] { 0, 2 } } : new[] { new[] { 0, 2 }, new[] { 1, 3 } })
                    {
                        int line = Line(m, corner[e[0]], corner[e[1]]), rc = m.Lines.Item[line].DefineAsTruss(material, section, c.TensionOnly ? ELineNonLinearity.lnlTensionOnly : ELineNonLinearity.lnlTensionAndCompression, 0);
                        if (rc <= 0) throw new InvalidOperationException("AxisVM could not make the diagonal (error " + rc + ")."); r.Braces++; r.Diagonals.Add(m.Lines.get_UID(line));
                    }
                    if (c.Foot == FootIn.Springs && !double.IsNaN(w.Foot.Spring)) for (int i = 0; i < 2; i++) Spring(m, corner[i], w.Foot.Spring, r);
                    r.Notes.Add(char.ToUpper(f.Name[0]) + f.Name.Substring(1) + ", " + f.B.ToString("0.00") + " x " + f.H.ToString("0.00") + " m: sway stiffness " + (k / 1000).ToString("0.00") + " kN/mm, EA of " + (c.One ? "the diagonal " : "each diagonal ") + ea.ToString("0") + " kN.");
                }
                if (c.TensionOnly) r.Notes.Add("The diagonals take tension only: use a nonlinear analysis. A linear one lets both work and makes the wall twice as stiff.");
                else if (!c.One) r.Notes.Add("Each of the two diagonals has half of the stiffness, so a linear analysis gives the right sway. Their forces are half as well: the wall force is the sum of both.");
                r.Notes.Add("The diagonals stand for sway in the plane of the wall only. Shortening of the end studs and rails comes from the members in the model.");
                if (c.Foot == FootIn.Brace && like.Foot.Flex(1, 1) > 0) r.Notes.Add("The hold-downs are in the diagonals. Do not give the feet springs as well."); if (!c.RemoveSheet && walls.Any(f => f.DomainUid > 0)) r.Notes.Add("The sheet is still in the model and is stiff too. Delete it, or the wall counts twice.");
            }
            finally { m.EndUpdate(); try { m.Refresh(); } catch { } }
            return r;
        }

        /// <summary>The nodes of the model, read once; the tool adds nodes and takes none away.</summary>
        private sealed class Points
        {
            private readonly IAxisVMModel m; private readonly List<RPoint3d> all = new List<RPoint3d>();
            public Points(IAxisVMModel m) { this.m = m; int n = m.Nodes.Count; Array got; if (n == 0) return; if (m.Nodes.BulkGetCoord(Enumerable.Range(1, n).ToArray(), out got) <= 0 || got == null || got.Length != n) throw new InvalidOperationException("AxisVM did not give the nodes."); foreach (object o in got) all.Add((RPoint3d)o); }
            public int At(double[] p)
            {
                int i = all.FindIndex(q => Math.Abs(q.x - p[0]) + Math.Abs(q.y - p[1]) + Math.Abs(q.z - p[2]) < 0.005); if (i >= 0) return i + 1;
                int id = m.Nodes.Add(p[0], p[1], p[2]); if (id != all.Count + 1) throw new InvalidOperationException("AxisVM could not add a node (" + id + ")."); all.Add(new RPoint3d { x = p[0], y = p[1], z = p[2] }); return id;
            }
        }
        private static int Line(IAxisVMModel m, int a, int b)
        {
            int id = m.Lines.IndexOf(a, b); if (id <= 0) id = m.Lines.IndexOf(b, a); if (id > 0) return id; RLineGeomData g = new RLineGeomData(); id = m.Lines.Add(a, b, ELineGeomType.lgtStraightLine, ref g); if (id <= 0) throw new InvalidOperationException("AxisVM could not add a line (error " + id + ")."); return id;
        }

        /// <summary>A square steel bar with this EA and no mass. Not timber: AxisVM would divide its stiffness by 1 + kdef.</summary>
        private static void Bar(IAxisVMModel m, double ea, out int material, out int section)
        {
            material = m.Materials.IndexOf("Stud wall brace"); if (material <= 0) { material = m.Materials.AddTimber(ENationalDesignCode.ndcEuroCode, "", "", "Stud wall brace", 0x4C8AF0, 0x1F55D6, BraceE, BraceE, BraceE, 0.3, 0.3, 0.3, 1.2e-5, 1.2e-5, 1.2e-5, 0.001); if (material > 0) m.Materials.Item[material].MaterialType = EMaterialType.mtOther; }
            if (material <= 0 || m.Materials.Item[material].MaterialType == EMaterialType.mtTimber || Math.Abs(m.Materials.Item[material].ex / BraceE - 1) > 1e-6) throw new InvalidOperationException("AxisVM did not keep the material of the diagonals.");
            string name = "Brace EA " + ea.ToString("0") + " kN"; section = m.CrossSections.IndexOf(name); if (section > 0) return; double side = Math.Sqrt(ea / BraceE); section = m.CrossSections.AddRectangular(name, side, side, ECrossSectionProcess.cspOther);
            if (section <= 0 || Math.Abs(m.CrossSections.Item[section].aX * BraceE / ea - 1) > 0.002) throw new InvalidOperationException("AxisVM did not keep the section of the diagonals.");
        }

        private static void Frame(IAxisVMModel m, Points points, Found f, StudWall w, BraceChoice c, Done r)
        {
            int material, section; PanelFastenerFunction.Section(m, new JoistRow { Width = c.Width, Depth = c.Depth, Material = c.Material }, out material, out section); RPoint3d e0 = new RPoint3d(); double[] normal = { -f.U[1], f.U[0], 0 }; double kdef = JoistSectionFunction.Kdef(c.ServiceClass); List<double> studs = w.Studs; int[] low = studs.Select(u => points.At(f.At(u, 0))).ToArray(), high = studs.Select(u => points.At(f.At(u, f.H))).ToArray();
            Func<int, int, int> member = (a, b) => { int l = Line(m, a, b); if (m.Lines.Item[l].DefineAsTimberBeam(material, c.ServiceClass, kdef, section, section, ref e0, ref e0) <= 0) throw new InvalidOperationException("AxisVM could not make a stud."); PanelFastenerFunction.Upright(m, l, normal); r.Members++; return l; };
            // hinged in the plane of the wall only: hinged both ways, nothing would keep the rails from turning about their own axis
            for (int i = 0; i < studs.Count; i++)
            {
                IAxisVMLine l = m.Lines.Item[member(low[i], high[i])]; RReleases a = new RReleases(), b = new RReleases(); l.GetStartReleases(ref a); l.GetEndReleases(ref b); a.zz.ReleaseType = b.zz.ReleaseType = EReleaseType.rtHinged; if (l.SetStartReleases(ref a) <= 0 || l.SetEndReleases(ref b) <= 0) throw new InvalidOperationException("AxisVM refused the hinges at the ends of a stud.");
            }
            for (int i = 0; i + 1 < studs.Count; i++) { member(low[i], low[i + 1]); member(high[i], high[i + 1]); }
        }

        private static void Spring(IAxisVMModel m, int node, double kz, Done r)
        {
            for (int i = 1, iEnd = m.NodalSupports.Count; i <= iEnd; i++) if (m.NodalSupports.Item[i].NodeId == node) { r.Notes.Add("Node " + node + " has a support already; the hold-down spring was not added. Give that support " + (kz / 1000).ToString("0.0") + " kN/mm along z."); return; }
            RStiffnesses s = new RStiffnesses { x = Rigid, y = Rigid, z = kz }; RNonLinearity nl = new RNonLinearity(); RResistances rs = new RResistances(); if (m.NodalSupports.AddNodalGlobal(ref s, ref nl, ref rs, node) > 0) r.Springs++; else r.Notes.Add("AxisVM refused the spring at node " + node + ".");
        }
    }
}
