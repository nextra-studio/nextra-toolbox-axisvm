using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using AxisVM;
using AxisVM_plugin.Core;
using AxisVM_plugin.UI;
using Nextra.Ui;

namespace AxisVM_plugin.Functions
{
    /// <summary>Joists or studs to be made under a sheet.</summary>
    public sealed class JoistRow
    {
        /// <summary>An I-joist; null: a rectangle Width x Depth of Material.</summary>
        public Joist Joist; public double Width, Depth; public TimberMaterial Material;
        /// <summary>mm.</summary>
        public double Spacing = 600; public bool AlongShorter = true, OtherSide, Rim = true; public int ServiceClass = 1;
        internal double H { get { return Joist != null ? Joist.H : Depth; } }
    }

    /// <summary>
    /// "Panel fasteners": the slip of screws and nails between sheets and joists or studs, as stiffness in the model.
    /// Measured in AxisVM (checks, part "mechanics"): an edge hinge works between a sheet and the line at its edge. On a line inside a sheet it does nothing,
    /// and cutting the sheet there makes it nearly three times too soft in shear. So a member inside a sheet gets a line-to-line link and lies at its real distance.
    /// </summary>
    public static class PanelFastenerFunction
    {
        private const string Title = "Panel fasteners"; private const double Rigid = 1e10, Tol = 1e-3, Reach = 0.7;

        internal sealed class Done { public int Hinges, Links, Joists; public readonly List<string> Notes = new List<string>(); public readonly List<int> Made = new List<int>(); }

        public static int Execute(IAxisVMApplication app)
        {
            Bitmap icon = ModelScene.Icon("PanelFastener");
            try
            {
                IAxisVMModel model = app.Models.Item[1]; if (model == null) return -1; List<int> sheets = Selected(model), members = SectionModifierFunction.SelectedLines(model);
                if (sheets.Count == 0) { Kit.Say(null, icon, Title, "No sheet is selected", "Select the domains that are the sheets, and the joists or studs under them if the model has them. Then start the tool again.", Tone.Info); return 1; }
                using (PanelFastenerForm f = new PanelFastenerForm(sheets.Count, members.Count, MaterialOf(model, sheets[0]), ThicknessOf(model, sheets[0]) * 1000, JoistTables.Load(), TimberMaterials.Load(app, model), Fasteners.Load()))
                {
                    f.ModelPath = JoistSectionFunction.PathOf(model); if (f.ShowDialog() != System.Windows.Forms.DialogResult.OK) return 1; Done r = Run(model, sheets, f.Row == null ? members : new List<int>(), f.Row, f.AtEdges, f.Inside, f.SheetWidth);
                    List<KeyValuePair<string, string>> facts = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>(r.Hinges.ToString(), "edge hinges, " + f.AtEdges.ToString("0") + " kN/m per m"), new KeyValuePair<string, string>(r.Links.ToString(), "links inside sheets, " + f.Inside.ToString("0") + " kN/m per m") };
                    if (r.Joists > 0) facts.Insert(0, new KeyValuePair<string, string>(r.Joists.ToString(), "members made"));
                    using (ResultForm done = new ResultForm(icon, Title, r.Hinges + r.Links > 0 ? "The fasteners are in the model." : "Nothing was connected.", r.Hinges + r.Links > 0 ? Tone.Good : Tone.Warn, facts, r.Notes)) done.ShowDialog();
                }
            }
            catch (Exception ex) { Kit.Say(null, icon, Title, "Panel fasteners stopped", ex.Message, Tone.Bad); return 0; }
            return 1;
        }

        internal static List<int> Selected(IAxisVMModel model) { Array ids; model.Domains.GetSelectedItemIds(out ids); return LinkState.IntList(ids); }
        internal static string MaterialOf(IAxisVMModel model, int domain) { RSurfaceAttr a; return LinkState.TrySurfaceAttr(model, domain, out a) ? LinkState.MaterialName(model, a.MaterialId) : ""; }
        internal static double ThicknessOf(IAxisVMModel model, int domain) { RSurfaceAttr a; return LinkState.TrySurfaceAttr(model, domain, out a) ? a.Thickness : 0; }

