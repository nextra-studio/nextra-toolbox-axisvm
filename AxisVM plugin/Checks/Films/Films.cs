// Live checks and film pictures of every AxisVM add-on, in one run on an AxisVM of its own.
//
//   Films.exe <output folder> [scene ...]      no scene = all
//
// Environment: AXISVM_DIR (default C:\AXISVM X8) picks the version; its installed AddOns DLLs are the ones that run.
// Everything is built here with neutral names: no client model, no personal path is ever shown.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using AxisVM;

internal static partial class Films
{
    private static string root;
    private static Rig rig;
    private static readonly Dictionary<string, Action> Scenes = new Dictionary<string, Action>();

    [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern uint SetThreadExecutionState(uint flags);

    [STAThread]
    private static int Main(string[] args)
    {
        SetThreadExecutionState(0x80000003);   // screen and computer stay on while this runs: with a sleeping screen AxisVM's OpenGL drawing fails
        root = Path.GetFullPath(args[0]);
        Directory.CreateDirectory(root);
        string dir = Environment.GetEnvironmentVariable("AXISVM_DIR");
        if (string.IsNullOrEmpty(dir)) dir = @"C:\AXISVM X8";
        Rig.AddOns = Environment.GetEnvironmentVariable("FILMS_ADDONS") ?? Path.Combine(dir, "AddOns");      // FILMS_ADDONS: a fresh build instead of the installed DLLs
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object s, ResolveEventArgs e)
        {
            string dll = new System.Reflection.AssemblyName(e.Name).Name + ".dll";
            foreach (string d in new[] { Rig.AddOns, dir }) if (File.Exists(Path.Combine(d, dll))) return System.Reflection.Assembly.LoadFrom(Path.Combine(d, dll));
            return null;
        };
        Application.EnableVisualStyles();
        Register();
        string[] names = args.Length > 1 ? args.Skip(1).ToArray() : Scenes.Keys.ToArray();
        IAxisVMApplication app = null;
        try
        {
            app = AxisVmDialogGuard.Launch();
            app.AskCloseOnLastReleased = ELongBoolean.lbFalse;
            app.CloseOnLastReleased = ELongBoolean.lbFalse;
            Console.WriteLine("AxisVM " + app.Version + "  (" + dir + ")");
            app.MainFormWindowState = EWindowState.wsNormal;
            app.MainFormWindowLeft = 0; app.MainFormWindowTop = 0; app.MainFormWindowWidth = 2040; app.MainFormWindowHeight = 1230;
            rig = new Rig(app);
            foreach (string n in names)
            {
                try
                {
                    rig.Model = AxisVmDialogGuard.FreshModel(app);
                    if (app.Models.Item[1].FileName != rig.Model.FileName || app.Models.Item[1].Nodes.Count != 0) throw new Exception("the new model is not model 1");
                    rig.Begin(root, n);
                    Scenes[n]();
                }
                catch (Exception ex) { Rig.Check(false, n + ": " + ex); }
                finally { rig.End(); }
            }
        }
        catch (Exception ex) { Rig.Check(false, ex.ToString()); }
        finally { if (app != null) { try { app.Quit(); } catch { } AxisVmDialogGuard.WaitClosed(40); } }
        Console.WriteLine(Rig.Passed + " passed, " + Rig.Failures + " failed");
        return Rig.Failures == 0 ? 0 : 1;
    }

    private const ELongBoolean Yes = ELongBoolean.lbTrue, No = ELongBoolean.lbFalse;

    private static void Register()
    {
        
        Scenes["one-way-create"] = OneWayCreate; Scenes["one-way-convert"] = OneWayConvert; Scenes["panel-convert"] = PanelConvert; Scenes["panel-split"] = PanelSplit;
        Scenes["end-pins"] = EndPins; Scenes["end-pins-spring"] = EndPinsSpring; Scenes["section-modifier"] = SectionModifier;
        Scenes["reaction-transfer"] = ReactionTransfer; Scenes["connection-loads"] = ConnectionLoads; Scenes["connection-plates"] = ConnectionPlates; Scenes["connection-kinds"] = ConnectionKinds; Scenes["connection-angles"] = ConnectionAngles; Scenes["joist-section"] = JoistSection; Scenes["joist-check"] = JoistCheck; Scenes["floor-vibration"] = FloorVibration; Scenes["panel-fasteners"] = PanelFasteners; Scenes["stud-wall-brace"] = StudWallBrace; Scenes["timber-sls"] = TimberSls; Scenes["rhino-import"] = RhinoImport; Scenes["rhino-link"] = RhinoLink; Scenes["results"] = ResultsScene; Scenes["gh-axisvm"] = GrasshopperImport;
    }

    /// <summary>A steel frame, bays in x and y, storeys of h: the lines by kind.</summary>
    private sealed class Frame { public List<int> Columns = new List<int>(), Main = new List<int>(), Secondary = new List<int>(); public List<int> Feet = new List<int>(); }

