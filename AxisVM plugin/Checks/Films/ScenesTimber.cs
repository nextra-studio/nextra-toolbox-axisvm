// The scenes of the timber tools: I-joists, floors, sheathing, joints and reports.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using AxisVM;

internal static partial class Films
{
    private const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    // ---- driving a window -----------------------------------------------------------------------------------------------------
    /// <summary>A picture with this control scrolled into view, and the pointer on it.</summary>
    private static void At(Form f, string step, Control c)
    {
        for (Control p = c.Parent; p != null; p = p.Parent) { ScrollableControl s = p as ScrollableControl; if (s != null && s.AutoScroll) { s.AutoScrollPosition = new System.Drawing.Point(0, Math.Max(0, s.PointToClient(c.PointToScreen(System.Drawing.Point.Empty)).Y - s.AutoScrollPosition.Y - 170)); break; } }
        Wait(); rig.FormShot(f, step, c);
    }
    private static Control F(Form f, string field) { return Rig.Field(f, field); }
    private static object Get(object o, string field) { for (Type t = o.GetType(); t != null; t = t.BaseType) { FieldInfo i = t.GetField(field, Any | BindingFlags.DeclaredOnly); if (i != null) return i.GetValue(o); } throw new MissingFieldException(o.GetType().Name, field); }
    private static object Call(object o, string method, params object[] a) { return o.GetType().GetMethods(Any).First(x => x.Name == method && x.GetParameters().Length == a.Length).Invoke(o, a); }
    /// <summary>Chooses the line that starts with this text.</summary>
    private static void Pick(Control c, string start)
    {
        ComboBox b = (ComboBox)c; int i = b.Items.Cast<object>().ToList().FindIndex(o => o.ToString().StartsWith(start)); Rig.Check(i >= 0, "\"" + start + "\" is in the list" + (i < 0 ? ": " + string.Join(" | ", b.Items.Cast<object>().Take(40)) : "")); if (i >= 0) b.SelectedIndex = i; Wait();
    }
    private static void Type_(Control c, string text) { c.Text = text; Wait(); }
    private static string OutcomeOf(Form f) { return (string)f.GetType().GetProperty("Outcome", Any).GetValue(f, null); }
    /// <summary>The report of a window: its choice, and some pages.</summary>
    private static void Paper(Form f, string step, params int[] pages)
    {
        rig.Nested = x => { rig.FormShot(x, step); foreach (int p in pages) rig.Page(x, "page " + p, p); x.Close(); };
        Button b = ButtonOf(f, "Report..."); rig.FormShot(f, "paper", b); b.PerformClick(); rig.Nested = null;
    }

