using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Media.Media3D;
using AxisVM;
using AxisVM_plugin.Core;
using AxisVM_plugin.UI;
using Nextra.Ui;

namespace AxisVM_plugin.Functions
{
    /// <summary>One vibration result of the model.</summary>
    internal sealed class ModeSet
    {
        public string Name = ""; public int Case; /// <summary>Hz; per mode and node: how far it moves up; kg for that scale.</summary>
        public double[] F = new double[0], Mass = new double[0]; public double[][] Z = new double[0][]; public double TotalMass; /// <summary>All modes up to 25 Hz are here; higher ones do not count.</summary>
        public bool Complete;
        /// <summary>Load case, kind and percent as they were for this calculation; null: not known, or one load case.</summary>
        public List<string[]> Weighed; /// <summary>The own weight of the elements was added by the analysis.</summary>
        public bool Own;
    }

    /// <summary>A floor: the points of the model at one height, or the chosen ones. Part: which points hang together, so that one beam or bay does not take the frequency of another.</summary>
    internal sealed class FloorLevel
    {
        public string Name = ""; /// <summary>Every storey together.</summary>
        public bool All; public double Height, Span; public List<int> Points = new List<int>(); public int[] Part = new int[0];
        public override string ToString() { return All ? "All floors, " + Points.Count + " points" : (Name.Length > 0 ? Name + ", " : "") + "z = " + Height.ToString("0.00") + " m, " + Points.Count + " points"; }
    }

    /// <summary>The response of a floor. Per point: velocity and acceleration, lowest frequency of its part, level (0 = I ... 7 = VIII, 8 = none, -1: no mode moves its part).</summary>
    internal sealed class FloorRating
    {
        public readonly List<FloorMode> Modes = new List<FloorMode>(); public readonly List<int> Numbers = new List<int>(); public WalkResult[] At; public int[] Level; public double[] F1; public double Lowest = double.NaN, Needs; public int Still;
        /// <summary>The modes that move the part of the floor that a point is in: places in Modes.</summary>
        public List<int> Near(FloorLevel level, int here, double total)
        {
            int n = At.Length, part = level.Part.Length == n ? level.Part[here] : 0; int[] mates = Enumerable.Range(0, n).Where(i => level.Part.Length != n || level.Part[i] == part).ToArray(); return Enumerable.Range(0, Modes.Count).Where(k => { double top = mates.Max(i => Math.Abs(Modes[k].Shape[i])); return top * top / Modes[k].Mass * total >= 0.1; }).ToList();
        }
        /// <summary>The point with the worst level, and of those the one with the largest velocity.</summary>
        public int Worst { get { return Enumerable.Range(0, At.Length).OrderByDescending(i => Level[i]).ThenByDescending(i => At[i].V).First(); } }
    }

    /// <summary>What the window needs of the model. Points count from 0 (node id - 1).</summary>
    internal class FloorModel
    {
        public string Path = ""; public readonly List<Point3D> Points = new List<Point3D>(); public readonly List<int[]> Faces = new List<int[]>(), Lines = new List<int[]>(); public readonly List<FloorLevel> Levels = new List<FloorLevel>(); public readonly List<string> Notes = new List<string>();
        /// <summary>Loads to make masses of: name and AxisVM's index (combinations count on after the cases).</summary>
        public readonly List<KeyValuePair<string, int>> Masses = new List<KeyValuePair<string, int>>(); public readonly List<ModeSet> Sets = new List<ModeSet>();
        /// <summary>The load cases with the share of each that counts as mass. The Timber SLS window shows and keeps the same shares.</summary>
        public List<SlsLoadCase> Shares = new List<SlsLoadCase>();
        /// <summary>Makes one load of the shares, for Calculate, and keeps them for this model: the load case itself, or the combination "Nextra floor mass".</summary>
        public Func<int> Weigh; internal int WeighedLoad = -1; internal List<string[]> Weighed;
        /// <summary>Runs the vibration analysis in AxisVM; null: not possible here.</summary>
        public Func<int, int, bool, ModeSet> Calculate;
        /// <summary>What is wrong with the own weight in the masses of a result: missing or twice; "" when it is there once. null: not known here.</summary>
        public Func<ModeSet, string> OwnWeight;
        /// <summary>Deflection in mm of points (from 0) under 1 kN on each alone, without creep, by one more vibration analysis of the whole model; null: not possible here.</summary>
        public Func<IList<int>, double[]> Push;

