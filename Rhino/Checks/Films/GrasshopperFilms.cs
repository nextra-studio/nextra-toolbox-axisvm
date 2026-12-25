// The pictures of the Grasshopper films (scripts\Check-Grasshopper.ps1 -Only film): the canvas grows step by step, with the lists that open on
// the components. Every picture of a scene shows the same part of the canvas, so that make.py can move over it like a camera. Uses the example
// and its results from "-Only example". C# 5.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using AxisGrasshopper;
using Grasshopper.GUI.Canvas;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Parameters;
using Grasshopper.Kernel.Special;
using Grasshopper.Kernel.Types;
using Rhino;
using Rhino.Display;
using Rhino.Geometry;

public static partial class GrasshopperChecks
{
    private const float Z = 1.6f; private static string filmRoot, filmScene; private static RectangleF frame; private static readonly List<string> shots = new List<string>();
    private static string QQ(string s) { return "\"" + (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", " ") + "\""; }

    private static void Film(string folder)
    {
        filmRoot = Path.Combine(folder, "film"); next = 5000; string pick = Environment.GetEnvironmentVariable("GH_FILM") ?? ""; Func<string, bool> only = n => pick.Length == 0 || pick.Split(',').Contains(n); string example = Path.Combine(folder, "Toolbox-example.gh"); Check(File.Exists(example) && File.Exists(Path.Combine(folder, "Toolbox-example.axresults.json")), "the example and its results are there (run -Only example first)");
        foreach (var s in new[] { new { N = "gh-first", A = (Action)(() => First(example)) }, new { N = "gh-choose", A = (Action)ChooseOrWire }, new { N = "gh-loads", A = (Action)LoadsScene }, new { N = "gh-parts", A = (Action)Parts }, new { N = "gh-results", A = (Action)(() => ResultsScene(example)) }, new { N = "gh-rhino", A = (Action)(() => BothWays(example)) } })
        {
            if (!only(s.N)) continue; filmScene = Path.Combine(filmRoot, s.N); Directory.CreateDirectory(filmScene); foreach (string f in Directory.GetFiles(filmScene)) File.Delete(f); shots.Clear(); log.WriteLine("== " + s.N);
            try { s.A(); } catch (Exception ex) { Check(false, s.N + ": " + ex); } File.WriteAllText(Path.Combine(filmScene, "shots.json"), "[\n" + string.Join(",\n", shots) + "\n]"); Check(shots.Count > 3, s.N + ": " + shots.Count + " pictures");
        }
    }

    // ---- rig ----------------------------------------------------------------------------------------------------
    private static string Key(IGH_DocumentObject o)
    {
        GH_Panel p = o as GH_Panel; if (p != null) return p.SourceCount > 0 ? "P<" + p.Sources[0].Attributes.GetTopLevel.DocObject.Name : "P:" + (p.UserText ?? "").Split('\r', '\n')[0];
        return o is AxComponent ? o.Name + ":" + o.NickName : o is GH_ButtonObject ? "Button" : o.NickName;
    }
    private static T O<T>(string key) where T : class { return canvas.Objects.Where(o => Key(o) == key).OfType<T>().First(); }
    private static IGH_DocumentObject[] Of(params string[] keys) { return keys.Select(k => O<IGH_DocumentObject>(k)).ToArray(); }
    private static void Open(string file) { GH_DocumentIO io = new GH_DocumentIO(); if (!io.Open(file)) throw new IOException(file); canvas = io.Document; canvas.FilePath = file; canvas.Enabled = true; canvas.NewSolution(true); LayAll(); }
    private static void Keep(params string[] keys) { canvas.RemoveObjects(canvas.Objects.Where(o => o is GH_Group || !keys.Contains(Key(o))).ToList(), false); canvas.NewSolution(true); }
    private static void LayAll() { foreach (IGH_DocumentObject o in canvas.Objects) { o.Attributes.ExpireLayout(); o.Attributes.PerformLayout(); } }
    private static RectangleF Union(IEnumerable<IGH_DocumentObject> of) { return of.Select(o => o.Attributes.Bounds).Aggregate(RectangleF.Union); }
    private static void New() { canvas = new GH_Document(); next += 100; canvas.Enabled = true; frame = RectangleF.Empty; }
    private static void Box(string text, RectangleF b, string kind, List<string> to) { if (b.IsEmpty) return; to.Add(ControlMap.Entry(text, Rectangle.Round(new RectangleF((b.X - frame.X) * Z, (b.Y - frame.Y) * Z, b.Width * Z, b.Height * Z)), kind, 0)); }

    /// <summary>A picture of the whole frame. focus: what to look at; label and way: an open list and the path through it ("HEA|HEA 200"); press: what is clicked; says: a message of this component, drawn as Grasshopper shows it.</summary>
    private static void Look(string step, IEnumerable<IGH_DocumentObject> focus, AxComponent c = null, string label = null, string way = null, IGH_DocumentObject press = null, AxComponent says = null, bool bar = false)
    {
        LayAll(); Bitmap list = null, sub = null; int subAt = 0; Rectangle hit = Rectangle.Empty; var view = new GH_Canvas { Size = new Size(1100, 700), Document = canvas }; RectangleF spot = press != null ? press.Attributes.Bounds : c == null ? RectangleF.Empty : bar ? ((AxAttributes)c.Attributes).OptionsBar : ((AxAttributes)c.Attributes).Where(label);
        if (way != null)
        {
            string[] steps = way.Split('|');
            using (Form f = new Form { Size = new Size(1200, 800), StartPosition = FormStartPosition.Manual, Location = new System.Drawing.Point(20, 20), ShowInTaskbar = false })
            {
                f.Controls.Add(view); f.Show(); view.Viewport.Zoom = Z; view.Refresh(); Application.DoEvents(); var m = ((AxAttributes)c.Attributes).OpenList(view, label); Application.DoEvents();
                for (int again = 0; again < 8 && !m.Visible; again++) { f.Activate(); Application.DoEvents(); System.Threading.Thread.Sleep(400); m = ((AxAttributes)c.Attributes).OpenList(view, label); Application.DoEvents(); }   // the list closes when another program comes to the front
                ToolStripMenuItem one = m.Items.OfType<ToolStripMenuItem>().First(i => i.Text == steps[0]); one.Select(); hit = one.Bounds;
                if (steps.Length > 1) { one.ShowDropDown(); Application.DoEvents(); System.Threading.Thread.Sleep(200); Application.DoEvents(); var two = one.DropDownItems.OfType<ToolStripMenuItem>().First(i => i.Text == steps[1]); two.Select(); hit = two.Bounds; subAt = one.Bounds.Y; sub = new Bitmap(one.DropDown.Width, one.DropDown.Height); one.DropDown.DrawToBitmap(sub, new Rectangle(0, 0, sub.Width, sub.Height)); }
                list = new Bitmap(m.Width, m.Height); m.DrawToBitmap(list, new Rectangle(0, 0, list.Width, list.Height)); m.Close(); Application.DoEvents(); f.Controls.Remove(view);
            }
        }
        Size size; Rectangle rr = Rectangle.Round(frame); var how = new GH_Canvas.GH_ImageSettings { Folder = filmScene, FileName = "tile", Extension = "png", Zoom = Z, BackColour = Color.White }; List<string> tiles = view.GenerateHiResImage(rr, how, out size); view.Document = null; canvas.Enabled = true; /* a canvas that lets go of a document switches it off */
        string name = shots.Count.ToString("000") + "_canvas.png"; RectangleF look = Union(focus); look.Inflate(22, 22); RectangleF see = new RectangleF((look.X - rr.X) * Z, (look.Y - rr.Y) * Z, look.Width * Z, look.Height * Z); int lx = (int)((spot.X - rr.X) * Z), ly = (int)((spot.Bottom - rr.Y) * Z); List<string> map = new List<string>();
        using (var im = new Bitmap((int)(rr.Width * Z), (int)(rr.Height * Z))) using (var g = Graphics.FromImage(im))
        {
            g.Clear(Color.White); foreach (string t in tiles) { var at = System.Text.RegularExpressions.Regex.Match(t, @"(\d+);(\d+)\.png"); using (var b = new Bitmap(t)) g.DrawImage(b, int.Parse(at.Groups[1].Value) * 1000 - 100, int.Parse(at.Groups[2].Value) * 1000 - 100, b.Width, b.Height); File.Delete(t); }
            if (list != null) { g.DrawImage(list, lx, ly, list.Width, list.Height); if (sub != null) g.DrawImage(sub, lx + list.Width - 2, ly + subAt, sub.Width, sub.Height); see = RectangleF.Union(see, new RectangleF(lx, ly, list.Width + (sub == null ? 0 : sub.Width) + 12, Math.Max(list.Height, sub == null ? 0 : subAt + sub.Height) + 12)); }
            if (says != null)
            {
                bool bad = says.RuntimeMessageLevel == GH_RuntimeMessageLevel.Error; string text = string.Join("\n", says.RuntimeMessages(says.RuntimeMessageLevel)); RectangleF b = says.Attributes.Bounds; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (Font font = new Font("Segoe UI", 21, GraphicsUnit.Pixel)) { SizeF q = g.MeasureString(text, font, 560); RectangleF r = new RectangleF((b.X - rr.X) * Z, (b.Bottom - rr.Y) * Z + 34, q.Width + 28, q.Height + 22); using (var fill = new SolidBrush(Color.FromArgb(255, 252, 232))) using (var pen = new Pen(bad ? Color.FromArgb(200, 40, 30) : Color.FromArgb(230, 130, 20), 3)) { g.FillRectangle(fill, r); g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height); } g.DrawString(text, font, Brushes.Black, new RectangleF(r.X + 14, r.Y + 11, r.Width - 20, r.Height)); see = RectangleF.Union(see, RectangleF.Inflate(r, 14, 14)); map.Add(ControlMap.Entry("message", Rectangle.Round(r), "Box", 0)); }
                log.WriteLine("      says: " + text.Replace("\n", " / "));
            }
            im.Save(Path.Combine(filmScene, name));
        }
        foreach (IGH_DocumentObject o in canvas.Objects.Where(o => !(o is GH_Group)))
        {
            Box(Key(o), o.Attributes.Bounds, "Object", map); AxComponent a = o as AxComponent; if (a == null) continue; AxAttributes t = (AxAttributes)a.Attributes; Box(a.NickName + ".Options", t.OptionsBar, "Bar", map);
            foreach (IGH_Param p in a.Params.Input) { RectangleF r = p.Attributes.Bounds; Pick at = a.Rows().FirstOrDefault(k => k.Inside && k.Input == a.Params.Input.IndexOf(p)); RectangleF w = at == null ? RectangleF.Empty : t.Where(at.Label); if (r.Width > 1) Box(a.NickName + ".in " + p.NickName, w.IsEmpty ? r : RectangleF.Union(r, w), "Port", map); } foreach (IGH_Param p in a.Params.Output) Box(a.NickName + ".out " + p.NickName, p.Attributes.Bounds, "Port", map);
            foreach (Pick p in a.Rows()) Box(a.NickName + "." + p.Label, t.Where(p.Label), "Box", map);
        }
        string where = list != null ? "[" + (lx + (sub == null ? 0 : list.Width) + hit.X) + "," + (ly + (sub == null ? 0 : subAt) + hit.Y) + "," + hit.Width + "," + hit.Height + "]" : spot.IsEmpty ? "null" : "[" + (int)((spot.X - rr.X) * Z) + "," + (int)((spot.Y - rr.Y) * Z) + "," + (int)(spot.Width * Z) + "," + (int)(spot.Height * Z) + "]";
        shots.Add("{\"kind\":\"canvas\",\"file\":" + QQ(name) + ",\"step\":" + QQ(step) + ",\"at\":" + where + ",\"view\":[" + (int)see.X + "," + (int)see.Y + "," + (int)see.Width + "," + (int)see.Height + "],\"title\":" + QQ(Path.GetFileName(filmScene)) + ",\"controls\":[" + string.Join(",", map) + "]}");
    }