    // ---- models ---------------------------------------------------------------------------------------------------------------
    private static Type Tool(string addon, string type) { return Rig.Entry(addon, type).DeclaringType; }
    private static object Joist(string name)
    {
        Type t = Tool("JoistSection", "JoistSectionFunction").Assembly.GetType("AxisVM_plugin.Core.JoistTables", true); object all = t.GetMethod("Load", Any).Invoke(null, null); object j = t.GetMethod("Find", Any).Invoke(null, new[] { all, name }); Rig.Check(j != null, "joist " + name); return j;
    }
    private static void Give(string joist, List<int> lines) { Tool("JoistSection", "JoistSectionFunction").GetMethod("Run", Any).Invoke(null, new object[] { rig.Model, Joist(joist), lines, 1, true }); }
    private static void Spread(int lc, int line, double q)
    {
        if (rig.Model.Lines.Item[line].LineType != ELineType.ltRib) { LineLoad(lc, line, q); return; }
        RLoadRibDistributed r = new RLoadRibDistributed { LoadCaseId = lc, LineId = line, SystemGLR = ESystem.sysGlobal, qz1 = q, qz2 = q, Position1 = 0, Position2 = rig.Model.Lines.Item[line].Length, DistributionType = EBeamRibDistributionType.brdtLength, Trapezoid = No }; if (rig.Model.Loads.AddRibDistributed(ref r) <= 0) Rig.Check(false, "load on rib " + line);
    }
    private static int Sheet(string name, double t, int[] edges, double E, double rho)
    {
        IAxisVMModel m = rig.Model; int mat = E == 0 ? m.Materials.AddFromCatalog(ENationalDesignCode.ndcEuroCode, name) : m.Materials.AddTimber(ENationalDesignCode.ndcEuroCode, "Eurocode", "Board", name, 0xB8D8F0, 0x406080, E, E / 2, E / 2, 0.2, 0.2, 0.2, 5e-6, 5e-6, 5e-6, rho); Rig.Check(mat > 0, "material " + name);
        RSurfaceAttr at = new RSurfaceAttr { SurfaceType = ESurfaceType.stShell, Thickness = t, MaterialId = mat }; Array ids = Ids(edges); int d = m.Domains.Add(ids, ref at); Rig.Check(d > 0, "sheet"); return d;
    }
    private static int[] Loop(params double[][] c) { int[] n = c.Select(p => rig.Node(p[0], p[1], p[2])).ToArray(); return Enumerable.Range(0, c.Length).Select(i => rig.Line(n[i], n[(i + 1) % c.Length])).ToArray(); }
    private static void SelectDomains(params int[] ids) { rig.Model.SelectAll(No); foreach (int d in ids) rig.Model.Domains.set_Selected(d, Yes); }
    private static void Mesh(double size)
    {
        IAxisVMModel m = rig.Model; RDomainMeshParameters_V171 mesh = new RDomainMeshParameters_V171 { MeshSize = size, MeshType = EMeshType.mtAdaptive, MeshGeometryType = EMeshGeometryType.mgtMixedQuadTriangle, QuadMeshQuality = 6 };
        m.SelectAll(No); for (int i = 1; i <= m.Domains.Count; i++) m.Domains.set_Selected(i, Yes); Array x, y, z; m.Domains.GenerateMeshOnSelectedDomains_V171(ref mesh, out x, out y, out z); m.SelectAll(No);
    }
    private static void DomainLoad(int lc, int d, double q) { RLoadDomainConstant r = new RLoadDomainConstant { LoadCaseId = lc, DomainId = d, SystemGLR = ESystem.sysGlobal, qz = q }; if (rig.Model.Loads.AddDomainConstant(ref r) <= 0) Rig.Check(false, "load on domain " + d); }

    // ---- I-joist section ------------------------------------------------------------------------------------------------------
    private static void JoistSection()
    {
        IAxisVMModel m = rig.Model; int mat = rig.Material("C24"), sec = m.CrossSections.AddRectangular("60x220", .06, .22, ECrossSectionProcess.cspOther); List<int> joists = new List<int>(); int g = Case("Dead load", ELoadGroupType.lgtPermanent), q = Case("Live load", ELoadGroupType.lgtIncidental);
        for (int i = 0; i < 7; i++) { int a = rig.Node(i * .6, 0, 0), b = rig.Node(i * .6, 4.8, 0); joists.Add(rig.Beam(a, b, mat, sec)); rig.Fix(a, false, true); rig.Fix(b, false); }
        m.SaveToFile(Temp("Joist floor.axs"), No); rig.View(EView.vPerspective, EDisplay.dRendered); Clean(); rig.Shot("model"); rig.Select(joists); rig.Shot("select");
        rig.Run("JoistSection", "JoistSectionFunction", w =>
        {
            w.Top = 0; rig.FormShot(w, "open"); Pick(F(w, "flange"), "58 x 39"); Pick(F(w, "depth"), "300"); rig.FormShot(w, "joist", F(w, "depth")); rig.FormShot(w, "values", F(w, "grid"));
            Paper(w, "file", 1, 2);
            Call(w, "BuildOwn", null, 89.0, 45.0, 360.0, 10.0, "Kerto-S", "OSB/3"); Wait(); At(w, "own", F(w, "name")); Rig.Check(((TextBox)F(w, "name")).Text.StartsWith("I89x360"), "the own joist gets its name: " + ((TextBox)F(w, "name")).Text); At(w, "own materials", F(w, "flangeOf")); At(w, "own sizes", ((Dictionary<string, TextBox>)Get(w, "box"))["b"]); At(w, "own declared", ((Dictionary<string, TextBox>)Get(w, "box"))["EI"]);
            Call(w, "Choose", "FJI 58x300"); Wait(); At(w, "members", F(w, "ribs")); At(w, "ok", F(w, "Ok")); ((Button)F(w, "Ok")).PerformClick();
        });
        IAxisVMCrossSection s = null; for (int i = 1; i <= m.CrossSections.Count; i++) if (m.CrossSections.Item[i].Name.StartsWith("FJI58x300")) s = m.CrossSections.Item[i]; Rig.Check(s != null && joists.All(j => m.Lines.Item[j].LineType == ELineType.ltRib), "the joists are ribs with the section " + (s == null ? "?" : s.Name));
        foreach (int j in joists) { Spread(g, j, -.6); Spread(q, j, -1.2); } m.SelectAll(No); rig.App.MainFormTab = EMainFormTab.mftElements; rig.View(EView.vPerspective, EDisplay.dRendered); Clean(); rig.Shot("result", "Section=FJI58x300_LVL_OSB", "Web=OSB", "Flange=LVL");
        if (!Solve()) return; Results(q, EResultComponent.rc_lfMy, EDisplayMode.dmDiagramFilled); rig.View(EView.vPerspective, EDisplay.dWireframe); Clean(); rig.Shot("moments");
    }

