using System;
using System.Collections.Generic;
using System.Linq;
using AxisVM;
using AxisVM_plugin.Core;
using Nextra.Results;

internal static partial class TimberToolsChecks
{
    private static int Hinge(int line, int domain, double kx, double turn)
    {
        REdgeConnectionRec h = new REdgeConnectionRec { LineId = line, DomainId = domain, Stiffnesses = new RStiffnesses { x = kx, y = K, z = K, xx = turn, yy = K, zz = K } }; return m.EdgeConnections.Add(ref h);
    }
    private static int Link(int master, int slave, int m1, int m2, int s1, int s2, double position, double kx)
    {
        int a = Line(m1, s1), b = Line(m2, s2);
        RLLLinkElementRec r = new RLLLinkElementRec { MasterLine = master, SlaveLine = slave, MasterStartLink = a, MasterEndLink = b, PositionType = EBeamRibDistributionType.brdtLength, Position = position, Stiffnesses = new RStiffnesses { x = kx, y = K, z = K, xx = K, yy = K, zz = K } };
        return m.LinkElements.AddLL(ref r);
    }
    private static void Mesh(double size)
    {
        RDomainMeshParameters_V171 mesh = new RDomainMeshParameters_V171 { MeshSize = size, MeshType = EMeshType.mtAdaptive, MeshGeometryType = EMeshGeometryType.mgtMixedQuadTriangle, QuadMeshQuality = 6 };
        m.SelectAll(No); for (int i = 1; i <= m.Domains.Count; i++) m.Domains.set_Selected(i, Yes); Array x, y, z; m.Domains.GenerateMeshOnSelectedDomains_V171(ref mesh, out x, out y, out z);
    }
    private static void Push(int line, int lc, double length, double x, double y, double z)
    {
        RLoadRibDistributed q = new RLoadRibDistributed { LoadCaseId = lc, LineId = line, SystemGLR = ESystem.sysGlobal, qx1 = x, qx2 = x, qy1 = y, qy2 = y, qz1 = z, qz2 = z, Position2 = length, DistributionType = EBeamRibDistributionType.brdtLength, Trapezoid = No };
        if (m.Loads.AddRibDistributed(ref q) <= 0) Check(false, "load on line " + line);
    }

