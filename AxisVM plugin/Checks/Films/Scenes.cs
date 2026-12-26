// One scene per function of the toolbox. Every scene builds its model, runs the add-on through its dialog, and checks the result
// against something AxisVM or simple statics says, not against the add-on's own report.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using AxisVM;

internal static partial class Films
{
    // ---- helpers ------------------------------------------------------------------------------------------------
    private static Array Ids(IEnumerable<int> v)
    {
        int[] q = v.ToArray(); Array a = Array.CreateInstance(typeof(int), new[] { q.Length }, new[] { 1 });
        for (int i = 0; i < q.Length; i++) a.SetValue(q[i], i + 1);
        return a;
    }
    private static Array Dbl(params double[] q)
    {
        Array a = Array.CreateInstance(typeof(double), new[] { q.Length }, new[] { 1 });
        for (int i = 0; i < q.Length; i++) a.SetValue(q[i], i + 1);
        return a;
    }
    private static List<int> List(Array a) { return a == null ? new List<int>() : a.Cast<object>().Select(Convert.ToInt32).Where(i => i > 0).ToList(); }
    private static RReleases Hinge() { RRelease h = new RRelease { ReleaseType = EReleaseType.rtHinged }; return new RReleases { yy = h, zz = h }; }
    private static void Click(Form f, string field) { ((Button)Rig.Field(f, field)).PerformClick(); }
    private static Button ButtonOf(Form f, params string[] texts) { return Rig.All(f).OfType<Button>().First(b => texts.Contains(b.Text)); }
    private static void Radio(Form f, string field) { ((RadioButton)Rig.Field(f, field)).Checked = true; }

    private static int Case(string name, ELoadGroupType type, double psi0 = 0.7, double psi1 = 0.5, double psi2 = 0.3)
    {
        IAxisVMModel m = rig.Model;
        int g = m.LoadGroups.Add(name + " group", type, No, EGroupCombinationType.gctAdditive);
        if (type == ELoadGroupType.lgtIncidental) { IAxisVMLoadGroup q = m.LoadGroups.Item[g]; q.Psi0 = psi0; q.Psi1 = psi1; q.Psi2 = psi2; }
        return m.LoadCases.AddWithGroup(name, ELoadCaseType.lctStandard, g);
    }
    private static void LineLoad(int lc, int line, double qz)
    {
        RLoadBeamDistributed r = new RLoadBeamDistributed { LoadCaseId = lc, LineId = line, SystemGLR = ESystem.sysGlobal, qz1 = qz, qz2 = qz, Position1 = 0, Position2 = rig.Model.Lines.Item[line].Length, DistributionType = EBeamRibDistributionType.brdtLength };
        if (rig.Model.Loads.AddBeamDistributed(ref r) <= 0) Rig.Check(false, "line load on " + line);
    }
    private static int Panel(int lc, double q, params int[] edges)
    {
        IAxisVMModel m = rig.Model; Array ids = Ids(edges); int p = m.LoadPanels.AddFromLineIDs(ref ids);
        Rig.Check(p > 0, "load panel created"); PanelLoad(lc, p, q); return p;
    }
    /// <summary>A constant global z load on a panel, given by the plane through its first three corners.</summary>
    private static void PanelLoad(int lc, int p, double q)
    {
        IAxisVMModel m = rig.Model; Array c = null; m.LoadPanels.Item[p].GetContourLineIDs(ref c);
        List<int> nodes = List(c).SelectMany(l => new[] { m.Lines.Item[l].StartNode, m.Lines.Item[l].EndNode }).Distinct().ToList();
        List<RPoint3d> pt = nodes.Select(n => { RPoint3d r = new RPoint3d(); m.Nodes.GetNodeCoord(n, ref r); return r; }).ToList();
        RPoint3d a = pt[0], b = pt[1], d = pt.Skip(2).First(z => Area(a, b, z) > 1e-6);
        RLoadPanelLinear v = new RLoadPanelLinear { LoadCaseId = lc, LoadPanelId = p, Component = EAxis.aZ, P1 = q, P2 = q, P3 = q, x1 = a.x, y1 = a.y, z1 = a.z, x2 = b.x, y2 = b.y, z2 = b.z, x3 = d.x, y3 = d.y, z3 = d.z };
        int rc = m.Loads.AddLoadPanelLinear(ref v); if (rc <= 0) Rig.Check(false, "panel load (" + rc + ")");
    }
    private static double Area(RPoint3d a, RPoint3d b, RPoint3d c)
    {
        double ux = b.x - a.x, uy = b.y - a.y, uz = b.z - a.z, vx = c.x - a.x, vy = c.y - a.y, vz = c.z - a.z;
        double x = uy * vz - uz * vy, y = uz * vx - ux * vz, z = ux * vy - uy * vx; return Math.Sqrt(x * x + y * y + z * z) / 2;
    }
    private static bool Solve()
    {
        string why = ""; bool ok = false;
        for (int i = 1; i <= 2 && !ok; i++)
        {
            ok = rig.Model.Calculation.LinearAnalysis2(ECalculationUserInteraction.cuiNoUserInteractionWithAutoCorrectNoShow, No, out why) == Yes;
            if (!ok) { Console.WriteLine("      SECOND TRY: linear analysis came back unfinished [" + (why ?? "").Trim() + "]"); System.Threading.Thread.Sleep(1500); }
        }
        Rig.Check(ok, "linear analysis"); return ok;
    }
    private static string Temp(string file) { System.Threading.Thread.Sleep(1500); string d = @"C:\Temp\Toolbox demo"; Directory.CreateDirectory(d); string p = Path.Combine(d, file); foreach (string x in new[] { ".axs", ".axe", ".cfd" }) { string old = Path.ChangeExtension(p, x); if (p.EndsWith(".axs") && File.Exists(old)) File.Delete(old); } if (File.Exists(p)) File.Delete(p); return p; }   // results of an earlier run beside the model make AxisVM fail
    private static RNodalSupportForceValues Reaction(int support, int lc)
    {
        IAxisVMForces f = rig.Model.Results.Forces; f.AnalysisType = EAnalysisType.atLinearStatic; f.LoadCaseId = lc; f.LoadLevelOrTimeStep = 1;
        RNodalSupportForceValues v = new RNodalSupportForceValues(); string c; f.NodalSupportForceByLoadCaseId(support, ref v, out c); return v;
    }
    private static double SumRz(int lc) { double s = 0; for (int i = 1; i <= rig.Model.NodalSupports.Count; i++) s += Reaction(i, lc).Rz; return s; }
    private static void Results(int lc, EResultComponent c, EDisplayMode mode, bool deformed = false)
    {
        IAxisVMModel m = rig.Model; rig.App.MainFormTab = EMainFormTab.mftStatic;
        RExtendedDisplayParameters p = new RExtendedDisplayParameters(); int u = 0; Array s = null; m.Windows.GetStaticDisplayParameters(1, ref p, out u, ref s);
        p.BasicDispParams.ResultComponent = c; p.BasicDispParams.DisplayMode = mode; p.BasicDispParams.Scale = 1; p.BasicDispParams.DisplayShape = deformed ? EDisplayShape.dsDeformed : EDisplayShape.dsUndeformed;
        p.BasicDispParams.WriteValuesTo.Lines = Yes; p.BasicDispParams.WriteValuesTo.Nodes = Yes; p.BasicDispParams.WriteValuesTo.MinMaxOnly = No; p.DisplayAnalysisType = EDisplayAnalysisType.datLinear; p.ResultsType = EResultType.rtLoadCase;
        Array none = Ids(new int[0]); int rc = m.Windows.SetStaticDisplayParameters(1, ref p, lc, ref none); if (rc <= 0) Console.WriteLine("      result display " + rc);
    }
    /// <param name="shares">also what AxisVM makes of the area load of a panel: the line loads on its beams</param>
    private static void Clean(bool loads = false, bool shares = true)
    {
        rig.Show((ref RShowSymbols s, ref RShowLabels l, ref RShowSwitches w) =>
        {
            w.InfoWindowSwitch.Info = No; w.InfoWindowSwitch.Coordinates = No; w.InfoWindowSwitch.ColourCoding = No; w.DisplaySwitch.Guidlines = No;
            s.ShowLoads.Line = s.ShowLoads.Surface = s.ShowLoads.Concentrated = loads ? Yes : No; s.ShowLoads.LoadDistrScheme = s.ShowLoads.DerivedBeamLoad = loads && shares ? Yes : No;
            l.ShowProperties.LineLoadValue = l.ShowProperties.ConcentratedLoadValue = loads ? Yes : No; l.ShowProperties.LoadValue = loads ? Yes : No;
        });
    }

