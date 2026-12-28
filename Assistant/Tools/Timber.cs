using System;
using System.Collections.Generic;
using System.Linq;
using AxisVM_plugin.Core;
using AxisVM_plugin.Functions;

namespace Nextra.Assistant.Tools
{
    public sealed class TimberSls : Tool
    {
        public TimberSls()
        {
            Name = "timber_sls"; Group = "2. Results"; Seconds = 600; Line = "Check timber beams in the serviceability state: deflection with creep against limits, and floor vibration, to Eurocode 5.";
            Words = "timber wood glulam deflection creep kdef vibration floor roof serviceability eurocode sls camber frequency check";
            Args = new Arg[]
            {
                Arg.Ids("floor", "lines", "Beams of floors."), new Arg("roof", Kind.Ids, "Beams of roofs; they have their own limits.") { Of = "lines", Default = "none" }, Arg.Choice("floor_limits", "Limits for the floor beams; left out: as set in the window.", TimberSlsPresets.Names), Arg.Choice("roof_limits", "Limits for the roof beams; left out: as set in the window.", TimberSlsPresets.Names),
                new Arg("kdef", Kind.Number, "One value for all; left out: from the timber member or EN 1995-1-1:2025 Table 5.5.").Between(0, 10), new Arg("service_class", Kind.Whole, "Used when the member has none.").Between(1, 3), new Arg("precamber_mm", Kind.Number, "Of all floor and roof beams.").Between(0, 500),
                Arg.Choice("loads", "load_groups: combinations made from the load groups and the roles below. sls_combinations: the SLS combinations of the model. Left out: as set in the window.", "load_groups", "sls_combinations"),
                new Arg("permanent", Kind.Texts, "Load cases that are permanent; needed for cases without a load group."), new Arg("variable", Kind.Texts, "Load cases that are variable; needed for cases without a load group."),
                new Arg("psi", Kind.Numbers, "psi0, psi1, psi2 of the cases named in variable, such as [0.7, 0.5, 0.3]. Needed with variable: ask the person for the category, do not guess."),
                Arg.Choice("vibration", "Floor vibration by the edition of EN 1995-1-1. Left out: as set in the window, 2025 at the start.", "off", "2004", "2025"), new Arg("floor_width_m", Kind.Number, "Vibration: width of floor, for all floor beams. Left out: found in the model for each beam, from the distance to the parallel beams beside it.").Between(0.1, 100), new Arg("spacing_m", Kind.Number, "Vibration: all floor beams are joists at this distance. Left out: joists and their distance are found in the model.").Between(0.05, 10),
                new Arg("joists", Kind.Ids, "Vibration: these floor beams are joists. Left out: found in the model.") { Of = "lines", Default = "none" }, new Arg("beams", Kind.Ids, "Vibration: these floor beams carry the floor without joists. Left out: found in the model.") { Of = "lines", Default = "none" },
                new Arg("permanent_kN_m2", Kind.Number, "Vibration: type the permanent load of the floor instead of taking the masses from the load cases.").Between(0, 50),
                Arg.Choice("boards", "Boards fixed to the joists raise their EI: deflection goes down in that ratio and the vibration uses the higher EI. on: as given here, or as set in the window. off: joists alone. Only when the model has the joists without boards.", "off", "on"),
                new Arg("board_above", Kind.Text, "Material of the board above, such as OSB3-18 or a plywood of the list."), new Arg("board_above_mm", Kind.Number, "Its thickness.").Between(1, 200), new Arg("board_below", Kind.Text, "Material of the board below, if there is one."), new Arg("board_below_mm", Kind.Number, "Its thickness.").Between(1, 200),
                new Arg("board_fastener", Kind.Text, "Screw or nail of the boards, such as \"Screw 4.5x60\", or \"glued\"."), new Arg("board_spacing_mm", Kind.Number, "Distance of the fasteners along the joist.").Between(20, 2000), new Arg("boards_after_creep", Kind.Flag, "true: deflection with the smaller gain after creep."), new Arg("limit", Kind.Whole, "Beams shown, the worst first.").Or("30").Between(1, 1000), Arg.MassLoads()
            }.Concat(Arg.Report("span")).ToArray();
            Examples = new[] { new Example("Floor beams 3 to 8", "{\"floor\": \"3-8\"}"), new Example("With vibration; joists and floor width come from the model", "{\"floor\": \"3-8\", \"vibration\": \"2025\", \"mass_loads\": [\"G\", \"Q: 10\"]}"), new Example("The same as a PDF for the appendix", "{\"floor\": \"3-8\", \"vibration\": \"2025\", \"report\": \"C:\\\\Projects\\\\floor.pdf\"}") };
            Notes = new[] { "It starts from what the person set in the Timber SLS window for this model and does not change those settings; the answer says what was used.", "It reads the linear results per load case and adds creep itself.", "The vibration check takes the supports as rigid: a floor on main beams that give way moves more than it says. For that use floor_vibration." };
        }

