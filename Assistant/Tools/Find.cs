using System;
using System.Collections.Generic;
using System.Linq;
using AxisVM;
using AxisVM_plugin.Core;
using Nextra.Results;

namespace Nextra.Assistant.Tools
{
    public sealed class Find : Tool
    {
        public Find()
        {
            Name = "find"; Group = "1. The open model"; Line = "List lines, nodes, domains, load panels or nodal supports with their numbers and properties, filtered. Can select them in AxisVM.";
            Words = "list filter search section material length vertical horizontal column beam slab ids numbers coordinates members";
            Args = new[]
            {
                Arg.Choice("what", "What to list.", "lines", "nodes", "domains", "panels", "supports").Or("lines"), Arg.Ids("ids", "lines", "Only these numbers of whatever \"what\" says.").Or("all"),
                new Arg("type", Kind.Text, "Lines: beam, rib, truss, spring, line."), new Arg("section", Kind.Text, "A part of the section name, for example IPE300."), new Arg("material", Kind.Text, "A part of the material name."),
                Arg.Choice("direction", "Lines only.", "vertical", "horizontal", "sloped"), new Arg("min_length_m", Kind.Number, "Lines only."), new Arg("max_length_m", Kind.Number, "Lines only."), new Arg("z_m", Kind.Number, "Everything that lies wholly at this height."),
                new Arg("select", Kind.Flag, "Select what is found in AxisVM, so the person sees it.").Or("false"), new Arg("limit", Kind.Whole, "Rows shown.").Or("40").Between(1, 2000)
            };
            Examples = new[] { new Example("All beams with an IPE section", "{\"section\": \"IPE\"}"), new Example("Select the columns", "{\"direction\": \"vertical\", \"select\": true}"), new Example("The supports with their nodes", "{\"what\": \"supports\"}") };
            Notes = new[] { "Numbers are those AxisVM shows now. After meshing, splitting, merging or a nonlinear analysis they can be others." };
        }

        private sealed class Row { public int Id; public string[] Cells; public List<double[]> Points = new List<double[]>(); public string Type = "", Section = "", Material = ""; }