    /// <summary>Four columns' worth of floor: nx bays in x, columns below, beams on the grid; returns the beams as [along x at y0, along x at y1, along y ...].</summary>
    private sealed class Floor { public List<int> X0 = new List<int>(), X1 = new List<int>(), Y = new List<int>(); public List<int> All { get { return X0.Concat(X1).Concat(Y).ToList(); } } }
    private static Floor Bays(int nx, double lx, double ly, double h, double rise = 0)
    {
        IAxisVMModel m = rig.Model; Floor f = new Floor(); int mat = rig.Material("S235");
        int col = m.CrossSections.AddFromCatalog(ECrossSectionShape.cssI, "HEA 200"), b1 = m.CrossSections.AddFromCatalog(ECrossSectionShape.cssI, "IPE 300");
        int[] a = new int[nx + 1], b = new int[nx + 1];
        for (int i = 0; i <= nx; i++)
        {
            int a0 = rig.Node(i * lx, 0, 0), b0 = rig.Node(i * lx, ly, 0); a[i] = rig.Node(i * lx, 0, h); b[i] = rig.Node(i * lx, ly, h + rise);
            rig.Fix(a0, true); rig.Fix(b0, true); rig.Beam(a0, a[i], mat, col); rig.Beam(b0, b[i], mat, col); f.Y.Add(rig.Beam(a[i], b[i], mat, b1));
        }
        for (int i = 0; i < nx; i++) { f.X0.Add(rig.Beam(a[i], a[i + 1], mat, b1)); f.X1.Add(rig.Beam(b[i], b[i + 1], mat, b1)); }
        return f;
    }

    /// <summary>Opens "more options" and takes a picture of them; nothing when the window has none.</summary>
    private static void More(Form w, string step = "more")
    {
        List<Button> more = Rig.All(w).OfType<Button>().Where(x => x.Visible && x.Text.StartsWith("Show more")).ToList(); foreach (Button b in more) b.PerformClick(); Application.DoEvents(); if (more.Count > 0) rig.FormShot(w, step);
    }

    // ---- section modifier ----------------------------------------------------------------------------------------
    private static void SectionModifier()
    {
        IAxisVMModel m = rig.Model; int mat = rig.Material("C24");
        int named = m.CrossSections.AddRectangular("100x200", 0.1, 0.2, ECrossSectionProcess.cspOther), free = m.CrossSections.AddRectangular("Joist 80/220", 0.08, 0.22, ECrossSectionProcess.cspOther), edge = m.CrossSections.AddRectangular("160x360", 0.16, 0.36, ECrossSectionProcess.cspOther), ipe = m.CrossSections.AddFromCatalog(ECrossSectionShape.cssI, "IPE 200");
        List<int> joists = new List<int>(); int[] p = new int[9], q = new int[9];
        for (int i = 0; i < 9; i++) { p[i] = rig.Node(i * 0.6, 0, 3); q[i] = rig.Node(i * 0.6, 4.5, 3); }
        for (int i = 0; i < 8; i++) { rig.Beam(p[i], p[i + 1], mat, edge); rig.Beam(q[i], q[i + 1], mat, edge); }
        for (int i = 0; i < 9; i++) joists.Add(rig.Beam(p[i], q[i], mat, i == 7 ? free : i == 8 ? ipe : named));
        foreach (int n in new[] { p[0], p[8], q[0], q[8] }) { int f = rig.Node(n == p[0] || n == q[0] ? 0 : 4.8, n == p[0] || n == p[8] ? 0 : 4.5, 0); rig.Fix(f, true); rig.Beam(f, n, mat, edge); }
        RReleases h = Hinge(); m.Lines.Item[joists[0]].SetStartReleases(ref h);
        m.Lines.Item[joists[0]].Timber_ServiceClass = 2; m.Lines.Item[joists[0]].Timber_kdef = 0.8;
        rig.View(EView.vPerspective, EDisplay.dRendered); Clean(); rig.Shot("model", "Joists=100 x 200 mm");
        rig.Select(joists); rig.Shot("select", "Joists=100 x 200 mm");
        rig.Run("SectionModifier", "SectionModifierFunction", f =>
        {
            rig.FormShot(f, "open", Rig.Field(f, "txtDepth"));
            Rig.Field(f, "txtDepth").Text = "280"; rig.FormShot(f, "value", Rig.Field(f, "txtDepth")); rig.FormShot(f, "ok", Rig.Field(f, "btnOk")); Click(f, "btnOk");
        });
        m.SelectAll(No); rig.Shot("result", "Joists=100 x 280 mm");
        Func<int, string> size = l => { int a, s, e; RPoint3d x = new RPoint3d(), y = new RPoint3d(); m.Lines.Item[l].GetBeamData(out a, out s, out e, ref x, ref y); var c = m.CrossSections.Item[s]; return Rig.F(c.Hy * 1000) + "x" + Rig.F(c.Hz * 1000) + " " + c.CrossSectionShape; };
        Rig.Check(size(joists[1]) == "100x280 cssRectangular", "depth 280, width kept: " + size(joists[1]));
        Rig.Check(size(joists[7]) == "80x280 cssRectangular", "section with another name keeps its real width: " + size(joists[7]));
        Rig.Check(size(joists[8]).EndsWith("cssI"), "a steel profile is left alone: " + size(joists[8]));
        Rig.Check(Release(joists[0], true).yy.ReleaseType == EReleaseType.rtHinged, "the hinge of the joist is kept");
        Rig.Check(m.Lines.Item[joists[0]].Timber_ServiceClass == 2 && Math.Abs(m.Lines.Item[joists[0]].Timber_kdef - 0.8) < 1e-5, "service class and kdef are kept: " + m.Lines.Item[joists[0]].Timber_ServiceClass + ", " + m.Lines.Item[joists[0]].Timber_kdef);
    }