        /// <summary>The points that give way most, one in the middle of every beam or bay, softest first: places in the list of points. By the modes, φ² / (M ω²).</summary>
        public List<int> Spots(FloorLevel level, IList<FloorMode> modes, int most)
        {
            double[] s = Enumerable.Range(0, level.Points.Count).Select(i => modes.Sum(m => m.Shape[i] * m.Shape[i] / m.Mass / m.F / m.F)).ToArray(); Dictionary<int, int> place = Enumerable.Range(0, s.Length).ToDictionary(i => level.Points[i], i => i); bool[] beaten = new bool[s.Length];
            foreach (int[] e in Lines.Concat(Faces)) { int[] on = e.Where(place.ContainsKey).Select(p => place[p]).ToArray(); foreach (int a in on) foreach (int b in on) if (s[b] > s[a] * (1 + 1e-6) || b < a && s[b] > s[a] * (1 - 1e-6)) beaten[a] = true; }
            return Enumerable.Range(0, s.Length).Where(i => !beaten[i] && s[i] > 1e-6 * s.Max()).OrderByDescending(i => s[i]).Take(most).ToList();
        }

        /// <summary>Rates every point of a floor with the modes that move its part. A mode counts unless its share there is negligible: a modal mass of ten times all mass.</summary>
        public FloorRating Rate(ModeSet s, FloorLevel level, WalkInput w, bool homes)
        {
            int n = level.Points.Count; FloorRating r = new FloorRating { At = new WalkResult[n], Level = Enumerable.Repeat(-1, n).ToArray(), F1 = Enumerable.Repeat(double.NaN, n).ToArray() }; HashSet<int> used = new HashSet<int>();
            foreach (IGrouping<int, int> part in Enumerable.Range(0, n).GroupBy(i => level.Part.Length == n ? level.Part[i] : 0))
            {
                int[] own = part.ToArray(); List<int> count = Enumerable.Range(0, s.F.Length).Where(k => { double here = own.Max(i => Math.Abs(s.Z[k][level.Points[i]])); return s.Mass[k] > 0 && here * here / s.Mass[k] * s.TotalMass >= 0.1; }).ToList(); if (count.Count == 0) { r.Still++; continue; } used.UnionWith(count);
                List<FloorMode> modes = count.Select(k => new FloorMode { F = s.F[k], Mass = s.Mass[k], Shape = own.Select(i => s.Z[k][level.Points[i]]).ToArray() }).ToList(); double f1 = modes.Min(m => m.F), needs = Math.Min(2 * f1, 25); if (f1 < Math.Max(8, 4 * w.Fw)) needs = Math.Max(needs, 15); if (w.Simple) needs = FloorWalk.Top; r.Needs = Math.Max(r.Needs, needs); if (!(r.Lowest <= f1)) r.Lowest = f1;
                for (int i = 0; i < own.Length; i++) { WalkResult x = r.At[own[i]] = FloorModes.At(modes, i, w); r.F1[own[i]] = f1; r.Level[own[i]] = FloorModes.Level(f1, x.V, x.A, w.Fw, homes); }
            }
            foreach (int k in used.OrderBy(k => k)) { r.Numbers.Add(k + 1); r.Modes.Add(new FloorMode { F = s.F[k], Mass = s.Mass[k], Shape = level.Points.Select(p => s.Z[k][p]).ToArray() }); } return r;
        }

        /// <summary>Calculates modes until there are enough for this floor: in a building the other storeys take many of them. Stops at 200, or when AxisVM finds no more.</summary>
        public ModeSet Enough(int load, int count, bool own, FloorLevel level, WalkInput w)
        {
            ModeSet s = Calculate(load, count, own); while (count < 200)
            {
                FloorRating r = Rate(s, level, w, false); int had = s.F.Length; if (r.Modes.Count > 0 && r.Still == 0 && s.F.Last() >= r.Needs || s.Complete || had < count) break;
                count = Math.Min(200, count * 2); ModeSet more = Calculate(load, count, own); if (more.F.Length <= had) break; s = more;
            }
            if (load == WeighedLoad) s.Weighed = Weighed;
            return s;
        }

        /// <summary>What carries a floor from below: supports, columns (both points the same) and walls, as lines.</summary>
        public readonly List<Point3D[]> Held = new List<Point3D[]>();

