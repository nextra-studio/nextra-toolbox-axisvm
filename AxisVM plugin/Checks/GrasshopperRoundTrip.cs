// The AxisVM half of scripts\Check-Grasshopper.ps1: loads the link file Grasshopper wrote, meshes, calculates and writes the results file;
// then loads the unchanged file again. Starts its own AxisVM and closes it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AxisVM;
using AxisVM_plugin.Core;
using Nextra.Results;

internal static class GrasshopperRoundTrip
{
    private static int failures;
    private static void Check(bool ok, string name) { Console.WriteLine((ok ? "PASS  " : "FAIL  ") + name); if (!ok) failures++; }

    [STAThread]
    private static int Main(string[] args)
    {
        string file = Path.GetFullPath(args[0]); IAxisVMApplication app = AxisVmDialogGuard.Launch();
        try
        {
            while (app.Loaded != ELongBoolean.lbTrue) System.Threading.Thread.Sleep(200);
            IAxisVMModel m = AxisVmDialogGuard.FreshModel(app); m.SaveToFile(Path.Combine(Path.GetDirectoryName(file), "Canvas.axs"), ELongBoolean.lbFalse);
            Func<LinkLoadResult> load = () => { List<string> notes = new List<string>(); LinkLoadResult x = LinkLoader.Load(app, m, file, new ImportOptions { Units = new AxUnits { LengthToM = 0.001 } }, true, true, notes); foreach (string n in notes) Console.WriteLine("      " + n); return x; };
            load();
            Check(m.Lines.Count >= 3 && m.Domains.Count == 1 && m.NodalSupports.Count == 6, "AxisVM has the model: " + m.Lines.Count + " lines, " + m.Domains.Count + " domain, " + m.NodalSupports.Count + " supports");
            Check(m.LoadCases.Count >= 2 && m.LoadCombinations.Count == 1, "load cases and combination: " + string.Join(", ", Enumerable.Range(1, m.LoadCases.Count).Select(i => m.LoadCases.get_Name(i))));
            int lines = m.Lines.Count; LinkLoadResult again = load(); Check(m.Lines.Count == lines && !again.Plan.Everything && again.Plan.Build.Count == 0, "the same file again changes nothing");
            RDomainMeshParameters_V171 mesh = new RDomainMeshParameters_V171 { MeshSize = 0.5, MeshType = EMeshType.mtAdaptive, MeshGeometryType = EMeshGeometryType.mgtMixedQuadTriangle, QuadMeshQuality = 6 };
            m.SelectAll(ELongBoolean.lbFalse); m.Domains.set_Selected(1, ELongBoolean.lbTrue); Array a, b, c; m.Domains.GenerateMeshOnSelectedDomains_V171(ref mesh, out a, out b, out c);
            Check(m.Calculation.LinearAnalysis(ECalculationUserInteraction.cuiNoUserInteractionWithAutoCorrectNoShow) == ELongBoolean.lbTrue, "linear analysis");
            LiveResults live = new LiveResults(m); Console.WriteLine("      cases with results: " + string.Join(", ", live.Cases.Select(x => x.Title)));
            int rows = ResultFile.Write(ResultFile.PathFor(file), live.Name, "AxisVM", live.Model, live.Properties, live.Kinds.SelectMany(k => live.Cases.Select(x => live.Table(k, x)))); Check(rows > 50, "results written: " + rows + " rows");
            m.SaveToFile(Path.Combine(Path.GetDirectoryName(file), "Canvas.axs"), ELongBoolean.lbTrue);
        }
        catch (Exception ex) { Check(false, ex.ToString()); }
        finally { try { app.AskCloseOnLastReleased = ELongBoolean.lbFalse; app.Quit(); } catch { } AxisVmDialogGuard.WaitClosed(50); }
        return failures;
    }
}