    // ---- I-joist check --------------------------------------------------------------------------------------------------------
    private static void JoistCheck()
    {
        IAxisVMModel m = rig.Model; int mat = rig.Material("C24"), sec = m.CrossSections.AddRectangular("60x220", .06, .22, ECrossSectionProcess.cspOther), other = m.CrossSections.AddRectangular("Roof joist", .058, .3, ECrossSectionProcess.cspOther); List<int> named = new List<int>(), plain = new List<int>(); int g = Case("Dead load", ELoadGroupType.lgtPermanent), q = Case("Live load", ELoadGroupType.lgtIncidental); m.LoadCases.set_LoadDurationClass(q, ELoadDurationClass.ldcMedium);
        for (int i = 0; i < 6; i++)
        {
            int a = rig.Node(i * .6, 0, 0), c = rig.Node(i * .6, 4.2, 0), b = rig.Node(i * .6, 7.8, 0); rig.Fix(a, false, true); rig.Fix(c, false); rig.Fix(b, false); List<int> to = i < 4 ? named : plain; RPoint3d e = new RPoint3d(); foreach (int[] p in new[] { new[] { a, c }, new[] { c, b } }) { int l = rig.Line(p[0], p[1]); m.Lines.Item[l].DefineAsRib(mat, i < 4 ? sec : other, i < 4 ? sec : other, ref e, ref e); to.Add(l); }
        }
        Give("FJI 58x300", named); foreach (int l in named.Concat(plain)) { Spread(g, l, -.6); Spread(q, l, -1.5); }
        m.SaveToFile(Temp("Two spans.axs"), No); rig.View(EView.vPerspective, EDisplay.dRendered); Clean(); rig.Shot("model"); if (!Solve()) return; Results(q, EResultComponent.rc_lfMy, EDisplayMode.dmDiagramFilled); rig.View(EView.vPerspective, EDisplay.dWireframe); Clean(); rig.Shot("moments");
        rig.App.MainFormTab = EMainFormTab.mftElements; rig.View(EView.vPerspective, EDisplay.dWireframe); Clean(); rig.Select(Enumerable.Range(1, m.Lines.Count)); rig.Shot("select"); string outcome = ""; int spans = 0;
        rig.Run("JoistCheck", "JoistCheckFunction", w =>
        {
            w.Top = 0; rig.FormShot(w, "open", F(w, "method")); DataGridView which = (DataGridView)F(w, "which"); At(w, "which", which); DataGridViewRow bad = which.Rows.Cast<DataGridViewRow>().FirstOrDefault(r => r.Cells[1].Value == null); Rig.Check(bad != null, "the section \"Roof joist\" is not known"); if (bad == null) { w.Close(); return; }
            rig.Nested = x => { x.Top = 0; rig.FormShot(x, "choose"); Call(x, "BuildOwn", null, 58.0, 39.0, 300.0, 9.0, "Kerto-S", "OSB/3"); Wait(); At(x, "build", F(x, "flangeOf")); Button use = (Button)F(x, "Ok"); rig.FormShot(x, "use", use); use.PerformClick(); };
            which.CurrentCell = bad.Cells[1]; which.EndEdit(); bad.Cells[1].Value = "Choose or build..."; for (int i = 0; i < 6; i++) Wait(); rig.Nested = null; which.EndEdit(); which.CurrentCell = which.Rows[0].Cells[0]; At(w, "known", which);
            At(w, "support", F(w, "restraint")); At(w, "limits", F(w, "instant")); At(w, "duration", F(w, "loads")); DataGridView s = (DataGridView)F(w, "spans"); spans = s.Rows.Count; DataGridViewRow most = s.Rows.Cast<DataGridViewRow>().OrderByDescending(r => { double d; return double.TryParse(Convert.ToString(r.Cells[3].Value).Replace("%", "").Trim(), out d) ? d : 0; }).First(); s.CurrentCell = most.Cells[0]; Wait(); Rig.Check(((DataGridView)F(w, "rows")).Rows.Cast<DataGridViewRow>().Any(r => Convert.ToString(r.Cells[5].Value) == Convert.ToString(most.Cells[3].Value)), "the checks belong to the chosen span: " + most.Cells[3].Value); rig.FormShot(w, "spans", s); rig.FormShot(w, "checks", F(w, "rows")); outcome = OutcomeOf(w);
            foreach (DataGridViewRow r in ((DataGridView)F(w, "rows")).Rows) Console.WriteLine("      " + string.Join(" | ", r.Cells.Cast<DataGridViewCell>().Select(c => c.Value))); Paper(w, "file", 1, 2, 3); ((Button)F(w, "Ok")).PerformClick();
        });
        Rig.Check(spans == 12 && outcome.Length > 0, spans + " spans: " + outcome); m.SelectAll(No);
    }