    // ---- one-way panels --------------------------------------------------------------------------------------------
    private static void OneWayCreate()
    {
        IAxisVMModel m = rig.Model; Floor f = Bays(3, 7, 4, 3.2); int q = Case("Floor load", ELoadGroupType.lgtIncidental);
        rig.View(EView.vPerspective, EDisplay.dWireframe); Clean(); rig.Shot("model"); rig.Select(f.X0.Concat(f.X1).Concat(new[] { f.Y[0], f.Y[3] })); rig.Shot("select");
        int before = m.LoadPanels.Count;
        rig.Run("OneWayLoadPanel", "OneWayLoadPanelLogic", w =>
        {
            Radio(w, "radAuto"); rig.FormShot(w, "open", Rig.Field(w, "radAuto")); Radio(w, "radAutoLong"); rig.FormShot(w, "long", Rig.Field(w, "radAutoLong"));
            Radio(w, "radAuto"); More(w); ((CheckBox)Rig.Field(w, "chkStrips")).Checked = true; rig.FormShot(w, "strips", Rig.Field(w, "chkStrips")); Rig.Field(w, "txtJoistSpacing").Text = "600"; rig.FormShot(w, "spacing", Rig.Field(w, "txtJoistSpacing"));
            Button ok = (Button)Rig.Field(w, "Ok"); rig.FormShot(w, "ok", ok); ok.PerformClick();
        });
        m.SelectAll(No); rig.Shot("result", "Panels=" + (m.LoadPanels.Count - before));
        Rig.Check(m.LoadPanels.Count - before == 3, "one centre panel and two edge strips: " + (m.LoadPanels.Count - before));
        for (int i = before + 1; i <= m.LoadPanels.Count; i++) PanelLoad(q, i, -3);
        rig.App.MainFormTab = EMainFormTab.mftLoads; m.Windows.LoadCaseIndex = q; Clean(true, false); rig.Shot("load", "Floor load=3.0 kN/m²"); Clean(true); rig.Shot("share", "Floor load=3.0 kN/m²");
        m.SaveToFile(Temp("Floor.axs"), No); if (Solve()) Near(-Math.Abs(SumRz(q)), -3 * 21 * 4, "sum of the reactions = 3 kN/m² x 84 m²");
        Results(q, EResultComponent.rc_lfMy, EDisplayMode.dmDiagramFilled); Clean(); rig.Shot("moment", "Bending moment=My");
    }
    private static void Near(double got, double want, string name) { Rig.Near(got, want, Math.Abs(want) * 0.01, name); }

    private static void OneWayConvert()
    {
        IAxisVMModel m = rig.Model; Floor f = Bays(3, 5, 6, 3, 2.2); int q = Case("Snow", ELoadGroupType.lgtIncidental);
        for (int i = 0; i < 3; i++) Panel(q, -1.2, f.X0[i], f.Y[i + 1], f.X1[i], f.Y[i]);
        rig.App.MainFormTab = EMainFormTab.mftLoads; m.Windows.LoadCaseIndex = q; rig.View(EView.vPerspective, EDisplay.dWireframe); Clean(true, false); rig.Shot("model", "Snow=1.2 kN/m²"); Clean(true); rig.Shot("share", "Snow=1.2 kN/m²");
        m.SaveToFile(Temp("Roof.axs"), No); Solve(); double before = SumRz(q); rig.App.MainFormTab = EMainFormTab.mftLoads;
        m.SelectAll(No); for (int i = 1; i <= m.LoadPanels.Count; i++) m.LoadPanels.set_Selected(i, Yes); rig.Shot("select", "Snow=1.2 kN/m²");
        rig.Run("OneWayLoadPanel", "OneWayLoadPanelLogic", w =>
        {
            ((CheckBox)Rig.Field(w, "chkStrips")).Checked = false; Radio(w, "radX"); rig.FormShot(w, "open", Rig.Field(w, "radX")); Radio(w, "radUp"); rig.FormShot(w, "up", Rig.Field(w, "radUp"));
            Button ok = (Button)Rig.Field(w, "Ok"); rig.FormShot(w, "ok", ok); ok.PerformClick();
        });
        m.SelectAll(No); Clean(true); rig.Shot("result", "Snow=1.2 kN/m²");
        HashSet<int> loaded = new HashSet<int>(); for (int i = 1; i <= m.LoadPanels.Count; i++) { Array a; m.LoadPanels.Item[i].GetLines(out a); foreach (int l in List(a)) loaded.Add(l); }
        Rig.Check(m.LoadPanels.Count == 3 && loaded.SetEquals(f.X0.Concat(f.X1)), "spanning up the slope loads the eaves and ridge beams only");
        Solve(); Near(SumRz(q), before, "the snow load is still the same in total"); 
    }