        public override void Run(Call c)
        {
            TimberSlsBackend b = new TimberSlsBackend(c.App, c.Model); TimberSlsSettings s = b.LoadSettings();
            s.FloorLines = c.Has("roof") && !c.Has("floor") ? new List<int>() : c.Ids("floor"); s.RoofLines = c.Ids("roof", true);
            if (c.Has("floor_limits")) s.Floor.Rows = TimberSlsPresets.Rows(c.Str("floor_limits")); if (c.Has("roof_limits")) s.Roof.Rows = TimberSlsPresets.Rows(c.Str("roof_limits"));
            foreach (GroupSettings g in new[] { s.Floor, s.Roof })
            {
                if (c.Has("kdef")) { g.KdefSource = KdefSource.Custom; g.KdefCustom = c.Num("kdef"); }
                if (c.Has("service_class")) g.ServiceClass = c.Whole("service_class"); if (c.Has("precamber_mm")) g.PrecamberMm = c.Num("precamber_mm");
            }
            if (c.Has("vibration")) s.Vibration.Method = c.Str("vibration") == "off" ? VibrationMethod.Off : c.Str("vibration") == "2004" ? VibrationMethod.Ec5_2004 : VibrationMethod.En1995_2025;
            Fields(c, s, b); if (c.Has("permanent_kN_m2")) s.Vibration.PermanentLoad = c.Num("permanent_kN_m2");

            if (c.Has("permanent_kN_m2")) { if (c.Has("mass_loads")) throw new Problem("Give mass_loads or permanent_kN_m2, not both."); s.Vibration.MassFrom = MassSource.Typed; s.Vibration.MassOverride = 0; } if (c.Has("mass_loads")) { s.Vibration.MassFrom = MassSource.LoadCases; s.Vibration.MassOverride = 0; } c.ReportFile();
            Boards(c, b, s);
            List<ModelLoadCase> cases = b.ReadLoadCases();
            Roles(c, s, cases); List<SlsLoadCase> shares = TimberSlsBackend.EffectiveCases(cases, s).Values.ToList(); if (c.Shares("mass_loads", shares)) s.TakeShares(shares);
            if (c.Has("loads")) s.LoadSource = c.Str("loads") == "load_groups" ? LoadSource.Auto : LoadSource.AxisVMCombinations;
            if (s.LoadSource == LoadSource.AxisVMCombinations && (c.Has("loads") || s.SelectedCombinations.Count == 0)) s.SelectedCombinations = b.ReadCombinations().Where(x => x.IsSls).Select(x => x.Name).ToList();
            SlsRun r = b.Run(s, cases);
            if (r.Spans.Count == 0 && r.Cases.Values.All(x => x.Role == LoadRole.Ignore))
                throw new Problem("No load case has a role, because none is in a load group: " + string.Join(", ", r.Cases.Values.Select(x => x.Name)) + ". Give them with permanent, variable and psi, or put the cases in load groups in AxisVM.");
            if (r.Spans.Count == 0) throw new Problem("Nothing could be checked. " + string.Join(" ", r.Notes));
            Func<double, string> f = v => double.IsNaN(v) ? "-" : Call.F(Math.Round(v, 3));
            c.Say(Call.Count(r.Spans.Count, "span", "spans") + ", " + r.Spans.Count(x => x.Status == "OK") + " OK. " + Call.Count(r.Combinations.Count, "combination", "combinations") + "; creep: " + s.Floor.CreepModel + "; loads: " + s.LoadSource + "; vibration: " + (s.Vibration.Method == VibrationMethod.Off ? "not checked" : s.Vibration.Method + ", mass " + (s.Vibration.MassFrom == MassSource.LoadCases ? MassShare.Tell(r.Cases.Values) : Call.F(s.Vibration.PermanentLoad) + " kN/m²" + (s.Vibration.Method == VibrationMethod.En1995_2025 ? " + 10 % of " + Call.F(s.Vibration.ImposedLoad) : ""))) + ".");
            c.Table(new[] { "lines", "group", "length m", "section", "kdef", "result", "utilisation", "governing check", "deflection mm", "limit mm", "combination", "floor", "vibration" },
                r.Spans.OrderByDescending(x => double.IsNaN(x.Uc) ? 1e9 : x.Uc).Select(x => new[]
                {
                    Find.Ranges(x.Span.Lines), x.Span.Group, f(x.Span.Length), x.Span.Section + " " + x.Span.Material, f(x.Kdef), x.Error ?? x.Status, f(x.Uc), x.Governing == null ? "-" : TimberSlsMath.QuantityName(x.Governing.Row.Quantity) + ", " + x.Reference,
                    x.Governing == null ? "-" : f(x.Governing.W), x.Governing == null ? "-" : f(x.Governing.Limit), x.Governing == null ? "-" : x.Governing.Combination, Floor(x), double.IsNaN(x.VibUc) ? "-" : f(x.VibUc) + " " + x.VibNote
                }), c.Whole("limit"));
            if (s.Deck.On) c.Table(new[] { "boards on lines", "effect" }, r.Spans.Where(x => x.Deck != null).Select(x => new[] { Find.Ranges(x.Span.Lines), x.DeckNote }), c.Whole("limit"));
            c.Notes(r.Notes); c.Report(every => TimberSlsReport.Build(r, every, b.ModelPath, null));
        }