        /// <summary>The largest span of a floor: of its beams the length between supports along one straight line, of its surfaces the widest gap between supports.
        /// A beam that rests on another beam counts as going on, so the span is rather too long than too short; too long is on the safe side.</summary>
        internal double SpanOf(List<int> points)
        {
            HashSet<int> on = new HashSet<int>(points); double z = points.Average(p => Points[p].Z), best = 0; List<Point3D[]> held = Held.Where(h => h.Any(p => Math.Abs(p.Z - z) < 0.06)).ToList();
            // beams: walk along the line until a support or the end
            List<int[]> beams = Lines.Where(l => on.Contains(l[0]) && on.Contains(l[1])).ToList(); ILookup<int, int> at = beams.SelectMany((l, i) => l.Select(p => new { p, i })).ToLookup(x => x.p, x => x.i); Dictionary<int, bool> rests = beams.SelectMany(l => l).Distinct().ToDictionary(p => p, p => held.Any(h => (Near(Points[p], h) - Points[p]).Length < 0.02)); bool[] done = new bool[beams.Count];
            for (int i = 0; i < beams.Count; i++) if (!done[i])
            {
                done[i] = true; double sum = (Points[beams[i][1]] - Points[beams[i][0]]).Length; for (int side = 0; side < 2; side++)
                {
                    int here = beams[i][side], back = beams[i][1 - side]; while (!rests[here])
                    {
                        Vector3D way = Points[here] - Points[back]; way.Normalize(); int next = -1; foreach (int k in at[here]) if (!done[k]) { int far = beams[k][0] == here ? beams[k][1] : beams[k][0]; Vector3D go = Points[far] - Points[here]; go.Normalize(); if (Vector3D.DotProduct(way, go) > 0.999) { next = k; break; } }
                        if (next < 0) break; done[next] = true; back = here; here = beams[next][0] == here ? beams[next][1] : beams[next][0]; sum += (Points[here] - Points[back]).Length;
                    }
                }
                best = Math.Max(best, sum);
            }
            // surfaces: from the point farthest from all supports to the nearest one, and on to the other side
            foreach (int[] l in Lines) if (Math.Abs(Points[l[0]].Z - z) < 0.06 && Math.Abs(Points[l[1]].Z - z) < 0.06) held.Add(new[] { Points[l[0]], Points[l[1]] });   // beams carry a slab too; their own span is counted above
            List<int> sheet = Faces.Where(e => e.All(on.Contains)).SelectMany(e => e).Distinct().ToList(); if (sheet.Count > 0 && held.Count > 0)
            {
                double most = -1; Point3D mid = new Point3D(), foot = mid; foreach (int p in sheet) { double d = double.MaxValue; Point3D to = mid; foreach (Point3D[] h in held) { Point3D q = Near(Points[p], h); double x = (q - Points[p]).Length; if (x < d) { d = x; to = q; } } if (d > most) { most = d; mid = Points[p]; foot = to; } }
                if (most > 0.01) { Vector3D way = mid - foot; way.Normalize(); double other = double.MaxValue; foreach (Point3D[] h in held) { double x = Hit(mid, way, h); if (x > 0) other = Math.Min(other, x); } best = Math.Max(best, most + (other < double.MaxValue ? other : most)); }
            }
            if (best > 0) return best; double wide = points.Max(p => Points[p].X) - points.Min(p => Points[p].X), deep = points.Max(p => Points[p].Y) - points.Min(p => Points[p].Y); return Math.Max(wide, deep);
        }
        private static Point3D Near(Point3D p, Point3D[] line) { Vector3D d = line[1] - line[0]; double n = d.LengthSquared; return n < 1e-9 ? line[0] : line[0] + d * Math.Max(0, Math.Min(1, Vector3D.DotProduct(p - line[0], d) / n)); }
        /// <summary>Distance in plan from a point along a direction to a line; 0: it misses.</summary>
        private static double Hit(Point3D p, Vector3D way, Point3D[] line) { Vector3D d = line[1] - line[0], a = line[0] - p; double c = way.X * d.Y - way.Y * d.X; if (Math.Abs(c) < 1e-9) return 0; double t = (a.X * d.Y - a.Y * d.X) / c, s = (a.X * way.Y - a.Y * way.X) / c; return s > -1e-6 && s < 1 + 1e-6 && t > 0 ? t : 0; }

        /// <summary>Makes a floor of points and tells which of them hang together through level beams and surfaces.</summary>
        internal FloorLevel Floor(string name, List<int> points)
        {
            FloorLevel l = new FloorLevel { Name = name, Height = points.Average(p => Points[p].Z), Points = points }; l.Span = SpanOf(points);
            Dictionary<int, int> up = points.ToDictionary(p => p, p => p); Func<int, int> root = p => { while (up[p] != p) p = up[p] = up[up[p]]; return p; }; foreach (int[] e in Lines.Concat(Faces)) { int[] on = e.Where(up.ContainsKey).ToArray(); for (int i = 1; i < on.Length; i++) up[root(on[i])] = root(on[0]); }
            l.Part = points.Select(root).ToArray(); return l;
        }
    }