    // ---- load panel tools --------------------------------------------------------------------------------------------
    private static void Tools(string radio, Action<Form> more = null, string open = "open")
    {
        rig.Run("LoadPanelTools", "LoadPanelToolsLogic", w => { Radio(w, radio); rig.FormShot(w, open, Rig.Field(w, radio)); if (more != null) more(w); rig.FormShot(w, "ok", Rig.Field(w, "btnOk")); Click(w, "btnOk"); });
    }
    private static void PanelConvert()
    {
        IAxisVMModel m = rig.Model; Floor f = Bays(2, 6, 5, 3); int q = Case("Floor load", ELoadGroupType.lgtIncidental); rig.Material("C25/30");
        Panel(q, -4, f.X0[0], f.Y[1], f.X1[0], f.Y[0]); Panel(q, -4, f.X0[1], f.Y[2], f.X1[1], f.Y[1]);
        rig.App.MainFormTab = EMainFormTab.mftLoads; m.Windows.LoadCaseIndex = q; rig.View(EView.vPerspective, EDisplay.dWireframe); Clean(true, false); rig.Shot("model", "Load panels=2", "Domains=0");
        m.SelectAll(No); m.LoadPanels.set_Selected(1, Yes); m.LoadPanels.set_Selected(2, Yes); rig.Shot("select", "Load panels=2", "Domains=0");
        Tools("radPanelToDomain", w => { ((CheckBox)Rig.Field(w, "chkDeleteOriginal")).Checked = true; rig.FormShot(w, "delete", Rig.Field(w, "chkDeleteOriginal")); });
        m.SelectAll(No); rig.App.MainFormTab = EMainFormTab.mftElements; rig.View(EView.vPerspective, EDisplay.dRendered); rig.Shot("domains", "Load panels=" + m.LoadPanels.Count, "Domains=" + m.Domains.Count);
        Rig.Check(m.Domains.Count == 2 && m.LoadPanels.Count == 0, "two panels became two domains");
        m.SaveToFile(Temp("Slab.axs"), No); 
        for (int i = 1; i <= m.Domains.Count; i++) m.Domains.set_Selected(i, Yes); rig.Shot("select-domains", "Load panels=0", "Domains=2");
        Tools("radDomainToPanel", w => { ((CheckBox)Rig.Field(w, "chkDeleteOriginal")).Checked = true; rig.FormShot(w, "delete2", Rig.Field(w, "chkDeleteOriginal")); }, "open2");
        m.SelectAll(No); rig.App.MainFormTab = EMainFormTab.mftLoads; rig.View(EView.vPerspective, EDisplay.dWireframe); rig.Shot("panels", "Load panels=" + m.LoadPanels.Count, "Domains=" + m.Domains.Count);
        Rig.Check(m.Domains.Count == 0 && m.LoadPanels.Count == 2, "and back: two load panels, no domains");
    }
    private static void PanelSplit()
    {
        IAxisVMModel m = rig.Model; Floor f = Bays(1, 9, 5, 3); int q = Case("Floor load", ELoadGroupType.lgtIncidental); int p = Panel(q, -4, f.X0[0], f.Y[1], f.X1[0], f.Y[0]);
        int c1 = rig.Line(rig.Node(3, 0, 3), rig.Node(3, 5, 3)), c2 = rig.Line(rig.Node(6, 0, 3), rig.Node(6, 5, 3)); int u1 = m.Lines.get_UID(c1), u2 = m.Lines.get_UID(c2);
        rig.App.MainFormTab = EMainFormTab.mftLoads; m.Windows.LoadCaseIndex = q; rig.View(EView.vPerspective, EDisplay.dWireframe); Clean(true, false); rig.Shot("model", "Load panels=1");
        m.SelectAll(No); m.LoadPanels.set_Selected(1, Yes); m.Lines.set_Selected(c1, Yes); m.Lines.set_Selected(c2, Yes); rig.Shot("select", "Load panels=1");
        Tools("radSplit"); m.SelectAll(No); rig.Shot("split", "Load panels=" + m.LoadPanels.Count); Rig.Check(m.LoadPanels.Count == 3, "split by two lines gives three panels");
        for (int i = 1; i <= m.LoadPanels.Count; i++) m.LoadPanels.set_Selected(i, Yes); rig.Shot("select-merge", "Load panels=3");
        Tools("radMerge", null, "open2"); m.SelectAll(No); rig.Shot("merged", "Load panels=" + m.LoadPanels.Count); Rig.Check(m.LoadPanels.Count == 1, "merged back to one panel");
    }

    // ---- end pins, semi-rigid -------------------------------------------------------------------------------------------
    private static void EndPinsSpring()
    {
        Frame f = Steel(3, 1, 1, 6, 5, 3.5); List<int> chain = f.Main.Take(3).ToList(); rig.View(EView.vPerspective, EDisplay.dWireframe); Clean(); rig.Shot("model"); rig.Select(chain); rig.Shot("select");
        rig.Run("EndPinAssign", "EndPinAssignFunction", w =>
        {
            Radio(w, "radSpring"); rig.FormShot(w, "type", Rig.Field(w, "radSpring")); Rig.Field(w, "txtStiffness").Text = "5000"; rig.FormShot(w, "stiffness", Rig.Field(w, "txtStiffness"));
            Radio(w, "radStart"); rig.FormShot(w, "start", Rig.Field(w, "radStart")); More(w); rig.FormShot(w, "ok", Rig.Field(w, "btnOk")); Click(w, "btnOk");
        });
        rig.Model.SelectAll(No); rig.Shot("result"); RReleases a = Release(chain[0], true), b = Release(chain[2], false);
        Rig.Check(a.yy.ReleaseType == EReleaseType.rtSemiRigid && Math.Abs(a.yy.Init - 5000) < 1e-6, "spring of 5000 kNm/rad at the start"); Rig.Check(b.yy.ReleaseType == EReleaseType.rtRigid, "the other end stays rigid");
    }