    // ---- floor vibration ------------------------------------------------------------------------------------------------------
    private static void FloorVibration()
    {
        IAxisVMModel m = rig.Model; int g = Case("Dead load", ELoadGroupType.lgtPermanent), q = Case("Live load", ELoadGroupType.lgtIncidental), r = Case("Snow on the roof", ELoadGroupType.lgtIncidental, .5, .2, 0); int[] e = Loop(new double[] { 0, 0, 0 }, new[] { 4.6, 0, 0 }, new double[] { 4.6, 6, 0 }, new double[] { 0, 6, 0 }); int slab = Sheet("C24", .18, e, 0, 0);
        foreach (int l in new[] { e[1], e[3] }) { RStiffnesses s = new RStiffnesses { x = 1e10, y = 1e10, z = 1e10 }; RNonLinearity nl = new RNonLinearity(); RResistances rs = new RResistances(); Rig.Check(m.LineSupports.AddEdgeGlobal(ref s, ref nl, ref rs, l, 0, 0, slab, 0) > 0, "edge support"); }
        DomainLoad(g, slab, -2.3); DomainLoad(q, slab, -2); DomainLoad(r, slab, -.01); Mesh(.4); m.SaveToFile(Temp("Timber slab.axs"), No); rig.App.MainFormTab = EMainFormTab.mftElements; rig.View(EView.vPerspective, EDisplay.dRendered); Clean(); rig.Shot("model"); string said = "";
        rig.Run("FloorVibration", "FloorVibrationFunction", w =>
        {
            w.Top = 0; rig.FormShot(w, "open"); At(w, "masses", F(w, "shares")); Button run = ButtonOf(w, "Calculate the modes in AxisVM"); At(w, "run", run); run.PerformClick(); Wait(); rig.FormShot(w, "level"); At(w, "walking", F(w, "level")); At(w, "building", F(w, "use")); rig.FormShot(w, "point", F(w, "results")); Call(w, "Below", 2); Wait(); rig.FormShot(w, "acceleration", F(w, "below")); Call(w, "Below", 3); Wait(); rig.FormShot(w, "resonance", F(w, "below"));
            Call(w, "Choose", 3); Wait(); rig.FormShot(w, "mode", F(w, "show")); Call(w, "Choose", 1); Wait(); rig.FormShot(w, "velocity", F(w, "show")); At(w, "press", F(w, "press")); ((Button)F(w, "press")).PerformClick(); Wait(); rig.FormShot(w, "stiffness", F(w, "show")); Call(w, "Choose", 0); Wait();
            rig.Nested = x => { rig.FormShot(x, "guide"); x.Close(); }; Button help = ButtonOf(w, "Which level for which use?"); At(w, "help", help); help.PerformClick(); rig.Nested = null; said = OutcomeOf(w); Paper(w, "file", 1, 2); ((Button)F(w, "Ok")).PerformClick();
        });
        Rig.Check(said.Contains("level"), said); m.SelectAll(No);
    }

