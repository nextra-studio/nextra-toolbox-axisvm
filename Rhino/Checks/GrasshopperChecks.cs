// Live checks of the Grasshopper components, inside a Rhino of their own (scripts\Check-Grasshopper.ps1). Phase "send" builds a
// small model on a canvas and writes the link file; AxisVM loads and calculates it (AxisVM plugin\Checks\GrasshopperRoundTrip.cs);
// phase "results" builds the same canvas and reads the results back for its own elements. C# 5, compiled with csc.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AxisGrasshopper;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Data;
using Grasshopper.Kernel.Parameters;
using Grasshopper.Kernel.Special;
using Grasshopper.Kernel.Types;
using Rhino;
using Rhino.Geometry;

public static partial class GrasshopperChecks
{
    private static StreamWriter log; private static int failures, passed; private static GH_Document canvas; private static int next;
    private static void Check(bool ok, string name) { log.WriteLine((ok ? "PASS  " : "FAIL  ") + name); if (ok) passed++; else failures++; }

    public static void Run(string folder, string phase)
    {
        log = new StreamWriter(Path.Combine(folder, "gh-" + phase + ".log")) { AutoFlush = true };
        try { RhinoApp.GetPlugInObject("Grasshopper"); RhinoDoc.ActiveDoc.AdjustModelUnitSystem(UnitSystem.Millimeters, false); Register(); if (phase == "reference") Reference(folder); else if (phase == "example") Example(folder); else if (phase == "look") Look(folder); else if (phase == "film") Film(folder); else if (phase == "send") Send(folder); else Results(folder); }
        catch (Exception ex) { Check(false, ex.ToString()); }
        log.WriteLine("RESULT passed " + passed + " failed " + failures); log.Close(); RhinoDoc.ActiveDoc.Modified = false; File.WriteAllText(Path.Combine(folder, "rhino.done"), failures.ToString());
    }

    /// <summary>The components under test, in the place of installed ones; without this Rhino asks what to do with them when a file is read, or makes the installed ones.</summary>
    private static void Register()
    {
        foreach (Type t in typeof(AxComponent).Assembly.GetTypes().Where(x => !x.IsAbstract && typeof(AxComponent).IsAssignableFrom(x)))
        {
            AxComponent c = (AxComponent)Activator.CreateInstance(t); if (Grasshopper.Instances.ComponentServer.EmitObjectProxy(c.ComponentGuid) != null) Grasshopper.Instances.ComponentServer.RemoveCachedObject(c.ComponentGuid);
            var how = typeof(IGH_ObjectProxy).Assembly.GetType("Grasshopper.Kernel.GH_CompiledObjectProxy").GetConstructors(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic).First(x => x.GetParameters().Length == 2);
            Grasshopper.Instances.ComponentServer.AddProxy((IGH_ObjectProxy)how.Invoke(new object[] { c, new AxisGrasshopperInfo() }));
        }
    }

    // ---- the reference for assistants, from the components themselves (scripts\Check-Grasshopper.ps1 -Only reference)
    private static string Port(IGH_Param p, bool input)
    {
        string kind = p.TypeName, access = p.Access == GH_ParamAccess.list ? " list" : p.Access == GH_ParamAccess.tree ? " tree" : "";
        return "- `" + p.NickName + "` " + p.Name + " (" + kind + access + (input && p.Optional ? ", optional" : "") + "): " + p.Description;
    }
    private static void Reference(string folder)
    {
        System.Text.StringBuilder s = new System.Text.StringBuilder("# Grasshopper components (tab Nextra.AxisVM)\n\nMade from the components themselves; do not edit. In front of each input and output: its short name on the canvas.\n");
        foreach (var g in typeof(AxComponent).Assembly.GetTypes().Where(t => !t.IsAbstract && typeof(AxComponent).IsAssignableFrom(t)).Select(t => (AxComponent)Activator.CreateInstance(t)).GroupBy(c => c.SubCategory).OrderBy(g => g.Key))
        {
            s.Append("\n## " + g.Key + "\n");
            foreach (AxComponent c in g.OrderBy(x => x.Name))
                s.Append("\n### " + c.Name + "\n\n" + c.Description + "\n\nIn:\n" + string.Join("\n", c.Params.Input.Select(p => Port(p, true))) + "\n\nOut:\n" + string.Join("\n", c.Params.Output.Select(p => Port(p, false))) + "\n");
            Check(g.All(c => c.Description.Length > 0 && c.Params.Input.Concat(c.Params.Output).All(p => p.Description.Length > 0)), g.Key + ": everything is described");
        }
        File.WriteAllText(Path.Combine(folder, "grasshopper.md"), s.ToString(), new System.Text.UTF8Encoding(false));
    }

    // ---- the example that comes with the toolbox, and its picture (scripts\\Check-Grasshopper.ps1 -Only example)
    private static T At<T>(T o, float x, float y) where T : IGH_DocumentObject
    {
        if (o.Attributes == null) o.CreateAttributes();
        o.NewInstanceGuid(new Guid(++next, 8, 8, 1, 2, 3, 4, 5, 6, 7, 8)); o.Attributes.Pivot = new System.Drawing.PointF(x, y); canvas.AddObject(o, false); o.Attributes.ExpireLayout(); return o;
    }
    private static GH_Panel Panel(string text, float x, float y, float w, float h)
    {
        GH_Panel p = new GH_Panel(); p.CreateAttributes(); p.UserText = text; p.Properties.Multiline = false; p.Properties.DrawIndices = p.Properties.DrawPaths = false; p.Properties.Colour = System.Drawing.Color.FromArgb(255, 250, 240, 200);
        At(p, x, y); p.Attributes.Bounds = new System.Drawing.RectangleF(x, y, w, h); p.Attributes.Pivot = new System.Drawing.PointF(x, y); return p;
    }
    private static void Wire(GH_Component c, int input, params IGH_Param[] from) { foreach (IGH_Param p in from) c.Params.Input[input].AddSource(p); }
    private static float To(IGH_DocumentObject o, float left, float top)
    {
        o.Attributes.ExpireLayout(); o.Attributes.PerformLayout(); System.Drawing.RectangleF b = o.Attributes.Bounds; System.Drawing.PointF p = o.Attributes.Pivot;
        o.Attributes.Pivot = new System.Drawing.PointF(p.X + left - b.X, p.Y + top - b.Y); o.Attributes.ExpireLayout(); o.Attributes.PerformLayout(); return o.Attributes.Bounds.Bottom;
    }
    private static float Row(GH_Component c, int input) { System.Drawing.RectangleF b = c.Params.Input[input].Attributes.Bounds; return b.Y + b.Height / 2; }
    private static void Group(string name, System.Drawing.Color colour, params IGH_DocumentObject[] members) { GH_Group g = new GH_Group(); g.CreateAttributes(); g.NickName = name; g.Colour = colour; g.Border = GH_GroupBorder.Box; canvas.AddObject(g, false); foreach (IGH_DocumentObject o in members) g.AddObject(o.InstanceGuid); }

