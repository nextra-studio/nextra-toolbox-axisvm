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
            Args = new[]
            {
                Arg.Ids("floor", "lines", "Beams of floors."), new Arg("roof", Kind.Ids, "Beams of roofs; they have their own limits.") { Of = "lines", Default = "none" }, Arg.Choice("floor_limits", "Limits for the floor beams; left out: as set in the window.", TimberSlsPresets.Names), Arg.Choice("roof_limits", "Limits for the roof beams; left out: as set in the window.", TimberSlsPresets.Names),
                new Arg("kdef", Kind.Number, "One value for all; left out: from the timber member or EN 1995-1-1 Table 3.2.").Between(0, 10), new Arg("service_class", Kind.Whole, "Used when the member has none.").Between(1, 3), new Arg("precamber_mm", Kind.Number, "Of all floor and roof beams.").Between(0, 500),
                Arg.Choice("loads", "load_groups: combinations made from the load groups and the roles below. sls_combinations: the SLS combinations of the model. Left out: as set in the window.", "load_groups", "sls_combinations"),
                new Arg("permanent", Kind.Texts, "Load cases that are permanent; needed for cases without a load group."), new Arg("variable", Kind.Texts, "Load cases that are variable; needed for cases without a load group."),
                new Arg("psi", Kind.Numbers, "psi0, psi1, psi2 of the cases named in variable, such as [0.7, 0.5, 0.3]. Needed with variable: ask the person for the category, do not guess."),
                Arg.Choice("vibration", "Floor vibration.", "off", "2004", "2025"), new Arg("floor_width_m", Kind.Number, "Vibration: width of the floor field.").Between(0.1, 100), new Arg("spacing_m", Kind.Number, "Vibration: distance between the beams.").Between(0.05, 10),
                new Arg("permanent_kN_m2", Kind.Number, "Vibration: permanent load of the floor.").Between(0, 50), new Arg("limit", Kind.Whole, "Beams shown, the worst first.").Or("30").Between(1, 1000)
            };
            Examples = new[] { new Example("Floor beams 3 to 8", "{\"floor\": \"3-8\"}"), new Example("With vibration for joists 0.6 m apart", "{\"floor\": \"3-8\", \"vibration\": \"2004\", \"floor_width_m\": 5, \"spacing_m\": 0.6, \"permanent_kN_m2\": 1.2}") };
            Notes = new[] { "It starts from what the person set in the Timber SLS window for this model and does not change those settings; the answer says what was used.", "It reads the linear results per load case and adds creep itself." };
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
            if (c.Has("floor_width_m")) s.Vibration.Width = c.Num("floor_width_m"); if (c.Has("spacing_m")) s.Vibration.Spacing = c.Num("spacing_m"); if (c.Has("permanent_kN_m2")) s.Vibration.PermanentLoad = c.Num("permanent_kN_m2");

            List<ModelLoadCase> cases = b.ReadLoadCases();
            Roles(c, s, cases);
            if (c.Has("loads")) s.LoadSource = c.Str("loads") == "load_groups" ? LoadSource.Auto : LoadSource.AxisVMCombinations;
            if (s.LoadSource == LoadSource.AxisVMCombinations && (c.Has("loads") || s.SelectedCombinations.Count == 0)) s.SelectedCombinations = b.ReadCombinations().Where(x => x.IsSls).Select(x => x.Name).ToList();
            SlsRun r = b.Run(s, cases);
            if (r.Spans.Count == 0 && r.Cases.Values.All(x => x.Role == LoadRole.Ignore))
                throw new Problem("No load case has a role, because none is in a load group: " + string.Join(", ", r.Cases.Values.Select(x => x.Name)) + ". Give them with permanent, variable and psi, or put the cases in load groups in AxisVM.");
            if (r.Spans.Count == 0) throw new Problem("Nothing could be checked. " + string.Join(" ", r.Notes));
            Func<double, string> f = v => double.IsNaN(v) ? "-" : Call.F(Math.Round(v, 3));
            c.Say(Call.Count(r.Spans.Count, "span", "spans") + ", " + r.Spans.Count(x => x.Status == "OK") + " OK. " + Call.Count(r.Combinations.Count, "combination", "combinations") + "; creep: " + s.Floor.CreepModel + "; loads: " + s.LoadSource + "; vibration: " + (s.Vibration.Method == VibrationMethod.Off ? "not checked" : s.Vibration.Method + ", floor " + Call.F(s.Vibration.Width) + " m wide, beams each " + Call.F(s.Vibration.Spacing) + " m, " + Call.F(s.Vibration.PermanentLoad) + " kN/m²") + ".");
            c.Table(new[] { "lines", "group", "length m", "section", "kdef", "result", "utilisation", "governing check", "deflection mm", "limit mm", "combination", "vibration" },
                r.Spans.OrderByDescending(x => double.IsNaN(x.Uc) ? 1e9 : x.Uc).Select(x => new[]
                {
                    Find.Ranges(x.Span.Lines), x.Span.Group, f(x.Span.Length), x.Span.Section + " " + x.Span.Material, f(x.Kdef), x.Error ?? x.Status, f(x.Uc), x.Governing == null ? "-" : TimberSlsMath.QuantityName(x.Governing.Row.Quantity) + ", " + x.Reference,
                    x.Governing == null ? "-" : f(x.Governing.W), x.Governing == null ? "-" : f(x.Governing.Limit), x.Governing == null ? "-" : x.Governing.Combination, double.IsNaN(x.VibUc) ? "-" : f(x.VibUc) + " " + x.VibNote
                }), c.Whole("limit"));
            c.Notes(r.Notes);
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
