using System;
using System.Collections.Generic;
using System.Linq;
using AxisVM_plugin.Core;
using Nextra.Results;

namespace Nextra.Assistant.Tools
{
    public sealed class Properties : Tool
    {
        public Properties()
        {
            Name = "properties"; Group = "1. The open model"; Offline = true; Seconds = 120; Line = "Read the values AxisVM has for sections and materials (A, Iy, E, G, strengths) and the stiffness of members (EA, EI, GA, GIt).";
            Words = "section material stiffness bending EI EA GA inertia area modulus density strength fy fck fmk kdef cross-section";
            Args = new[]
            {
                Arg.Ids("lines", "lines"), new Arg("names", Kind.Texts, "Sections or materials by name, instead of lines. \"all\": every one of the model."), new Arg("values", Kind.Texts, "Only these, for example EIy, A, fmk. Leave out for all."),
                new Arg("file", Kind.File, "Read this .axresults.json (from results_to_rhino) and not AxisVM; then give names, or lines.")
            };
            Examples = new[] { new Example("Bending stiffness of beams 1 to 4", "{\"lines\": \"1-4\", \"values\": [\"EIy\", \"EIz\"]}"), new Example("Everything about one section", "{\"names\": [\"IPE 300\"]}") };
            Notes = new[] { "Stiffness is without creep; for timber AxisVM divides by 1 + kdef for displacements, and kdef is in the list.", "Units stand with every value. It needs no analysis." };
        }

        public override void Run(Call c)
        {
            IResultSource s = c.Has("file") ? (IResultSource)ResultFile.Read(c.File("file")) : new LiveResults(c.Model);
            if (s.Properties.Count == 0) throw new Problem(c.Has("file") ? "This file has no section and material values: it was written by an older toolbox. Run results_to_rhino again." : PropertyReader.Problems.Count > 0 ? "AxisVM did not give the sections and materials: " + PropertyReader.Problems[0] : "The model has no sections or materials yet.");
            List<string> want = c.Has("values") ? c.Texts("values") : null; Func<PropertyValue, bool> on = p => want == null || want.Any(w => string.Equals(w, p.Key, StringComparison.OrdinalIgnoreCase) || p.Key.EndsWith("_" + w, StringComparison.OrdinalIgnoreCase));
            List<string[]> rows = new List<string[]>();
            if (c.Has("names"))
            {
                List<string> names = c.Texts("names"); bool all = names.Count == 1 && string.Equals(names[0], "all", StringComparison.OrdinalIgnoreCase);
                Func<string, string> plain = x => x.Replace(" ", "").ToLowerInvariant();
                List<PropertySet> hit = s.Properties.Where(p => all || names.Any(n => plain(n) == plain(p.Name))).ToList();
                if (hit.Count == 0) throw new Problem("The model has no section or material " + string.Join(", ", names) + ". It has " + string.Join(", ", s.Properties.Select(p => p.Name)) + ".");
                foreach (PropertySet p in hit) foreach (PropertyValue v in p.Items.Where(on)) rows.Add(new[] { p.What + " " + p.Name, v.Key, v.Plain, v.Unit, v.Name });
            }
            else
            {
                List<ResultElement> lines = s.Model.Where(e => e.What == "line" && e.Material.Length > 0).ToList();
                string given = c.Has("lines") ? string.Join(",", c.Texts("lines")).Trim().ToLowerInvariant() : "";
                if (c.Has("file") && given.StartsWith("select")) throw new Problem("A results file has no selection. Give numbers.");
                if (!c.Has("file") || (given.Length > 0 && given != "all")) { HashSet<int> ids = c.Has("file") ? Results.Numbers(given, "lines") : new HashSet<int>(c.Ids("lines")); lines = lines.Where(e => ids.Contains(e.Id)).ToList(); }
                if (lines.Count == 0) throw new Problem("None of these lines is a member with a material.");
                foreach (var g in lines.GroupBy(e => e.Section + "|" + e.Material + "|" + e.Kdef))
                    foreach (PropertyValue v in ResultAttributes.Of(g.First(), s.Properties).Where(on)) rows.Add(new[] { "lines " + string.Join(", ", g.Take(12).Select(e => e.Id)) + (g.Count() > 12 ? " and " + (g.Count() - 12) + " more" : ""), v.Key, v.Plain, v.Unit, v.Name });
            }
            if (rows.Count == 0) throw new Problem("None of these has a value " + string.Join(", ", want) + ".");
            c.Table(new[] { "of", "value", "", "unit", "meaning" }, rows, 200);
        }
    }
}