    private static void Draw(string folder, string name)
    {
        var view = new Grasshopper.GUI.Canvas.GH_Canvas { Size = new System.Drawing.Size(1700, 1000), Document = canvas }; foreach (IGH_DocumentObject o in canvas.Objects) { o.Attributes.ExpireLayout(); o.Attributes.PerformLayout(); }
        System.Drawing.RectangleF all = canvas.Objects.Select(o => o.Attributes.Bounds).Aggregate(System.Drawing.RectangleF.Union); all.Inflate(30, 45);
        var how = new Grasshopper.GUI.Canvas.GH_Canvas.GH_ImageSettings { Folder = folder, FileName = name, Extension = "png", Zoom = 2f, BackColour = System.Drawing.Color.White }; System.Drawing.Size size;
        List<string> tiles = view.GenerateHiResImage(System.Drawing.Rectangle.Round(all), how, out size); File.WriteAllText(Path.Combine(folder, name + ".txt"), size.Width + " " + size.Height + "\n" + string.Join("\n", tiles)); Check(tiles.Count > 0, "drawn in " + tiles.Count + " tiles, " + size);
    }

    /// <summary>Every component as it comes, and under it with its options open (scripts\\Check-Grasshopper.ps1 -Only look).</summary>
    private static void Look(string folder)
    {
        canvas = new GH_Document(); next = 0; float x = 0, top = 0, low = 0; int n = 0;
        foreach (Type t in typeof(AxComponent).Assembly.GetTypes().Where(k => !k.IsAbstract && typeof(AxComponent).IsAssignableFrom(k)).OrderBy(k => ((AxComponent)Activator.CreateInstance(k)).SubCategory))
        {
            if (n++ % 9 == 0) { x = 0; top = low + 40; } AxComponent c = At((AxComponent)Activator.CreateInstance(t), 0, 0); float b = To(c, x, top), wide = c.Attributes.Bounds.Width; low = Math.Max(low, b);
            if (!((AxAttributes)c.Attributes).OptionsBar.IsEmpty) { AxComponent o = At((AxComponent)Activator.CreateInstance(t), 0, 0); o.Open = true; low = Math.Max(low, To(o, x, b + 30)); wide = Math.Max(wide, o.Attributes.Bounds.Width); }
            x += wide + 40;
        }
        Draw(folder, "gh-look");
        // the open lists, as they come under the mouse
        using (System.Windows.Forms.Form f = new System.Windows.Forms.Form { Size = new System.Drawing.Size(900, 700), StartPosition = System.Windows.Forms.FormStartPosition.Manual, Location = new System.Drawing.Point(20, 20), ShowInTaskbar = false })
        {
            var view = new Grasshopper.GUI.Canvas.GH_Canvas { Dock = System.Windows.Forms.DockStyle.Fill, Document = canvas }; f.Controls.Add(view); f.Show(); view.Viewport.Zoom = 1.5f; view.Viewport.MidPoint = new System.Drawing.PointF(260, 200); view.Refresh(); System.Windows.Forms.Application.DoEvents(); int k = 0;
            foreach (var pair in new[] { new { C = "Member", L = "Type" }, new { C = "Member", L = "Material" }, new { C = "Node", L = "Support" } })
            {
                AxComponent c = canvas.Objects.OfType<AxComponent>().First(o => o.Name == pair.C); var m = ((AxAttributes)c.Attributes).OpenList(view, pair.L); System.Windows.Forms.Application.DoEvents(); System.Windows.Forms.ToolStripMenuItem one = m.Items.OfType<System.Windows.Forms.ToolStripMenuItem>().Skip(1).First(); one.Select(); if (one.HasDropDownItems) one.ShowDropDown(); System.Windows.Forms.Application.DoEvents(); System.Threading.Thread.Sleep(250); System.Windows.Forms.Application.DoEvents();
                Check(m.Visible && m.Items.Count > 3, pair.C + ", " + pair.L + " opens with " + m.Items.Count + " lines");
                using (var shot = new System.Drawing.Bitmap(m.Width + (one.HasDropDownItems ? one.DropDown.Width : 0) + 10, Math.Max(m.Height, 500))) { using (var g = System.Drawing.Graphics.FromImage(shot)) g.Clear(System.Drawing.Color.Gainsboro); m.DrawToBitmap(shot, new System.Drawing.Rectangle(0, 0, m.Width, m.Height)); if (one.HasDropDownItems) one.DropDown.DrawToBitmap(shot, new System.Drawing.Rectangle(m.Width + 4, 20, one.DropDown.Width, one.DropDown.Height)); shot.Save(Path.Combine(folder, "list" + k++ + ".png")); }
                m.Close(); System.Windows.Forms.Application.DoEvents();
            }
            view.Document = null;
        }
    }
    private static void Example(string folder)
    {
        canvas = new GH_Document(); next = 0; System.Drawing.Color blue = System.Drawing.Color.FromArgb(70, 110, 160, 230), green = System.Drawing.Color.FromArgb(70, 120, 200, 140), red = System.Drawing.Color.FromArgb(70, 235, 150, 120), grey = System.Drawing.Color.FromArgb(70, 160, 170, 185);
        Func<double, double, double, Point3d> P = (x, y, z) => new Point3d(x, y, z);
        Param_Curve columns = At(new Param_Curve { NickName = "Columns" }, 30, 10), beamLines = At(new Param_Curve { NickName = "Beams" }, 30, 270); Param_Surface floor = At(new Param_Surface { NickName = "Floor" }, 30, 505); Param_Point feet = At(new Param_Point { NickName = "Column feet" }, 30, 715);
        foreach (double x in new double[] { 0, 6000 }) foreach (double y in new double[] { 0, 5000 }) { columns.PersistentData.Append(new GH_Curve(new LineCurve(P(x, y, 0), P(x, y, 3000)))); feet.PersistentData.Append(new GH_Point(P(x, y, 0))); }
        beamLines.PersistentData.Append(new GH_Curve(new LineCurve(P(0, 0, 3000), P(6000, 0, 3000)))); beamLines.PersistentData.Append(new GH_Curve(new LineCurve(P(0, 5000, 3000), P(6000, 5000, 3000))));
        beamLines.PersistentData.Append(new GH_Curve(new LineCurve(P(0, 0, 3000), P(0, 5000, 3000)))); beamLines.PersistentData.Append(new GH_Curve(new LineCurve(P(6000, 0, 3000), P(6000, 5000, 3000))));
        floor.PersistentData.Append(new GH_Surface(Brep.CreateFromCornerPoints(P(0, 0, 3000), P(6000, 0, 3000), P(6000, 5000, 3000), P(0, 5000, 3000), 0.01)));
        GH_Panel note = Panel("Example: a floor on four columns, in a Rhino file in millimetres.\r\nRight-click Columns, Beams, Floor or Column feet to use your own geometry.\r\nClick a white box to choose something else.", -80, 790, 520, 62);

        MaterialComponent steel = At(new MaterialComponent { NickName = "Steel" }, 260, 170); GH_NumberSlider thick = new GH_NumberSlider(); thick.CreateAttributes(); thick.NickName = "Thickness"; thick.Slider.Minimum = 100; thick.Slider.Maximum = 400; thick.Slider.DecimalPlaces = 0; thick.SetSliderValue(200); At(thick, 170, 540);
        GH_Panel q = Panel("3", 200, 890, 90, 24), g = Panel("1.5", 200, 1030, 90, 24); q.NickName = "kN/m² down"; g.NickName = "kN/m² down";
        DistributedLoadComponent lLive = At(new DistributedLoadComponent { NickName = "Live" }, 480, 900), lDead = At(new DistributedLoadComponent { NickName = "Finishes" }, 480, 1070); Wire(lLive, 1, q); Wire(lDead, 1, g); lLive.Choose("Load case", "Live"); lDead.Choose("Load case", "Finishes");

        MemberComponent cols = At(new MemberComponent { NickName = "Columns" }, 560, 90), bs = At(new MemberComponent { NickName = "Beams" }, 560, 350); SurfaceComponent sl = At(new SurfaceComponent { NickName = "Floor" }, 560, 580); NodeComponent no = At(new NodeComponent { NickName = "Supports" }, 560, 745);
        Wire(cols, 0, columns); Wire(cols, 2, Out(steel, 0)); cols.Choose("Section", "HEA 200"); Wire(bs, 0, beamLines); Wire(bs, 2, Out(steel, 0)); bs.Choose("Type", "Rib"); bs.Choose("Section", "IPE 300"); Wire(sl, 0, floor); sl.Choose("Material", "C30/37"); Wire(sl, 3, thick); Wire(sl, 4, Out(lLive, 0), Out(lDead, 0)); Wire(no, 0, feet); no.Choose("Support", "Pinned");
        GH_Panel uls = Panel("ULS 1", 640, 960, 90, 24), cases = Panel("Live\r\nFinishes", 640, 992, 90, 40), factors = Panel("1.5\r\n1.35", 640, 1040, 90, 40); cases.Properties.Multiline = factors.Properties.Multiline = false;
        CombinationComponent co = At(new CombinationComponent(), 870, 1000); Wire(co, 0, uls); Wire(co, 2, cases); Wire(co, 3, factors); co.Choose("Type", "ULS");

        ModelComponent mo = At(new ModelComponent(), 870, 420); Wire(mo, 0, Out(cols, 0), Out(bs, 0), Out(sl, 0), Out(no, 0)); Wire(mo, 2, Out(co, 0)); GH_Panel report = Panel("", 940, 520, 220, 150); report.AddSource(Out(mo, 1));
        GH_ButtonObject go = new GH_ButtonObject(); go.CreateAttributes(); go.NickName = "Send"; At(go, 900, 320); SendComponent se = At(new SendComponent(), 1070, 400); Wire(se, 0, Out(mo, 0)); Wire(se, 2, go);
        ResultsComponent re = At(new ResultsComponent(), 1330, 290); Wire(re, 0, Out(se, 0)); Wire(re, 4, Out(bs, 0)); re.Choose("Result", "Member forces"); re.Choose("Case", "ULS 1"); re.Choose("Value", "My");
        GH_Panel values = Panel("", 1500, 210, 200, 190); values.AddSource(Out(re, 0));
        // left to right, laid out by the real sizes of the components, so that nothing lies on another
        float down = To(cols, 470, 0) + 24; down = To(bs, 470, down) + 24; down = To(no, 470, down) + 24; To(sl, 470, down);
        To(columns, 0, Row(cols, 0) - 10); To(beamLines, 0, Row(bs, 0) - 10); To(feet, 0, Row(no, 0) - 10); To(floor, 0, Row(sl, 0) - 10); To(steel, 170, Row(cols, 2) + 60); To(thick, 170, Row(sl, 3) - 10);
        float l = To(lLive, 170, Row(sl, 3) + 75) + 20; To(lDead, 170, l); To(q, 0, Row(lLive, 1) - 26); To(g, 0, Row(lDead, 1) - 26); To(note, 0, -170);
        To(co, 780, Row(sl, 0) + 90); To(uls, 650, Row(co, 0) - 42); To(cases, 650, Row(co, 0) - 6); To(factors, 650, Row(co, 0) + 46);
        To(mo, 830, 170); To(se, 1020, 170); To(go, 880, 90); To(report, 1020, 300); To(re, 1330, 60); To(values, 1540, 60);
        Group("1  Geometry, material, thickness", grey, columns, beamLines, floor, feet, steel, thick); Group("2  Loads", red, q, g, lLive, lDead); Group("3  Elements: choose on the component", blue, cols, bs, sl, no); Group("4  Combination", red, uls, cases, factors, co); Group("5  Model and send", green, mo, report, go, se); Group("6  Results from AxisVM", grey, re, values);
        IGH_DocumentObject[] parts = canvas.Objects.Where(o => !(o is GH_Group)).ToArray(); for (int i = 0; i < parts.Length; i++) for (int j = 0; j < i; j++) if (parts[i].Attributes.Bounds.IntersectsWith(parts[j].Attributes.Bounds)) Check(false, parts[i].NickName + " lies on " + parts[j].NickName);
        string file = Path.Combine(folder, "Toolbox-example.gh"); canvas.FilePath = file; canvas.Enabled = true; canvas.NewSolution(true);
        foreach (GH_Component x in canvas.Objects.OfType<GH_Component>()) foreach (string m in Said(x, GH_RuntimeMessageLevel.Error).Concat(Said(x, GH_RuntimeMessageLevel.Warning))) log.WriteLine("      " + x.Name + ": " + m);
        foreach (GH_Component x in new GH_Component[] { cols, bs, sl, no, lLive, lDead, co, mo, se }) Check(x.RuntimeMessageLevel == GH_RuntimeMessageLevel.Blank || x.RuntimeMessageLevel == GH_RuntimeMessageLevel.Remark, x.NickName + " has no error or warning");
        string link = Path.Combine(folder, "Toolbox-example.axlink.json"); bool first = !File.Exists(link);
        if (first) { Param_Boolean press = new Param_Boolean(); press.PersistentData.Append(new GH_Boolean(true)); press.CreateAttributes(); canvas.AddObject(press, false); se.Params.Input[2].RemoveAllSources(); Wire(se, 2, press); canvas.NewSolution(true); Check(File.Exists(link), "Send writes the link file beside the Grasshopper file"); se.Params.Input[2].RemoveAllSources(); Wire(se, 2, go); canvas.RemoveObject(press, false); canvas.NewSolution(true); }
        else { Check(re.RuntimeMessageLevel == GH_RuntimeMessageLevel.Blank || re.RuntimeMessageLevel == GH_RuntimeMessageLevel.Remark, "Results has no error or warning"); Check(re.Params.Output[0].VolatileData.PathCount == 4 && Data(re, 0).Count > 8, "the four beams get their moments: " + Data(re, 0).Count + " values"); }
        AxModel m2 = ((AxModelGoo)Data(mo, 0)[0]).Value; Check(m2.Result.PointCount == 4 && m2.Result.LineCount == 8 && m2.Result.DomainCount == 1, "the example holds 4 nodes, 8 members, 1 surface: " + m2);

        var io = new Grasshopper.Kernel.GH_DocumentIO(canvas); Check(io.SaveQuiet(file) && new FileInfo(file).Length > 2000, "saved");
        Draw(folder, "gh-example");
    }

