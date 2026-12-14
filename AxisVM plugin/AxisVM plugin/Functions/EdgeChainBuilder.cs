using System;
using System.Collections.Generic;
using AxisVM;

namespace AxisVM_plugin.Functions
{
    /// <summary>
    /// A resolved line segment: its model index plus its two endpoint node indexes.
    /// The node indexes are read straight from IAxisVMLine.StartNode / EndNode (see
    /// OneWayLoadPanelLogic for why the bulk path is avoided). Shared by
    /// the one-way panel generator and Rhino import.
    /// </summary>
    internal struct ResolvedLine
    {
        public int LineId;   // 1-based line index in model.Lines
        public int NodeId1;  // start node
        public int NodeId2;  // end node
    }

    /// <summary>
    /// One physically-straight side of a load-panel boundary, reconstructed from one
    /// or more collinear model segments. A bay side that a user has split into three
    /// beams (columns dropped, secondary beams framing in, meshing, ...) is a single
    /// LogicalEdge with three entries in <see cref="SegmentUids"/>.
    ///
    /// Everything is stored by line UID rather than index because the with-spacing
    /// generation splits lines, and splitting renumbers every line index after the
    /// split point. UIDs survive that; node indexes survive it too (splitting only
    /// adds nodes).
    /// </summary>
    internal sealed class LogicalEdge
    {
        /// <summary>Segment line UIDs in walk order from <see cref="NodeA"/> to <see cref="NodeB"/>.</summary>
        public List<int> SegmentUids = new List<int>();

        /// <summary>Node index at the start of the walk (one physical corner of the bay).</summary>
        public int NodeA;

        /// <summary>Node index at the end of the walk (the opposite corner of this side).</summary>
        public int NodeB;

        /// <summary>Chord direction NodeA -&gt; NodeB within the panel's plane, in degrees (atan2, not normalised).</summary>
        public double AngleDeg;

        /// <summary>Summed length of every segment [m].</summary>
        public double Length;

        /// <summary>
        /// True when the walk covered every segment of the chain as one open run
        /// (exactly two free ends). Loops / branches / broken chains are flagged
        /// false; the caller then usually falls back to a single panel.
        /// </summary>
        public bool IsSimpleRun;
    }

    /// <summary>
    /// Local coordinates of a flat panel (horizontal, sloped or vertical): x and y lie in the panel's
    /// plane, z is the distance from it. x is global X as seen in plan (for a vertical panel: the
    /// horizontal direction along it) and y points up the slope, so for a horizontal panel the frame
    /// is just a shift and local angles equal global XY angles. All angle, perpendicularity and
    /// inside-the-contour tests are done in these coordinates, so a slope does not distort them.
    /// </summary>
    internal sealed class PlaneFrame
    {
        private const double PlanarTol = 1e-3;   // [m]
        private const double VerticalNormalZ = 0.0175; // steeper than ~89 deg counts as vertical

        private double[] origin, u, v, n;

        public bool IsVertical { get; private set; }

        /// <param name="loop">the corner points {x, y, z} in order around the outline.</param>
        public static bool TryCreate(List<double[]> loop, out PlaneFrame frame, out string err)
        {
            frame = null;
            err = null;

            double[] c = new double[3];
            foreach (double[] p in loop)
                for (int k = 0; k < 3; k++) c[k] += p[k] / loop.Count;

            // Newell's method, about the centroid so large model coordinates lose no precision.
            double nx = 0, ny = 0, nz = 0;
            for (int i = 0; i < loop.Count; i++)
            {
                double[] p = loop[i], q = loop[(i + 1) % loop.Count];
                double px = p[0] - c[0], py = p[1] - c[1], pz = p[2] - c[2];
                double qx = q[0] - c[0], qy = q[1] - c[1], qz = q[2] - c[2];
                nx += (py - qy) * (pz + qz);
                ny += (pz - qz) * (px + qx);
                nz += (px - qx) * (py + qy);
            }
            double len = Math.Sqrt(nx * nx + ny * ny + nz * nz);
            if (len < 1e-9) { err = "the boundary encloses no area"; return false; }
            if (nz < 0) len = -len; // normal upwards
            nx /= len; ny /= len; nz /= len;

            foreach (double[] p in loop)
            {
                if (Math.Abs((p[0] - c[0]) * nx + (p[1] - c[1]) * ny + (p[2] - c[2]) * nz) > PlanarTol)
                { err = "the boundary is not flat (all corners must lie in one plane)"; return false; }
            }

            bool vertical = nz < VerticalNormalZ;
            double[] u;
            if (vertical)
            {
                double h = Math.Sqrt(nx * nx + ny * ny);
                u = new double[] { -ny / h, nx / h, 0.0 };
                if (u[0] < -1e-9 || (u[0] <= 1e-9 && u[1] < 0)) { u[0] = -u[0]; u[1] = -u[1]; }
            }
            else
            {
                double ul = Math.Sqrt(nz * nz + nx * nx);
                u = new double[] { nz / ul, 0.0, -nx / ul };
            }
            double[] v = { ny * u[2] - nz * u[1], nz * u[0] - nx * u[2], nx * u[1] - ny * u[0] };
            if (vertical && v[2] < 0)
            {
                v = new double[] { -v[0], -v[1], -v[2] }; // y is up; keep n = u x v
                nx = -nx; ny = -ny; nz = -nz;
            }
            frame = new PlaneFrame { origin = c, u = u, v = v, n = new double[] { nx, ny, nz }, IsVertical = vertical };
            return true;
        }

