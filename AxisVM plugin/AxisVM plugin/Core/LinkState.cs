using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using AxisVM;

namespace AxisVM_plugin.Core
{
    /// <summary>
    /// Attachments and per-entity state of the live link.
    ///
    /// Attachments (all UTF-8 text):
    ///   RhinoGuid    - the Rhino object(s) an entity stands for; ";"-joined when curves overlap on one line.
    ///   RhinoLink    - the link/export file name an import of which created the entity (see AxisModelBuilder.Link).
    ///   RhinoAdopted - "file|guid;guid": an entity drawn in AxisVM that "Send to Rhino" handed over, and the
    ///                  Rhino object(s) it became. It is replaced only once Rhino holds those objects.
    ///   RhinoState   - the entity as it was when the link last brought it in line with Rhino: "geometry|type|
    ///                  start section|end section|material" for lines, "geometry|type|thickness|material" for
    ///                  domains, "geometry" for nodes. "Send to Rhino" compares against it field by field, so only
    ///                  what was changed in AxisVM goes back - never what AxisVM normalised on import (a Beam
    ///                  on a slab edge that became a Rib, a substituted section).
    ///   RhinoLines, RhinoPiece - see "Marks that survive a mesh" below.
    /// </summary>
    public static class LinkState
    {
        public const string Guid = "RhinoGuid";
        public const string Link = "RhinoLink";
        public const string Adopted = "RhinoAdopted";
        public const string State = "RhinoState";

        // ==================================================================
        // Attachments
        // ==================================================================

        public static string Read(AxisVMAttachments attachments, string name, int itemIndex)
        {
            if (attachments == null) return null;
            MarkIndex x = IndexOf(attachments, name); string text = null;
            if (x != null) { if (x.Texts.TryGetValue(itemIndex, out text)) return text; if (!x.MayHave(attachments, name, itemIndex)) return null; }
            try
            {
                Array data;
                if (attachments.GetData(name, itemIndex, out data) <= 0 || data == null || data.Length == 0) return null;
                byte[] bytes = new byte[data.Length];
                int k = 0;
                foreach (object b in data) bytes[k++] = Convert.ToByte(b);
                text = Encoding.UTF8.GetString(bytes);
            }
            catch { return null; }
            if (x != null) x.Texts[itemIndex] = text;
            return text;
        }

        // One read of an attachment takes AxisVM about 5 ms: ten minutes for the lines of a meshed building. Which items carry
        // one is a single call. While the read cache is open, Read asks for that after a few reads of the same attachment
        // and skips the items without. An index may name items that lost theirs since: those are read, and give nothing.
        // It also keeps the texts it read or wrote. Everything that changes a mark goes through Write and Remove.
        internal sealed class MarkIndex
        {
            private int asks; private bool asked;
            public HashSet<int> Items; public readonly Dictionary<int, string> Texts = new Dictionary<int, string>();
            public bool MayHave(AxisVMAttachments a, string name, int item)
            {
                if (!asked) { if (++asks < 20) return true; asked = true; Items = Having(a, name); }
                return Items == null || Items.Contains(item);
            }
        }
        private static Dictionary<KeyValuePair<AxisVMAttachments, string>, MarkIndex> marked;

        private static MarkIndex IndexOf(AxisVMAttachments a, string name)
        {
            if (marked == null) return null;
            KeyValuePair<AxisVMAttachments, string> key = new KeyValuePair<AxisVMAttachments, string>(a, name); MarkIndex x;
            if (!marked.TryGetValue(key, out x)) marked[key] = x = new MarkIndex();
            return x;
        }

        /// <summary>The item's text changes: no index may answer with the old one, also not one of the same marks reached through another object.</summary>
        private static void Forget(string name, int item)
        {
            if (marked != null) foreach (KeyValuePair<KeyValuePair<AxisVMAttachments, string>, MarkIndex> kv in marked)
                    if (kv.Key.Value == name) { kv.Value.Texts.Remove(item); if (kv.Value.Items != null) kv.Value.Items.Add(item); }
        }

        /// <summary>Takes one attachment away.</summary>
        public static void Remove(AxisVMAttachments attachments, string name, int itemIndex)
        {
            Forget(name, itemIndex);
            try { attachments.Delete(name, itemIndex); } catch { }
        }

        /// <summary>The marks read and written since BeginCache, to hand to a BeginCache that follows with no change of the model in between.</summary>
        internal static Dictionary<KeyValuePair<AxisVMAttachments, string>, MarkIndex> KnownMarks { get { return marked; } }

        /// <summary>The items that carry one of these attachments, in one call each; null when AxisVM does not say (then any may).</summary>
        public static HashSet<int> Having(AxisVMAttachments a, params string[] names)
        {
            HashSet<int> all = new HashSet<int>();
            if (a == null) return all;
            foreach (string name in names)
                try { Array ids; int n = a.GetIndexesByName(name, out ids); if (n < 0 || (n > 0 && ids == null)) return null; all.UnionWith(IntList(ids)); } catch { return null; }
            return all;
        }

        /// <summary>The items 1 to count that may carry one of these attachments, in order.</summary>
        public static List<int> With(AxisVMAttachments a, int count, params string[] names)
        {
            HashSet<int> have = Having(a, names); List<int> list = new List<int>();
            for (int i = 1; i <= count; i++) if (have == null || have.Contains(i)) list.Add(i);
            return list;
        }