    // ---- the Rhino view -------------------------------------------------------------------------------------------
    private sealed class Args : IGH_PreviewArgs
    {
        private readonly DrawEventArgs e; private readonly GH_Document d; public Args(DrawEventArgs e, GH_Document d) { this.e = e; this.d = d; }
        public GH_Document Document { get { return d; } } public DisplayPipeline Display { get { return e.Display; } } public RhinoViewport Viewport { get { return e.Viewport; } } public int DefaultCurveThickness { get { return 5; } }
        public Color WireColour { get { return Color.FromArgb(0, 84, 160); } } public Color WireColour_Selected { get { return WireColour; } } public DisplayMaterial ShadeMaterial { get { return new DisplayMaterial(Color.FromArgb(150, 190, 225), .3); } } public DisplayMaterial ShadeMaterial_Selected { get { return ShadeMaterial; } } public MeshingParameters MeshingParameters { get { return MeshingParameters.Default; } }
    }
    private sealed class Preview : DisplayConduit
    {
        public GH_Component Of; protected override void CalculateBoundingBox(CalculateBoundingBoxEventArgs e) { e.IncludeBoundingBox(new BoundingBox(-500, -500, -500, 6500, 5500, 4000)); }
        protected override void PostDrawObjects(DrawEventArgs e) { Args a = new Args(e, canvas); Of.DrawViewportMeshes(a); Of.DrawViewportWires(a); }
    }
    private static RhinoView eye;
    private static void Eye()
    {
        RhinoDoc doc = RhinoDoc.ActiveDoc; eye = doc.Views.Find("Perspective", false) ?? doc.Views.ActiveView; doc.Views.ActiveView = eye; eye.Maximized = true; DisplayModeDescription mode = DisplayModeDescription.FindByName("Shaded");
        if (mode != null) { mode.DisplayAttributes.CurveThickness = 5; mode.DisplayAttributes.SurfaceEdgeThickness = 1; mode.DisplayAttributes.AmbientLightingColor = Color.White; DisplayModeDescription.UpdateDisplayMode(mode); eye.ActiveViewport.DisplayMode = DisplayModeDescription.GetDisplayMode(mode.Id); }
        eye.ActiveViewport.ConstructionGridVisible = eye.ActiveViewport.ConstructionAxesVisible = eye.ActiveViewport.WorldAxesVisible = false; Rhino.ApplicationSettings.AppearanceSettings.ViewportBackgroundColor = Color.White; Rhino.ApplicationSettings.AppearanceSettings.SelectedObjectColor = Color.FromArgb(230, 0, 150);
        eye.ActiveViewport.SetCameraLocations(new Point3d(3000, 2500, 1600), new Point3d(-6500, -11000, 8200)); eye.ActiveViewport.Camera35mmLensLength = 45; eye.ActiveViewport.ZoomBoundingBox(new BoundingBox(-300, -300, -300, 6300, 5300, 3400));
    }
    private static void Model(string step, params string[] numbers)
    {
        string name = shots.Count.ToString("000") + "_model.png"; RhinoDoc.ActiveDoc.Views.Redraw(); RhinoApp.Wait(); using (Bitmap b = eye.CaptureToBitmap(new Size(1920, 850))) b.Save(Path.Combine(filmScene, name));
        shots.Add("{\"kind\":\"model\",\"file\":" + QQ(name) + ",\"step\":" + QQ(step) + ",\"numbers\":[" + string.Join(",", numbers.Select(QQ)) + "]}");
    }
    private static void Clear() { RhinoDoc doc = RhinoDoc.ActiveDoc; foreach (var o in doc.Objects.ToList()) doc.Objects.Delete(o, true); }
    private static void Paint(Guid i, Color c) { RhinoDoc doc = RhinoDoc.ActiveDoc; if (doc.Objects.FindId(i) == null) { log.WriteLine("      not there: " + i); return; } var a = doc.Objects.FindId(i).Attributes.Duplicate(); a.ColorSource = Rhino.DocObjects.ObjectColorSource.ColorFromObject; a.ObjectColor = c; a.WireDensity = -1; doc.Objects.ModifyAttributes(i, a, true); }
    private static void Geometry()
    {
        Clear(); RhinoDoc doc = RhinoDoc.ActiveDoc; foreach (string k in new[] { "Columns", "Beams" }) foreach (GH_Curve c in O<Param_Curve>(k).PersistentData.AllData(true)) Paint(doc.Objects.AddCurve(c.Value), Color.FromArgb(0, 84, 160));
        foreach (GH_Point p in O<Param_Point>("Column feet").PersistentData.AllData(true)) Paint(doc.Objects.AddPoint(p.Value), Color.FromArgb(216, 103, 18)); foreach (GH_Surface s in O<Param_Surface>("Floor").PersistentData.AllData(true)) Paint(doc.Objects.AddBrep(s.Value), Color.FromArgb(190, 206, 222));
    }