    private static Frame Steel(int bx, int by, int storeys, double lx, double ly, double h)
    {
        IAxisVMModel m = rig.Model; Frame f = new Frame();
        int mat = rig.Material("S235");
        int col = m.CrossSections.AddFromCatalog(ECrossSectionShape.cssI, "HEA 200"); int main = m.CrossSections.AddFromCatalog(ECrossSectionShape.cssI, "IPE 300"); int sec = m.CrossSections.AddFromCatalog(ECrossSectionShape.cssI, "IPE 200");
        Rig.Check(col > 0 && main > 0 && sec > 0, "catalog sections HEA 200, IPE 300, IPE 200");
        int[,,] n = new int[bx + 1, by + 1, storeys + 1];
        for (int k = 0; k <= storeys; k++) for (int j = 0; j <= by; j++) for (int i = 0; i <= bx; i++) n[i, j, k] = rig.Node(i * lx, j * ly, k * h);
        for (int j = 0; j <= by; j++) for (int i = 0; i <= bx; i++) { rig.Fix(n[i, j, 0], true); f.Feet.Add(n[i, j, 0]); }
        for (int k = 1; k <= storeys; k++)
        {
            for (int j = 0; j <= by; j++) for (int i = 0; i <= bx; i++) f.Columns.Add(rig.Beam(n[i, j, k - 1], n[i, j, k], mat, col));
            for (int j = 0; j <= by; j++) for (int i = 0; i < bx; i++) f.Main.Add(rig.Beam(n[i, j, k], n[i + 1, j, k], mat, main));
            for (int j = 0; j < by; j++) for (int i = 0; i <= bx; i++) f.Secondary.Add(rig.Beam(n[i, j, k], n[i, j + 1, k], mat, sec));
        }
        return f;
    }

    private static void Probe()
    {
        Steel(3, 2, 2, 6, 5, 3.5);
        rig.Show((ref RShowSymbols s, ref RShowLabels l, ref RShowSwitches w) => { Console.WriteLine("mesh " + s.ShowGraphicSymbols.Mesh + " node " + s.ShowGraphicSymbols.Node + " rel " + s.ShowGraphicSymbols.EndReleases + " info " + w.InfoWindowSwitch.Info + " coord " + w.InfoWindowSwitch.Coordinates); });
        foreach (EDisplay d in new[] { EDisplay.dWireframe, EDisplay.dRendered, EDisplay.dTextured }) { rig.View(EView.vPerspective, d); rig.Shot(d.ToString()); }
        rig.Show((ref RShowSymbols s, ref RShowLabels l, ref RShowSwitches w) =>
        {
            w.InfoWindowSwitch.Info = No; w.InfoWindowSwitch.Coordinates = No; w.InfoWindowSwitch.ColourCoding = No; w.InfoWindowSwitch.ColourLegend = No; w.DisplaySwitch.Guidlines = No;
        });
        rig.View(EView.vPerspective, EDisplay.dRendered); rig.Shot("clean");
    }

    private static RReleases Release(int line, bool start)
    {
        RReleases r = new RReleases();
        if (start) rig.Model.Lines.Item[line].GetStartReleases(ref r); else rig.Model.Lines.Item[line].GetEndReleases(ref r);
        return r;
    }

    private static void EndPins()
    {
        Frame f = Steel(3, 1, 1, 6, 5, 3.5);
        rig.View(EView.vPerspective, EDisplay.dWireframe);
        rig.Shot("model");
        List<int> chain = f.Main.Take(3).ToList();
        rig.Select(chain); rig.Shot("select");
        rig.Run("EndPinAssign", "EndPinAssignFunction", form =>
        {
            rig.FormShot(form, "open", Rig.Field(form, "radHinge"));
            Radio(form, "radHinge");
            rig.FormShot(form, "type", Rig.Field(form, "radHinge")); Radio(form, "radBoth");
            rig.FormShot(form, "target", Rig.Field(form, "radBoth"));
            Button ok = (Button)Rig.Field(form, "btnOk"); rig.FormShot(form, "ok", ok); ok.PerformClick();
        });
        rig.Shot("result");
        RReleases a = Release(chain[0], true), b = Release(chain[2], false), mid = Release(chain[1], true);
        Rig.Check(a.yy.ReleaseType == EReleaseType.rtHinged && a.zz.ReleaseType == EReleaseType.rtHinged, "hinge at the start of the chain");
        Rig.Check(b.yy.ReleaseType == EReleaseType.rtHinged && b.zz.ReleaseType == EReleaseType.rtHinged, "hinge at the end of the chain");
        Rig.Check(mid.yy.ReleaseType == EReleaseType.rtRigid && mid.zz.ReleaseType == EReleaseType.rtRigid, "the joints between stay rigid");
    }
}