        /// <summary>Writes (or replaces) one attachment.</summary>
        public static bool Write(AxisVMAttachments attachments, string name, int itemIndex, string text)
        {
            if (attachments == null) return false;
            MarkIndex x = IndexOf(attachments, name); bool had = x == null || x.MayHave(attachments, name, itemIndex);
            Forget(name, itemIndex);
            try
            {
                if (had) try { attachments.Delete(name, itemIndex); } catch { }
                byte[] payload = Encoding.UTF8.GetBytes(text ?? "");
                Array data = Array.CreateInstance(typeof(byte), new[] { payload.Length }, new[] { 1 });
                for (int i = 0; i < payload.Length; i++) data.SetValue(payload[i], i + 1);
                if (attachments.AddData(name, itemIndex, data) <= 0) return false;
                if (x != null && !string.IsNullOrEmpty(text)) x.Texts[itemIndex] = text;
                return true;
            }
            catch { return false; }
        }

        public static List<string> Guids(AxisVMAttachments attachments, int itemIndex)
        {
            return SplitGuids(Read(attachments, Guid, itemIndex));
        }

        public static List<string> SplitGuids(string text)
        {
            List<string> list = new List<string>();
            if (string.IsNullOrEmpty(text)) return list;
            foreach (string g in text.Split(';'))
                if (g.Trim().Length > 0 && !list.Contains(g.Trim())) list.Add(g.Trim());
            return list;
        }

        /// <summary>RhinoAdopted -> (file key, owner guids); null when the entity is not adopted.</summary>
        public static string AdoptedKey(string adopted, out List<string> owners)
        {
            owners = new List<string>();
            if (string.IsNullOrEmpty(adopted)) return null;
            int bar = adopted.IndexOf('|');
            if (bar < 0) return adopted;
            owners = SplitGuids(adopted.Substring(bar + 1));
            return adopted.Substring(0, bar);
        }

        // ==================================================================
        // Reading the model
        // ==================================================================

        // ---- read cache ----------------------------------------------------------------------------------
        // "Send to Rhino" reads every node, line and line property many times. Between BeginCache and EndCache those reads
        // come from a few bulk calls made once (nothing in the model's geometry or properties changes during a send -
        // only attachments are written), which turns tens of thousands of COM calls into a handful.

        private static IAxisVMModel cached;
        private static Dictionary<int, double[]> nodeCache;
        private static Dictionary<int, int[]> lineNodeCache;
        private static Dictionary<int, bool> arcCache;
        private static Dictionary<int, RLineAttr> attrCache;
        private static Dictionary<int, string> sectionCache, materialCache;

        public static void BeginCache(IAxisVMModel model) { BeginCache(model, null); }

        internal static void BeginCache(IAxisVMModel model, Dictionary<KeyValuePair<AxisVMAttachments, string>, MarkIndex> known)
        {
            EndCache();
            nodeCache = new Dictionary<int, double[]>();
            lineNodeCache = new Dictionary<int, int[]>();
            arcCache = new Dictionary<int, bool>();
            attrCache = new Dictionary<int, RLineAttr>();
            sectionCache = new Dictionary<int, string>();
            materialCache = new Dictionary<int, string>();
            try
            {
                int n = model.Nodes.Count;
                if (n > 0)
                {
                    Array coords;
                    if (model.Nodes.BulkGetCoord(Ids(n), out coords) > 0 && coords != null)
                    {
                        int lo = coords.GetLowerBound(0);
                        for (int i = 0; i < coords.Length && i < n; i++)
                        {
                            RPoint3d p = (RPoint3d)coords.GetValue(lo + i);
                            nodeCache[i + 1] = new[] { p.x, p.y, p.z };
                        }
                    }
                }
            }
            catch { nodeCache.Clear(); }
            try
            {
                int n = model.Lines.Count;
                if (n > 0)
                {
                    Array data, attrs;
                    if (model.Lines.BulkGetLineData(Ids(n), out data) > 0 && data != null)
                    {
                        int lo = data.GetLowerBound(0);
                        for (int i = 0; i < data.Length && i < n; i++)
                        {
                            RLineData d = (RLineData)data.GetValue(lo + i);
                            lineNodeCache[i + 1] = new[] { d.NodeId1, d.NodeId2 };
                            arcCache[i + 1] = d.GeomType == ELineGeomType.lgtCircleArc;
                        }
                    }
                    if (model.Lines.BulkGetAttr(Ids(n), out attrs) > 0 && attrs != null)
                    {
                        int lo = attrs.GetLowerBound(0);
                        for (int i = 0; i < attrs.Length && i < n; i++) attrCache[i + 1] = (RLineAttr)attrs.GetValue(lo + i);
                    }
                }
            }
            catch { lineNodeCache.Clear(); arcCache.Clear(); attrCache.Clear(); }
            marked = known ?? new Dictionary<KeyValuePair<AxisVMAttachments, string>, MarkIndex>();
            cached = model;
        }

