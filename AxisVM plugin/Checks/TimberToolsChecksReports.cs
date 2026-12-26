using System;
using System.Collections.Generic;
using System.Linq;
using AxisVM_plugin.Core;
using AxisVM_plugin.Functions;
using AxisVM_plugin.UI;

/// <summary>Reports of the tools that change the model: every printed formula against the number that goes into AxisVM.</summary>
internal static partial class TimberToolsChecks
{
    private static void ReportMath()
    {
        List<string> wrong = new List<string>(); int papers = 0, formulas = 0; Action<Nextra.Report.ReportPaper, string> look = (p, name) => { papers++; formulas += p.Formulas; if (p.Formulas < 3) wrong.Add(name + ": only " + p.Formulas + " formulas"); wrong.AddRange(p.Wrong.Select(w => name + ": " + w)); p.Html(); p.Latex("x"); };
        TimberMaterial lvl = new TimberMaterial { Name = "LVL", E = 13800, G = 600, Rho = 510, Fm = 44 }, osb = new TimberMaterial { Name = "OSB/3", Board = true, E = 3800, G = 1080, Rho = 600, Fv = 6.8 }, c24 = new TimberMaterial { Name = "C24", E = 11000, G = 690, Rho = 420 };
        Joist own = TimberMaterials.Joist("Own 58x300", 58, 39, 300, 10, lvl, osb), bare = TimberMaterials.Joist("Bare", 100, 20, 400, 8, lvl, osb), given = Example(); bare.Fm = bare.Fv = double.NaN; given.Mk = 14; given.Vk = 12;
        foreach (Joist j in new[] { own, bare, given }) foreach (int sc in new[] { 1, 2 }) look(JoistSectionReport.Build(j, sc, "", null, null), j.Name + ", service class " + sc);
        List<Fastener> all = Fasteners.Load(); Fastener said = new Fastener { Id = "Declared", Type = "Screw", D = 6, L = 100, DInner = 3.9 }, nail = Fasteners.Find(all, "Nail 2.8x65"); Nextra.Report.ReportPaper panel = null, wall = null;
        WallBraceFunction.Found f1 = new WallBraceFunction.Found { Name = "domain 4", B = 3, H = 2.7, A = new double[3], U = new[] { 1.0, 0, 0 } }, f2 = new WallBraceFunction.Found { Name = "domain 5", B = 1.2, H = 2.7, A = new double[3], U = new[] { 1.0, 0, 0 } };
        foreach (Fastener pin in new[] { nail, Fasteners.Find(all, "Screw 6x100"), said, null }) foreach (SlipFor use in new[] { SlipFor.Serviceability, SlipFor.Final, SlipFor.Strength }) foreach (int sc in new[] { 1, 2 })
        {
            double k = pin == null ? 700 : pin.Kser(600, 420); int rows = sc; SlipBasis b = new SlipBasis { Pin = pin, OwnK = pin == null ? 700 : double.NaN, RhoSheet = 600, RhoWood = 420, SheetKind = 1, ServiceClass = sc, Thickness = 12, AtEdges = 150, Inside = 300, Rows = rows, Use = use, Sheet = "OSB/3", Wood = "C24", K = Slip.Of(k, use, Creep.Of(1, sc), Creep.Of(0, sc)) }; string name = (pin == null ? "typed" : pin.Id) + ", " + use + ", " + sc;
            Nextra.Report.ReportPaper p = PanelFastenerReport.Build(b, new JoistRow { Width = 45, Depth = 220, Material = c24 }, 1, 0, 1200, "", pin == nail ? PanelFastenerForm.Picture(600, 150, 300, 1200) : null, null); look(p, "panel, " + name); if (panel == null) panel = p;
            HoldDown[] feet = { new HoldDown(), new HoldDown { Tension = 10000 }, new HoldDown { Tension = 10000, Compression = 40000 }, HoldDown.From(nail, 10, 420, use, sc, 16, 300), HoldDown.From(Fasteners.Find(all, "Bolt M12 4.6"), 2, 420, use, sc, 0, 0) }; feet[3].Compression = 25000;
            for (int i = 0; i < feet.Length; i++) foreach (FootIn at in i == 0 ? new[] { FootIn.Nowhere } : new[] { FootIn.Brace, FootIn.Springs })
            {
                StudWall like = new StudWall { SheetWidth = 1.25, StudSpacing = 0.625, T = 12, G = use == SlipFor.Final ? 1080 / (1 + Creep.Of(1, sc)) : 1080, K = b.K * rows, AtEdges = 150, Inside = 300, Sides = rows, Foot = feet[i] }; BraceChoice c = new BraceChoice { Foot = at, One = i == 1, TensionOnly = i == 2, Material = c24 };
                p = WallBraceReport.Build(b, like, 1080, c, new[] { f1, f2 }, "", null, true); look(p, "wall, " + name + ", foot " + i + " " + at); if (i == 3 && wall == null) wall = p;
            }
        }
        Check(papers > 200 && wrong.Count == 0, papers + " reports of I-joist section, panel fasteners and wall brace: " + formulas + " printed formulas give the numbers of the tools" + (wrong.Count > 0 ? " | " + wrong.Count + " | " + string.Join(" | ", wrong.Distinct().Take(6)) : ""));
        Paper(JoistSectionReport.Build(own, 1, "", JoistSectionForm.Picture(own), null), "joist-section", true); Paper(panel, "panel-fasteners", true); Paper(wall, "wall-brace", true);
        string kept = System.IO.Path.Combine(folder, "tex-a_b.tex"), other = System.IO.Path.Combine(folder, "tex-a-b.tex");
        string remark; foreach (string old in System.IO.Directory.GetFiles(folder, "tex-*")) System.IO.File.Delete(old); JoistSectionReport.Build(own, 1, "", JoistSectionForm.Picture(own), new[] { "50 % of G & Q_1, 3 #" }).Save(System.IO.Path.Combine(folder, "tex-joist-section.tex"), out remark); panel.Save(System.IO.Path.Combine(folder, "tex-panel-fasteners.tex"), out remark); wall.Save(System.IO.Path.Combine(folder, "tex-wall-brace.tex"), out remark);
        wall.Save(kept, out remark); byte[] first = System.IO.File.ReadAllBytes(System.IO.Path.Combine(folder, "tex-a-b-1.png")); panel.Save(other, out remark); panel.Save(other, out remark); Check(first.SequenceEqual(System.IO.File.ReadAllBytes(System.IO.Path.Combine(folder, "tex-a-b-1.png"))) && System.IO.File.ReadAllText(other).Contains("tex-a-b-v2-1.png") && !System.IO.File.Exists(System.IO.Path.Combine(folder, "tex-a-b-v3-1.png")), "LaTeX: a report never takes the pictures of another one, and replaces its own");
    }
}