        /// <summary>What the person gave for joists and floor width goes over what the model shows, beam by beam.</summary>
        private static void Fields(Call c, TimberSlsSettings s, TimberSlsBackend model)
        {
            List<int> joists = c.Ids("joists", true), beams = c.Ids("beams", true); if (joists.Intersect(beams).Any()) throw new Problem("Line " + joists.Intersect(beams).First() + " is in joists and in beams."); foreach (int l in joists.Concat(beams)) if (!s.FloorLines.Contains(l)) throw new Problem("Line " + l + " is in joists or beams, but not in floor.");
            Dictionary<int, FloorRole> roles = joists.Count + beams.Count == 0 ? new Dictionary<int, FloorRole>() : Roles(model.Preview(s, new List<string>()).Select(x => x.Lines), joists, beams);
            foreach (int l in s.FloorLines)
            {
                FloorRole role; roles.TryGetValue(l, out role); bool j = role == FloorRole.Joist, b = role == FloorRole.Beam; if (!j && !b && !c.Has("floor_width_m") && !c.Has("spacing_m")) continue; VibOverride o; if (!s.VibOverrides.TryGetValue(l, out o)) s.VibOverrides[l] = o = new VibOverride { Line = l };
                if (c.Has("floor_width_m")) o.Width = c.Num("floor_width_m"); if (c.Has("spacing_m") && !b) { o.Spacing = c.Num("spacing_m"); o.Role = FloorRole.Joist; } if (j) o.Role = FloorRole.Joist; if (b) { o.Role = FloorRole.Beam; o.Spacing = double.NaN; }
            }
        }
        /// <summary>One line named as joist or beam names the whole span that it is a part of.</summary>
        internal static Dictionary<int, FloorRole> Roles(IEnumerable<List<int>> spans, List<int> joists, List<int> beams)
        {
            Dictionary<int, FloorRole> all = joists.ToDictionary(l => l, l => FloorRole.Joist); foreach (int l in beams) all[l] = FloorRole.Beam;
            foreach (List<int> span in spans)
            {
                int j = span.FirstOrDefault(joists.Contains), b = span.FirstOrDefault(beams.Contains); if (j > 0 && b > 0) throw new Problem("Lines " + j + " and " + b + " are parts of one span, but line " + j + " is in joists and line " + b + " in beams.");
                if (j > 0 || b > 0) foreach (int l in span) all[l] = j > 0 ? FloorRole.Joist : FloorRole.Beam;
            }
            return all;
        }
        private static string Floor(SpanResult x)
        {
            FloorField q = x.Span.Field; if (x.Span.Group != "Floor" || q == null || double.IsNaN(x.VibUc)) return "-"; Func<double, string> n = v => double.IsNaN(v) ? "?" : Call.F(Math.Round(v, 3)); return (q.Role == FloorRole.Joist ? "joist each " + n(q.Spacing) + " m, " : "beam, ") + n(q.Width) + " m of floor";
        }