        // ---- small vectors
        private static double[] Sub(double[] a, double[] b) { return new[] { a[0] - b[0], a[1] - b[1], a[2] - b[2] }; }
        private static double[] Add(double[] a, double[] b, double t) { return new[] { a[0] + t * b[0], a[1] + t * b[1], a[2] + t * b[2] }; }
        private static double Dot(double[] a, double[] b) { return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]; }
        private static double[] Cross(double[] a, double[] b) { return new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] }; }
        private static double Len(double[] a) { return Math.Sqrt(Dot(a, a)); }
        private static double[] Unit(double[] a) { double l = Len(a); return new[] { a[0] / l, a[1] / l, a[2] / l }; }
        private static double Gap(double[] a, double[] b) { return Len(Sub(a, b)); }

        /// <summary>One sheet: its outline as it is now. Lines are kept by their UID, because a cut gives them other numbers.</summary>
        private sealed class Sheet
        {
            public int Uid; public double T; public double[] O, N, U, V; public List<double[]> Corners;
            public double[] Flat(double[] p) { double[] d = Sub(p, O); return new[] { Dot(d, U), Dot(d, V) }; }
        }

        private static Sheet Read(IAxisVMModel m, int domain, Done r)
        {
            RSurfaceAttr a; if (!LinkState.TrySurfaceAttr(m, domain, out a) || a.Thickness <= 0) { r.Notes.Add("Domain " + domain + " has no single thickness and was left out."); return null; }
            List<double[]> p = Outline(m, domain); RPoint3d n = new RPoint3d(); if (p == null || m.Domains.Item[domain].GetNormalVector(ref n) <= 0) { r.Notes.Add("Domain " + domain + " has a curved or open outline and was left out."); return null; }
            Sheet s = new Sheet { Uid = m.Domains.get_UID(domain), T = a.Thickness, O = p[0], N = Unit(new[] { n.x, n.y, n.z }), Corners = p };
            int longest = Enumerable.Range(0, p.Count).OrderByDescending(i => Math.Round(Gap(p[i], p[(i + 1) % p.Count]), 6)).First(); s.U = Unit(Sub(p[(longest + 1) % p.Count], p[longest])); s.V = Cross(s.N, s.U); return s;
        }

        /// <summary>Corner points in order; null for arcs.</summary>
        private static List<double[]> Outline(IAxisVMModel m, int domain)
        {
            List<int> lines = LinkState.ContourLines(m, domain); if (lines.Count < 3 || lines.Any(l => LinkState.IsArc(m, l))) return null; List<int[]> ends = lines.Select(l => LinkState.LineNodes(m, l)).ToList(); List<int> order = new List<int>();
            int at = ends[0].Intersect(ends[ends.Count - 1]).DefaultIfEmpty(ends[0][0]).First(); foreach (int[] e in ends) { order.Add(at); at = e[0] == at ? e[1] : e[1] == at ? e[0] : 0; if (at == 0) return null; }
            return order.Select(n => LinkState.NodeXyz(m, n)).ToList();
        }

        private static bool OnSegment(double[] p, double[] a, double[] b) { double l = Gap(a, b); return Math.Abs(Gap(p, a) + Gap(p, b) - l) < 1e-6 + 1e-9 * l || (Len(Cross(Sub(p, a), Unit(Sub(b, a)))) < Tol && Dot(Sub(p, a), Sub(b, a)) > -Tol * l && Dot(Sub(p, b), Sub(a, b)) > -Tol * l); }

        /// <summary>Where the line P + t U (t in metres) runs inside the outline; a line on an edge counts as inside.</summary>
        private static List<double[]> Inside(Sheet s, double[] p, double[] u)
        {
            double[] fp = s.Flat(p), fu = { Dot(u, s.U), Dot(u, s.V) }; List<double[]> all = new List<double[]>();
            foreach (double side in new[] { -1e-5, 1e-5 })
            {
                double[] q = { fp[0] - fu[1] * side, fp[1] + fu[0] * side }; List<double> t = new List<double>();
                for (int i = 0; i < s.Corners.Count; i++)
                {
                    double[] a = s.Flat(s.Corners[i]), b = s.Flat(s.Corners[(i + 1) % s.Corners.Count]); double da = (a[0] - q[0]) * -fu[1] + (a[1] - q[1]) * fu[0], db = (b[0] - q[0]) * -fu[1] + (b[1] - q[1]) * fu[0]; if ((da > 0) == (db > 0)) continue;
                    double w = da / (da - db); t.Add((a[0] + w * (b[0] - a[0]) - q[0]) * fu[0] + (a[1] + w * (b[1] - a[1]) - q[1]) * fu[1]);
                }
                t.Sort(); for (int i = 0; i + 1 < t.Count; i += 2) all.Add(new[] { t[i], t[i + 1] });
            }
            List<double[]> joined = new List<double[]>(); foreach (double[] x in all.Where(x => x[1] - x[0] > 0.05).OrderBy(x => x[0])) { double[] last = joined.LastOrDefault(); if (last != null && x[0] <= last[1] + Tol) last[1] = Math.Max(last[1], x[1]); else joined.Add((double[])x.Clone()); }
            return joined;
        }

        /// <summary>Connects the sheets with the members (or makes them). kN/m per metre of line. No windows.</summary>
        internal static Done Run(IAxisVMModel m, List<int> domains, List<int> members, JoistRow row, double atEdges, double inside, double sheetWidth = 0)
        {
            if (!(atEdges > 0) || !(inside > 0)) throw new ArgumentException("The stiffness at the edges and inside must be above 0."); if (row != null && !(row.Spacing >= 50)) throw new ArgumentException("The spacing of the joists must be at least 50 mm.");
            Done r = new Done(); ModelScene.UndoStep(m, Title); m.BeginUpdate(); LinkState.EndCache();
            try
            {
                Dictionary<int, double[]> ways = new Dictionary<int, double[]>();   // joist direction by sheet: a cut can change which side is the longer one
                if (sheetWidth > 0) domains = Split(m, domains, members, row, sheetWidth / 1000, ways, r);
                List<Sheet> sheets = domains.Select(d => Read(m, d, r)).Where(s => s != null).ToList(); Net net = new Net(m); List<int> uids = members.Select(l => m.Lines.get_UID(l)).ToList();
                if (row != null) foreach (Sheet s in sheets) uids.AddRange(MakeJoists(net, s, row, ways, r));
                Work w = new Work { Net = net, M = m, R = r, Sheets = sheets }; HashSet<int> below = new HashSet<int>();   // UIDs of contour lines with a member at a distance
                foreach (int uid in uids.Distinct()) w.Member(uid, inside, below);
                if (row != null && row.Rim) foreach (Sheet s in sheets) w.Rim(s, row, below);
                foreach (Sheet s in sheets) w.Edges(s, atEdges, below);
                r.Joists = r.Made.Distinct().Count(); w.Report();
            }
            finally { m.EndUpdate(); try { m.Refresh(); } catch { } }
            return r;
        }

        /// <summary>Cuts domains at the real joints between sheets, along the joists or studs. AxisVM does the cut, so loads and supports stay. Returns the domains as they are then.</summary>
        private static List<int> Split(IAxisVMModel m, List<int> domains, List<int> members, JoistRow row, double width, Dictionary<int, double[]> ways, Done r)
        {
            if (width < 0.2) throw new ArgumentException("The sheet width must be at least 200 mm."); List<int> uids = domains.Select(d => m.Domains.get_UID(d)).ToList(), all = new List<int>(); int joints = 0;
            foreach (int uid in uids)
            {
                Sheet s = Read(m, m.Domains.get_IndexOfUID(uid), r); if (s == null) continue; Net net = new Net(m); double[] u = null;
                if (row != null) u = row.AlongShorter ? s.V : s.U; else foreach (int l in members) { int id = m.Lines.get_UID(l); if (!net.Lines.ContainsKey(id)) continue; double[][] e = net.Ends(id); double[] t = Unit(Sub(e[1], e[0])); if (Math.Abs(Dot(t, s.N)) < 1e-3) { u = t; break; } }
                if (u == null) { all.Add(uid); r.Notes.Add("Domain " + m.Domains.get_IndexOfUID(uid) + " was not cut into sheets: no selected member gives the direction."); continue; }
                double[] v = Cross(s.N, u); List<double> across = s.Corners.Select(c => Dot(Sub(c, s.O), v)).ToList(); List<int> cuts = new List<int>(), outline = LinkState.ContourLines(m, m.Domains.get_IndexOfUID(uid)).Select(l => m.Lines.get_UID(l)).ToList();
                for (double x = across.Min() + width; x < across.Max() - 0.05; x += width)
                {
                    if (across.Where((a, i) => Math.Abs(a - x) < Tol && Math.Abs(across[(i + 1) % across.Count] - x) < Tol).Any()) continue; double[] p = Add(s.O, v, x);   // an edge is there already
                    foreach (double[] t in Inside(s, p, u)) { int a = net.Cut(Add(p, u, t[0]), net.Lines.Keys), b = net.Cut(Add(p, u, t[1]), net.Lines.Keys); cuts.Add(net.Line(a, b)); }
                }
                if (cuts.Count == 0) { all.Add(uid); continue; } HashSet<int> before = new HashSet<int>(Enumerable.Range(1, m.Domains.Count).Select(i => m.Domains.get_UID(i))); m.SelectAll(ELongBoolean.lbFalse); m.Domains.set_Selected(m.Domains.get_IndexOfUID(uid), ELongBoolean.lbTrue); foreach (int c in cuts) m.Lines.set_Selected(net.Id(c), ELongBoolean.lbTrue);
                int rc = m.Domains.CutSelected(); m.SelectAll(ELongBoolean.lbFalse); List<int> now = Enumerable.Range(1, m.Domains.Count).Select(i => m.Domains.get_UID(i)).Where(i => i == uid || !before.Contains(i)).ToList();
                if (now.Count != cuts.Count + 1) throw new InvalidOperationException("AxisVM did not cut the domain into " + (cuts.Count + 1) + " sheets (" + rc + ", " + now.Count + " found). Undo gives the model back."); joints += cuts.Count; all.AddRange(now); foreach (int i in now) ways[i] = u;
            }
            if (joints > 0) r.Notes.Add(joints + " sheet " + (joints == 1 ? "joint was" : "joints were") + " cut into the domains."); return all.Select(i => m.Domains.get_IndexOfUID(i)).ToList();
        }

        private static IEnumerable<int> MakeJoists(Net net, Sheet s, JoistRow row, Dictionary<int, double[]> ways, Done r)
        {
            double[] u; if (!ways.TryGetValue(s.Uid, out u)) u = row.AlongShorter ? s.V : s.U; double[] v = Cross(s.N, u); List<double> across = s.Corners.Select(c => Dot(Sub(c, s.O), v)).ToList(); double from = across.Min(), to = across.Max(), step = row.Spacing / 1000; List<double> at = new List<double>();
            for (int i = 0; from + i * step < to - 0.02; i++) at.Add(from + i * step); at.Add(to);
            // edges of the sheet that run along the joists always get one
            for (int i = 0; i < s.Corners.Count; i++) { double a = across[i], b = across[(i + 1) % across.Count]; if (Math.Abs(a - b) < Tol && !at.Any(x => Math.Abs(x - a) < Tol)) at.Add(a); }
            int material, section; Section(net.M, row, out material, out section); double arm = (row.H / 1000 + s.T) / 2 * (row.OtherSide ? 1 : -1); List<int> made = new List<int>();
            foreach (double x in at.OrderBy(x => x))
            {
                double[] p = Add(s.O, v, x);
                foreach (double[] t in Inside(s, p, u)) { int uid = Rib(net, s.N, Add(Add(p, u, t[0]), s.N, arm), Add(Add(p, u, t[1]), s.N, arm), material, section, row.ServiceClass); made.Add(uid); r.Made.Add(uid); if (row.Rim) Pinned(net, uid); }
            }
            return made;
        }

        internal static void Section(IAxisVMModel m, JoistRow row, out int material, out int section)
        {
            if (row.Joist != null) { JoistSectionFunction.Assigned a = JoistSectionFunction.Make(m, row.Joist, row.ServiceClass); material = a.Material; section = a.Section; return; }
            if (row.Material == null || !(row.Width > 0) || !(row.Depth > 0)) throw new ArgumentException("Give the width, the depth and the material of the joists.");
            material = m.Materials.IndexOf(row.Material.Name); if (material <= 0) material = m.Materials.AddFromCatalog(ENationalDesignCode.ndcEuroCode, row.Material.Name);
            if (material <= 0) { double E = row.Material.E * 1e3; material = m.Materials.AddTimber(ENationalDesignCode.ndcEuroCode, "Eurocode", "Timber", row.Material.Name, 0x7FB5D8, 0x305070, E, E / 30, E / 30, 0.2, 0.2, 0.2, 5e-6, 5e-6, 5e-6, row.Material.Rho); if (material > 0) m.Materials.Item[material].Gmean = row.Material.G * 1e3; }
            if (material <= 0) throw new InvalidOperationException("AxisVM could not add the material " + row.Material.Name + ".");
            string name = row.Width.ToString("0.#") + "x" + row.Depth.ToString("0.#"); section = m.CrossSections.IndexOf(name); if (section > 0 && (LineSection.IsEquivalent(m.CrossSections.Item[section]) || Math.Abs(m.CrossSections.Item[section].Hz * 1000 - row.Depth) > 0.1 || Math.Abs(m.CrossSections.Item[section].Hy * 1000 - row.Width) > 0.1)) { name += " joist"; section = m.CrossSections.IndexOf(name); }
            if (section <= 0) section = m.CrossSections.AddRectangular(name, row.Width / 1000, row.Depth / 1000, ECrossSectionProcess.cspOther); if (section <= 0) throw new InvalidOperationException("AxisVM could not add the section " + name + ".");
        }

        /// <summary>Nodes and straight lines of the model, read once: asking AxisVM for each of them again and again takes minutes in a large model.</summary>
        internal sealed class Net
        {
            public readonly IAxisVMModel M; private readonly List<double[]> at = new List<double[]> { null }; private readonly Dictionary<string, List<int>> grid = new Dictionary<string, List<int>>(); public readonly Dictionary<int, int[]> Lines = new Dictionary<int, int[]>();
            public Net(IAxisVMModel m)
            {
                M = m; LinkState.BeginCache(m);
                try { for (int i = 1, n = m.Nodes.Count; i <= n; i++) Keep(LinkState.NodeXyz(m, i)); int count = m.Lines.Count; Array uid; if (count == 0) return; if (m.Lines.BulkGetUIDs(Enumerable.Range(1, count).ToArray(), out uid) <= 0 || uid == null || uid.Length != count) throw new InvalidOperationException("AxisVM did not give the lines."); int[] uids = ModelTable.Copy<int>(uid); for (int l = 1; l <= count; l++) if (!LinkState.IsArc(m, l)) Lines[uids[l - 1]] = LinkState.LineNodes(m, l); }
                finally { LinkState.EndCache(); }
            }
            private static string Key(double[] p, int i, int j, int k) { return (Math.Floor(p[0] / 0.01) + i) + "," + (Math.Floor(p[1] / 0.01) + j) + "," + (Math.Floor(p[2] / 0.01) + k); }
            private void Keep(double[] p) { at.Add(p); List<int> b; string key = Key(p, 0, 0, 0); if (!grid.TryGetValue(key, out b)) grid[key] = b = new List<int>(); b.Add(at.Count - 1); }
            public double[] Xyz(int node) { return at[node]; }
            public int Node(double[] p)
            {
                for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) for (int k = -1; k <= 1; k++) { List<int> b; if (grid.TryGetValue(Key(p, i, j, k), out b)) foreach (int n in b) if (Gap(at[n], p) < Tol) return n; }
                int id = M.Nodes.Add(p[0], p[1], p[2]); if (id != at.Count) throw new InvalidOperationException("AxisVM could not add a node (" + id + ")."); Keep(p); return id;
            }
            public int Id(int uid) { return M.Lines.get_IndexOfUID(uid); }
            public int Uid(int a, int b) { foreach (KeyValuePair<int, int[]> l in Lines) if ((l.Value[0] == a && l.Value[1] == b) || (l.Value[0] == b && l.Value[1] == a)) return l.Key; return 0; }
            /// <summary>UID of the straight line between two nodes; made when there is none.</summary>
            public int Line(int a, int b)
            {
                int uid = Uid(a, b); if (uid > 0) return uid; RLineGeomData g = new RLineGeomData(); int id = M.Lines.Add(a, b, ELineGeomType.lgtStraightLine, ref g); if (id <= 0) throw new InvalidOperationException("AxisVM could not add a line (error " + id + ").");
                uid = M.Lines.get_UID(id); Lines[uid] = new[] { a, b }; return uid;
            }
            public double[][] Ends(int uid) { int[] n = Lines[uid]; return new[] { at[n[0]], at[n[1]] }; }
            /// <summary>A node at p; every line that runs through p is cut there.</summary>
            public int Cut(double[] p, IEnumerable<int> on)
            {
                int node = Node(p);
                foreach (int uid in on.ToList())
                {
                    int[] n; if (!Lines.TryGetValue(uid, out n) || n.Contains(node) || !OnSegment(p, at[n[0]], at[n[1]])) continue; int a, b;
                    if (M.Lines.Item[Id(uid)].SplitByNode(node, out a, out b) != 1) throw new InvalidOperationException("AxisVM could not cut line " + Id(uid) + " where a joist meets it.");
                    int ua = M.Lines.get_UID(a), ub = M.Lines.get_UID(b); Lines.Remove(uid); Lines[ua] = LinkState.LineNodes(M, a); Lines[ub] = LinkState.LineNodes(M, b);
                }
                return node;
            }
        }

        /// <summary>Turns a member so that its depth is square to the sheet. AxisVM alone would lay the rails of a wall on edge.</summary>
        internal static void Upright(IAxisVMModel m, int line, double[] normal)
        {
            RReference v = new RReference { ReferenceType = EReferenceType.rtVector, ReferenceData = new RRefData { Vector = new RRefVector { P1 = new RPoint3d(), P2 = new RPoint3d { x = normal[0], y = normal[1], z = normal[2] } } } };
            int id = m.References.IndexOf(ref v); if (id <= 0) id = m.References.Add(ref v); if (id <= 0) throw new InvalidOperationException("AxisVM could not set the direction of a member (error " + id + ")."); m.Lines.Item[line].Reference = id;
        }

        private static int Rib(Net net, double[] normal, double[] a, double[] b, int material, int section, int serviceClass)
        {
            int uid = net.Line(net.Node(a), net.Node(b)), l = net.Id(uid); IAxisVMModel m = net.M; RPoint3d e = new RPoint3d(); int rc = m.Lines.Item[l].DefineAsTimberRib(material, serviceClass, JoistSectionFunction.Kdef(serviceClass), section, section, ref e, ref e);
            if (rc <= 0) throw new InvalidOperationException("AxisVM could not make a joist (error " + rc + ")."); Upright(m, l, normal); return uid;
        }

        /// <summary>Joists stand between the rim: no moment goes through their ends.</summary>
        private static void Pinned(Net net, int uid)
        {
            IAxisVMLine l = net.M.Lines.Item[net.Id(uid)]; RReleases a = new RReleases(), b = new RReleases(); l.GetStartReleases(ref a); l.GetEndReleases(ref b); a.yy.ReleaseType = b.yy.ReleaseType = a.zz.ReleaseType = b.zz.ReleaseType = EReleaseType.rtHinged; l.SetStartReleases(ref a); l.SetEndReleases(ref b);
        }

        /// <summary>One run: cuts lines where needed, then links and hinges.</summary>
        private sealed class Work
        {
            public Net Net; public IAxisVMModel M; public Done R; public List<Sheet> Sheets; private readonly List<string> inPlane = new List<string>(), away = new List<string>(); private int loose, replaced, carriers;
            private int Id(int uid) { return M.Lines.get_IndexOfUID(uid); }
            private static bool Member(ELineType t) { return t == ELineType.ltBeam || t == ELineType.ltRib || t == ELineType.ltTruss; }

            /// <summary>UIDs of the outline of a sheet as it is now.</summary>
            private List<int> Outline(Sheet s) { return LinkState.ContourLines(M, M.Domains.get_IndexOfUID(s.Uid)).Select(l => M.Lines.get_UID(l)).ToList(); }

            /// <summary>Links a member at its real distance to every sheet it runs along.</summary>
            public void Member(int uid, double k, HashSet<int> below)
            {
                int line = Id(uid); if (line <= 0 || !Net.Lines.ContainsKey(uid) || !Member(M.Lines.Item[line].LineType)) return; double[][] e = Net.Ends(uid); double[] u = Unit(Sub(e[1], e[0])); double length = Gap(e[0], e[1]); bool any = false;
                foreach (Sheet s in Sheets)
                {
                    double d = Dot(Sub(e[0], s.O), s.N), d2 = Dot(Sub(e[1], s.O), s.N); if (Math.Abs(d - d2) > Tol || Math.Abs(d) > Reach) continue; double[] foot = Add(e[0], s.N, -d);
                    foreach (double[] t in Inside(s, foot, u))
                    {
                        double from = Math.Max(0, t[0]), to = Math.Min(length, t[1]); if (to - from < 0.05) continue; any = true; double[] a = Add(foot, u, from), b = Add(foot, u, to); bool edge = OnEdge(s, a, b);
                        if (Math.Abs(d) < Tol) { if (!edge) inPlane.Add(line.ToString()); continue; }
                        Join(s, a, b, Add(a, s.N, d), Add(b, s.N, d), edge, d, k, below);
                    }
                }
                if (!any) away.Add(line.ToString());
            }

            private bool OnEdge(Sheet s, double[] a, double[] b) { for (int i = 0; i < s.Corners.Count; i++) { double[] p = s.Corners[i], q = s.Corners[(i + 1) % s.Corners.Count]; if (OnSegment(a, p, q) && OnSegment(b, p, q)) return true; } return false; }

            private void Join(Sheet s, double[] a, double[] b, double[] ja, double[] jb, bool edge, double d, double k, HashSet<int> below)
            {
                int na = Net.Cut(a, Outline(s)), nb = Net.Cut(b, Outline(s)), ma = Net.Cut(ja, Along(ja, jb)), mb = Net.Cut(jb, Along(ja, jb));
                // on an edge that already has corners in between, link piece by piece
                List<int> stops = new List<int> { na }; if (edge) stops.AddRange(Between(s, a, b)); stops.Add(nb); double[] arm = Sub(ja, a);
                for (int i = 0; i + 1 < stops.Count; i++)
                {
                    int p = stops[i], q = stops[i + 1], jp = i == 0 ? ma : Net.Cut(Add(Net.Xyz(p), arm, 1), Along(ja, jb)), jq = i + 2 == stops.Count ? mb : Net.Cut(Add(Net.Xyz(q), arm, 1), Along(ja, jb));
                    int slaveUid = Net.Uid(jp, jq); if (slaveUid == 0) { R.Notes.Add("A member is cut into pieces between nodes " + jp + " and " + jq + "; it was not linked there."); continue; }
                    int mu = Net.Line(p, q), l1 = Net.Line(p, jp), l2 = Net.Line(q, jq), master = Id(mu), slave = Id(slaveUid); if (Linked(master, slave, edge ? Rigid : k)) { if (!edge) R.Links++; if (edge) { Carrier(master, slave); below.Add(mu); } continue; }
                    // on an edge the hinge of the sheet holds the slip (two sheets can meet there, each with its own row), so the link is rigid
                    double slip = edge ? Rigid : k; RLLLinkElementRec rec = new RLLLinkElementRec { MasterLine = master, SlaveLine = slave, MasterStartLink = Id(l1), MasterEndLink = Id(l2), PositionType = EBeamRibDistributionType.brdtLength, Position = Math.Min(s.T / 2, Math.Abs(d) / 2), Stiffnesses = new RStiffnesses { x = slip, y = slip, z = Rigid, xx = Rigid, yy = Rigid, zz = Rigid } };
                    int id = M.LinkElements.AddLL(ref rec); if (id <= 0) { R.Notes.Add("AxisVM refused the link of member " + slave + " (error " + id + ")."); continue; }
                    if (edge) { Carrier(master, slave); below.Add(mu); } else R.Links++;
                }
            }

            /// <summary>
            /// A 5 x 5 mm rib on the edge line of the sheet. Measured (checks, part "edges"): without a member there the link takes hold of the sheet itself,
            /// past the edge hinge, and most of the slip is lost; with it, joist and sheets agree with the gamma method within 1 %.
            /// </summary>
            private void Carrier(int edgeLine, int member)
            {
                if (Member(M.Lines.Item[edgeLine].LineType)) return; RLineAttr a;
                if (!LinkState.TryLineAttr(M, member, out a)) throw new InvalidOperationException("AxisVM did not give the material of line " + member + ".");
                const string name = "Fastener line 5x5"; int section = M.CrossSections.IndexOf(name); if (section <= 0) section = M.CrossSections.AddRectangular(name, 0.005, 0.005, ECrossSectionProcess.cspOther); if (section <= 0) throw new InvalidOperationException("AxisVM could not add the section " + name + ".");
                RPoint3d e = new RPoint3d(); int rc = M.Materials.Item[a.MaterialIndex].MaterialType == EMaterialType.mtTimber ? M.Lines.Item[edgeLine].DefineAsTimberRib(a.MaterialIndex, Math.Max(1, a.ServiceClass), a.kdef, section, section, ref e, ref e) : M.Lines.Item[edgeLine].DefineAsRib(a.MaterialIndex, section, section, ref e, ref e);
                if (rc <= 0) throw new InvalidOperationException("AxisVM could not make the thin rib on line " + edgeLine + " (error " + rc + ")."); carriers++;
            }

            /// <summary>Lines in the direction a-b that touch the stretch between them.</summary>
            private List<int> Along(double[] a, double[] b)
            {
                double[] u = Unit(Sub(b, a)); return Net.Lines.Keys.Where(l => { double[][] e = Net.Ends(l); return Len(Cross(Unit(Sub(e[1], e[0])), u)) < 1e-4 && (OnSegment(a, e[0], e[1]) || OnSegment(b, e[0], e[1]) || (OnSegment(e[0], a, b) && OnSegment(e[1], a, b))); }).ToList();
            }
            private List<int> Between(Sheet s, double[] a, double[] b)
            {
                return Outline(s).SelectMany(l => Net.Lines[l]).Distinct().Where(n => { double[] p = Net.Xyz(n); return Gap(p, a) > Tol && Gap(p, b) > Tol && OnSegment(p, a, b); }).OrderBy(n => Gap(Net.Xyz(n), a)).ToList();
            }
            /// <summary>A link that is there already gets the new stiffness.</summary>
            private bool Linked(int master, int slave, double slip)
            {
                for (int i = 1, iEnd = M.LinkElements.Count; i <= iEnd; i++) { if (M.LinkElements.LinkElementType[i] != ELinkElementType.letLL) continue; RLinkElementRec x = new RLinkElementRec(); if (M.LinkElements.GetRec(i, ref x) > 0 && x.LLLinkElementRec.MasterLine == master && x.LLLinkElementRec.SlaveLine == slave) { x.LLLinkElementRec.Stiffnesses.x = x.LLLinkElementRec.Stiffnesses.y = slip; if (M.LinkElements.SetRec(i, ref x) <= 0) throw new InvalidOperationException("AxisVM refused the new stiffness of the link of member " + slave + "."); return true; } } return false;
            }

            /// <summary>Members along the edges that have none yet (plates of a wall, rim of a floor), from joist end to joist end.</summary>
            public void Rim(Sheet s, JoistRow row, HashSet<int> below)
            {
                int material, section; Section(M, row, out material, out section); double arm = (row.H / 1000 + s.T) / 2 * (row.OtherSide ? 1 : -1);
                foreach (int uid in Outline(s))
                {
                    if (below.Contains(uid)) continue; double[][] e = Net.Ends(uid); double[] a = Add(e[0], s.N, arm), b = Add(e[1], s.N, arm); R.Made.Add(Rib(Net, s.N, a, b, material, section, row.ServiceClass)); Join(s, e[0], e[1], a, b, true, arm, 0, below);
                }
            }

            public void Edges(Sheet s, double k, HashSet<int> below)
            {
                int domain = M.Domains.get_IndexOfUID(s.Uid);
                HashSet<int> shared = new HashSet<int>(); for (int i = 1, iEnd = M.Domains.Count; i <= iEnd; i++) if (i != domain) shared.UnionWith(LinkState.ContourLines(M, i));
                foreach (int l in LinkState.ContourLines(M, domain))
                {
                    bool other = shared.Contains(l);
                    if (!other && !Member(M.Lines.Item[l].LineType) && !below.Contains(M.Lines.get_UID(l))) { loose++; continue; }
                    for (int i = M.EdgeConnections.Count; i >= 1; i--) { REdgeConnectionRec old = new REdgeConnectionRec(); if (M.EdgeConnections.GetRec(i, ref old) > 0 && old.LineId == l && old.DomainId == domain && M.EdgeConnections.Delete(i) > 0) replaced++; }
                    REdgeConnectionRec h = new REdgeConnectionRec { LineId = l, DomainId = domain, Stiffnesses = new RStiffnesses { x = k, y = k, z = Rigid, xx = 0, yy = Rigid, zz = Rigid } }; int id = M.EdgeConnections.Add(ref h);
                    if (id > 0) R.Hinges++; else R.Notes.Add("AxisVM refused the hinge at line " + l + " of domain " + domain + " (error " + id + ").");
                }
            }

            public void Report()
            {
                if (replaced > 0) R.Notes.Add(replaced + " older edge " + (replaced == 1 ? "hinge was" : "hinges were") + " replaced.");
                if (carriers > 0) R.Notes.Add("Edges with a member below them have a thin rib, \"Fastener line 5x5\", on the edge of the sheet. It carries the hinge and has no strength of its own: keep it, and leave it out of the design.");
                if (loose > 0) R.Notes.Add(loose + " edge " + (loose == 1 ? "piece has" : "pieces have") + " no member and no other sheet, so there is nothing to connect there.");
                if (inPlane.Count > 0) R.Notes.Add("These members lie in the middle of a sheet's own surface, inside it: " + string.Join(", ", inPlane.Distinct().Take(12)) + ". They share the nodes of the sheet and cannot slip. Move them to their real place, half a sheet and half a joist away, or let this tool make them.");
                if (away.Count > 0) R.Notes.Add("No selected sheet lies on these members: " + string.Join(", ", away.Distinct().Take(12)) + ".");
                if (R.Made.Count > 0) R.Notes.Add("Supports that hold the edges of the sheet still hold the sheet, not the new members. Check that the members have the supports they have in reality.");
                R.Notes.Add("Mesh the sheets again before the analysis.");
            }
        }
    }
}