    // ---- panel fasteners ------------------------------------------------------------------------------------------------------
    private static void PanelFasteners()
    {
        IAxisVMModel m = rig.Model; int q = Case("Live load", ELoadGroupType.lgtIncidental); int[] e = Loop(new double[] { 0, 0, 0 }, new[] { 4.8, 0, 0 }, new[] { 4.8, 3.6, 0 }, new[] { 0, 3.6, 0 }); int floor = Sheet("OSB/3", .022, e, 4.93e6, 600); m.SaveToFile(Temp("Floor sheets.axs"), No); rig.App.MainFormTab = EMainFormTab.mftElements; rig.View(EView.vPerspective, EDisplay.dRendered); Clean(); rig.Shot("model"); SelectDomains(floor); rig.Shot("select"); double edge = 0;
        rig.Run("PanelFastener", "PanelFastenerFunction", w =>
        {
            w.Top = 0; rig.FormShot(w, "open"); Type_(F(w, "sheetWidth"), "1200"); At(w, "sheets", F(w, "sheetWidth")); At(w, "joists", F(w, "make")); At(w, "sizes", F(w, "width")); At(w, "direction", F(w, "direction")); object nails = Get(w, "nails"); Call(nails, "Choose", "Screw 4.5x60"); Wait(); At(w, "screws", (Control)Get(nails, "kind")); At(w, "spacing", (Control)Get(nails, "edge")); At(w, "use", (Control)Get(nails, "use")); rig.FormShot(w, "stiffness", F(w, "grid"));
            edge = Convert.ToDouble(w.GetType().GetProperty("AtEdges", Any).GetValue(w, null)); Paper(w, "file", 1); Button ok = (Button)F(w, "Ok"); rig.FormShot(w, "ok", ok); if (!ok.Enabled) { Rig.Check(false, "the button is off: " + OutcomeOf(w)); w.Close(); return; } ok.PerformClick();
        });
        Rig.Check(m.Domains.Count == 4 && m.EdgeConnections.Count > 0 && m.LinkElements.Count > 0, m.Domains.Count + " sheets, " + m.EdgeConnections.Count + " edge hinges, " + m.LinkElements.Count + " links, " + edge.ToString("0") + " kN/m per m at the edges"); m.SelectAll(No); rig.View(EView.vPerspective, EDisplay.dRendered); Clean(); rig.Shot("result", "Sheets=" + m.Domains.Count, "Edge hinges=" + m.EdgeConnections.Count, "Links=" + m.LinkElements.Count); rig.View(EView.vPerspective, EDisplay.dWireframe); Clean(); rig.Shot("lines");
    }

    // ---- stud wall brace ------------------------------------------------------------------------------------------------------
    private static void StudWallBrace()
    {
        IAxisVMModel m = rig.Model; int wind = Case("Wind", ELoadGroupType.lgtIncidental, .6, .2, 0); double b = 3.6, h = 2.7; int[] n = { rig.Node(0, 0, 0), rig.Node(b, 0, 0), rig.Node(b, 0, h), rig.Node(0, 0, h) }, e = Enumerable.Range(0, 4).Select(k => rig.Line(n[k], n[(k + 1) % 4])).ToArray(); int wall = Sheet("OSB/3", .012, e, 4.93e6, 600);
        m.SaveToFile(Temp("Stud wall.axs"), No); rig.App.MainFormTab = EMainFormTab.mftElements; rig.View(EView.vPerspective, EDisplay.dRendered); Clean(); rig.Shot("model"); SelectDomains(wall); rig.Shot("select"); string total = "";
        rig.Run("WallBrace", "WallBraceFunction", w =>
        {
            w.Top = 0; rig.FormShot(w, "open"); At(w, "sheet", F(w, "sheet")); At(w, "studs", F(w, "wood")); object nails = Get(w, "nails"); At(w, "nails", (Control)Get(nails, "kind")); rig.FormShot(w, "share"); Type_((Control)Get(nails, "edge"), "75"); At(w, "closer", (Control)Get(nails, "edge")); At(w, "hold", F(w, "hold")); At(w, "strap", F(w, "holdFastener")); At(w, "rod", F(w, "rod")); At(w, "shape", F(w, "shape")); At(w, "frame", F(w, "frame")); rig.FormShot(w, "stiffness", F(w, "grid"));
            foreach (DataGridViewRow r in ((DataGridView)F(w, "grid")).Rows) Console.WriteLine("      " + string.Join(" | ", r.Cells.Cast<DataGridViewCell>().Select(c => c.Value))); total = OutcomeOf(w); Paper(w, "file", 1, 2); Button ok = (Button)F(w, "Ok"); rig.FormShot(w, "ok", ok); if (!ok.Enabled) { Rig.Check(false, "the button is off: " + OutcomeOf(w)); w.Close(); return; } ok.PerformClick();
        });
        Rig.Check(m.Domains.Count == 0 && m.Lines.Count > 8, m.Lines.Count + " lines, the sheet is out. " + total); m.SelectAll(No); rig.View(EView.vPerspective, EDisplay.dRendered); Clean(); rig.Shot("result");
        foreach (int i in new[] { 0, 1 }) rig.Fix(n[i], false); foreach (int i in new[] { 2, 3 }) { RStiffnesses s = new RStiffnesses { y = 1e10, zz = 1e10 }; RNonLinearity nl = new RNonLinearity(); RResistances rs = new RResistances(); m.NodalSupports.AddNodalGlobal(ref s, ref nl, ref rs, n[i]); RLoadNodalForce f = new RLoadNodalForce { LoadCaseId = wind, NodeId = n[i], Fx = 5 }; m.Loads.AddNodalForce(ref f); }
        m.SaveToFile(Temp("Stud wall braced.axs"), No); if (!Solve()) return; Results(wind, EResultComponent.rc_d_eX, EDisplayMode.dmDiagramFilled, true); rig.View(EView.vPerspective, EDisplay.dWireframe); Clean(); rig.Shot("sway", "Wind=10 kN");
    }

