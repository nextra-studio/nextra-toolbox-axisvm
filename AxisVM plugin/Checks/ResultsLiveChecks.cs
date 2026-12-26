// Live checks of the results reader (Core\ModelResults.cs) and the results file (Shared\Results): values against hand
// calculations and against the sum of the loads, linear and nonlinear, then the file written and read back.
// Usage: scripts\Check-Results.ps1 [-AxisVMDir 'C:\AXISVM 27'] [-OutputDir D:\out]. Starts its own AxisVM and closes it again.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AxisVM;
using AxisVM_plugin.Core;
using Nextra.Results;
using LinkState = AxisVM_plugin.Core.LinkState;

internal static class ResultsLiveChecks
{
    private const ELongBoolean Yes = ELongBoolean.lbTrue, No = ELongBoolean.lbFalse;
    private const double K = 1e10;
    private static int failures;
    private static IAxisVMModel m;

    /// <summary>AxisVM 2027 leaves an analysis unfinished now and then (about 1 run in 5, December 2026; cause unknown): one second try, never a silent one.</summary>
    private static void Again(string kind, string why) { Console.WriteLine("      SECOND TRY: the " + kind + " analysis came back unfinished [" + (why ?? "").Trim() + "]"); System.Threading.Thread.Sleep(1500); }
    private static void Check(bool ok, string name) { Console.WriteLine((ok ? "PASS  " : "FAIL  ") + name + "  (" + clock.Elapsed.TotalSeconds.ToString("0") + " s)"); if (!ok) failures++; }
    private static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    private static void Near(double got, double want, double share, string name)
    {
        Check(Math.Abs(got - want) <= Math.Max(1e-6, Math.Abs(want) * share), name + ": " + got.ToString("0.#####") + ", by hand " + want.ToString("0.#####"));
    }
    private static Array Ids(params int[] ids) { Array a = Array.CreateInstance(typeof(int), new[] { ids.Length }, new[] { 1 }); for (int i = 0; i < ids.Length; i++) a.SetValue(ids[i], i + 1); return a; }
    private static int Line(int a, int b) { RLineGeomData g = new RLineGeomData(); return m.Lines.Add(a, b, ELineGeomType.lgtStraightLine, ref g); }

    private static void Support(int node, params int[] on)
    {
        RStiffnesses s = new RStiffnesses { x = on[0] * K, y = on[1] * K, z = on[2] * K, xx = on[3] * K, yy = on[4] * K, zz = on[5] * K };
        RNonLinearity nl = new RNonLinearity(); RResistances rs = new RResistances();
        if (m.NodalSupports.AddNodalGlobal(ref s, ref nl, ref rs, node) <= 0) Check(false, "support at node " + node);
    }

    private static int Slab(double x, double y, double lx, double ly, double t, int material, int[] corner, int[] edge)
    {
        double[,] at = { { x, y }, { x + lx, y }, { x + lx, y + ly }, { x, y + ly } };
        for (int i = 0; i < 4; i++) if (corner[i] == 0) corner[i] = m.Nodes.Add(at[i, 0], at[i, 1], 0);
        for (int i = 0; i < 4; i++) if (edge[i] == 0) edge[i] = Line(corner[i], corner[(i + 1) % 4]);
        RSurfaceAttr a = new RSurfaceAttr { SurfaceType = ESurfaceType.stShell, Thickness = t, MaterialId = material };
        int d = m.Domains.Add(Ids(edge), ref a);
        Check(d > 0, "domain at (" + x + ", " + y + ")"); return d;
    }

    private static void Area(int lc, int domain, double qx, double qz)
    {
        RLoadDomainConstant q = new RLoadDomainConstant { LoadCaseId = lc, DomainId = domain, SystemGLR = ESystem.sysGlobal, DistributionType = ESurfaceDomainDistributionType.sddtSurface, qx = qx, qz = qz };
        if (m.Loads.AddDomainConstant(ref q) <= 0) Check(false, "load on domain " + domain);
    }