    // ---- reaction transfer ------------------------------------------------------------------------------------------------
    private static void ReactionTransfer()
    {
        IAxisVMModel m = rig.Model; Frame f = Steel(2, 1, 2, 6, 5, 3.2); int g = Case("Dead load", ELoadGroupType.lgtPermanent); foreach (int l in f.Main) LineLoad(g, l, -12);
        string source = Temp("Upper floors.axs"), target = Temp("Foundation.axs"); m.SaveToFile(source, No); rig.App.MainFormTab = EMainFormTab.mftLoads; m.Windows.LoadCaseIndex = g; rig.View(EView.vPerspective, EDisplay.dWireframe); Clean(true); rig.Shot("model", "Dead load=12 kN/m");
        if (!Solve()) return; m.SaveToFile(source, Yes); double total = SumRz(g); Near(Math.Abs(total), 12 * 6 * f.Main.Count, "sum of the reactions of the source");
        List<double> each = Enumerable.Range(1, m.NodalSupports.Count).Select(i => Reaction(i, g).Rz).ToList();
        Results(g, EResultComponent.rc_nsfRz, EDisplayMode.dmDiagram); Clean(); rig.Shot("reactions", "Sum of Rz=" + Rig.F(Math.Round(Math.Abs(total), 1)) + " kN");
        m.SelectAll(No); foreach (int n in f.Feet) m.Nodes.set_Selected(n, Yes); for (int i = 1; i <= m.NodalSupports.Count; i++) m.NodalSupports.set_Selected(i, Yes); rig.Shot("select");
        rig.Run("ReactionTransfer", "ReactionTransferFunction", w =>
        {
            rig.FormShot(w, "open", Rig.Field(w, "btnBrowse")); Rig.Field(w, "txtFilePath").Text = target; rig.FormShot(w, "file", Rig.Field(w, "rbLinear")); More(w); rig.FormShot(w, "supports", Rig.Field(w, "chkTransferSupports")); rig.FormShot(w, "ok", Rig.Field(w, "btnTransfer")); Click(w, "btnTransfer");
        });
        rig.Model = rig.App.Models.Item[1]; m = rig.Model; Rig.Check(string.Equals(m.FileName, target, StringComparison.OrdinalIgnoreCase), "AxisVM shows the target: " + m.FileName);
        List<double> fz = NodalFz(); Rig.Check(fz.Count == each.Count, fz.Count + " point loads for " + each.Count + " supports"); Near(Math.Abs(fz.Sum()), Math.Abs(total), "the point loads add up to the reactions"); Rig.Check(fz.All(z => z < 0), "the point loads push down: " + string.Join(", ", fz.Select(z => Rig.F(Math.Round(z, 1)))));
        rig.App.MainFormTab = EMainFormTab.mftLoads; m.Windows.LoadCaseIndex = 1; for (int i = 1; i <= m.LoadCases.Count; i++) if (m.LoadCases.get_Name(i) == "Dead load") m.Windows.LoadCaseIndex = i;
        rig.View(EView.vPerspective, EDisplay.dWireframe); Clean(true); rig.Shot("result", "Point loads=" + fz.Count, "Sum=" + Rig.F(Math.Round(Math.Abs(fz.Sum()), 1)) + " kN");
    }
    private static List<double> NodalFz()
    {
        List<double> r = new List<double>(); IAxisVMModel m = rig.Model;
        for (int i = 1; i <= m.Loads.Count; i++)
        {
            if (m.Loads.get_LoadType(i) != ELoadType.ltNodalForce) continue; Array d; m.Loads.GetLoad(i, out d); byte[] b = d.Cast<object>().Select(Convert.ToByte).ToArray(); r.Add(BitConverter.ToDouble(b, 24));
        }
        return r;
    }