    /// <summary>How AxisVM's edge hinges and line links behave: what the tool "Panel fasteners" is built on.</summary>
    private static void PanelMechanics()
    {
        int steel = m.Materials.AddFromCatalog(ENationalDesignCode.ndcEuroCode, "S 235"), sec = m.CrossSections.AddRectangular("60x300", 0.06, 0.3, ECrossSectionProcess.cspOther), thin = m.CrossSections.AddRectangular("10x10", 0.01, 0.01, ECrossSectionProcess.cspOther), lc = Case("Q");
        double E = m.Materials.Item[steel].ex, G = E / 2 / (1 + m.Materials.Item[steel].Nux); RPoint3d e0 = new RPoint3d(); RSurfaceAttr at = new RSurfaceAttr { SurfaceType = ESurfaceType.stShell, Thickness = 0.018, MaterialId = steel };

        // (a) sheet 2 x 2 m, bottom edge held, pushed along the top edge; a stud in the middle: none / linked / sheet cut at it
        string[] names = { "sheet alone", "stud linked", "sheet cut at the stud" }; int[] top = new int[3]; double k = 20000, push = 100;
        for (int c = 0; c < 3; c++)
        {
            double x = c * 5; int[] n = { m.Nodes.Add(x, 0, 0), m.Nodes.Add(x + 1, 0, 0), m.Nodes.Add(x + 2, 0, 0), m.Nodes.Add(x + 2, 2, 0), m.Nodes.Add(x + 1, 2, 0), m.Nodes.Add(x, 2, 0) }; int[] ed = new int[6]; for (int i = 0; i < 6; i++) ed[i] = Line(n[i], n[(i + 1) % 6]); top[c] = n[4];
            int mid = c > 0 ? Line(n[1], n[4]) : 0; List<int> doms = new List<int>();
            if (c == 2) { doms.Add(m.Domains.Add(Ids(ed[0], mid, ed[4], ed[5]), ref at)); doms.Add(m.Domains.Add(Ids(ed[1], ed[2], ed[3], mid), ref at)); foreach (int d in doms) Hinge(mid, d, k / 2, K); m.Lines.Item[mid].DefineAsRib(steel, thin, thin, ref e0, ref e0); }
            else doms.Add(m.Domains.Add(Ids(ed), ref at));
            if (c == 1) { int a = m.Nodes.Add(x + 1, 0, -0.1), b = m.Nodes.Add(x + 1, 2, -0.1), stud = Line(a, b); m.Lines.Item[stud].DefineAsRib(steel, thin, thin, ref e0, ref e0); Check(Link(mid, stud, n[1], n[4], a, b, 0.009, k) > 0, "link between sheet and stud"); }
            foreach (int i in new[] { 0, 1 }) { RStiffnesses s = new RStiffnesses { x = K, y = K, z = K, xx = K, yy = K, zz = K }; RNonLinearity nl = new RNonLinearity(); RResistances rs = new RResistances(); if (m.LineSupports.AddEdgeGlobal(ref s, ref nl, ref rs, ed[i], 0, 0, doms[c == 2 ? i : 0], 0) <= 0) Check(false, "edge support"); }
            // sides held against moving in y: the sheet can only shear
            foreach (int i in new[] { 3, 4 }) { m.Lines.Item[ed[i]].DefineAsRib(steel, thin, thin, ref e0, ref e0); Push(ed[i], lc, 1, push, 0, 0); }
        }
        // (b) a rib on the free edge of one sheet, pushed along it
        int e1 = m.Nodes.Add(0, 10, 0), e2 = m.Nodes.Add(0, 12, 0), e3 = m.Nodes.Add(1, 12, 0), e4 = m.Nodes.Add(1, 10, 0), edge = Line(e1, e2), l2 = Line(e2, e3), far = Line(e3, e4), l4 = Line(e4, e1), dom = m.Domains.Add(Ids(edge, l2, far, l4), ref at);
        m.Lines.Item[edge].DefineAsRib(steel, sec, sec, ref e0, ref e0); Check(Hinge(edge, dom, 1000, 0) > 0, "hinge on a contour edge"); Support(e3, 1, 1, 1, 1, 1, 1); Support(e4, 1, 1, 1, 1, 1, 1); Push(edge, lc, 2, 0, 5, 0);
        // (c) joist with a sheet on it, simply supported at the joist, the slip plane at the interface: T-section of the gamma method
        double L = 5, b0 = 0.6, t = 0.018, arm = 0.15 + t / 2, slip = 9e5, q0 = 10; int[] tn = { m.Nodes.Add(0, 20, 0), m.Nodes.Add(L, 20, 0), m.Nodes.Add(L, 20.3, 0), m.Nodes.Add(L, 20.6, 0), m.Nodes.Add(0, 20.6, 0), m.Nodes.Add(0, 20.3, 0) }; int[] te = new int[6]; for (int i = 0; i < 6; i++) te[i] = Line(tn[i], tn[(i + 1) % 6]);
        int sheet = m.Domains.Add(Ids(te), ref at), on = Line(tn[5], tn[2]), j1 = m.Nodes.Add(0, 20.3, -arm), j2 = m.Nodes.Add(L, 20.3, -arm), joist = Line(j1, j2); m.Lines.Item[joist].DefineAsRib(steel, sec, sec, ref e0, ref e0);
        Check(sheet > 0 && Link(on, joist, tn[5], tn[2], j1, j2, t / 2, slip) > 0, "link between sheet and joist"); Support(j1, 1, 1, 1, 1, 0, 1); Support(j2, 0, 1, 1, 1, 0, 1); Push(joist, lc, L, 0, 0, -q0);
        Mesh(0.25); LiveResults live = Solve("Panel mechanics"); ResultTable u = Table(live, "displacements", "Q");
        double[] moved = new double[3]; for (int c = 0; c < 3; c++) { moved[c] = u.Rows.First(r => r.Element.Id == top[c]).Values[0]; Console.WriteLine("      " + names[c] + ": top moves " + moved[c].ToString("0.00000") + " mm; shear alone by hand " + (push * 2 * 2 / (G * t * 2) * 1000).ToString("0.00000")); }
        Check(Math.Abs(moved[1] / moved[0] - 1) < 0.01, "a linked stud leaves the shear stiffness of the sheet as it is"); Check(moved[2] / moved[0] > 1.05, "a sheet cut at the stud gets softer in shear (" + (moved[2] / moved[0]).ToString("0.00") + " x): not to be used for walls");
        foreach (ResultRow r in u.Rows.Where(r => r.Point[1] > 9.9 && r.Point[1] < 12.1 && r.Point[0] < 0.01).Take(3)) Console.WriteLine("      edge rib moves " + r.Values[1].ToString("0.0000") + " mm, by hand 5 / 1000 = 5.0");
        double A1 = b0 * t, A2 = 0.018, g1 = 1 / (1 + Math.PI * Math.PI * E * A1 / (slip * L * L)), h = arm, a2 = g1 * A1 * h / (g1 * A1 + A2), a1 = h - a2, EI = E * (b0 * t * t * t / 12 + g1 * A1 * a1 * a1 + 0.06 * 0.027 / 12 + A2 * a2 * a2);
        double w = 5 * q0 * Math.Pow(L, 4) / 384 / EI * 1000, ws = q0 * L * L / 8 / (G * A2 / 1.2) * 1000, w0 = 5 * q0 * Math.Pow(L, 4) / 384 / (E * 0.06 * 0.027 / 12) * 1000;
        double got = -u.Rows.Where(r => Math.Abs(r.Point[1] - 20.3) < 0.001 && r.Point[2] < 0.001).OrderBy(r => Math.Abs(r.Point[0] - L / 2)).First().Values[2]; Near(got, w + ws, 0.03, "joist + sheet with slip, gamma method (gamma " + g1.ToString("0.00") + ", joist alone " + (w0 + ws).ToString("0.000") + ") [mm]");
    }