    // ---- a canvas in code: fixed instance ids, so both phases make the same elements
    private static T Add<T>(T c, params object[] inputs) where T : GH_Component
    {
        c.CreateAttributes(); c.NewInstanceGuid(new Guid(++next, 7, 7, 1, 2, 3, 4, 5, 6, 7, 8)); canvas.AddObject(c, false);
        for (int i = 0; i < inputs.Length; i++) Put(c, i, inputs[i]);
        return c;
    }
    private static void Put(GH_Component c, int input, object v)
    {
        if (v == null) return; IGH_Param p = c.Params.Input[input];
        IEnumerable<IGH_Param> from = v as IEnumerable<IGH_Param>; if (v is IGH_Param) from = new[] { (IGH_Param)v }; if (from != null) { foreach (IGH_Param s in from) p.AddSource(s); return; }
        p.RemoveAllSources(); Param_GenericObject g = new Param_GenericObject(); g.CreateAttributes(); canvas.AddObject(g, false);
        System.Collections.IEnumerable many = v is string ? null : v as System.Collections.IEnumerable; if (many != null && !(v is GeometryBase)) foreach (object o in many) g.PersistentData.Append(Goo(o)); else g.PersistentData.Append(Goo(v));
        p.AddSource(g);
    }
    private static GH_ObjectWrapper Wrap(object o) { return new GH_ObjectWrapper(o); }
    private static IGH_Goo Goo(object o) { return GH_Convert.ToGoo(o) ?? Wrap(o); }
    private static IGH_Param Out(GH_Component c, int i) { return c.Params.Output[i]; }
    private static List<string> Said(GH_Component c, GH_RuntimeMessageLevel l) { return c.RuntimeMessages(l).ToList(); }
    private static List<IGH_Goo> Data(GH_Component c, int i) { return c.Params.Output[i].VolatileData.AllData(true).ToList(); }