    internal static class FloorVibrationFunction
    {
        private const string Title = "Floor vibration"; private const EAnalysisType First = EAnalysisType.atLinearVibration;

        public static int Execute(IAxisVMApplication app)
        {
            Bitmap icon = ModelScene.Icon("FloorVibration");
            try
            {
                IAxisVMModel m = app.Models.Item[1]; if (m == null) return -1; FloorModel f = Read(m, Chosen(m.Lines.GetSelectedItemIds), Chosen(m.Domains.GetSelectedItemIds)); if (f.Levels.Count == 0) { Kit.Say(null, icon, Title, "There is no floor", "The model has no domains, beams or ribs that lie level.", Tone.Info); return 1; }
                using (FloorVibrationForm w = new FloorVibrationForm(f)) w.ShowDialog(); return 1;
            }
            catch (Exception ex) { Kit.Say(null, icon, Title, "Floor vibration stopped", ex.Message, Tone.Bad); return 0; }
        }

        private delegate int Ask(out Array ids);
        private static List<int> Chosen(Ask ask) { Array ids; ask(out ids); return ids == null ? new List<int>() : ids.Cast<object>().Select(Convert.ToInt32).ToList(); }

        /// <summary>The floors of the model. Lines and domains: rate only these; they come first in the list. The modes are always those of the whole model.</summary>
        internal static FloorModel Read(IAxisVMModel m, List<int> lines = null, List<int> domains = null)
        {
            HashSet<int> only = new HashSet<int>(), pick = new HashSet<int>(lines ?? new List<int>()), sheets = new HashSet<int>(domains ?? new List<int>());
            FloorModel f = new FloorModel(); for (int i = 1; i <= m.Nodes.Count; i++) f.Points.Add(ModelScene.Node(m, i)); int[][] ends = new int[m.Lines.Count + 1][]; HashSet<int> flat = new HashSet<int>();
            for (int i = 1; i < ends.Length; i++) try { IAxisVMLine l = m.Lines.Item[i]; ends[i] = new[] { l.StartNode - 1, l.EndNode - 1 }; ELineType t = l.LineType; if (t != ELineType.ltBeam && t != ELineType.ltRib) continue; f.Lines.Add(ends[i]); if (pick.Contains(i)) only.UnionWith(ends[i]); if (Math.Abs(f.Points[ends[i][0]].Z - f.Points[ends[i][1]].Z) < 0.02) flat.UnionWith(ends[i]); } catch { }
            if (m.Surfaces.Count > 0)
            {
                Array ids = Array.CreateInstance(typeof(int), new[] { m.Surfaces.Count }, new[] { 1 }), all; for (int i = 1; i <= m.Surfaces.Count; i++) ids.SetValue(i, i);
                if (m.Surfaces.BulkGetSurfaces(ids, out all) > 0 && all != null) foreach (object o in all)
                {
                    RSurface s = (RSurface)o; List<int[]> e = new[] { s.LineIndex1, s.LineIndex2, s.LineIndex3, s.LineIndex4 }.Where(l => l > 0 && l < ends.Length && ends[l] != null).Select(l => ends[l]).ToList(); if (e.Count < 3) continue;
                    int at = e[1].Contains(e[0][1]) ? e[0][0] : e[0][1]; List<int> corners = new List<int> { at }; foreach (int[] x in e.Take(e.Count - 1)) { at = x[0] == at ? x[1] : x[0]; corners.Add(at); }
                    if (sheets.Contains(s.DomainIndex)) only.UnionWith(corners); f.Faces.Add(corners.ToArray()); if (corners.Max(c => f.Points[c].Z) - corners.Min(c => f.Points[c].Z) < 0.02) flat.UnionWith(corners);
                }
            }
            // what carries the floors: supports that hold up, columns and walls that go down
            HashSet<int> firm = new HashSet<int>(f.Faces.SelectMany(w => w)); for (int i = 1; i <= m.NodalSupports.Count; i++) try { IAxisVMNodalSupport s = m.NodalSupports.Item[i]; RStiffnesses k = new RStiffnesses(); if (s.GetStiffnesses(ref k) > 0 && k.z > 0) { f.Held.Add(new[] { f.Points[s.NodeId - 1], f.Points[s.NodeId - 1] }); firm.Add(s.NodeId - 1); } } catch { }
            for (int i = 1; i <= m.LineSupports.Count; i++) try { RStiffnesses k = new RStiffnesses(); if (m.LineSupports.Item[i].GetStiffnesses(ref k) > 0 && k.z > 0) { int[] e = ends[m.LineSupports.get_LineId(i)]; f.Held.Add(new[] { f.Points[e[0]], f.Points[e[1]] }); firm.UnionWith(e); } } catch { }
            // a column counts when its foot stands on something firm; a post of a truss does not
            foreach (int[] l in f.Lines.Select(l => f.Points[l[0]].Z < f.Points[l[1]].Z ? l : new[] { l[1], l[0] }).OrderBy(l => f.Points[l[0]].Z)) { Point3D low = f.Points[l[0]], top = f.Points[l[1]]; if (top.Z - low.Z > 0.8 * (top - low).Length && firm.Contains(l[0])) { firm.Add(l[1]); f.Held.Add(new[] { top, top }); } }
            foreach (int[] w in f.Faces) { double top = w.Max(c => f.Points[c].Z), low = w.Min(c => f.Points[c].Z); if (top - low < 0.02) continue; int[] up = w.Where(c => top - f.Points[c].Z < 0.02).ToArray(); if (up.Length == 2) f.Held.Add(new[] { f.Points[up[0]], f.Points[up[1]] }); }
            foreach (IGrouping<double, int> g in flat.GroupBy(p => Math.Round(f.Points[p].Z, 1)).OrderByDescending(g => g.Count()))
            {
                List<int> all = g.OrderBy(p => p).ToList(), some = all.Where(only.Contains).ToList(); if (some.Count > 1) f.Levels.Insert(0, f.Floor("Selected", some)); if (all.Count > 2 && some.Count < all.Count) f.Levels.Add(f.Floor("", all));
            }
            // all storeys at once: each keeps its own parts, because columns do not make two floors one
            List<FloorLevel> each = f.Levels.Where(l => l.Name.Length == 0).ToList(); if (each.Count > 1) f.Levels.Add(new FloorLevel { All = true, Height = each.Max(l => l.Height), Span = each.Max(l => l.Span), Points = each.SelectMany(l => l.Points).ToList(), Part = each.SelectMany(l => l.Part).ToArray() });
            // a level beam that nothing continues in its line is one piece: AxisVM then has no point between its ends
            Dictionary<int, List<int[]>> meet = f.Lines.SelectMany(l => l.Select(p => new { p, l })).GroupBy(x => x.p).ToDictionary(g => g.Key, g => g.Select(x => x.l).ToList()); Func<int, int, Vector3D> way = (p, q) => { Vector3D v = f.Points[q] - f.Points[p]; v.Normalize(); return v; };
            Func<int[], int, bool> goesOn = (l, i) => meet[l[i]].Any(o => o != l && Vector3D.DotProduct(way(l[i], l[1 - i]), way(l[i], o[0] == l[i] ? o[1] : o[0])) < -0.999);
            int single = f.Lines.Count(l => Math.Abs(f.Points[l[0]].Z - f.Points[l[1]].Z) < 0.02 && !goesOn(l, 0) && !goesOn(l, 1)); if (single > 0) f.Notes.Add(Kit.Count(single, "level beam has", "level beams have") + " points at the ends only, so nothing is known of the middle of the span. Divide them, or mesh them with 4 pieces or more, and calculate the modes again.");
            int cases = m.LoadCases.Count; for (int i = 1; i <= cases; i++) f.Masses.Add(new KeyValuePair<string, int>("Load case " + m.LoadCases.get_Name(i), i)); for (int i = 1; i <= m.LoadCombinations.Count; i++) f.Masses.Add(new KeyValuePair<string, int>("Combination " + m.LoadCombinations.get_Name(i), cases + i));
            TimberSlsBackend b = new TimberSlsBackend(null, m); f.Path = b.ModelPath; TimberSlsSettings st = b.LoadSettings(); List<ModelLoadCase> loads = b.ReadLoadCases(); f.Shares = TimberSlsBackend.EffectiveCases(loads, st).Values.OrderBy(c => c.Id).ToList(); f.Weigh = delegate { int load = Weigh(m, f.Shares); f.WeighedLoad = load; f.Weighed = f.Shares.Select(c => new[] { c.Name, MassShare.Kind(c), (double.IsNaN(c.Mass) ? 0 : c.Mass).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " %" }).ToList(); TimberSlsSettings now = b.LoadSettings(); now.TakeShares(f.Shares); b.SaveSettings(now); return load; };
            int have = 0; try { have = m.Results.get_ResultCaseCount(First); } catch { } for (int i = 1; i <= have; i++) try { ModeSet s = Modes(m, i, f.Points.Count); if (s != null) f.Sets.Add(s); } catch (InvalidOperationException ex) { f.Notes.Add(ex.Message); }
            f.Calculate = (load, count, own) => Solve(m, load, count, own, f.Points.Count); f.Push = p => Press(m, p, f); HashSet<int> heavy = null; f.OwnWeight = s => { if (heavy == null) heavy = Heavy(m); return Weight(s.Own, Cases(m, s.Case).Any(heavy.Contains)); }; return f;
        }
        internal static string Weight(bool added, bool loaded)
        {
            return added && loaded ? "The own weight counts twice: it is in the loads, and the analysis added it. Take away \"own weight\" and calculate again."
                : !added && !loaded ? "No self weight load is in these masses. That is right only when the weight of the floor is typed into one of the loads. Else add the own weight and calculate again." : "";
        }
        /// <summary>The load cases that hold a self weight load of AxisVM.</summary>
        private static HashSet<int> Heavy(IAxisVMModel m)
        {
            HashSet<int> r = new HashSet<int>(); for (int i = 1; i <= m.LoadCases.Count; i++) if (m.LoadCases.get_LoadCaseType(i) == ELoadCaseType.lctSelfWeight) r.Add(i);
            ELoadType[] own = { ELoadType.ltBeamSelfWeight, ELoadType.ltRibSelfWeight, ELoadType.ltTrussSelfWeight, ELoadType.ltDomainSelfWeight, ELoadType.ltSurfaceSelfWeight }; int n = m.Loads.Count; for (int i = 1; i <= n && r.Count < m.LoadCases.Count; i++) if (own.Contains(m.Loads.get_LoadType(i))) r.Add(m.Loads.get_LoadCaseId(i)); return r;
        }
        /// <summary>The load cases that count in a load case or combination of a vibration result.</summary>
        private static IEnumerable<int> Cases(IAxisVMModel m, int load)
        {
            if (load <= m.LoadCases.Count) return new[] { load }; Array f, c; if (m.LoadCombinations.GetCombination(load - m.LoadCases.Count, out f, out c) <= 0 || f == null || c == null) return new int[0];
            return f.Cast<object>().Zip(c.Cast<object>(), (x, y) => new { F = Convert.ToDouble(x), Id = Convert.ToInt32(y) }).Where(x => x.F != 0).Select(x => x.Id).ToList();
        }