    /// <summary>More fasteners, or a smaller own force, until the joint of the picture is strong enough.</summary>
    private static void Fit(Form x)
    {
        Func<bool> ok = () => { Wait(); return !OutcomeOf(x).StartsWith("Too weak") && !OutcomeOf(x).StartsWith("Nothing"); }; if (ok()) return; foreach (string f in new[] { "rows", "cols", "rows2", "cols2", "v", "n" }) Console.Write(" " + f + "=" + F(x, f).Text); Console.WriteLine();
        if (F(x, "declared").Visible && F(x, "declared").Text == "") F(x, "declared").Text = "15"; if (ok()) return;
        foreach (string c in new[] { "2", "3" }) foreach (string r in new[] { "3", "4", "5", "6" }) { if (F(x, "rows").Visible) F(x, "rows").Text = r; if (F(x, "cols").Visible) F(x, "cols").Text = c; if (F(x, "rows2").Visible) F(x, "rows2").Text = Convert.ToString(int.Parse(r) + 2); ((Button)F(x, "tight")).PerformClick(); if (ok()) { Console.WriteLine("      " + r + " x " + c); return; } }
        if (F(x, "v").Visible) foreach (string v in new[] { "5", "3", "2" }) { F(x, "v").Text = v; if (ok()) return; }
    }