        public override void Run(Call c)
        {
            IAxisVMModel m = c.Model; string what = c.Str("what"); List<Row> rows = new List<Row>(); string[] head;
            foreach (string only in new[] { "type", "section", "material", "direction", "min_length_m", "max_length_m" })
                if (c.Has(only) && what != "lines" && !(what == "domains" && only == "material")) throw new Problem(only + " only works with what: \"lines\".");
            HashSet<int> ids = null;
            if (c.Has("ids") && c.Str("ids") != "all") ids = new HashSet<int>(Numbers(c, m, what));
            LinkState.BeginCache(m);
            try
            {
                switch (what)
                {
                    case "lines":
                        head = new[] { "line", "member", "type", "section", "material", "length m", "from (node: x, y, z m)", "to" };
                        Dictionary<int, ResultElement> known = new ModelResults(m).Geometry().Where(e => e.What == "line").ToDictionary(e => e.Id);
                        ModelTable t = new ModelTable(m);
                        for (int i = 1; i <= t.Lines; i++)
                        {
                            if (ids != null && !ids.Contains(i)) continue;
                            ResultElement e; known.TryGetValue(i, out e); int start = t.A[i], end = t.B[i]; double[] a = P(m, start), b = P(m, end);
                            if (e != null && e.Points.Count > 1 && Far(e.Points[0], a) > Far(e.Points[0], b)) { int n = start; start = end; end = n; double[] p = a; a = b; b = p; }   // from the start of local x
                            string type = t.Type[i].ToString().Substring(2).ToLowerInvariant().Replace("simpleline", "line");
                            rows.Add(new Row { Id = i, Type = type, Section = e == null ? "" : e.Section, Material = e == null ? "" : e.Material, Points = { a, b }, Cells = new[] { i.ToString(), t.Member[i] > 0 ? t.Member[i].ToString() : "-", type, e == null ? "-" : e.Section, e == null ? "-" : e.Material, Call.F(t.Straight[i] ? t.Length(i) : m.Lines.Item[i].Length), start + ": " + T(a), end + ": " + T(b) } });
                        }
                        break;
                    case "nodes":
                        head = new[] { "node", "x, y, z m" };
                        for (int i = 1, count = m.Nodes.Count; i <= count; i++) { if (ids != null && !ids.Contains(i)) continue; double[] p = P(m, i); rows.Add(new Row { Id = i, Points = { p }, Cells = new[] { i.ToString(), T(p) } }); }
                        break;
                    case "domains":
                        head = new[] { "domain", "type", "material", "thickness mm", "corners m" };
                        foreach (ResultElement e in new ModelResults(m).Geometry().Where(e => e.What == "domain" && (ids == null || ids.Contains(e.Id))))
                            rows.Add(new Row { Id = e.Id, Type = e.Type, Material = e.Material, Points = e.Points, Cells = new[] { e.Id.ToString(), e.Type, e.Material, Call.F(e.Thickness * 1000), string.Join(" ", e.Points.Take(8).Select(p => "(" + T(p) + ")")) + (e.Points.Count > 8 ? " ..." : "") } });
                        break;
                    case "panels":
                        head = new[] { "panel", "corners m" };
                        for (int i = 1; i <= m.LoadPanels.Count; i++)
                        {
                            if (ids != null && !ids.Contains(i)) continue;
                            Nextra.Ui.Plate3 p = ModelScene.Panel(m, m.LoadPanels.get_UID(i)); List<double[]> q = p == null ? new List<double[]>() : p.Outline.Select(x => new[] { x.X, x.Y, x.Z }).ToList();
                            rows.Add(new Row { Id = i, Points = q, Cells = new[] { i.ToString(), string.Join(" ", q.Select(x => "(" + T(x) + ")")) } });
                        }
                        break;
                    default:
                        head = new[] { "support", "node", "x, y, z m" };
                        for (int i = 1; i <= m.NodalSupports.Count; i++) { if (ids != null && !ids.Contains(i)) continue; int n = m.NodalSupports.Item[i].NodeId; double[] p = P(m, n); rows.Add(new Row { Id = i, Points = { p }, Cells = new[] { i.ToString(), n.ToString(), T(p) } }); }
                        break;
                }
            }
            finally { LinkState.EndCache(); }

            Func<string, string, bool> has = (text, part) => text.Replace(" ", "").IndexOf(part.Replace(" ", ""), StringComparison.OrdinalIgnoreCase) >= 0;
            List<Row> ribs = new List<Row>(), all = rows; if (c.Has("type")) rows = rows.Where(r => has(r.Type, c.Str("type").TrimEnd('s'))).ToList();
            if (c.Has("type") && has("beam", c.Str("type").TrimEnd('s'))) { ribs = all.Where(r => r.Type == "rib").ToList(); rows = rows.Concat(ribs).ToList(); }   // looked at below, then taken out again
            if (c.Has("section")) rows = rows.Where(r => has(r.Section, c.Str("section"))).ToList();
            if (c.Has("material")) rows = rows.Where(r => has(r.Material, c.Str("material"))).ToList();
            if (c.Has("z_m")) rows = rows.Where(r => r.Points.Count > 0 && r.Points.All(p => Math.Abs(p[2] - c.Num("z_m")) < 0.001)).ToList();
            if (what == "lines")
            {
                Func<Row, double> dz = r => Math.Abs(r.Points[1][2] - r.Points[0][2]), l = r => Math.Sqrt(Enumerable.Range(0, 3).Sum(k => Math.Pow(r.Points[1][k] - r.Points[0][k], 2)));
                if (c.Has("direction")) { string d = c.Str("direction"); rows = rows.Where(r => (dz(r) > 0.999 * l(r) ? "vertical" : dz(r) < 0.001 * l(r) ? "horizontal" : "sloped") == d).ToList(); }
                if (c.Has("min_length_m")) rows = rows.Where(r => l(r) >= c.Num("min_length_m") - 1e-6).ToList();
                if (c.Has("max_length_m")) rows = rows.Where(r => l(r) <= c.Num("max_length_m") + 1e-6).ToList();
            }
            ribs = rows.Where(ribs.Contains).ToList(); rows = rows.Except(ribs).ToList();
            c.Say(rows.Count + " " + what + (rows.Count > 0 ? ": " + Ranges(rows.Select(r => r.Id)) : " fit."));
            if (rows.Count > 0) c.Table(head, rows.Select(r => r.Cells), c.Whole("limit"));
            if (ribs.Count > 0) c.Say("Not listed: " + Call.Count(ribs.Select(r => r.Cells[1]).Distinct().Count(), "rib that fits", "ribs that fit") + " as well (" + Call.Count(ribs.Count, "line", "lines") + "): " + Ranges(ribs.Select(r => r.Id)) + ". A beam on a slab is a rib in AxisVM; leave type out to get both.");
            if (c.Flag("select"))
            {
                m.SelectAll(ELongBoolean.lbFalse); foreach (Row r in rows) Model3.Select(m, what, r.Id);
                try { m.Refresh(); } catch { }
                c.Say("They are selected in AxisVM now.");
            }
        }

        private static IEnumerable<int> Numbers(Call c, IAxisVMModel m, string what)
        {
            // the argument is declared for lines; check it against what is listed
            string s = string.Join(",", c.Texts("ids")).Trim(); if (s.StartsWith("select", StringComparison.OrdinalIgnoreCase)) return Model3.Selected(m, what);
            int count = Model3.Count(m, what); List<int> r = new List<int>();
            foreach (string part in s.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] e = part.Split('-'); int a, b; if (e.Length > 2 || !int.TryParse(e[0], out a) || !int.TryParse(e[e.Length - 1], out b)) throw new Problem("ids: \"" + part + "\" is not a number.");
                if (a < 1 || b > count) throw new Problem("ids: " + part + " does not exist; the model has " + count + " " + what + ".");
                r.AddRange(Enumerable.Range(a, Math.Max(1, b - a + 1)));
            }
            return r;
        }
        private static double[] P(IAxisVMModel m, int node) { return LinkState.NodeXyz(m, node) ?? new double[3]; }
        private static double Far(double[] a, double[] b) { return Math.Abs(a[0] - b[0]) + Math.Abs(a[1] - b[1]) + Math.Abs(a[2] - b[2]); }
        private static string T(double[] p) { return string.Join(", ", p.Select(v => Call.F(Math.Round(v, 4) + 0.0))); }

        /// <summary>1-4, 7: ready to paste into another call.</summary>
        internal static string Ranges(IEnumerable<int> ids)
        {
            List<string> r = new List<string>(); List<int> s = ids.OrderBy(i => i).ToList();
            for (int i = 0; i < s.Count;) { int j = i; while (j + 1 < s.Count && s[j + 1] == s[j] + 1) j++; r.Add(j == i ? s[i].ToString() : s[i] + "-" + s[j]); i = j + 1; }
            return string.Join(", ", r);
        }
    }
}