        internal const string MassName = "Nextra floor mass";

        /// <summary>The ticked shares as one load of AxisVM. One case in full is used as it is; else a combination of its own, made or changed.</summary>
        private static int Weigh(IAxisVMModel m, List<SlsLoadCase> shares)
        {
            List<SlsLoadCase> on = shares.Where(c => c.Mass > 0).ToList(); if (on.Count == 0) throw new InvalidOperationException("Tick at least one load case: without mass nothing vibrates."); if (on.Count == 1 && on[0].Mass == 100) return on[0].Id;
            Array factor = Array.CreateInstance(typeof(double), new[] { on.Count }, new[] { 1 }), id = Array.CreateInstance(typeof(int), new[] { on.Count }, new[] { 1 }); for (int i = 0; i < on.Count; i++) { factor.SetValue(on[i].Mass / 100, i + 1); id.SetValue(on[i].Id, i + 1); }
            for (int i = 1; i <= m.LoadCombinations.Count; i++) if (m.LoadCombinations.get_Name(i) == MassName) { int rc = m.LoadCombinations.SetCombination(i, factor, id); if (rc <= 0) throw new InvalidOperationException("AxisVM did not change the combination \"" + MassName + "\" (code " + rc + ")."); return m.LoadCases.Count + i; }
            int made = m.LoadCombinations.Add(MassName, ECombinationType.ctOther, factor, id); if (made <= 0) throw new InvalidOperationException("AxisVM did not take the combination \"" + MassName + "\" (code " + made + "). Close its open tables and try again."); return m.LoadCases.Count + made;
        }

