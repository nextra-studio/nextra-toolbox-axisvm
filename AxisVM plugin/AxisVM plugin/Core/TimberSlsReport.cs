using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using AxisVM_plugin.Functions;
using Nextra.Report;

namespace AxisVM_plugin.Core
{
    /// <summary>The steps of the SLS check as formulas. Every formula is calculated again with the printed numbers and compared with the result of the check (ReportPaper.Step).</summary>
    internal static class TimberSlsReport
    {
        private static string N(double x) { return Formula.Number(x); }

        private static string[] Group(GroupSettings g)
        {
            return new[] { g.Name + ", creep", DescriptionEnumConverter.Text(g.CreepModel) + (g.CreepModel == CreepModel.Custom ? " (G " + TimberSlsMath.Num(g.CreepShareG, 2) + ", Q " + (g.CreepShareQ < 0 ? "ψ2" : TimberSlsMath.Num(g.CreepShareQ, 2)) + ")" : ""), g.Name + ", limits", string.Join("; ", g.Rows.Where(r => r.Enabled).Select(r => r.Describe())) + "; cantilevers count with " + TimberSlsMath.Num(g.CantileverFactor, 2) + " times their length" };
        }

        /// <summary>The report of the last check. every: each span in full, else the worst one for deflection and the worst one for vibration.</summary>
        public static ReportPaper Build(SlsRun run, bool every, string model, System.Drawing.Bitmap scene)
        {
            TimberSlsSettings st = run.Settings; Func<SpanResult, string, SlsCombination> of = (r, name) => { SlsCombination c = run.Combinations.FirstOrDefault(x => x.Name == name); return c == null ? null : TimberSlsMath.ApplyCreepModel(c, r.Settings.CreepModel, r.Settings.CreepShareG, r.Settings.CreepShareQ, run.Cases); };
            VibrationSettings v = st.Vibration.InUse(); bool late = v.Method == VibrationMethod.En1995_2025, old = v.Method == VibrationMethod.Ec5_2004;
            ReportPaper p = new ReportPaper("Timber beams, serviceability", "Deflection with creep" + (v.Method == VibrationMethod.Off ? "" : " and floor vibration") + ", EN 1995-1-1:2025" + (old ? ", vibration by EN 1995-1-1:2004" : ""), model);
            List<SpanResult> spans = run.Spans; Func<double, string> pct = x => double.IsNaN(x) ? "-" : double.IsInfinity(x) || x > 99 ? "too low f1" : (100 * x).ToString("0.0", CultureInfo.InvariantCulture) + " %"; int bad = spans.Count(r => r.Status != "OK");
            p.Chapter("Summary"); p.Text(Nextra.Ui.Kit.Count(spans.Count, "span", "spans") + " checked with " + Nextra.Ui.Kit.Count(run.Combinations.Count, "combination", "combinations") + ". " + (bad == 0 ? "All are OK." : Nextra.Ui.Kit.Count(bad, "span is", "spans are") + " not OK."));
            p.Table(new[] { "Span", "Length", "Section", "Governing limit", "Deflection", "Limit", "Use", "Frequency", "Vibration", "" }, spans.Select(r => { double f1 = r.Vib25 != null ? r.Vib25.F1 : r.Vib04 != null ? r.Vib04.F1 : double.NaN; RowResult g = r.Governing; return new[] { r.Span.Group + " " + r.Span.Label, TimberSlsMath.Num(r.Span.Length, 2) + " m", r.Span.Section, g == null ? r.Error ?? "-" : g.Row.Describe(), g == null ? "" : TimberSlsMath.Num(g.W, 1) + " mm", g == null || double.IsInfinity(g.Limit) ? "" : TimberSlsMath.Num(g.Limit, 1) + " mm", g == null ? "-" : pct(g.Uc), double.IsNaN(f1) ? "" : TimberSlsMath.Num(f1, 1) + " Hz", pct(r.VibUc), r.Status }; }).Select(r => r.Select((x, i) => (i == 6 || i == 8) && x == "-" ? "" : x).ToArray()), "lrllrruruu");
            if (scene != null) p.Picture(scene, "The members, coloured by their use", 0.9);
            GeneralSettings gs = st.General; p.Chapter("Basis");
            p.Facts(new[] { "Deflection", "EN 1995-1-1:2025, 9.2.2: linear results of each load case at E_mean, creep with k_def of Table 5.5 on the permanent and quasi-permanent part", "Limits", "as chosen below; suggested values in EN 1990:2023, Table A.1.10 (NDP). They are agreed with the client.", "Results used", "linear static analysis in AxisVM" + (gs.AxisStiffness == AxisStiffness.Auto ? "; AxisVM calculates timber members with E / (1 + k_def), this is taken out" : ""), "Direction", DescriptionEnumConverter.Text(gs.Direction), "Spans", DescriptionEnumConverter.Text(gs.SpanMode) }.Concat(Group(st.Floor)).Concat(st.RoofLines.Count > 0 ? Group(st.Roof) : new string[0])
                .Concat(v.Method == VibrationMethod.Off ? new[] { "Vibration", "not checked" } : new[] { "Vibration", (late ? "EN 1995-1-1:2025, 9.3.2, wanted: level " + v.TargetLevel + "; walking at " + TimberSlsMath.Num(v.WalkingFrequency, 1) + " Hz" + (v.MultiFamily ? "; several homes" : "") + "; " + DescriptionEnumConverter.Text(v.FloorType) : "EN 1995-1-1:2004, 7.3.3"), "Floor", v.FieldFrom == FieldSource.Typed ? "typed: " + TimberSlsMath.Num(v.Width, 2) + " m wide, joists each " + TimberSlsMath.Num(v.Spacing, 2) + " m, stiffness across " + TimberSlsMath.Sig(v.EiTransverse) + " Nm²/m" : "joists, spacing and floor width from the model: from the middle of each beam to the closest parallel beam, on both sides the average. Beams without joists are checked as single beams with that width.", "Frequency", DescriptionEnumConverter.Text(v.F1Source) }).ToArray());
            if (v.Method != VibrationMethod.Off) p.Note(v.Limits());
            p.Section("Load cases"); p.Table(new[] { "Load case", "Role", "Group", "ψ0", "ψ1", "ψ2", "Mass" }, run.Cases.Values.OrderBy(x => x.Id).Select(c => new[] { c.Name, c.Role == LoadRole.Ignore ? "not counted" : c.Role.ToString(), c.Group ?? "", TimberSlsMath.Num(c.Psi0, 2), TimberSlsMath.Num(c.Psi1, 2), TimberSlsMath.Num(c.Psi2, 2), TimberSlsMath.Num(c.Mass, 1) + " %" }), "lllrrrr");
            p.Chapter("Calculation"); List<SpanResult> full = every ? spans : new[] { spans.Where(r => r.Error == null).OrderByDescending(r => r.DeflUc).FirstOrDefault(), spans.Where(r => !double.IsNaN(r.VibUc)).OrderByDescending(r => r.VibUc).FirstOrDefault() }.Where(r => r != null).Distinct().ToList();
            if (!every) p.Text(full.Count > 1 ? "The span with the largest deflection for its limit, and the one with the worst vibration." : "The worst span. The others are in the summary.");
            foreach (SpanResult r in full) { System.Drawing.Bitmap b = null; SlsCombination c = r.Governing == null ? null : of(r, r.Governing.Combination); if (r.Error == null && c != null) using (UI.SlsDiagramView d = new UI.SlsDiagramView { Size = new System.Drawing.Size(1000, 340) }) { d.SetData(r, c, r.Governing, run.Cases); b = ReportPaper.Shot(d); } Span(p, r, run, of, b); }
            if (run.Notes.Count > 0) { p.Chapter("Notes"); p.Notes(run.Notes); } p.Chapter("Combinations"); p.Table(new[] { "", "Combination" }, run.Combinations.Take(200).Select((c, i) => new[] { "" + (i + 1), c.Name }), "ll"); if (run.Combinations.Count > 200) p.Text("And " + (run.Combinations.Count - 200) + " more."); return p;
        }

