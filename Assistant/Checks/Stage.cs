// The model the server checks work on: starts its OWN AxisVM (never an open one), loads stage.axlink.json, meshes, calculates, prints
// "READY <process>" and keeps it open until its input closes. Usage: Stage.exe <stage.axlink.json> <folder>. Compiled by scripts\Check-Assistant.ps1.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using AxisVM;
using AxisVM_plugin.Core;

internal static class Stage
{
    /// <summary>AxisVM 2027 once came back without results and without a reason. A second try is made, and said.</summary>
    private static bool Analyse(IAxisVMModel m)
    {
        for (int i = 1; i <= 2; i++)
        {
            string why; if (m.Calculation.LinearAnalysis2(ECalculationUserInteraction.cuiNoUserInteractionWithAutoCorrectNoShow, ELongBoolean.lbFalse, out why) == ELongBoolean.lbTrue) return true;
            Console.WriteLine("note: linear analysis, try " + i + " of 2, failed: [" + (why ?? "").Replace("\r", "").Replace("\n", " / ") + "]"); System.Threading.Thread.Sleep(1500);
        }
        return false;
    }

    [STAThread]
    private static int Main(string[] args)
    {
        HashSet<int> before = new HashSet<int>(Process.GetProcesses().Where(p => p.ProcessName.StartsWith("AxisVM", StringComparison.OrdinalIgnoreCase)).Select(p => p.Id));
        AxisVmDialogGuard.KeepStartWindow = true;   // the tools have to cope with it
        IAxisVMApplication app = AxisVmDialogGuard.Launch(); int code = 0;
        try
        {
            while (app.Loaded != ELongBoolean.lbTrue) System.Threading.Thread.Sleep(200);
            string link = Path.Combine(args[1], "Hall.axlink.json"); if (!string.Equals(Path.GetFullPath(args[0]), Path.GetFullPath(link), StringComparison.OrdinalIgnoreCase)) File.Copy(args[0], link, true);
            IAxisVMModel m = AxisVmDialogGuard.FreshModel(app); m.SaveToFile(Path.Combine(args[1], "Hall.axs"), ELongBoolean.lbFalse);
            List<string> notes = new List<string>(); LinkLoader.Load(app, m, link, new ImportOptions { Units = LinkLoader.UnitsOf(link) }, true, true, notes); foreach (string n in notes) Console.WriteLine("note: " + n);
            RDomainMeshParameters_V171 mesh = new RDomainMeshParameters_V171 { MeshSize = 0.5, MeshType = EMeshType.mtAdaptive, MeshGeometryType = EMeshGeometryType.mgtMixedQuadTriangle, QuadMeshQuality = 6 };
            m.SelectAll(ELongBoolean.lbFalse); for (int i = 1; i <= m.Domains.Count; i++) m.Domains.set_Selected(i, ELongBoolean.lbTrue);
            Array a, b, c; m.Domains.GenerateMeshOnSelectedDomains_V171(ref mesh, out a, out b, out c); m.SelectAll(ELongBoolean.lbFalse);
            if (m.Calculation.LinearAnalysis(ECalculationUserInteraction.cuiNoUserInteractionWithAutoCorrectNoShow) != ELongBoolean.lbTrue) Console.WriteLine("note: the linear analysis failed");
            m.SaveToFile(Path.Combine(args[1], "Hall.axs"), ELongBoolean.lbTrue);
            int pid = Process.GetProcesses().Where(p => p.ProcessName.StartsWith("AxisVM", StringComparison.OrdinalIgnoreCase) && !before.Contains(p.Id)).Select(p => p.Id).DefaultIfEmpty(0).First();
            Console.WriteLine("READY " + pid); Console.Out.Flush();
            string line; while ((line = Console.ReadLine()) != null && line != "quit")
            {
                if (line == "analyse") Console.WriteLine("DONE " + Analyse(app.Models.Item[1]));
                if (line == "groups")
                {
                    IAxisVMModel g = app.Models.Item[1]; int dead = g.LoadGroups.Add("Permanent", ELoadGroupType.lgtPermanent, ELongBoolean.lbFalse, EGroupCombinationType.gctAdditive), live = g.LoadGroups.Add("Variable", ELoadGroupType.lgtIncidental, ELongBoolean.lbFalse, EGroupCombinationType.gctExclusive);
                    for (int i = 1; i <= g.LoadCases.Count; i++) g.LoadCases.set_GroupID(i, g.LoadCases.get_Name(i) == "Dead" ? dead : live); Console.WriteLine("DONE");
                }
                if (line == "close-start") { AxisVmDialogGuard.CloseStartWindow(); Console.WriteLine("DONE"); }
                if (line == "reset") {   // AxisVM 2027 shows its error window at every undo after a file was loaded over an open model like this; not after a file is opened by hand
                    app.Models.Item[1].LoadFromFile(Path.Combine(args[1], "Hall.axs")); Console.WriteLine("DONE"); }
                Console.Out.Flush();
            }
        }
        catch (Exception ex) { Console.WriteLine("FAILED " + ex); code = 1; }
        finally { try { app.AskCloseOnLastReleased = ELongBoolean.lbFalse; app.Quit(); } catch { } AxisVmDialogGuard.WaitClosed(50); }
        return code;
    }
}