    // ---- the drop-downs on the components
    private static AxElement Of(GH_Component c) { return ((AxElementGoo)Data(c, 0)[0]).Value; }
    private static void Menus()
    {
        var m = Add(new MemberComponent(), new LineCurve(Point3d.Origin, new Point3d(1000, 0, 0))); canvas.NewSolution(false); AxAttributes look = (AxAttributes)m.Attributes; look.ExpireLayout(); look.PerformLayout();
        Check(m.Rows().Select(r => r.Label).SequenceEqual(new[] { "Type", "Material", "Section", "Ends", "Line support" }), "Member has its drop-downs"); Check(look.Where("Ends").IsEmpty && look.Bounds.Width < 175, "the ends wait under Options, and the component is " + look.Bounds.Width + " wide"); m.Open = true; look.ExpireLayout(); look.PerformLayout(); Check(look.Bounds.Contains(look.Where("Ends")) && look.Where("Ends").Height > 10 && look.Where("Section").Height > 10, "they lie inside the component"); Check(look.Bounds.Contains(m.Params.Output[0].Attributes.Bounds), "the output lies inside it too");
        Check(m.Choose("Material", "C24") && m.Choose("Section", "Rectangle") | m.Choose("Section", "80x240") && m.Choose("Ends", "Pinned at the start"), "a choice for each"); canvas.NewSolution(false); AxElement e = Of(m);
        Check(e[AxisBridge.Attributes.AxKeys.Material] == "C24" && e[AxisBridge.Attributes.AxKeys.Section] == "80x240" && e[AxisBridge.Attributes.AxKeys.Release].StartsWith("start=1E10") && e.Sections[0].B == 80, "the choices reach the element: " + e);
        Check(m.Choose("Type", "Spring"), "Spring"); canvas.NewSolution(false); Check(m.Rows().Count() == 2, "a spring asks for no material, section or ends"); m.Choose("Type", "Beam");
        var stiff = Add(new SpringComponent()); var sp = Add(new MemberComponent(), new LineCurve(Point3d.Origin, new Point3d(1000, 0, 0)), "Spring"); Put(sp, 9, Out(stiff, 0)); canvas.NewSolution(false); Check(Of(sp)[AxisBridge.Attributes.AxKeys.Stiffness] == "1000,1000,1000,0,0,0", "Spring Stiffness reaches the spring: " + Of(sp)[AxisBridge.Attributes.AxKeys.Stiffness]);
        Put(m, 2, "S 235"); canvas.NewSolution(false); Check(m.Wired(m.Rows().First(r => r.Label == "Material")) && Of(m)[AxisBridge.Attributes.AxKeys.Material] == "S 235", "a wire wins from the drop-down"); m.Params.Input[2].RemoveAllSources(); m.Params.Input[2].ExpireSolution(false); canvas.NewSolution(false); Check(Of(m)[AxisBridge.Attributes.AxKeys.Material] == "C24", "without the wire the choice is back");
        var s = Add(new SupportComponent()); s.Choose("Preset", "Slides along X"); canvas.NewSolution(false); Check(Data(s, 0)[0].ToString() == "0,1E10,1E10,0,0,0" || Data(s, 0)[0].ToString() == "0,10000000000,10000000000,0,0,0", "Support by preset: " + Data(s, 0)[0]); s.Choose("Along Z", "5000"); canvas.NewSolution(false); Check(s.Shown(s.Rows().First()) == "your own" && Data(s, 0)[0].ToString().Contains(",5000,"), "and a stiffness of your own: " + Data(s, 0)[0]);
        var n = Add(new NodeComponent(), Point3d.Origin); foreach (string o in n.Rows().First().Options.Select(o => o.Text)) { n.Choose("Support", o); canvas.NewSolution(false); Check(Of(n)[AxisBridge.Attributes.AxKeys.Support].Length > 0 && n.RuntimeMessageLevel == GH_RuntimeMessageLevel.Blank, "Node, " + o + ": " + Of(n)[AxisBridge.Attributes.AxKeys.Support]); }
        foreach (object v in new object[] { 3.0, 3, "3", "-3", new Vector3d(0, 0, -3), "0,0,-3" }) { var l = Add(new DistributedLoadComponent(), "Live", v); canvas.NewSolution(false); Check(Data(l, 0).Count == 1 && ((AxLoadGoo)Data(l, 0)[0]).Value.Row.V[2] == -3, "a load of " + v + " (" + v.GetType().Name + ") goes down with 3"); }
        var surf = Add(new SurfaceComponent(), new PlaneSurface(Plane.WorldXY, new Interval(0, 1000), new Interval(0, 2000))); string oneWay = surf.Rows().First().Options.Select(o => o.Text).First(t => t.IndexOf("oneway", StringComparison.OrdinalIgnoreCase) >= 0 || t.IndexOf("one-way", StringComparison.OrdinalIgnoreCase) >= 0); surf.Choose("Type", oneWay); canvas.NewSolution(false); Check(surf.Rows().Select(r => r.Label).SequenceEqual(new[] { "Type", "Spans" }), "a one-way panel asks how it spans, not for a material: " + oneWay);
        foreach (AxComponent c in typeof(AxComponent).Assembly.GetTypes().Where(t => !t.IsAbstract && typeof(AxComponent).IsAssignableFrom(t)).Select(t => (AxComponent)Activator.CreateInstance(t)))
        {
            c.CreateAttributes(); canvas.AddObject(c, false); foreach (Pick p in c.Rows()) { if (p.Click != null) continue; Check(p.Options.Count > 0 && c.Menu(p).Items.Count > 0, c.Name + ", " + p.Label + ": " + p.Options.Count + " choices, now " + c.Shown(p)); }
        }
        System.Diagnostics.Stopwatch w = System.Diagnostics.Stopwatch.StartNew(); for (int i = 0; i < 1000; i++) foreach (Pick p in m.Rows()) m.Shown(p); Check(Lists.Reads == 1 && w.ElapsedMilliseconds < 200, "the catalogue is read once, and drawing 1000 members takes " + w.ElapsedMilliseconds + " ms"); w.Restart(); int many = Lists.Sections().Count(); Check(many > 100, many + " sections to choose from, " + w.ElapsedMilliseconds + " ms");
        var bytes = new GH_IO.Serialization.GH_Archive(); bytes.AppendObject(canvas, "Definition"); GH_Document again = new GH_Document(); Check(bytes.ExtractObject(again, "Definition"), "the canvas is read again"); MemberComponent same = again.Objects.OfType<MemberComponent>().First(x => x.InstanceGuid == m.InstanceGuid); Check(same.Own(3) == "80x240" && same.Own(2) == "C24", "the choices are saved with the file");
        GH_Document clean = canvas; canvas = new GH_Document(); var ex = Add(new ExampleComponent()); int put = ex.Place(), put2 = ex.Place(); Check(put > 15 && put == put2 && canvas.ObjectCount == 1 + 2 * put, "Start Here puts the example on the canvas, twice if you like: " + put + " parts"); canvas = clean;
    }