        /// <summary>One span for the window: all of it, or its vibration only.</summary>
        public static ReportPaper One(SlsRun run, SpanResult r, bool vibration)
        {
            ReportPaper p = new ReportPaper("", "", ""); if (vibration) { if (r.Vib04 == null && r.Vib25 == null) p.Text("No vibration check" + (string.IsNullOrEmpty(r.VibNote) ? "." : ": " + r.VibNote + ".")); Vibration(p, r); }
            else Span(p, r, run, (x, name) => { SlsCombination c = run.Combinations.FirstOrDefault(q => q.Name == name); return c == null ? null : TimberSlsMath.ApplyCreepModel(c, x.Settings.CreepModel, x.Settings.CreepShareG, x.Settings.CreepShareQ, run.Cases); }, null);
            if (r.Vib04 != null || r.Vib25 != null) p.Note(run.Settings.Vibration.Limits()); return p;
        }

        /// <summary>Where the floor mass comes from: what each load case puts on the span, times its share.</summary>
        public static void Mass(ReportPaper p, SpanResult r, double spacing, double mass)
        {
            if (r.MassLoads.Count == 0) { p.Facts("Floor mass", N(mass) + " kg/m², " + r.MassFrom); return; } p.Head("Floor mass, EN 1995-1-1:2025, 9.3.1.2"); List<object> v = new List<object> { "l", r.Span.Length, "s", spacing }; string sum = "";
            for (int i = 0; i < r.MassLoads.Count; i++) { double part = r.MassLoads[i].Key.Mass / 100; v.Add("G_" + (i + 1)); v.Add(r.MassLoads[i].Value); sum += (i == 0 ? "" : " + ") + (part == 1 ? "" : part.ToString("0.######", CultureInfo.InvariantCulture) + "*") + "G_" + (i + 1); }
            p.Table(new[] { "", "Load case", "Kind", "On this beam", "Counts" }, r.MassLoads.Select((x, i) => new[] { "$G_" + (i + 1), x.Key.Name, MassShare.Kind(x.Key), N(x.Value) + " kN", x.Key.Mass.ToString("0.##", CultureInfo.InvariantCulture) + " %" }), "lllrr"); p.Step("m = 1000*(" + sum + ")/(9.81*l*s)", "kg/m²", "9.3.1.2", mass, v.ToArray());
        }