        private static AxisVMAttachments lineMarks; private static IAxisVMDomains domainList; private static Dictionary<int, DomainData> domainCache;
        private sealed class DomainData { public List<int> Contour; public List<List<int>> Holes; public RSurfaceAttr Attr; public bool HasAttr, AttrRead; }
        /// <summary>After BeginCache, for work that does not change any domain: every contour, opening and thickness is asked once.</summary>
        internal static void HoldDomains() { if (cached != null && domainCache == null) domainCache = new Dictionary<int, DomainData>(); }
        private static IAxisVMDomain Domain(IAxisVMModel model, int id) { return cached == model ? (domainList ?? (domainList = model.Domains)).Item[id] : model.Domains.Item[id]; }
        private static DomainData Held(IAxisVMModel model, int id) { if (cached != model || domainCache == null) return null; DomainData d; if (!domainCache.TryGetValue(id, out d)) domainCache[id] = d = new DomainData(); return d; }

        /// <summary>What BeginCache read, to be used again for the same unchanged model.</summary>
        internal sealed class Kept
        {
            internal IAxisVMModel Model; internal Dictionary<int, double[]> Nodes; internal Dictionary<int, int[]> LineNodes; internal Dictionary<int, bool> Arcs; internal Dictionary<int, RLineAttr> Attrs; internal object Slabs; internal IAxisVMDomains List;
            internal Dictionary<int, string> Sections, Materials; internal Dictionary<KeyValuePair<AxisVMAttachments, string>, MarkIndex> Marks;
        }
        internal static Kept Keep() { return cached == null ? null : new Kept { Model = cached, Nodes = nodeCache, LineNodes = lineNodeCache, Arcs = arcCache, Attrs = attrCache, Sections = sectionCache, Materials = materialCache, Marks = marked, Slabs = domainCache, List = domainList }; }
        internal static void Use(Kept k) { nodeCache = k.Nodes; lineNodeCache = k.LineNodes; arcCache = k.Arcs; attrCache = k.Attrs; sectionCache = k.Sections; materialCache = k.Materials; marked = k.Marks; domainCache = (Dictionary<int, DomainData>)k.Slabs; domainList = k.List; cached = k.Model; }

        public static bool Cached { get { return cached != null; } }

        public static void EndCache()
        {
            cached = null; marked = null; domainCache = null; domainList = null; lineMarks = null;
            nodeCache = null; lineNodeCache = null; arcCache = null; attrCache = null; sectionCache = null; materialCache = null;
        }

        private static Array Ids(int count)
        {
            Array ids = Array.CreateInstance(typeof(int), new[] { count }, new[] { 1 });
            for (int i = 1; i <= count; i++) ids.SetValue(i, i);
            return ids;
        }

        public static double[] NodeXyz(IAxisVMModel model, int nodeId)
        {
            if (nodeId <= 0) return null;
            double[] hit;
            if (cached == model && nodeCache != null && nodeCache.TryGetValue(nodeId, out hit)) return hit;
            try
            {
                RPoint3d p = new RPoint3d();
                if (model.Nodes.GetNodeCoord(nodeId, ref p) <= 0) return null;
                return new[] { p.x, p.y, p.z };
            }
            catch { return null; }
        }

        public static bool TryLineAttr(IAxisVMModel model, int lineId, out RLineAttr attr)
        {
            attr = new RLineAttr();
            if (cached == model && attrCache != null && attrCache.TryGetValue(lineId, out attr)) return true;
            try
            {
                Array ids = Array.CreateInstance(typeof(int), new[] { 1 }, new[] { 1 });
                ids.SetValue(lineId, 1);
                Array got;
                model.Lines.BulkGetAttr(ids, out got);
                if (got == null || got.Length < 1) return false;
                attr = (RLineAttr)got.GetValue(got.GetLowerBound(0));
                return true;
            }
            catch { return false; }
        }

        public static string SectionName(IAxisVMModel model, int index)
        {
            if (index <= 0) return "";
            string hit;
            if (cached == model && sectionCache != null && sectionCache.TryGetValue(index, out hit)) return hit;
            try { hit = (model.CrossSections.Item[index].Name ?? "").Trim(); } catch { hit = ""; }
            if (cached == model && sectionCache != null) sectionCache[index] = hit;
            return hit;
        }

        public static string MaterialName(IAxisVMModel model, int index)
        {
            if (index <= 0) return "";
            string hit;
            if (cached == model && materialCache != null && materialCache.TryGetValue(index, out hit)) return hit;
            try { hit = (model.Materials.Item[index].Name ?? "").Trim(); } catch { hit = ""; }
            if (cached == model && materialCache != null) materialCache[index] = hit;
            return hit;
        }

        /// <summary>Ax_Type spelling of an AxisVM line type ("" for types the link does not carry).</summary>
        public static string LineTypeName(ELineType t)
        {
            switch (t)
            {
                case ELineType.ltBeam: return "Beam";
                case ELineType.ltRib: return "Rib";
                case ELineType.ltTruss: return "Truss";
                case ELineType.ltSpring: return "Spring";
                case ELineType.ltNNLink: return "NodeLink";
                default: return "";
            }
        }

        public static string SurfaceTypeName(ESurfaceType t)
        {
            switch (t)
            {
                case ESurfaceType.stPlate: return "Plate";
                case ESurfaceType.stMembraneStress: return "Membrane";
                default: return "Shell";
            }
        }

        public static bool IsArc(IAxisVMModel model, int lineId)
        {
            bool hit;
            if (cached == model && arcCache != null && arcCache.TryGetValue(lineId, out hit)) return hit;
            try { return model.Lines.Item[lineId].GeomType == ELineGeomType.lgtCircleArc; } catch { return false; }
        }