    // ---- 1. a first model, from nothing ------------------------------------------------------------------------------
    private static void First(string example)
    {
        New(); AxComponent start = At(new ExampleComponent(), 0, 0); To(start, 0, 0); frame = RectangleF.Inflate(start.Attributes.Bounds, 420, 200); Look("start", new[] { start }, start, "Place the example");
        Open(example); frame = canvas.Objects.Select(o => o.Attributes.Bounds).Aggregate(RectangleF.Union); frame.Inflate(30, 40); frame.Height += 60; RectangleF full = frame; Look("example", canvas.Objects.Where(o => !(o is GH_Group)));
        Eye(); Geometry(); Model("geometry");
        string[] geo = { "Columns", "Beams", "Floor", "Column feet" }; string[] all = geo.Concat(new[] { "Material:Steel", "Thickness", "Member:Columns", "Member:Beams", "Surface:Floor", "Node:Supports", "P:3", "P:1.5", "Distributed Load:Live", "Distributed Load:Finishes" }).ToArray();
        Action<string[]> with = k => { Open(example); Keep(k); frame = full; }; MemberComponent m; SurfaceComponent s; NodeComponent n; DistributedLoadComponent l;
        with(geo); Look("params", Of(geo));
        with(geo.Concat(new[] { "Member:Columns" }).ToArray()); m = O<MemberComponent>("Member:Columns"); m.Choose("Section", ""); canvas.NewSolution(true); Look("member", Of("Columns", "Member:Columns")); Look("material", Of("Columns", "Member:Columns"), m, "Material", "Steel|S 355"); m.Choose("Material", "S 355"); Look("section", Of("Columns", "Member:Columns"), m, "Section", "HEA|HEA 200"); m.Choose("Section", "HEA 200"); Look("member-done", Of("Columns", "Member:Columns"));
        with(geo.Concat(new[] { "Member:Columns", "Member:Beams", "Material:Steel" }).ToArray()); Look("beams", Of("Material:Steel", "Beams", "Member:Columns", "Member:Beams"));
        with(geo.Concat(new[] { "Member:Columns", "Member:Beams", "Material:Steel", "Node:Supports" }).ToArray()); n = O<NodeComponent>("Node:Supports"); Look("support", Of("Column feet", "Node:Supports"), n, "Support", "Pinned");
        with(geo.Concat(new[] { "Member:Columns", "Member:Beams", "Material:Steel", "Node:Supports", "Surface:Floor", "Thickness" }).ToArray()); s = O<SurfaceComponent>("Surface:Floor"); Look("surface", Of("Floor", "Surface:Floor", "Thickness"), s, "Material", "Concrete|C30/37"); Look("thickness", Of("Floor", "Surface:Floor", "Thickness"));
        with(all); l = O<DistributedLoadComponent>("Distributed Load:Live"); Look("load", Of("P:3", "Distributed Load:Live", "Surface:Floor")); Look("case", Of("P:3", "Distributed Load:Live"), l, "Load case", "Live"); Look("loads", Of("P:3", "P:1.5", "Distributed Load:Live", "Distributed Load:Finishes", "Surface:Floor"));
        string[] comb = all.Concat(new[] { "Combination:Comb", "P:ULS 1", "P:Live" }).ToArray(); with(comb.Concat(canvas.Objects.Select(Key).Where(k => k.StartsWith("P:1.5"))).Distinct().ToArray());
        Open(example); Keep(canvas.Objects.Select(Key).Where(k => !k.StartsWith("Results") && !k.StartsWith("P<Results") && k != "Send:Send" && k != "Button").ToArray()); frame = full; Look("combination", canvas.Objects.Where(o => Key(o).StartsWith("Combination") || Key(o) == "P:ULS 1" || Key(o) == "P:Live")); Look("model", Of("Member:Columns", "Member:Beams", "Node:Supports", "Surface:Floor", "Model:Model", "P<Model")); Look("report", Of("Model:Model", "P<Model"));
        Open(example); frame = full; Keep(canvas.Objects.Select(Key).Where(k => !k.StartsWith("Results") && !k.StartsWith("P<Results")).ToArray()); Look("send", Of("Model:Model", "Send:Send", "Button", "P<Model"), null, null, null, O<IGH_DocumentObject>("Button"));
        Open(example); frame = full; Look("results", Of("Send:Send", "Results:Results", "P<Results")); O<GH_NumberSlider>("Thickness").SetSliderValue(250); canvas.NewSolution(true); Look("change", Of("Thickness", "Surface:Floor"), null, null, null, O<IGH_DocumentObject>("Thickness")); Look("again", Of("Model:Model", "Send:Send", "Button"), null, null, null, O<IGH_DocumentObject>("Button"));
    }