    // ---- connection check: ridge, post base, examples --------------------------------------------------------------------------
    private static void ConnectionAngles()
    {
        IAxisVMModel m = rig.Model; int mat = m.Materials.AddFromCatalog(ENationalDesignCode.ndcEuroCode, "GL 24h"), post = m.CrossSections.AddRectangular("160x240", .16, .24, ECrossSectionProcess.cspOther), rafter = m.CrossSections.AddRectangular("160x280", .16, .28, ECrossSectionProcess.cspOther); int ridge = 0, foot = 0;
        int g = Case("Dead load", ELoadGroupType.lgtPermanent), w = Case("Snow", ELoadGroupType.lgtIncidental, 0.5, 0.2, 0); m.LoadCases.set_LoadDurationClass(w, ELoadDurationClass.ldcShort); Func<int, int, int, int> timber = (a, b, sec) => { RPoint3d e = new RPoint3d(); int id = rig.Line(a, b); m.Lines.Item[id].DefineAsTimberBeam(mat, 1, 0.6, sec, sec, ref e, ref e); return id; };
        foreach (double y in new[] { 0.0, 3.0, 6.0 })
        {
            int a0 = rig.Node(0, y, 0), a1 = rig.Node(0, y, 2.6), b0 = rig.Node(5, y, 0), b1 = rig.Node(5, y, 2.6), top = rig.Node(2.5, y, 2.6 + 2.5 * Math.Tan(Math.PI / 6)); foreach (int n in new[] { a0, b0 }) { RStiffnesses pin = new RStiffnesses { x = 1e10, y = 1e10, z = 1e10, xx = 1e10, yy = 0, zz = 1e10 }; RNonLinearity no = new RNonLinearity(); RResistances most = new RResistances(); m.NodalSupports.AddNodalGlobal(ref pin, ref no, ref most, n); } if (y == 0) { ridge = top; foot = a0; }
            timber(a0, a1, post); timber(b0, b1, post); int r1 = timber(a1, top, rafter), r2 = timber(b1, top, rafter); RReleases free = Hinge(); m.Lines.Item[r1].SetEndReleases(ref free); foreach (int r in new[] { r1, r2 }) { LineLoad(g, r, -.8); LineLoad(w, r, -1.2); }
        }
        m.SaveToFile(Temp("Timber frame with a ridge.axs"), No); if (!Solve()) return; rig.View(EView.vPerspective, EDisplay.dRendered); Clean(); rig.Shot("model"); m.SelectAll(No); m.Nodes.set_Selected(ridge, Yes); rig.Shot("select");
        rig.Run("ConnectionCheck", "ConnectionCheckFunction", x =>
        {
            x.Top = 0; Control kind = F(x, "kind"); Pick(kind, "Angled butt"); Console.WriteLine("      ridge: " + OutcomeOf(x)); rig.FormShot(x, "ridge", kind); At(x, "stand", F(x, "layout")); At(x, "upright", F(x, "plumb")); Rig.Check(OutcomeOf(x).StartsWith("Strong enough") && !OutcomeOf(x).Contains("open") && !OutcomeOf(x).Contains("too small"), "the ridge: " + OutcomeOf(x)); rig.FormShot(x, "ridge result"); ((Button)F(x, "Ok")).PerformClick();
        });
        m.SelectAll(No); m.Nodes.set_Selected(foot, Yes); rig.Shot("select foot");
        rig.Run("ConnectionCheck", "ConnectionCheckFunction", x =>
        {
            x.Top = 0; Control kind = F(x, "kind"); Pick(kind, "Post base"); rig.FormShot(x, "base", kind); At(x, "stands", F(x, "stands2")); F(x, "declaredSide").Text = "12"; Fit(x); At(x, "level", F(x, "declaredSide")); Console.WriteLine("      foot: " + OutcomeOf(x)); Rig.Check(OutcomeOf(x).StartsWith("Strong enough") && !OutcomeOf(x).Contains("open") && !OutcomeOf(x).Contains("too small"), "the foot: " + OutcomeOf(x)); rig.FormShot(x, "base result");
            CheckBox both = F(x, "outside") as CheckBox; if (both != null) { both.Checked = true; Fit(x); At(x, "both sides", both); } Paper(x, "file", 1); ((Button)F(x, "Ok")).PerformClick();
        });
        m.SelectAll(No);
        rig.Run("ConnectionCheck", "ConnectionCheckFunction", x =>
        {
            x.Top = 0; Pick(F(x, "kind"), "Steel plates, any"); rig.FormShot(x, "start", F(x, "start")); foreach (string k in new[] { "Beams on both sides", "Brace on a post", "Node of a truss", "Ridge, plates" }) { Pick(F(x, "start"), k); rig.FormShot(x, k); Console.WriteLine("      " + k + ": " + OutcomeOf(x)); }
            Pick(F(x, "kind"), "Angled butt"); Pick(F(x, "start"), "Knee"); rig.FormShot(x, "Knee"); ((Button)F(x, "Ok")).PerformClick();
        });
    }

