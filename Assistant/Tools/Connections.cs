using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using AxisVM;
using AxisVM_plugin.Core;
using AxisVM_plugin.Functions;

namespace Nextra.Assistant.Tools
{
    public sealed class ConnectionLoads : Tool
    {
        public ConnectionLoads()
        {
            Name = "connection_loads"; Group = "2. Results"; Seconds = 300; Line = "The loads the members put on a connection: for each force and moment the governing combination, with all six values that act together.";
            Words = "connection joint node forces governing critical combination design detail extract member end concurrent";
            Args = new[]
            {
                Arg.Ids("lines", "lines", "The beams and ribs that meet."), Arg.Ids("nodes", "nodes", "Only the ends at these nodes; without any, every end of the lines."), new Arg("combinations", Kind.Texts, "Only these combinations by name. Leave out for all."),
                Arg.Choice("axes", "global: X, Y, Z. local: each member's own axes.", "global", "local").Or("global"), new Arg("turn_z_deg", Kind.Number, "Global axes turned by this angle about Z (then axes is not used)."), new Arg("turn_x_deg", Kind.Number, "Then about the new x."),
                Arg.Choice("analysis", "Which results.", "linear", "nonlinear").Or("linear"), Arg.Choice("show", "governing: per member end and component. overall: over all ends. all: every combination.", "governing", "overall", "all").Or("overall"), new Arg("limit", Kind.Whole, "Rows shown.").Or("60").Between(1, 2000), new Arg("csv", Kind.File, "Write every combination of every end to this new .csv file.")
            };
            Examples = new[] { new Example("What governs at node 12 for the lines that meet there", "{\"lines\": [3, 7, 9], \"nodes\": [12]}"), new Example("Every end, in the members' own axes", "{\"lines\": \"3-5\", \"axes\": \"local\", \"show\": \"governing\"}") };
            Notes = new[] { "The values are what the member does to the node: for a beam hanging on a column Fz is negative.", "It searches load combinations, not load cases; the model needs combinations and results." };
        }

        /// <summary>What else meets at these nodes: without it the rows do not add up to zero, and a joint would be designed for a part of its load.</summary>
        private static IEnumerable<string> Missing(IAxisVMModel m, ConnectionLoadExtractorFunction.Scope scope, ExtractionResult r)
        {
            HashSet<int> given = new HashSet<int>(r.Ends.Select(e => e.LineId)); Dictionary<int, List<int>> more = new Dictionary<int, List<int>>(); HashSet<int> slab = new HashSet<int>();
            LinkState.BeginCache(m);
            try
            {
                for (int l = 1, count = m.Lines.Count; l <= count; l++)
                {
                    int[] ends = LinkState.LineNodes(m, l); RLineAttr a; if (ends == null || given.Contains(l)) continue;
                    foreach (int n in ends.Select(Math.Abs).Where(r.TargetNodeIds.Contains)) if (LinkState.TryLineAttr(m, l, out a) && LinkState.LineTypeName(a.LineType).Length > 0) { List<int> x; if (!more.TryGetValue(n, out x)) more[n] = x = new List<int>(); x.Add(l); }
                }
                for (int d = 1; d <= m.Domains.Count; d++)
                    foreach (int l in LinkState.ContourLines(m, d).Concat(LinkState.HoleLines(m, d).SelectMany(h => h))) { int[] ends = LinkState.LineNodes(m, l); if (ends != null) foreach (int n in ends.Select(Math.Abs).Where(r.TargetNodeIds.Contains)) slab.Add(n); }
            }
            finally { LinkState.EndCache(); }
            foreach (var kv in more.OrderBy(k => k.Key)) yield return "At node " + kv.Key + " also meet lines " + Find.Ranges(kv.Value) + ", which are not in the table. Add them when they belong to this connection.";
            if (slab.Count > 0) yield return "A slab meets at node " + Find.Ranges(slab) + " and gives its forces to the members along its edge: the rows of one combination do not add up to zero there.";
        }