        /// <summary>The bending stiffness of the floor along the joists.</summary>
        public static void Stiffness(ReportPaper p, SpanResult r, double spacing, double deck, double eiL)
        {
            double n = r.Deck == null ? 1 : r.Deck.Ratio; p.Step("EI_L = E*I_y" + (n == 1 ? "" : "*n_EI") + "/(100*s)" + (deck > 0 ? " + EI_deck" : ""), "Nm²/m", "9.3.1.3", eiL, "E", r.Span.E / 1e6, "I_y", r.Span.Iy * 1e8, "n_EI", n, "s", spacing, "EI_deck", deck);
        }

        /// <summary>One span from its data to its checks.</summary>
        public static void Span(ReportPaper p, SpanResult r, SlsRun run, Func<SpanResult, string, SlsCombination> combination, System.Drawing.Bitmap picture)
        {
            SpanInfo s = r.Span; TimberSlsSettings st = run.Settings; p.Section(s.Group + " " + s.Label); p.Facts("Length", N(s.Length) + " m, " + r.Reference, "Section", s.Section, "Material", s.Material, "$E", N(s.E / 1e6) + " N/mm²", "$I_y", N(s.Iy * 1e8) + " cm⁴", "$k_def", N(r.Kdef) + ", " + r.KdefNote, "$l_rep", N(r.LRep) + " m, length for the limits", "$w_0", r.Settings.PrecamberMm == 0 ? "" : N(r.Settings.PrecamberMm) + " mm, precamber");
            if (r.Error != null) { p.Note(r.Error); return; } if (picture != null) p.Picture(picture, "Deflection of " + s.Label); if (r.Deck != null) Boards(p, st.Deck, r.DeckJoist, r.Deck);
            string shown = null; foreach (RowResult row in r.Rows.OrderBy(x => x.Combination).ThenBy(x => x.X)) { SlsCombination c = combination(r, row.Combination); if (c != null) Deflection(p, r, run, c, row, ref shown); }
            Vibration(p, r); if (r.Vib04 == null && r.Vib25 == null && !string.IsNullOrEmpty(r.VibNote)) p.Text("Vibration: " + r.VibNote + ".");
        }

        /// <summary>The vibration of one span with the floor it belongs to; nothing where it was not checked.</summary>
        public static void Vibration(ReportPaper p, SpanResult r)
        {
            if (r.Vib25 == null && r.Vib04 == null) return; FloorField f = r.Span.Field; double spacing = f.Each, deck = r.EiDeck; p.Head("Floor that belongs to this beam");
            p.Facts("Counts as", (r.SingleBeam ? "beam without joists" : "joist") + ", " + f.Why, r.SingleBeam ? "Floor width carried" : "Width of the floor", N(f.Width) + " m, " + f.WidthFrom, "Joist spacing", r.SingleBeam ? "" : N(f.Spacing) + " m, " + f.SpacingFrom, "Stiffness across", r.SingleBeam ? "" : N(f.Across) + " Nm²/m, " + f.AcrossFrom, "Supporting beams", r.Support1.Length + r.Support2.Length == 0 ? "" : string.Join(" and ", new[] { r.Support1, r.Support2 }.Where(x => x.Length > 0)) + ", their movement counts");
            if (r.SingleBeam) p.Note("Velocity and acceleration belong to the floor of a room, 9.3.2.2(6). For a beam by itself frequency and deflection are checked, with the whole 1 kN on the beam.");
            if (r.Vib25 != null) { Mass(p, r, spacing, r.Vib25In.Mass); Stiffness(p, r, spacing, deck, r.Vib25In.EiL); Vibration2025(p, r.Vib25In, r.Vib25); } if (r.Vib04 != null) { Mass(p, r, spacing, r.Vib04In.Mass); Vibration2004(p, r.Vib04In, r.Vib04); }
        }

