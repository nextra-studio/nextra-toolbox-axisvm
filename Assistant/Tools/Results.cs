using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using AxisVM_plugin.Core;
using Nextra.Results;

namespace Nextra.Assistant.Tools
{
    public sealed class Results : Tool
    {
        public Results()
        {
            Name = "results"; Group = "2. Results"; Seconds = 300; Offline = true; Line = "Read results: displacements, member forces and stresses, reactions of supports, hinges, springs and links, surface forces, stresses and strains; largest and smallest values with where and which case, or the whole table.";
            Words = "analysis linear nonlinear envelope maximum minimum moment shear normal axial deflection reaction support stress strain slab table csv export utilisation";
            Args = new[]
            {
                Arg.Choice("kind", "The sort of result. Leave out to see the sorts, their components and the cases.", ResultKind.All.Select(k => k.Key).ToArray()),
                new Arg("case", Kind.Text, "Load case or combination by name; \"envelope\": all cases of that analysis, each value with the case it comes from.").Or("envelope"),
                Arg.Choice("analysis", "Which analysis.", "linear", "nonlinear").Or("linear, or nonlinear when that is all there is"), new Arg("component", Kind.Text, "One component, for example My. Leave out for all.").Called("value"),
                new Arg("ids", Kind.Ids, "Only these numbers: lines for members, domains for surfaces, nodes for displacements, supports by their node, or \"selected\".") { Default = "all" },
                Arg.Choice("show", "extremes: largest and smallest of each component. table: every value.", "extremes", "table").Or("extremes"), new Arg("limit", Kind.Whole, "Rows of the table.").Or("40").Between(1, 2000),
                new Arg("csv", Kind.File, "Write the whole table to this new .csv file."), new Arg("file", Kind.File, "Read this .axresults.json (from results_to_rhino) and not AxisVM.")
            };
            Examples = new[]
            {
                new Example("What is there", "{}"), new Example("Largest moments of all cases", "{\"kind\": \"line_forces\", \"component\": \"My\"}"), new Example("Reactions of one combination", "{\"kind\": \"nodal_reactions\", \"case\": \"ULS 1\", \"show\": \"table\"}"),
                new Example("Forces along line 3", "{\"kind\": \"line_forces\", \"case\": \"ULS 1\", \"ids\": [3], \"show\": \"table\"}")
            };
            Notes = new[]
            {
                "Units: kN, kNm, mm, mrad, N/mm². A reaction is the force on the support: under a load down Rz is negative.", "Member forces are in the member's own axes, along local x. AxisVM's sign of My: a beam on two supports under a load down has a negative My in its middle, a cantilever a positive one at its support. Say which side is in tension, not only the sign.",
                "The envelope is taken from the single cases listed, with permanent and variable cases side by side; for design use the combinations.", "Strains are calculated from the stresses (linear, isotropic)."
            };
        }

