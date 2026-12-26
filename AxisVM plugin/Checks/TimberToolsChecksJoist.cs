using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AxisVM;
using AxisVM_plugin.Core;
using AxisVM_plugin.Functions;
using Nextra.Results;

internal static partial class TimberToolsChecks
{
    /// <summary>A made-up joist; the values of a real maker stay in the table on the PC.</summary>
    private static Joist Example(string name = "Example 60x300") { return new Joist { Name = name, Family = "Example", Bf = 60, Hf = 40, H = 300, Bw = 10, Weight = 4.1, E = 13000, E05 = 11000, Fm = 40, Ft = 28, Fc = 28, EI = 1000, GA = 4000 }; }

    private static void JoistMath()
    {
        JoistSectionValues v = JoistSectionValues.Of(Example());
        Near(v["EA"], 2 * 13000 * 60 * 40 / 1e3, 1e-9, "I-joist: EA = 2 E b h of the flanges [kN]"); Near(v["EIz"], 2 * 13000.0 * 40 * 60 * 60 * 60 / 12 / 1e9, 1e-9, "I-joist: EIz = 2 E h b³/12 [kNm²]");
        Near(v.Iy * 13000 / 1e9, 1000, 1e-9, "I-joist: E x Iy gives the declared EI"); Near(v.Az * JoistSectionValues.G / 1e3, 4000, 1e-9, "I-joist: G x Az gives the declared GA"); Near(v.Density * v.A / 1e6, 4.1, 1e-9, "I-joist: density x A gives the declared mass");
        Near(JoistSectionValues.Torsion(100, 100), 0.1406 * 1e8, 0.005, "torsion constant of a square (Roark 0.1406 a⁴)"); Near(JoistSectionValues.Torsion(200, 100), 0.229 * 200 * 1e6, 0.005, "torsion constant of 2:1 (0.229 b t³)");
        Joist none = Example(); none.EI = double.NaN; Refuses(delegate { JoistSectionValues.Of(none); }, "a joist without EI is refused");
        // an own joist: flanges and web of different material, by hand
        TimberMaterial lvl = new TimberMaterial { Name = "LVL", E = 13800, G = 600, Rho = 510 }, osb = new TimberMaterial { Name = "OSB", Board = true, E = 3800, G = 1080, Rho = 600 };
        Joist own = TimberMaterials.Joist("Own", 58, 39, 300, 10, lvl, osb); JoistSectionValues ov = JoistSectionValues.Of(own); double webI = 10 * Math.Pow(222, 3) / 12, flangeI = 58 * (300.0 * 300 * 300 - 222.0 * 222 * 222) / 12;
        Near(ov["EIy"], (13800 * flangeI + 3800 * webI) / 1e9, 1e-9, "own joist: EI of flanges and web [kNm²]"); Near(ov["GAz"], 1080 * 10 * 300 / 1e3, 1e-9, "own joist: GA = G b h of the web [kN]"); Near(ov["EA"], 2 * 13800 * 58 * 39 / 1e3, 1e-9, "own joist: EA of the flanges [kN]");
        Near(ov.Mass, (2 * 58 * 39 * 510 + 10 * 222 * 600) / 1e6, 1e-9, "own joist: mass from the two densities [kg/m]"); own.EI = 1234; Near(JoistSectionValues.Of(own)["EIy"], 1234, 1e-12, "own joist: a declared EI wins over the calculated one");
        string before = Environment.GetEnvironmentVariable("NEXTRA_TOOLBOX_DATA"); Environment.SetEnvironmentVariable("NEXTRA_TOOLBOX_DATA", Path.Combine(folder, "data")); if (File.Exists(JoistTables.OwnFile)) File.Delete(JoistTables.OwnFile);
        own.EI = double.NaN; own.Name = "Own \"a\", 58"; JoistTables.Save(own); own.H = 360; JoistTables.Save(own); List<Joist> shipped = JoistTables.BuiltIn(); Check(shipped.Count == 239 && shipped.All(j => j.EI > 0) && JoistTables.Load().Count == 240, "without a table on this PC: the " + shipped.Count + " joists of the toolbox, and the own one"); Joist kept = JoistTables.Load().Single(j => j.Family == JoistTables.OwnFamily); Environment.SetEnvironmentVariable("NEXTRA_TOOLBOX_DATA", before);
        Check(kept.Name == own.Name && kept.H == 360 && kept.WebMaterial == "OSB" && Math.Abs(JoistSectionValues.Of(kept)["EIy"] / JoistSectionValues.Of(own)["EIy"] - 1) < 1e-12, "own joist: kept once, and gives the same stiffness when read again");
        string mat = Path.Combine(folder, "materials test.csv"); File.WriteAllText(mat, "id,family,E0_mean,G_mean,rho_mean,status\nOSB3-18,Panel,3800,1080,600,VERIFY\nNo G,Panel,3800,0,600,EN\nGL24h,Glulam,11500,650,420,EN\n");
        List<TimberMaterial> list = TimberMaterials.Read(mat); Check(list.Count == 2 && list[0].Board && list[0].Unverified && !list[1].Board && TimberMaterials.Find(list, "GL 24h") == list[1], "materials: boards, unchecked values and names are read; a row without G is left out");
        string csv = Path.Combine(folder, "joists test.csv");
        File.WriteAllText(csv, "# remark\r\nname;b_f_mm;h_f_mm;h_mm;b_w_mm;weight_kg_m;E_mean_MPa;EI_kNm2;GA_kN;R_end_45;R_end_45_s;R_end_89;source\r\n\"A; 1\";60;40;300;10;4.1;13000;1000;4000;9.5;11;15;\"He said \"\"yes\"\"\"\r\n");
        List<Joist> read = JoistTables.Read(csv); Check(read.Count == 1 && read[0].Name == "A; 1" && read[0].Source == "He said \"yes\"" && read[0].End.Count == 2 && read[0].End[0][2] == 11 && double.IsNaN(read[0].End[1][2]), "joist table: semicolons, quotes, remarks and bearing lengths are read");
        File.WriteAllText(csv, "name,b_f_mm,h_f_mm,h_mm,b_w_mm,weight_kg_m,E_mean_MPa,EI_kNm2\nB,60,40,,10,4,13000,1000\n"); Refuses(delegate { JoistTables.Read(csv); }, "joist table: an empty depth is refused");
        Check(JoistTables.Find(new[] { Example() }, "example 60X300 (2)") != null, "a section name leads back to its joist, also the second one of that name");
        // names that tell the joist, and the joist found from a section of the model
        List<TimberMaterial> plain = TimberMaterials.Load(null, null); TimberMaterial osb3 = TimberMaterials.Find(plain, "OSB3"); Check(osb3 != null && osb3.Board && osb3.G == 1080 && osb3.E == 3800 && TimberMaterials.Find(plain, "OSB/4").Board, "OSB/3 and OSB/4 are there without any file on this PC");
        List<Joist> fji = JoistTables.BuiltIn(); List<TimberMaterial> two = new List<TimberMaterial> { new TimberMaterial { Name = "Kerto-S", E = 13800, G = 600, Rho = 510, E05 = 11600, Fm = 44, Ft = 35, Fc = 35, Fv = 4.1 }, new TimberMaterial { Name = "OSB/3", Board = true, E = 3800, G = 1080, Rho = 600, Fm = 15, Fv = 6.8 } };
        Joist f300 = fji.First(j => j.Name == "FJI 58x300"); string tells = JoistNames.Own(58, 39, 300, 10, "Kerto-S", "OSB/3"); Func<string, double, double, double, string, JoistMatch> match = (section, b, h, ei, chosen) => JoistMatch.Find(section, b, h, ei, fji, two, chosen); Joist f36 = fji.First(j => j.Name == "FJI 45x300-36");
        Check(JoistNames.Of(f300) == "FJI58x300_LVL_OSB" && tells == "I58x300-39-10_KertoS_OSB3" && JoistNames.Of(Example()) == "Example 60x300", "names: " + JoistNames.Of(f300) + ", " + tells);
        Check(fji.All(j => match(JoistNames.Of(j), j.Bf, j.H, j.EI, null).Joist == j && match(j.Name + " (2)", j.Bf, j.H, j.EI, null).Joist == j), "each of the " + fji.Count + " joists is found by its new name and by its old one");
        JoistMatch built = match(tells, 58, 300, 0, null); Joist hand = TimberMaterials.Joist("x", 58, 39, 300, 10, two[0], two[1]); Check(built.Joist != null && built.Joist.Family == JoistTables.OwnFamily && Math.Abs(JoistSectionValues.Of(built.Joist)["EIy"] / JoistSectionValues.Of(hand)["EIy"] - 1) < 1e-12 && built.How.StartsWith("from the sizes"), "an own joist is built again from its name alone: " + built.How);
        Check(fji.All(j => match("Floor joist", j.Bf, j.H, j.EI, null).Joist == j), "a section with another name: each joist of the table is found by its size and stiffness alone"); Check(match("Floor joist", 45, 300, f36.EI * 1.2, null).Joist == null && match("I58x300-39-10_Kerto-X_OSB3", 58, 300, 0, null).Joist == null && match("I58x300-39-10_Kerto-X_OSB3", 58, 300, f300.EI, null).Joist == null && match("120x360", 120, 360, 5000, null).Joist == null, "another stiffness, an unknown material or a solid beam: nothing is guessed");
        JoistMatch vague = match("I58x300", 58, 300, 0, null); Check(fji.Count(j => j.Bf == 58 && j.H == 300) > 1 && vague.Joist == null && vague.Offer.Take(2).All(j => j.Bf == 58 && j.H == 300), "I58x300 can be more than one joist: it has to be chosen, those of this size come first");
        Check(match(JoistNames.Of(f300), 58, 300, f300.EI, "FJI 58x300-45").Joist.Name == "FJI 58x300-45", "a joist chosen by hand wins over the name"); Check(match(JoistNames.Of(f300), 58, 300, f300.EI * 1.1, null).Differs.Contains("EI") && match(JoistNames.Of(f300), 58, 300, f300.EI * 1.01, null).Differs == "", "a model with another stiffness than the joist is told");
        JoistChoices.Set("C:\\a, b.axs", "S \"1\"", "FJI 58x300-39"); JoistChoices.Set("C:\\a, b.axs", "S \"1\"", "FJI 58x300-45"); JoistChoices.Set("other.axs", "S \"1\"", "x"); Check(JoistChoices.Get("c:\\A, b.axs", "S \"1\"") == "FJI 58x300-45" && JoistChoices.Get("C:\\a, b.axs", "S2") == null && JoistChoices.Get("", "x") == null, "the last choice is kept for its model"); JoistChoices.Set("C:\\a, b.axs", "S \"1\"", null); Check(JoistChoices.Get("C:\\a, b.axs", "S \"1\"") == null && JoistChoices.Get("other.axs", "S \"1\"") == "x", "and can be forgotten");
        if (File.Exists(JoistTables.File))
        {
            List<Joist> all = JoistTables.Load(); int ok = 0; foreach (Joist j in all) { JoistSectionValues x = JoistSectionValues.Of(j); if (x.A > 0 && x.Az > 0 && Math.Abs(x.Az * JoistSectionValues.G / 1e3 / x["GAz"] - 1) < 1e-9 && x.It > 0 && x.Density > 100) ok++; } Check(ok == all.Count && all.Select(j => j.Name).Distinct().Count() == all.Count, "the table on this PC: all " + all.Count + " joists give a section, each name once");
            // I about the axis = 2 (b h³/12 + A e²) E of the flanges, plus the web: must be near the declared EI
            double worst = all.Max(j => { double e = (j.H - j.Hf) / 2, i = 2 * (j.Bf * Math.Pow(j.Hf, 3) / 12 + j.Bf * j.Hf * e * e), w = (double.IsNaN(j.Ew) ? 3000 : j.Ew) * j.Bw * Math.Pow(j.H - 2 * j.Hf, 3) / 12; return Math.Abs((j.E * i + w) / 1e9 / j.EI - 1); });
            Check(worst < 0.08, "the table on this PC: declared EI against flanges + web by hand, largest difference " + (worst * 100).ToString("0.0") + " %");
        }
        else Console.WriteLine("      no joist table on this PC: only the made-up joist was checked");
    }