        /// <summary>One limit: the deflections of the load cases at the governing place, the combination, creep, limit.</summary>
        public static void Deflection(ReportPaper p, SpanResult r, SlsRun run, SlsCombination c, RowResult row, ref string shown)
        {
            p.Head(row.Row.Describe() + ", " + row.Combination); double[] x = r.Defl.X; int at = Enumerable.Range(0, x.Length).OrderBy(i => Math.Abs(x[i] - row.X)).First(); double kdef = r.Kdef, wc = r.Settings.PrecamberMm;
            List<SlsTerm> terms = c.Terms.Where(t => r.Defl.W.ContainsKey(t.CaseId)).ToList(); double[] inst = new double[x.Length], creep = new double[x.Length]; foreach (SlsTerm t in terms) { double[] w = r.Defl.W[t.CaseId]; for (int i = 0; i < x.Length; i++) { inst[i] += t.Inst * w[i]; creep[i] += kdef * t.Creep * w[i]; } } double sign = TimberSlsMath.Sign(inst, creep);
            Func<SlsQuantity, double> engine = q => TimberSlsMath.Evaluate(r.Defl, c, q, kdef, wc)[at]; List<object> values = new List<object>(); List<string[]> cases = new List<string[]>();
            for (int i = 0; i < terms.Count; i++) { SlsTerm t = terms[i]; SlsLoadCase lc; double w = sign * r.Defl.W[t.CaseId][at]; values.Add("delta_" + (i + 1)); values.Add(w); cases.Add(new[] { "$delta_" + (i + 1), run.Cases.TryGetValue(t.CaseId, out lc) ? lc.Name : "" + t.CaseId, N(w) + " mm", N(t.Inst), N(t.Creep), N(t.W1), N(t.Freq) }); }
            string here = row.Combination + "|" + row.X.ToString("0.0000", CultureInfo.InvariantCulture); if (here != shown) { shown = here; p.Text("Deflections at x = " + row.X.ToString("0.00", CultureInfo.InvariantCulture) + " m from the start of the span, positive in the direction of the deflection, elastic with E_mean" + (r.Deck != null ? " and with the boards" : "") + ":"); p.Table(new[] { "", "Load case", "Deflection", "characteristic", "creeps", "in w1", "frequent" }, cases, "llrrrrr"); }
            Func<Func<SlsTerm, double>, string> sum = f => { string s = ""; for (int i = 0; i < terms.Count; i++) { double k = f(terms[i]); if (k == 0) continue; string a = Math.Abs(k) == 1 ? "" : Math.Abs(k).ToString("0.######", CultureInfo.InvariantCulture) + "*"; s += (s.Length == 0 ? k < 0 ? "-" : "" : k < 0 ? " - " : " + ") + a + "delta_" + (i + 1); } return s.Length == 0 ? "0" : s; };
            Func<string, string, string, double, object[], double> step = (formula, unit, clause, was, more) => p.Step(formula, unit, clause, was, values.Concat(more).ToArray()); object[] none = new object[0]; SlsQuantity k0 = row.Row.Quantity; double wi = 0, wk = 0, wf = 0, w1 = 0; double camber = TimberSlsMath.Precamber(row.X, r.Defl.Length, r.Defl.Cantilever, wc);
            Func<Func<SlsTerm, double>, double> now = f => sign * terms.Sum(t => f(t) * r.Defl.W[t.CaseId][at]);
            if (k0 == SlsQuantity.Winst) step("w_inst = " + sum(t => t.Inst), "mm", "characteristic", engine(k0), none);
            else
            {
                bool own = k0 != SlsQuantity.WqpFin && k0 != SlsQuantity.WbijFreq && terms.Any(t => Math.Abs(t.Creep - t.W1) > 1e-12); w1 = step("w_1 = " + sum(t => t.W1), "mm", "9.2.1(2), at once", now(t => t.W1), none);
                wk = own ? step("w_2 = k_def*(" + sum(t => t.Creep) + ")", "mm", "creep as chosen", engine(SlsQuantity.Wcreep), new object[] { "k_def", kdef }) : step("w_2 = k_def*w_1", "mm", "(9.6), creep", kdef * now(t => t.W1), new object[] { "k_def", kdef, "w_1", w1 });
                if (k0 == SlsQuantity.W23Freq) wi = step("w_3 = " + sum(t => t.Variable ? t.Freq - t.W1 : 0), "mm", "(9.10), frequent", now(t => t.Variable ? t.Freq - t.W1 : 0), none); else if (k0 == SlsQuantity.WbijFreq) wi = step("w_freq = " + sum(t => t.Freq), "mm", "frequent", now(t => t.Freq), none); else if (k0 != SlsQuantity.WqpFin && k0 != SlsQuantity.Wcreep) wi = step("w_3 = " + sum(t => t.Inst - t.W1), "mm", "(9.8), characteristic", now(t => t.Inst - t.W1), none);
                object[] parts = { "w_1", w1, "w_2", wk, "w_3", wi, "w_0", camber, "w_freq", wi };
                if (k0 == SlsQuantity.Wfin || k0 == SlsQuantity.WnetFin) wf = step("w_tot = w_1 + w_2 + w_3", "mm", "(9.2)", engine(SlsQuantity.Wfin), parts);
                if (k0 == SlsQuantity.WnetFin) step("w_max = w_tot - w_0", "mm", "(9.1)", engine(k0), new object[] { "w_tot", wf, "w_0", camber });
                if (k0 == SlsQuantity.Wbij || k0 == SlsQuantity.W23Freq) step("w_23 = w_2 + w_3", "mm", "EN 1990:2023, A.1.8.2.2", engine(k0), parts);
                if (k0 == SlsQuantity.WbijFreq) step("w_bij = w_2 + w_freq", "mm", "NEN-EN 1990/NB A1.4.3", engine(k0), parts);
                if (k0 == SlsQuantity.WqpFin) step("w_qp = w_1 + w_2 - w_0", "mm", "(9.5), quasi-permanent", engine(k0), parts);
            }
            bool ratio = row.Row.Ratio > 0, fixedMm = row.Row.AbsMm > 0; string over = row.Row.Ratio.ToString("0.######", CultureInfo.InvariantCulture); if (ratio && fixedMm) p.Step("w_lim = min(l_rep/" + over + ", w_abs)", "mm", "", row.Limit, "l_rep", 1000 * r.LRep, "w_abs", row.Row.AbsMm); else if (ratio) p.Step("w_lim = l_rep/" + over, "mm", "", row.Limit, "l_rep", 1000 * r.LRep);
            p.Check(row.Row.Describe(), "", row.W, double.IsInfinity(row.Limit) ? double.NaN : row.Limit, "mm", double.IsInfinity(row.Limit) ? "No limit is set." : "");
        }