    private static MemberComponent beams; private static SurfaceComponent slab; private static ModelComponent model; private static NodeComponent nodes; private static GH_Component send;
    private static void Build(string file, bool go, double q)
    {
        canvas = new GH_Document(); next = 0;
        Point3d a = new Point3d(0, 0, 3000), b = new Point3d(6000, 0, 3000), c = new Point3d(0, 4000, 3000), d = new Point3d(6000, 4000, 3000);
        var line = Add(new DistributedLoadComponent(), "Imposed", new Vector3d(0, 0, q)); var area = Add(new DistributedLoadComponent(), "Imposed", new Vector3d(0, 0, -3)); var tip = Add(new PointLoadComponent(), "Wind", new Vector3d(2, 0, 0));
        var free = Add(new SupportComponent(), "free", "fix", "fix", "fix", "free", "fix"); var sec = Add(new SectionComponent(), "Rectangle", 300.0, 200.0);
        nodes = Add(new NodeComponent(), new List<object> { a, c, new Point3d(0, 10000, 3000) }, "pinned"); var roller = Add(new NodeComponent(), new List<object> { b, d }, Out(free, 0));
        beams = Add(new MemberComponent(), new List<object> { new LineCurve(a, b), new LineCurve(c, d) }, "beam", "S355", Out(sec, 0), "fix", Out(line, 0));
        Put(nodes, 3, "Ax_Parts=Supports"); var arc = Add(new MemberComponent(), new List<object> { new ArcCurve(new Arc(new Point3d(0, 10000, 3000), new Point3d(3000, 10000, 4500), new Point3d(6000, 10000, 3000))) }, "Beam", "S355", "IPE300", "pin"); var end = Add(new NodeComponent(), new Point3d(6000, 10000, 3000), "pinned", Out(tip, 0));
        Brep plate = Brep.CreateFromCornerPoints(new Point3d(20000, 0, 0), new Point3d(24000, 0, 0), new Point3d(24000, 4000, 0), new Point3d(20000, 4000, 0), 0.01);
        slab = Add(new SurfaceComponent(), plate, "Plate", "C30/37", 200.0, Out(area, 0), "20000");
        var combo = Add(new CombinationComponent(), "ULS 1", "ULS", new List<object> { "Imposed", "Wind" }, new List<object> { 1.5, 1.5 });
        model = Add(new ModelComponent(), new List<IGH_Param> { Out(nodes, 0), Out(roller, 0), Out(end, 0), Out(beams, 0), Out(arc, 0), Out(slab, 0) }, null, Out(combo, 0));
        send = Add(new SendComponent(), Out(model, 0), file, go);
        canvas.Enabled = true; canvas.NewSolution(true);
        foreach (GH_Component x in canvas.Objects.OfType<GH_Component>()) foreach (string m in Said(x, GH_RuntimeMessageLevel.Error).Concat(Said(x, GH_RuntimeMessageLevel.Warning))) log.WriteLine("      " + x.Name + ": " + m);
    }

