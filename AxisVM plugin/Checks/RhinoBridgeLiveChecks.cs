// Live checks of the Rhino link where it used to go wrong (mode "bridge"): two files of the same name, points on one node,
// one-way surfaces of several panels, library values, loads changed on adopted elements, arc loads, supports on kept beams,
// hinges on two slabs, and objects AxisVM took only in part. Every case is a small model made here; all run in one AxisVM.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AxisVM;
using AxisVM_plugin.Core;

internal static partial class RhinoUpdateLiveChecks
{
    private static JsonValue Pt(string guid, double x, double y, double z, params string[] attrs)
    {
        JsonValue at = JsonValue.Obj().Set("Ax_Guid", JsonValue.Str(guid));
        for (int i = 0; i + 1 < attrs.Length; i += 2) at.Set(attrs[i], JsonValue.Str(attrs[i + 1]));
        return JsonValue.Obj().Set("guid", JsonValue.Str(guid)).Set("xyz", JsonValue.Xyz(x, y, z)).Set("attrs", at);
    }

    private static JsonValue Rect(string guid, double x, double y, double z, double lx, double ly, params string[] attrs)
    {
        JsonValue at = JsonValue.Obj().Set("Ax_Guid", JsonValue.Str(guid));
        for (int i = 0; i + 1 < attrs.Length; i += 2) at.Set(attrs[i], JsonValue.Str(attrs[i + 1]));
        return JsonValue.Obj().Set("guid", JsonValue.Str(guid)).Set("contour", JsonValue.Arr().Add(JsonValue.Xyz(x, y, z)).Add(JsonValue.Xyz(x + lx, y, z))
            .Add(JsonValue.Xyz(x + lx, y + ly, z)).Add(JsonValue.Xyz(x, y + ly, z))).Set("attrs", at);
    }

    private static JsonValue List(params JsonValue[] items) { JsonValue a = JsonValue.Arr(); foreach (JsonValue i in items) a.Add(i); return a; }