        /// <summary>
        /// The middle of an arc line, from its own centre, normal and sweep (IAxisVMLine.GetMidPoint returns
        /// (0,0,0) for arcs in AxisVM 18 r1o). Null when it cannot be read.
        /// </summary>
        public static double[] ArcMid(IAxisVMModel model, int lineId) { return ArcPoint(model, lineId, 0.5); }

        /// <summary>The point at a share (0 = start, 1 = end) of an arc line. Null when it cannot be read.</summary>
        public static double[] ArcPoint(IAxisVMModel model, int lineId, double share)
        {
            try
            {
                IAxisVMLine line = model.Lines.Item[lineId];
                RLineGeomData g = new RLineGeomData();
                line.GetGeomData(ref g);
                double[] start = NodeXyz(model, Math.Abs(line.StartNode));
                if (start == null) return null;

                double[] c = { g.CircleArc.Center.x, g.CircleArc.Center.y, g.CircleArc.Center.z };
                double[] n = { g.CircleArc.NormalVector.x, g.CircleArc.NormalVector.y, g.CircleArc.NormalVector.z };
                double len = Math.Sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]);
                if (len < 1e-12) return null;
                n = new[] { n[0] / len, n[1] / len, n[2] / len };

                // Rodrigues: the start point turned by that share of the sweep about n.
                double[] v = { start[0] - c[0], start[1] - c[1], start[2] - c[2] };
                double turn = g.CircleArc.Alfa * share, cos = Math.Cos(turn), sin = Math.Sin(turn);
                double[] nv = { n[1] * v[2] - n[2] * v[1], n[2] * v[0] - n[0] * v[2], n[0] * v[1] - n[1] * v[0] };
                double nd = n[0] * v[0] + n[1] * v[1] + n[2] * v[2];
                return new[]
                {
                    c[0] + v[0] * cos + nv[0] * sin + n[0] * nd * (1 - cos),
                    c[1] + v[1] * cos + nv[1] * sin + n[1] * nd * (1 - cos),
                    c[2] + v[2] * cos + nv[2] * sin + n[2] * nd * (1 - cos)
                };
            }
            catch { return null; }
        }

        public static int[] LineNodes(IAxisVMModel model, int lineId)
        {
            int[] hit;
            if (cached == model && lineNodeCache != null && lineNodeCache.TryGetValue(lineId, out hit)) return hit;
            try
            {
                IAxisVMLine ln = model.Lines.Item[lineId];
                return new[] { ln.StartNode, ln.EndNode };
            }
            catch { return null; }
        }

        public static List<int> IntList(Array a)
        {
            List<int> list = new List<int>();
            if (a == null) return list;
            foreach (object o in a) list.Add(Convert.ToInt32(o));
            return list;
        }

        public static List<int> ContourLines(IAxisVMModel model, int domainId)
        {
            DomainData held = Held(model, domainId); if (held != null && held.Contour != null) return new List<int>(held.Contour);
            try { List<int> lines = IntList(Domain(model, domainId).ContourLines); if (held != null) held.Contour = new List<int>(lines); return lines; } catch { return new List<int>(); }
        }

        public static List<List<int>> HoleLines(IAxisVMModel model, int domainId)
        {
            List<List<int>> holes = new List<List<int>>(); DomainData held = Held(model, domainId); if (held != null && held.Holes != null) return held.Holes.Select(h => new List<int>(h)).ToList();
            try
            {
                IAxisVMDomain d = Domain(model, domainId);
                int n = d.HoleCount;
                for (int h = 1; h <= n; h++) holes.Add(IntList(d.HoleLines[h]));
                if (held != null) held.Holes = holes.Select(h => new List<int>(h)).ToList();
            }
            catch { }
            return holes;
        }

        public static bool TrySurfaceAttr(IAxisVMModel model, int domainId, out RSurfaceAttr attr)
        {
            attr = new RSurfaceAttr(); DomainData held = Held(model, domainId); if (held != null && held.AttrRead) { attr = held.Attr; return held.HasAttr; }
            try { bool ok = Domain(model, domainId).GetSurfaceAttr(ref attr) > 0; if (held != null) { held.Attr = attr; held.HasAttr = ok; held.AttrRead = true; } return ok; } catch { return false; }
        }

        // ==================================================================
        // State strings
        // ==================================================================

        private static string F(double[] p)
        {
            if (p == null) return "?";
            return string.Format(CultureInfo.InvariantCulture, "{0:0.0000},{1:0.0000},{2:0.0000}", p[0], p[1], p[2]);
        }

        public static string NodeState(IAxisVMModel model, int nodeId)
        {
            return F(NodeXyz(model, nodeId));
        }

        /// <summary>Line: "x,y,z;x,y,z[;arc]|type|start section|end section|material" (0.1 mm).</summary>
        public static string LineState(IAxisVMModel model, int lineId)
        {
            int[] n = LineNodes(model, lineId);
            string geom = n == null ? "?" : EndPair(F(NodeXyz(model, n[0])), F(NodeXyz(model, n[1])));
            if (IsArc(model, lineId)) geom += ";arc " + F(ArcMid(model, lineId));

            RLineAttr a;
            if (!TryLineAttr(model, lineId, out a)) return geom + "||||";
            string type = LineTypeName(a.LineType);
            if (type.Length == 0) type = "other" + (int)a.LineType;
            return string.Join("|", geom, type, SectionName(model, a.StartCrossSectionIndex), SectionName(model, a.EndCrossSectionIndex), MaterialName(model, a.MaterialIndex));
        }

        /// <summary>
        /// A line's two end points in a fixed order. The end order is not geometry: LineNodes gives the definition order
        /// from the bulk cache but the local-x order (which the import flips to follow the Rhino curve) otherwise.
        /// </summary>
        private static string EndPair(string a, string b)
        {
            return string.CompareOrdinal(a, b) <= 0 ? a + ";" + b : b + ";" + a;
        }

        /// <summary>The geometry field of a line state with its end points in fixed order (also for baselines written before that).</summary>
        public static string LineGeom(string geomField)
        {
            if (string.IsNullOrEmpty(geomField)) return geomField ?? "";
            string[] p = geomField.Split(';');
            if (p.Length < 2) return geomField;
            string rest = p.Length > 2 ? ";" + string.Join(";", p, 2, p.Length - 2) : "";
            return EndPair(p[0], p[1]) + rest;
        }

        /// <summary>
        /// The sorted end-point pairs of some lines: the shape of a domain or load panel outline, order independent. The
        /// pieces a mesh made of one line are that line.
        /// </summary>
        public static string SegmentsState(IAxisVMModel model, List<int> lines)
        {
            List<string> segs = new List<string>();
            foreach (int[] n in JoinedEnds(model, lines))
            {
                string a = F(NodeXyz(model, n[0])), b = F(NodeXyz(model, n[1]));
                segs.Add(string.CompareOrdinal(a, b) < 0 ? a + ">" + b : b + ">" + a);
            }
            segs.Sort(StringComparer.Ordinal);
            return string.Join(";", segs);
        }

        /// <summary>
        /// The lines on the contours and openings of the domains that came from Rhino. Meshing splits such an edge, and the new
        /// pieces carry no mark; a load panel along that edge is still Rhino's own.
        /// </summary>
        public static HashSet<int> EdgesOfLinkedDomains(IAxisVMModel model, Func<int, bool> linked)
        {
            HashSet<int> edges = new HashSet<int>();
            int n; try { n = model.Domains.Count; } catch { return edges; }
            for (int i = 1; i <= n; i++)
            {
                if (!linked(i)) continue;
                edges.UnionWith(ContourLines(model, i));
                foreach (List<int> hole in HoleLines(model, i)) edges.UnionWith(hole);
            }
            return edges;
        }

        /// <summary>The corners of a load panel drawn as a free polygon (no lines behind it), in order; null when unreadable.</summary>
        public static List<double[]> PanelPolygon(IAxisVMModel model, int panel)
        {
            try
            {
                AxisVMLines3d poly;
                model.LoadPanels.Item[panel].GetContourPolygon(out poly);
                if (poly == null || poly.Count < 3) return null;
                List<double[]> pts = new List<double[]>();
                for (int k = 1; k <= poly.Count; k++)
                {
                    RLine3d l = new RLine3d();
                    poly.GetItem(k, ref l);
                    pts.Add(new[] { l.P1.x, l.P1.y, l.P1.z });
                }
                return pts;
            }
            catch { return null; }
        }

        /// <summary>The outline of a polygon as its sorted edges - the identity of a polygon load panel (order independent).</summary>
        public static string PolygonState(List<double[]> pts)
        {
            List<string> segs = new List<string>();
            for (int i = 0; i < pts.Count; i++)
            {
                string a = F(pts[i]), b = F(pts[(i + 1) % pts.Count]);
                segs.Add(string.CompareOrdinal(a, b) < 0 ? a + ">" + b : b + ">" + a);
            }
            segs.Sort(StringComparer.Ordinal);
            return string.Join(";", segs);
        }

        /// <summary>Domain: "sorted contour/hole segments|type|thickness [m]|material".</summary>
        public static string DomainState(IAxisVMModel model, int domainId)
        {
            List<int> lines = ContourLines(model, domainId);
            foreach (List<int> h in HoleLines(model, domainId)) lines.AddRange(h);
            string segs = SegmentsState(model, lines);

            RSurfaceAttr s;
            if (!TrySurfaceAttr(model, domainId, out s)) return segs + "|||";
            return string.Join("|", segs, SurfaceTypeName(s.SurfaceType),
                s.Thickness.ToString("0.######", CultureInfo.InvariantCulture), MaterialName(model, s.MaterialId));
        }

        // ==================================================================
        // Marks that survive a mesh
        // ==================================================================
        // AxisVM replaces a line by new ones when a mesh (or another element's node) cuts it, and joins them again into yet
        // another line when the mesh is deleted. The new lines carry no attachments: the beam on a slab edge would look
        // deleted, with new ones in its place. The end nodes stay. So each marked line is also written down on its two end
        // nodes (RhinoLines), and RestoreMarks gives the marks back to the lines that now lie between them. RhinoPiece, on
        // the line, says which record it belongs to and how many pieces there were: "id|count".

        private const string RecordsName = "RhinoLines", PieceName = "RhinoPiece";
        private static readonly string[] Marks = { Guid, Link, Adopted, State, "RhinoExtras", "RhinoLoads", "RhinoPanel" };
        private const double OnLineTol = 5e-4;

        private sealed class LineRecord
        {
            public string Id;
            public int A, B;
            public string[] Values = new string[Marks.Length];
        }

        private static string Pack(LineRecord r)
        {
            string[] f = new string[Marks.Length + 1];
            f[0] = r.Id;
            for (int i = 0; i < Marks.Length; i++) f[i + 1] = r.Values[i] == null ? "" : "=" + r.Values[i];
            return string.Join("\u001f", f);
        }

        /// <summary>The records whose two end nodes are both still there, by id.</summary>
        private static Dictionary<string, LineRecord> ReadRecords(AxisVMAttachments na, int nodes)
        {
            Dictionary<string, LineRecord> all = new Dictionary<string, LineRecord>();
            foreach (int i in With(na, nodes, RecordsName))
            {
                string text = Read(na, RecordsName, i);
                if (string.IsNullOrEmpty(text)) continue;
                foreach (string rec in text.Split('\u001e'))
                {
                    string[] f = rec.Split('\u001f');
                    if (f.Length != Marks.Length + 1) continue;
                    LineRecord r;
                    if (all.TryGetValue(f[0], out r)) { r.B = i; continue; }
                    r = new LineRecord { Id = f[0], A = i };
                    for (int k = 0; k < Marks.Length; k++) r.Values[k] = f[k + 1].Length == 0 ? null : f[k + 1].Substring(1);
                    all[r.Id] = r;
                }
            }
            foreach (string id in new List<string>(all.Keys)) if (all[id].B == 0) all.Remove(id);
            return all;
        }

        private static string PieceOf(AxisVMAttachments la, int line, out int count)
        {
            count = 1;
            string t = Read(la, PieceName, line);
            if (string.IsNullOrEmpty(t)) return null;
            int bar = t.IndexOf('|');
            if (bar < 0 || !int.TryParse(t.Substring(bar + 1), out count)) { count = 1; return bar < 0 ? t : t.Substring(0, bar); }
            return t.Substring(0, bar);
        }

        /// <summary>
        /// How many lines the link built these from: the pieces a mesh made of one line count as one, and as none when some
        /// of them are gone (so the number differs from the one the last load wrote down).
        /// </summary>
        public static int BuiltCount(AxisVMAttachments la, List<int> lines)
        {
            int n = 0;
            Dictionary<string, int> left = new Dictionary<string, int>();
            foreach (int l in lines)
            {
                int count;
                string id = PieceOf(la, l, out count);
                if (id == null || count <= 1) { n++; continue; }
                int rest;
                left[id] = (left.TryGetValue(id, out rest) ? rest : count) - 1;
            }
            foreach (int rest in left.Values) if (rest == 0) n++;
            return n;
        }

        /// <summary>The end nodes of these lines; the pieces of one line, when all are there and none was moved, give one pair.</summary>
        private static List<int[]> JoinedEnds(IAxisVMModel model, List<int> lines)
        {
            List<int[]> res = new List<int[]>();
            Dictionary<string, List<int>> pieces = new Dictionary<string, List<int>>();
            Dictionary<string, int> counts = new Dictionary<string, int>();
            AxisVMAttachments la = null;
            try { la = cached == model ? lineMarks ?? (lineMarks = model.Lines.Attachments) : model.Lines.Attachments; } catch { }   // one object: what was read is remembered per object
            foreach (int l in lines)
            {
                int count;
                string id = PieceOf(la, l, out count);
                int[] n = LineNodes(model, l);
                if (n == null) continue;
                if (id == null || count <= 1) { res.Add(n); continue; }
                List<int> list;
                if (!pieces.TryGetValue(id, out list)) { list = new List<int>(); pieces[id] = list; }
                list.Add(l);
                counts[id] = count;
            }
            foreach (KeyValuePair<string, List<int>> kv in pieces)
            {
                HashSet<int> ends = new HashSet<int>();   // the nodes only one piece ends on
                bool whole = kv.Value.Count == counts[kv.Key];
                foreach (int l in kv.Value)
                {
                    string then = Read(la, State, l);
                    whole = whole && then != null && LineGeom(then.Split('|')[0]) == LineGeom(LineState(model, l).Split('|')[0]);
                    foreach (int n in LineNodes(model, l)) if (!ends.Add(Math.Abs(n))) ends.Remove(Math.Abs(n));
                }
                if (whole && ends.Count == 2) res.Add(new List<int>(ends).ToArray());
                else foreach (int l in kv.Value) res.Add(LineNodes(model, l));
            }
            return res;
        }

        /// <summary>Writes every marked line down on its two end nodes. After each load and send.</summary>
        public static void RememberLines(IAxisVMModel model) { RememberLines(model, null); }

        internal static void RememberLines(IAxisVMModel model, Dictionary<KeyValuePair<AxisVMAttachments, string>, MarkIndex> known)
        {
            BeginCache(model, known);
            try
            {
                AxisVMAttachments la = model.Lines.Attachments, na = model.Nodes.Attachments;
                int nodes = model.Nodes.Count, lines = model.Lines.Count;
                Dictionary<string, LineRecord> old = ReadRecords(na, nodes);
                Dictionary<string, LineRecord> now = new Dictionary<string, LineRecord>();
                for (int l = 1; l <= lines; l++)
                {
                    if (Read(la, Guid, l) == null && Read(la, Link, l) == null) continue;
                    int[] ends = LineNodes(model, l);
                    if (ends == null) continue;
                    int count;
                    string id = PieceOf(la, l, out count);
                    LineRecord r, was;
                    if (id != null && now.TryGetValue(id, out r))
                    {
                        if (count <= 1) id = null;   // a copy of a line, made in AxisVM with its marks
                        else
                        {
                            // An id only some of the pieces have (an edge hinge along a part) is not the whole line's.
                            List<string> here = Guids(la, l), all = SplitGuids(r.Values[0]);
                            all.RemoveAll(g => !here.Contains(g));
                            r.Values[0] = string.Join(";", all);
                            continue;
                        }
                    }
                    bool piece = id != null && count > 1 && old.TryGetValue(id, out was);
                    if (id == null || (count > 1 && !piece))
                    {
                        id = System.Guid.NewGuid().ToString("N").Substring(0, 12);
                        Write(la, PieceName, l, id + "|1");
                    }
                    r = new LineRecord { Id = id, A = Math.Abs(ends[0]), B = Math.Abs(ends[1]) };
                    for (int k = 0; k < Marks.Length; k++) r.Values[k] = Read(la, Marks[k], l);
                    if (r.Values[3] == null) r.Values[3] = LineState(model, l);   // a slab edge: its pieces need the shape too
                    if (piece)
                    {
                        was = old[id];
                        r.A = was.A; r.B = was.B;
                        // The piece's own geometry is not the line's.
                        string s = was.Values[3], t = r.Values[3];
                        if (s != null && t != null && s.IndexOf('|') >= 0 && t.IndexOf('|') >= 0)
                            r.Values[3] = s.Substring(0, s.IndexOf('|')) + t.Substring(t.IndexOf('|'));
                    }
                    now[id] = r;
                }

                Dictionary<int, List<string>> byNode = new Dictionary<int, List<string>>();
                foreach (LineRecord r in now.Values)
                    foreach (int n in new[] { r.A, r.B })
                    {
                        List<string> list;
                        if (!byNode.TryGetValue(n, out list)) { list = new List<string>(); byNode[n] = list; }
                        list.Add(Pack(r));
                    }
                for (int n = 1; n <= nodes; n++)
                {
                    List<string> list;
                    string text = byNode.TryGetValue(n, out list) ? string.Join("\u001e", list) : null, before = Read(na, RecordsName, n);
                    if (text == before) continue;
                    if (text != null) Write(na, RecordsName, n, text);
                    else Remove(na, RecordsName, n);
                }
            }
            catch { }   // the link works without it; only a mesh would then cost the marks
            finally { EndCache(); }
        }

        /// <summary>
        /// Gives the marks back to the lines AxisVM made of a marked one (a mesh cut it, or joined its pieces again). Before
        /// anything reads the marks. Writes attachments only; returns how many lines got theirs back.
        /// </summary>
        public static int RestoreMarks(IAxisVMModel model)
        {
            int restored = 0;
            BeginCache(model);
            try
            {
                AxisVMAttachments la = model.Lines.Attachments, na = model.Nodes.Attachments;
                Dictionary<string, LineRecord> records = ReadRecords(na, model.Nodes.Count);
                if (records.Count == 0) return 0;

                int lines = model.Lines.Count;
                Dictionary<int, List<int>> at = new Dictionary<int, List<int>>();
                Dictionary<string, List<int>> carriers = new Dictionary<string, List<int>>();
                HashSet<int> marked = new HashSet<int>();
                for (int l = 1; l <= lines; l++)
                {
                    int[] ends = LineNodes(model, l);
                    if (ends == null) continue;
                    foreach (int e in ends)
                    {
                        List<int> list;
                        if (!at.TryGetValue(Math.Abs(e), out list)) { list = new List<int>(); at[Math.Abs(e)] = list; }
                        list.Add(l);
                    }
                    int count;
                    string id = PieceOf(la, l, out count);
                    if (id != null)
                    {
                        List<int> list;
                        if (!carriers.TryGetValue(id, out list)) { list = new List<int>(); carriers[id] = list; }
                        list.Add(l);
                    }
                    if (id != null || Read(la, Guid, l) != null) marked.Add(l);
                }

                foreach (LineRecord r in records.Values)
                {
                    List<int> own;
                    if (!carriers.TryGetValue(r.Id, out own)) own = new List<int>();
                    int was = 0;
                    if (own.Count > 0) { PieceOf(la, own[0], out was); if (own.Count == was) continue; }   // all there

                    double[] a = NodeXyz(model, r.A), b = NodeXyz(model, r.B);
                    string geom = (r.Values[3] ?? "").Split('|')[0];
                    Func<double[], bool> on = Between(a, b, geom);
                    if (on == null) continue;

                    // The line itself was moved elsewhere: what lies between its old nodes now is something else.
                    bool moved = false;
                    foreach (int l in own) { int[] e = LineNodes(model, l); if (!on(NodeXyz(model, e[0])) || !on(NodeXyz(model, e[1]))) moved = true; }
                    if (moved) continue;

                    List<int> pieces = new List<int>();
                    bool whole = Walk(model, r.A, r.B, at, on, l => !marked.Contains(l) || own.Contains(l), pieces);
                    if (!whole) Walk(model, r.B, r.A, at, on, l => !marked.Contains(l) || own.Contains(l), pieces);
                    if (pieces.Count == 0) continue;

                    bool same = whole && LineGeom(geom).StartsWith(EndPair(F(a), F(b)), StringComparison.Ordinal);
                    string rest = r.Values[3] != null && r.Values[3].IndexOf('|') >= 0 ? r.Values[3].Substring(r.Values[3].IndexOf('|')) : null;
                    foreach (int l in pieces)
                    {
                        for (int k = 0; k < Marks.Length; k++)
                        {
                            if (r.Values[k] == null) continue;
                            // The baseline: each piece where it is when the line as a whole did not move, else the whole line's.
                            string v = k == 3 && same && rest != null ? LineState(model, l).Split('|')[0] + rest : r.Values[k];
                            Write(la, Marks[k], l, v);
                        }
                        Write(la, PieceName, l, r.Id + "|" + (whole ? pieces.Count : pieces.Count + 1));
                        marked.Add(l);
                        restored++;
                    }
                }
            }
            catch { }
            finally { EndCache(); }
            return restored;
        }

        /// <summary>Adds the lines reached from one node along the old line; true when the other end is reached.</summary>
        private static bool Walk(IAxisVMModel model, int from, int to, Dictionary<int, List<int>> at, Func<double[], bool> on, Func<int, bool> free, List<int> pieces)
        {
            HashSet<int> seen = new HashSet<int> { from };
            Queue<int> next = new Queue<int>();
            next.Enqueue(from);
            while (next.Count > 0)
            {
                int n = next.Dequeue();
                List<int> lines;
                if (n == to || !at.TryGetValue(n, out lines)) continue;
                foreach (int l in lines)
                {
                    if (pieces.Contains(l) || !free(l)) continue;
                    int[] e = LineNodes(model, l);
                    int other = Math.Abs(e[0]) == n ? Math.Abs(e[1]) : Math.Abs(e[0]);
                    if (other == n || !on(NodeXyz(model, other))) continue;
                    if (IsArc(model, l) && !on(ArcMid(model, l))) continue;
                    pieces.Add(l);
                    if (seen.Add(other)) next.Enqueue(other);
                }
            }
            return seen.Contains(to);
        }

        /// <summary>Tells whether a point lies on the old line between its end nodes (where they are now). Null when that cannot be said.</summary>
        private static Func<double[], bool> Between(double[] a, double[] b, string geom)
        {
            if (a == null || b == null) return null;
            double[] ab = Sub(b, a);
            double len = Math.Sqrt(Dot(ab, ab));
            if (len < OnLineTol) return null;
            int arc = geom.IndexOf(";arc ", StringComparison.Ordinal);
            if (arc < 0)
                return p =>
                {
                    if (p == null) return false;
                    double[] d = Sub(p, a);
                    double t = Dot(d, ab) / len;
                    return t > -OnLineTol && t < len + OnLineTol && Math.Sqrt(Math.Max(0, Dot(d, d) - t * t)) < OnLineTol;
                };

            // An arc is known only as long as its ends did not move.
            if (!LineGeom(geom).StartsWith(EndPair(F(a), F(b)) + ";", StringComparison.Ordinal)) return null;
            string[] f = geom.Substring(arc + 5).Split(',');
            double[] m = new double[3];
            if (f.Length != 3) return null;
            for (int i = 0; i < 3; i++) if (!double.TryParse(f[i], NumberStyles.Float, CultureInfo.InvariantCulture, out m[i])) return null;
            double[] am = Sub(m, a), n = Cross(am, ab);
            double nn = Dot(n, n);
            if (nn < 1e-16) return null;
            // Circumcentre of a, m, b.
            double[] c1 = Cross(n, am), c2 = Cross(ab, n), c = new double[3];
            for (int i = 0; i < 3; i++) c[i] = a[i] + (c1[i] * Dot(ab, ab) + c2[i] * Dot(am, am)) / (2 * nn);
            double r = Math.Sqrt(Dot(Sub(a, c), Sub(a, c)));
            double[] side = Cross(n, ab);   // in the plane, square to the chord
            double sign = Math.Sign(Dot(side, am)), sl = Math.Sqrt(Dot(side, side)), nl = Math.Sqrt(nn);
            return p =>
            {
                if (p == null) return false;
                double[] d = Sub(p, c), e = Sub(p, a);
                return Math.Abs(Dot(d, n)) / nl < OnLineTol && Math.Abs(Math.Sqrt(Dot(d, d)) - r) < OnLineTol && sign * Dot(side, e) / sl > -OnLineTol;
            };
        }

        private static double[] Sub(double[] a, double[] b) { return new[] { a[0] - b[0], a[1] - b[1], a[2] - b[2] }; }
        private static double Dot(double[] a, double[] b) { return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]; }
        private static double[] Cross(double[] a, double[] b) { return new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] }; }

        public static string[] Fields(string state, int count)
        {
            string[] f = (state ?? "").Split('|');
            if (f.Length >= count) return f;
            string[] padded = new string[count];
            for (int i = 0; i < count; i++) padded[i] = i < f.Length ? f[i] : "";
            return padded;
        }
    }
}
