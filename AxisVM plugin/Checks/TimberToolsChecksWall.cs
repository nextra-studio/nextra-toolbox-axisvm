using System;
using System.Collections.Generic;
using System.Linq;
using AxisVM;
using AxisVM_plugin.Core;
using AxisVM_plugin.Functions;
using Nextra.Results;

internal static partial class TimberToolsChecks
{
    private static void WallMath()
    {
        // one sheet: the sums of regular rows, Σx² = a² n (n + 1) (n + 2) / 12
        double b = 1.2, h = 2.4, K1 = 800; StudWall one = new StudWall { B = b, H = h, StudSpacing = 1.2, K = K1, AtEdges = 150, G = 1080, T = 12 }.Solve(); Func<double, int, double> row = (l, n) => Math.Pow(l / n, 2) * n * (n + 1) * (n + 2) / 12;
        double sx = 2 * row(b, 8) + 2 * 15 * b * b / 4, sz = 2 * row(h, 16) + 2 * 7 * h * h / 4, slip = (sx + sz) * h * h / (K1 * sx * sz), shear = 2400 / (1080.0 * 12 * 1200);   // edges once, corners once: 2 rows of 9 and 2 columns of 15 between them
        Near(one.FromFasteners, slip, 1e-9, "wall: slip of the fasteners of one sheet [m/kN]"); Near(one.FromSheet, shear, 1e-9, "wall: shear of the sheet h / (G t b) [m/kN]");
        StudWall three = new StudWall { B = 3, H = 2.7, StudSpacing = 0.6, K = 900, AtEdges = 150, Inside = 300, G = 1080, T = 12, Sides = 2 }.Solve(); Near(three.Racking, 5329.25437, 1e-6, "wall 3.0 x 2.7 m, sheets 1.2 + 1.2 + 0.6 on both sides, against another program [kN/m]");
        Check(new StudWall { B = 3, H = 2.7, K = 900, AtEdges = 75 }.Solve().Racking > new StudWall { B = 3, H = 2.7, K = 900 }.Solve().Racking * 1.3, "closer nails make the wall stiffer");
        three.Foot = new HoldDown { Tension = 10000, Compression = 40000 }; three.Solve(); Near(three.FromFoot, 0.81 * (1 / 10000.0 + 1 / 40000.0), 1e-9, "wall: hold-down (h/b)² (1/Kt + 1/Kc) [m/kN]"); Near(1 / three.Total, 1 / three.Racking + three.FromFoot, 1e-9, "wall: the parts add up");
        double L = Math.Sqrt(9 + 7.29), c = 3 / L; Near(three.EA(1000) * c * c / L, 1000, 1e-9, "brace: EA cos² / L gives the wall's stiffness back"); Near(HoldDown.Of(10, 1000, 16, 300), 1 / (1 / 20000.0 + 300 / (210000 * 157.0)), 1e-9, "hold-down: 10 fasteners twice K_ser in series with a rod M16 [kN/m]");
        Refuses(delegate { new StudWall { B = 0, H = 2.7 }.Solve(); }, "a wall without a length is refused");
    }