    /// <summary>A joist along the edge of a sheet, five ways to give it the slip of the fasteners; each a T-section of the gamma method.</summary>
    private static void EdgeMechanics()
    {
        int steel = m.Materials.AddFromCatalog(ENationalDesignCode.ndcEuroCode, "S 235"), sec = m.CrossSections.AddRectangular("60x300", 0.06, 0.3, ECrossSectionProcess.cspOther), thin = m.CrossSections.AddRectangular("5x5", 0.005, 0.005, ECrossSectionProcess.cspOther), lc = Case("Q"); RPoint3d e0 = new RPoint3d(); double E = m.Materials.Item[steel].ex, G = E / 2 / (1 + m.Materials.Item[steel].Nux), L = 5, b = 0.6, t = 0.018, arm = 0.15 + t / 2, slip = 9e5, q0 = 10; RSurfaceAttr at = new RSurfaceAttr { SurfaceType = ESurfaceType.stShell, Thickness = t, MaterialId = steel };
        string[] name = { "rigid link + edge hinge", "slip in the link, no hinge", "rigid link + edge hinge + thin rib on the edge", "eccentric rib on the edge + edge hinge", "two sheets, eccentric rib on the joint + a hinge each", "two sheets, slip in the link, no hinge", "two sheets, rigid link + thin rib + a hinge each" }; double[] y0 = new double[7];
        for (int c = 0; c < 7; c++)
        {
            double y = y0[c] = c * 2; bool two = c > 3, ecc = c == 3 || c == 4; int a = m.Nodes.Add(0, y, 0), d = m.Nodes.Add(L, y, 0), edge = Line(a, d); List<int> doms = new List<int>();
            foreach (double w in two ? new[] { 0.3, -0.3 } : new[] { b }) { int p = m.Nodes.Add(L, y + w, 0), q = m.Nodes.Add(0, y + w, 0); doms.Add(m.Domains.Add(Ids(edge, Line(d, p), Line(p, q), Line(q, a)), ref at)); }
            int s1 = a, s2 = d, joist = edge;
            if (ecc) { RPoint3d e = new RPoint3d { x = 0, y = 0, z = -arm }; Check(m.Lines.Item[edge].DefineAsRib(steel, sec, sec, ref e, ref e) > 0, "eccentric rib"); }
            else { s1 = m.Nodes.Add(0, y, -arm); s2 = m.Nodes.Add(L, y, -arm); joist = Line(s1, s2); m.Lines.Item[joist].DefineAsRib(steel, sec, sec, ref e0, ref e0); if (c == 2 || c == 6) m.Lines.Item[edge].DefineAsRib(steel, thin, thin, ref e0, ref e0); Check(Link(edge, joist, a, d, s1, s2, t / 2, c == 1 || c == 5 ? slip : K) > 0, "link"); }
            if (c != 1 && c != 5) foreach (int dom in doms) Hinge(edge, dom, two ? slip / 2 : slip, 0);
            Support(s1, 1, 1, 1, 1, 0, 1); Support(s2, 0, 1, 1, 1, 0, 1); Push(joist, lc, L, 0, 0, -q0);
        }
        Mesh(0.25); ResultTable u = Table(Solve("Edges"), "displacements", "Q");
        Func<double, double> sag = k => { double A1 = b * t, A2 = 0.018, g = 1 / (1 + Math.PI * Math.PI * E * A1 / (k * L * L)), a2 = g * A1 * arm / (g * A1 + A2), a1 = arm - a2, EI = E * (b * t * t * t / 12 + g * A1 * a1 * a1 + 0.06 * 0.027 / 12 + A2 * a2 * a2); return (5 * q0 * Math.Pow(L, 4) / 384 / EI + q0 * L * L / 8 / (G * A2 / 1.2)) * 1000; };
        Console.WriteLine("      by hand: rigid " + sag(1e12).ToString("0.000") + ", with slip " + sag(slip).ToString("0.000") + ", loose " + sag(1).ToString("0.000") + " mm");
        for (int c = 0; c < 7; c++) Console.WriteLine("      " + name[c] + ": " + (-u.Rows.Where(r => Math.Abs(r.Point[1] - y0[c]) < 0.001 && Math.Abs(r.Point[2]) < 0.001).OrderBy(r => Math.Abs(r.Point[0] - L / 2)).First().Values[2]).ToString("0.000"));
    }