    // ---- 2. choose, type or wire ---------------------------------------------------------------------------------------
    private static Param_Curve Lines(string nick, params Line[] of) { Param_Curve c = At(new Param_Curve { NickName = nick }, 0, 0); foreach (Line l in of) c.PersistentData.Append(new GH_Curve(new LineCurve(l))); return c; }
    private static void ChooseOrWire()
    {
        New(); Param_Curve one = Lines("Beams", new Line(0, 0, 3000, 6000, 0, 3000)); MemberComponent m = At(new MemberComponent(), 0, 0); To(m, 260, 0); To(one, 60, Row(m, 0) - 10); Wire(m, 0, one); m.Choose("Material", "S 355"); m.Choose("Section", "IPE 300"); frame = new RectangleF(-330, -160, 1240, 760); canvas.NewSolution(true); IGH_DocumentObject[] both = { one, m };
        Look("parts", both); Look("material", both, m, "Material", "Concrete|C30/37"); Look("section", both, m, "Section", "IPE|IPE 300"); Look("type", both, m, "Section", "Type a value..."); m.Choose("Section", "300x500"); m.Choose("Material", "C30/37"); Look("typed", both);
        Look("put", both, m, "Type", "Put this list on the canvas"); using (Form f = new Form { Size = new Size(900, 700), StartPosition = FormStartPosition.Manual, Location = new System.Drawing.Point(20, 20), ShowInTaskbar = false }) { var v = new GH_Canvas { Dock = DockStyle.Fill, Document = canvas }; f.Controls.Add(v); f.Show(); Application.DoEvents(); var menu = ((AxAttributes)m.Attributes).OpenList(v, "Type"); menu.Items.OfType<ToolStripMenuItem>().First(i => i.Text == "Put this list on the canvas").PerformClick(); menu.Close(); Application.DoEvents(); v.Document = null; }
        canvas.NewSolution(true); GH_ValueList list = canvas.Objects.OfType<GH_ValueList>().First(); Check(m.Params.Input[1].SourceCount == 1, "the list is wired to Type"); To(list, 0, 170); Look("listed", new IGH_DocumentObject[] { list, m, one });
        canvas.RemoveObject(list, false); MemberComponent b = At(new MemberComponent { NickName = "Columns" }, 0, 0); To(b, 260, m.Attributes.Bounds.Bottom + 40); Param_Curve two = Lines("Columns", new Line(0, 0, 0, 0, 0, 3000)); To(two, 60, Row(b, 0) - 10); Wire(b, 0, two); MaterialComponent steel = At(new MaterialComponent { NickName = "Steel" }, 0, 0); ProfileComponent prof = At(new ProfileComponent(), 0, 0); To(steel, -60, 60); To(prof, -60, 170); foreach (MemberComponent x in new[] { m, b }) { Wire(x, 2, Out(steel, 0)); Wire(x, 3, Out(prof, 0)); } canvas.NewSolution(true); Look("shared", new IGH_DocumentObject[] { m, b, steel, prof, one, two });
        foreach (IGH_DocumentObject o in new IGH_DocumentObject[] { b, two, steel, prof }) canvas.RemoveObject(o, false); m.Choose("Material", "S 355"); m.Choose("Section", "IPE 300"); Look("bar", both, m, null, null, null, null, true); m.Open = true; canvas.NewSolution(true); To(m, 260, 0); Look("options", new[] { m }); Look("ends", new[] { m }, m, "Ends", "Pinned at both ends"); Look("line-support", new[] { m }, m, "Line support", "Fixed");
        canvas.RemoveObject(m, false); SurfaceComponent s = At(new SurfaceComponent(), 0, 0); Param_Surface floor = At(new Param_Surface { NickName = "Floor" }, 0, 0); floor.PersistentData.Append(new GH_Surface(Brep.CreateFromCornerPoints(new Point3d(0, 0, 3000), new Point3d(6000, 0, 3000), new Point3d(6000, 5000, 3000), new Point3d(0, 5000, 3000), .01))); canvas.RemoveObject(one, false); To(s, 260, 0); Wire(s, 0, floor); To(floor, 60, Row(s, 0) - 10); s.Choose("Material", "C30/37"); GH_NumberSlider thick = new GH_NumberSlider(); thick.CreateAttributes(); thick.NickName = "Thickness"; thick.Slider.Minimum = 100; thick.Slider.Maximum = 400; thick.Slider.DecimalPlaces = 0; thick.SetSliderValue(200); At(thick, 0, 0); To(thick, 20, Row(s, 3) - 10); Wire(s, 3, thick); s.Open = true; canvas.NewSolution(true); To(s, 260, 0); Look("surface", new IGH_DocumentObject[] { s, floor }); Look("surface-type", new IGH_DocumentObject[] { s, floor }, s, "Type", s.Rows().First(p => p.Label == "Type").Options.First(o => o.Value == "OneWayLoadPanel").Text); s.Choose("Type", s.Rows().First(p => p.Label == "Type").Options.First(o => o.Value == "OneWayLoadPanel").Text); s.Choose("Material", ""); s.Params.Input[3].RemoveAllSources(); canvas.RemoveObject(thick, false); canvas.NewSolution(true); To(s, 260, 0); Look("spans", new IGH_DocumentObject[] { s, floor }, s, "Spans", "The shorter way");
        canvas.RemoveObject(s, false); canvas.RemoveObject(floor, false); MemberComponent w = At(new MemberComponent(), 0, 0); To(w, 260, 0); one = Lines("Beams", new Line(0, 0, 3000, 6000, 0, 3000)); To(one, 60, Row(w, 0) - 10); Wire(w, 0, one); GH_Panel wrong = Panel("Beem", 60, 190, 90, 24); w.Choose("Material", "S 355"); w.Choose("Section", "IPE 300"); Wire(w, 1, wrong); canvas.NewSolution(true); Look("wrong", new IGH_DocumentObject[] { w, wrong, one }, null, null, null, null, w); Check(w.RuntimeMessageLevel == GH_RuntimeMessageLevel.Error, "a wrong type is an error that lists the right ones");
    }