        /// <summary>Joist with boards: EN 1995-1-1:2025, B.5. EI in kNm², EA in kN, sizes in mm.</summary>
        public static void Boards(ReportPaper p, DeckSettings s, DeckJoist j, DeckResult r)
        {
            p.Head("Joist with boards, EN 1995-1-1:2025, B.5"); double L = j.Working * 1000, EA2 = j.E * j.A / 1e3, own = j.E * j.I / 1e9, EA1 = 0, EA3 = 0, h1 = 0, h3 = 0; string parts = "EI_2"; List<object> v = new List<object> { "EI_2", own };
            p.Facts("Joist", N(j.B) + " x " + N(j.H) + " mm, E = " + N(j.E) + " N/mm²", "Length between points of zero moment", N(j.Working) + " m");
            foreach (int k in new[] { 1, 3 })
            {
                DeckLayer d = k == 1 ? s.Top : s.Bottom; if (!d.On) continue; double g = k == 1 ? r.GammaTop : r.GammaBottom, b = k == 1 ? r.WidthTop : r.WidthBottom, K = k == 1 ? r.KTop : r.KBottom, EA = d.E * b * d.T / 1e3, EI = d.E * b * d.T * d.T * d.T / 12 / 1e9;
                p.Text((k == 1 ? "Board above: " : "Board below: ") + (d.Material.Length > 0 ? d.Material + ", " : "") + N(d.T) + " mm, E = " + N(d.E) + " N/mm², working width " + N(b) + " mm; " + (d.Glued ? "glued" : (d.FastenerId.Length > 0 ? d.FastenerId : "own fastener") + ", " + d.Rows + (d.Rows == 1 ? " row" : " rows") + " at " + N(d.Spacing) + " mm, K_ser = " + N(K) + " N/mm") + ".");
                p.Step("EA_" + k + " = E_" + k + "*b_" + k + "*h_" + k + "/1000", "kN", "", EA, "E_" + k, d.E, "b_" + k, b, "h_" + k, d.T); if (d.Glued) p.Step("gamma_" + k + " = 1", "", "glued", g); else p.Step("gamma_" + k + " = 1/(1 + pi^2*EA_" + k + "*1000*s_" + k + "/(n_" + k + "*K_" + k + "*l^2))", "", "(B.85)", g, "EA_" + k, EA, "s_" + k, d.Spacing, "n_" + k, d.Rows, "K_" + k, K, "l", L);
                p.Step("EI_" + k + " = E_" + k + "*b_" + k + "*h_" + k + "^3/(12*10^9)", "kNm²", "", EI, "E_" + k, d.E, "b_" + k, b, "h_" + k, d.T); parts += " + EI_" + k; v.Add("EI_" + k); v.Add(EI); if (k == 1) { EA1 = g * EA; h1 = d.T; } else { EA3 = g * EA; h3 = d.T; } v.AddRange(new object[] { "gamma_" + k, g, "EA_" + k, EA });
            }
            v.AddRange(new object[] { "EA_2", EA2 }); double a2 = (EA1 * (h1 + j.H) - EA3 * (j.H + h3)) / (2 * (EA1 + EA2 + EA3)); string over = (s.Top.On ? "gamma_1*EA_1*(h_1 + h_2)" : "") + (s.Bottom.On ? " - gamma_3*EA_3*(h_2 + h_3)" : ""), under = (s.Top.On ? "gamma_1*EA_1 + " : "") + "EA_2" + (s.Bottom.On ? " + gamma_3*EA_3" : "");
            p.Step("a_2 = (" + over.Trim() + ")/(2*(" + under + "))", "mm", "(B.87)", a2, v.Concat(new object[] { "h_1", h1, "h_2", j.H, "h_3", h3 }).ToArray()); string more = " + EA_2*a_2^2/10^6"; v.AddRange(new object[] { "a_2", a2 });
            if (s.Top.On) { double a1 = (h1 + j.H) / 2 - a2; p.Step("a_1 = (h_1 + h_2)/2 - a_2", "mm", "", a1, "h_1", h1, "h_2", j.H, "a_2", a2); more += " + gamma_1*EA_1*a_1^2/10^6"; v.AddRange(new object[] { "a_1", a1 }); } if (s.Bottom.On) { double a3 = (j.H + h3) / 2 + a2; p.Step("a_3 = (h_2 + h_3)/2 + a_2", "mm", "", a3, "h_2", j.H, "h_3", h3, "a_2", a2); more += " + gamma_3*EA_3*a_3^2/10^6"; v.AddRange(new object[] { "a_3", a3 }); }
            p.Step("EI_ef = " + parts + more, "kNm²", "(B.84)", r.Together / 1e9, v.ToArray()); p.Step("n_EI = EI_ef/EI_2", "", "gain", r.Ratio, "EI_ef", r.Together / 1e9, "EI_2", own); if (s.AfterCreep) p.Facts("Gain after creep of boards and fasteners, used for the deflections", N(r.RatioAfterCreep));
        }

