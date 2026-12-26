using System;
using System.Collections.Generic;
using System.Linq;
using AxisVM;
using AxisVM_plugin.Core;
using AxisVM_plugin.Functions;

internal static partial class TimberToolsChecks
{
    /// <summary>
    /// Which section values the timber design of AxisVM itself uses. Equal beams of 5 m, 60 x 300; in each one a single value of the section is changed,
    /// so a use that changes shows that the value counts, and one that stays shows that the design takes width and depth instead.
    /// </summary>
    private static void OwnDesign()
    {
        int c24 = m.Materials.AddFromCatalog(ENationalDesignCode.ndcEuroCode, "C24"), q = Case("Bend"), n = Case("Push"), v = Case("Pull"); RPoint3d e0 = new RPoint3d(); double A = 0.018, Iy = 0.06 * Math.Pow(0.3, 3) / 12, Iz = 0.3 * Math.Pow(0.06, 3) / 12, W = 0.06 * 0.09 / 6;
        List<string> names = new List<string>(); List<int> lines = new List<int>(); Action<string, int, int> beam = (name, section, material) =>
        {
            double y = 1.5 * lines.Count; int a = m.Nodes.Add(0, y, 0), b = m.Nodes.Add(5, y, 0), l = Line(a, b); m.Lines.Item[l].DefineAsTimberBeam(material, 1, 0.6, section, section, ref e0, ref e0); Support(a, 1, 1, 1, 1, 0, 1); Support(b, 0, 1, 1, 0, 0, 0); names.Add(name); lines.Add(l);
            RLoadBeamDistributed w = new RLoadBeamDistributed { LoadCaseId = q, LineId = l, SystemGLR = ESystem.sysGlobal, qz1 = -2, qz2 = -2, Position2 = 5, DistributionType = EBeamRibDistributionType.brdtLength, Trapezoid = No }; if (m.Loads.AddBeamDistributed(ref w) <= 0) Check(false, "load on " + name);
            foreach (int c in new[] { n, v }) { RLoadNodalForce p = new RLoadNodalForce { LoadCaseId = c, NodeId = b, Fx = c == n ? -20 : 20 }; if (m.Loads.AddNodalForce(ref p) <= 0) Check(false, "force on " + name); }
        };
        Action<string, Action<IAxisVMCrossSection>> changed = (name, change) => { int s = m.CrossSections.AddRectangular(name, 0.06, 0.3, ECrossSectionProcess.cspOther); change(m.CrossSections.Item[s]); IAxisVMCrossSection x = m.CrossSections.Item[s]; Console.WriteLine("      " + name + ": A " + (x.aX / A).ToString("0.##") + ", Iy " + (x.Iy / Iy).ToString("0.##") + ", Iz " + (x.Iz / Iz).ToString("0.##") + ", W1t " + (x.W1t / W).ToString("0.##") + ", W1b " + (x.W1b / W).ToString("0.##") + ", W1pl " + (x.W1pl / W).ToString("0.##") + ", Az " + (x.aZ / A).ToString("0.##") + " x plain"); beam(name, s, c24); };
        changed("plain", x => { }); changed("W1 half", x => { x.W1t = x.W1b = W / 2; }); changed("W2 half", x => { x.W2t = x.W2b = 0.3 * 0.0036 / 12; }); changed("A half", x => { x.aX = A / 2; }); changed("Iy half", x => { x.Iy = Iy / 2; }); changed("Iz half", x => { x.Iz = Iz / 2; }); changed("Az half", x => { x.aZ = A * 5 / 12; });
        Joist j = Example(); j.Mk = 14; j.Vk = 12; JoistSectionFunction.Assigned made = JoistSectionFunction.Make(m, j, 1); IAxisVMMaterial jm = m.Materials.Item[made.Material]; Console.WriteLine("      joist material: fvkz " + jm.fvkz + ", fvky " + jm.fvky + ", fc90kz " + jm.fc90kz + ", GammaM " + jm.GammaM + ", fmk " + jm.fmk + ", type " + jm.TimberType); beam("I-joist", made.Section, made.Material);
        IAxisVMMaterial cc = m.Materials.Item[c24]; Console.WriteLine("      C24: fvkz " + cc.fvkz + ", fvky " + cc.fvky + ", fc90kz " + cc.fc90kz + ", fc90ky " + cc.fc90ky + ", ft90k " + cc.ft90k + ", GammaM " + cc.GammaM + ", kcr " + cc.kcr + ", S " + cc.S + ", type " + cc.TimberType);
        foreach (ETimberType type in new[] { ETimberType.ttLVL, ETimberType.ttSoftWood, ETimberType.ttOther }) foreach (double h in type == ETimberType.ttLVL ? new[] { 0.3, 0.2, 0.4 } : new[] { 0.3, 0.2 })
        {
            string name = type.ToString().Substring(2) + " " + h * 1000; int id = m.Materials.AddTimber(ENationalDesignCode.ndcEuroCode, "Eurocode", "Test", name, 0x7FB5D8, 0x305070, 11e6, 11e6 / 30, 11e6 / 30, 0.2, 0.2, 0.2, 5e-6, 5e-6, 5e-6, 420); IAxisVMMaterial t = m.Materials.Item[id]; t.TimberType = type; t.Gmean = 690e3; t.E005 = 7.4e6; t.fmk = 24e3; t.ft0k = 14.5e3; t.ft90k = 400; t.fc0k = 21e3; t.fc90kz = t.fc90ky = 2500; t.fvkz = t.fvky = 4000; t.GammaM = 1.3; t.kcr = 1; t = m.Materials.Item[id]; Console.WriteLine("      " + name + ": S " + t.S + ", kcr " + t.kcr + ", GammaM " + t.GammaM + ", fvkz " + t.fvkz); beam(name, m.CrossSections.AddRectangular("s " + name, 0.06, h, ECrossSectionProcess.cspOther), id);
        }
        foreach (int l in lines) { RTimberDesignParameters old = new RTimberDesignParameters { BreakAtElements = No }; old.EC_SIA_ITA.Ky = 1; old.EC_SIA_ITA.Kz = 1; old.EC_SIA_ITA.Klt = 1; old.EC_SIA_ITA.LoadPosition = ELoadPositionType.lptAxis; int rc = m.TimberDesignMembers.Add(ref old, Ids(l)); if (rc <= 0) Console.WriteLine("      design member on " + names[lines.IndexOf(l)] + ": error " + rc); }
        for (int i = 1; i <= m.TimberDesignMembers.Count; i++) { RTimberDesignParameters_V173 x = new RTimberDesignParameters_V173(); m.TimberDesignMembers.GetDesignParameters_V173(i, ref x); if (i == 1) Console.WriteLine("      as added: Ky " + x.EC.Ky + ", Kz " + x.EC.Kz + ", Klt " + x.EC.Klt + ", Buckling " + x.EC.Buckling + ", LTB " + x.EC.LTB); x.EC.Ky = x.EC.Kz = x.EC.Klt = 1; x.EC.Buckling = x.EC.LTB = Yes; int rc = m.TimberDesignMembers.SetDesignParameters_V173(i, ref x); if (rc <= 0) Console.WriteLine("      parameters: error " + rc); }
        Solve("Own design"); AxisVMTimberDesignResults d = m.Results.TimberDesignResults; Console.WriteLine("      design members " + m.TimberDesignMembers.Count);
        Func<int, double[]> use = i => { int per; Array r; string combo; d.GetTimberDesignResultsByLoadCaseId(i + 1, q, 1, EAnalysisType.atLinearStatic, out per, out r, out combo); RTimberDesignResult[] all = r.Cast<RTimberDesignResult>().ToArray(); return Enumerable.Range(0, per).Select(k => Enumerable.Range(0, all.Length / per).Max(z => Math.Abs(all[z * per + k].DesignValue))).ToArray(); };
        double[] plain = use(0), mine = use(names.IndexOf("I-joist")); double kmod = 6.25e6 / 9e5 / (24 / 1.3) / plain[0]; Console.WriteLine("      k_mod " + kmod.ToString("0.###")); Near(plain[3], 1.5 * 5000 / (0.67 * 18000) / (4 * kmod / 1.3), 2e-3, "AxisVM takes shear on width x depth"); Near(use(6)[3], plain[3], 1e-6, "whatever the shear area is"); Near(use(1)[0], 2 * plain[0], 1e-3, "bending with the W of the section");
        Near(mine[0], 6.25 / (14 * kmod / 1.2), 2e-3, "I-joist in the design of AxisVM: M / (M_k k_mod / 1.2)"); Near(mine[3], 5 / (12 * kmod * (0.4 / 0.6) / 1.2), 2e-3, "I-joist in the design of AxisVM: V / (V_k k_mod / 1.2), k_mod of the web at its worst ratio");
        foreach (int c1 in new[] { q, n, v })
            for (int i = 0; i < m.TimberDesignMembers.Count; i++)
            {
                int per; Array r; string combo; int rc = d.GetTimberDesignResultsByLoadCaseId(i + 1, c1, 1, EAnalysisType.atLinearStatic, out per, out r, out combo); if (rc <= 0 || r == null) { Console.WriteLine("      " + names[i] + ": error " + rc); continue; }
                RTimberDesignResult[] all = r.Cast<RTimberDesignResult>().ToArray(); if (per <= 0) per = 1; string s = ""; for (int k = 0; k < per; k++) { double most = 0; for (int z = k; z < all.Length; z += per) most = Math.Max(most, all[z].LimitValue != 0 ? Math.Abs(all[z].DesignValue / all[z].LimitValue) : Math.Abs(all[z].DesignValue)); if (most != 0) s += "  [" + k + "] " + most.ToString("0.000"); }
                Console.WriteLine("      " + (c1 == q ? "bend " : c1 == n ? "push " : "pull ") + names[i].PadRight(12) + s);
            }
    }
}