        /// <summary>
        /// Deflection of each point under 1 kN there, mm. Not by a static analysis: AxisVM divides the stiffness of timber members by 1 + k_def in it (measured: 1.8 times too much), and a footstep does not wait for creep.
        /// Instead a load case with 1 kN at every point becomes the only mass of a vibration analysis, which has no creep. n masses have n modes, and with all of them φ² / (M ω²) adds up to the exact flexibility of each point.
        /// AxisVM 2027 finds one mode less than there are masses that can move, so a few neighbours get 1 N: their own modes are far above and carry nothing.
        /// All modes of a point are there when its parts of the modal masses, m φ² / M, add up to 1.
        /// </summary>
        private static double[] Press(IAxisVMModel m, IList<int> at, FloorModel f)
        {
            int points = f.Points.Count; List<int> beside = at.Select(p => f.Lines.Concat(f.Faces).Where(e => e.Contains(p)).SelectMany(e => e).Where(q => !at.Contains(q)).DefaultIfEmpty(-1).First()).Where(q => q >= 0).Distinct().Take(6).ToList();
            string name; int number = 0; HashSet<string> had = new HashSet<string>(); for (int i = 1; i <= m.LoadCases.Count; i++) had.Add(m.LoadCases.get_Name(i)); do name = "Nextra 1 kN " + ++number; while (had.Contains(name));
            int load = m.LoadCases.Add(name, ELoadCaseType.lctStandard); if (load <= 0) throw new InvalidOperationException("AxisVM did not take a load case for the 1 kN (code " + load + "). Close its open tables and windows and try again."); ModeSet s = null; string file = m.FileName ?? ""; Func<DateTime> written = () => { try { return System.IO.File.Exists(file) ? System.IO.File.GetLastWriteTimeUtc(file) : DateTime.MinValue; } catch { return DateTime.MinValue; } }; DateTime before = written();
            try
            {
                foreach (int p in at) { RLoadNodalForce one = new RLoadNodalForce { LoadCaseId = load, NodeId = p + 1, Fz = -1 }; int rc = m.Loads.AddNodalForce(ref one); if (rc <= 0) throw new InvalidOperationException("AxisVM did not take the load of 1 kN (code " + rc + ")."); }
                foreach (int p in beside) { RLoadNodalForce bit = new RLoadNodalForce { LoadCaseId = load, NodeId = p + 1, Fz = -0.001 }; m.Loads.AddNodalForce(ref bit); }
                // a single mass whose neighbours are all held: sideways as well, then it has modes to spare
                foreach (int ask in at.Count > 1 ? new[] { at.Count } : new[] { 1, -2, -1 }) { try { s = Solve(m, load, Math.Abs(ask), false, points, double.MaxValue, true, ask < 0); } catch (InvalidOperationException) { s = null; } if (s != null && at.All(p => Enumerable.Range(0, s.F.Length).Sum(k => 1000 / 9.81 * s.Z[k][p] * s.Z[k][p] / s.Mass[k]) > 0.99)) break; s = null; }
            }
            finally { for (int i = m.LoadCases.Count; i >= 1; i--) if (m.LoadCases.get_Name(i) == name) { m.LoadCases.Delete(i); break; } if (written() > before) m.SaveToFile(file, ELongBoolean.lbTrue); }   // AxisVM saves the model when it calculates, here with the load case of the 1 kN: once more without it
            if (s != null) return at.Select(p => 1e6 * Enumerable.Range(0, s.F.Length).Sum(k => s.Z[k][p] * s.Z[k][p] / s.Mass[k] / Math.Pow(2 * Math.PI * s.F[k], 2))).ToArray();
            if (at.Count == 1) throw new InvalidOperationException("AxisVM found no deflection under 1 kN at node " + (at[0] + 1) + "."); int half = at.Count / 2;   // a mode is missing: fewer points at a time
            return Press(m, at.Take(half).ToList(), f).Concat(Press(m, at.Skip(half).ToList(), f)).ToArray();
        }