        public double[] Local(double x, double y, double z)
        {
            double dx = x - origin[0], dy = y - origin[1], dz = z - origin[2];
            return new double[]
            {
                dx * u[0] + dy * u[1] + dz * u[2],
                dx * v[0] + dy * v[1] + dz * v[2],
                dx * n[0] + dy * n[1] + dz * n[2]
            };
        }

        public AxisVM.RNode Local(AxisVM.RNode p)
        {
            double[] l = Local(p.x, p.y, p.z);
            return new AxisVM.RNode { x = l[0], y = l[1], z = l[2] };
        }

        /// <summary>
        /// A direction given in plan (from global X) as an angle within the panel's plane. On a sloped
        /// panel it is lifted vertically onto the plane. A vertical panel has no such lift: a direction
        /// mainly along it spans horizontally, one mainly into it spans up (the limit of a steep slope).
        /// </summary>
        public double LocalAngleDeg(double planAngleDeg)
        {
            double rad = planAngleDeg * Math.PI / 180.0;
            double x = Math.Cos(rad), y = Math.Sin(rad);
            if (IsVertical)
                return Math.Abs(x * u[0] + y * u[1]) >= Math.Abs(x * n[0] + y * n[1]) - 1e-9 ? 0.0 : 90.0;
            double z = -(n[0] * x + n[1] * y) / n[2];
            return Math.Atan2(x * v[0] + y * v[1] + z * v[2], x * u[0] + y * u[1] + z * u[2]) * 180.0 / Math.PI;
        }

        /// <summary>
        /// The in-plane angle of a 3D direction (projected onto the panel). False when the direction
        /// is at right angles to the panel, e.g. global Z on a horizontal one.
        /// </summary>
        public bool TryVectorAngleDeg(double[] d, out double angleDeg)
        {
            double a = d[0] * u[0] + d[1] * u[1] + d[2] * u[2];
            double b = d[0] * v[0] + d[1] * v[1] + d[2] * v[2];
            double length = Math.Sqrt(d[0] * d[0] + d[1] * d[1] + d[2] * d[2]);
            angleDeg = Math.Atan2(b, a) * 180.0 / Math.PI;
            return Math.Sqrt(a * a + b * b) > 1e-3 * length; // ~0.06 deg: a shallow roof still has an "up"
        }

        /// <summary>The global unit vector of an in-plane angle.</summary>
        public double[] Direction(double localAngleDeg)
        {
            double rad = localAngleDeg * Math.PI / 180.0;
            double a = Math.Cos(rad), b = Math.Sin(rad);
            return new double[] { a * u[0] + b * v[0], a * u[1] + b * v[1], a * u[2] + b * v[2] };
        }
    }