        public override void Run(Call c)
        {
            IAxisVMModel m = c.Model; ConnectionLoadExtractorFunction.Scope scope;
            try { scope = ConnectionLoadExtractorFunction.Prepare(m, c.Ids("lines"), new HashSet<int>(c.Ids("nodes", true))); }
            catch (ConnectionLoadExtractorFunction.Stopped s) { throw new Problem(s.Headline + ". " + s.Message); }
            List<int> combos = Enumerable.Range(1, scope.Combinations.Count).ToList();
            if (c.Has("combinations")) combos = c.Texts("combinations").Select(n => { int i = scope.Combinations.FindIndex(x => string.Equals(x, n, StringComparison.OrdinalIgnoreCase)); if (i < 0) throw new Problem("There is no combination \"" + n + "\". There are: " + string.Join(", ", scope.Combinations) + "."); return i + 1; }).ToList();
            bool turned = c.Has("turn_z_deg") || c.Has("turn_x_deg"); ForceAxes axes = turned ? ForceAxes.Custom : c.Str("axes") == "local" ? ForceAxes.Local : ForceAxes.Global; CustomAxes custom = new CustomAxes(c.Maybe("turn_z_deg") ?? 0, c.Maybe("turn_x_deg") ?? 0);
            ExtractionResult r = ConnectionLoadExtractorFunction.Extract(m, scope, combos, c.Str("analysis") == "nonlinear", axes, custom);
            if (r.All.Count == 0) throw new Problem("There are no " + c.Str("analysis") + " results for these combinations. Run the analysis in AxisVM first.");
            string[] names = ConnectionLoadMath.Names(axes); string show = c.Str("show");
            c.Say(Call.Count(r.Ends.Count, "member end", "member ends") + " at nodes " + Find.Ranges(r.TargetNodeIds) + ", " + Call.Count(combos.Count, "combination", "combinations") + ". " + r.AxesText + "; what the member does to the node; kN, kNm.");
            string[] six = names.Select((n, i) => n + " " + ConnectionLoadMath.Unit(i)).ToArray(); Func<EndLoadRow, IEnumerable<string>> values = x => x.In(axes).Select(Call.Force); Func<MemberEnd, string> end = e => "line " + e.LineId + " " + e.EndLabel.ToLowerInvariant() + ", node " + e.NodeId;
            if (show == "all") c.Table(new[] { "end", "combination" }.Concat(six).ToArray(), r.All.Select(x => new[] { end(x.End), x.ComboName }.Concat(values(x)).ToArray()), c.Whole("limit"), "raise limit or write a csv");
            else c.Table(new[] { "governs for", "end", "combination" }.Concat(six).ToArray(), r.Critical.Where(k => (k.End == null) == (show == "overall")).Select(k => new[] { names[k.Component] + (k.Kind == CriticalKind.MaxPositive ? " max" : " min") + (k.SignMatches ? "" : " (all of one sign)"), end(k.Row.End), k.Row.ComboName }.Concat(values(k.Row)).ToArray()), c.Whole("limit"));
            c.Notes(r.Checks.Concat(Missing(m, scope, r)));
            if (c.Has("csv"))
            {
                if (Registry.ReadOnly) throw new Problem("csv writes a file and this server is read-only."); string path = c.File("csv", true); if (File.Exists(path)) throw new Problem(path + " exists already. Give another name; nothing is overwritten.");
                File.WriteAllText(path, ConnectionLoadMath.ToDelimited(new[] { "Line", "End", "Node", "Combination" }.Concat(six).ToList(), r.All.Select(x => (IList<string>)new[] { x.End.LineId.ToString(), x.End.EndLabel, x.End.NodeId.ToString(), x.ComboName }.Concat(x.In(axes).Select(ConnectionLoadMath.Num)).ToList()), ',', false), new UTF8Encoding(true)); c.Say("Wrote " + r.All.Count + " rows to " + path);
            }
        }
    }
}
