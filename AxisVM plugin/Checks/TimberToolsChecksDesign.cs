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
    private static double Eta(List<CheckRow> rows, string name) { return rows.First(r => r.Name == name).Eta; }

    /// <summary>The printed formulas of the checks: each gives what the tool has, and together they lead to the resistance of the row, and to the effect when that is not simply a force of the model.</summary>
    private static void Works(IEnumerable<CheckRow> rows, string name)
    {
        Nextra.Report.ReportPaper p = new Nextra.Report.ReportPaper("t", "t", ""); int n = 0, bare = 0; List<string> loose = new List<string>();
        foreach (CheckRow r in rows)
        {
            if (!r.Done) continue; if (r.Work == null) { bare++; loose.Add("no formula: " + r.Name); continue; } List<double> got = new List<double>(); r.Work((formula, unit, clause, was, values) => { double v = p.Step(formula, unit, clause, was, values); got.Add(v); foreach (object x in values) if (x is double) got.Add((double)x); return v; });
            foreach (double want in r.Unit == "N/mm²" ? new[] { r.Ed, r.Rd } : new[] { r.Rd }) if (want != 1 && !got.Any(v => Math.Abs(Math.Abs(v) - want) <= 1e-6 * Math.Max(1e-6, want))) loose.Add(r.Name + ": " + want.ToString("0.####") + " " + r.Unit + " is not in its formulas"); n++;
        }
        Check(n > 0 && p.Wrong.Count == 0 && loose.Count == 0, name + ": " + p.Formulas + " printed formulas of " + n + " checks give the result of the tool" + (p.Wrong.Count + loose.Count > 0 ? " | " + string.Join(" | ", p.Wrong.Concat(loose).Take(6)) : ""));
    }

    /// <summary>A report as a file: web page, or PDF. Every formula in it has the value of the tool, or Save refuses.</summary>
    private static void Paper(Nextra.Report.ReportPaper p, string name, bool pdf)
    {
        string remark, file = Path.Combine(folder, "report-" + name + (pdf ? ".pdf" : ".html")); File.Delete(file); string said; try { said = p.Save(file, out remark) == file && new FileInfo(file).Length > 5000 ? "" : "not made. " + remark; p.Save(Path.ChangeExtension(file, ".tex"), out remark); } catch (Exception ex) { said = ex.Message; } Check(said.Length == 0, "report " + name + ", " + p.Formulas + " formulas " + said);
    }

    private static void JoistCheckMath()
    {
        // made-up joist with round numbers: 2 flanges 50 x 40, web 10 x 220, depth 300
        Joist j = new Joist { Name = "Example", Bf = 50, Hf = 40, H = 300, Bw = 10, E = 12000, E05 = 10000, Fm = 40, Ft = 30, Fc = 30, Fwm = 7, Fv = 7, Fvp = 2, Ew = 3000, Gw = 1000, Mk = 13, Vk = 12, FlangeMaterial = "LVL" }; j.End.Add(new[] { 45, 10, 12.0 }); j.End.Add(new[] { 90, 15, double.NaN });
        JoistUse u = new JoistUse { Joist = j, GammaM = 1.3, Restraint = 300, EndLength = 60 }; JoistForces f = new JoistForces { M = 5, V = 4, End = 4 };
        List<CheckRow> a = JoistDesign.Check(JoistMethod.Approval, u, f, LoadDuration.MediumTerm); Works(a, "report, approval");
        foreach (string flange in new[] { "LVL", "C24", "GL24h" }) foreach (int sc in new[] { 1, 2 }) { Joist k = new Joist { Bf = 50, Hf = 40, H = 300, Bw = 10, E = 12000, E05 = 10000, Fm = 40, Ft = 30, Fc = 30, Fwm = 7, Fv = 7, Fvp = 2, Ew = 3000, Gw = 1000, FlangeMaterial = flange }; Works(JoistDesign.Check(JoistMethod.Eurocode2026, new JoistUse { Joist = k, ServiceClass = sc, Restraint = sc == 1 ? 900 : 60 }, new JoistForces { M = -5, V = 4, N = sc == 1 ? 3 : -6 }, LoadDuration.ShortTerm), "report, Eurocode, " + flange + ", service class " + sc); }
        Near(Eta(a, "Bending"), 5 / (13 * 0.8 / 1.3), 1e-9, "approval: M / (M_k k_mod / gamma)"); Near(Eta(a, "Shear"), 4 / (12 * 0.7 / 1.3), 1e-9, "approval: shear with k_mod of the web"); Near(Eta(a, "Bearing at an end"), 4 / (10 * 0.8 / 1.3), 1e-9, "approval: 60 mm bearing takes the 45 mm value");
        double If = 2 * (50 * Math.Pow(40, 3) / 12 + 2000 * 130 * 130), Iw = 10 * Math.Pow(220, 3) / 12, EI = 12000 * If + 3000 * Iw; List<CheckRow> e = JoistDesign.Eurocode(u, f, LoadDuration.MediumTerm, false);
        Near(e[0].Ed, 5e6 * 12000 * 150 / EI, 1e-9, "(8.117) outer fibre [N/mm²]"); Near(e[2].Ed, 5e6 * 12000 * 130 / EI, 1e-9, "(8.120) mean of the flange [N/mm²]"); Near(e[3].Ed, 5e6 * 3000 * 110 / EI, 1e-9, "(8.122) web [N/mm²]");
        double rel = Math.Sqrt(12) * 6 / Math.PI * Math.Sqrt(0.003), beta = 0.001 * Math.PI * Math.Sqrt(1000) * 0.75, phi = 0.5 * (1 + beta * (rel - 0.3) + rel * rel); Near(JoistDesign.Kc(j, 1, 300), 1 / (phi + Math.Sqrt(phi * phi - rel * rel)), 1e-9, "(8.40) k_c, side restraints at 300 mm"); Near(JoistDesign.Fc(j, 2), 24.9, 1e-9, "f_c of LVL in service class 2 x 0.83");
        Near(e[4].Rd, 10 * 220 * (1 + 40 / 220.0) * 0.7 * 7 / 1.2 / 1000, 1e-9, "(8.125) web in shear, h_web below 35 b_web [kN]"); Near(e[5].Ed, 4000 * 12000 * 2000.0 * 130 / (EI * 80), 1e-9, "(8.126) glue line [N/mm²]"); Near(e[5].Rd, Math.Pow(20 / 40.0, 0.8) * 0.7 * 2 / 1.3, 1e-9, "(8.126) strength, flange deeper than 4 b_ef [N/mm²]");
        Check(Eta(JoistDesign.Eurocode(u, f, LoadDuration.MediumTerm), "Flange, outer fibre") > e[0].Eta, "after creep of the web the flange carries more"); u.Restraint = 600; Check(double.IsNaN(Eta(JoistDesign.Approval(u, f, LoadDuration.MediumTerm), "Bending")), "the declared moment is not used for restraints at 600 mm"); u.EndLength = 40; Check(!JoistDesign.Bearing(u, f, LoadDuration.MediumTerm)[0].Done, "a bearing shorter than the declared ones is not accepted");
        Refuses(delegate { JoistDesign.Kmod(false, 3, LoadDuration.ShortTerm); }, "service class 3 is refused");
        // deflection: uniform load, 5 m; and a cantilever 1 m behind it, all from M and V
        int n = 201; double[] x = Enumerable.Range(0, n).Select(i => 5.0 * i / (n - 1)).ToArray(), b, s, start, end; JoistDesign.Deflection(x, x.Select(t => t * (5 - t) / 2).ToArray(), 1000, 5000, false, null, out b, out s, out start, out end);
        Near(b[100], 5 * 625 / 384.0, 1e-3, "deflection, bending 5 q L⁴ / 384 EI [mm]"); Near(s[100], 25 / 8.0 / 5000 * 1000, 1e-3, "deflection, shear q L² / 8 GA [mm]"); Near(end[0], -125 / 24.0 / 1000, 1e-3, "slope at the support q L³ / 24 EI");
        double[] c = Enumerable.Range(0, n).Select(i => 1.0 * i / (n - 1)).ToArray(); JoistDesign.Deflection(c, c.Select(t => t - 1).ToArray(), 1000, 5000, true, new double[] { 0, 0 }, out b, out s, out start, out end); Near(b[n - 1], 1 / 3.0, 1e-3, "cantilever, P L³ / 3 EI down [mm]"); Near(s[n - 1], 0.2, 1e-3, "cantilever, P L / GA down [mm]");
        // a rib as AxisVM gives it: 4 pieces of 1.25 m, mean shear and straight moments under q = 3, against q x (L - x) / 2; then a point load at mid-span
        double[] rx = { 0, 1.25, 1.25, 2.5, 2.5, 3.75, 3.75, 5 }, m2, v2; int[] f0 = { 0, 2, 4, 6 }, f1 = { 1, 3, 5, 7 }; double lift = 3 * 1.25 * 1.25 / 12; JoistDesign.Recover(rx, rx.Select(t => 1.5 * t * (5 - t) + lift).ToArray(), new[] { 5.625, 3.75, 3.75, 0, 0, -3.75, -3.75, -5.625 }, f0, f1, out m2, out v2);
        Check(rx.Select((t, i) => Math.Abs(m2[i] - 1.5 * t * (5 - t)) + Math.Abs(v2[i] - 3 * (2.5 - t))).Max() < 1e-9, "forces of a rib recovered from its mesh pieces, uniform load"); JoistDesign.Recover(rx, rx.Select(t => 2 * Math.Min(t, 5 - t)).ToArray(), new double[] { 2, 2, 2, 0, 0, -2, -2, -2 }, f0, f1, out m2, out v2); Check(Math.Abs(m2[3] - 5) < 1e-9 && v2.All(t => Math.Abs(Math.Abs(t) - 2) < 1e-9), "a point load at a node is not taken for a line load");
        JoistOracle();
    }

    /// <summary>Two spans of 4 m and 1 m overhang, G permanent and Q medium-term, no ULS combinations in the model; and a single span of 5 m with N.</summary>
    private static void JoistCheckLive()
    {
        Joist j = Example(); j.Mk = 14; j.Vk = 16; j.E05 = j.E * 0.85; j.Fm = 40; j.Ft = 30; j.Fc = 30; j.Fwm = 7; j.Fv = 7; j.Fvp = 2; j.Ew = 3000; j.FlangeMaterial = "LVL"; j.End.Clear(); j.Inner.Clear(); j.End.Add(new[] { 45, 10, 12.0 }); j.Inner.Add(new[] { 89, 20, 22.0 }); RPoint3d e0 = new RPoint3d(); int c24 = m.Materials.AddFromCatalog(ENationalDesignCode.ndcEuroCode, "C24"), old = m.CrossSections.AddRectangular("60x300", 0.06, 0.3, ECrossSectionProcess.cspOther);
        int perm = m.LoadGroups.Add("Dead", ELoadGroupType.lgtPermanent, No, EGroupCombinationType.gctAdditive), live = m.LoadGroups.Add("Floor", ELoadGroupType.lgtIncidental, No, EGroupCombinationType.gctExclusive), g = m.LoadCases.AddWithGroup("G", ELoadCaseType.lctStandard, perm), q = m.LoadCases.AddWithGroup("Q", ELoadCaseType.lctStandard, live); m.LoadCases.set_LoadDurationClass(q, ELoadDurationClass.ldcMedium); double psi2 = m.LoadGroups.Item[live].Psi2;
        double[] x = { 0, 4, 8, 9 }; int[] n = x.Select(at => m.Nodes.Add(at, 0, 0)).ToArray(); List<int> two = new List<int> { Line(n[0], n[1]), Line(n[2], n[1]), Line(n[2], n[3]) }; int a = m.Nodes.Add(0, 3, 0), b = m.Nodes.Add(5, 3, 0); List<int> one = new List<int> { Line(a, b) };   // the second span is drawn backwards
        foreach (int l in two.Concat(one)) { m.Lines.Item[l].DefineAsTimberRib(c24, 1, 0.6, old, old, ref e0, ref e0); double len = m.Lines.Item[l].Length; Push(l, g, len, 0, 0, -0.6); Push(l, q, len, 0, 0, -1.5); }
        Support(n[0], 1, 1, 1, 1, 0, 1); Support(n[1], 0, 1, 1, 0, 0, 0); Support(n[2], 0, 1, 1, 0, 0, 0); Support(a, 1, 1, 1, 1, 0, 1); Support(b, 0, 1, 1, 0, 0, 0); JoistSectionFunction.Run(m, j, two.Concat(one).ToList(), 1, true); Solve("Joist check");
        Func<double, List<int>> now = y => Enumerable.Range(1, m.Lines.Count).Where(l => Math.Abs(LinkState.NodeXyz(m, LinkState.LineNodes(m, l)[0])[1] - y) < 1e-6).ToList(); two = now(0); one = now(3);   // the analysis cuts ribs into pieces and numbers them anew
        JoistModel r = JoistCheckFunction.Read(m_app, m, two.Concat(one).ToList(), new List<Joist> { j }); foreach (string t in r.Notes) Console.WriteLine("      note: " + t); Check(r.Spans.Count == 4, "4 spans: " + string.Join(", ", r.Spans.Select(s => s.Label + " " + s.Length.ToString("0.0") + (s.FreeEnd || s.FreeStart ? " free" : "")))); Check(r.Cases[q].FromModel && r.Cases[q].Duration == LoadDuration.MediumTerm && r.Cases[g].Duration == LoadDuration.Permanent, "the load duration comes from the load case");
        List<string> notes = new List<string>(); JoistOptions o = new JoistOptions { Method = JoistMethod.Approval, GammaM = 1.3 }; List<JoistResult> all = JoistCheckFunction.Check(r, o, notes); foreach (string t in notes) Console.WriteLine("      note: " + t); foreach (JoistResult z in all) Console.WriteLine("      " + z.Span.Label + ": " + string.Join("; ", z.Rows.Select(w => w.Row.Name + " " + w.Row.Ed.ToString("0.###") + "/" + w.Row.Rd.ToString("0.###") + " " + w.Combination)));
        JoistModel blind = JoistCheckFunction.Read(m_app, m, two.Concat(one).ToList(), new List<Joist>()); JoistMatch what = blind.Matches.Single(); List<string> quiet = new List<string>(); Check(what.Joist == null && blind.Spans.Count == 4 && JoistCheckFunction.Check(blind, o, quiet).Count == 0, "a section without a known joist: 4 spans wait for a choice, none is checked"); blind.Give(what, j); List<JoistResult> chosen = JoistCheckFunction.Check(blind, o, quiet); Check(chosen.Count == 4 && chosen.Select((z, i) => Math.Abs(z.Eta - all[i].Eta)).Max() < 1e-9 && what.Differs == "", "with the joist chosen by hand: the same results"); JoistSpan free = blind.Spans.First(z => z.FreeEnd || z.FreeStart); foreach (JoistSpan z in blind.Spans) if (z != free) z.Joist = null; JoistResult lone = JoistCheckFunction.Check(blind, o, quiet).Single(), with = all.First(z => z.Span.Label == free.Label); Near(lone.Rows.Last().Row.Ed, with.Rows.Last().Row.Ed, 0.005, "the overhang alone, its neighbour left out: the neighbour still turns it as in the model [mm]"); blind.Give(what, j);
        List<Joist> renamed = new List<Joist> { new Joist { Name = "Other name", Bf = j.Bf, Hf = j.Hf, H = j.H, Bw = j.Bw, E = j.E, EI = j.EI, GA = j.GA, Weight = j.Weight, Family = "Example" } }; JoistMatch same = JoistCheckFunction.Read(m_app, m, one, renamed).Matches[0]; Check(same.Joist != null && same.How.Contains("sizes in its name"), "a joist of another name is found by the sizes in the name of the section: " + same.How); same = JoistMatch.Find("Roof joist", same.Width, same.Depth, same.EI, renamed, new List<TimberMaterial>(), null); Check(same.Joist != null && same.How.Contains("stiffness"), "a section with any name is found by the size and stiffness that AxisVM gives back: " + same.How);
        JoistResult single = all[3]; Func<JoistResult, string, JoistWorst> row = (z, name) => z.Rows.First(w => w.Row.Name == name); double ed = 1.35 * 0.6 + 1.5 * 1.5, eta = ed * 25 / 8 / (14 * 0.8 / 1.3), v = Math.Max(ed * 2.5 / (16 * 0.7 / 1.3), 0.81 * 2.5 / (16 * 0.4 / 1.3));
        Near(row(single, "Bending").Row.Eta, eta * 1.02, 0.025, "single span: bending 1.35 G + 1.5 Q, k_mod 0.8"); Near(row(single, "Shear").Row.Eta, v, 1e-3, "single span: shear, k_mod 0.7"); Near(row(single, "Bearing at an end").Row.Eta, ed * 2.5 / (10 * 0.8 / 1.3), 1e-3, "single span: bearing");
        JoistSectionValues s0 = JoistSectionValues.Of(j); Func<double, double, double> sag = (load, creep) => load * (5 * 625 / 384.0 / s0["EIy"] * (1 + creep * 0.6) + 25 / 8.0 / s0["GAz"] * (1 + creep * 1.5)) * 1000; Near(row(single, "Deflection at once").Row.Ed, sag(2.1, 0), 0.005, "single span: deflection at once, EI and GA without creep [mm]"); Near(row(single, "Final deflection").Row.Ed, sag(0.6, 1) + 1.5 * (sag(1, 0) + psi2 * (sag(1, 1) - sag(1, 0))), 0.005, "single span: final deflection, k_def 0.6 in bending and 1.5 in shear, ψ2 " + psi2 + " [mm]");
        // two spans with overhang: moments by the three-moment equation with shear deformation, M_C = -q/2: M_B 2L/3 + M_C L/6 + EI/GA (2 M_B - M_C) / L = -q L³ / 12
        double mc = -ed / 2, soft = s0["EIy"] / s0["GAz"], mb = (-ed * 64 / 12 - mc * 4 / 6 + soft * mc / 4) / (8 / 3.0 + soft / 2), inner = ed * 4 / 2 - mb / 4 + ed * 4 / 2 + (mc - mb) / 4; Near(row(all[0], "Bending").Row.Ed, Math.Max(Math.Abs(mb), Math.Pow(ed * 2 + mb / 4, 2) / 2 / ed), 0.002, "two spans: largest moment of span 1 [kNm]"); Near(row(all[0], "Bearing at an inner support").Row.Ed, inner, 0.002, "two spans: reaction of the middle support, second span drawn backwards [kN]");
        ResultTable u = Table(new LiveResults(m), "displacements", "Q"); double tip = -u.Rows.First(z => z.Element.Id == n[3]).Values[2]; JoistModel only = JoistCheckFunction.Read(m_app, m, two.Take(1).ToList(), new List<Joist> { j }); only.Cases[g].Load.Role = LoadRole.Ignore; only.Cases[q].Load.Psi2 = 0; Check(only.Spans.Count == 3, "one selected piece brings the whole joist line: " + only.Spans.Count + " spans"); double mine = JoistCheckFunction.Check(only, o, notes)[2].Sag.Last();
        Console.WriteLine("      overhang under Q: AxisVM " + tip.ToString("0.0000") + " mm with (1 + 0.6), so " + (tip / 1.6).ToString("0.0000") + " at once; from the moments " + mine.ToString("0.0000")); Near(mine, tip / 1.6, 0.02, "tip of the overhang, with the slope of the span before it [mm]");
        o.Method = JoistMethod.Eurocode2026; all = JoistCheckFunction.Check(r, o, notes); Check(all.All(z => z.Rows.Count(w => w.Row.Done) >= 5), "Eurocode 5, 2026: " + string.Join("; ", all[3].Rows.Select(w => w.Row.Name + " " + (w.Row.Eta * 100).ToString("0") + " %")));
        foreach (JoistMethod way in new[] { JoistMethod.Approval, JoistMethod.Eurocode2026 })
        {
            o.Method = way; Nextra.Report.ReportPaper p = JoistCheckReport.Build(r, JoistCheckFunction.Check(r, o, notes), o, notes, true); string remark, file = Path.Combine(folder, "i-joist-" + way + ".pdf"); File.Delete(file); string made = p.Save(file, out remark), also; p.Save(Path.ChangeExtension(file, ".tex"), out also); Check(made == file && new FileInfo(file).Length > 20000, "report " + way + ": " + p.Formulas + " formulas, saved as PDF " + remark);
        }
    }

    private static JsonValue Of(JsonValue v, string key) { return v == null || v.IsNull ? new JsonValue() : v[key] ?? new JsonValue(); }

    /// <summary>Product cases of another calculation engine, when its case file is on this PC (NEXTRA_JOIST_CASES). Nothing of it is kept here.</summary>
    private static void JoistOracle()
    {
        string path = Environment.GetEnvironmentVariable("NEXTRA_JOIST_CASES"); if (string.IsNullOrEmpty(path) || !File.Exists(path)) { Console.WriteLine("      SKIPPED: comparison with another engine, NEXTRA_JOIST_CASES is not set"); return; }
        int cases = 0, values = 0; double worst = 0; string where = "";
        foreach (string line in File.ReadAllLines(path).Where(l => l.Trim().Length > 0))
        {
            JsonValue c = JsonValue.Parse(line), i = Of(c, "inputs"), want = Of(c, "expected"); if (Of(i, "route").AsString("") != "product" || Of(i, "load_mode").AsString("") != "forces" || !Of(want, "error").IsNull) continue; Func<JsonValue, string, double> num = (v, k) => Of(v, k).AsDouble(double.NaN);
            int d = Array.IndexOf(new[] { "permanent", "long", "medium", "short", "instantaneous" }, Of(i, "load_duration").AsString("")); if (d < 0 || double.IsNaN(num(i, "gamma_M"))) continue; Joist j = new Joist { Bf = num(i, "b_f_mm"), Hf = num(i, "h_f_mm"), H = num(i, "h_mm"), Bw = num(i, "b_w_mm"), Mk = num(i, "M_k_kNm"), Vk = num(i, "V_k_kN") };
            foreach (bool e in new[] { true, false }) { JsonValue t = Of(i, e ? "bearing_end_rows" : "bearing_int_rows"); for (int k = 0; k < t.Count; k++) (e ? j.End : j.Inner).Add(new[] { num(t.At(k), "l_b_mm"), num(t.At(k), "R_k_kN"), num(t.At(k), "R_k_stiff_kN") }); }
            JoistUse u = new JoistUse { Joist = j, ServiceClass = Of(i, "service_class").AsInt(1), GammaM = num(i, "gamma_M"), Restraint = Of(i, "l_c_mm").AsDouble(300), EndLength = Of(i, "bearing_end_mm").AsDouble(0), InnerLength = Of(i, "bearing_int_mm").AsDouble(0), Stiffeners = Of(i, "web_stiffener").Type == JsonValue.JsonType.Bool && Of(i, "web_stiffener").BoolValue };
            List<CheckRow> r = JoistDesign.Check(JoistMethod.Approval, u, new JoistForces { M = num(i, "M_Ed_kNm"), V = num(i, "V_Ed_kN"), End = Of(i, "R_end_Ed_kN").AsDouble(0), Inner = Of(i, "R_int_Ed_kN").AsDouble(0) }, (LoadDuration)d); cases++;
            foreach (string[] p in new[] { new[] { "M_Rd_kNm", "Bending" }, new[] { "V_Rd_kN", "Shear" }, new[] { "R_end_Rd_kN", "Bearing at an end" }, new[] { "R_int_Rd_kN", "Bearing at an inner support" } })
            {
                double w = num(want, p[0]); CheckRow got = r.FirstOrDefault(q => q.Name == p[1]); if (double.IsNaN(w) || got == null) continue; values++; double off = double.IsNaN(got.Rd) ? 1 : Math.Abs(got.Rd / w - 1); if (off > worst) { worst = off; where = Of(c, "id").AsString("") + " " + p[1] + ": " + got.Rd.ToString("0.###") + " / " + w.ToString("0.###") + " " + got.Note; }
            }
        }
        Check(cases > 5 && worst < 0.005, "another engine, " + cases + " product cases, " + values + " resistances: largest difference " + (worst * 100).ToString("0.000") + " % " + (worst < 0.005 ? "" : where));
    }
}