    // ---- connection loads ----------------------------------------------------------------------------------------------------
    private static void ConnectionLoads()
    {
        IAxisVMModel m = rig.Model; Frame f = Steel(2, 1, 1, 6, 5, 3.5); int g = Case("Dead load", ELoadGroupType.lgtPermanent), w = Case("Wind", ELoadGroupType.lgtIncidental);
        foreach (int l in f.Main) LineLoad(g, l, -10); foreach (int c in f.Columns.Take(1)) { RLoadBeamDistributed r = new RLoadBeamDistributed { LoadCaseId = w, LineId = c, SystemGLR = ESystem.sysGlobal, qx1 = 4, qx2 = 4, Position1 = 0, Position2 = 3.5, DistributionType = EBeamRibDistributionType.brdtLength }; m.Loads.AddBeamDistributed(ref r); }
        int k1 = m.LoadCombinations.Add("ULS 1: 1.35 G", ECombinationType.ctULS, Dbl(1.35), Ids(new[] { g })), k2 = m.LoadCombinations.Add("ULS 2: 1.35 G + 1.5 W", ECombinationType.ctULS, Dbl(1.35, 1.5), Ids(new[] { g, w })); Rig.Check(k1 > 0 && k2 > 0, "two combinations");
        m.SaveToFile(Temp("Connections.axs"), No); if (!Solve()) return; rig.View(EView.vPerspective, EDisplay.dWireframe); Results(g, EResultComponent.rc_lfMy, EDisplayMode.dmDiagramFilled); Clean(); rig.Shot("model", "Combinations=2");
        rig.Select(new[] { f.Main[0] }); rig.Shot("select", "Combinations=2"); object result = null;
        rig.Run("ConnectionLoadExtractor", "ConnectionLoadExtractorFunction", x =>
        {
            if (x.GetType().Name == "ConnectionLoadResultForm")
            {
                TabControl t = (TabControl)Rig.Field(x, "tabs"); result = x.GetType().GetField("result", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(x);
                for (int i = 0; i < t.TabCount; i++) { t.SelectedIndex = i; if (i == 0 || i == 3 || i >= t.TabCount - 2) rig.FormShot(x, "tab " + t.TabPages[i].Text, null); } x.Close(); return;
            }
            rig.FormShot(x, "open", Rig.Field(x, "lstCombos")); rig.FormShot(x, "axes", Rig.Field(x, "axes")); Button ok = (Button)Rig.Field(x, "Ok"); rig.FormShot(x, "ok", ok); ok.PerformClick();
        });
        Rig.Check(result != null, "the result window opened"); if (result == null) return;
        // against AxisVM's own forces: My at the start of the beam, combination 2
        Array v, xs; m.Results.Forces.GetLineForcesByLoadCombinationId(f.Main[0], k2, 1, EAnalysisType.atLinearStatic, out v, out xs); RLineForceValues first = (RLineForceValues)v.GetValue(v.GetLowerBound(0));
        dynamic R = result; bool found = false; foreach (dynamic row in R.All) if ((int)row.ComboId == k2 && (bool)row.End.IsStart) { found = true; Near(Math.Abs((double)row.Raw[4]), Math.Abs(first.lfvMy), "My of the table = My of AxisVM"); Near(Math.Abs((double)row.Raw[2]), Math.Abs(first.lfvVz), "Vz of the table = Vz of AxisVM"); }
        Rig.Check(found, "the start of the beam is in the table");
    }

    // ---- connection check, steel plates --------------------------------------------------------------------------------------------
    private static void ConnectionPlates()
    {
        IAxisVMModel m = rig.Model; int mat = m.Materials.AddFromCatalog(ENationalDesignCode.ndcEuroCode, "GL 24h"), post = m.CrossSections.AddRectangular("160x320", 0.16, 0.32, ECrossSectionProcess.cspOther), beam = m.CrossSections.AddRectangular("160x400", 0.16, 0.40, ECrossSectionProcess.cspOther), rafter = m.CrossSections.AddRectangular("160x360", 0.16, 0.36, ECrossSectionProcess.cspOther); Rig.Check(mat > 0 && post > 0 && beam > 0 && rafter > 0, "material and sections"); int joint = 0, eave = 0;
        Func<int, int, int, int> timber = (a, b, sec) => { RPoint3d e = new RPoint3d(); int id = rig.Line(a, b); m.Lines.Item[id].DefineAsTimberBeam(mat, 1, 0.6, sec, sec, ref e, ref e); return id; };
        int g = Case("Dead load", ELoadGroupType.lgtPermanent), q = Case("Floor", ELoadGroupType.lgtIncidental), w = Case("Snow", ELoadGroupType.lgtIncidental, 0.5, 0.2, 0); m.LoadCases.set_LoadDurationClass(q, ELoadDurationClass.ldcMedium); m.LoadCases.set_LoadDurationClass(w, ELoadDurationClass.ldcShort);
        foreach (double y in new[] { 0.0, 4.0 })
        {
            int a0 = rig.Node(0, y, 0), a1 = rig.Node(0, y, 3), a2 = rig.Node(0, y, 5.5), b0 = rig.Node(5, y, 0), b1 = rig.Node(5, y, 3), b2 = rig.Node(5, y, 5.5), top = rig.Node(2.5, y, 5.5 + 2.5 * Math.Tan(Math.PI / 6)); rig.Fix(a0, true); rig.Fix(b0, true); if (y == 0) { joint = a1; eave = a2; }
            timber(a0, a1, post); timber(a1, a2, post); timber(b0, b1, post); timber(b1, b2, post); int f = timber(a1, b1, beam), r1 = timber(a2, top, rafter), r2 = timber(b2, top, rafter);
            LineLoad(g, f, -1.5); LineLoad(q, f, -3); foreach (int r in new[] { r1, r2 }) { LineLoad(g, r, -1); LineLoad(w, r, -1.5); }
        }
        m.SaveToFile(Temp("Timber frame.axs"), No); if (!Solve()) return; rig.View(EView.vPerspective, EDisplay.dRendered); Clean(); rig.Shot("model"); Results(q, EResultComponent.rc_lfMy, EDisplayMode.dmDiagramFilled); rig.View(EView.vPerspective, EDisplay.dWireframe); rig.Shot("moments");
        foreach (int node in new[] { joint, eave })
        {
            string at = node == joint ? "" : "roof "; m.SelectAll(No); m.Nodes.set_Selected(node, Yes); rig.Shot(at + "select"); string outcome = ""; int rows = 0;
            rig.Nested = x => { rig.FormShot(x, at + "report"); if (node == joint) for (int page = 1; page <= 3; page += 2) rig.Page(x, "page " + page, page); x.Close(); };
            rig.Run("ConnectionCheck", "ConnectionCheckFunction", x =>
            {
                x.Top = 0; ComboBox kind = (ComboBox)Rig.Field(x, "kind"); if (node == joint) rig.FormShot(x, "open", kind); kind.SelectedIndex = kind.Items.Cast<object>().ToList().FindIndex(o => o.ToString().StartsWith("Steel plates, any")); Wait(); rig.FormShot(x, at + "kind", kind);
                ComboBox plates = (ComboBox)Rig.Field(x, "plateSet"); if (node == eave) { plates.SelectedIndex = 2; Wait(); } rig.FormShot(x, at + "plates", plates); rig.FormShot(x, at + "members"); rig.FormShot(x, at + "result");
                ComboBox pin = (ComboBox)Rig.Field(x, "pin"); Panel side = null; for (Control c = pin; c != null; c = c.Parent) { ScrollableControl sc = c as ScrollableControl; if (sc != null && sc.AutoScroll) { sc.ScrollControlIntoView(pin); side = c as Panel; break; } } rig.FormShot(x, at + "pin", pin);
                DataGridView checks = (DataGridView)Rig.Field(x, "checks"), near = (DataGridView)Rig.Field(x, "distances"); rows = checks.Rows.Count; double most = 0; foreach (DataGridViewRow r in checks.Rows) { string v = Convert.ToString(r.Cells[4].Value).Replace("%", "").Trim(); double d; most = Math.Max(most, double.TryParse(v, out d) ? d : 999); Console.WriteLine("      " + string.Join(" | ", r.Cells.Cast<DataGridViewCell>().Select(c => c.Value))); } foreach (DataGridViewRow r in near.Rows) if (Convert.ToString(r.Cells[4].Value) != "ok") most = 998; Rig.Check(most <= 100, "node " + node + ": every check and distance is kept, " + most + " %");
                outcome = (string)x.GetType().GetProperty("Outcome").GetValue(x, null); int plate = checks.Rows.Cast<DataGridViewRow>().ToList().FindIndex(r => Convert.ToString(r.Cells[0].Value).StartsWith("Plate:")); checks.FirstDisplayedScrollingRowIndex = Math.Max(0, plate); Wait(); rig.FormShot(x, at + "plate checks");
                Button paper = ButtonOf(x, "Report..."); rig.FormShot(x, at + "paper", paper); paper.PerformClick(); Button ok = (Button)Rig.Field(x, "Ok"); ok.PerformClick();
            }); rig.Nested = null;
            Rig.Check(rows > 12 && outcome.StartsWith("Strong enough"), "node " + node + ": " + rows + " checks, " + outcome);
        }
    }
    private static void Wait() { for (int i = 0; i < 12; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(40); } }

    // ---- Rhino import and live link --------------------------------------------------------------------------------------------
    // Building.json and Building.axlink.json come from scripts/Capture-RhinoFilms.ps1 (scenes rhino-export and rhino-link-send).
    private const string Demo = @"C:\Temp\Toolbox demo\";
    private static void Import(string file, Action<Form> settings, bool send = false)
    {
        rig.Run("RhinoImport", "RhinoImportLogic", w =>
        {
            Rig.Field(w, "txtPath").Text = file; w.GetType().GetMethod("ReadFile", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(w, null);
            if (settings != null) settings(w); if (send) Radio(w, "radTo"); rig.FormShot(w, send ? "send" : "load", Rig.Field(w, "btnOk")); Click(w, "btnOk");
        });
        rig.Model.SelectAll(No);
    }
    private static void Units(Form w) { ComboBox c = (ComboBox)Rig.Field(w, "cboLength"); int i = c.Items.Cast<object>().Select(o => o.ToString().ToLowerInvariant()).ToList().FindIndex(s => s == "m" || s.StartsWith("m ") || s.StartsWith("met")); if (i >= 0) c.SelectedIndex = i; }
    private static void RhinoImport()
    {
        IAxisVMModel m = rig.Model; rig.App.MainFormTab = EMainFormTab.mftElements;
        Import(Demo + "Building.json", w => { rig.FormShot(w, "open", Rig.Field(w, "txtPath")); Units(w); foreach (Button more in Rig.All(w).OfType<Button>().Where(x => x.Text.StartsWith("Show more")).ToList()) more.PerformClick(); rig.FormShot(w, "units", Rig.Field(w, "cboLength")); rig.FormShot(w, "dry", Rig.Field(w, "chkDryRun")); });
        Console.WriteLine("      nodes " + m.Nodes.Count + " lines " + m.Lines.Count + " members " + m.Members.Count + " domains " + m.Domains.Count + " panels " + m.LoadPanels.Count + " supports " + m.NodalSupports.Count);
        rig.View(EView.vPerspective, EDisplay.dRendered); Clean(); rig.Shot("result", "Members=26", "Slabs=" + m.Domains.Count, "Load panels=" + m.LoadPanels.Count);
        Rig.Check(m.Domains.Count == 2 && m.LoadPanels.Count == 2 && m.NodalSupports.Count == 6, "2 slabs, 2 load panels, 6 supports"); double len = 0; for (int i = 1; i <= m.Lines.Count; i++) if (m.Lines.Item[i].LineType == ELineType.ltBeam || m.Lines.Item[i].LineType == ELineType.ltRib) len += m.Lines.Item[i].Length;
        Near(len, 6 * 3.6 + 3 * 3.0 + 3 * 4.4 + 8 * 6 + 3 * 5 + 3 * Math.Sqrt(25 + 1.96), "total length of the members, as drawn in Rhino");
        int dead = 0, snow = 0; for (int i = 1; i <= m.LoadCases.Count; i++) { if (m.LoadCases.get_Name(i) == "Dead") dead = i; if (m.LoadCases.get_Name(i) == "Snow") snow = i; } Rig.Check(dead > 0 && snow > 0, "the load cases of Rhino are there");
        rig.App.MainFormTab = EMainFormTab.mftLoads; m.Windows.LoadCaseIndex = dead; rig.View(EView.vPerspective, EDisplay.dWireframe); Clean(true); rig.Shot("loads", "Load case=Dead");
        m.SaveToFile(Temp("Building.axs"), No);
        Mesh(); if (Solve()) { Near(Math.Abs(SumRz(dead)), 2.5 * 60, "dead load: 2.5 kN/m² x 60 m²"); Near(Math.Abs(SumRz(snow)), .8 * 12 * Math.Sqrt(25 + 1.96), "snow: 0.8 kN/m² on the roof surface"); Results(dead, EResultComponent.rc_d_eZ, EDisplayMode.dmIsosurfaces2D, true); Clean(); rig.Shot("deflection", "Deflection=eZ"); }
    }
    /// <summary>The model of the Grasshopper example, as Send wrote it (Toolbox-example.axlink.json in the demo folder).</summary>
    private static void GrasshopperImport()
    {
        IAxisVMModel m = rig.Model; rig.App.MainFormTab = EMainFormTab.mftElements; string file = Demo + "Toolbox-example.axlink.json";
        Import(file, w => { ComboBox c = (ComboBox)Rig.Field(w, "cboLength"); int i = c.Items.Cast<object>().Select(o => o.ToString().ToLowerInvariant()).ToList().FindIndex(x => x.StartsWith("mm") || x.StartsWith("milli")); if (i >= 0) c.SelectedIndex = i; rig.FormShot(w, "ax-open", Rig.Field(w, "txtPath")); });
        rig.View(EView.vPerspective, EDisplay.dRendered); Clean(); rig.Shot("ax-model", "Members=8", "Slabs=" + m.Domains.Count); Rig.Check(m.Domains.Count == 1 && m.NodalSupports.Count == 4, "the slab and four supports");
        m.SaveToFile(Temp("Toolbox example.axs"), No); Mesh(); if (!Solve()) return; int uls = 0; for (int i = 1; i <= m.LoadCases.Count; i++) if (m.LoadCases.get_Name(i) == "Live") uls = i; Near(Math.Abs(SumRz(uls)), 90, "live load: 3 kN/m² x 30 m²"); Results(uls, EResultComponent.rc_d_eZ, EDisplayMode.dmIsosurfaces2D, true); Clean(); rig.Shot("ax-result", "Load case=Live");
    }
    private static void Mesh()
    {
        IAxisVMModel m = rig.Model; for (int i = 1; i <= m.Domains.Count; i++) m.Domains.set_Selected(i, Yes); Array c, p, l;
        RDomainMeshParameters_V171 q = new RDomainMeshParameters_V171 { MeshSize = .5, MeshType = EMeshType.mtAdaptive, MeshGeometryType = EMeshGeometryType.mgtMixedQuadTriangle, QuadMeshQuality = 3, GenDomainIntersection = Yes };
        int rc = m.Domains.GenerateMeshOnSelectedDomains_V171(ref q, out c, out p, out l); if (rc <= 0) Rig.Check(false, "mesh (" + rc + ")"); m.SelectAll(No);
    }
    /// <summary>The building as Rhino sent it (rhino-link-send), calculated; every result, and back to Rhino (rhino-results-film).</summary>
    private static void ResultsScene()
    {
        IAxisVMModel m = rig.Model; rig.App.MainFormTab = EMainFormTab.mftElements; Import(Demo + "Building.axlink.json", Units); m.SaveToFile(Temp("Building results.axs"), No); Mesh();
        rig.View(EView.vPerspective, EDisplay.dRendered); Clean(); rig.Shot("model"); if (!Solve()) return; string file = Demo + "Building.axresults.json"; if (File.Exists(file)) File.Delete(file);
        rig.Nested = n =>
        {
            Rig.Field(n, "path").Text = file; rig.FormShot(n, "choose", Rig.Field(n, "kinds")); rig.FormShot(n, "write", Rig.Field(n, "Ok")); ((Button)Rig.Field(n, "Ok")).PerformClick();
        };
        try
        {
            rig.Run("Results", "ResultsFunction", w =>
            {
                Action<string, string, string> show = (kind, of, part) => { w.GetType().GetMethod("Show", new[] { typeof(string), typeof(string), typeof(string) }).Invoke(w, new object[] { kind, of, part }); for (int i = 0; i < 6; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(40); } };
                show("line_forces", "Dead", "My"); rig.FormShot(w, "open", Rig.Field(w, "kinds")); rig.FormShot(w, "case", Rig.Field(w, "cases")); show("nodal_reactions", "Dead", "Rz"); rig.FormShot(w, "reactions", Rig.Field(w, "kinds"));
                show("surface_forces", "Dead", "mx"); rig.FormShot(w, "slabs", Rig.Field(w, "parts")); show("displacements", "Dead", "eZ"); rig.FormShot(w, "deflection"); show("line_forces", "Largest of all load cases", "My"); rig.FormShot(w, "largest", Rig.Field(w, "cases"));
                Button send = ButtonOf(w, "Send to Rhino"); rig.FormShot(w, "send", send); send.PerformClick(); rig.FormShot(w, "sent"); w.Close();
            });
        }
        finally { rig.Nested = null; }
        Rig.Check(File.Exists(file), "the results file for Rhino is written");
    }
    private static void RhinoLink()
    {
        IAxisVMModel m = rig.Model; rig.App.MainFormTab = EMainFormTab.mftElements; Import(Demo + "Building.axlink.json", w => { Units(w); rig.FormShot(w, "open", Rig.Field(w, "txtPath")); });
        rig.View(EView.vPerspective, EDisplay.dRendered); Clean(); rig.Shot("loaded"); m.SaveToFile(Temp("Building linked.axs"), No);
        // the change in AxisVM: another section for one beam, and one new member
        int target = 0; RPoint3d a = new RPoint3d(), b = new RPoint3d(); for (int i = 1; i <= m.Lines.Count && target == 0; i++) { IAxisVMLine l = m.Lines.Item[i]; if (l.LineType != ELineType.ltBeam) continue; m.Nodes.GetNodeCoord(l.StartNode, ref a); m.Nodes.GetNodeCoord(l.EndNode, ref b); if (Math.Abs(a.z - 6.6) < .01 && Math.Abs(b.z - 6.6) < .01) target = i; }
        Rig.Check(target > 0, "found the eaves beam"); int mat, s, e; RPoint3d x = new RPoint3d(), y = new RPoint3d(); IAxisVMLine t = m.Lines.Item[target]; t.GetBeamData(out mat, out s, out e, ref x, ref y); int big = m.CrossSections.AddFromCatalog(ECrossSectionShape.cssI, "IPE 400"); Rig.Check(big > 0 && t.DefineAsBeam(mat, big, big, ref x, ref y) > 0, "the eaves beam becomes IPE 400");
        int n1 = 0, n2 = 0; for (int i = 1; i <= m.Nodes.Count; i++) { m.Nodes.GetNodeCoord(i, ref a); if (Math.Abs(a.x) < .01 && Math.Abs(a.y) < .01 && Math.Abs(a.z) < .01) n1 = i; if (Math.Abs(a.x) < .01 && Math.Abs(a.y - 5) < .01 && Math.Abs(a.z - 3.6) < .01) n2 = i; }
        int brace = rig.Beam(n1, n2, mat, s); rig.Select(new[] { target, brace }); rig.Shot("changed", "Changed=1 section", "New=1 member"); m.SelectAll(No);
        Import(Demo + "Building.axlink.json", null, true); Rig.Check(!rig.Messages.Any(q => q.Contains("failed")), "sent back to the link file");
    }

    // ---- timber serviceability (work in progress) ------------------------------------------------------------------------------
    private static void TimberSls()
    {
        IAxisVMModel m = rig.Model; Environment.SetEnvironmentVariable("NEXTRA_TIMBERSLS_DIR", Path.Combine(root, "timber-settings")); Directory.CreateDirectory(Path.Combine(root, "timber-settings")); foreach (string q in Directory.GetFiles(Path.Combine(root, "timber-settings"))) File.Delete(q);
        int mat = rig.Material("C24"), sec = m.CrossSections.AddRectangular("71x221", .071, .221, ECrossSectionProcess.cspOther); List<int> joists = new List<int>(); int g = Case("Dead load", ELoadGroupType.lgtPermanent), v = Case("Live load", ELoadGroupType.lgtIncidental, .4, .5, .3);
        for (int i = 0; i < 8; i++) { int a = rig.Node(i * .61, 0, 0), b = rig.Node(i * .61, 4.2, 0); int l = rig.Beam(a, b, mat, sec); rig.Fix(a, false, true); rig.Fix(b, false); joists.Add(l); LineLoad(g, l, -.61 * 1.0); LineLoad(v, l, -.61 * 1.75); }
        m.SaveToFile(Temp("Timber floor.axs"), No); rig.App.MainFormTab = EMainFormTab.mftLoads; m.Windows.LoadCaseIndex = v; rig.View(EView.vPerspective, EDisplay.dWireframe); Clean(true); rig.Shot("model", "Joists=71 x 221 mm", "Live load=1.75 kN/m²"); if (!Solve()) return; rig.Select(joists); rig.Shot("select");
        rig.Run("TimberSls", "TimberSlsFunction", w =>
        {
            TabControl t = (TabControl)Rig.Field(w, "tabs"); Button add = ButtonOf(w, "Add selection as floor"); rig.FormShot(w, "open", add); add.PerformClick(); rig.FormShot(w, "members", add); t.SelectedIndex = 1; rig.FormShot(w, "loads", Rig.Field(w, "sourceBox")); t.SelectedIndex = 2; rig.FormShot(w, "deflection", Rig.Field(w, "presetBox")); t.SelectedIndex = 3; rig.FormShot(w, "vibration");
            Button go = (Button)Rig.Field(w, "Ok"); rig.FormShot(w, "run", go); go.PerformClick(); Application.DoEvents(); t.SelectedIndex = 4; rig.FormShot(w, "results"); DataGridView r = (DataGridView)Rig.Field(w, "resultGrid"); Rig.Check(r.Rows.Count >= 8, "a result for every joist: " + r.Rows.Count + " rows");
            for (int k = 0; k < Math.Min(3, r.Rows.Count); k++) Console.WriteLine("      " + string.Join(" | ", r.Rows[k].Cells.Cast<DataGridViewCell>().Select(c => Convert.ToString(c.FormattedValue)))); m.SelectAll(No); rig.View(EView.vPerspective, EDisplay.dRendered); Clean(); rig.Shot("coloured"); w.Close();
        });
    }
}