    // ---- connection check: the other kinds -----------------------------------------------------------------------------------
    private static void ConnectionKinds()
    {
        IAxisVMModel m = rig.Model; int mat = m.Materials.AddFromCatalog(ENationalDesignCode.ndcEuroCode, "GL 24h"), main = m.CrossSections.AddRectangular("160x480", .16, .48, ECrossSectionProcess.cspOther), joist = m.CrossSections.AddRectangular("120x280", .12, .28, ECrossSectionProcess.cspOther), post = m.CrossSections.AddRectangular("160x160", .16, .16, ECrossSectionProcess.cspOther); int g = Case("Dead load", ELoadGroupType.lgtPermanent), q = Case("Live load", ELoadGroupType.lgtIncidental); m.LoadCases.set_LoadDurationClass(q, ELoadDurationClass.ldcMedium);
        Func<int, int, int, int> timber = (a, b, sec) => { RPoint3d x = new RPoint3d(); int id = rig.Line(a, b); m.Lines.Item[id].DefineAsTimberBeam(mat, 1, 0.6, sec, sec, ref x, ref x); return id; }; int[,] top = new int[2, 4]; List<int> small = new List<int>();
        for (int i = 0; i < 2; i++) { for (int k = 0; k < 4; k++) top[i, k] = rig.Node(i * 5, k * 1.6, 3); foreach (int k in new[] { 0, 3 }) { int foot = rig.Node(i * 5, k * 1.6, 0); rig.Fix(foot, true); timber(foot, top[i, k], post); } for (int k = 0; k < 3; k++) timber(top[i, k], top[i, k + 1], main); }
        for (int k = 1; k < 3; k++) { int l = timber(top[0, k], top[1, k], joist); small.Add(l); RReleases r = Hinge(); m.Lines.Item[l].SetStartReleases(ref r); m.Lines.Item[l].SetEndReleases(ref r); LineLoad(g, l, -.8); LineLoad(q, l, -1.6); }
        m.SaveToFile(Temp("Timber floor beams.axs"), No); if (!Solve()) return; rig.View(EView.vPerspective, EDisplay.dRendered); Clean(); rig.Shot("model"); m.SelectAll(No); m.Nodes.set_Selected(top[0, 1], Yes); rig.Shot("select");
        rig.Run("ConnectionCheck", "ConnectionCheckFunction", x =>
        {
            x.Top = 0; Control kind = F(x, "kind"); rig.FormShot(x, "open"); rig.FormShot(x, "kind", kind); Pick(kind, "Screws at an angle"); F(x, "sD").Text = "6"; F(x, "sCore").Text = "4"; F(x, "sHead").Text = "12"; F(x, "a2").Text = "30"; bool fits = false; foreach (string len in new[] { "340", "360", "380" }) { foreach (string beside in new[] { "2", "3" }) { F(x, "sL").Text = F(x, "sThread").Text = len; F(x, "cols").Text = beside; Wait(); fits = OutcomeOf(x).StartsWith("Strong enough") && !OutcomeOf(x).Contains("too small"); Console.WriteLine("      " + len + " mm, " + beside + ": " + OutcomeOf(x)); if (!fits) foreach (DataGridViewRow r in ((DataGridView)F(x, "distances")).Rows) if (Convert.ToString(r.Cells[4].Value) != "ok") Console.WriteLine("        " + string.Join(" | ", r.Cells.Cast<DataGridViewCell>().Select(c => c.Value))); if (fits) break; } if (fits) break; } At(x, "members", F(x, "first")); At(x, "forces", F(x, "source")); At(x, "screws", F(x, "pin")); Control tight = F(x, "tight"); At(x, "distances", tight); rig.FormShot(x, "result"); string first = OutcomeOf(x); Rig.Check(first.StartsWith("Strong enough"), "screws at an angle: " + first);
            foreach (string k in new[] { "Joist hanger", "Steel angles", "Steel plate in a slot", "Mortise", "Screws straight" }) { Pick(kind, k); Fit(x); rig.FormShot(x, k); Console.WriteLine("      " + k + ": " + OutcomeOf(x)); }
            Pick(kind, "Resting on it"); At(x, "Resting on it", F(x, "rest")); Pick(kind, "Screws at an angle"); Paper(x, "file", 1, 2); ((Button)F(x, "Ok")).PerformClick();
        });
        m.SelectAll(No); rig.App.Models.Item[1].SelectAll(No);
        rig.Run("ConnectionCheck", "ConnectionCheckFunction", x =>
        {
            x.Top = 0; Control kind = F(x, "kind"); foreach (string k in new[] { "Strut in a notch", "Crossing side by side", "Several members", "Two members along", "Splice, plate inside", "Splice, timber", "Hold-down" }) { Pick(kind, k); Fit(x); rig.FormShot(x, k); Console.WriteLine("      " + k + ": " + OutcomeOf(x)); } ((Button)F(x, "Ok")).PerformClick();
        });
    }
}
