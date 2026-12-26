// The rig behind the how-to films and the live tool checks: it starts its OWN AxisVM (AxisVmDialogGuard), runs the installed
// add-on DLL's real Execute() with its real dialog, and saves a picture of the dialog and of the model at every step.
// A film is only as good as the run behind it, so each scene also asserts its result; a failed assertion fails the run.
//
// Output per scene folder: NNN_model.png / NNN_form.png and shots.json (order, step, control rectangles, numbers).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using AxisVM;

internal sealed class Rig
{
    [DllImport("user32.dll")] private static extern bool EnumThreadWindows(uint thread, EnumProc cb, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr h, StringBuilder s, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr h, StringBuilder s, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetDlgItemText(IntPtr h, int id, StringBuilder s, int max);
    [DllImport("user32.dll")] private static extern IntPtr GetDlgItem(IntPtr h, int id);
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    private delegate bool EnumProc(IntPtr h, IntPtr l);

    public readonly IAxisVMApplication App;
    public IAxisVMModel Model;
    public static string AddOns = @"C:\AXISVM X8\AddOns";
    public static int Failures, Passed;
    /// <summary>Texts of the message boxes the add-on showed during the last Run.</summary>
    public readonly List<string> Messages = new List<string>();

    private string folder;
    private int count;
    private readonly List<string> shots = new List<string>();

    public Rig(IAxisVMApplication app) { App = app; }

    // ---- checks -------------------------------------------------------------------------------------------------
    public static void Check(bool ok, string name)
    {
        Console.WriteLine((ok ? "PASS  " : "FAIL  ") + name);
        if (ok) Passed++; else Failures++;
    }
    public static void Near(double got, double want, double tol, string name)
    {
        Check(Math.Abs(got - want) <= tol, name + "  got " + F(got) + ", want " + F(want));
    }
    public static string F(double v) { return v.ToString("0.####", CultureInfo.InvariantCulture); }

    // ---- scenes -------------------------------------------------------------------------------------------------
    public void Begin(string root, string scene)
    {
        folder = Path.Combine(root, scene);
        if (Directory.Exists(folder)) foreach (string f in Directory.GetFiles(folder, "*.png")) File.Delete(f);
        Directory.CreateDirectory(folder);
        count = 0; shots.Clear();
        Console.WriteLine("== " + scene);
    }
    public void End() { File.WriteAllText(Path.Combine(folder, "shots.json"), "[\n" + string.Join(",\n", shots) + "\n]\n"); }

    private static string Q(string s) { return "\"" + (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", "\\n") + "\""; }

    /// <summary>The model window as AxisVM draws it. numbers: "name=value" lines shown beside the picture.</summary>
    public void Shot(string step, params string[] numbers)
    {
        string name = (count++).ToString("000") + "_model.png";
        string bmp = Path.Combine(folder, "tmp.bmp");
        // AxisVM paints on its own thread and saves the picture on the one of this call. Both at once leaves its OpenGL drawing broken for good.
        Thread.Sleep(400);
        try { Model.Windows.ReDraw(); } catch { }
        Thread.Sleep(700);
        int rc = Model.Windows.SaveWindowToBitmap(1, EWindowColourMode.wcmColour, bmp);
        Thread.Sleep(400);
        if (!File.Exists(bmp)) { Check(false, "picture of the model (" + rc + ")"); return; }
        using (Bitmap b = new Bitmap(bmp)) b.Save(Path.Combine(folder, name), ImageFormat.Png);
        File.Delete(bmp);
        shots.Add("{\"kind\":\"model\",\"file\":" + Q(name) + ",\"step\":" + Q(step) + ",\"numbers\":[" + string.Join(",", numbers.Select(Q)) + "]}");
    }

    /// <summary>The dialog as it is now; target = the control the pointer goes to.</summary>
    public void FormShot(Form f, string step, Control target = null)
    {
        for (int k = 0; k < 4; k++) { Application.DoEvents(); Thread.Sleep(15); }
        string name = (count++).ToString("000") + "_form.png";
        using (Bitmap b = new Bitmap(f.Width, f.Height))
        {
            f.DrawToBitmap(b, new Rectangle(0, 0, f.Width, f.Height));
            b.Save(Path.Combine(folder, name), ImageFormat.Png);
        }
        string at = "null";
        if (target != null)
        {
            Rectangle r = target.RectangleToScreen(target.ClientRectangle);
            at = "[" + (r.X - f.Left) + "," + (r.Y - f.Top) + "," + r.Width + "," + r.Height + "]";
        }
        shots.Add("{\"kind\":\"form\",\"file\":" + Q(name) + ",\"step\":" + Q(step) + ",\"at\":" + at + ",\"title\":" + Q(f.Text) + ",\"controls\":" + ControlMap.Of(f) + "}");
    }

    /// <summary>The report behind an open Report window, saved as PDF; make.py shows its pages.</summary>
    public void Page(Form report, string step, int page)
    {
        FieldInfo i = report.GetType().GetField("make", BindingFlags.Instance | BindingFlags.NonPublic); Delegate make = (Delegate)i.GetValue(report); object paper = make.DynamicInvoke(false);
        string name = (count++).ToString("000") + "_page.pdf"; object[] a = { Path.Combine(folder, name), null }; string made = (string)paper.GetType().GetMethod("Save").Invoke(paper, a);
        Check(made == (string)a[0] && File.Exists(made), "report as PDF " + a[1]);
        shots.Add("{\"kind\":\"page\",\"file\":" + Q(name) + ",\"step\":" + Q(step) + ",\"page\":" + page + ",\"title\":\"page\",\"controls\":[]}");
    }

    // ---- the add-on --------------------------------------------------------------------------------------------
    public static Control Field(Form f, string name)
    {
        for (Type t = f.GetType(); t != null; t = t.BaseType)
        {
            FieldInfo i = t.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (i != null) return (Control)i.GetValue(f);
        }
        throw new MissingFieldException(f.GetType().Name, name);
    }
    public static IEnumerable<Control> All(Control c) { foreach (Control k in c.Controls) { yield return k; foreach (Control x in All(k)) yield return x; } }

    public static MethodInfo Entry(string addon, string type)
    {
        Assembly a = Assembly.LoadFrom(Path.Combine(AddOns, addon + "Addon.dll"));
        return a.GetType("AxisVM_plugin.Functions." + type, true).GetMethod("Execute", BindingFlags.Static | BindingFlags.Public);
    }

    /// <summary>What to do with a window that a click in drive() opens.</summary>
    public Action<Form> Nested;

    /// <summary>Runs the add-on; drive is called once for each new dialog, inside its modal loop, and has to close it.</summary>
    public object Run(string addon, string type, Action<Form> drive)
    {
        Messages.Clear();
        HashSet<Form> seen = new HashSet<Form>();
        Exception error = null;
        bool busy = false;
        uint thread = GetCurrentThreadId();
        var timer = new System.Windows.Forms.Timer { Interval = 120 };
        timer.Tick += delegate
        {
            CloseMessage(thread);
            if (busy)
            {   // a click in drive() opened another window
                Form inner = Nested == null ? null : Application.OpenForms.Cast<Form>().LastOrDefault(f => f.Visible && f.Modal && !seen.Contains(f));
                if (inner != null) { seen.Add(inner); try { Nested(inner); } catch (Exception ex) { error = ex; inner.Close(); } }
                return;
            }
            foreach (Form f in Application.OpenForms.Cast<Form>().ToArray())
            {
                if (!f.Visible || !seen.Add(f)) continue;
                busy = true;
                try { if (f.GetType().Name == "ResultForm") { FormShot(f, "report", Field(f, "Ok")); f.Close(); } else drive(f); }   // every tool ends with this window
                catch (Exception ex) { error = ex; f.Close(); }
                finally { busy = false; }
                return;
            }
        };
        timer.Start();
        try
        {
            MethodInfo m = Entry(addon, type);
            object[] args = m.GetParameters().Length == 2 ? new object[] { App, 0 } : new object[] { App };
            object rc = m.Invoke(null, args);
            for (int k = 0; k < 10; k++) { Application.DoEvents(); Thread.Sleep(30); }      // a modeless result window
            if (error != null) throw new Exception("driving the dialog failed", error);
            return rc;
        }
        finally { timer.Stop(); timer.Dispose(); }
    }

    private void CloseMessage(uint thread)
    {
        EnumThreadWindows(thread, (h, l) =>
        {
            StringBuilder c = new StringBuilder(64), t = new StringBuilder(4096);
            GetClassName(h, c, 64);
            if (c.ToString() != "#32770") return true;
            GetDlgItemText(h, 0xFFFF, t, 4096);
            if (t.Length == 0) return true;
            Messages.Add(t.ToString());
            Console.WriteLine("      message: " + t.ToString().Replace("\r", "").Replace("\n", " | "));
            IntPtr ok = GetDlgItem(h, 1);
            if (ok == IntPtr.Zero) ok = GetDlgItem(h, 2);
            SendMessage(ok, 0x00F5, IntPtr.Zero, IntPtr.Zero);
            return false;
        }, IntPtr.Zero);
    }

    // ---- view --------------------------------------------------------------------------------------------------
    public void View(EView v, EDisplay d, double margin = 0.08)
    {
        Model.Windows.set_View(1, v);
        Model.Windows.set_Display(1, d);
        Model.FitInView();
        if (margin > 0)
        {
            RWorldRectangle r = new RWorldRectangle();
            if (Model.Windows.GetWorldRectangle(1, ref r) > 0)
            {
                double w = (r.Right - r.Left) * margin, h = (r.Top - r.Bottom) * margin;
                r.Left -= w; r.Right += w; r.Top += h; r.Bottom -= h;
                Model.Windows.SetWorldRectangle(1, ref r);
            }
        }
    }
    /// <summary>Changes the symbols, labels and switches of the window through one callback.</summary>
    public delegate void Options(ref RShowSymbols s, ref RShowLabels l, ref RShowSwitches w);
    public void Show(Options set)
    {
        RShowSymbols s = new RShowSymbols(); RShowLabels l = new RShowLabels(); RShowSwitches w = new RShowSwitches();
        Model.Windows.GetDisplayOptions(1, ref s, ref l, ref w);
        set(ref s, ref l, ref w);
        int rc = Model.Windows.SetDisplayOptions(1, ref s, ref l, ref w);
        if (rc <= 0) Console.WriteLine("      display options: " + rc);
    }

    // ---- building ----------------------------------------------------------------------------------------------
    public int Node(double x, double y, double z) { return Model.Nodes.Add(x, y, z); }
    public int Line(int a, int b) { RLineGeomData g = new RLineGeomData(); return Model.Lines.Add(a, b, ELineGeomType.lgtStraightLine, ref g); }
    public int Beam(int a, int b, int mat, int sec)
    {
        int id = Line(a, b); RPoint3d e = new RPoint3d();
        int rc = Model.Lines.Item[id].DefineAsBeam(mat, sec, sec, ref e, ref e);
        if (rc <= 0) Console.WriteLine("      beam " + id + ": " + rc);
        return id;
    }
    public int Fix(int node, bool rotations, bool alongY = false)   // alongY: a pinned beam in y must not spin about its own axis
    {
        double k = 1e10, r = rotations ? 1e10 : 0;
        RStiffnesses s = new RStiffnesses { x = k, y = k, z = k, xx = r, yy = alongY ? 1e10 : r, zz = 1e10 };
        RNonLinearity n = new RNonLinearity(); RResistances q = new RResistances();
        return Model.NodalSupports.AddNodalGlobal(ref s, ref n, ref q, node);
    }
    public int Material(string name)
    {
        int m = Model.Materials.AddFromCatalog(ENationalDesignCode.ndcEuroCode, name);
        if (m <= 0) m = Model.Materials.AddFromCatalog(ENationalDesignCode.ndcEuroCode, name.Insert(1, " "));
        Check(m > 0, "material " + name);
        return m;
    }
    public void Select(IEnumerable<int> lines)
    {
        Model.SelectAll(ELongBoolean.lbFalse);
        foreach (int i in lines) Model.Lines.set_Selected(i, ELongBoolean.lbTrue);
    }
}