    private static void Send(string folder)
    {
        string file = Path.Combine(folder, "Canvas.axlink.json"); if (File.Exists(file)) File.Delete(file);
        Build(file, true, -5);
        AxModel m = ((AxModelGoo)Data(model, 0)[0]).Value; log.WriteLine("      " + m);
        Check(m.Result.PointCount == 6 && m.Result.LineCount == 3 && m.Result.DomainCount == 1, "Model holds 6 nodes, 3 members, 1 surface");
        Check(m.Dto.Library.LoadCases.Select(x => x.Name).SequenceEqual(new[] { "Wind", "Imposed" }) || m.Dto.Library.LoadCases.Count == 2, "the load cases come from the loads: " + string.Join(", ", m.Dto.Library.LoadCases.Select(x => x.Name)));
        Check(m.Dto.Library.Sections.Count == 2 && m.Dto.Library.FindSection("200x300") != null, "the sections come from the members: " + string.Join(", ", m.Dto.Library.SectionNames()));
        Check(canvas.Objects.OfType<GH_Component>().All(x => x.RuntimeMessageLevel != GH_RuntimeMessageLevel.Error && x.RuntimeMessageLevel != GH_RuntimeMessageLevel.Warning), "no component complains");
        Check(File.Exists(file), "Send writes the link file"); string first = File.ReadAllText(file);
        List<string> ids = m.Elements.Select(e => e.Record.Id).ToList(); Check(ids.Distinct().Count() == 10, "every element has its own id");
        Build(file, true, -5); AxModel again = ((AxModelGoo)Data(model, 0)[0]).Value; Check(again.Elements.Select(e => e.Record.Id).SequenceEqual(ids), "the same canvas gives the same ids");
        Check(File.ReadAllText(file) == first && Data(send, 1)[0].ToString().StartsWith("Nothing changed"), "sending the same model again writes nothing");

        // two members with different sections of one name: no model; a load case name with "=" is the same everywhere
        Func<double, IGH_Param> beam = h => Out(Add(new SectionComponent(), "Rectangle", h, 200.0, null, "Beam"), 0); Func<double, IGH_Param> steel2 = h => Out(Add(new MemberComponent(), new LineCurve(new Point3d(0, h, 0), new Point3d(1000, h, 0)), "Beam", "S355", beam(h)), 0);
        var twoNames = Add(new ModelComponent(), new List<IGH_Param> { steel2(300), steel2(600) }); var wind = Add(new PointLoadComponent(), "Wind=East", new Vector3d(1, 0, 0)); var east = Add(new ModelComponent(), new List<IGH_Param> { Out(Add(new NodeComponent(), Point3d.Origin, "fixed", Out(wind, 0)), 0) }, null, Out(Add(new CombinationComponent(), "C", "ULS", new List<object> { "Wind=East" }, new List<object> { 1.5 }), 0)); canvas.NewSolution(true);
        Check(Said(twoNames, GH_RuntimeMessageLevel.Error).Any(s => s.Contains("Two different sections")) && Data(twoNames, 0).Count == 0, "two different sections of one name give no model: " + string.Join(" / ", Said(twoNames, GH_RuntimeMessageLevel.Error)));
        AxModel eastModel = ((AxModelGoo)Data(east, 0)[0]).Value; Check(eastModel.Dto.Library.LoadCases.Single().Name == "Wind East" && eastModel.Dto.Library.Combinations[0].Terms[0].Case == "Wind East" && eastModel.Elements[0].Record.Attrs.Values.Any(v => v.Contains("LC=Wind East")), "a load case name is written the same in loads, library and combinations");

        // one beam on its own two supports: said when they do not hold it
        Func<object, object, object, string> alone = (s1, s2, ends) => { var one = Add(new ModelComponent(), new List<IGH_Param> { Out(Add(new NodeComponent(), Point3d.Origin, s1), 0), Out(Add(new NodeComponent(), new Point3d(6000, 0, 0), s2), 0), Out(Add(new MemberComponent(), new LineCurve(Point3d.Origin, new Point3d(6000, 0, 0)), "Beam", "S355", "IPE300", ends), 0) }); canvas.NewSolution(false); return string.Join(" / ", Said(one, GH_RuntimeMessageLevel.Warning)); };
        string hold = "1E10,1E10,1E10,1E10,0,0"; Check(alone("pinned", "pinned", null).Contains(hold), "two pinned ends let a beam spin: " + alone("pinned", "pinned", null)); Check(alone("roller-z", "0,0,1E10,1E10,0,0", null).Contains("as a whole"), "two rollers let it slide"); Check(alone("roller-z", hold, null).Contains("as a whole"), "a roller that slides both ways lets it turn in plan"); Check(alone("0,1E10,1E10,0,0,0", hold, null) == "" && alone("pinned", hold, null) == "" && alone("fixed", "pinned", null) == "", "a beam that is held says nothing"); Check(alone("pinned", hold, "pin").Contains("Take the Release off"), "a hinge on a hinge is said");
        Func<Point3d, object, object, string, bool, string> post = (top, s1, s2, ends, simple) => { var parts = new List<IGH_Param> { Out(Add(new NodeComponent(), Point3d.Origin, s1), 0), Out(Add(new NodeComponent(), top, s2), 0), Out(Add(new MemberComponent(), new LineCurve(Point3d.Origin, top), "Beam", "S355", "IPE300", ends), 0) }; if (simple) parts.Add(Out(Add(new MemberComponent(), new LineCurve(top, top + new Vector3d(0, 900, 0)), "Simple"), 0)); var one = Add(new ModelComponent(), parts); canvas.NewSolution(false); return string.Join(" / ", Said(one, GH_RuntimeMessageLevel.Warning)); };
        Check(!post(new Point3d(0, 0, 4000), "1E10,1E10,1E10,1E10,1E10,0", "fixed", "pin", false).Contains("Release"), "a column that is hinged and held by its twist is no doubt"); Check(post(new Point3d(6000, 0, 0), "pinned", "pinned", null, true).Contains("own axis"), "a simple line holds nothing");
        var rows = Enumerable.Range(0, 5000).Select(i => new Point3d(0, i * 1000, 0)).ToList(); var far = rows.Select(q => q + new Vector3d(6000, 0, 0)).ToList(); var great = Add(new ModelComponent(), new List<IGH_Param> { Out(Add(new NodeComponent(), rows.Concat(far).Cast<object>().ToList(), "pinned"), 0), Out(Add(new MemberComponent(), rows.Select((q, i) => (object)new LineCurve(q, far[i])).ToList(), "Beam", "S355", "IPE300"), 0) });
        canvas.NewSolution(false); var time = System.Diagnostics.Stopwatch.StartNew(); great.ExpireSolution(false); canvas.NewSolution(false); time.Stop(); Check(Said(great, GH_RuntimeMessageLevel.Warning).Any(w => w.Contains("4995 more")) && time.ElapsedMilliseconds < 3000, "5000 beams are looked at in " + time.ElapsedMilliseconds + " ms"); canvas.RemoveObject(great, false);

        // what is wrong is said, in words
        var bad = Add(new MemberComponent(), new LineCurve(Point3d.Origin, new Point3d(1000, 0, 0)), "Beem"); var surf = Add(new DistributedLoadComponent(), "Imposed", new Vector3d(0, 0, -1)); var onNode = Add(new NodeComponent(), Point3d.Origin, "fixed", Out(surf, 0)); var two = Add(new CombinationComponent(), "X", "ULS", new List<object> { "A", "B" }, new List<object> { 1.0 });
        var truss = Add(new MemberComponent(), new LineCurve(Point3d.Origin, new Point3d(1000, 0, 0)), "Truss", "S355", "IPE300", "pin"); canvas.NewSolution(true);
        Check(Said(bad, GH_RuntimeMessageLevel.Error).Any(s => s.Contains("Beem") && s.Contains("Rib")), "an unknown type names the ones that exist"); Check(Said(onNode, GH_RuntimeMessageLevel.Warning).Any(s => s.Contains("distributed")), "a distributed load on a node is refused in words"); Check(Said(two, GH_RuntimeMessageLevel.Error).Count == 1, "cases and factors must be as many"); Check(Said(truss, GH_RuntimeMessageLevel.Warning).Any(s => s.Contains("Release")), "a truss says that its release is left out");
        var edit = Add(new EditElementComponent(), Out(slab, 0), "Ax_Thickness=250"); canvas.NewSolution(true); Check(((AxElementGoo)Data(edit, 0)[0]).Value["Ax_Thickness"] == "250" && ((AxElementGoo)Data(slab, 0)[0]).Value["Ax_Thickness"] == "200", "Edit Element changes its copy only");
        Check(beams.AddLists() == 0 || canvas.Objects.OfType<GH_ValueList>().Any(), "lists for the choices can be added"); var fresh = Add(new MemberComponent()); Check(fresh.AddLists() == 5, "a new Member gets five lists"); Put(fresh, 0, new LineCurve(Point3d.Origin, new Point3d(1000, 0, 0))); canvas.NewSolution(true);
        Check(Of(fresh)[AxisBridge.Attributes.AxKeys.Support] == "" && Of(fresh)[AxisBridge.Attributes.AxKeys.Section] == "" && Said(fresh, GH_RuntimeMessageLevel.Error).Count == 0, "the lists change nothing by themselves: " + Of(fresh)); int with = canvas.ObjectCount; canvas.Undo(); Check(canvas.ObjectCount == with - 5 && fresh.Params.Input[2].SourceCount == 0, "one undo takes them away: " + with + " to " + canvas.ObjectCount); canvas.Redo(); Check(canvas.ObjectCount == with && fresh.Params.Input[2].SourceCount == 1, "and redo puts them back"); 
        var odd = Add(new DistributedLoadComponent(), null, 3.0); odd.Choose("Load case", "Wind|\"east\""); canvas.NewSolution(false); Check(odd.Rows().First().Options.Any(o => o.Value == "Wind|\"east\""), "a load case may hold | and quotes"); odd.AddLists(); canvas.NewSolution(true); Check(((AxLoadGoo)Data(odd, 0)[0]).Value.Row.Case == "Wind|\"east\"", "also through a value list: " + ((AxLoadGoo)Data(odd, 0)[0]).Value.Row.Case);
        Menus();

        // bake, read back from Rhino, and it is the same model
        RhinoDoc doc = RhinoDoc.ActiveDoc; List<Guid> baked = BakeComponent.Put(doc, m, "Test"); Check(baked.Count == 10 && baked.Select(g => g.ToString()).SequenceEqual(ids), "Bake makes 10 objects with the ids of the elements"); int count = doc.Objects.Count(o => !o.IsDeleted);
        BakeComponent.Put(doc, m, "Test"); Check(doc.Objects.Count(o => !o.IsDeleted) == count, "baking again replaces them");
        var read = Add(new FromRhinoComponent()); var other = Add(new ModelComponent(), Out(read, 0)); canvas.NewSolution(true); AxModel back = ((AxModelGoo)Data(other, 0)[0]).Value; Check(back.ToString().StartsWith("6 nodes, 3 members, 1 surfaces") && back.Elements.Select(e => e.Record.Id).OrderBy(x => x).SequenceEqual(ids.OrderBy(x => x)), "From Rhino reads the baked model back: " + back); Check(back.Dto.Library.LoadCases.Select(x => x.Name).OrderBy(x => x).SequenceEqual(m.Dto.Library.LoadCases.Select(x => x.Name).OrderBy(x => x)) && back.Elements.Sum(e => e.LoadRows.Count) == m.Elements.Sum(e => e.LoadRows.Count), "with its load cases and loads: " + back.Dto.Library.LoadCases.Count + " cases");
        AxisBridge.Library.LibSection kept = back.Dto.Library.FindSection("200x300"); Check(kept != null && kept.Shape == "Rectangle" && kept.B == m.Dto.Library.FindSection("200x300").B && kept.H == m.Dto.Library.FindSection("200x300").H, "and the size of its own sections: " + (kept == null ? "none" : kept.Describe()));
        AxisBridge.Export.ExportResult res; var dto = AxisBridge.Export.ModelExporter.Build(doc, false, false, out res); Check(dto.Lines.Count == 3 && dto.Lines.All(l => m.Dto.Lines.Any(k => k.Guid == l.Guid && k.Attrs.All(x => l.Attrs.ContainsKey(x.Key) && l.Attrs[x.Key] == x.Value))), "AxExport writes the same members from the baked objects");
    }

