// Checks of the timber tools (I-joist section, ...) against hand calculations.
// TimberToolsChecks.exe <folder> math          no AxisVM
// TimberToolsChecks.exe <folder> joist ...     in its own AxisVM (AXISVM_DIR), one part per run
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AxisVM;
using AxisVM_plugin.Core;
using Nextra.Results;

internal static partial class TimberToolsChecks
{
    private const ELongBoolean Yes = ELongBoolean.lbTrue, No = ELongBoolean.lbFalse; private const double K = 1e10;
    private static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    private static int failures; private static IAxisVMModel m; private static IAxisVMApplication m_app; private static string folder; private static int group;

    private static void Check(bool ok, string name) { Console.WriteLine((ok ? "PASS  " : "FAIL  ") + name + "  (" + clock.Elapsed.TotalSeconds.ToString("0") + " s)"); if (!ok) failures++; }
    private static void Near(double got, double want, double share, string name) { Check(Math.Abs(got - want) <= Math.Max(1e-9, Math.Abs(want) * share), name + ": " + got.ToString("0.#####") + ", by hand " + want.ToString("0.#####")); }
    private static void Refuses(Action a, string name) { string said = null; try { a(); } catch (Exception ex) { said = ex.Message; } Check(said != null, name + ": " + (said ?? "was accepted")); }

    private static Array Ids(params int[] ids) { Array a = Array.CreateInstance(typeof(int), new[] { ids.Length }, new[] { 1 }); for (int i = 0; i < ids.Length; i++) a.SetValue(ids[i], i + 1); return a; }
    private static int Line(int a, int b) { RLineGeomData g = new RLineGeomData(); return m.Lines.Add(a, b, ELineGeomType.lgtStraightLine, ref g); }
    private static void Support(int node, params int[] on)
    {
        RStiffnesses s = new RStiffnesses { x = on[0] * K, y = on[1] * K, z = on[2] * K, xx = on[3] * K, yy = on[4] * K, zz = on[5] * K }; RNonLinearity nl = new RNonLinearity(); RResistances rs = new RResistances();
        if (m.NodalSupports.AddNodalGlobal(ref s, ref nl, ref rs, node) <= 0) Check(false, "support at node " + node);
    }
    private static int Case(string name)
    {
        if (group == 0) group = m.LoadGroups.Add("Loads", ELoadGroupType.lgtIncidental, No, EGroupCombinationType.gctAdditive);
        return m.LoadCases.AddWithGroup(name, ELoadCaseType.lctStandard, group);
    }
    /// <summary>AxisVM draws the model again after every call; building a check model between BeginUpdate and EndUpdate is many times faster.</summary>
    private static bool updating;
    private static LiveResults Solve(string name)
    {
        if (updating) { m.EndUpdate(); updating = false; }
        m.SaveToFile(Path.Combine(folder, name + ".axs"), No); string why; ECalculationUserInteraction ui = ECalculationUserInteraction.cuiNoUserInteractionWithAutoCorrectNoShow;
        bool ok = m.Calculation.LinearAnalysis2(ui, No, out why) == Yes;
        if (!ok) { Console.WriteLine("      SECOND TRY: the analysis came back unfinished [" + (why ?? "").Trim() + "]"); System.Threading.Thread.Sleep(1500); ok = m.Calculation.LinearAnalysis2(ui, No, out why) == Yes; }
        Check(ok, "analysis" + (ok ? "" : ": " + why)); return new LiveResults(m);
    }
    private static ResultTable Table(LiveResults live, string kind, string loadCase) { ResultTable t = live.Table(ResultKind.Find(kind), live.Cases.First(c => c.Name == loadCase)); foreach (string n in t.Notes) Console.WriteLine("      note: " + n); return t; }