    private static void FastenerMath()
    {
        List<Fastener> all = Fasteners.Load(); Check(all.Count > 80 && all.Select(f => f.Id).Distinct().Count() == all.Count, all.Count + " fasteners to choose from, each name once"); Fastener n = Fasteners.Find(all, "Nail 2.8x65"), s = Fasteners.Find(all, "Screw 6x100");
        Near(n.Kser(420, 420), Math.Pow(420, 1.5) * Math.Pow(2.8, 0.8) / 30, 1e-9, "nail 2.8, K = rho^1.5 d^0.8 / 30, Table 11.12 [N/mm]"); Near(n.Kser2004(420, 420, true), Math.Pow(420, 1.5) * 2.8 / 23, 1e-9, "the same nail pre-drilled, rho^1.5 d / 23 [N/mm]");
        Near(s.Kser(600, 420), 60 * Math.Pow(0.65 * 6, 1.7) * Math.Pow(Math.Sqrt(600.0 * 420) / 420, 1.1), 1e-9, "screw 6 with d1 = 0.65 d, two densities, Table 11.12 [N/mm]"); Near(s.Kser2004(600, 420, false), Math.Pow(Math.Sqrt(600.0 * 420), 1.5) * 6 / 23, 1e-9, "the same screw by the edition of 2004 [N/mm]"); Near(Slip.Of(900, SlipFor.Strength, 0, 0), 600, 1e-9, "strength: 2/3 K_ser"); Near(Slip.Of(900, SlipFor.Final, 0.6, 1.5), 900 / (1 + 2 * Math.Sqrt(0.9)), 1e-9, "with creep: kdef of the joint = 2 √(0.6 x 1.5)");
        Near(Slip.PerMetre(700, 2, 150), 2 * 700 / 0.15, 1e-9, "two rows at 150 mm [kN/m per m]"); Check(Creep.KindOf("OSB3-18") == 1 && Creep.KindOf("OSB/2") == 2 && Creep.KindOf("KERTO-S") == 0 && Creep.KindOf("S 235") == 5, "the material name gives the kind for kdef");
    }