    // ---- 3. loads ------------------------------------------------------------------------------------------------------
    private static void LoadsScene()
    {
        New(); frame = new RectangleF(-330, -200, 1340, 860); DistributedLoadComponent d = At(new DistributedLoadComponent(), 0, 0); To(d, 260, 0); GH_Panel q = Panel("5", 60, 0, 90, 24); To(q, 60, Row(d, 1) - 12); Wire(d, 1, q); Param_Curve one = Lines("Beams", new Line(0, 0, 3000, 6000, 0, 3000)); MemberComponent m = At(new MemberComponent(), 0, 0); m.Choose("Material", "S 355"); m.Choose("Section", "IPE 300"); To(m, 520, -60); To(one, 380, -120); Wire(m, 0, one); Wire(m, 5, Out(d, 0)); canvas.NewSolution(true);
        IGH_DocumentObject[] all = { q, d, m, one }; Look("line", all); Look("case", new IGH_DocumentObject[] { q, d }, d, "Load case", "Live"); d.Choose("Load case", "Live"); q.SetUserText("{2,0,-5}"); canvas.NewSolution(true); Look("vector", all); d.Open = true; canvas.NewSolution(true); To(d, 260, 0); Look("options", new IGH_DocumentObject[] { d, q }); Look("direction", new IGH_DocumentObject[] { d, q }, d, "Direction", "Per plan area (snow)");
        canvas.RemoveObject(d, false); PointLoadComponent p = At(new PointLoadComponent(), 0, 0); To(p, 260, 0); q.SetUserText("10"); To(q, 60, Row(p, 1) - 12); Wire(p, 1, q); Wire(m, 5, Out(p, 0)); canvas.NewSolution(true); Look("point", all = new IGH_DocumentObject[] { q, p, m, one }); p.Open = true; canvas.NewSolution(true); To(p, 260, 0); Look("point-options", new IGH_DocumentObject[] { p, q });
        p.Open = false; DistributedLoadComponent e = At(new DistributedLoadComponent(), 0, 0); To(p, 260, 0); To(e, 260, 160); GH_Panel q2 = Panel("5", 60, 0, 90, 24); To(q2, 60, Row(e, 1) - 12); Wire(e, 1, q2); Wire(m, 5, Out(e, 0)); LoadCaseComponent c = At(new LoadCaseComponent(), 0, 0); To(c, -130, 60); Wire(p, 0, Out(c, 0)); Wire(e, 0, Out(c, 0)); canvas.NewSolution(true); Look("shared", new IGH_DocumentObject[] { c, p, e, q, q2, m });
        foreach (IGH_DocumentObject o in canvas.Objects.ToList()) canvas.RemoveObject(o, false); CombinationComponent k = At(new CombinationComponent(), 0, 0); To(k, 260, 0); GH_Panel a1 = Panel("ULS 1", 60, -50, 90, 24), a2 = Panel("Dead\r\nLive", 60, -10, 90, 40), a3 = Panel("1.35\r\n1.5", 60, 46, 90, 40); Wire(k, 0, a1); Wire(k, 2, a2); Wire(k, 3, a3); canvas.NewSolution(true); IGH_DocumentObject[] ck = { k, a1, a2, a3 }; Look("combination", ck); Look("combination-type", ck, k, "Type", "SLS characteristic"); Check(k.RuntimeMessageLevel == GH_RuntimeMessageLevel.Blank, "the combination has no message");
    }