    [STAThread]
    private static int Main(string[] args)
    {
        folder = Path.GetFullPath(args.Length > 0 ? args[0] : Path.Combine(Path.GetTempPath(), "nextra-timber")); Directory.CreateDirectory(folder); Environment.SetEnvironmentVariable("NEXTRA_TIMBERSLS_DIR", Path.Combine(folder, "settings"));
        string part = args.Length > 1 ? args[1] : "math"; Console.OutputEncoding = System.Text.Encoding.UTF8;
        if (part == "butt" || part == "platemath") { if (part == "butt") { SlantChecks(); RollingChecks(); ButtChecks(); BaseChecks(); } else PlateChecks(); Check(badWork.Count == 0, "printed formulas" + (badWork.Count > 0 ? ", WRONG: " + string.Join(" | ", badWork.Distinct().Take(30)) : "")); return Done(part); }
        if (part == "math") { SpanRoles(); JoistMath(); FastenerMath(); WallMath(); ReportMath(); JoistCheckMath(); ConnectionChecks(); JointChecks(); PlateChecks(); ButtChecks(); SlantChecks(); RollingChecks(); BaseChecks(); Check(badWork.Count == 0 && worked.Count > 40, "report of joints: " + workSteps + " printed formulas, " + worked.Count + " kinds of check" + (badWork.Count > 0 ? ", WRONG " + badWork.Count + ": " + string.Join(" | ", badWork.Distinct().Take(60)) : "")); string list = Environment.GetEnvironmentVariable("NEXTRA_CLAUSES"); if (!string.IsNullOrEmpty(list)) System.IO.File.WriteAllLines(list, clauses); BoardMath(); FloorMath(); return Done(part); }
        Dictionary<string, Action> live = new Dictionary<string, Action> { { "joist", JoistLive }, { "mechanics", PanelMechanics }, { "edges", EdgeMechanics }, { "joints", SheetJoints }, { "panel", PanelLive }, { "wall", WallLive }, { "joistcheck", JoistCheckLive }, { "connection", ConnectionLive }, { "vibration", VibrationLive }, { "beamfloors", BeamFloors }, { "shares", MassShares }, { "ribfloor", RibFloor }, { "storeys", TwoStoreys }, { "creep", CreepProbe }, { "owndesign", OwnDesign }, { "speed", Speed }, { "bigread", BigRead } }; Action run;
        if (!live.TryGetValue(part, out run) && part != "keep") { Console.WriteLine("Parts: math, " + string.Join(", ", live.Keys)); return 2; }
        IAxisVMApplication app = AxisVmDialogGuard.Launch();
        if (part == "keep")
        {
            // holds a scratch AxisVM open until the file is deleted, at most two hours; other runs use it through NEXTRA_SCRATCH_AXISVM
            while (app.Loaded != Yes) System.Threading.Thread.Sleep(200); string sign = Path.Combine(folder, "kept.txt"); File.WriteAllText(sign, AxisVmDialogGuard.Pid().ToString()); Console.WriteLine("kept " + File.ReadAllText(sign) + " " + app.Version);
            DateTime end = DateTime.Now.AddHours(2); while (File.Exists(sign) && DateTime.Now < end) System.Threading.Thread.Sleep(500);
            try { app.AskCloseOnLastReleased = No; app.Quit(); } catch { } AxisVmDialogGuard.WaitClosed(50); return 0;
        }
        try { while (app.Loaded != Yes) System.Threading.Thread.Sleep(200); Console.WriteLine("AxisVM " + app.Version); m_app = app; m = AxisVmDialogGuard.FreshModel(app); m.BeginUpdate(); updating = true; run(); }
        catch (Exception ex) { Check(false, ex.ToString()); }
        finally { if (!AxisVmDialogGuard.Kept) try { app.AskCloseOnLastReleased = No; app.Quit(); } catch { } if (!AxisVmDialogGuard.Kept) AxisVmDialogGuard.WaitClosed(50); }
        return Done(part);
    }
    private static int Done(string part) { Console.WriteLine(failures == 0 ? "All " + part + " checks passed." : failures + " " + part + " checks FAILED."); return failures == 0 ? 0 : 1; }
}