    /// <summary>A link file as Rhino's AxLink writes it, in metres.</summary>
    private static string LinkOf(string folder, string name, JsonValue points, JsonValue lines, JsonValue domains, JsonValue library = null)
    {
        string dir = Path.Combine(Path.GetTempPath(), "nextra-bridge", folder);
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, name);
        JsonValue rh = JsonValue.Obj().Set("schema", JsonValue.Num(2)).Set("source", JsonValue.Obj().Set("unitSystem", JsonValue.Str("Meters")).Set("tolerance", JsonValue.Num(0.001)))
            .Set("points", points).Set("lines", lines).Set("domains", domains).Set("sent", JsonValue.Str(LinkFile.Now()));
        if (library != null) rh.Set("library", library);
        File.WriteAllText(path, JsonValue.Obj().Set("link", JsonValue.Num(1)).Set(LinkFile.RhinoSection, rh).ToJson());
        return path;
    }

    /// <summary>Rhino changes something and sends; AxisVM loads only the changes.</summary>
    private static List<string> Edit(string path, Action<JsonValue> edit)
    {
        LinkFile.Update(path, root => { edit(root[LinkFile.RhinoSection]); root[LinkFile.RhinoSection].Set("sent", JsonValue.Str(LinkFile.Now())); });
        var notes = new List<string>();
        AddonLoad(path, notes);
        foreach (string n in notes) Console.WriteLine("      note: " + n);
        return notes;
    }

    private static JsonValue Item(JsonValue rh, string list, string guid) { return rh[list].ArrayValue.First(e => LinkFile.Get(e, "guid") == guid); }

    private static string[] Steel(params string[] more) { return new[] { "Ax_Type", "Beam", "Ax_Section", "IPE 300", "Ax_Material", "S 235" }.Concat(more).ToArray(); }

    private static double NodalFz()
    {
        double sum = 0;
        foreach (string text in LinkLoads.Read(model).Nodal.Values.SelectMany(x => x))
        {
            PointLoadSpec load;
            string err;
            if (AttributeParser.TryParseNodalLoad(text, new AxUnits { LengthToM = 1, LengthName = "m" }, out load, out err)) sum += load.F[2];
        }
        return sum;
    }

    private static int BridgeMain()
    {
        app = AxisVmDialogGuard.Launch();
        try
        {
            while (app.Loaded != ELongBoolean.lbTrue) System.Threading.Thread.Sleep(200);
            Case("same name", SameName);
            Case("one node", OneNode);
            Case("one-way strips", Strips);
            Case("library", LibraryValues);
            Case("adopted loads", AdoptedLoads);
            Case("arc load", ArcLoad);
            Case("support on a kept beam", KeptBeamSupport);
            Case("hinge on two slabs", HingeTwoSlabs);
            Case("incomplete", IncompleteObject);
            Case("mesh", CutByMesh);
            Console.WriteLine();
            Console.WriteLine(failures == 0 ? "All bridge checks passed." : failures + " bridge check(s) failed.");
            return failures == 0 ? 0 : 1;
        }
        finally { Quit(); }
    }

    private static void Case(string name, Action run)
    {
        Console.WriteLine("== " + name);
        try { model = AxisVmDialogGuard.FreshModel(app); run(); }
        catch (Exception ex) { Check(false, name + ": " + ex); }
    }

    private static void SameName()
    {
        string a = LinkOf("house", "Model.axlink.json", List(), List(Curve("a1", new[] { 0.0, 0, 3 }, new[] { 6.0, 0, 3 }, Steel())), List());
        string b = LinkOf("garage", "Model.axlink.json", List(), List(Curve("b1", new[] { 0.0, 20, 3 }, new[] { 6.0, 20, 3 }, Steel())), List());
        AddonLoad(a, new List<string>());
        Check(AxisModelBuilder.FindLinked(model, b).Total == 0, "same name: the other file is not offered the first one's elements");
        AddonLoad(b, new List<string>());
        Check(LineIdsOf("a1").Count == 1 && LineIdsOf("b1").Count == 1, "same name: loading the second keeps the first");
        AddonLoad(b, new List<string>(), false);
        Check(LineIdsOf("a1").Count == 1 && LineIdsOf("b1").Count == 1, "same name: rebuilding the second whole keeps the first");
        Edit(a, rh => Item(rh, "lines", "a1").Set("end", JsonValue.Xyz(7, 0, 3)));
        Check(LineIdsOf("a1").Count == 1 && LineIdsOf("b1").Count == 1 && lastPlan != null && lastPlan.Build.Count == 1, "same name: an update of the first touches only its own beam");
        SendResult r = RhinoLinkSender.Send(model, b);
        Check(r.Changed == 0 && r.Deleted == 0, "same name: a send for the second reports nothing changed (" + r.Changed + "/" + r.Deleted + ")");
        File.Delete(a);
        LinkOf("house", "Model.axlink.json", List(), List(Curve("a1", new[] { 0.0, 0, 3 }, new[] { 6.0, 0, 3 }, Steel())), List());
        AddonLoad(a, new List<string>());
        Check(LineIdsOf("a1").Count == 1 && LineIdsOf("b1").Count == 1, "same name: a link file made anew still finds its own elements");
    }

    private static void OneNode()
    {
        string p = LinkOf("node", "node.axlink.json", List(Pt("p1", 6, 0, 3, "Ax_NodalLoad", "LC=G; F=0,0,-10,0,0,0"), Pt("p2", 6, 0, 3, "Ax_NodalLoad", "LC=G; F=0,0,-5,0,0,0")),
            List(Curve("b", new[] { 0.0, 0, 3 }, new[] { 6.0, 0, 3 }, Steel())), List());
        AddonLoad(p, new List<string>());
        Check(Math.Abs(NodalFz() + 15) < 1e-6, "one node: both points' loads arrive (" + NodalFz() + ")");
        Edit(p, rh => Item(rh, "points", "p1")["attrs"].Set("Ax_NodalLoad", JsonValue.Str("LC=G; F=0,0,-20,0,0,0")));
        Check(Math.Abs(NodalFz() + 25) < 1e-6, "one node: changing one point's load keeps the other's (" + NodalFz() + ", want -25)");
    }

    private static void Strips()
    {
        string p = LinkOf("strips", "strips.axlink.json", List(),
            List(Curve("s1", new[] { 0.0, 0, 3 }, new[] { 6.0, 0, 3 }, Steel()), Curve("s2", new[] { 0.0, 4, 3 }, new[] { 6.0, 4, 3 }, Steel()),
                 Curve("far", new[] { 0.0, 30, 3 }, new[] { 6.0, 30, 3 }, Steel())),
            List(Rect("panel", 0, 0, 3, 6, 4, "Ax_FEType", "OneWayPanel", "Ax_EdgeSpacing", "0.05", "Ax_DistLoad", "LC=Q; q=0,0,-3")));
        AddonLoad(p, new List<string>());
        int n = model.LoadPanels.Count, loads = model.Loads.Count;
        Check(n > 1, "strips: the surface is " + n + " load panels");
        Edit(p, rh => Item(rh, "lines", "far")["attrs"].Set("Ax_Section", JsonValue.Str("IPE 330")));
        AddonLoad(p, new List<string>());
        Check(lastPlan.Build.Count == 0 && model.LoadPanels.Count == n, "strips: an unrelated change keeps all of them known (" + model.LoadPanels.Count + ")");
        Edit(p, rh => Item(rh, "domains", "panel")["attrs"].Set("Ax_DistLoad", JsonValue.Str("LC=Q; q=0,0,-4")));
        Check(model.LoadPanels.Count == n && model.Loads.Count == loads, "strips: a changed load rebuilds every panel once (" + model.LoadPanels.Count + " panels, " + model.Loads.Count + " loads, had " + n + " / " + loads + ")");
        Edit(p, rh => rh["domains"].ArrayValue.Clear());
        Check(model.LoadPanels.Count == 0 && LineIdsOf("s1").Count > 0, "strips: deleting the surface removes them all (" + model.LoadPanels.Count + " left)");
    }

    private static JsonValue Lib(double ex, double t)
    {
        return JsonValue.Obj()
            .Set("materials", List(JsonValue.Obj().Set("name", JsonValue.Str("MyWood")).Set("custom", JsonValue.Obj().Set("type", JsonValue.Str("other")).Set("ex", JsonValue.Num(ex)).Set("nu", JsonValue.Num(0.2)).Set("rho", JsonValue.Num(450)))))
            .Set("sections", List(JsonValue.Obj().Set("name", JsonValue.Str("MyPost")).Set("shape", JsonValue.Str("Rectangle")).Set("b", JsonValue.Num(100)).Set("h", JsonValue.Num(t))));
    }

    private static void LibraryValues()
    {
        string p = LinkOf("lib", "lib.axlink.json", List(), List(Curve("w", new[] { 0.0, 0, 3 }, new[] { 6.0, 0, 3 }, "Ax_Type", "Beam", "Ax_Section", "MyPost", "Ax_Material", "MyWood")), List(), Lib(11000000, 200));
        AddonLoad(p, new List<string>());
        Func<double> e = () => model.Materials.Item[model.Materials.IndexOf("MyWood")].ex;
        Func<double> h = () => model.CrossSections.Item[model.CrossSections.IndexOf("MyPost")].h;
        Check(Math.Abs(e() - 11000000) < 1 && Math.Abs(h() - 0.2) < 1e-9, "library: material and section arrive (" + e() + ", " + h() + ")");
        int sections = model.CrossSections.Count;
        Edit(p, rh => rh.Set("library", Lib(12500000, 240)));
        Check(lastPlan.Build.Count == 0 && Math.Abs(e() - 12500000) < 1, "library: a new E reaches AxisVM though no element changed (" + e() + ")");
        Check(Math.Abs(h() - 0.24) < 1e-9 && model.CrossSections.Count == sections, "library: the new section height too, in the same section (" + h() + ")");
        model.Materials.Item[model.Materials.IndexOf("MyWood")].ex = 13000000;
        AddonLoad(p, new List<string>());
        Check(Math.Abs(e() - 13000000) < 1, "library: a value edited in AxisVM is kept while Rhino's library is the same (" + e() + ")");
        AddonLoad(p, new List<string>(), false);
        Check(Math.Abs(e() - 12500000) < 1, "library: updating everything takes Rhino's value again (" + e() + ")");
    }

    private static int LoadCaseG() { int lc = model.LoadCases.Add("G", ELoadCaseType.lctStandard); return lc; }

    private static void AdoptedLoads()
    {
        string p = LinkOf("adopt", "adopt.axlink.json", List(), List(Curve("b", new[] { 0.0, 0, 3 }, new[] { 6.0, 0, 3 }, Steel())), List());
        AddonLoad(p, new List<string>());
        int lc = LoadCaseG(), node = model.Nodes.Add(20, 0, 0);
        RLoadNodalForce f = new RLoadNodalForce { LoadCaseId = lc, NodeId = node, Fz = -7 };
        Check(model.Loads.AddNodalForce(ref f) > 0, "adopted: a node with a load drawn in AxisVM");
        // Two load panels side by side: the edge between them belongs to both.
        int[] n = { model.Nodes.Add(20, 10, 0), model.Nodes.Add(24, 10, 0), model.Nodes.Add(24, 14, 0), model.Nodes.Add(20, 14, 0), model.Nodes.Add(28, 10, 0), model.Nodes.Add(28, 14, 0) };
        RLineGeomData g = new RLineGeomData();
        Func<int, int, int> line = (x, y) => model.Lines.Add(n[x], n[y], ELineGeomType.lgtStraightLine, ref g);
        int l1 = line(0, 1), l2 = line(1, 2), l3 = line(2, 3), l4 = line(3, 0), l5 = line(1, 4), l6 = line(4, 5), l7 = line(5, 2);
        Array c1 = IdArray(new List<int> { l1, l2, l3, l4 }), c2 = IdArray(new List<int> { l5, l6, l7, l2 });
        int p1 = model.LoadPanels.AddFromLineIDs(ref c1), p2 = model.LoadPanels.AddFromLineIDs(ref c2);
        Check(p1 > 0 && p2 > 0, "adopted: two load panels sharing an edge drawn in AxisVM (" + p1 + ", " + p2 + ")");

        SendResult r = RhinoLinkSender.Send(model, p);
        Func<string, List<JsonValue>> news = list => Section(p)[list].ArrayValue.Where(e => Changed(e) && e["new"].BoolValue).ToList();
        Check(news("points").Count == 1 && LinkFile.Get(news("points")[0]["attrs"], "Ax_NodalLoad").Contains("-7"), "adopted: the point goes to Rhino with its load");
        Check(news("domains").Count == 2 && news("domains").Select(e => LinkFile.Get(e, "guid")).Distinct().Count() == 2, "adopted: both panels go to Rhino, each with its own id (" + news("domains").Count + ")");
        r = RhinoLinkSender.Send(model, p);
        Check(news("domains").Select(e => LinkFile.Get(e, "guid")).Distinct().Count() == 2 && r.Adopted == 0, "adopted: a second send keeps the two ids apart");

        RhinoLoadsAxisVm(p, LinkFile.Now());   // Rhino has them now; AxisVM has not loaded Rhino's answer yet
        r = RhinoLinkSender.Send(model, p);
        Check(r.Changed == 0 && r.Deleted == 0, "adopted: nothing to send once Rhino has them (" + r.Changed + "/" + r.Deleted + ")");
        int load = Enumerable.Range(1, model.Loads.Count).First(i => model.Loads.get_LoadType(i) == ELoadType.ltNodalForce);
        model.Loads.Delete(load);
        node = Enumerable.Range(1, model.Nodes.Count).First(i => { double[] at = LinkState.NodeXyz(model, i); return Math.Abs(at[0] - 20) < 1e-6 && Math.Abs(at[1]) < 1e-6; });
        f = new RLoadNodalForce { LoadCaseId = lc, NodeId = node, Fz = -9 };
        model.Loads.AddNodalForce(ref f);
        RLoadPanelLinear q = new RLoadPanelLinear { LoadCaseId = lc, LoadPanelId = p1, DistributionType = EDistributionType.dtGlobal,
            LoadDistributionType = ELoadDistributionType.ldtConst, Component = EAxis.aZ, P1 = -2, P2 = -2, P3 = -2 };
        Check(model.Loads.AddLoadPanelLinear(ref q) > 0, "adopted: a load on the first panel, made in AxisVM");
        r = RhinoLinkSender.Send(model, p);
        List<JsonValue> pts = Section(p)["points"].ArrayValue.Where(Changed).ToList(), doms = Section(p)["domains"].ArrayValue.Where(Changed).ToList();
        Check(pts.Count == 1 && LinkFile.Get(pts[0]["attrs"], "Ax_NodalLoad").Contains("-9"), "adopted: only the node's load changed, and it is sent (" + pts.Count + ")");
        Check(doms.Count == 1 && LinkFile.Get(doms[0]["attrs"], "Ax_DistLoad").Contains("-2"), "adopted: only the panel's load changed, and it is sent for that panel alone (" + doms.Count + ")");
    }

    private static void ArcLoad()
    {
        string p = LinkOf("arc", "arc.axlink.json", List(), List(Curve("b", new[] { 0.0, 0, 3 }, new[] { 6.0, 0, 3 }, Steel())), List());
        AddonLoad(p, new List<string>());
        int lc = LoadCaseG();
        // Half a circle of radius 3 from (20,0) to (26,0): length 9.425, chord 6. The curve is imported, so its loads are read back.
        LinkFile.Update(p, root =>
        {
            JsonValue arc = Curve("arc", new[] { 20.0, 0, 3 }, new[] { 26.0, 0, 3 }, Steel()).Set("geom", JsonValue.Str("arc")).Set("arcMid", JsonValue.Xyz(23, 0, 6));
            root[LinkFile.RhinoSection]["lines"].Add(arc);
        });
        AddonLoad(p, new List<string>());
        List<int> lines = LineIdsOf("arc");
        Check(lines.Count == 1 && LinkState.IsArc(model, lines[0]) && Math.Abs(model.Lines.Item[lines[0]].Length - 3 * Math.PI) < 1e-6, "arc: arrives as one arc of its true length (" + (lines.Count == 1 ? model.Lines.Item[lines[0]].Length : 0) + ")");
        // Without its marks the arc is one drawn in AxisVM; a load goes to its middle.
        int own = lines[0];
        int[] ends = LinkState.LineNodes(model, own);
        foreach (string mark in new[] { LinkState.Link, LinkState.Guid, LinkState.State })
        {
            try { model.Lines.Attachments.Delete(mark, own); } catch { }
            foreach (int e in ends) try { model.Nodes.Attachments.Delete(mark, e); } catch { }
        }
        RLoadBeamConcentrated f = new RLoadBeamConcentrated { LoadCaseId = lc, LineId = own, SystemGLR = ESystem.sysGlobal, Position = 1.5 * Math.PI, Fgz = -4 };
        Check(model.Loads.AddBeamConcentrated(ref f) > 0, "arc: a load halfway along it");
        RhinoLinkSender.Send(model, p);
        JsonValue sent = Section(p)["lines"].ArrayValue.FirstOrDefault(e => Changed(e) && e["new"].BoolValue);
        string text = sent == null ? "" : string.Join(" | ", sent["attrs"].ObjectValue.Where(kv => AxKeys.BaseKey(kv.Key) == "Ax_PointLoad").Select(kv => kv.Value.AsString("")));
        Check(text.Contains("0.5") && !text.Contains("0.78"), "arc: it reaches Rhino at the middle of the curve (" + text + ")");
    }

    private static void KeptBeamSupport()
    {
        string p = LinkOf("overlay", "overlay.axlink.json", List(), List(Curve("beam", new[] { 0.0, 0, 3 }, new[] { 6.0, 0, 3 }, Steel()),
            Curve("ground", new[] { 0.0, 0, 3 }, new[] { 6.0, 0, 3 }, "Ax_Type", "Simple", "Ax_Support", "0,0,5000,0,0,0")), List());
        AddonLoad(p, new List<string>());
        Check(model.LineSupports.Count == 1, "overlay: a support curve on a beam gives the beam a foundation");
        Edit(p, rh => Item(rh, "lines", "ground")["attrs"].Set("Ax_Support", JsonValue.Str("0,0,8000,0,0,0")));
        Check(lastPlan != null && model.LineSupports.Count == 1, "overlay: changing the support keeps it on the beam (" + model.LineSupports.Count + ", " + lastPlan.Build.Count + " rebuilt)");
    }

    private static void Mesh(double size)
    {
        RDomainMeshParameters_V171 mesh = new RDomainMeshParameters_V171 { MeshSize = size, MeshType = EMeshType.mtAdaptive, MeshGeometryType = EMeshGeometryType.mgtMixedQuadTriangle, QuadMeshQuality = 6 };
        model.SelectAll(ELongBoolean.lbFalse);
        for (int i = 1; i <= model.Domains.Count; i++) model.Domains.set_Selected(i, ELongBoolean.lbTrue);
        Array a, b, c;
        model.Domains.GenerateMeshOnSelectedDomains_V171(ref mesh, out a, out b, out c);
        model.SelectAll(ELongBoolean.lbFalse);
    }

    /// <summary>A mesh cuts the lines on a slab into new ones without marks: they are still the Rhino objects they were.</summary>
    private static void CutByMesh()
    {
        string p = LinkOf("mesh", "mesh.axlink.json", List(),
            List(Curve("e1", new[] { 0.0, 0, 3 }, new[] { 6.0, 0, 3 }, Steel()), Curve("e2", new[] { 6.0, 0, 3 }, new[] { 6.0, 4, 3 }, Steel("Ax_Support", "0,0,5000,0,0,0")),
                 Curve("in", new[] { 3.0, 0, 3 }, new[] { 3.0, 4, 3 }, Steel()), Curve("far", new[] { 0.0, 30, 3 }, new[] { 6.0, 30, 3 }, Steel()),
                 Curve("arc", new[] { 20.0, 0, 3 }, new[] { 26.0, 0, 3 }, Steel()).Set("geom", JsonValue.Str("arc")).Set("arcMid", JsonValue.Xyz(23, 0, 6))),
            List(Rect("slab", 0, 0, 3, 6, 4, "Ax_FEType", "Shell", "Ax_Thickness", "0.2", "Ax_Material", "C25/30")));
        AddonLoad(p, new List<string>());
        string text = File.ReadAllText(p);
        int all = model.Lines.Count;
        Action<string> same = when =>
        {
            AddonLoad(p, new List<string>());
            Check(lastPlan != null && lastPlan.Build.Count == 0 && lastPlan.Deleted == 0, "mesh, " + when + ": an update has nothing to do (" + (lastPlan == null ? "whole" : lastPlan.Summary()) + ")");
            SendResult r = RhinoLinkSender.Send(model, p);
            Check(r.Changed == 0 && r.Adopted == 0 && r.Deleted == 0, "mesh, " + when + ": a send has nothing to say (" + r.Changed + " changed, " + r.Adopted + " new, " + r.Deleted + " deleted: " +
                string.Join(", ", Section(p)["lines"].ArrayValue.Concat(Section(p)["domains"].ArrayValue).Where(Changed).Select(e => LinkFile.Get(e, "guid") + " " + e["attrs"].ToJson().Replace("\n", ""))) + ")");
        };
        same("before it");
        Mesh(0.5);
        Check(model.Lines.Count > all + 50, "mesh: the slab is meshed (" + model.Lines.Count + " lines)");
        same("made"); Check(LineIdsOf("e1").Count == 12 && LineIdsOf("in").Count == 8 && LineIdsOf("far").Count == 1, "mesh: all pieces know their curve (" + LineIdsOf("e1").Count + ", " + LineIdsOf("in").Count + ")");
        Mesh(0.8); same("made again with another size");
        model.Domains.DeleteAllMeshes(); same("deleted");
        Console.WriteLine("      lines now " + model.Lines.Count + ", at first " + all);
        Mesh(0.5); same("made a third time");

        // Saved and opened again.
        string axs = Path.Combine(Path.GetDirectoryName(p), "mesh.axs");
        model.SaveToFile(axs, ELongBoolean.lbTrue); model.LoadFromFile(axs); same("saved and opened");

        // An arc cut at its middle.
        int arc = LineIdsOf("arc")[0], a1, a2, mid = model.Nodes.Add(23, 0, 6);
        model.Lines.Item[arc].SplitByNode(mid, out a1, out a2);
        Console.WriteLine("      after the cut the arc's marks are on " + LineIdsOf("arc").Count + " line(s)");
        same("arc cut in two"); Check(LineIdsOf("arc").Count == 2, "mesh: both halves of the arc know their curve (" + LineIdsOf("arc").Count + ")");

        // Real changes are still seen, on pieces as on whole lines.
        foreach (int l in LineIdsOf("e1")) SetLineAttr(l, x => { x.StartCrossSectionIndex = x.EndCrossSectionIndex = model.Lines.Count > 0 ? AddSection("IPE 400") : 0; return x; });
        RhinoLinkSender.Send(model, p);
        List<JsonValue> changed = Section(p)["lines"].ArrayValue.Where(Changed).ToList();
        Check(changed.Count == 1 && LinkFile.Get(changed[0], "guid") == "e1" && LinkFile.Get(changed[0]["attrs"], "Ax_Section").Contains("400"), "mesh: a section changed on all pieces is sent, and only that (" + string.Join(", ", changed.Select(e => LinkFile.Get(e, "guid"))) + ")");
        Mesh(0.8);
        RhinoLinkSender.Send(model, p);
        changed = Section(p)["lines"].ArrayValue.Where(Changed).ToList();
        Check(changed.Count == 1 && LinkFile.Get(changed[0], "guid") == "e1", "mesh: it is still sent after another mesh (" + string.Join(", ", changed.Select(e => LinkFile.Get(e, "guid"))) + ")");

        // Rhino moves the inner beam: the meshed slab and the beam are rebuilt once, nothing is left behind.
        File.WriteAllText(p, text); AddonLoad(p, new List<string>(), false);
        int lines = model.Lines.Count; Mesh(0.5);
        Edit(p, rh => { Item(rh, "lines", "in").Set("start", JsonValue.Xyz(4, 0, 3)); Item(rh, "lines", "in").Set("end", JsonValue.Xyz(4, 4, 3)); });
        model.Domains.DeleteAllMeshes();
        Check(LinesOf("in").All(l => Math.Abs(l[0][0] - 4) < 1e-6 && Math.Abs(l[1][0] - 4) < 1e-6) && LinesOf("in").Count > 0 && model.Lines.Count - LineIdsOf("e2").Count + 1 <= lines + 1, "mesh: a beam moved in Rhino is moved here, with nothing left at its old place (" + model.Lines.Count + " lines, of which " + LineIdsOf("e2").Count + " pieces of the edge beam that stayed; had " + lines + ")");
    }

    private static int AddSection(string name)
    {
        for (int i = 1; i <= model.CrossSections.Count; i++) if (model.CrossSections.Item[i].Name == name) return i;
        return model.CrossSections.AddFromCatalog(ECrossSectionShape.cssI, name);
    }

    private static void HingeTwoSlabs()
    {
        string p = LinkOf("hinge", "hinge.axlink.json", List(), List(),
            List(Rect("left", 0, 0, 0, 5, 4, "Ax_FEType", "Shell", "Ax_Thickness", "0.2", "Ax_Material", "C25/30"), Rect("right", 5, 0, 0, 5, 4, "Ax_FEType", "Shell", "Ax_Thickness", "0.2", "Ax_Material", "C25/30")));
        LinkFile.Update(p, root => root[LinkFile.RhinoSection]["lines"].Add(Curve("h", new[] { 5.0, 0, 0 }, new[] { 5.0, 4, 0 }, "Ax_Type", "EdgeHinge", "Ax_Stiffness", "1,1,1,0,0,0", "Ax_HingeDomains", "left")));
        AddonLoad(p, new List<string>());
        Check(model.EdgeConnections.Count == 1, "hinge: on the left slab only (" + model.EdgeConnections.Count + ")");
        int line = LineIdsOf("h")[0], right = Enumerable.Range(1, 2).First(i => LinkState.Guids(model.Domains.Attachments, i).Contains("right"));
        var sp = new SpringParamResolver(model, new List<string>());
        REdgeConnectionRec_V172 rec = new REdgeConnectionRec_V172 { LineId = line, DomainId = right,
            SpringParamIndexes = new RSpringParamIndexes { x = sp.LineTranslational(1e10), y = sp.LineTranslational(1e10), z = sp.LineTranslational(1e10) } };
        Check(model.EdgeConnections.Add_V172(ref rec) > 0, "hinge: AxisVM adds one on the right slab");
        RhinoLinkSender.Send(model, p);
        List<string> named = Section(p)["lines"].ArrayValue.Where(Changed).Select(e => LinkFile.Get(e["attrs"], "Ax_HingeDomains")).ToList();
        Check(named.Count > 0 && named.All(t => AttributeParser.SplitList(t).All(d => d == "left" || d == "right")), "hinge: every domain Rhino is told is a real one (" + string.Join(" | ", named) + ")");
        RhinoLoadsAxisVm(p, LinkFile.Now());
        AddonLoad(p, new List<string>(), false);
        Check(model.EdgeConnections.Count == 2, "hinge: rebuilt from Rhino, both slabs have their hinge (" + model.EdgeConnections.Count + ")");
    }

    private static void IncompleteObject()
    {
        // The point load lies outside the slab: AxisVM refuses it. Later Rhino's slab is the same but the load is still missing.
        string p = LinkOf("part", "part.axlink.json", List(), List(Curve("b", new[] { 0.0, 20, 3 }, new[] { 6.0, 20, 3 }, Steel())),
            List(Rect("slab", 0, 0, 0, 5, 4, "Ax_FEType", "Shell", "Ax_Thickness", "0.2", "Ax_Material", "C25/30", "Ax_PointLoad", "LC=Q; at=50,50,0; F=0,0,-1,0,0,0")));
        var notes = new List<string>();
        ImportStats s = AddonLoad(p, notes);
        foreach (string n in notes) Console.WriteLine("      note: " + n);
        Check(s.Incomplete.Contains("slab"), "incomplete: the refused load is remembered");
        AddonLoad(p, notes = new List<string>());
        Check(lastPlan.Build.Contains("slab") && !lastPlan.Build.Contains("b"), "incomplete: the next load tries that object again, and only that one");
        Edit(p, rh => Item(rh, "domains", "slab")["attrs"].Set("Ax_PointLoad", JsonValue.Str("LC=Q; at=2,2,0; F=0,0,-1,0,0,0")));
        AddonLoad(p, new List<string>());
        Check(lastPlan.Build.Count == 0 && model.Loads.Count == 1, "incomplete: once corrected it is complete and stays alone (" + model.Loads.Count + " load)");
    }
}