        /// <summary>EN 1995-1-1:2025, 9.3.2.</summary>
        public static void Vibration2025(ReportPaper p, TimberSlsMath.En2025Input i, TimberSlsMath.En2025Result r)
        {
            int t = i.TargetLevel; p.Head("Vibration, EN 1995-1-1:2025 9.3.2, level " + TimberSlsMath.Levels[t]);
            p.Facts("$l", N(i.Span) + " m" + (i.SecondSpan > 0 ? ", second span " + N(i.SecondSpan) + " m" : ""), "$b", N(i.Width) + " m", "$EI_L", N(i.EiL) + " Nm²/m", "$EI_T", i.Single ? "" : N(i.EiT) + " Nm²/m", "$m", N(i.Mass) + " kg/m²", "$zeta", N(i.Zeta), "$f_w", N(i.Fw) + " Hz", "$k_e.1", N(r.Ke1) + (i.SecondSpan > 0 ? ", Table 9.4" : ", single span"));
            if (i.FourEdges) p.Step("k_e.2 = sqrt(1 + (l/b)^4*EI_T/EI_L)", "", "(9.14)", r.Ke2, "l", i.Span, "b", i.Width, "EI_T", i.EiT, "EI_L", i.EiL); bool beams = i.F1Beam1 > 0 || i.F1Beam2 > 0, given = !double.IsNaN(i.F1Given); string f = beams ? "f_1.rigid" : "f_1";
            if (given) p.Facts("$f_1", N(i.F1Given) + " Hz, given or from the modes of AxisVM");
            else
            {
                if (!double.IsNaN(i.WSysMm) && i.WSysMm > 0) p.Step(f + " = k_e.1*k_e.2*18/sqrt(w_sys)", "Hz", "(9.15)", r.F1Rigid, "k_e.1", r.Ke1, "k_e.2", r.Ke2, "w_sys", i.WSysMm); else p.Step(f + " = k_e.1*k_e.2*pi/(2*l^2)*sqrt(EI_L/m)", "Hz", "(9.13)", r.F1Rigid, "k_e.1", r.Ke1, "k_e.2", r.Ke2, "l", i.Span, "EI_L", i.EiL, "m", i.Mass);
                if (beams) p.Step("f_1 = 1/sqrt(1/f_1.rigid^2" + (i.F1Beam1 > 0 ? " + 1/(3*f_b1^2)" : "") + (i.F1Beam2 > 0 ? " + 1/(3*f_b2^2)" : "") + ")", "Hz", "(9.16)", r.F1, "f_1.rigid", r.F1Rigid, "f_b1", i.F1Beam1, "f_b2", i.F1Beam2);
            }
            if (i.Single) p.Facts("$b_ef", N(r.Bef) + " m, the load stays on this beam"); else if (i.EiStiffener > 0) p.Step("b_ef = min(1.075*l^0.75*((EI_stiff + 0.63*l*EI_T)/EI_L)^0.25, b)", "m", "(9.19)", r.Bef, "l", i.Span, "EI_stiff", i.EiStiffener, "EI_T", i.EiT, "EI_L", i.EiL, "b", i.Width); else p.Step("b_ef = min(0.95*l*(EI_T/EI_L)^0.25, b)", "m", "(9.18)", r.Bef, "l", i.Span, "EI_T", i.EiT, "EI_L", i.EiL, "b", i.Width);
            p.Step("w_1kN = 1000*l^3/(48*EI_L*b_ef)*1000" + (i.WBeam1 != 0 ? " + 0.5*w_b1" : "") + (i.WBeam2 != 0 ? " + 0.5*w_b2" : ""), "mm", "(9.17), (9.20)", r.W1kN, "l", i.Span, "EI_L", i.EiL, "b_ef", r.Bef, "w_b1", i.WBeam1, "w_b2", i.WBeam2);
            if (!i.Single) {
            p.Step("I_mod = 42*f_w^1.43/f_1^1.3", "Ns", "(9.21)", r.IMod, "f_w", i.Fw, "f_1", r.F1); p.Step("M_mod = m*l*b/" + N(i.ModalMassDivisor), "kg", "(9.23)", r.MStar, "m", i.Mass, "l", i.Span, "b", i.Width); p.Step("v_1.peak = k_red*I_mod/(M_mod + 70)", "m/s", "(9.22)", r.V1Peak, "k_red", i.KRed, "I_mod", r.IMod, "M_mod", r.MStar);
            p.Step("k_imp = max(0.48*b/l*(EI_L/EI_T)^0.25, 1)", "", "(9.24)", r.KImp, "b", i.Width, "l", i.Span, "EI_L", i.EiL, "EI_T", i.EiT); p.Facts("$eta", N(r.Eta) + ", (9.27)"); p.Step("v_rms = k_imp*v_1.peak*(0.65 - 0.01*f_1)*(1.22 - 11*zeta)*eta", "m/s", "(9.25), (9.26)", r.VRms, "k_imp", r.KImp, "v_1.peak", r.V1Peak, "f_1", r.F1, "zeta", i.Zeta, "eta", r.Eta);
            }
            double least = t <= i.Table.LastFixedFrequency ? i.Table.F1Min : r.F1Lim[t]; bool resonant = r.Resonant[t] && !i.Single;
            if (resonant) { p.Step("k_res = max(0.19*b/l*(EI_L/EI_T)^0.25, 1)", "", "(9.29)", r.KRes, "b", i.Width, "l", i.Span, "EI_L", i.EiL, "EI_T", i.EiT); p.Step("a_rms = k_res*mu_res*F_dyn/(sqrt(2)*2*zeta*M_mod)", "m/s²", "(9.28)", r.ARms, "k_res", r.KRes, "mu_res", i.MuRes, "F_dyn", i.FDyn, "zeta", i.Zeta, "M_mod", r.MStar); }
            p.Table(new[] { "Table 9.1", "Value", "Limit", "Use" }, new[] { new[] { "Frequency: not below", N(r.F1) + " Hz", N(least) + " Hz", Use(least / r.F1) } }, "lrru"); p.Check("Deflection under 1 kN", "Table 9.1", r.W1kN, i.Table.WLim(t, i.Span), "mm"); if (!i.Single) p.Check("Velocity", "Table 9.1", 1000 * r.VRms, 1000 * i.Table.VRmsLim[t], "mm/s");
            if (resonant) p.Check("Acceleration", "Table 9.1", r.ARms, i.Table.ARmsLim[t], "m/s²", double.IsNaN(i.Table.ARmsLim[t]) ? "This level does not allow a floor with resonance: f1 is below " + N(r.F1Lim[t]) + " Hz." : ""); else if (!i.Single) p.Text("No acceleration check: f1 is not below " + N(r.F1Lim[t]) + " Hz, so walking causes no resonance."); p.Text("The floor reaches level " + (r.AchievedLevel < 0 ? "none" : TimberSlsMath.Levels[r.AchievedLevel]) + ".");
        }
        private static string Use(double u) { return (100 * u).ToString("0.0", CultureInfo.InvariantCulture) + " %"; }