    /// <summary>Three walls beside each other, pushed with 10 kN at the top: hold-down in the diagonals, as springs, one diagonal between members of the model.</summary>
    private static void WallLive()
    {
        string only = Environment.GetEnvironmentVariable("NEXTRA_WALLS"); int steel = m.Materials.AddFromCatalog(ENationalDesignCode.ndcEuroCode, "S 235"), c24 = m.Materials.AddFromCatalog(ENationalDesignCode.ndcEuroCode, "C24"), lc = Case("Q"), side = Case("W"), half = 0; RSurfaceAttr at = new RSurfaceAttr { SurfaceType = ESurfaceType.stShell, Thickness = 0.012, MaterialId = steel }; double b = 2.4, h = 2.7, F = 10;
        StudWall like = new StudWall { K = 854, Foot = new HoldDown { Tension = 12000, Compression = 60000 } }; BraceChoice make = new BraceChoice { Frame = true, Width = 100, Depth = 400, Material = new TimberMaterial { Name = "C24", E = 11000, G = 690, Rho = 420 }, RemoveSheet = true }; RPoint3d e0 = new RPoint3d(); List<string> notes = new List<string>(); int[] top = new int[3]; double[] want = new double[3];
        for (int i = 0; i < 3; i++)
        {
            if (only != null && !only.Contains(i.ToString())) continue; double y = 3 * i; int[] n = { m.Nodes.Add(0, y, 0), m.Nodes.Add(b, y, 0), m.Nodes.Add(b, y, h), m.Nodes.Add(0, y, h) }, e = Enumerable.Range(0, 4).Select(k => Line(n[k], n[(k + 1) % 4])).ToArray(); List<WallBraceFunction.Found> found; int domains = m.Domains.Count;
            if (i < 2) { int d = m.Domains.Add(Ids(e), ref at); found = WallBraceFunction.Find(m, new List<int> { d }, new List<int>(), notes); }
            else { int big = m.CrossSections.AddRectangular("400x400", 0.4, 0.4, ECrossSectionProcess.cspOther); foreach (int l in e) m.Lines.Item[l].DefineAsTimberBeam(c24, 1, 0.6, big, big, ref e0, ref e0); foreach (int l in new[] { e[1], e[3] }) { RReleases r = new RReleases(); m.Lines.Item[l].GetStartReleases(ref r); r.yy.ReleaseType = r.zz.ReleaseType = EReleaseType.rtHinged; m.Lines.Item[l].SetStartReleases(ref r); m.Lines.Item[l].SetEndReleases(ref r); } found = WallBraceFunction.Find(m, new List<int>(), e.ToList(), notes); }
            Check(found.Count == 1 && Math.Abs(found[0].B - b) < 1e-9 && Math.Abs(found[0].H - h) < 1e-9, "wall " + (i + 1) + " is found: " + (found.Count == 0 ? string.Join(" ", notes) : found[0].Name));
            make.Foot = i == 1 ? FootIn.Springs : FootIn.Brace; make.Frame = i < 2; make.One = i == 2; WallBraceFunction.Done r1 = WallBraceFunction.Run(m, found, like, make); foreach (string x in r1.Notes) Console.WriteLine("      note: " + x);
            Check(r1.Braces == (i == 2 ? 1 : 2) && r1.Members == (i < 2 ? 5 + 8 : 0) && r1.Springs == (i == 1 ? 2 : 0) && m.Domains.Count == domains, "wall " + (i + 1) + ": " + r1.Braces + " diagonals, " + r1.Members + " members, " + r1.Springs + " springs, the sheet is out"); if (i != 1) { Support(n[0], 1, 1, 1, i == 2 ? 1 : 0, 0, 0); Support(n[1], 1, 1, 1, i == 2 ? 1 : 0, 0, 0); }
            int turn = i == 2 ? 1 : 0; Support(n[2], 0, 1, 0, turn, 0, 1); Support(n[3], 0, 1, 0, turn, 0, 1);
            if (i == 0) { int stud = m.Lines.IndexOf(n[0], n[3]), p1, p2; if (stud <= 0) stud = m.Lines.IndexOf(n[3], n[0]); half = m.Nodes.Add(0, y, h / 2); Check(m.Lines.Item[stud].SplitByNode(half, out p1, out p2) == 1, "end stud cut at half height");
                foreach (int p in new[] { p1, p2 }) { RReleases ra = new RReleases(), rb = new RReleases(); IAxisVMLine l = m.Lines.Item[p]; l.GetStartReleases(ref ra); l.GetEndReleases(ref rb); Console.WriteLine("      piece " + l.StartNode + "-" + l.EndNode + " (cut at " + half + "): start zz " + ra.zz.ReleaseType + ", end zz " + rb.zz.ReleaseType); if (l.StartNode == half) { ra.zz.ReleaseType = EReleaseType.rtRigid; l.SetStartReleases(ref ra); } if (l.EndNode == half) { rb.zz.ReleaseType = EReleaseType.rtRigid; l.SetEndReleases(ref rb); } }
                RLoadNodalForce wind = new RLoadNodalForce { LoadCaseId = side, NodeId = half, Fy = 1 }; m.Loads.AddNodalForce(ref wind); } RLoadNodalForce f = new RLoadNodalForce { LoadCaseId = lc, NodeId = n[3], Fx = F / 2 }, f2 = new RLoadNodalForce { LoadCaseId = lc, NodeId = n[2], Fx = F / 2 }; m.Loads.AddNodalForce(ref f); m.Loads.AddNodalForce(ref f2); top[i] = n[2];
            StudWall w = WallBraceFunction.Sized(like, found[0]); double EAs = 11e6 / 1.6 * (i == 2 ? 0.16 : 0.04); want[i] = (F / w.Total + F * Math.Pow(h, 3) / (EAs * b * b) * (i == 2 ? 1 : 0.5)) * 1000;   // one diagonal loads one stud; two load both with half: 2 x (F h / 2b)² h / EA
        }
        Refuses(delegate { WallBraceFunction.Run(m, new List<WallBraceFunction.Found> { new WallBraceFunction.Found { A = new double[3], U = new[] { 1.0, 0 }, B = 1, H = 0, Name = "x" } }, like, make); }, "a wall without a height is refused, before anything is changed");
        LiveResults live = Solve("Stud walls"); ResultTable u = Table(live, "displacements", "Q"); if (half > 0) Near(Table(live, "displacements", "W").Rows.First(r => r.Element.Id == half).Values[1], Math.Pow(h, 3) / 48 / (11e6 / 1.6 * 0.1 * Math.Pow(0.4, 3) / 12) * 1000, 0.04, "a stud stands with its depth square to the wall, 1 kN at half height [mm]");
        for (int i = 0; i < 3; i++) if (top[i] > 0) Near(u.Rows.First(r => r.Element.Id == top[i]).Values[0], want[i], 0.02, "wall " + (i + 1) + ": 10 kN at the top moves it, wall + end studs [mm]");
    }
}