        private static void Boards(Call c, TimberSlsBackend b, TimberSlsSettings s)
        {
            string[] names = { "board_above", "board_above_mm", "board_below", "board_below_mm", "board_fastener", "board_spacing_mm", "boards_after_creep" }; string first = names.FirstOrDefault(c.Has); bool off = c.Has("boards") && c.Str("boards") == "off";
            if (off) { if (first != null) throw new Problem(first + " needs boards on."); s.Deck.On = false; return; } if (first == null) { if (c.Has("boards")) { s.Deck.On = true; c.Say("Boards as set in the window for this model."); } return; }
            DeckSettings d = s.Deck; d.On = true; d.Floor = s.FloorLines.Count > 0; d.Roof = s.RoofLines.Count > 0; if (c.Has("boards_after_creep")) d.AfterCreep = c.Flag("boards_after_creep"); List<TimberMaterial> wood = b.Materials(); List<Fastener> pins = Fasteners.Load();
            if (c.Has("board_above") || c.Has("board_below")) { d.Top.On = c.Has("board_above"); d.Bottom.On = c.Has("board_below"); }
            foreach (string side in new[] { "board_above", "board_below" })
            {
                DeckLayer l = side == "board_above" ? d.Top : d.Bottom; if (c.Has(side + "_mm") && !l.On) throw new Problem(side + "_mm needs " + side + "."); if (!l.On) continue;
                if (c.Has(side)) { TimberMaterial m = Wood.Material(c, side, wood); if (!c.Has(side + "_mm")) throw new Problem("Give " + side + "_mm."); l.Material = m.Name; l.E = m.Board && !double.IsNaN(m.E90) ? m.E90 : m.E; l.Rho = m.Rho; if (m.Unverified) c.Say("The list marks " + m.Name + " as not checked yet."); }
                if (c.Has(side + "_mm")) l.T = c.Num(side + "_mm"); if (c.Has("board_spacing_mm")) l.Spacing = c.Num("board_spacing_mm"); if (!c.Has("board_fastener")) { if (c.Has(side)) throw new Problem("Give board_fastener: a screw or nail of the list, or \"glued\"."); continue; }
                l.Glued = c.Str("board_fastener").Trim().ToLowerInvariant() == "glued"; if (l.Glued) continue; Fastener f = Wood.Pin(c, "board_fastener", pins); if (!f.Nail && !f.Screw) throw new Problem(f.Id + " is no nail or screw."); if (!c.Has("board_spacing_mm")) throw new Problem("Give board_spacing_mm."); l.FastenerId = f.Id; l.FastenerType = f.Type; l.D = f.D;
            }
            c.Say("Boards count with EN 1995-1-1:2025 B.5: " + string.Join(" and ", new[] { d.Top, d.Bottom }.Where(l => l.On).Select(l => l.Material + " " + Call.F(l.T) + " mm " + (l == d.Top ? "above" : "below") + ", E " + Call.F(l.E) + " N/mm2 along the joist, " + (l.Glued ? "glued" : l.FastenerId + " at " + Call.F(l.Spacing) + " mm"))) + ". The long side of a board lies across the joists; joints between boards must pass on their force.");
        }

        private static void Roles(Call c, TimberSlsSettings s, List<ModelLoadCase> cases)
        {
            List<string> permanent = c.Texts("permanent"), variable = c.Texts("variable"); List<double> psi = c.Numbers("psi");
            string both = permanent.FirstOrDefault(x => variable.Contains(x, StringComparer.OrdinalIgnoreCase));
            if (both != null) throw new Problem(both + " is named as permanent and as variable. Name it once.");
            if (variable.Count > 0 && (psi.Count != 3 || psi.Any(x => x < 0 || x > 1))) throw new Problem("variable needs psi with three values from 0 to 1: psi0, psi1, psi2. EN 1990 Table A1.1 has them per category; ask the person which one applies.");
            if (variable.Count == 0 && psi.Count > 0) throw new Problem("psi belongs to the load cases named in variable; name them as well.");
            foreach (string name in permanent.Concat(variable))
            {
                ModelLoadCase m = cases.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
                if (m == null) throw new Problem("There is no load case \"" + name + "\". The model has: " + string.Join(", ", cases.Select(x => x.Name)) + ".");
                bool v = !permanent.Contains(name);
                s.Cases.RemoveAll(x => x.Name == m.Name);
                s.Cases.Add(new CaseOverride { Name = m.Name, Role = v ? LoadRole.Variable : LoadRole.Permanent, Group = v ? m.Name : "Permanent", Psi0 = v ? psi[0] : 1, Psi1 = v ? psi[1] : 1, Psi2 = v ? psi[2] : 1, Imposed = v });
            }
        }
    }
}