    /// <summary>
    /// Groups a flat list of boundary segments into <see cref="LogicalEdge"/>s by
    /// chaining collinear neighbours, using the same "smaller bend angle vs tolerance"
    /// test as EndPinAssignFunction.IsContinuousStrict.
    ///
    /// The chaining tolerance is meant to be small (the One-Way form defaults to
    /// 15 deg): two segments meeting at a node are chained only when the bend there
    /// is nearly straight, so real 90 deg corners of the bay stay as edge boundaries
    /// and a rectangular bay comes back as exactly four LogicalEdges.
    /// </summary>
    internal static class EdgeChainBuilder
    {
        /// <param name="model">the AxisVM model (used only to read node coordinates).</param>
        /// <param name="segments">every boundary segment of one bay / one panel contour.</param>
        /// <param name="toleranceDeg">max bend angle for two segments to count as one straight side.</param>
        /// <param name="notes">human-readable diagnostics are appended here.</param>
        /// <param name="frame">the panel's plane; edge angles are measured in it.</param>
        public static List<LogicalEdge> Build(IAxisVMModel model, List<ResolvedLine> segments, double toleranceDeg, List<string> notes,
            PlaneFrame frame)
        {
            List<LogicalEdge> edges = new List<LogicalEdge>();
            if (segments == null || segments.Count == 0) return edges;

            // node index -> positions in "segments" that touch it
            Dictionary<int, List<int>> segsAtNode = new Dictionary<int, List<int>>();
            for (int i = 0; i < segments.Count; i++)
            {
                AddAt(segsAtNode, segments[i].NodeId1, i);
                AddAt(segsAtNode, segments[i].NodeId2, i);
            }

            // ---------------------------------------------------------------
            // 1. Chain segments into groups: neighbours joined only when the
            //    bend between them is within tolerance (i.e. nearly straight).
            // ---------------------------------------------------------------
            int[] chainOf = new int[segments.Count];
            for (int i = 0; i < chainOf.Length; i++) chainOf[i] = -1;
            int chainCount = 0;

            for (int i = 0; i < segments.Count; i++)
            {
                if (chainOf[i] >= 0) continue;

                Queue<int> queue = new Queue<int>();
                queue.Enqueue(i);
                chainOf[i] = chainCount;

                while (queue.Count > 0)
                {
                    int cur = queue.Dequeue();
                    foreach (int sharedNode in new int[] { segments[cur].NodeId1, segments[cur].NodeId2 })
                    {
                        foreach (int neighbour in segsAtNode[sharedNode])
                        {
                            if (neighbour == cur || chainOf[neighbour] >= 0) continue;
                            if (!IsCollinearAtNode(model, segments[cur], segments[neighbour], sharedNode, toleranceDeg)) continue;

                            chainOf[neighbour] = chainCount;
                            queue.Enqueue(neighbour);
                        }
                    }
                }
                chainCount++;
            }

            // chainId -> the segment positions in it
            Dictionary<int, List<int>> chainMembers = new Dictionary<int, List<int>>();
            for (int i = 0; i < segments.Count; i++)
            {
                List<int> bucket;
                if (!chainMembers.TryGetValue(chainOf[i], out bucket)) { bucket = new List<int>(); chainMembers[chainOf[i]] = bucket; }
                bucket.Add(i);
            }

            // ---------------------------------------------------------------
            // 2. Walk each chain end-to-end into an ordered LogicalEdge.
            // ---------------------------------------------------------------
            foreach (var kvp in chainMembers)
            {
                List<int> members = kvp.Value;

                // Free ends of the chain: nodes that only one of its segments touches.
                Dictionary<int, int> nodeUse = new Dictionary<int, int>();
                foreach (int m in members)
                {
                    Bump(nodeUse, segments[m].NodeId1);
                    Bump(nodeUse, segments[m].NodeId2);
                }
                List<int> freeEnds = new List<int>();
                foreach (var nu in nodeUse) if (nu.Value == 1) freeEnds.Add(nu.Key);

                if (members.Count >= 2 && freeEnds.Count != 2)
                {
                    notes.Add(string.Format(
                        "Edge chain of {0} segment(s) is a loop or branches ({1} free end(s)); its segments were kept separate.",
                        members.Count, freeEnds.Count));
                    foreach (int m in members) edges.Add(SingleSegmentEdge(model, segments[m], frame));
                    continue;
                }

                if (members.Count == 1)
                {
                    edges.Add(SingleSegmentEdge(model, segments[members[0]], frame));
                    continue;
                }

                // Ordered walk from one free end to the other.
                List<ResolvedLine> ordered;
                int endNode;
                if (!WalkChain(segments, members, freeEnds[0], out ordered, out endNode))
                {
                    notes.Add(string.Format("Edge chain of {0} segment(s) could not be walked end-to-end; its segments were kept separate.", members.Count));
                    foreach (int m in members) edges.Add(SingleSegmentEdge(model, segments[m], frame));
                    continue;
                }

                LogicalEdge edge = new LogicalEdge { NodeA = freeEnds[0], NodeB = endNode, IsSimpleRun = true };
                double length = 0.0;
                foreach (ResolvedLine seg in ordered)
                {
                    edge.SegmentUids.Add(model.Lines.get_UID(seg.LineId));
                    length += Distance(GetNode(model, seg.NodeId1), GetNode(model, seg.NodeId2));
                }
                edge.Length = length;
                edge.AngleDeg = ChordAngleDeg(frame.Local(GetNode(model, edge.NodeA)), frame.Local(GetNode(model, edge.NodeB)));
                edges.Add(edge);
            }

            return edges;
        }

        // ------------------------------------------------------------------
        // Chain walking
        // ------------------------------------------------------------------