        /// <summary>EN 1995-1-1:2004, 7.3.3.</summary>
        public static void Vibration2004(ReportPaper p, TimberSlsMath.Ec5VibInput i, TimberSlsMath.Ec5VibResult r)
        {
            p.Head("Vibration, EN 1995-1-1:2004 7.3.3"); double lambda = TimberSlsMath.Lambda(i.Boundary), c = TimberSlsMath.PointLoadCoefficient(i.Boundary);
            p.Facts("$l", N(i.Length) + " m", "$b", N(i.Width) + " m, width of the floor", "$s", N(i.Spacing) + " m, spacing of the joists", "$EI_joist", N(i.EiJoist) + " Nm²", "$EI_b", N(i.EiB) + " Nm²/m, across", "$m", N(i.Mass) + " kg/m²", "$zeta", N(i.Zeta), "$lambda", N(lambda) + ", from the end supports");
            p.Step(i.EiDeckL > 0 ? "EI_l = EI_joist/s + EI_deck" : "EI_l = EI_joist/s", "Nm²/m", "", r.EiL, "EI_joist", i.EiJoist, "s", i.Spacing, "EI_deck", i.EiDeckL); if (double.IsNaN(i.F1Given)) p.Step("f_1 = lambda^2/(2*pi*l^2)*sqrt(EI_l/m)", "Hz", "(7.5)", r.F1, "lambda", lambda, "l", i.Length, "EI_l", r.EiL, "m", i.Mass); else p.Facts("$f_1", N(i.F1Given) + " Hz, given or from the modes of AxisVM");
            if (!r.F1Above8) p.Note("The lowest frequency is not above 8 Hz: 7.3.3(1) asks for a special investigation. The checks below are then for information only.");
            if (!i.Single && double.IsNaN(i.KDistCustom) && i.EiB > 0) p.Step("k_dist = max(0.38 - 0.08*ln(14*EI_b*10^6/(1000*s)^4), 0.3)", "", "UK NA", r.KDist, "EI_b", i.EiB, "s", i.Spacing); else p.Facts("$k_dist", N(r.KDist) + (i.Single ? ", one beam" : "")); p.Step("a = c*1000*l^3/EI_joist*k_dist*k_amp*1000", "mm/kN", "", r.A, "c", c, "l", i.Length, "EI_joist", i.EiJoist, "k_dist", r.KDist, "k_amp", i.KAmp); p.Facts("$a_lim", N(r.ALim) + " mm/kN" + (double.IsNaN(i.ALimCustom) ? ", UK NA" : ", given")); p.Check("Deflection under a point load of 1 kN", "(7.3)", r.A, r.ALim, "mm/kN");
            if (i.Single) return; if (r.N40 > 0) p.Step("n_40 = ((40/f_1)^2 - 1)^0.25*b/l*(EI_l/EI_b)^0.25", "", "(7.7)", r.N40, "f_1", r.F1, "b", i.Width, "l", i.Length, "EI_l", r.EiL, "EI_b", i.EiB); else p.Facts("$n_40", "0"); p.Step("v = 4*(0.4 + 0.6*n_40)/(m*b*l + 200)", "m/(Ns²)", "(7.6)", r.V, "n_40", r.N40, "m", i.Mass, "b", i.Width, "l", i.Length);
            p.Facts("$b_v", N(r.B) + (i.BMode == 2 ? ", given" : i.BMode == 1 ? ", from the limit of a" : ", from a")); p.Step("v_lim = b_v^(f_1*zeta - 1)", "m/(Ns²)", "(7.4)", r.VLim, "b_v", r.B, "f_1", r.F1, "zeta", i.Zeta); p.Check("Velocity after a unit impulse", "(7.4)", r.V, r.VLim, "m/(Ns²)");
        }
    }
}