    private static void JoistLive()
    {
        Joist j = Example(); double L = 5, q = 3; RPoint3d e0 = new RPoint3d();
        int c24 = m.Materials.AddFromCatalog(ENationalDesignCode.ndcEuroCode, "C24"), old = m.CrossSections.AddRectangular("58x300", 0.058, 0.3, ECrossSectionProcess.cspOther), lc = Case("Q"), sw = Case("SW");
        List<int> mid = new List<int>(), lines = new List<int>(); string[] what = { "beam", "rib" };
        for (int i = 0; i < 2; i++)
        {
            int a = m.Nodes.Add(0, i, 0), b = m.Nodes.Add(L / 2, i, 0), c = m.Nodes.Add(L, i, 0); mid.Add(b); Support(a, 1, 1, 1, 1, 0, 1); Support(c, 0, 1, 1, 0, 0, 0);
            foreach (int l in new[] { Line(a, b), Line(b, c) })
            {
                lines.Add(l); if (i == 0) m.Lines.Item[l].DefineAsTimberBeam(c24, 1, 0.6, old, old, ref e0, ref e0); else m.Lines.Item[l].DefineAsTimberRib(c24, 1, 0.6, old, old, ref e0, ref e0); int r;
                if (i == 0) { RLoadBeamDistributed d = new RLoadBeamDistributed { LoadCaseId = lc, LineId = l, SystemGLR = ESystem.sysGlobal, qz1 = -q, qz2 = -q, Position2 = L / 2, DistributionType = EBeamRibDistributionType.brdtLength, Trapezoid = No }; r = m.Loads.AddBeamDistributed(ref d); m.Loads.AddBeamSelfWeight(l, sw); }
                else { RLoadRibDistributed d = new RLoadRibDistributed { LoadCaseId = lc, LineId = l, SystemGLR = ESystem.sysGlobal, qz1 = -q, qz2 = -q, Position2 = L / 2, DistributionType = EBeamRibDistributionType.brdtLength, Trapezoid = No }; r = m.Loads.AddRibDistributed(ref d); m.Loads.AddRibSelfWeight(l, sw); }
                Check(r > 0, "load on the " + what[i]);
            }
        }
        // a pinned member whose hinge and local axis must survive
        int p = m.Nodes.Add(0, 5, 0), p2 = m.Nodes.Add(3, 5, 0), pinned = Line(p, p2); m.Lines.Item[pinned].DefineAsTimberBeam(c24, 1, 0.6, old, old, ref e0, ref e0); Support(p, 1, 1, 1, 1, 1, 1); Support(p2, 1, 1, 1, 1, 1, 1);
        RReleases rs = new RReleases(), re = new RReleases(); m.Lines.Item[pinned].GetStartReleases(ref rs); re = rs; re.yy.ReleaseType = EReleaseType.rtHinged; Check(m.Lines.Item[pinned].SetEndReleases(ref re) > 0, "hinge at the end of the third beam"); lines.Add(pinned);
        int loads = m.Loads.Count, sections = m.CrossSections.Count, materials = m.Materials.Count;

        JoistSectionFunction.Assigned done = JoistSectionFunction.Run(m, j, lines, 2, true); foreach (string n in done.Notes) Console.WriteLine("      note: " + n);
        Check(done.Changed == lines.Count, "all lines have the I-joist (" + done.Changed + ")"); Check(m.CrossSections.Count == sections + 1 && m.Materials.Count == materials + 1, "one section and one material were made");
        Check(lines.All(l => m.Lines.Item[l].LineType == ELineType.ltRib), "the beams became ribs"); Check(m.Loads.Count == loads, "the loads are still there: " + m.Loads.Count + " of " + loads);
        RReleases now = new RReleases(); m.Lines.Item[pinned].GetEndReleases(ref now); Check(now.yy.ReleaseType == EReleaseType.rtHinged && now.zz.ReleaseType == re.zz.ReleaseType, "the hinge is still there");
        int mt, sc, s1, s2; double kdef; m.Lines.Item[lines[0]].GetTimberRibData(out mt, out sc, out kdef, out s1, out s2, ref e0, ref e0); Check(sc == 2 && Math.Abs(kdef - 0.8) < 1e-6 && mt == done.Material && s1 == done.Section && s2 == s1, "service class 2, kdef 0.8 (class " + sc + ", kdef " + kdef + ", material " + mt + " of " + done.Material + ", sections " + s1 + " and " + s2 + " of " + done.Section + ")");
        JoistSectionFunction.Assigned again = JoistSectionFunction.Run(m, j, new List<int>(), 2, true); Check(again.Section == done.Section && again.Material == done.Material && m.CrossSections.Count == sections + 1, "a second time uses the same section and material");
        Joist other = Example(); other.EI = 900; again = JoistSectionFunction.Run(m, other, new List<int>(), 2, true); Check(again.Section != done.Section && m.CrossSections.Item[again.Section].Name == "Example 60x300 (2)", "the same name with another EI makes a second section: " + m.CrossSections.Item[again.Section].Name);

        // GL24h and C27 have the same E but another G: same name and sizes must not share a section
        Environment.SetEnvironmentVariable("NEXTRA_TOOLBOX_DATA", Path.Combine(folder, "data")); TimberMaterial web = new TimberMaterial { Name = "OSB", Board = true, E = 3800, G = 1080, Rho = 600 };
        Func<double, int> made = g => JoistSectionFunction.Run(m, TimberMaterials.Joist("Same name", 60, 40, 300, 10, new TimberMaterial { Name = "G" + g, E = 11500, G = g, Rho = 450 }, web), new List<int>(), 1, true).Section;
        int sa = made(650), sb = made(720); Check(sa != sb && made(650) == sa && made(720) == sb, "same name and E but another G of the flange: two sections, each found again (" + sa + ", " + sb + ")"); string told = JoistNames.Own(89, 39, 400, 10, "Kerto-S", "OSB/3"); JoistSectionFunction.Assigned long_ = JoistSectionFunction.Run(m, TimberMaterials.Joist(told, 89, 39, 400, 10, new TimberMaterial { Name = "Kerto-S", E = 13800, G = 600, Rho = 510 }, web), new List<int>(), 1, true); Check(m.CrossSections.Item[long_.Section].Name == told && m.Materials.Item[long_.Material].Name == told, "AxisVM keeps the whole name: " + m.CrossSections.Item[long_.Section].Name + " / " + m.Materials.Item[long_.Material].Name); Environment.SetEnvironmentVariable("NEXTRA_TOOLBOX_DATA", null);
        LiveResults live = Solve("Joist"); ResultTable move = Table(live, "displacements", "Q"), held = Table(live, "nodal_reactions", "Q"), weight = Table(live, "nodal_reactions", "SW");
        Console.WriteLine("      cases " + string.Join(", ", live.Cases.Select(c => c.Name + (c.Nonlinear ? " nonlinear" : ""))) + "; nodes with displacement: " + string.Join(" ", move.Rows.Take(12).Select(r => r.Element.Id + "@" + string.Join("/", r.Point.Select(x => x.ToString("0.##"))))) + "; mid " + string.Join(" ", mid));
        double w = (5 * q * Math.Pow(L, 4) / 384 / 1000 + q * L * L / 8 / 4000) * 1000 * 1.8;
        for (int i = 0; i < 2; i++)
        {
            Near(-move.Rows.First(r => r.Element.Id == mid[i]).Values[2], w, 0.005, "was a " + what[i] + ": deflection = (5qL⁴/384EI + qL²/8GA) x (1 + kdef) [mm]");
            Near(Math.Abs(held.Rows.Where(r => Math.Abs(r.Point[1] - i) < 0.01).Sum(r => r.Values[2])), q * L, 0.001, "was a " + what[i] + ": its load is still on it [kN]");
            Near(Math.Abs(weight.Rows.Where(r => Math.Abs(r.Point[1] - i) < 0.01).Sum(r => r.Values[2])), 4.1 * 9.81 * L / 1000, 0.002, "was a " + what[i] + ": self-weight from the declared mass [kN]");
        }
        PropertySet back = ModelProperties.Find(live.Properties, "section", m.CrossSections.Item[done.Section].Name); Check(back != null, "the properties read back know the section");
        Check(LineSection.IsEquivalent(m.CrossSections.Item[done.Section]) && !LineSection.IsEquivalent(m.CrossSections.Item[old]), "the I-joist section is known as a stand-in, a real rectangle is not");
        // the other tool must not "enlarge" the stand-in
        string why = LineSection.Change(m, lines[0], delegate { return old; }, c24, 1, 0.6); Check(why == null, "and back to a timber rectangle" + (why == null ? "" : ": " + why));
    }
}