    /// <summary>The tool itself: floor made under a sheet, a wall with members of the model, sheet joints.</summary>
    private static void PanelLive()
    {
        int steel = m.Materials.AddFromCatalog(ENationalDesignCode.ndcEuroCode, "S 235"), c24 = m.Materials.AddFromCatalog(ENationalDesignCode.ndcEuroCode, "C24"), sec = m.CrossSections.AddRectangular("45x145", 0.045, 0.145, ECrossSectionProcess.cspOther), lc = Case("Q"); RPoint3d e0 = new RPoint3d(); RSurfaceAttr at = new RSurfaceAttr { SurfaceType = ESurfaceType.stShell, Thickness = 0.012, MaterialId = steel };
        Func<double[][], int[]> loop = p => { int[] n = p.Select(q => m.Nodes.Add(q[0], q[1], q[2])).ToArray(); return Enumerable.Range(0, n.Length).Select(i => Line(n[i], n[(i + 1) % n.Length])).ToArray(); };
        // 1. floor 5 x 1.8 m, joists made along the long side at 600, no rim: 4 joists, 2 of them at edges
        int floor = m.Domains.Add(Ids(loop(new[] { new double[] { 0, 0, 0 }, new double[] { 5, 0, 0 }, new[] { 5, 1.8, 0 }, new[] { 0, 1.8, 0 } })), ref at); double edge = 8000, inside = 4000;
        AxisVM_plugin.Functions.JoistRow row = new AxisVM_plugin.Functions.JoistRow { Width = 60, Depth = 240, Material = new TimberMaterial { Name = "C24", E = 11000, G = 690, Rho = 420 }, Spacing = 600, AlongShorter = false, Rim = false };
        Run(new List<int> { floor }, new List<int>(), row, edge, inside, 2, 2, 4, "floor, joists made");
        List<int> joists = Enumerable.Range(1, m.Lines.Count).Where(l => m.Lines.Item[l].LineType == ELineType.ltRib && LinkState.NodeXyz(m, m.Lines.Item[l].StartNode)[2] < -0.05).ToList(); Check(joists.Count == 4 && joists.All(l => Math.Abs(LinkState.NodeXyz(m, m.Lines.Item[l].StartNode)[2] + 0.126) < 1e-6), "4 joists lie half a joist and half a sheet below: " + joists.Count);
        // each joist gets the load that makes it sag as much as the others by hand, so that the sheet has nothing to share out
        double E2 = 11e6 / 1.6, G2 = 0.69e6 / 1.6, E1 = m.Materials.Item[steel].ex, A2 = 0.06 * 0.24, arm = 0.126;
        Func<double, double, double> sag = (b, slip) => { double A1 = b * 0.012, g = 1 / (1 + Math.PI * Math.PI * E1 * A1 / (slip * 25)), a2 = g * E1 * A1 * arm / (g * E1 * A1 + E2 * A2), a1 = arm - a2, EI = E1 * b * Math.Pow(0.012, 3) / 12 + g * E1 * A1 * a1 * a1 + E2 * 0.06 * Math.Pow(0.24, 3) / 12 + E2 * A2 * a2 * a2; return (5 * 625.0 / 384 / EI + 25 / 8.0 / (G2 * A2 / 1.2)) * 1000; };
        double qEdge = 1.8 * sag(0.6, inside) / sag(0.3, edge);
        foreach (int l in joists) { Support(m.Lines.Item[l].StartNode, 1, 1, 1, 1, 0, 1); Support(m.Lines.Item[l].EndNode, 0, 1, 1, 1, 0, 1); double y = LinkState.NodeXyz(m, m.Lines.Item[l].StartNode)[1]; Push(l, lc, 5, 0, 0, y < 0.1 || y > 1.7 ? -qEdge : -1.8); }
        // 2. wall 2.4 x 1.2 m in the xz plane, made with plates, on the other side
        int wall = m.Domains.Add(Ids(loop(new[] { new double[] { 0, 5, 0 }, new[] { 2.4, 5, 0 }, new[] { 2.4, 5, 2.7 }, new[] { 0, 5, 2.7 } })), ref at); row = new AxisVM_plugin.Functions.JoistRow { Width = 45, Depth = 145, Material = row.Material, Spacing = 600, AlongShorter = false, Rim = true, OtherSide = true };
        Run(new List<int> { wall }, new List<int>(), row, edge, inside, 2 + 8, 3, 5 + 8, "wall with plates, studs made");
        // 3. two sheets that share an edge with a member in it, and one selected member that runs under both: cut at the joint
        int[] first = loop(new[] { new double[] { 0, 10, 0 }, new double[] { 2, 10, 0 }, new double[] { 2, 11, 0 }, new double[] { 0, 11, 0 } }); int sa = m.Domains.Add(Ids(first), ref at), p1 = m.Nodes.Add(4, 10, 0), p2 = m.Nodes.Add(4, 11, 0), n1 = LinkState.LineNodes(m, first[1])[0], n2 = LinkState.LineNodes(m, first[1])[1]; int sb = m.Domains.Add(Ids(Line(n1, p1), Line(p1, p2), Line(p2, n2), first[1]), ref at);
        m.Lines.Item[first[1]].DefineAsTimberRib(c24, 1, 0.6, sec, sec, ref e0, ref e0); int long1 = Line(m.Nodes.Add(-0.5, 10.5, -0.1), m.Nodes.Add(4.5, 10.5, -0.1)); m.Lines.Item[long1].DefineAsTimberRib(c24, 1, 0.6, sec, sec, ref e0, ref e0); int stray = Line(m.Nodes.Add(0, 30, 0), m.Nodes.Add(1, 30, 0)); m.Lines.Item[stray].DefineAsTimberRib(c24, 1, 0.6, sec, sec, ref e0, ref e0);
        int hinges = m.EdgeConnections.Count, links = m.LinkElements.Count; Run(new List<int> { sa, sb }, new List<int> { long1, stray }, null, edge, inside, 4, 2, 0, "two sheets over one long member");   // the joint line is cut where the member passes: 2 pieces x 2 sheets
        List<int> again = Enumerable.Range(1, m.Lines.Count).Where(l => m.Lines.Item[l].LineType == ELineType.ltRib && Math.Abs(LinkState.NodeXyz(m, m.Lines.Item[l].StartNode)[2] + 0.1) < 1e-6 && Math.Abs(LinkState.NodeXyz(m, m.Lines.Item[l].StartNode)[1] - 10.5) < 1e-6).ToList();
        AxisVM_plugin.Functions.PanelFastenerFunction.Done twice = AxisVM_plugin.Functions.PanelFastenerFunction.Run(m, new List<int> { sa, sb }, again, null, 5000, inside); Check(m.EdgeConnections.Count == hinges + 4 && m.LinkElements.Count == links + 2, "a second run replaces the hinges and doubles nothing (" + (m.EdgeConnections.Count - hinges) + " hinges, " + (m.LinkElements.Count - links) + " links)"); foreach (string x in twice.Notes) Console.WriteLine("      note: " + x);
        AxisVM_plugin.Functions.PanelFastenerFunction.Run(m, new List<int> { sa, sb }, again, null, 5000, 1000); RLinkElementRec lk = new RLinkElementRec(); m.LinkElements.GetRec(m.LinkElements.Count, ref lk); Check(m.LinkElements.Count == links + 2 && Math.Abs(lk.LLLinkElementRec.Stiffnesses.x - 1000) < 1, "and a link inside a sheet takes the new stiffness: " + lk.LLLinkElementRec.Stiffnesses.x);
        REdgeConnectionRec h = new REdgeConnectionRec(); m.EdgeConnections.GetRec(m.EdgeConnections.Count, ref h); Check(Math.Abs(h.Stiffnesses.x - 5000) < 1 && Math.Abs(h.Stiffnesses.y - 5000) < 1, "the hinge has the new stiffness along and across the edge: " + h.Stiffnesses.x + ", " + h.Stiffnesses.y);

        Mesh(0.3); LiveResults live = Solve("Panel"); ResultTable u = Table(live, "displacements", "Q");
        foreach (double y in new[] { 0.6, 0.0 })
        {
            double got = -u.Rows.Where(r => Math.Abs(r.Point[1] - y) < 0.001 && Math.Abs(r.Point[2]) < 0.001 && Math.Abs(r.Point[0] - 2.5) < 0.2).OrderBy(r => Math.Abs(r.Point[0] - 2.5)).First().Values[2], b = y > 0 ? 0.6 : 0.3, k = y > 0 ? inside : edge, q = y > 0 ? 1.8 : qEdge;
            Near(got, q * sag(b, k), 0.05, "floor: deflection of " + (y > 0 ? "an inner" : "an edge") + " joist with slip, gamma method (rigid " + (q * sag(b, 1e9)).ToString("0.00") + ", loose " + (q * sag(b, 1e-3)).ToString("0.00") + ") [mm]");
        }
    }
    /// <summary>One domain as drawn, 2.4 x 2.7 m with sheets of 1.2 m: cut at the joint only, the loads and the line support stay whole.</summary>
    private static void SheetJoints()
    {
        int steel = m.Materials.AddFromCatalog(ENationalDesignCode.ndcEuroCode, "S 235"), lc = Case("Q"); RSurfaceAttr at = new RSurfaceAttr { SurfaceType = ESurfaceType.stShell, Thickness = 0.012, MaterialId = steel }; double[][] c = { new double[] { 0, 0, 0 }, new[] { 2.4, 0, 0 }, new[] { 2.4, 0, 2.7 }, new[] { 0, 0, 2.7 } };
        int[] n = c.Select(q => m.Nodes.Add(q[0], q[1], q[2])).ToArray(), e = Enumerable.Range(0, 4).Select(i => Line(n[i], n[(i + 1) % 4])).ToArray(); int wall = m.Domains.Add(Ids(e), ref at);
        RLoadDomainConstant q0 = new RLoadDomainConstant { LoadCaseId = lc, DomainId = wall, SystemGLR = ESystem.sysGlobal, DistributionType = ESurfaceDomainDistributionType.sddtSurface, qy = 2 }; Check(m.Loads.AddDomainConstant(ref q0) > 0, "load on the wall");
        RStiffnesses s = new RStiffnesses { x = K, y = K, z = K, xx = K, yy = K, zz = K }; RNonLinearity nl = new RNonLinearity(); RResistances rs = new RResistances(); Check(m.LineSupports.AddEdgeGlobal(ref s, ref nl, ref rs, e[0], 0, 0, wall, 0) > 0, "support along the foot");
        AxisVM_plugin.Functions.JoistRow row = new AxisVM_plugin.Functions.JoistRow { Width = 45, Depth = 145, Material = new TimberMaterial { Name = "C24", E = 11000, G = 690, Rho = 420 }, Spacing = 600, AlongShorter = false, Rim = true };
        AxisVM_plugin.Functions.PanelFastenerFunction.Done r = AxisVM_plugin.Functions.PanelFastenerFunction.Run(m, new List<int> { wall }, new List<int>(), row, 8000, 4000, 1200); foreach (string x in r.Notes) Console.WriteLine("      note: " + x);
        Check(m.Domains.Count == 2, "one joint at 1200 mm: " + m.Domains.Count + " domains"); Check(r.Hinges == 12 && r.Links == 2 && r.Joists == 13, r.Hinges + " hinges (8 at the rails, 2 at the sides, 2 at the joint), " + r.Links + " links at the 2 studs inside sheets, " + r.Joists + " members");
        List<double> areas = Enumerable.Range(1, m.Domains.Count).Select(i => m.Domains.Item[i].Area).ToList(); Check(areas.All(a => Math.Abs(a - 3.24) < 1e-6), "both sheets 1.2 x 2.7 m: " + string.Join(", ", areas.Select(a => a.ToString("0.###"))));
        Check(m.LineSupports.Count == 4, "the support is on the 4 pieces of the foot, once each: " + m.LineSupports.Count); Mesh(0.3); ResultTable t = Table(Solve("Sheet joints"), "line_reactions", "Q");
        double sum = 0;   // three values per piece, a parabola between them
        foreach (IGrouping<int, ResultRow> g in t.Rows.GroupBy(x => x.Element.Id)) { List<ResultRow> o = g.OrderBy(x => x.Point[0]).ToList(); sum += (o[0].Values[1] + 4 * o[1].Values[1] + o[2].Values[1]) / 6 * (o[2].Point[0] - o[0].Point[0]); }
        Near(Math.Abs(sum), 2 * 2.4 * 2.7, 0.03, "the whole load arrives at the foot after the cut [kN]");
        // 4.8 x 2.4 m, joists along the shorter side, sheets 1.2 m wide: after the cut the shorter side of a sheet is the other one, the joists must not turn
        int[] fn = { m.Nodes.Add(0, 20, 0), m.Nodes.Add(4.8, 20, 0), m.Nodes.Add(4.8, 22.4, 0), m.Nodes.Add(0, 22.4, 0) }; int floor = m.Domains.Add(Ids(Enumerable.Range(0, 4).Select(i => Line(fn[i], fn[(i + 1) % 4])).ToArray()), ref at); row.AlongShorter = true; row.Rim = false; r = AxisVM_plugin.Functions.PanelFastenerFunction.Run(m, new List<int> { floor }, new List<int>(), row, 8000, 4000, 1200);
        Check(r.Joists == 9 && r.Made.Distinct().All(l => { int[] e2 = LinkState.LineNodes(m, m.Lines.get_IndexOfUID(l)); return e2 == null || Math.Abs(LinkState.NodeXyz(m, e2[0])[0] - LinkState.NodeXyz(m, e2[1])[0]) < 1e-6; }), "a floor cut into 4 sheets keeps its joists across the 2.4 m: " + r.Joists + " joists");
    }

    private static void Run(List<int> sheets, List<int> members, AxisVM_plugin.Functions.JoistRow row, double edge, double inside, int hinges, int links, int made, string what)
    {
        int h = m.EdgeConnections.Count, l = m.LinkElements.Count; AxisVM_plugin.Functions.PanelFastenerFunction.Done r = AxisVM_plugin.Functions.PanelFastenerFunction.Run(m, sheets, members, row, edge, inside); foreach (string n in r.Notes) Console.WriteLine("      note: " + n);
        Check(r.Hinges == hinges && r.Links == links && r.Joists == made && m.EdgeConnections.Count == h + hinges, what + ": " + r.Hinges + " hinges (" + hinges + "), " + r.Links + " links inside (" + links + "), " + r.Joists + " members made (" + made + ")");
    }
}
