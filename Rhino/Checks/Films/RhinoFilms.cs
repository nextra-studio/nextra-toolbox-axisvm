// The Rhino half of the how-to films, and live checks of the Ax* commands: runs inside a Rhino of its own (scripts/Capture-RhinoFilms.ps1),
// builds a small steel building, runs the real commands with their real dialogs, and saves a picture at every step.
// Same output as the AxisVM half (AxisVM plugin/Checks/Films): NNN_model.png / NNN_form.png and shots.json per scene. C# 5, compiled with csc.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using AxisBridge.Attributes;
using AxisBridge.Commands;
using AxisBridge.Export;
using AxisBridge.Library;
using AxisBridge.Link;
using AxisBridge.UI;
using Nextra.Results;
using Rhino;
using Rhino.Display;
using Rhino.DocObjects;
using Rhino.Geometry;

public static class RhinoFilms
{
    private static string root, folder; private static int count, passed, failures; private static StreamWriter log; private static RhinoDoc doc; private static RhinoView view;
    private static readonly List<string> shots = new List<string>();

    public static void Run(string output, string scenes)
    {
        root = output; Directory.CreateDirectory(root); log = new StreamWriter(Path.Combine(root, "rhino.log")) { AutoFlush = true };
        try
        {
            doc = RhinoDoc.ActiveDoc; doc.AdjustModelUnitSystem(UnitSystem.Meters, false); Look();
            string[] want = scenes.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var s in new[] { P("rhino-point", Points), P("rhino-line", Lines), P("rhino-domain", Domains), P("rhino-types", Types), P("rhino-hinge", Hinge), P("rhino-library", Library), P("rhino-visualize", Visualize), P("rhino-pickup", Pickup), P("rhino-tidy", Tidy), P("rhino-export", Export), P("rhino-link-send", LinkSend), P("rhino-link-load", LinkLoad), P("rhino-results-film", ResultsFilm), P("rhino-results", ResultsBack) })
            {
                if (want.Length > 0 ? !want.Contains(s.Key) : (s.Key == "rhino-link-load" || s.Key == "rhino-results-film")) continue;
                try { Begin(s.Key); s.Value(); } catch (Exception ex) { Check(false, s.Key + ": " + (ex.InnerException ?? ex)); }
                End();
            }
        }
        catch (Exception ex) { Check(false, "run: " + ex); }
        log.WriteLine("RESULT passed " + passed + " failed " + failures); log.Close();
        doc.Modified = false; File.WriteAllText(Path.Combine(root, "rhino.done"), failures.ToString());
    }
    private static KeyValuePair<string, Action> P(string n, Action a) { return new KeyValuePair<string, Action>(n, a); }

    // ---- rig ----------------------------------------------------------------------------------------------------
    private static void Check(bool ok, string name) { log.WriteLine((ok ? "PASS  " : "FAIL  ") + name); if (ok) passed++; else failures++; }
    private static void Begin(string scene) { folder = Path.Combine(root, scene); Directory.CreateDirectory(folder); foreach (string f in Directory.GetFiles(folder, "*.png")) File.Delete(f); count = 0; shots.Clear(); log.WriteLine("== " + scene); }
    private static void End() { File.WriteAllText(Path.Combine(folder, "shots.json"), "[\n" + string.Join(",\n", shots) + "\n]\n"); }
    private static string Q(string s) { return "\"" + (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", "\\n") + "\""; }
    private static string N(double v) { return v.ToString("0.###", CultureInfo.InvariantCulture); }

    private static void Look()
    {
        view = doc.Views.Find("Perspective", false) ?? doc.Views.ActiveView; doc.Views.ActiveView = view; view.Maximized = true;
        DisplayModeDescription mode = DisplayModeDescription.FindByName("Shaded");
        if (mode != null) { mode.DisplayAttributes.CurveThickness = 5; mode.DisplayAttributes.SurfaceEdgeThickness = 1; mode.DisplayAttributes.AmbientLightingColor = Color.White; DisplayModeDescription.UpdateDisplayMode(mode); view.ActiveViewport.DisplayMode = DisplayModeDescription.GetDisplayMode(mode.Id); }
        view.ActiveViewport.ConstructionGridVisible = true; view.ActiveViewport.ConstructionAxesVisible = false; view.ActiveViewport.WorldAxesVisible = false;
        Rhino.ApplicationSettings.AppearanceSettings.ViewportBackgroundColor = Color.White; Rhino.ApplicationSettings.AppearanceSettings.SelectedObjectColor = Color.FromArgb(230, 0, 150); Rhino.ApplicationSettings.AppearanceSettings.GridThinLineColor = Color.FromArgb(236, 240, 244); Rhino.ApplicationSettings.AppearanceSettings.GridThickLineColor = Color.FromArgb(222, 228, 235);
    }
    private static void Camera()
    {
        view.ActiveViewport.SetCameraLocations(new Point3d(6, 2.5, 3.2), new Point3d(-9, -17, 13)); view.ActiveViewport.Camera35mmLensLength = 45;
        view.ActiveViewport.ZoomBoundingBox(new BoundingBox(.2, 0, -.2, 11.8, 5, 8.8));
    }
    private static void Shot(string step, params string[] numbers)
    {
        string name = (count++).ToString("000") + "_model.png"; doc.Views.Redraw(); RhinoApp.Wait();
        using (Bitmap b = view.CaptureToBitmap(new Size(1920, 850))) b.Save(Path.Combine(folder, name), ImageFormat.Png);
        shots.Add("{\"kind\":\"model\",\"file\":" + Q(name) + ",\"step\":" + Q(step) + ",\"numbers\":[" + string.Join(",", numbers.Select(Q)) + "]}");
    }
    private static void FormShot(Form f, string step, Control target = null)
    {
        for (int k = 0; k < 4; k++) { Application.DoEvents(); Thread.Sleep(15); }
        string name = (count++).ToString("000") + "_form.png";
        using (Bitmap b = new Bitmap(f.Width, f.Height)) { f.DrawToBitmap(b, new System.Drawing.Rectangle(0, 0, f.Width, f.Height)); b.Save(Path.Combine(folder, name), ImageFormat.Png); }
        string at = "null"; if (target != null) { var r = target.RectangleToScreen(target.ClientRectangle); at = "[" + (r.X - f.Left) + "," + (r.Y - f.Top) + "," + r.Width + "," + r.Height + "]"; }
        shots.Add("{\"kind\":\"form\",\"file\":" + Q(name) + ",\"step\":" + Q(step) + ",\"at\":" + at + ",\"title\":" + Q(f.Text) + ",\"controls\":" + ControlMap.Of(f) + "}");
    }
    /// <summary>The window with a list open: DrawToBitmap leaves an open list out, so its lines are drawn under the box, the chosen one blue.</summary>
    private static void ListShot(Form f, string step, ComboBox c, int choose)
    {
        for (int k = 0; k < 4; k++) { Application.DoEvents(); Thread.Sleep(15); }
        string name = (count++).ToString("000") + "_form.png"; var r = c.RectangleToScreen(c.ClientRectangle); r.Offset(-f.Left, -f.Top); int row = Math.Max(20, c.ItemHeight + 5), n = c.Items.Count, wide = Math.Max(r.Width, c.Items.Cast<object>().Max(i => TextRenderer.MeasureText(c.GetItemText(i), c.Font).Width) + 12); var at = new System.Drawing.Rectangle(r.X, r.Bottom + 1 + row * choose, wide, row);
        using (Bitmap b = new Bitmap(f.Width, f.Height))
        {
            f.DrawToBitmap(b, new System.Drawing.Rectangle(0, 0, f.Width, f.Height));
            using (Graphics g = Graphics.FromImage(b))
            {
                var box = new System.Drawing.Rectangle(r.X, r.Bottom + 1, wide, row * n + 2); g.FillRectangle(Brushes.White, box);
                for (int i = 0; i < n; i++) { var q = new System.Drawing.Rectangle(box.X + 1, box.Y + 1 + row * i, wide - 2, row); if (i == choose) using (var blue = new SolidBrush(Color.FromArgb(0, 90, 200))) g.FillRectangle(blue, q); { g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit; g.DrawString(c.GetItemText(c.Items[i]), c.Font, i == choose ? Brushes.White : Brushes.Black, q.X + 4, q.Y + (q.Height - c.Font.GetHeight(g)) / 2); }   /* TextRenderer smears on a picture */ }
                g.DrawRectangle(Pens.DimGray, box);
            }
            b.Save(Path.Combine(folder, name), ImageFormat.Png);
        }
        shots.Add("{\"kind\":\"form\",\"file\":" + Q(name) + ",\"step\":" + Q(step) + ",\"at\":[" + at.X + "," + at.Y + "," + at.Width + "," + at.Height + "],\"title\":" + Q(f.Text) + ",\"controls\":" + ControlMap.Of(f) + "}");
    }
    private static void Page(Form f, string title) { TabControl t = (TabControl)Get(f, "Tabs"); t.SelectedTab = t.TabPages.Cast<TabPage>().First(p => p.Text == title); Application.DoEvents(); }
    private static IEnumerable<Control> All(Control c) { foreach (Control k in c.Controls) { yield return k; foreach (Control d in All(k)) yield return d; } }
    private static Button ButtonOf(Control f, string text) { return All(f).OfType<Button>().First(b => b.Text == text); }
    private static object Get(object o, string field)
    {
        for (Type t = o.GetType(); t != null; t = t.BaseType) { FieldInfo i = t.GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public); if (i != null) return i.GetValue(o); }
        throw new MissingFieldException(o.GetType().Name, field);
    }
    private static Field F(Form f, string field) { return (Field)Get(f, field); }

    /// <summary>What to do with a window that a click in drive() opens.</summary>
    private static Action<Form> inner;
    /// <summary>Runs something that shows dialogs; drive is called once per new dialog. A message box is a dialog of Windows, not a Form: it is closed with Enter.</summary>
    private static void Drive(Action run, Action<Form> drive)
    {
        var seen = new HashSet<Form>(); Exception bad = null; bool busy = false; DateTime end = DateTime.Now.AddSeconds(60);
        using (var t = new System.Windows.Forms.Timer { Interval = 120 })
        {
            t.Tick += delegate
            {
                IntPtr box = FindBox(); if (box != IntPtr.Zero) { PostMessage(box, 0x0111, (IntPtr)1, IntPtr.Zero); PostMessage(box, 0x0111, (IntPtr)2, IntPtr.Zero); return; }      // also while drive() waits in a click
                Form said = busy ? Application.OpenForms.Cast<Form>().LastOrDefault(x => x.Visible && x.Modal && x.GetType().Name == "ResultForm" && !seen.Contains(x)) : null;      // what a click in drive() reports
                if (said != null) { seen.Add(said); FormShot(said, "said"); said.Close(); return; }
                if (busy && inner != null) { Form w = Application.OpenForms.Cast<Form>().LastOrDefault(x => x.Visible && x.Modal && !seen.Contains(x)); if (w != null) { seen.Add(w); try { inner(w); } catch (Exception ex) { bad = ex; w.Close(); } } return; }
                if (busy) return; busy = true;
                try
                {
                    Form f = Application.OpenForms.Cast<Form>().LastOrDefault(x => x.Visible && x.Modal && !seen.Contains(x)); if (f == null) { if (DateTime.Now > end) foreach (Form x in Application.OpenForms.Cast<Form>().Where(x => x.Modal).ToList()) x.Close(); return; }
                    seen.Add(f); drive(f);
                }
                catch (Exception ex) { bad = ex; foreach (Form x in Application.OpenForms.Cast<Form>().Where(x => x.Modal).ToList()) x.Close(); }
                finally { busy = false; }
            };
            t.Start(); run(); t.Stop();
        }
        if (bad != null) throw bad;
    }
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] private static extern int GetWindowText(IntPtr h, System.Text.StringBuilder s, int n);
    private static readonly int me = System.Diagnostics.Process.GetCurrentProcess().Id;
    private static IntPtr FindBox()
    {
        for (IntPtr h = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "#32770", null); h != IntPtr.Zero; h = FindWindowEx(IntPtr.Zero, h, "#32770", null))
        {
            int pid; GetWindowThreadProcessId(h, out pid); if (pid != me || !IsWindowVisible(h)) continue;
            var s = new System.Text.StringBuilder(200); GetWindowText(h, s, 200); if (s.ToString().StartsWith("Ax")) { log.WriteLine("      box: " + s); return h; }
        }
        return IntPtr.Zero;
    }
    private static void Command(Rhino.Commands.Command c, Action<Form> drive)
    {
        MethodInfo m = c.GetType().GetMethod("RunCommand", BindingFlags.Instance | BindingFlags.NonPublic);
        Drive(() => { object r = m.Invoke(c, new object[] { doc, Rhino.Commands.RunMode.Interactive }); log.WriteLine("      " + c.EnglishName + ": " + r); }, drive ?? (f => { }));
        doc.Objects.UnselectAll();
    }

    // ---- the building -------------------------------------------------------------------------------------------
    private sealed class Building { public List<Guid> Feet = new List<Guid>(), Columns = new List<Guid>(), Long = new List<Guid>(), Cross = new List<Guid>(), Slabs = new List<Guid>(), Roof = new List<Guid>(); public IEnumerable<Guid> All { get { return Feet.Concat(Columns).Concat(Long).Concat(Cross).Concat(Slabs).Concat(Roof); } } }
    private static Building Make(bool tagged)
    {
        foreach (RhinoObject o in doc.Objects.ToList()) doc.Objects.Delete(o, true);
        if (VisualizeForm.Current != null) VisualizeForm.Current.Close();
        Building b = new Building(); Func<int, int, int, Point3d> p = (i, j, k) => new Point3d(6 * i, 5 * j, k == 0 ? 0 : k == 1 ? 3.6 : j == 0 ? 6.6 : 8.0);
        for (int i = 0; i < 3; i++) for (int j = 0; j < 2; j++) { b.Feet.Add(doc.Objects.AddPoint(p(i, j, 0))); for (int k = 0; k < 2; k++) b.Columns.Add(doc.Objects.AddLine(p(i, j, k), p(i, j, k + 1))); }
        for (int k = 1; k < 3; k++) { for (int i = 0; i < 2; i++) for (int j = 0; j < 2; j++) b.Long.Add(doc.Objects.AddLine(p(i, j, k), p(i + 1, j, k))); for (int i = 0; i < 3; i++) b.Cross.Add(doc.Objects.AddLine(p(i, 0, k), p(i, 1, k))); }
        for (int k = 1; k < 3; k++) for (int i = 0; i < 2; i++) (k == 1 ? b.Slabs : b.Roof).Add(doc.Objects.AddSurface(NurbsSurface.CreateFromCorners(p(i, 0, k), p(i + 1, 0, k), p(i + 1, 1, k), p(i, 1, k))));
        if (tagged)
        {
            Tag(b.Feet, AxGeomKind.Point, new[] { AxKeys.Support, "fixed" });
            Tag(b.Columns, AxGeomKind.Line, new[] { AxKeys.Type, "Beam", AxKeys.Material, "S355", AxKeys.Section, "HEA200" });
            Tag(b.Long, AxGeomKind.Line, new[] { AxKeys.Type, "Beam", AxKeys.Material, "S355", AxKeys.Section, "IPE300" });
            Tag(b.Cross, AxGeomKind.Line, new[] { AxKeys.Type, "Beam", AxKeys.Material, "S355", AxKeys.Section, "IPE300" });
            Tag(b.Slabs, AxGeomKind.Domain, new[] { AxKeys.FeType, "Shell", AxKeys.Material, "C30/37", AxKeys.Thickness, "0.2" }, AxKeys.DistLoad, "LC=Dead; sys=Global; q=0,0,-2.5");
            Tag(b.Roof, AxGeomKind.Domain, new[] { AxKeys.FeType, "OneWayLoadPanel", AxKeys.SpanDirection, "auto" }, AxKeys.DistLoad, "LC=Snow; sys=Global; q=0,0,-0.8");
        }
        foreach (Guid i in b.All)
        {
            RhinoObject o = doc.Objects.FindId(i); ObjectAttributes a = o.Attributes.Duplicate(); a.ColorSource = ObjectColorSource.ColorFromObject; a.WireDensity = -1;
            a.ObjectColor = b.Slabs.Contains(i) ? Color.FromArgb(190, 206, 222) : b.Roof.Contains(i) ? Color.FromArgb(214, 232, 247) : b.Feet.Contains(i) ? Color.FromArgb(216, 103, 18) : Color.FromArgb(0, 84, 160); a.PlotWeightSource = ObjectPlotWeightSource.PlotWeightFromObject; a.PlotWeight = 1;
            doc.Objects.ModifyAttributes(i, a, true);
        }
        Camera(); doc.Objects.UnselectAll(); return b;
    }
    private static void Tag(IEnumerable<Guid> ids, AxGeomKind kind, string[] scalars, string family = null, params string[] rows)
    {
        AttrEdit e = new AttrEdit(); for (int i = 0; i < scalars.Length; i += 2) e.Scalars[scalars[i]] = scalars[i + 1]; if (family != null) e.Families[family] = rows.ToList();
        AttrWriter.ApplyEdit(doc, ids.Select(i => doc.Objects.FindId(i)), e, kind); AxLibrary lib = AxLibrary.Load(doc); for (int i = 0; i < scalars.Length; i += 2) { if (scalars[i] == AxKeys.Material) lib.EnsureMaterial(scalars[i + 1]); if (scalars[i] == AxKeys.Section) lib.EnsureSection(scalars[i + 1]); } lib.Save(doc);
    }
    private static List<RhinoObject> Live() { return doc.Objects.Where(o => !o.IsDeleted).ToList(); }
    private static void Pick(IEnumerable<Guid> ids) { doc.Objects.UnselectAll(); foreach (Guid i in ids) doc.Objects.Select(i, true); }
    private static string Attr(Guid id, string key) { return AttrReader.GetAttribute(doc.Objects.FindId(id), key); }
    private static List<string> Rows(Guid id, string family) { return AttrReader.GetAttributeList(doc.Objects.FindId(id), family); }
    private static void Overlay(bool on, string load = null)
    {
        if (on != (VisualizeForm.Current != null)) VisualizeForm.Toggle(); if (!on) return;
        VisualizeForm f = VisualizeForm.Current; f.StartPosition = FormStartPosition.Manual; f.Location = new System.Drawing.Point(-4000, 0); for (int i = 0; i < 6; i++) { RhinoApp.Wait(); Application.DoEvents(); Thread.Sleep(40); }
        List<TrackBar> size = All(f).OfType<TrackBar>().ToList(); size[0].Value = 170; size[1].Value = 220; All(f).OfType<NumericUpDown>().First().Value = 13;
        Tick(f, "Element info", false); if (load != null) { ComboBox c = (ComboBox)Get(f, "caseBox"); if (c.Items.Contains(load)) c.SelectedItem = load; }
        RhinoApp.Wait();
    }
    private static CheckBox Tick(Form f, string start, bool on) { CheckBox c = All(f).OfType<CheckBox>().First(x => x.Text.StartsWith(start)); c.Checked = on; return c; }
    private static void Cell(Form f, int gridIndex, string column, string value)
    {
        LoadGrid g = All(f).OfType<LoadGrid>().ElementAt(gridIndex); DataGridView d = (DataGridView)Get(g, "grid"); DataGridViewCell c = d.Rows[d.Rows.Count - 1].Cells[column]; d.CurrentCell = c; d.EndEdit(); c.Value = value;
    }

    // ---- scenes -------------------------------------------------------------------------------------------------
    private static void Points()
    {
        Building b = Make(false); Shot("geometry"); Pick(b.Feet); Shot("select");
        Command(new AxPointCommand(), f =>
        {
            FormShot(f, "open"); ComboBox c = (ComboBox)Get(F(f, "support"), "preset"); ListShot(f, "support", c, 2); c.SelectedIndex = 4; FormShot(f, "custom"); c.SelectedIndex = 2; FormShot(f, "fixed"); Page(f, "Loads"); Button add = ButtonOf(f, "+ Add"); FormShot(f, "loads", add); add.PerformClick(); FormShot(f, "load-row"); ButtonOf(f, "Remove").PerformClick();
            Page(f, "Support"); Button ok = ButtonOf(f, "Apply"); FormShot(f, "apply", ok); ok.PerformClick();
        });
        Overlay(true); Shot("result"); Check(b.Feet.All(i => Attr(i, AxKeys.Support) == "fixed"), "six fixed supports: " + Attr(b.Feet[0], AxKeys.Support));
    }
    private static void Lines()
    {
        Building b = Make(false); Shot("geometry"); Pick(b.Columns); Shot("select");
        Command(new AxLineCommand(), f =>
        {
            FormShot(f, "open"); ComboBox t = ((ComboField)F(f, "type")).Combo; ListShot(f, "type", t, 0); ComboBox s = ((ComboField)F(f, "section")).Combo; s.Text = "HEA200"; FormShot(f, "section", s); Button ok = ButtonOf(f, "Apply"); FormShot(f, "apply", ok); ok.PerformClick();
        });
        Pick(b.Long.Concat(b.Cross)); Shot("select-beams");
        Command(new AxLineCommand(), f =>
        {
            ComboBox r = (ComboBox)Get(F(f, "release"), "preset"); ListShot(f, "release", r, 1); int was = r.SelectedIndex; r.SelectedIndex = 3; FormShot(f, "release-own"); r.SelectedIndex = was; FormShot(f, "more"); Page(f, "Support"); FormShot(f, "line-support"); Page(f, "Loads"); Button add = ButtonOf((Control)Get(f, "pageLoads"), "+ Add"); FormShot(f, "loads", add); add.PerformClick(); Cell(f, 0, "qz1", "-6"); FormShot(f, "load-row"); Page(f, "Parts"); FormShot(f, "parts"); Page(f, "Loads");
            Button ok = ButtonOf(f, "Apply"); FormShot(f, "apply2", ok); ok.PerformClick();
        });
        string row = Rows(b.Long[0], AxKeys.DistLoad).FirstOrDefault() ?? ""; string lc = row.Contains("LC=") ? row.Split(';')[0].Replace("LC=", "").Trim() : null;
        Overlay(true, lc); Shot("result", "Beam load=6 kN/m");
        Check(b.Columns.All(i => Attr(i, AxKeys.Section) == "HEA200" && Attr(i, AxKeys.Type) == "Beam"), "columns are HEA200 beams"); Check(b.Long.All(i => Attr(i, AxKeys.Section) == "IPE300"), "beams are IPE300: " + Attr(b.Long[0], AxKeys.Section)); Check(row.Contains("-6"), "the line load is stored: " + row);
        Overlay(false); Pick(b.Columns.Concat(b.Long)); Shot("mixed"); Command(new AxLineCommand(), f => { FormShot(f, "varies"); f.Close(); }); Check(Attr(b.Columns[0], AxKeys.Section) == "HEA200", "closing the window changes nothing");
    }
    private static void Domains()
    {
        Building b = Make(true); foreach (Guid i in b.Slabs.Concat(b.Roof)) AttrWriter.ClearAxAttributes(doc, new[] { doc.Objects.FindId(i) }); Shot("geometry"); Pick(b.Slabs); Shot("select");
        Command(new AxDomainCommand(), f =>
        {
            FormShot(f, "open"); ListShot(f, "type", ((ComboField)F(f, "feType")).Combo, 0); ((TextField)F(f, "thickness")).Assign("0.2"); FormShot(f, "thickness", F(f, "thickness").Control); FormShot(f, "more"); Page(f, "Loads"); Button add = ButtonOf((Control)Get(f, "pageLoads"), "+ Add"); add.PerformClick(); Cell(f, 0, "qz", "-2.5"); FormShot(f, "load-row", add); Button ok = ButtonOf(f, "Apply"); FormShot(f, "apply", ok); ok.PerformClick();
        });
        Pick(b.Roof); Shot("select-roof");
        Command(new AxDomainCommand(), f =>
        {
            ComboBox c = ((ComboField)F(f, "feType")).Combo; ListShot(f, "panel", c, Array.IndexOf(AxSchema.SurfaceTypes, AxSchema.OneWayLoadPanel)); c.SelectedIndex = Array.IndexOf(AxSchema.SurfaceTypes, AxSchema.OneWayLoadPanel); RadioButton y = All(f).OfType<RadioButton>().First(r => r.Text == "Global Y"); y.Checked = true; FormShot(f, "span", y); FormShot(f, "strips"); c.SelectedIndex = Array.IndexOf(AxSchema.SurfaceTypes, AxSchema.LoadPanel); FormShot(f, "two-way"); c.SelectedIndex = Array.IndexOf(AxSchema.SurfaceTypes, AxSchema.OneWayLoadPanel); y.Checked = true;
            Page(f, "Loads"); ButtonOf((Control)Get(f, "pageLoads"), "+ Add").PerformClick(); Cell(f, 0, "qz", "-0.8"); Button ok = ButtonOf(f, "Apply"); FormShot(f, "apply2", ok); ok.PerformClick();
        });
        Overlay(true, "Dead"); Shot("result"); Check(b.Slabs.All(i => Attr(i, AxKeys.FeType) == "Shell" && Attr(i, AxKeys.Thickness) == "0.2"), "slabs are 200 mm shells: " + Attr(b.Slabs[0], AxKeys.FeType) + " " + Attr(b.Slabs[0], AxKeys.Thickness)); Check(b.Roof.All(i => Attr(i, AxKeys.FeType) == "OneWayLoadPanel"), "roof is one-way load panels, span " + Attr(b.Roof[0], AxKeys.SpanDirection));
    }
    /// <summary>What a line can be: the window for each type. Closed without a change.</summary>
    private static void Types()
    {
        Building b = Make(true); Shot("model"); Pick(new[] { b.Cross[0] }); Shot("select");
        Command(new AxLineCommand(), f =>
        {
            ComboBox t = ((ComboField)F(f, "type")).Combo; ListShot(f, "list", t, 0);
            foreach (string k in new[] { AxSchema.Rib, AxSchema.Truss, AxSchema.Spring, AxSchema.RigidLink, AxSchema.NodeLink }) { t.SelectedIndex = Array.IndexOf(AxSchema.LineTypes, k); if (k == AxSchema.Rib || k == AxSchema.Truss) Page(f, "Member"); else Page(f, "Spring / link"); FormShot(f, k.ToLowerInvariant()); } f.Close();
        });
        Check(Attr(b.Cross[0], AxKeys.Type) == "Beam", "closing the window changes nothing");
    }
    /// <summary>A line hinge between two slabs, on a copy of the edge.</summary>
    private static void Hinge()
    {
        Building b = Make(true); foreach (Guid i in b.Cross.Skip(1).Take(1).Concat(b.Roof)) doc.Objects.Delete(i, true); Shot("model"); Type e = typeof(AxLineCommand).Assembly.GetType("AxisBridge.Commands.EdgeHinges"); Curve edge = new LineCurve(new Point3d(6, 0, 3.6), new Point3d(6, 5, 3.6)); RhinoObject h = (RhinoObject)e.GetMethod("AddHingeCurve").Invoke(null, new object[] { doc, edge }); Pick(new[] { h.Id }); Shot("edge");
        Command(new AxLineCommand(), f => { FormShot(f, "open"); Button p = ButtonOf(f, "Presets..."); FormShot(f, "stiffness", p); FormShot(f, "domains"); Button ok = ButtonOf(f, "Apply"); FormShot(f, "apply", ok); ok.PerformClick(); });
        Overlay(true, "Dead"); Tick(VisualizeForm.Current, "Load arrows", false); Tick(VisualizeForm.Current, "Element info", true); Shot("result"); Check(Attr(h.Id, AxKeys.Type) == AxSchema.EdgeHinge, "the edge is a hinge: " + Attr(h.Id, AxKeys.Stiffness));
    }
    private static void Library()
    {
        Make(true); Overlay(true, "Dead"); Shot("model");
        Command(new AxLibraryCommand(), f =>
        {
            TabControl t = All(f).OfType<TabControl>().First(); FormShot(f, "materials", All(t.TabPages[0]).OfType<Button>().First()); t.SelectedIndex = 1; FormShot(f, "sections", All(t.TabPages[1]).OfType<Button>().First()); Button cat = ButtonOf(t.TabPages[1], "From AxisVM catalog..."); FormShot(f, "catalog", cat); inner = w =>
            {
                FormShot(w, "catalog-open"); TextBox q = All(w).OfType<TextBox>().First(); q.Text = "hea300"; for (int k = 0; k < 30; k++) { Application.DoEvents(); Thread.Sleep(30); } FormShot(w, "catalog-search", q); ButtonOf(w, "Tick all shown").PerformClick(); Button go = All(w).OfType<Button>().First(x => x.Text.StartsWith("Add")); FormShot(w, "catalog-add", go); w.Close();
            }; cat.PerformClick(); inner = null;
            t.SelectedIndex = 2; DataGridView g = (DataGridView)Get(f, "gridLc"); if (!g.Rows.Cast<DataGridViewRow>().Any(r => (string)r.Cells[0].Value == "Wind Y")) g.Rows.Add("Wind Y", "Across the hall"); FormShot(f, "cases", All(t.TabPages[2]).OfType<Button>().First()); Button ok = ButtonOf(f, "OK"); FormShot(f, "ok", ok); ok.PerformClick();
        });
        Check(AxLibrary.Load(doc).LoadCaseNames().Contains("Wind Y"), "the new load case is saved in the file"); Shot("result");
    }
    private static void Visualize()
    {
        Make(true); Shot("model"); Overlay(true, "Dead"); Form f = VisualizeForm.Current; FormShot(f, "open"); Tick(f, "Load arrows", false); Shot("supports"); Tick(f, "Load arrows", true); Panel page = All(f).OfType<FlowLayoutPanel>().First(q => q.AutoScroll); page.ScrollControlIntoView(All(f).OfType<NumericUpDown>().First()); FormShot(f, "loads", (Control)Get(f, "caseBox")); page.ScrollControlIntoView(All(f).OfType<CheckedListBox>().First()); Shot("dead", "Load case=Dead");
        ((ComboBox)Get(f, "caseBox")).SelectedItem = "Snow"; Shot("snow", "Load case=Snow"); Tick(f, "Load arrows", false); CheckBox info = Tick(f, "Element info", true); FormShot(f, "info", info); Shot("info"); CheckedListBox types = All(f).OfType<CheckedListBox>().First(); page.ScrollControlIntoView(types); FormShot(f, "types", types); int n = Live().Count; Overlay(false); Check(Live().Count == n && n == 6 + 12 + 8 + 6 + 4, "the overlay adds nothing to the model: " + n + " objects"); Shot("off");
    }
    private static void Pickup()
    {
        Building b = Make(true); Tag(new[] { b.Long[0] }, AxGeomKind.Line, new[] { AxKeys.Section, "IPE400" }); Overlay(true, "Dead"); Tick(VisualizeForm.Current, "Element info", true); Tick(VisualizeForm.Current, "Load arrows", false); Shot("model"); Pick(new[] { b.Long[0] }); Shot("source"); doc.Objects.UnselectAll();
        RhinoObject src = doc.Objects.FindId(b.Long[0]); Dictionary<string, string> a = AttrReader.GetAxAttributes(src); List<AxPickup.Group> chosen = null;
        using (var form = new PickupForm("this beam", AxGeomKind.Line, a)) Drive(() => { if (form.ShowDialog() == DialogResult.OK) chosen = form.Chosen; }, f => { FormShot(f, "tick"); Button ok = ButtonOf(f, "Pick targets"); FormShot(f, "pick", ok); ok.PerformClick(); });
        Pick(b.Long.Skip(1)); Shot("targets"); int n = AxPickup.Apply(doc, src, b.Long.Skip(1).Select(i => doc.Objects.FindId(i)).ToList(), chosen); doc.Objects.UnselectAll(); Overlay(false); Overlay(true, "Dead"); Tick(VisualizeForm.Current, "Element info", true); RhinoApp.Wait(); Shot("result", "Changed=" + n + " beams"); Check(b.Long.All(i => Attr(i, AxKeys.Section) == "IPE400") && b.Cross.All(i => Attr(i, AxKeys.Section) == "IPE300"), "the section is copied onto the picked beams only");
    }
    private static void Tidy()
    {
        Building b = Make(true); Shot("before", "Layers=" + doc.Layers.Count(l => !l.IsDeleted)); Command(new AxLayerTidyUpCommand(), null); List<string> layers = Live().Select(o => doc.Layers[o.Attributes.LayerIndex].FullPath).Distinct().ToList(); foreach (string l in layers) log.WriteLine("      " + l);
        Shot("after", "Layers used=" + layers.Count); Check(layers.All(l => l.StartsWith("AxLayer")) && layers.Count >= 5, "every object is in the AxLayer tree, " + layers.Count + " layers");
        foreach (Guid i in b.Cross.Skip(3).ToList()) doc.Objects.Transform(i, Transform.Translation(0, 0, 0), false); List<Guid> copies = b.Long.Skip(4).Select(i => doc.Objects.Transform(i, Transform.Translation(0, 0, 1.6), false)).ToList(); Pick(copies); Shot("copied");
        Func<int> twins = () => Live().Select(o => AttrReader.GetAttribute(o, AxKeys.Guid)).Where(g => !string.IsNullOrEmpty(g)).GroupBy(g => g).Count(g => g.Count() > 1); int before = twins(); doc.Objects.UnselectAll(); Command(new AxUpdateGuidCommand(), null); Check(before > 0 && twins() == 0, "copies get their own id: " + before + " shared before, " + twins() + " after"); Shot("guid", "Shared ids=" + twins());
        Pick(copies); Command(new AxClearCommand(), null); Check(copies.All(i => !AxClassify.HasAnyAxAttribute(doc.Objects.FindId(i)) || !AxClassify.IsTagged(AttrReader.GetAxAttributes(doc.Objects.FindId(i)))), "AxClear takes the attributes off"); Overlay(true, "Dead"); Shot("cleared");
    }
    private static void Export()
    {
        Building b = Make(true); Overlay(true, "Dead"); Shot("model", "Members=" + (b.Columns.Count + b.Long.Count + b.Cross.Count), "Surfaces=" + (b.Slabs.Count + b.Roof.Count)); string file = Path.Combine(@"C:\Temp\Toolbox demo", "Building.json"); Directory.CreateDirectory(Path.GetDirectoryName(file));
        ExportResult r = ModelExporter.Export(doc, file, false, false); foreach (string w in r.Warnings) log.WriteLine("      warning: " + w); Check(r.PointCount == 6 && r.LineCount == 26 && r.DomainCount == 4 && r.Warnings.Count == 0, "exported " + r.PointCount + " points, " + r.LineCount + " lines, " + r.DomainCount + " surfaces, " + r.Warnings.Count + " warnings"); Shot("exported", "Points=" + r.PointCount, "Lines=" + r.LineCount, "Surfaces=" + r.DomainCount);
    }
    private static readonly string Link = @"C:\Temp\Toolbox demo\Building.axlink.json", Saved = @"C:\Temp\Toolbox demo\Building.3dm";
    private static void LinkSend()
    {
        Make(true); if (File.Exists(Link)) File.Delete(Link); Overlay(true, "Dead"); Shot("model"); AxLinkSync.SetLinkPath(doc, Link);
        Command(new AxLinkCommand(), f => { FormShot(f, "open", (Control)Get(f, "path")); Button s = ButtonOf(f, "Send to AxisVM"); FormShot(f, "send", s); s.PerformClick(); FormShot(f, "sent"); f.Close(); });
        Check(File.Exists(Link), "the link file is written"); Overlay(false); doc.WriteFile(Saved, new Rhino.FileIO.FileWriteOptions()); Check(File.Exists(Saved), "the Rhino file is saved");
    }
    /// <summary>Results of the building come back: a file with made-up values, but real object ids, in metres and in millimetres.</summary>
    private static void ResultsBack()
    {
        foreach (bool mm in new[] { false, true })
        {
            Building b = Make(true); Camera(); double k = mm ? 1000 : 1;
            var model = new List<ResultElement>(); int id = 1;
            ResultCase q = new ResultCase { Id = 1, Name = "Imposed" }, w = new ResultCase { Id = 2, Name = "Wind x" };
            ResultTable my = new ResultTable { Kind = ResultKind.Find("line_forces"), Case = q }, my2 = new ResultTable { Kind = my.Kind, Case = w }, rz = new ResultTable { Kind = ResultKind.Find("nodal_reactions"), Case = q }, mx = new ResultTable { Kind = ResultKind.Find("surface_forces"), Case = q };
            foreach (Guid g in b.Long.Concat(b.Cross))
            {
                Curve c = ((CurveObject)doc.Objects.FindId(g)).CurveGeometry; Point3d s = c.PointAtStart, e = c.PointAtEnd; double l = s.DistanceTo(e);
                ResultElement x = new ResultElement { What = "line", Id = id++, Type = "Beam", Material = "S355", Section = "IPE300", LocalZ = new double[] { 0, 0, 1 } }; x.Rhino.Add(g.ToString("D")); x.Points.Add(new[] { s.X, s.Y, s.Z }); x.Points.Add(new[] { e.X, e.Y, e.Z }); model.Add(x);
                for (int i = 0; i <= 10; i++) { double u = i / 10.0; Point3d at = s + (e - s) * u; foreach (ResultTable t in new[] { my, my2 }) t.Rows.Add(new ResultRow { Element = x, At = "x = " + N(u * l) + " m", Point = new[] { at.X, at.Y, at.Z }, Values = new[] { 0, 0, 0, 0, -(t == my ? 10 : 6) * l * l / 2 * u * (1 - u), 0 } }); }
            }
            foreach (Guid g in b.Feet) { Point3d f = ((PointObject)doc.Objects.FindId(g)).PointGeometry.Location; ResultElement x = new ResultElement { What = "node", Id = id++, Type = "Node" }; x.Rhino.Add(g.ToString("D")); x.Points.Add(new[] { f.X, f.Y, f.Z }); rz.Rows.Add(new ResultRow { Element = x, At = "support", Point = x.Points[0], Values = new double[] { 0, 0, f.X > 3 && f.X < 9 ? -180 : -90, 0, 0, 0 } }); }
            foreach (Guid g in b.Slabs)
            {
                Surface sf = ((BrepObject)doc.Objects.FindId(g)).BrepGeometry.Surfaces[0]; sf.SetDomain(0, new Interval(0, 1)); sf.SetDomain(1, new Interval(0, 1));
                for (int i = 0; i < 12; i++) for (int j = 0; j < 10; j++)
                {
                    double u = (i + .5) / 12, v = (j + .5) / 10; ResultElement x = new ResultElement { What = "surface", Id = id++, Domain = 1, Type = "Shell", Material = "C30/37", Thickness = .2 }; x.Rhino.Add(g.ToString("D"));
                    foreach (double[] c in new[] { new double[] { 0, 0 }, new double[] { 1, 0 }, new double[] { 1, 1 }, new double[] { 0, 1 } }) { Point3d p = sf.PointAt((i + c[0]) / 12, (j + c[1]) / 10); x.Points.Add(new[] { p.X, p.Y, p.Z }); }
                    mx.Rows.Add(new ResultRow { Element = x, At = "centre", Values = new double[] { 0, 0, 0, 40 * u * (1 - u) * v * (1 - v) * 4, 0, 0, 0, 0 } });
                }
            }
            string file = Path.Combine(folder, "Building" + (mm ? " mm" : "") + ResultFile.Extension); ResultFile.Write(file, "Building", "AxisVM", model, null, new[] { my, my2, rz, mx });
            if (mm) { doc.AdjustModelUnitSystem(UnitSystem.Millimeters, true); view.ActiveViewport.ZoomExtents(); }
            doc.Strings.SetString("AxisBridge.ResultsPath", file);
            Command(new AxResultsCommand(), null);
            Form form = Application.OpenForms.Cast<Form>().FirstOrDefault(f => f.Text == "Results"); Check(form != null, "AxResults opens the window" + (mm ? " in a file in millimetres" : "")); if (form == null) return;
            Action<string, string, string> show = (kind, of, part) => { form.GetType().GetMethod("Show", new[] { typeof(string), typeof(string), typeof(string) }).Invoke(form, new object[] { kind, of, part }); };
            CheckBox paint = All(form).OfType<CheckBox>().First(c => c.Text.StartsWith("Colour the model")); paint.Checked = true;
            show("line_forces", "Imposed", "My"); FormShot(form, "Every result of AxisVM, in Rhino"); Shot("Moments on the Rhino model");
            object conduit = form.GetType().Assembly.GetType("AxisBridge.Results.ResultsWindow").GetField("conduit", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null); BoundingBox box = (BoundingBox)Get(conduit, "box");
            Check(Math.Abs(box.Max.X - 12 * k) < .01 * k && box.Max.Z > 7.9 * k && box.Max.Z < 8.1 * k, "the picture lies on the model (" + N(box.Max.X) + ", " + N(box.Max.Z) + " " + doc.ModelUnitSystem + ")");
            show("nodal_reactions", "Imposed", "Rz"); Shot("Reactions"); show("surface_forces", "Imposed", "mx"); FormShot(form, "Bending of the slabs"); Shot("Bending of the slabs");
            show("line_forces", "Largest of all load cases", "My"); show("line_forces", "Smallest of all load cases", "My");
            DataGridView grid = All(form).OfType<DataGridView>().First(); grid.ClearSelection(); grid.Rows[0].Selected = true; ButtonOf(form, "Select in Rhino").PerformClick();
            Check(doc.Objects.GetSelectedObjects(false, false).Select(o => o.Id).SequenceEqual(new[] { b.Long[0] }), "a row selects its Rhino object");
            CheckBox only = All(form).OfType<CheckBox>().First(c => c.Text.StartsWith("Only what")); only.Checked = true; Check(grid.RowCount == 11, "only the selected object: " + grid.RowCount + " rows"); only.Checked = false;
            form.Close(); Check(!(bool)conduit.GetType().GetProperty("Enabled").GetValue(conduit, null), "closing the window takes the colours away");
        }
    }

    /// <summary>The results AxisVM wrote for the building of rhino-link-send, on that same building.</summary>
    private static void ResultsFilm()
    {
        RhinoDoc.ActiveDoc.Modified = false; bool was; RhinoDoc d = RhinoDoc.Open(Saved, out was); doc = d ?? RhinoDoc.ActiveDoc; Look(); Camera(); Shot("before");
        string file = Path.Combine(Path.GetDirectoryName(Saved), "Building" + ResultFile.Extension); Check(File.Exists(file), "AxisVM wrote " + file); doc.Strings.SetString("AxisBridge.ResultsPath", file);
        Command(new AxResultsCommand(), null);
        Form form = Application.OpenForms.Cast<Form>().FirstOrDefault(f => f.Text == "Results"); Check(form != null, "AxResults opens the window"); if (form == null) return;
        Action<string, string, string> show = (kind, of, part) => { form.GetType().GetMethod("Show", new[] { typeof(string), typeof(string), typeof(string) }).Invoke(form, new object[] { kind, of, part }); };
        All(form).OfType<CheckBox>().First(c => c.Text.StartsWith("Colour the model")).Checked = true;
        show("line_forces", "Dead", "My"); FormShot(form, "window"); Shot("moments"); show("surface_forces", "Dead", "mx"); Shot("slab"); show("nodal_reactions", "Dead", "Rz"); Shot("supports"); show("displacements", "Dead", "eZ"); Shot("moved"); show("line_forces", "Dead", "My"); FormShot(form, "table"); DataGridView grid = All(form).OfType<DataGridView>().First(); grid.ClearSelection(); int line = 0; while (line < grid.Rows.Count - 1 && Convert.ToString(grid.Rows[line].Cells[0].Value) != "Line 64") line++; grid.Rows[line].Selected = true; grid.FirstDisplayedScrollingRowIndex = Math.Max(0, line - 2); Button sel = ButtonOf(form, "Select in Rhino"); FormShot(form, "pick-row", sel); sel.PerformClick(); CheckBox colour = All(form).OfType<CheckBox>().First(c => c.Text.StartsWith("Colour the model")); colour.Checked = false; Check(doc.Objects.GetSelectedObjects(false, false).Count() == 1, "Select in Rhino selects the member of the row"); Shot("picked"); colour.Checked = true; CheckBox only = All(form).OfType<CheckBox>().First(c => c.Text.StartsWith("Only what")); only.Checked = true; Application.DoEvents(); Check(grid.Rows.Count > 0, "only the selected member stays in the table"); FormShot(form, "only", only); form.Close(); doc.Objects.UnselectAll();
    }
    private static void LinkLoad()
    {
        RhinoDoc.ActiveDoc.Modified = false; bool open; RhinoDoc d = RhinoDoc.Open(Saved, out open); doc = d ?? RhinoDoc.ActiveDoc; Look(); Camera(); int before = Live().Count; Overlay(true, "Dead"); Tick(VisualizeForm.Current, "Element info", true); Shot("before");
        Command(new AxLinkCommand(), f => { FormShot(f, "status", ButtonOf(f, "Load from AxisVM")); ButtonOf(f, "Load from AxisVM").PerformClick(); FormShot(f, "done"); f.Close(); });
        Overlay(false); Overlay(true, "Dead"); Tick(VisualizeForm.Current, "Element info", true); Shot("after"); int heb = Live().Count(o => (AttrReader.GetAttribute(o, AxKeys.Section) ?? "").Replace(" ", "") == "IPE400"); Check(heb == 1, "the section changed in AxisVM arrives in Rhino: " + heb + " beam(s) IPE 400"); Check(Live().Count == before + 1, "the member drawn in AxisVM arrives in Rhino: " + before + " -> " + Live().Count);
        double top = Live().Select(o => o.Geometry.GetBoundingBox(true).Max.Z).Max(); log.WriteLine("      highest point " + N(top));
    }
}
