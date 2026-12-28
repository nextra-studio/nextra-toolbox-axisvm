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
    /// <summary>One member at a joint of the model, with the force it puts on the joint in every load case (global axes, kN and kNm).</summary>
    internal sealed class JointEnd
    {
        public MemberEnd End; public string Section = "", Material = ""; public double Hy, Hz; public bool Through; public int ServiceClass; public readonly Dictionary<int, double[]> Forces = new Dictionary<int, double[]>();
        public bool Upright { get { return Math.Abs(End.Inward.Z) > 0.9; } }
        /// <summary>The axis of the depth, pointing up for a member that lies.</summary>
        public Vec3 Up { get { Vec3 v = Upright || Math.Abs(End.Frame.Ez.Z) >= Math.Abs(End.Frame.Ey.Z) ? End.Frame.Ez : End.Frame.Ey; return v.Z < 0 ? -v : v; } }
        public Vec3 Side { get { return Vec3.Cross(Up, End.Inward); } }
        private bool Turned { get { return !Upright && Math.Abs(End.Frame.Ez.Z) < Math.Abs(End.Frame.Ey.Z); } }
        public double Width { get { return Turned ? Hz : Hy; } } public double Depth { get { return Turned ? Hy : Hz; } }
        public string Name { get { return (Upright ? "Post" : "Beam") + ", line " + End.LineId + (Through ? " (runs through)" : "") + ", " + Section; } }
        public override string ToString() { return Name; }

        /// <summary>Its sizes as the receiving member: along the axis of the other one, and across it.</summary>
        public double[] Against(JointEnd first) { double y = Math.Abs(Vec3.Dot(End.Frame.Ey, first.End.Inward)), z = Math.Abs(Vec3.Dot(End.Frame.Ez, first.End.Inward)); return Math.Abs(Vec3.Dot(End.Inward, first.End.Inward)) > 0.9 ? new[] { Width, Depth } : y > z ? new[] { Hy, Hz } : new[] { Hz, Hy }; }

        /// <summary>What this member brings to the joint in one combination, model axes, kN; from 3: its moments, kNm.</summary>
        public Vec3 Global(DesignCombination c, int from = 0) { double[] g = Enumerable.Range(from, 3).Select(i => c.Sum(k => { double[] v; return Forces.TryGetValue(k, out v) ? v[i] : 0; })).ToArray(); return new Vec3(g[0], g[1], g[2]); }

        /// <summary>Slope of this member, its turn in plan against square to the other one (towards the rising end of that), the slope of the other one, and the angle between both axes. Degrees.</summary>
        public double[] Angles(JointEnd other)
        {
            Func<double, double> deg = x => { double d = Math.Asin(Math.Max(-1, Math.Min(1, x))) * 180 / Math.PI; return Math.Abs(d) < 0.3 ? 0 : Math.Round(d, 1); }; Vec3 level = new Vec3(End.Inward.X, End.Inward.Y, 0); double between = Math.Acos(Math.Min(1, Math.Abs(Vec3.Dot(End.Inward, other.End.Inward)))) * 180 / Math.PI; if (Upright || level.Length < 1e-6) return new[] { 0, 0, 0, between }; level = level.Normalized();
            if (other.Upright) { double y = Math.Abs(Vec3.Dot(level, other.End.Frame.Ey)), z = Math.Abs(Vec3.Dot(level, other.End.Frame.Ez)); return new[] { deg(End.Inward.Z), deg(Math.Min(y, z) / Math.Max(1e-9, Math.Sqrt(y * y + z * z))), 0, between }; }
            Vec3 b = other.End.Inward; if (b.Z < 0) b = -b; Vec3 bl = new Vec3(b.X, b.Y, 0).Normalized(); return new[] { deg(End.Inward.Z), deg(Vec3.Dot(level, bl)), deg(b.Z), between };
        }

        /// <summary>The design force of one combination in the axes of this member.</summary>
        public JointForce Force(DesignCombination c)
        {
            double[] g = Enumerable.Range(0, 6).Select(i => c.Sum(k => { double[] v; return Forces.TryGetValue(k, out v) ? v[i] : 0; })).ToArray(); Vec3 f = new Vec3(g[0], g[1], g[2]), m = new Vec3(g[3], g[4], g[5]), side = Side;
            return new JointForce { Name = c.Name, Duration = c.Duration, N = Vec3.Dot(f, End.Inward), V = -Vec3.Dot(f, Up), Side = Vec3.Dot(f, side), Twist = Vec3.Dot(m, End.Inward), Moment = Math.Max(Math.Abs(Vec3.Dot(m, side)), Math.Abs(Vec3.Dot(m, Up))) };
        }
    }

    /// <summary>The members of a joint that lie in one plane, for through bolts: a member that runs through counts once. X and Z: the axes of that plane in the model.</summary>
    internal sealed class NodeLayers
    {
        public readonly List<JointLayer> Layers = new List<JointLayer>(); public readonly List<List<JointEnd>> Ends = new List<List<JointEnd>>(); public Vec3 X, Z;

        /// <param name="plates">for steel plates in one plane: one piece each; at most one member runs through, and a post that ends here goes past the joint</param>
        public static NodeLayers Of(List<JointEnd> ends, List<string> notes, bool plates = false)
        {
            NodeLayers n = new NodeLayers(); if (ends.Count == 0) return n; Vec3 a = ends[0].End.Inward, normal = ends.Select(e => Vec3.Cross(a, e.End.Inward)).OrderByDescending(v => v.Length).First(); normal = normal.Length < 0.1 ? ends[0].Side : normal.Normalized();
            Vec3 up = new Vec3(0, 0, 1) - normal.Z * normal; n.Z = up.Length > 0.2 ? up.Normalized() : Vec3.Cross(normal, a).Normalized(); n.X = Vec3.Cross(n.Z, normal).Normalized(); List<JointEnd> left = ends.OrderByDescending(e => e.Through).ThenByDescending(e => e.Upright).ToList(); int outside = 0;
            List<JointEnd> flat = ends.Where(e => Math.Abs(Vec3.Dot(e.End.Inward, normal)) <= 0.1).ToList(); JointEnd pass = !plates || flat.Count < 3 ? null : left.FirstOrDefault(e => flat.Contains(e) && e.Through && flat.Any(o => Vec3.Dot(o.End.Inward, e.End.Inward) < -0.999 && o.Section == e.Section)), past = !plates || pass != null ? null : flat.FirstOrDefault(e => e.Upright && flat.All(o => Vec3.Dot(o.End.Inward, e.End.Inward) > -0.999));
            while (left.Count > 0)
            {
                JointEnd e = left[0]; left.RemoveAt(0); if (Math.Abs(Vec3.Dot(e.End.Inward, normal)) > 0.1) { outside++; continue; } List<JointEnd> same = new List<JointEnd> { e }; JointEnd twin = e.Through && (!plates || e == pass) ? left.FirstOrDefault(o => Vec3.Dot(o.End.Inward, e.End.Inward) < -0.999 && o.Section == e.Section) : null; if (twin != null) { left.Remove(twin); same.Add(twin); }
                bool y = Math.Abs(Vec3.Dot(e.End.Frame.Ey, normal)) > Math.Abs(Vec3.Dot(e.End.Frame.Ez, normal)); double angle = Math.Atan2(Vec3.Dot(e.End.Inward, n.Z), Vec3.Dot(e.End.Inward, n.X)) * 180 / Math.PI; int pieces = plates || n.Layers.Count == 0 ? 1 : 2;
                n.Layers.Add(new JointLayer { M = new JointMember { Name = (e.Upright ? "Post " : Math.Abs(e.End.Inward.Z) > 0.09 ? "Sloping " : "Beam ") + e.End.LineId, Material = e.Material, B = (y ? e.Hy : e.Hz) / pieces, H = y ? e.Hz : e.Hy }, Angle = Math.Round(angle, 1), Pieces = pieces, Through = twin != null, Here = e == past }); n.Ends.Add(same);
            }
            if (outside > 0) notes.Add(Kit.Count(outside, "member stands", "members stand") + " out of the plane of the others and " + (outside == 1 ? "is" : "are") + " left out."); return n;
        }

        public List<JointForce> Forces(ConnectionModel c, List<string> notes) { return DesignReader.Design(c.Uls, c.Cases, notes).Select(k => new JointForce { Name = k.Name, Duration = k.Duration, Layers = Ends.Select(e => { double[] all = new double[3]; foreach (JointEnd x in e) { double[] one = Flat(x, k); for (int i = 0; i < 3; i++) all[i] += one[i]; } return all; }).ToList(), Back = Ends.Where(e => e.Count == 2).Select(e => Flat(e[1], k)).FirstOrDefault(), Side = Ends.Max(e => Math.Abs(e.Sum(x => Vec3.Dot(x.Global(k), Vec3.Cross(X, Z))))), Twist = Ends.Max(e => { Vec3 m = new Vec3(); foreach (JointEnd x in e) m += x.Global(k, 3); return Math.Sqrt(Math.Pow(Vec3.Dot(m, X), 2) + Math.Pow(Vec3.Dot(m, Z), 2)); }) }).ToList(); }
        /// <summary>Force along X and Z and the moment from X to Z that one member puts on the joint, kN and kNm.</summary>
        private double[] Flat(JointEnd e, DesignCombination k) { Vec3 v = e.Global(k); return new[] { Vec3.Dot(v, X), Vec3.Dot(v, Z), Vec3.Dot(e.Global(k, 3), Vec3.Cross(X, Z)) }; }
    }

    internal sealed class ConnectionModel
    {
        public string Path = "";
        public readonly List<KeyValuePair<int, List<JointEnd>>> Joints = new List<KeyValuePair<int, List<JointEnd>>>(); public readonly Dictionary<int, DesignCase> Cases = new Dictionary<int, DesignCase>(); public readonly List<KeyValuePair<string, Dictionary<int, double>>> Uls = new List<KeyValuePair<string, Dictionary<int, double>>>(); public readonly List<string> Notes = new List<string>(); public bool HasForces;
    }

    /// <summary>"Connection check": screws, bolts, dowels, nails, steel plates, hold-downs, notches and bearing at a joint of timber members, with the forces of the model.</summary>
    public static class ConnectionCheckFunction
    {
        private const string Title = "Connection check";

        public static int Execute(IAxisVMApplication app)
        {
            Bitmap icon = ModelScene.Icon("ConnectionCheck");
            try
            {
                IAxisVMModel m = app.Models.Item[1]; if (m == null) return -1; ConnectionModel c = Read(app, m, SectionModifierFunction.SelectedLines(m), ConnectionLoadExtractorFunction.SelectedNodes(m));
                using (ConnectionCheckForm f = new ConnectionCheckForm(c, TimberMaterials.Load(app, m), Core.Fasteners.Load())) f.ShowDialog();
            }
            catch (ConnectionLoadExtractorFunction.Stopped s) { Kit.Say(null, icon, Title, s.Headline, s.Message, Tone.Info); return 1; }
            catch (Exception ex) { Kit.Say(null, icon, Title, "Connection check stopped", ex.Message, Tone.Bad); return 0; }
            return 1;
        }

        /// <summary>The joints of the selection (its nodes, or the ends of its lines), every beam and rib that ends there, and their forces. Nothing selected: an empty model for own values.</summary>
        internal static ConnectionModel Read(IAxisVMApplication app, IAxisVMModel m, List<int> lines, HashSet<int> nodes)
        {
            ConnectionModel c = new ConnectionModel { Path = new TimberSlsBackend(app, m).ModelPath }; if (lines.Count == 0 && nodes.Count == 0) { c.Notes.Add("Nothing was selected in AxisVM, so sizes and forces are yours to enter."); return c; }
            Func<int, List<int>> beams = n => { Array a = null; try { m.Nodes.GetConnectedLines(n, out a); } catch { } return a == null ? new List<int>() : a.Cast<object>().Select(Convert.ToInt32).Where(l => { try { ELineType t = m.Lines.Item[l].LineType; return t == ELineType.ltBeam || t == ELineType.ltRib; } catch { return false; } }).ToList(); };
            if (nodes.Count == 0)
            {
                List<int> own = lines.Where(l => { try { ELineType t = m.Lines.Item[l].LineType; return t == ELineType.ltBeam || t == ELineType.ltRib; } catch { return false; } }).ToList(); List<int> ends = own.SelectMany(l => LinkState.LineNodes(m, l)).ToList();
                nodes = new HashSet<int>(own.Count > 1 && ends.GroupBy(n => n).Any(g => g.Count() > 1) ? ends.GroupBy(n => n).Where(g => g.Count() > 1).Select(g => g.Key) : ends);
            }
            List<int> all = nodes.SelectMany(beams).Distinct().ToList(); if (all.Count == 0) throw new ConnectionLoadExtractorFunction.Stopped("No beam or rib is selected", "Select the node of a joint, or the beams and posts that meet in it, and start this tool again.");
            ConnectionLoadExtractorFunction.Scope s = ConnectionLoadExtractorFunction.Members(m, all, nodes); TimberSlsBackend b = new TimberSlsBackend(app, m); DesignReader.Cases(m, b, c.Cases); DesignReader.Combinations(b, c.Uls, c.Notes);
            string[] left = c.Cases.Values.Where(x => x.Load.Role == LoadRole.Ignore).Select(x => x.Load.Name).ToArray(); if (left.Length > 0) c.Notes.Add("Left out, because they are in no permanent or variable load group: " + string.Join(", ", left) + ".");
            foreach (IGrouping<int, MemberEnd> g in s.Ends.GroupBy(e => e.NodeId))
            {
                List<JointEnd> list = g.Select(e => One(m, e)).Where(e => e != null).ToList(); foreach (JointEnd e in list) e.Through = list.Any(o => o != e && Vec3.Dot(o.End.Inward, e.End.Inward) < -0.999 && o.Section == e.Section);
                if (list.Count > 0) c.Joints.Add(new KeyValuePair<int, List<JointEnd>>(g.Key, list));
            }
            int used = c.Joints.Sum(j => j.Value.Count); if (used < s.Ends.Count) c.Notes.Add(Kit.Count(s.Ends.Count - used, "member has", "members have") + " no rectangular section and " + (s.Ends.Count - used == 1 ? "is" : "are") + " left out."); if (c.Joints.Count == 0) throw new ConnectionLoadExtractorFunction.Stopped("No rectangular member at this joint", "This tool is for beams and posts with rectangular sections."); Forces(m, c, b.Table); return c;
        }

        private static JointEnd One(IAxisVMModel m, MemberEnd e)
        {
            IAxisVMLine l = m.Lines.Item[e.LineId]; int mat = 0, sc = 0, sec = 0, end = 0; double kdef = 0; RPoint3d a = new RPoint3d(), b = new RPoint3d(); bool timber = l.LineType == ELineType.ltBeam ? l.GetTimberBeamData(out mat, out sc, out kdef, out sec, out end, ref a, ref b) > 0 : l.GetTimberRibData(out mat, out sc, out kdef, out sec, out end, ref a, ref b) > 0;
            if (!timber) { sc = 0; if (l.LineType == ELineType.ltBeam) l.GetBeamData(out mat, out sec, out end, ref a, ref b); else l.GetRibData(out mat, out sec, out end, ref a, ref b); } int id = e.IsStart || end <= 0 ? sec : end; if (id <= 0) return null;
            IAxisVMCrossSection x = m.CrossSections.Item[id]; if (x.CrossSectionShape != ECrossSectionShape.cssRectangular || LineSection.IsEquivalent(x)) return null; return new JointEnd { End = e, Section = x.Name, Hy = Math.Round(x.Hy * 1000, 2), Hz = Math.Round(x.Hz * 1000, 2), Material = mat > 0 ? m.Materials.Item[mat].Name : "", ServiceClass = sc };
        }

        private static void Forces(IAxisVMModel m, ConnectionModel c, ModelTable t)
        {
            List<int> cases = c.Cases.Where(x => x.Value.Load.Role != LoadRole.Ignore).Select(x => x.Key).ToList(), none = new List<int>(); bool coarse = false; Dictionary<int, int[]> known = new Dictionary<int, int[]>(); Func<int, int[]> ends = l => { int[] n; if (!known.TryGetValue(l, out n)) known[l] = n = LinkState.LineNodes(m, l); return n; }; HashSet<int> held = new HashSet<int>(); try { var s = m.NodesSupports; int n = s.Count; for (int i = 1; i <= n; i++) held.Add(s.get_NodeId(i)); } catch { }
            foreach (JointEnd e in c.Joints.SelectMany(j => j.Value))
            {
                bool rib = m.Lines.Item[e.End.LineId].LineType == ELineType.ltRib; List<int> chain = rib ? Chain(m, e.End, held) : new List<int> { e.End.LineId };
                foreach (int k in cases)
                {
                    double[][] raw; double[] x; if (!Line(m, t, e.End.LineId, k, out raw, out x)) { if (!none.Contains(k)) none.Add(k); continue; } double[] at = (double[])raw[e.End.IsStart ? 0 : raw.Length - 1].Clone(); if (rib) coarse |= !Mend(m, t, ends, e.End, chain, k, raw, x, at);
                    e.Forces[k] = ConnectionLoadMath.LocalToGlobal(ConnectionLoadMath.RawToNodeLocal(at, e.End.IsStart), e.End.Frame);
                }
            }
            c.HasForces = cases.Count > 0 && none.Count == 0; if (none.Count > 0) c.Notes.Add("No linear results for " + string.Join(", ", none.Select(k => c.Cases[k].Load.Name)) + ". Run the linear analysis in AxisVM to use the forces of the model."); if (cases.Count == 0) c.Notes.Add("The model has no permanent or variable load case."); if (coarse) c.Notes.Add("A rib here is one single mesh piece, and AxisVM then gives only its mean shear force, too small at a support. Divide it into 4 pieces or more.");
        }

        private static bool Line(IAxisVMModel m, ModelTable t, int line, int loadCase, out double[][] raw, out double[] x)
        {
            raw = null; x = null; LineValues<RLineForceValues> all = t.Forces(loadCase); double[] ax; RLineForceValues[] af; if (all != null && all.Of(line, out ax, out af)) { int[] by = Enumerable.Range(0, ax.Length).OrderBy(i => ax[i]).ToArray(); x = by.Select(i => ax[i]).ToArray(); raw = by.Select(i => ConnectionLoadExtractorFunction.ToVector(af[i])).ToArray(); return true; }
            Array f = null, p = null; int rc = -1; try { rc = m.Results.Forces.GetLineForcesByLoadCaseId(line, loadCase, 1, EAnalysisType.atLinearStatic, out f, out p); } catch { } if (rc <= 0 || f == null || p == null || f.Length == 0) return false;
            double[] at = p.Cast<object>().Select(Convert.ToDouble).ToArray(); int[] order = Enumerable.Range(0, at.Length).OrderBy(i => at[i]).ToArray(); double[][] v = f.Cast<RLineForceValues>().Select(ConnectionLoadExtractorFunction.ToVector).ToArray(); x = order.Select(i => at[i]).ToArray(); raw = order.Select(i => v[i]).ToArray(); return true;
        }

        /// <summary>The pieces of a rib that go straight on from its end, until something else meets it.</summary>
        private static List<int> Chain(IAxisVMModel m, MemberEnd e, HashSet<int> held)
        {
            List<int> all = new List<int> { e.LineId }; int node = e.NodeId;
            while (all.Count < 6)
            {
                int[] n = LinkState.LineNodes(m, all[all.Count - 1]); int far = n[0] == node ? n[1] : n[0]; if (held.Contains(far)) break; Array a = null; m.Nodes.GetConnectedLines(far, out a); List<int> next = a == null ? new List<int>() : a.Cast<object>().Select(Convert.ToInt32).Where(l => l != all[all.Count - 1] && m.Lines.Item[l].LineType == ELineType.ltRib).ToList(); if (next.Count != 1) break;
                int[] w = LinkState.LineNodes(m, next[0]); double[] p = LinkState.NodeXyz(m, far), q = LinkState.NodeXyz(m, w[0] == far ? w[1] : w[0]); if (Vec3.Dot(new Vec3(q[0] - p[0], q[1] - p[1], q[2] - p[2]).Normalized(), e.Inward) < 0.9995) break; all.Add(next[0]); node = far;
            }
            return all;
        }

        /// <summary>
        /// The shear force of a rib at its end. AxisVM gives one mean value per mesh piece; the slope of it from piece to piece gives back the load inside the first
        /// (JoistDesign.Recover). The end moments lose their share q h² / 12 the same way. Changes the shear forces and moments of at; false when there is only one piece.
        /// </summary>
        private static bool Mend(IAxisVMModel m, ModelTable t, Func<int, int[]> ends, MemberEnd e, List<int> chain, int loadCase, double[][] first, double[] firstX, double[] at)
        {
            foreach (int[] pair in new[] { new[] { 4, 2 }, new[] { 5, 1 } })
            {
                List<double> x = new List<double>(), M = new List<double>(), V = new List<double>(); List<int> from = new List<int>(), to = new List<int>(); double done = 0; int node = e.NodeId;
                foreach (int line in chain)
                {
                    double[][] raw = first; double[] p = firstX; if (line != e.LineId && !Line(m, t, line, loadCase, out raw, out p)) break; int[] n = ends(line); bool back = line == e.LineId ? !e.IsStart : n[0] != node; node = n[0] == node ? n[1] : n[0]; double length = p[p.Length - 1] - p[0]; int[] order = Enumerable.Range(0, p.Length).ToArray(); if (back) Array.Reverse(order);
                    from.Add(x.Count); foreach (int i in order) { x.Add(done + (back ? p[p.Length - 1] - p[i] : p[i] - p[0])); M.Add(raw[i][pair[0]]); V.Add(raw[i][pair[1]]); } to.Add(x.Count - 1); done += length;
                }
                // a piece may hold several mesh pieces: break it where the shear force jumps is not needed, every line of a rib is one piece after the analysis
                double[] m2, v2; if (!JoistDesign.Recover(x.ToArray(), M.ToArray(), V.ToArray(), from.ToArray(), to.ToArray(), out m2, out v2)) return false; if (Math.Abs(V[0]) > 1e-9) at[pair[1]] = Math.Sign(V[0]) * Math.Abs(v2[0]); at[pair[0]] = m2[0];
            }
            return true;
        }

        /// <summary>The members of a joint as the design takes them. Material names are looked up in the list; null when unknown.</summary>
        internal static JointMember Member(string name, double b, double h, bool upright, TimberMaterial t, double length)
        {
            if (t == null) throw new ArgumentException("Choose the material of " + name + "."); return new JointMember { Name = name, Material = t.Name, B = b, H = h, Upright = upright, Glulam = t.Glulam, Lvl = t.Lvl, RhoK = t.RhoK, RhoMean = t.Rho, Fv = t.Fv, Fc90 = t.Fc90, Fc = t.Fc, Ft = t.Ft, Fm = t.Fm, Length = length };
        }

        internal static List<JointForce> Forces(ConnectionModel c, JointEnd e, List<string> notes) { return DesignReader.Design(c.Uls, c.Cases, notes).Select(e.Force).ToList(); }
    }
}