    // ---- 4. supports, ends, sections ------------------------------------------------------------------------------------
    private static void Parts()
    {
        New(); frame = new RectangleF(-330, -200, 1340, 860); SupportComponent s = At(new SupportComponent(), 0, 0); To(s, 100, 0); Param_Point pt = At(new Param_Point { NickName = "Column feet" }, 0, 0); pt.PersistentData.Append(new GH_Point(Point3d.Origin)); NodeComponent n = At(new NodeComponent(), 0, 0); To(n, 400, 0); To(pt, 210, -60); Wire(n, 0, pt); canvas.NewSolution(true); IGH_DocumentObject[] simple = { pt, n };
        Look("node", simple, n, "Support", "Roller, only Z held"); Wire(n, 1, Out(s, 0)); canvas.NewSolution(true); Look("support", new IGH_DocumentObject[] { s, n, pt }, s, "Preset", "Slides along X"); s.Choose("Preset", "Slides along X"); s.Open = true; canvas.NewSolution(true); To(s, 100, 0); Look("directions", new IGH_DocumentObject[] { s, n }); s.Choose("Along Z", "5000"); canvas.NewSolution(true); To(s, 100, 0); Look("spring-support", new IGH_DocumentObject[] { s, n });
        foreach (IGH_DocumentObject o in canvas.Objects.ToList()) canvas.RemoveObject(o, false); ReleaseComponent r = At(new ReleaseComponent(), 0, 0); To(r, 100, 0); MemberComponent m = At(new MemberComponent(), 0, 0); m.Choose("Material", "S 355"); m.Choose("Section", "IPE 300"); m.Open = true; Param_Curve one = Lines("Beams", new Line(0, 0, 3000, 6000, 0, 3000)); To(m, 400, -60); To(one, 230, -110); Wire(m, 0, one); Wire(m, 4, Out(r, 0)); canvas.NewSolution(true); To(m, 400, -60); Look("release", new IGH_DocumentObject[] { r, m }); Look("release-end", new IGH_DocumentObject[] { r, m }, r, "End", "Rigid");
        canvas.RemoveObject(r, false); m.Open = false; SectionComponent c = At(new SectionComponent(), 0, 0); To(c, 100, 0); GH_Panel h = Panel("500", -60, 0, 80, 24), b = Panel("300", -60, 40, 80, 24), t = Panel("12", -60, 80, 80, 24); Wire(c, 1, h); Wire(c, 2, b); Wire(m, 3, Out(c, 0)); To(m, 400, -60); canvas.NewSolution(true); canvas.RemoveObject(t, false); Look("section", new IGH_DocumentObject[] { c, h, b, m }); Look("shape", new IGH_DocumentObject[] { c, h, b }, c, "Shape", "Hollow rectangle");
        canvas.RemoveObject(c, false); canvas.RemoveObject(h, false); canvas.RemoveObject(b, false); SpringComponent k = At(new SpringComponent(), 0, 0); To(k, 100, -40); canvas.RemoveObject(m, false); m = At(new MemberComponent(), 0, 0); m.Open = true; Wire(m, 0, one); m.Choose("Type", "Spring"); Wire(m, 9, Out(k, 0)); canvas.NewSolution(true); To(m, 400, -60); Look("spring", new IGH_DocumentObject[] { k, m, one });
    }