    private static void Results(string folder)
    {
        string file = Path.Combine(folder, "Canvas.axlink.json"); Build(file, false, -5);
        var my = Add(new ResultsComponent(), file, "line_forces", "Imposed", "My", Out(beams, 0)); var rz = Add(new ResultsComponent(), file, "nodal_reactions", "Imposed", "Rz", Out(nodes, 0)); var mx = Add(new ResultsComponent(), file, "surface_forces", "Imposed", "mx", Out(slab, 0)); var env = Add(new ResultsComponent(), file, "line_forces", "min", "My", Out(beams, 0)); var bad = Add(new ResultsComponent(), file, "line_forces", "Snow", "My"); var all = Add(new ResultsComponent(), file, "displacements", "ULS 1", "eZ");
        canvas.NewSolution(true);
        foreach (GH_Component x in new GH_Component[] { my, rz, mx, env, all }) foreach (string m in Said(x, GH_RuntimeMessageLevel.Error).Concat(Said(x, GH_RuntimeMessageLevel.Warning))) log.WriteLine("      " + x.Params.Input[1].VolatileData.AllData(true).First() + ": " + m);
        Func<GH_Component, int, List<double>> branch = (c, i) => { var d = (GH_Structure<GH_Number>)c.Params.Output[0].VolatileData; return d.Branches[i].Select(n => n.Value).ToList(); };
        Check(my.Params.Output[0].VolatileData.PathCount == 2, "one branch per beam"); for (int i = 0; i < 2; i++) Check(Math.Abs(branch(my, i).Max(v => Math.Abs(v)) - 22.5) < 0.05, "beam " + i + ": My = qL²/8 = 22.5 kNm (" + branch(my, i).Max(v => Math.Abs(v)).ToString("0.###") + ")");
        Check(Math.Abs(branch(rz, 0).Sum() + 15) < 0.05 && Math.Abs(branch(rz, 1).Sum() + 15) < 0.05, "the nodes of the canvas get their reactions: " + branch(rz, 0).Sum().ToString("0.###") + " kN");
        List<GH_Point> pts = ((GH_Structure<GH_Point>)my.Params.Output[1].VolatileData).Branches[1]; Check(pts.All(p => Math.Abs(p.Value.Y - 4000) < 1 && Math.Abs(p.Value.Z - 3000) < 1) && pts.Max(p => p.Value.X) > 5999, "the points lie on the beam, in the millimetres of this file");
        Check(branch(mx, 0).Count > 20, "the slab gives a value in every finite element (" + branch(mx, 0).Count + ")"); Check(Math.Abs(branch(env, 0).Min() + 33.75) < 0.1, "min of all cases finds the ULS combination: " + branch(env, 0).Min().ToString("0.###")); Check(Data(env, 4).Any(g => g.ToString() == "ULS 1"), "and says where it comes from");
        Check(Said(bad, GH_RuntimeMessageLevel.Error).Any(s => s.Contains("Snow") && s.Contains("Imposed")), "an unknown load case names the ones in the file"); Check(Data(all, 0).Count > 6, "displacements of the combination");
        // properties: a beam 200x300 in S355
        var pr = Add(new PropertiesComponent(), file, Out(beams, 0), "sec_Iy"); var sl = Add(new PropertiesComponent(), file, Out(slab, 0), "thickness"); var sd = Add(new SectionDataComponent(), file, "S 355", "fy"); var wrong = Add(new SectionDataComponent(), file, "IPE 9999"); var every = Add(new PropertiesComponent(), file); canvas.NewSolution(true);
        foreach (GH_Component x in new GH_Component[] { pr, sl, sd, every }) foreach (string m in Said(x, GH_RuntimeMessageLevel.Error).Concat(Said(x, GH_RuntimeMessageLevel.Warning))) log.WriteLine("      " + x.Name + ": " + m);
        Func<GH_Component, int, double> value = (c, i) => { IGH_Goo g = Data(c, i).FirstOrDefault(); double v; return g != null && GH_Convert.ToDouble(g, out v, GH_Conversion.Both) ? v : double.NaN; };
        log.WriteLine("      " + string.Join(", ", Data(pr, 11).Zip(Data(pr, 12), (a, b) => a + " " + b)));
        Check(pr.Params.Output[4].VolatileData.PathCount == 2 && Data(pr, 4).Count == 2, "properties: one branch and one value per beam"); Check(Math.Abs(value(pr, 4) - 210e6 * 0.2 * 0.027 / 12) < 100, "EIy of the beam = 210000 x 200 x 300³ / 12 (" + value(pr, 4).ToString("0") + " kNm²)");
        Check(Math.Abs(value(pr, 3) - 210e6 * 0.06) < 1000, "EA of the beam (" + value(pr, 3).ToString("0") + " kN)"); Check(Math.Abs(value(pr, 10) - 200 * 27e6 / 12) < 1e4, "a value by name: sec_Iy (" + value(pr, 10) + ")"); Check(value(sl, 10) > 50 && Data(sl, 2).Count == 1, "the slab: thickness " + value(sl, 10) + ", " + string.Join("", Data(sl, 2)));
        Check(value(sd, 0) == 355 && Data(sd, 1)[0].ToString() == "N/mm²", "section data: fy of S 355 = " + value(sd, 0)); Check(sd.Rows().First(r => r.Label == "Name").Options.Count >= 3 && sd.Rows().First(r => r.Label == "Value").Options.Any(o => o.Value == "E"), "section data: drop-downs from the file"); Check(Said(wrong, GH_RuntimeMessageLevel.Error).Any(s => s.Contains("S 355") || s.Contains("S355")), "an unknown name shows what there is"); Check(every.Params.Output[0].VolatileData.PathCount >= 3, "without elements: all of the model");
    }
}