        public override void Run(Call c)
        {
            IResultSource s = c.Has("file") ? (IResultSource)ResultFile.Read(c.File("file")) : new LiveResults(c.Model);
            if (s.Cases.Count == 0) throw new Problem("There are no results. Run the analysis in AxisVM first (Static, Linear analysis), or ask the person to. This tool never calculates.");
            c.Say(s.Title);
            if (!c.Has("kind"))
            {
                c.Say("Kinds: "); foreach (ResultKind x in s.Kinds) c.Say("  " + x.Key + " (" + x.Name + "; " + x.Axes + "): " + string.Join(", ", x.Components.GroupBy(k => k.Unit).Select(g => string.Join(" ", g.Select(k => k.Name)) + " [" + g.Key + "]")));
                foreach (var g in s.Cases.GroupBy(x => x.Nonlinear)) c.Say((g.Key ? "Nonlinear" : "Linear") + " cases: " + string.Join(", ", g.Select(x => x.Name + (x.Combination ? " (combination)" : ""))));
                c.Notes(s.Cases.Select(x => x.Warning).Where(w => w.Length > 0)); return;
            }
            ResultKind kind = ResultKind.Find(c.Str("kind")); int only = -1;
            if (!s.Kinds.Contains(kind)) throw new Problem("The model has nothing for " + kind.Key + ". It has: " + string.Join(", ", s.Kinds.Select(k => k.Key)) + ".");
            if (c.Has("component"))
            {
                string want = c.Str("component"); only = Array.FindIndex(kind.Components, k => k.Name == want); if (only < 0) only = Array.FindIndex(kind.Components, k => string.Equals(k.Name, want, StringComparison.OrdinalIgnoreCase));
                if (only < 0) throw new Problem(kind.Key + " has no component \"" + want + "\". It has: " + string.Join(", ", kind.Components.Select(k => k.Name)) + ".");
            }
            bool nonlinear = c.Has("analysis") ? c.Str("analysis") == "nonlinear" : s.Cases.All(x => x.Nonlinear); List<ResultCase> cases = s.Cases.Where(x => x.Nonlinear == nonlinear).ToList();
            if (cases.Count == 0) throw new Problem("There are no " + (nonlinear ? "nonlinear" : "linear") + " results; there are " + (nonlinear ? "linear" : "nonlinear") + " ones.");
            string name = c.Str("case"); bool envelope = new[] { "envelope", "all", "min", "max" }.Contains(name.ToLowerInvariant());
            if (!envelope)
            {
                List<ResultCase> hit = cases.Where(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase)).ToList();
                if (hit.Count == 0) throw new Problem("There is no " + (nonlinear ? "nonlinear" : "linear") + " result \"" + name + "\". There are: " + string.Join(", ", cases.Select(x => x.Name)) + ", or envelope.");
                cases = hit;
            }
            HashSet<int> ids = Wanted(c, kind); List<ResultTable> tables = cases.Select(x => s.Table(kind, x)).ToList();
            List<KeyValuePair<ResultRow, ResultCase>> rows = tables.SelectMany(t => t.Rows.Where(r => ids == null || ids.Contains(Number(r.Element))).Select(r => new KeyValuePair<ResultRow, ResultCase>(r, t.Case))).ToList();
            int[] shown = only >= 0 ? new[] { only } : Enumerable.Range(0, kind.Components.Length).ToArray();
            c.Say(kind.Name + ", " + (nonlinear ? "nonlinear" : "linear") + ", " + (envelope ? "all of: " + string.Join(", ", cases.Select(x => x.Name)) : cases[0].Name) + ". Axes: " + kind.Axes + ". " + rows.Count + " places.");
            c.Notes(tables.SelectMany(t => t.Notes).Concat(cases.Select(x => x.Warning)).Where(w => w.Length > 0).Distinct());
            if (rows.Count == 0) { c.Say("No values for these numbers."); return; }