    // ---- 5. results ----------------------------------------------------------------------------------------------------
    private static void ResultsScene(string example)
    {
        Open(example); Keep(canvas.Objects.Select(Key).ToArray()); ResultsComponent r = O<ResultsComponent>("Results:Results"); GH_Panel v = O<GH_Panel>("P<Results"); frame = Union(new IGH_DocumentObject[] { r, v, O<IGH_DocumentObject>("Send:Send"), O<IGH_DocumentObject>("Member:Beams"), O<IGH_DocumentObject>("Model:Model") }); frame.Inflate(30, 60); frame.Width += 260; frame.Height += 160; IGH_DocumentObject[] rv = { r, v }; Check(r.RuntimeMessageLevel == GH_RuntimeMessageLevel.Blank || r.RuntimeMessageLevel == GH_RuntimeMessageLevel.Remark, "Results has no error");
        Look("wires", Of("Member:Beams", "Send:Send", "Results:Results", "P<Results")); Look("kind", rv, r, "Result", "Displacements of nodes"); Look("case", rv, r, "Case", "Largest of all"); Look("value", rv, r, "Value", "My"); Look("panel", rv);
        Eye(); Geometry(); foreach (var o in RhinoDoc.ActiveDoc.Objects.Where(o => o.ObjectType == Rhino.DocObjects.ObjectType.Curve).ToList()) Paint(o.Id, Color.FromArgb(190, 200, 212)); foreach (var o in RhinoDoc.ActiveDoc.Objects.Where(o => o.ObjectType == Rhino.DocObjects.ObjectType.Brep).ToList()) RhinoDoc.ActiveDoc.Objects.Delete(o, true); Preview p = new Preview { Of = r, Enabled = true }; Model("moments", "ULS 1=My"); r.Params.Input[4].RemoveAllSources(); r.Choose("Result", "Surface forces"); r.Choose("Value", "mx"); canvas.NewSolution(true); LayAll(); Model("slab", "ULS 1=mx"); p.Enabled = false;
        r.Open = true; canvas.NewSolution(true); LayAll(); Look("options", rv);
    }

