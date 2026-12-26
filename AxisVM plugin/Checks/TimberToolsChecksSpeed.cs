using System;
using System.Linq;
using AxisVM;
using AxisVM_plugin.Core;
using Nextra.Results;

internal static partial class TimberToolsChecks
{
    /// <summary>Where the time goes when a model with a mesh is read.</summary>
    private static void Speed()
    {
        RSurfaceAttr at = new RSurfaceAttr { SurfaceType = ESurfaceType.stShell, Thickness = 0.2, MaterialId = m.Materials.AddFromCatalog(ENationalDesignCode.ndcEuroCode, "C30/37") }; int[] n = { m.Nodes.Add(0, 0, 0), m.Nodes.Add(6, 0, 0), m.Nodes.Add(6, 6, 0), m.Nodes.Add(0, 6, 0) }; int lc = Case("Q");
        int[] e = Enumerable.Range(0, 4).Select(i => Line(n[i], n[(i + 1) % 4])).ToArray(); int d = m.Domains.Add(Ids(e), ref at); foreach (int i in n) Support(i, 1, 1, 1, 0, 0, 0);
        RLoadDomainConstant q = new RLoadDomainConstant { LoadCaseId = lc, DomainId = d, SystemGLR = ESystem.sysGlobal, DistributionType = ESurfaceDomainDistributionType.sddtSurface, qz = -3 }; m.Loads.AddDomainConstant(ref q); Mesh(0.3);
        Action<string, Action> time = (what, run) => { System.Diagnostics.Stopwatch w = System.Diagnostics.Stopwatch.StartNew(); run(); Console.WriteLine("      " + w.Elapsed.TotalSeconds.ToString("0.00") + " s  " + what); };
        LiveResults live = null; time("save and analysis", () => live = Solve("Speed")); Console.WriteLine("      " + m.Nodes.Count + " nodes, " + m.Lines.Count + " lines, " + m.Surfaces.Count + " surfaces"); ResultTable t = null;
        time("cases", () => Console.WriteLine("      " + live.Cases.Count)); time("displacements, first", () => t = Table(live, "displacements", "Q")); Console.WriteLine("      " + t.Rows.Count + " rows"); time("displacements, again", () => Table(live, "displacements", "Q"));
        time("the model view", () => Console.WriteLine("      " + live.Model.Count)); time("properties", () => Console.WriteLine("      " + live.Properties.Count)); time("surface forces", () => Table(live, "surface_forces", "Q"));
        time("200 node reads", () => { for (int i = 1; i <= 200; i++) LinkState.NodeXyz(m, i); }); time("200 line reads", () => { for (int i = 1; i <= 200; i++) LinkState.LineNodes(m, i); }); time("200 attachments", () => { for (int i = 1; i <= 200; i++) LinkState.Read(m.Lines.Attachments, LinkState.Guid, i); });
    }
}