            if (c.Str("show") == "extremes")
            {
                List<string[]> t = new List<string[]>();
                foreach (int k in shown)
                {
                    var v = rows.Where(r => !double.IsNaN(r.Key.Values[k])).ToList(); if (v.Count == 0) { t.Add(new[] { kind.Components[k].Name, "-", kind.Components[k].Unit, "AxisVM gives no value", "", "" }); continue; }
                    foreach (bool top in new[] { true, false })
                    {
                        var best = v[0]; foreach (var r in v) if (top ? r.Key.Values[k] > best.Key.Values[k] : r.Key.Values[k] < best.Key.Values[k]) best = r;
                        t.Add(new[] { kind.Components[k].Name + (top ? " max" : " min"), Call.F(best.Key.Values[k]), kind.Components[k].Unit, Place(best.Key), best.Key.Element.Section.Length > 0 ? best.Key.Element.Section : best.Key.Element.Material, best.Value.Name });
                    }
                }
                c.Table(new[] { "component", "value", "unit", "where", "section", "case" }, t, 100);
            }
            else c.Table(Head(kind, shown), rows.Select(r => Cells(r, shown, false)), c.Whole("limit"), "raise limit, give ids or component, or write a csv");
            if (c.Has("csv"))
            {
                if (Registry.ReadOnly) throw new Problem("csv writes a file and this server is read-only.");
                string path = c.File("csv", true); if (!path.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)) path += ".csv";
                if (File.Exists(path)) throw new Problem(path + " exists already. Give another name; nothing is overwritten.");
                StringBuilder b = new StringBuilder(string.Join(",", Head(kind, shown).Select(Quote)) + "\r\n"); foreach (var r in rows) b.Append(string.Join(",", Cells(r, shown, true).Select(Quote))).Append("\r\n");
                File.WriteAllText(path, b.ToString(), new UTF8Encoding(true)); c.Say("Wrote " + rows.Count + " rows to " + path);
            }
        }

        private static int Number(ResultElement e) { return e.What == "surface" ? e.Domain : e.Id; }
        private static HashSet<int> Wanted(Call c, ResultKind kind)
        {
            if (!c.Has("ids")) return null;
            string s = string.Join(",", c.Texts("ids")).Trim().ToLowerInvariant(); if (s == "all" || s.Length == 0) return null;
            if (s.StartsWith("select"))
            {
                if (c.Has("file")) throw new Problem("A results file has no selection. Give numbers.");
                string of = kind.Key.StartsWith("surface") ? "domains" : kind.Key == "displacements" || kind.Key == "nodal_reactions" ? "nodes" : "lines"; List<int> sel = Model3.Selected(c.Model, of);
                if (of == "nodes") foreach (int i in Model3.Selected(c.Model, "supports")) sel.Add(c.Model.NodalSupports.Item[i].NodeId);
                if (sel.Count == 0) throw new Problem("No " + of + " are selected in AxisVM."); return new HashSet<int>(sel);
            }
            return Numbers(s, "ids");
        }
        /// <summary>"1-4, 7" without a model to compare with.</summary>
        internal static HashSet<int> Numbers(string s, string name)
        {
            HashSet<int> r = new HashSet<int>();
            foreach (string part in s.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries)) { string[] e = part.Split('-'); int a, b; if (e.Length > 2 || !int.TryParse(e[0], out a) || !int.TryParse(e[e.Length - 1], out b)) throw new Problem(name + ": \"" + part + "\" is not a number."); for (int i = a; i <= b && r.Count < 100000; i++) r.Add(i); }
            return r;
        }
        private static string Place(ResultRow r) { return r.Element.Title.ToLowerInvariant() + (r.Element.What == "surface" ? " of domain " + r.Element.Domain : "") + (r.At.Length > 0 ? ", " + r.At : "") + (r.Point != null ? " (" + string.Join(", ", r.Point.Select(v => Call.F(Math.Round(v, 3) + 0.0))) + ")" : ""); }
        private static string[] Head(ResultKind kind, int[] shown) { return new[] { "where (x, y, z m)", "case" }.Concat(shown.Select(k => kind.Components[k].Name + " " + kind.Components[k].Unit)).ToArray(); }
        private static string[] Cells(KeyValuePair<ResultRow, ResultCase> r, int[] shown, bool full) { return new[] { Place(r.Key), r.Value.Name }.Concat(shown.Select(k => full ? double.IsNaN(r.Key.Values[k]) ? "" : r.Key.Values[k].ToString("R") : Call.F(r.Key.Values[k]))).ToArray(); }
        private static string Quote(string s) { return s.IndexOfAny(new[] { ',', '"', '\n' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s; }
    }

    public sealed class ResultsToRhino : Tool
    {
        public ResultsToRhino()
        {
            Name = "results_to_rhino"; Group = "2. Results"; Writes = true; Seconds = 600; Line = "Write the results to a file that Rhino (command AxResults) and Grasshopper (component Results) read for their own objects."; Words = "send export grasshopper rhino back file axresults";
            Args = new[]
            {
                new Arg("path", Kind.File, "The link file or Rhino file the model came from, or the .axresults.json itself. The file is written beside it.").Need(), new Arg("kinds", Kind.Texts, "Only these kinds (see results). Leave out for all."), new Arg("cases", Kind.Texts, "Only these cases and combinations. Leave out for all.")
            };
            Examples = new[] { new Example("Everything, beside the link file", "{\"path\": \"C:\\\\Projects\\\\Hall.axlink.json\"}") }; Notes = new[] { "An older results file of the same model is replaced." };
        }
        public override void Run(Call c)
        {
            string path = c.File("path", true); if (!path.EndsWith(ResultFile.Extension, StringComparison.OrdinalIgnoreCase)) path = ResultFile.PathFor(path);
            LiveResults live = new LiveResults(c.Model); List<ResultKind> kinds = live.Kinds; List<ResultCase> cases = live.Cases;
            if (c.Has("kinds")) kinds = c.Texts("kinds").Select(k => live.Kinds.FirstOrDefault(x => string.Equals(x.Key, k, StringComparison.OrdinalIgnoreCase)) ?? throw new Problem("No kind \"" + k + "\". There are: " + string.Join(", ", live.Kinds.Select(x => x.Key)) + ".")).ToList();
            if (c.Has("cases")) { List<string> n = c.Texts("cases"); foreach (string x in n) if (!cases.Any(k => string.Equals(k.Name, x, StringComparison.OrdinalIgnoreCase))) throw new Problem("No case \"" + x + "\" with results. There are: " + string.Join(", ", cases.Select(k => k.Title)) + "."); cases = cases.Where(k => n.Contains(k.Name, StringComparer.OrdinalIgnoreCase)).ToList(); }
            int rows = ResultFile.Write(path, live.Name, "AxisVM", live.Model, live.Properties, kinds.SelectMany(k => cases.Select(x => live.Table(k, x))));
            if (cases.Count == 0) c.Say("There are no results yet: only the members, sections and materials were written. Run the analysis in AxisVM for forces and displacements.");
            c.Notes(AxisVM_plugin.Core.PropertyReader.Problems.Take(5));
            c.Say("Wrote " + rows + " rows (" + Call.Count(kinds.Count, "kind", "kinds") + ", " + Call.Count(cases.Count, "case", "cases") + ") to " + path); c.Say("In Rhino: AxResults, or AxResultAttributes to put the values on the objects. In Grasshopper: the components Results and Properties with this path."); c.Notes(cases.Select(x => x.Warning).Where(w => w.Length > 0));
        }
    }
}