    // ---- 6. Rhino and Grasshopper in one model ----------------------------------------------------------------------------
    private static void BothWays(string example)
    {
        Open(example); Eye(); Clear(); ModelComponent mo = O<ModelComponent>("Model:Model"); IGH_DocumentObject[] old = canvas.Objects.ToArray(); BakeComponent b = At(new BakeComponent(), 0, 0); GH_ButtonObject go = new GH_ButtonObject(); go.CreateAttributes(); go.NickName = "Bake"; At(go, 0, 0); RectangleF at = mo.Attributes.Bounds; To(b, at.Right + 110, at.Bottom + 330); To(go, at.Right - 30, at.Bottom + 390); Wire(b, 0, Out(mo, 0)); Wire(b, 2, go); canvas.NewSolution(true);
        Keep(canvas.Objects.Select(Key).Where(k => !k.StartsWith("Results") && !k.StartsWith("P<") && !k.StartsWith("Send") && !(k.StartsWith("Combination")) && k != "P:ULS 1" && k != "P:Live").ToArray()); b = canvas.Objects.OfType<BakeComponent>().First(); go = canvas.Objects.OfType<GH_ButtonObject>().First(x => x.NickName == "Bake"); LayAll(); frame = Union(canvas.Objects); frame.Inflate(40, 60); frame.Width += 120; Look("bake", new IGH_DocumentObject[] { mo, b, go }, null, null, null, go);
        b.Params.Input[2].RemoveAllSources(); Param_Boolean yes = new Param_Boolean(); yes.PersistentData.Append(new GH_Boolean(true)); yes.CreateAttributes(); canvas.AddObject(yes, false); Wire(b, 2, yes); canvas.NewSolution(true); foreach (GH_RuntimeMessageLevel l in new[] { GH_RuntimeMessageLevel.Error, GH_RuntimeMessageLevel.Warning, GH_RuntimeMessageLevel.Remark }) foreach (GH_Component x in new GH_Component[] { b, canvas.Objects.OfType<ModelComponent>().First() }) foreach (string t in x.RuntimeMessages(l)) log.WriteLine("      " + x.Name + " " + l + ": " + t); log.WriteLine("      pressed: " + string.Join(",", b.Params.Input[2].VolatileData.AllData(false).Select(x => x == null ? "null" : x.ToString())) + " model: " + string.Join(",", b.Params.Input[0].VolatileData.AllData(false).Select(x => x == null ? "null" : x.ToString())) + " enabled " + canvas.Enabled + " locked " + b.Locked + " phase " + b.Phase + " out " + b.Params.Output[0].VolatileDataCount); log.WriteLine("      bake: " + b.Message + ", sources " + b.Params.Input[0].SourceCount + "/" + b.Params.Input[2].SourceCount); int n = RhinoDoc.ActiveDoc.Objects.Count(o => !o.IsDeleted); Check(n == 13, "baked: " + n + " objects");
        foreach (var o in RhinoDoc.ActiveDoc.Objects.ToList()) Paint(o.Id, o.ObjectType == Rhino.DocObjects.ObjectType.Curve ? Color.FromArgb(0, 84, 160) : o.ObjectType == Rhino.DocObjects.ObjectType.Point ? Color.FromArgb(216, 103, 18) : Color.FromArgb(190, 206, 222)); Model("baked", "Rhino objects=" + n);
        New(); frame = new RectangleF(-330, -200, 1340, 860); FromRhinoComponent f = At(new FromRhinoComponent(), 0, 0); To(f, 0, 0); ModelComponent m = At(new ModelComponent(), 0, 0); To(m, 260, 0); Wire(m, 0, Out(f, 0)); GH_Panel rep = Panel("", 460, 0, 260, 130); rep.AddSource(Out(m, 1)); canvas.NewSolution(true); Check(f.Message == "13 elements", "From Rhino reads them all: " + f.Message); Look("from", new IGH_DocumentObject[] { f, m, rep });
        canvas.RemoveObject(m, false); canvas.RemoveObject(rep, false); EditElementComponent e = At(new EditElementComponent(), 0, 0); To(e, 230, 60); Wire(e, 0, Out(f, 0)); GH_Panel keys = Panel("", 420, 60, 200, 150); keys.AddSource(e.Params.Output[2]); canvas.NewSolution(true); Look("edit", new IGH_DocumentObject[] { f, e, keys }); Clear();
    }
}