        /// <summary>Vibration analysis with the vertical masses of a load case or combination.</summary>
        private static ModeSet Solve(IAxisVMModel m, int load, int count, bool own, int points, double top = FloorWalk.Top, bool ofPoints = false, bool sideways = false)
        {
            ELongBoolean yes = ELongBoolean.lbTrue, no = ELongBoolean.lbFalse; string why;
            RVibration v = new RVibration { LoadCase = load, Iterations = 50, ModeShapes = count, EigenValueConvergence = 1e-10, EigenVectorConvergence = 1e-5, ConvertLoadsToMasses = yes, ConcentratedMasses = yes, ConvertConcentratedMassesToLoads = no, MassControl = EMassControl.mcConvertLoadToMasses, ElementMasses = own ? yes : no, MassComponentX = sideways ? yes : no, MassComponentY = sideways ? yes : no, MassComponentZ = yes, MassMatrixType = EMassMatrixType.mtDiagonal, MassesTakenIntoAccount = EMassesTakenIntoAccount.mtiaAll };
            // AxisVM finds nothing when more modes are asked for than a small model has: ask for half as many
            bool done = false; do { done = m.Calculation.Vibration2(ref v, ECalculationUserInteraction.cuiNoUserInteractionWithAutoCorrectNoShow, no, out why) == yes; if (!done) v.ModeShapes /= 2; } while (!done && v.ModeShapes > 0); if (!done) throw new InvalidOperationException("AxisVM did not finish the vibration analysis. " + (why ?? "").Trim());
            if (m.Nodes.Count != points) throw new InvalidOperationException("The analysis made a new mesh. Close this window and open it again.");
            int have = m.Results.get_ResultCaseCount(First); for (int i = have; i >= 1; i--) { RVibration p = new RVibration(); if (m.Results.GetVibrationParameters(i, ref p) > 0 && p.LoadCase == load) { ModeSet s = Modes(m, i, points, top, ofPoints); if (s != null) return s; } } throw new InvalidOperationException("AxisVM kept no vibration result for this load.");
        }