    private static double Integrate(ResultTable t, int k)
    {
        double sum = 0;
        foreach (IGrouping<string, ResultRow> g in t.Rows.GroupBy(r => r.Element.What + r.Element.Id))
        {
            List<ResultRow> r = g.ToList();
            for (int i = 0; i + 1 < r.Count; i++)
                sum += (r[i].Values[k] + r[i + 1].Values[k]) / 2 * Math.Sqrt(Enumerable.Range(0, 3).Sum(j => Math.Pow(r[i + 1].Point[j] - r[i].Point[j], 2)));
        }
        return sum;
    }

    private static double AreaOf(List<double[]> p)
    {
        double a = 0; for (int i = 0; i < p.Count; i++) { double[] q = p[(i + 1) % p.Count]; a += p[i][0] * q[1] - q[0] * p[i][1]; }
        return Math.Abs(a) / 2;
    }

    [STAThread]
    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args.Length > 0 ? args[0] : Path.Combine(Path.GetTempPath(), "nextra-results")); Directory.CreateDirectory(folder);
        IAxisVMApplication app = AxisVmDialogGuard.Launch();
        try
        {
            while (app.Loaded != Yes) System.Threading.Thread.Sleep(200);
            Console.WriteLine("AxisVM " + app.Version); m = AxisVmDialogGuard.FreshModel(app);
            int steel = m.Materials.AddFromCatalog(ENationalDesignCode.ndcEuroCode, "S 235"), concrete = m.Materials.AddFromCatalog(ENationalDesignCode.ndcEuroCode, "C30/37");
            int sec = m.CrossSections.AddRectangular("100x200", 0.1, 0.2, ECrossSectionProcess.cspOther);
            double E = m.Materials.Item[steel].ex, I = 0.1 * 0.2 * 0.2 * 0.2 / 12, W = 0.1 * 0.2 * 0.2 / 6;
            RPoint3d e0 = new RPoint3d(); int ipe = m.CrossSections.AddFromCatalog(ECrossSectionShape.cssI, "IPE 300"), c24 = m.Materials.AddFromCatalog(ENationalDesignCode.ndcEuroCode, "C24"); Check(ipe > 0 && c24 > 0, "IPE 300 and C24 from the catalogue (" + ipe + ", " + c24 + ")");

            // 1. Simple beam in two lines, 6 m, 5 kN/m down; its two lines stand for one Rhino curve.
            int a = m.Nodes.Add(0, 0, 0), b = m.Nodes.Add(3, 0, 0), c = m.Nodes.Add(6, 0, 0), l1 = Line(a, b), l2 = Line(b, c);
            foreach (int l in new[] { l1, l2 }) { m.Lines.Item[l].DefineAsBeam(steel, sec, sec, ref e0, ref e0); LinkState.Write(m.Lines.Attachments, LinkState.Guid, l, "rhino-beam"); }
            Support(a, 1, 1, 1, 1, 0, 1); Support(c, 0, 1, 1, 0, 0, 0);
            int lg = m.LoadGroups.Add("Q", ELoadGroupType.lgtIncidental, No, EGroupCombinationType.gctAdditive), lc = m.LoadCases.AddWithGroup("Q", ELoadCaseType.lctStandard, lg), side = m.LoadCases.AddWithGroup("Side", ELoadCaseType.lctStandard, lg);
            foreach (int l in new[] { l1, l2 })
            {
                RLoadBeamDistributed q = new RLoadBeamDistributed { LoadCaseId = lc, LineId = l, SystemGLR = ESystem.sysGlobal, qz1 = -5, qz2 = -5, Position2 = 3, DistributionType = EBeamRibDistributionType.brdtLength, Trapezoid = No };
                Check(m.Loads.AddBeamDistributed(ref q) > 0, "load on the beam");
            }
            // 2. Plate 4 x 4 m on four edges, 3 kN/m² down. 3. Strip 4 x 1 m pulled by 10 kN/m² along x, held at x = 0.
            int plate = Slab(0, 10, 4, 4, 0.2, concrete, new int[4], new int[4]), strip = Slab(10, 10, 4, 1, 0.2, concrete, new int[4], new int[4]);
            // 4. Slab 3 x 3 m on an elastic foundation. 5. Two slabs with a hinge between them, held at the outer edges.
            int ground = Slab(20, 10, 3, 3, 0.25, concrete, new int[4], new int[4]);
            RStiffnessesXYZ kf = new RStiffnessesXYZ { x = 1000, y = 1000, z = 20000 }; RNonLinearityXYZ nf = new RNonLinearityXYZ(); RResistancesXYZ rf = new RResistancesXYZ();
            m.Domains.Item[ground].SetElasticFoundation(ref kf, ref nf, ref rf);
            int[] c1 = new int[4], ed1 = new int[4]; int left = Slab(30, 10, 3, 2, 0.2, concrete, c1, ed1);
            int[] c2 = { c1[1], 0, 0, c1[2] }, ed2 = { 0, 0, 0, ed1[1] }; int right = Slab(33, 10, 3, 2, 0.2, concrete, c2, ed2);
            Action<int, int, int, int, int, int> edge = (domain, line, kx, ky, kz, turn) =>
            {
                RStiffnesses s = new RStiffnesses { x = kx * K, y = ky * K, z = kz * K, xx = turn * K, yy = turn * K, zz = turn * K }; RNonLinearity nl = new RNonLinearity(); RResistances rs = new RResistances();
                int id = m.LineSupports.AddEdgeGlobal(ref s, ref nl, ref rs, line, 0, 0, domain, 0); if (id <= 0) Check(false, "edge support " + id);
            };
            foreach (int l in LinkState.ContourLines(m, plate)) edge(plate, l, 1, 1, 1, 0);
            foreach (int l in LinkState.ContourLines(m, strip)) { double[] p = LinkState.NodeXyz(m, LinkState.LineNodes(m, l)[0]), q = LinkState.NodeXyz(m, LinkState.LineNodes(m, l)[1]); edge(strip, l, p[0] < 10.01 && q[0] < 10.01 ? 1 : 0, p[0] < 10.01 && q[0] < 10.01 ? 1 : 0, 1, 0); }
            edge(left, ed1[3], 1, 1, 1, 1); edge(right, ed2[1], 1, 1, 1, 1);
            RStiffnesses hk = new RStiffnesses { x = K, y = K, z = K }; RResistances hr = new RResistances();
            REdgeConnectionRec hinge = new REdgeConnectionRec { LineId = ed1[1], DomainId = right, Stiffnesses = hk, Resistances = hr };
            Check(m.EdgeConnections.Add(ref hinge) > 0, "edge hinge between the slabs");
            Area(lc, plate, 0, -3); Area(lc, strip, 10, 0); Area(lc, ground, 0, -7); Area(lc, left, 0, -4);
            // 6. Cantilever for the nonlinear analysis: 3 m, 6 kN at the tip.
            int d = m.Nodes.Add(0, -10, 0), f = m.Nodes.Add(3, -10, 0), l3 = Line(d, f); m.Lines.Item[l3].DefineAsBeam(steel, sec, sec, ref e0, ref e0); Support(d, 1, 1, 1, 1, 1, 1);
            RLoadNodalForce tip = new RLoadNodalForce { LoadCaseId = lc, NodeId = f, Fz = -6 }; m.Loads.AddNodalForce(ref tip);

            // 7. The same cantilever drawn from the fixed end and from the free end, each with local x both ways round.
            List<int> turned = new List<int>(); List<int> held = new List<int>();
            for (int i = 0; i < 4; i++)
            {
                int fix = m.Nodes.Add(0, -20 - i, 0), free = m.Nodes.Add(2, -20 - i, 0), l = i < 2 ? Line(fix, free) : Line(free, fix);
                m.Lines.Item[l].DefineAsBeam(steel, sec, sec, ref e0, ref e0); Support(fix, 1, 1, 1, 1, 1, 1);
                Array got; m.Lines.BulkGetAttr_V161(Ids(l), out got); RLineAttr_V161 la = (RLineAttr_V161)got.GetValue(got.GetLowerBound(0));
                la.LocalXOrientation = i % 2 == 0 ? EMemberLocXOrientation.mlxo_ij : EMemberLocXOrientation.mlxo_ji;
                Array put = Array.CreateInstance(typeof(RLineAttr_V161), new[] { 1 }, new[] { 1 }); put.SetValue(la, 1); Check(m.Lines.BulkSetAttr_V161(Ids(l), put) > 0, "local x of line " + l + " set");
                RLoadNodalForce tf = new RLoadNodalForce { LoadCaseId = lc, NodeId = free, Fz = -5 }; m.Loads.AddNodalForce(ref tf); RLoadNodalForce ts = new RLoadNodalForce { LoadCaseId = side, NodeId = free, Fy = 3 }; m.Loads.AddNodalForce(ref ts); turned.Add(l); held.Add(fix);
            }

            RDomainMeshParameters_V171 mesh = new RDomainMeshParameters_V171 { MeshSize = 0.4, MeshType = EMeshType.mtAdaptive, MeshGeometryType = EMeshGeometryType.mgtMixedQuadTriangle, QuadMeshQuality = 6 };
            m.SelectAll(No); for (int i = 1; i <= m.Domains.Count; i++) m.Domains.set_Selected(i, Yes);
            Array x1, x2, x3; m.Domains.GenerateMeshOnSelectedDomains_V171(ref mesh, out x1, out x2, out x3); Check(m.Surfaces.Count > 0, "mesh: " + m.Surfaces.Count + " surfaces");
            string file = Path.Combine(folder, "Results check.axs"); m.SaveToFile(file, No);
            ECalculationUserInteraction ui = ECalculationUserInteraction.cuiNoUserInteractionWithAutoCorrectNoShow;
            string why; bool solved = m.Calculation.LinearAnalysis2(ui, No, out why) == Yes; if (!solved) { Again("linear", why); solved = m.Calculation.LinearAnalysis2(ui, No, out why) == Yes; } Check(solved, "linear analysis" + (solved ? "" : " [" + (why ?? "").Trim() + "]"));

            LiveResults live = new LiveResults(m); ResultCase lin = live.Cases.FirstOrDefault(x => x.Name == "Q" && !x.Nonlinear);
            Check(lin != null, "the load case has results"); if (lin == null) return 1;
            Func<string, ResultCase, ResultTable> get = (kind, of) => { ResultTable t = live.Table(ResultKind.Find(kind), of); foreach (string n in t.Notes) Console.WriteLine("      note: " + n); Console.WriteLine("      " + kind + ": " + t.Rows.Count + " rows"); return t; };

            ResultTable forces = get("line_forces", lin); List<ResultRow> beam = forces.Rows.Where(r => r.Element.Rhino.Contains("rhino-beam")).ToList();
            Near(beam.Max(r => Math.Abs(r.Values[4])), 5 * 36 / 8.0, 0.001, "beam: largest My = qL²/8 [kNm]");
            Check(beam.Select(r => r.Element.Id).Distinct().Count() == 2, "beam: both lines of the Rhino curve carry its id");
            Near(get("line_stresses", lin).Rows.Where(r => r.Element.Id == l1).Max(r => r.Values[1]), 22.5 / W / 1000, 0.001, "beam: largest stress = M / W [N/mm²]");
            Near(get("line_displacements", lin).Rows.Where(r => r.Element.Id <= l2).Max(r => -r.Values[2]), 5 * 5 * Math.Pow(6, 4) / (384 * E * I) * 1000, 0.02, "beam: midspan deflection = 5qL⁴/384EI [mm]");
            Check(live.Table(ResultKind.Find("displacements"), lin).Rows.All(r => r.Element.Points.Count == 1), "displacements: only rows of real nodes");
            turned = held.Select(n => Enumerable.Range(1, m.Lines.Count).First(l => m.Lines.Item[l].StartNode == n || m.Lines.Item[l].EndNode == n)).ToList();   // the mesh renumbers lines
            Check(turned.Select(l => m.Lines.Item[l].StartNode).Zip(held, (x, y) => x == y).Distinct().Count() == 2, "cantilevers: local x really runs both ways");
            ResultTable pushed = live.Table(ResultKind.Find("line_forces"), live.Cases.First(x => x.Name == "Side"));
            foreach (int l in turned)
            {
                ResultRow mz = pushed.Rows.Where(r => r.Element.Id == l).OrderByDescending(r => Math.Abs(r.Values[5])).First(), my = forces.Rows.Where(r => r.Element.Id == l).OrderByDescending(r => Math.Abs(r.Values[4])).First();
                double[] z = mz.Element.LocalZ, a0 = mz.Element.Points[0], a1 = mz.Element.Points.Last(); double dx = Math.Sign(a1[0] - a0[0]);
                Check(z != null && my.Values[4] * z[2] > 0, "cantilever line " + l + ": My is drawn at the top, where a load down pulls (My " + my.Values[4].ToString("0.##") + ", z " + (z == null ? "?" : z[2].ToString("0")) + ")");
                // y = z x x; the members run along global x, so only its global y counts. A push to +Y pulls at the -Y side.
                Check(z != null && -(z[2] * dx) * mz.Values[5] < 0, "cantilever line " + l + ": Mz is drawn on the side that is pulled (Mz " + mz.Values[5].ToString("0.##") + ", y " + (z == null ? "?" : (z[2] * dx).ToString("0")) + ")");
                ResultRow big = forces.Rows.Where(r => r.Element.Id == l).OrderByDescending(r => Math.Abs(r.Values[4])).First(), far = live.Table(ResultKind.Find("line_displacements"), lin).Rows.Where(r => r.Element.Id == l).OrderByDescending(r => Math.Abs(r.Values[2])).First();
                Check(big.Point[0] < 0.01 && Math.Abs(Math.Abs(big.Values[4]) - 10) < 0.01 && far.Point[0] > 1.99, "cantilever line " + l + ": the moment is drawn at the fixed end, the deflection at the free end");
            }
            Check(live.Model.Count(x => x.What == "line") == 7, "the model view holds the members and no mesh edges (" + live.Model.Count(x => x.What == "line") + ")");
            ResultTable nodal = get("nodal_reactions", lin); Near(nodal.Rows.Sum(r => r.Values[2]), -56, 0.001, "nodal supports: together the load on the two beams, as the force on the support [kN]");
            ResultTable lines = get("line_reactions", lin);
            Func<int, ResultTable> of4 = dom => { HashSet<int> on = new HashSet<int>(LinkState.ContourLines(m, dom)); return new ResultTable { Rows = lines.Rows.Where(r => on.Contains(r.Element.Id)).ToList() }; };
            Near(Math.Abs(Integrate(of4(plate), 2)), 3 * 16, 0.03, "line supports of the plate: together its load [kN]");
            Near(Math.Abs(Integrate(of4(strip), 0)), 10 * 4, 0.03, "line support of the strip: together the pull [kN]");
            ResultTable soil = get("surface_reactions", lin); Near(Math.Abs(soil.Rows.Sum(r => r.Values[2] * AreaOf(r.Element.Points))), 7 * 9, 0.02, "surface support: pressure x area = the load [kN]");
            Check(soil.Rows.All(r => r.Element.Domain == ground), "surface support: every row belongs to its domain");
            ResultTable hinges = get("edge_hinges", lin); Check(hinges.Rows.Count == 3 * hinges.Rows.Select(r => r.Element.Id).Distinct().Count() && hinges.Rows.Count > 0, "edge hinge: three places on each piece of the edge");
            Check(hinges.Rows.All(r => Math.Abs(r.Values[3]) < 0.01), "edge hinge: no moment about the edge");
            double passed = 0;
            for (int i = 0; i + 2 < hinges.Rows.Count; i += 3)
            {
                double[] p = hinges.Rows[i].Point, q = hinges.Rows[i + 2].Point;
                passed += (hinges.Rows[i].Values[2] + 4 * hinges.Rows[i + 1].Values[2] + hinges.Rows[i + 2].Values[2]) / 6 * Math.Sqrt(Math.Pow(p[0] - q[0], 2) + Math.Pow(p[1] - q[1], 2));
            }
            Near(Math.Abs(passed) / 2, 3 * 4 * 3 / 16.0, 0.1, "edge hinge: shear between two cantilevers, one loaded = 3qL/16 [kN/m]");
            ResultTable nx = get("surface_forces", lin); List<ResultRow> pulled = nx.Rows.Where(r => r.Element.Domain == strip && r.Point[0] > 11.2).ToList();
            Check(pulled.Count > 0 && pulled.All(r => Math.Abs(Math.Max(Math.Abs(r.Values[0]), Math.Abs(r.Values[1])) - 10 * (14 - r.Point[0])) < 0.6), "strip: nx = q x distance to the free end, in " + pulled.Count + " elements");
            ResultTable st = get("surface_stresses", lin); List<ResultRow> middle = st.Rows.Where(r => r.Element.Domain == strip && r.Point[0] > 11.2 && r.At == "middle").ToList();
            Check(st.Rows.Count == 3 * m.Surfaces.Count && middle.All(r => Math.Abs(r.Values[6] - 10 * (14 - r.Point[0]) / 0.2 / 1000) < 0.004), "strip: principal stress = nx / t, in " + middle.Count + " elements [N/mm²]");
            ResultTable strain = get("surface_strains", lin); double Ec = m.Materials.Item[concrete].ex;
            Check(strain.Rows.Count == st.Rows.Count && strain.Rows.Where(r => r.Element.Domain == strip && r.Point[0] > 11.2 && r.At == "middle").All(r => Math.Abs(r.Values[3] - 10 * (14 - r.Point[0]) / 0.2 / Ec * 1000) < 1.5e-4), "strip: strain = stress / E [‰]");
            ResultTable move = get("displacements", lin); Near(-move.Rows.First(r => r.Element.Id == f).Values[2], 6 * 27 / (3 * E * I) * 1000, 0.02, "cantilever: tip deflection = FL³/3EI [mm]");

            // ---- nonlinear, five steps: the last one must be read
            RNonLinearAnalysis p5 = new RNonLinearAnalysis { LoadCase = lc, SolutionControl = ESolutionControl.scForce, Direction = EAxis.aZ, Increments = 5, Iterations = 50, DisplacementConvergenceValue = 0.001, ForceConvergenceValue = 0.001, WorkConvergenceValue = 1e-5,
                EnableDisplacementConvergence = Yes, EnableForceConvergence = Yes, EnableWorkConvergence = No, GeometricNonLinearity = Yes, ReinforcementCalculation = No, StoreLastIncrementOnly = No, ContinueWithoutConvergence = No, MaterialNonLinearity = No, ConsiderCreep = No, ConsiderShrinkage = No };
            ELongBoolean code = m.Calculation.NonLinearAnalysis2(ref p5, ui, No, out why); int stored; double part; bool done;
            if (code != Yes || !ResultLevels.Last(m, lc, false, EAnalysisType.atNonLinearStatic, out stored, out part, out done) || stored != 5) { Again("nonlinear", why); code = m.Calculation.NonLinearAnalysis2(ref p5, ui, No, out why); }
            Check(code == Yes, "nonlinear analysis (" + (int)code + ")");
            live = new LiveResults(m); ResultCase non = live.Cases.FirstOrDefault(x => x.Nonlinear); Check(non != null && non.Level == 5 && non.Converged, "nonlinear: the last of 5 load levels is read (" + (non == null ? 0 : non.Level) + ")");
            if (non != null)
            {
                Near(non.LoadFactor, 1, 0.001, "nonlinear: at the full load");
                Near(get("nodal_reactions", non).Rows.Sum(r => r.Values[2]), -56, 0.005, "nonlinear: supports carry the full load, not one step [kN]");
                Near(get("line_forces", non).Rows.Where(r => r.Element.Rhino.Contains("rhino-beam")).Max(r => Math.Abs(r.Values[4])), 22.5, 0.02, "nonlinear: My of the beam [kNm]");
                Near(-get("displacements", non).Rows.First(r => r.Element.Id == f).Values[2], 6 * 27 / (3 * E * I) * 1000, 0.03, "nonlinear: cantilever tip [mm]");
                foreach (string kind in new[] { "line_reactions", "surface_reactions", "edge_hinges", "surface_forces", "surface_stresses", "line_stresses" }) Check(get(kind, non).Rows.Count > 0, "nonlinear: " + kind);
                Check(get("surface_strains", non).Rows.Count == 0, "nonlinear: no strains, and it says why");
            }

            // ---- the file
            string path = Path.Combine(folder, "Results check" + ResultFile.Extension); System.Diagnostics.Stopwatch w = System.Diagnostics.Stopwatch.StartNew();
            List<ResultTable> all = live.Kinds.SelectMany(k => live.Cases.Select(x => live.Table(k, x))).ToList(); int rows = ResultFile.Write(path, live.Name, "AxisVM", live.Model, live.Properties, all);
            Console.WriteLine("      " + rows + " rows, " + new FileInfo(path).Length / 1024 + " kB, " + w.ElapsedMilliseconds + " ms");
            ResultFile back = ResultFile.Read(path);
            Check(back.Tables.Sum(t => t.Rows.Count) == rows && back.Model.Count == live.Model.Count && back.Cases.Count == live.Cases.Count, "file: read back complete (" + back.Tables.Count + " tables, " + back.Model.Count + " elements)");
            bool same = true;
            foreach (ResultTable t in all) { ResultTable u = back.Table(t.Kind, back.Cases.First(x => x.Name == t.Case.Name && x.Nonlinear == t.Case.Nonlinear)); for (int i = 0; i < t.Rows.Count; i++) for (int k = 0; k < t.Rows[i].Values.Length; k++) { double g = t.Rows[i].Values[k], h = u.Rows[i].Values[k]; if (double.IsNaN(g) != double.IsNaN(h) || Math.Abs(g - h) > 1e-6 * Math.Max(1, Math.Abs(g)) || t.Rows[i].Element.Id != u.Rows[i].Element.Id) same = false; } }
            Check(same, "file: every value and element is the same");
            Check(back.Model.Count(x => x.What == "domain") == 5 && back.Model.Where(x => x.What == "domain").All(x => x.Points.Count == 4), "file: the domains keep their outlines");
            // ---- sections and materials (EN 10365, EN 338, EN 1993-1-1), and the attributes made of it all
            PropertySet i300 = ModelProperties.Find(back.Properties, "section", "IPE 300"), wood = ModelProperties.Find(back.Properties, "material", "C24"), c30 = ModelProperties.Find(back.Properties, "material", "C30/37"), s235 = ModelProperties.Find(back.Properties, "material", "S 235");
            foreach (PropertySet p in new[] { i300, wood, c30, s235 }) Console.WriteLine("      " + (p == null ? "missing" : p.Name + ": " + string.Join(", ", p.Items)));
            if (i300 != null) { Near(i300.Get("A"), 5381, 0.005, "IPE 300: A [mm²]"); Near(i300.Get("Iy"), 83.56e6, 0.005, "IPE 300: Iy [mm⁴]"); Near(i300.Get("Iz"), 6.038e6, 0.005, "IPE 300: Iz [mm⁴]"); Near(i300.Get("It"), 20.12e4, 0.05, "IPE 300: It [mm⁴]"); Near(i300.Get("Iw"), 125.9e9, 0.02, "IPE 300: Iw [mm⁶]"); Near(i300.Get("W1t"), 557.1e3, 0.005, "IPE 300: Wel,y [mm³]"); Near(i300.Get("W1pl"), 628.4e3, 0.005, "IPE 300: Wpl,y [mm³]"); Near(i300.Get("h"), 300, 0, "IPE 300: h [mm]"); }
            if (wood != null) { Near(wood.Get("E"), 11000, 0, "C24: E [N/mm²]"); Near(wood.Get("G"), 690, 0, "C24: G [N/mm²]"); Near(wood.Get("fmk"), 24, 0, "C24: fmk [N/mm²]"); Near(wood.Get("E005"), 7400, 0.01, "C24: E005 [N/mm²]"); }
            if (c30 != null) Near(c30.Get("fck"), 30, 0, "C30/37: fck [N/mm²]"); if (s235 != null) { Near(s235.Get("fy"), 235, 0, "S 235: fy [N/mm²]"); Near(s235.Get("rho"), 7850, 0, "S 235: density [kg/m³]"); }
            Check(i300 != null && wood != null && c30 != null && s235 != null, "file: sections and materials are in it");
            Dictionary<string, List<KeyValuePair<string, string>>> attrs = ResultAttributes.Build(back, new AttributeChoice { EachCase = true }, null, "check"); Func<string, string> of1 = k => attrs.ContainsKey("rhino-beam") ? attrs["rhino-beam"].Where(x => x.Key == k).Select(x => x.Value).FirstOrDefault() ?? "" : ""; Func<string, double> num = k => { double v; return double.TryParse(of1(k), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out v) ? v : double.NaN; };
            Check(attrs.Count == 1, "attributes: only for the Rhino object there is"); foreach (var kv in attrs["rhino-beam"].Where((x, i) => i < 30 || x.Key.Contains("My"))) Console.WriteLine("      " + kv.Key + " = " + kv.Value);
            Near(num("AxRes_Force_My_min_kNm"), -22.5, 0.02, "attributes: smallest My (AxisVM: sagging is negative) over both lines and all cases [kNm]"); Near(num("AxRes_Force_My_min_kNm [Q (nonlinear)]"), -22.5, 0.001, "attributes: My of case Q by itself [kNm]"); Check(of1("AxRes_Force_My_min_from").Contains("Q") && of1("AxRes_Force_My_min_from").Contains("x = 3"), "attributes: where it comes from: " + of1("AxRes_Force_My_min_from"));
            Check(of1("AxProp_kdef") == "" && !live.Table(ResultKind.Find("displacements"), live.Cases[0]).Notes.Any(x => x.Contains("kdef")), "steel members have no creep factor and no note about it");
            Near(num("AxProp_EIy_kNm2"), E * I, 0.001, "attributes: EIy = E I [kNm²]"); Near(num("AxProp_EA_kN"), E * 0.02, 0.001, "attributes: EA [kN]"); Near(num("AxProp_mass_kg/m"), 157, 0.001, "attributes: mass [kg/m]"); Check(attrs["rhino-beam"].Select(x => x.Key).Distinct().Count() == attrs["rhino-beam"].Count && attrs["rhino-beam"].All(x => x.Key.All(ch => ch < 128)), "attributes: every name once, in plain letters");
            // one Rhino curve that is two members with other sections, and a tapered member
            back.Model.Add(new ResultElement { What = "line", Id = 901, Type = "Beam", Section = "IPE 300", Material = "S 235", Rhino = { "mixed" } }); back.Model.Add(new ResultElement { What = "line", Id = 902, Type = "Beam", Section = "100x200", Material = "S 235", Rhino = { "mixed" } });
            back.Model.Add(new ResultElement { What = "line", Id = 903, Type = "Beam", Section = "100x200 to IPE 300", Material = "S 235", Rhino = { "taper" } }); attrs = ResultAttributes.Build(back, new AttributeChoice(), null, "check");
            Func<string, string, string> of2 = (id, k) => attrs[id].Where(x => x.Key == k).Select(x => x.Value).FirstOrDefault() ?? "";
            Check(of2("mixed", "AxProp_Section") == "IPE 300 | 100x200" && of2("mixed", "AxProp_EIy_kNm2").Split('|').Length == 2, "an object of two members shows both values: " + of2("mixed", "AxProp_EIy_kNm2"));
            Check(of2("taper", "AxProp_EIy_kNm2").StartsWith("140") && of2("taper", "AxProp_EIy_end_kNm2").StartsWith("175") && of2("taper", "AxProp_secEnd_h_mm") == "300", "a tapered member shows start and end: " + of2("taper", "AxProp_EIy_kNm2") + ", " + of2("taper", "AxProp_EIy_end_kNm2"));
            ResultCase env = live.Cases[0]; ResultTable one = live.Table(ResultKind.Find("line_forces"), env);
            Check(ResultMath.Envelope(new[] { one }, 4, true).Count == one.Rows.Count, "envelope of one case is that case");
            m.SaveToFile(file, Yes);
        }
        catch (Exception ex) { Check(false, ex.ToString()); }
        finally { try { app.AskCloseOnLastReleased = No; app.Quit(); } catch { } AxisVmDialogGuard.WaitClosed(50); }
        Console.WriteLine(failures == 0 ? "All results checks passed." : failures + " results check(s) failed.");
        return failures == 0 ? 0 : 1;
    }
}