        /// <summary>
        /// Orders <paramref name="members"/> into a single run starting at
        /// <paramref name="startNode"/>. Returns false if the run does not cover
        /// every member (chain is not a simple path).
        /// </summary>
        private static bool WalkChain(List<ResolvedLine> segments, List<int> members, int startNode, out List<ResolvedLine> ordered, out int endNode)
        {
            ordered = new List<ResolvedLine>();
            endNode = startNode;

            HashSet<int> used = new HashSet<int>();
            int current = startNode;

            while (used.Count < members.Count)
            {
                int pick = -1;
                foreach (int m in members)
                {
                    if (used.Contains(m)) continue;
                    if (segments[m].NodeId1 == current || segments[m].NodeId2 == current) { pick = m; break; }
                }
                if (pick < 0) break;

                used.Add(pick);
                ResolvedLine seg = segments[pick];
                // Orient the stored copy so NodeId1 == the node we arrived on.
                if (seg.NodeId1 != current)
                {
                    int t = seg.NodeId1; seg.NodeId1 = seg.NodeId2; seg.NodeId2 = t;
                }
                ordered.Add(seg);
                current = seg.NodeId2;
            }

            endNode = current;
            return used.Count == members.Count;
        }

        private static LogicalEdge SingleSegmentEdge(IAxisVMModel model, ResolvedLine seg, PlaneFrame frame)
        {
            AxisVM.RNode a = GetNode(model, seg.NodeId1);
            AxisVM.RNode b = GetNode(model, seg.NodeId2);
            LogicalEdge edge = new LogicalEdge
            {
                NodeA = seg.NodeId1,
                NodeB = seg.NodeId2,
                AngleDeg = ChordAngleDeg(frame.Local(a), frame.Local(b)),
                Length = Distance(a, b),
                IsSimpleRun = true
            };
            edge.SegmentUids.Add(model.Lines.get_UID(seg.LineId));
            return edge;
        }

        // ------------------------------------------------------------------
        // Geometry
        // ------------------------------------------------------------------

        /// <summary>
        /// True when the two segments meeting at <paramref name="sharedNode"/> bend
        /// by no more than <paramref name="toleranceDeg"/>. The bend is the smaller
        /// of (angle, 180 - angle) between the two directions pointing away from the
        /// shared node, so a segment's direction of definition does not matter. This
        /// is the exact test used by EndPinAssignFunction.IsContinuousStrict.
        /// </summary>
        private static bool IsCollinearAtNode(IAxisVMModel model, ResolvedLine a, ResolvedLine b, int sharedNode, double toleranceDeg)
        {
            double ax, ay, az;
            double bx, by, bz;
            if (!DirectionAway(model, a, sharedNode, out ax, out ay, out az)) return false;
            if (!DirectionAway(model, b, sharedNode, out bx, out by, out bz)) return false;

            double dot = ax * bx + ay * by + az * bz;
            if (dot < -1.0) dot = -1.0;
            if (dot > 1.0) dot = 1.0;

            double angleDeg = Math.Acos(dot) * 180.0 / Math.PI;
            double smaller = Math.Min(angleDeg, 180.0 - angleDeg);
            return smaller <= toleranceDeg + 1e-5;
        }

        /// <summary>Unit vector of a segment pointing away from the shared node.</summary>
        private static bool DirectionAway(IAxisVMModel model, ResolvedLine seg, int sharedNode, out double x, out double y, out double z)
        {
            int otherNode = (seg.NodeId1 == sharedNode) ? seg.NodeId2 : seg.NodeId1;
            AxisVM.RNode p0 = GetNode(model, sharedNode);
            AxisVM.RNode p1 = GetNode(model, otherNode);

            x = p1.x - p0.x;
            y = p1.y - p0.y;
            z = p1.z - p0.z;

            double len = Math.Sqrt(x * x + y * y + z * z);
            if (len < 1e-9) { x = y = z = 0; return false; }

            x /= len; y /= len; z /= len;
            return true;
        }

        internal static double ChordAngleDeg(AxisVM.RNode a, AxisVM.RNode b)
        {
            return Math.Atan2(b.y - a.y, b.x - a.x) * 180.0 / Math.PI;
        }

        internal static double Distance(AxisVM.RNode a, AxisVM.RNode b)
        {
            double dx = b.x - a.x, dy = b.y - a.y, dz = b.z - a.z;
            return Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        internal static AxisVM.RNode GetNode(IAxisVMModel model, int nodeId)
        {
            AxisVM.RNode n = new AxisVM.RNode();
            model.Nodes.GetNode(nodeId, ref n);
            return n;
        }

        // ------------------------------------------------------------------
        // Small dictionary helpers
        // ------------------------------------------------------------------

        private static void AddAt(Dictionary<int, List<int>> map, int key, int value)
        {
            List<int> bucket;
            if (!map.TryGetValue(key, out bucket)) { bucket = new List<int>(); map[key] = bucket; }
            bucket.Add(value);
        }

        private static void Bump(Dictionary<int, int> counts, int key)
        {
            int n;
            counts.TryGetValue(key, out n);
            counts[key] = n + 1;
        }
    }
}