        /// <summary>
        /// Frequencies, shapes and modal masses of a vibration result. AxisVM counts the frequencies by result and the shapes by load case. The modal mass is the sum of m φ² over the nodes, with the masses AxisVM used, in every direction.
        /// </summary>
        private static ModeSet Modes(IAxisVMModel m, int result, int points, double highest = FloorWalk.Top, bool ofPoints = false)
        {
            RVibration p = new RVibration(); m.Results.GetVibrationParameters(result, ref p); int cases = m.LoadCases.Count, load = p.LoadCase; bool combined = load > cases; ModeSet s = new ModeSet { Own = p.ElementMasses == ELongBoolean.lbTrue, Case = load, Name = load <= 0 ? "Vibration " + result : combined ? m.LoadCombinations.get_Name(load - cases) : m.LoadCases.get_Name(load) };
            Array ids = Array.CreateInstance(typeof(int), new[] { points }, new[] { 1 }), used; for (int i = 1; i <= points; i++) ids.SetValue(i, i); if (m.Results.GetUsedMassOfNodes(ref ids, First, result, out used) <= 0 || used == null || used.Length != points) throw new InvalidOperationException("The masses of the vibration result \"" + s.Name + "\" cannot be read. Calculate it again.");
            RPoint3d[] mass = used.Cast<object>().Select(o => (RPoint3d)o).ToArray(); s.TotalMass = mass.Sum(x => x.z);
            // AxisVM keeps the result of the 1 kN loads after their load case is gone, and has no call to delete it: known by its masses, 1 kN or 1 N each
            if (!ofPoints) { double[] some = mass.Where(x => x.z > 1e-6).Select(x => x.z * 9.81).ToArray(); int full = some.Count(w => Math.Abs(w - 1000) < 5); if (full > 0 && full <= 40 && some.All(w => Math.Abs(w - 1000) < 5 || Math.Abs(w - 1) < 0.02)) return null; }
            if (!(s.TotalMass > 0)) throw new InvalidOperationException("The vibration result \"" + s.Name + "\" has no vertical masses.");
            int n = m.Results.get_ModeShapeCount(First, result); List<double> f = new List<double>(), big = new List<double>(); List<double[]> shapes = new List<double[]>(); IAxisVMDisplacements d = m.Results.Displacements; EDisplacementSystem was = d.DisplacementSystem; d.DisplacementSystem = EDisplacementSystem.dsGlobal;
            try
            {
                for (int k = 1; k <= n; k++)
                {
                    double hz = m.Results.get_Frequency(First, result, k); if (!(hz > 0)) continue; if (hz > highest && f.Count > 0) { s.Complete = true; break; } double[] z = new double[points]; double sum = 0;
                    for (int i = 0; i < points; i++)
                    {
                        RDisplacementValues v = new RDisplacementValues(); string from; int rc = combined ? d.GetNodalDisplacementByLoadCombinationId(i + 1, load - cases, k, First, ELongBoolean.lbFalse, ref v, out from) : d.GetNodalDisplacementByLoadCaseId(i + 1, load, k, First, ELongBoolean.lbFalse, ref v, out from);
                        if (rc <= 0) { if (mass[i].x + mass[i].y + mass[i].z > 0) throw new InvalidOperationException("The mode shapes of \"" + s.Name + "\" cannot be read (code " + rc + "). Calculate them again."); continue; } z[i] = v.ez; sum += mass[i].x * v.ex * v.ex + mass[i].y * v.ey * v.ey + mass[i].z * v.ez * v.ez;
                    }
                    f.Add(hz); shapes.Add(z); big.Add(sum);
                }
            }
            finally { d.DisplacementSystem = was; }
            s.F = f.ToArray(); s.Z = shapes.ToArray(); s.Mass = big.ToArray(); return s;
        }
    }
}
