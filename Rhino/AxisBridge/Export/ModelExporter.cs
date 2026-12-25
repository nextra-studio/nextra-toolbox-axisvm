using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using AxisBridge.Attributes;
using AxisBridge.Layers;
using AxisBridge.Library;
using AxisBridge.Loads;
using AxisVM_plugin.Core;
using Newtonsoft.Json;
using Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;

namespace AxisBridge.Export
{
    public class ExportResult
    {
        public int PointCount;
        public int LineCount;
        public int DomainCount;
        public int SkippedUntagged;
        public List<string> Warnings = new List<string>();
        public string FilePath;
    }

    /// <summary>One object to export: where it comes from (a Rhino document, a Grasshopper wire) does not matter.</summary>
    public class AxRecord
    {
        /// <summary>Stays the same as long as it is the same object: AxisVM updates by it.</summary>
        public string Id = "";
        public GeometryBase Geometry;
        public Dictionary<string, string> Attrs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>How messages call it.</summary>
        public string Label = "";
    }

    /// <summary>
    /// Writes the AxisBridge JSON that the AxisVM "N. Rhino Import" addon reads (schema 2).
    /// </summary>
    public static class ModelExporter
    {
        /// <param name="selectedOnly">Only the current selection.</param>
        /// <param name="includeUntagged">Also export objects without Ax_* attributes (as plain nodes / lines / shells).</param>
        public static ExportResult Export(RhinoDoc doc, string filePath, bool selectedOnly, bool includeUntagged)
        {
            ExportResult res;
            ExportModelDto model = Build(doc, selectedOnly, includeUntagged, out res);
            res.FilePath = filePath;

            string json = JsonConvert.SerializeObject(model, Formatting.Indented);
            // written beside it first: a full disk or a crash never leaves half a file in the place of a good one
            string temp = filePath + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
            try
            {
                File.WriteAllText(temp, json, Encoding.UTF8);
                if (File.Exists(filePath)) File.Replace(temp, filePath, null); else File.Move(temp, filePath);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }

            return res;
        }

        /// <summary>The export model without writing it (AxLink puts it into the link file's "rhino" section).</summary>
        public static ExportModelDto Build(RhinoDoc doc, bool selectedOnly, bool includeUntagged, out ExportResult res)
        {
            IEnumerable<RhinoObject> objects = selectedOnly
                ? doc.Objects.GetSelectedObjects(false, false)
                : doc.Objects.FindByFilter(new ObjectEnumeratorSettings { NormalObjects = true, LockedObjects = true, HiddenObjects = true });

            var records = new List<AxRecord>();
            int hidden = 0, untagged = 0;
            var blocks = new Dictionary<string, int>();   // block name -> tagged objects in it
            foreach (RhinoObject obj in objects)
            {
                if (obj == null || obj.Geometry == null) continue;

                // AxVisualize text-dot tags are throwaway annotation - never part of the model.
                if (obj.Geometry is TextDot) continue;
                if (AxLayers.IsOnTagTree(doc, obj)) continue;

                var block = obj as InstanceObject;
                if (block != null && block.InstanceDefinition != null) blocks[block.InstanceDefinition.Name] = TaggedIn(block.InstanceDefinition, 0);

                AxRecord rec = Record(obj);
                bool tagged = AxClassify.IsTagged(rec.Attrs), isHidden = obj.IsHidden;
                if (!tagged && (!includeUntagged || isHidden))
                {
                    if (AxClassify.KindOf(obj.Geometry, rec.Attrs) != AxGeomKind.Other) untagged++;
                    continue;
                }
                // A hidden object still belongs to the model: left out, AxisVM would take it as deleted.
                if (isHidden) hidden++;
                records.Add(rec);
            }

            Func<string, AxRecord> find = id =>
            {
                Guid g;
                RhinoObject t = Guid.TryParse(id, out g) ? doc.Objects.FindId(g) : null;
                return t == null || t.IsDeleted ? null : Record(t);
            };
            var source = new SourceDto { File = doc.Path ?? "", UnitSystem = doc.ModelUnitSystem.ToString(), Tolerance = doc.ModelAbsoluteTolerance };
            ExportModelDto model = Build(records, source, AxLibrary.Load(doc), find, out res);
            res.SkippedUntagged = untagged;
            foreach (var b in blocks)
                if (b.Value > 0) res.Warnings.Add("Block '" + b.Key + "' holds " + b.Value + (b.Value == 1 ? " object" : " objects") + " with AxisVM attributes. Objects inside a block are not exported: explode the block (ExplodeBlock).");
            if (hidden > 0) res.Warnings.Add(hidden + (hidden == 1 ? " hidden object is" : " hidden objects are") + " included.");
            return model;
        }

        private static int TaggedIn(InstanceDefinition block, int depth)
        {
            int n = 0;
            if (depth > 8) return 0;
            foreach (RhinoObject o in block.GetObjects())
            {
                if (o == null) continue;
                var inner = o as InstanceObject;
                if (inner != null && inner.InstanceDefinition != null) n += TaggedIn(inner.InstanceDefinition, depth + 1);
                else if (AxClassify.IsTagged(AttrReader.GetAxAttributes(o))) n++;
            }
            return n;
        }

        /// <summary>What to do with a kind of geometry that AxisVM has no counterpart for.</summary>
        private static string Advice(GeometryBase g)
        {
            switch (g.ObjectType)
            {
                case ObjectType.InstanceReference: return "a block is not exported. Explode it (ExplodeBlock) and give its objects the attributes";
                case ObjectType.SubD: return "a SubD is not exported. Turn it into a polysurface (ToNURBS) or a mesh with flat faces first";
                default: return "this kind of object (" + g.ObjectType + ") is not exported. Use a point, a curve, a surface or a mesh";
            }
        }

        private static AxRecord Record(RhinoObject obj)
        {
            return new AxRecord { Id = obj.Id.ToString(), Geometry = obj.Geometry, Attrs = AttrReader.GetAxAttributes(obj), Label = ObjLabel(obj) };
        }

        /// <summary>The export model of any set of records. Needs no Rhino document.</summary>
        /// <param name="find">Looks up an object a load panel names but that is not among the records; may be null.</param>
        public static ExportModelDto Build(IEnumerable<AxRecord> records, SourceDto source, AxLibrary library, Func<string, AxRecord> find, out ExportResult res)
        {
            res = new ExportResult();
            ExportModelDto model = new ExportModelDto { Source = source, Library = library };
            var exported = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var targetIds = new List<string>();

            foreach (AxRecord rec in records)
            {
                if (rec == null || rec.Geometry == null) continue;
                if (!exported.Add(rec.Id)) { res.Warnings.Add(rec.Label + ": appears twice with the same id. The second one is left out."); continue; }
                ExportOne(rec, source.Tolerance, model, res);
                CollectTargets(rec.Attrs, targetIds);
            }

            // A load panel's target members must be in the file, even if they were not selected or
            // carry no tag - otherwise AxisVM cannot send the load to them.
            foreach (string id in targetIds)
            {
                if (exported.Contains(id)) continue;
                AxRecord t = find == null ? null : find(id);
                if (t == null)
                {
                    res.Warnings.Add("A load panel names a load-target member that no longer exists (" + id.Substring(0, Math.Min(8, id.Length)) + "). Pick the targets of the panel again.");
                    continue;
                }
                ExportOne(t, source.Tolerance, model, res);
                exported.Add(id);
                res.Warnings.Add(t.Label + ": exported because a load panel sends its load to it.");
            }

            Alone(model, source, res.Warnings);
            model.Warnings = res.Warnings;
            return model;
        }

        /// <summary>
        /// A member that touches nothing else stands on the supports at its two ends alone. When those let it move or turn as a
        /// whole (two pinned ends: it spins about its own axis), AxisVM stops with an error that does not say why. Said here, in words.
        /// </summary>
        private static void Alone(ExportModelDto model, SourceDto source, List<string> warnings)
        {
            double tol = Math.Max(source.Tolerance, 1e-6) * 2; AxUnits units = new AxUnits(); int more = 0, said = 0;
            Func<double[], Point3d> at = p => new Point3d(p[0], p[1], p[2]);
            var nodes = new List<KeyValuePair<Point3d, double[]>>();
            foreach (PointDto p in model.Points)
            {
                string text, err; double[] k;
                if (p.Attrs.TryGetValue(AxKeys.Support, out text) && AttributeParser.TryParseSupport(text, units, false, out k, out err)) nodes.Add(new KeyValuePair<Point3d, double[]>(at(p.Xyz), k));
            }
            if (nodes.Count == 0) return;
            // only what lies near a member is looked at: a model may hold thousands. A simple line has no stiffness and holds nothing.
            using (RTree holds = new RTree()) using (RTree bars = new RTree()) using (RTree faces = new RTree())
            {
            for (int i = 0; i < nodes.Count; i++) holds.Insert(nodes[i].Key, i);
            for (int i = 0; i < model.Lines.Count; i++)
            {
                LineDto o = model.Lines[i]; string t; o.Attrs.TryGetValue(AxKeys.Type, out t); if (AxSchema.NormalizeLineType(t) == AxSchema.Simple && !o.Attrs.ContainsKey(AxKeys.Support)) continue;
                List<double[]> p = o.Points != null && o.Points.Count > 1 ? o.Points : o.ArcMid != null ? new List<double[]> { o.Start, o.ArcMid, o.End } : new List<double[]> { o.Start, o.End }; BoundingBox b = new BoundingBox(p.Select(at)); if (o.Geom == "arc") b.Inflate(b.Diagonal.Length / 2); bars.Insert(b, i);
            }
            for (int i = 0; i < model.Domains.Count; i++) faces.Insert(new BoundingBox(model.Domains[i].Contour.Select(at)), i);
            Func<RTree, BoundingBox, List<int>> near = (tree, b) => { var hit = new List<int>(); tree.Search(b, (s, e) => hit.Add(e.Id)); return hit; };
            foreach (LineDto l in model.Lines)
            {
                string type; l.Attrs.TryGetValue(AxKeys.Type, out type); type = AxSchema.NormalizeLineType(type);
                if ((type != AxSchema.Beam && type != AxSchema.Rib) || l.Geom != "line" || l.Attrs.ContainsKey(AxKeys.Support)) continue;
                Line me = new Line(at(l.Start), at(l.End)); if (me.Length < tol) continue;
                List<KeyValuePair<Point3d, double[]>> mine; BoundingBox box = me.BoundingBox; box.Inflate(tol);
                mine = near(holds, box).Select(i => nodes[i]).Where(n => me.DistanceTo(n.Key, true) <= tol).ToList(); if (mine.Count == 0) continue;
                if (near(faces, box).Count > 0 || near(bars, box).Any(i => model.Lines[i] != l && Touches(model.Lines[i], me, box, tol, at))) continue;
                Vector3d axis = me.Direction; axis.Unitize(); bool spins = mine.All(n => n.Value[3] * axis.X * axis.X + n.Value[4] * axis.Y * axis.Y + n.Value[5] * axis.Z * axis.Z <= 0);
                string release, why; ReleaseSpec ends; bool twice = l.Attrs.TryGetValue(AxKeys.Release, out release) && AttributeParser.TryParseRelease(release, units, out ends, out why) && mine.Any(n =>
                {
                    ReleaseSet end = n.Key.DistanceTo(me.From) <= tol ? ends.Start : n.Key.DistanceTo(me.To) <= tol ? ends.End : null; if (end == null) return false;
                    Vector3d along = me.Direction; along.Unitize(); double[] a = { along.X, along.Y, along.Z };
                    return end.Dof[4].Equals(ReleaseDof.Hinged) && end.Dof[5].Equals(ReleaseDof.Hinged) && Enumerable.Range(0, 3).Any(i => n.Value[3 + i] <= 0 && Math.Abs(a[i]) < 1e-6);   // about an axis across the member neither the support nor the member holds the node
                });
                if (twice && said < 5) { said++; warnings.Add("A " + type + " is hinged (Release) to a support that turns freely as well: nothing holds the node between them. Take the Release off, the support is the hinge. " + l.Guid); }
                if (!spins && Held(mine, me)) continue;
                if (++said > 5) { more++; continue; }
                int main = Math.Abs(axis.X) >= Math.Abs(axis.Y) && Math.Abs(axis.X) >= Math.Abs(axis.Z) ? 0 : Math.Abs(axis.Y) >= Math.Abs(axis.Z) ? 1 : 2;
                string hold = "1E10,1E10,1E10," + string.Join(",", Enumerable.Range(0, 3).Select(i => i == main ? "1E10" : "0"));
                warnings.Add("A " + type + " stands alone and " + (spins ? "can turn about its own axis: no end holds that, so AxisVM cannot calculate it. Give the point at ONE end the support " + hold + " (in Grasshopper: a Support with X, Y, Z and " + new[] { "XX", "YY", "ZZ" }[main] + " = fix)"
                    : "can move or turn as a whole: its supports do not hold it. Hold the point at one end with " + hold + " and the other with pinned") + ". " + l.Guid);
            }
            if (more > 0) warnings.Add("The same for " + more + " more.");
            }
        }

        private static bool Touches(LineDto o, Line me, BoundingBox box, double tol, Func<double[], Point3d> at)
        {
            List<Point3d> p = o.Points != null && o.Points.Count > 1 ? o.Points.Select(at).ToList() : o.ArcMid != null ? new List<Point3d> { at(o.Start), at(o.ArcMid), at(o.End) } : new List<Point3d> { at(o.Start), at(o.End) };
            BoundingBox b = new BoundingBox(p); b.Inflate(tol); if (!BoundingBox.Intersection(b, box).IsValid) return false;
            if (o.Geom != "line" && o.Geom != "polyline") return true;   // an arc near it: no doubt is raised
            return Enumerable.Range(0, p.Count - 1).Any(i => new Line(p[i], p[i + 1]).MinimumDistanceTo(me) <= tol);
        }

        /// <summary>Do these supports hold a rigid body? The rank of its six by six stiffness, with every stiffness as 1.</summary>
        private static bool Held(List<KeyValuePair<Point3d, double[]>> supports, Line me)
        {
            var k = new double[6, 6];
            foreach (var s in supports)
            {
                Vector3d r = (s.Key - me.PointAt(0.5)) / me.Length;
                double[][] rows = { new[] { 1, 0, 0, 0, r.Z, -r.Y }, new[] { 0, 1, 0, -r.Z, 0, r.X }, new[] { 0, 0, 1, r.Y, -r.X, 0 }, new double[] { 0, 0, 0, 1, 0, 0 }, new double[] { 0, 0, 0, 0, 1, 0 }, new double[] { 0, 0, 0, 0, 0, 1 } };
                for (int i = 0; i < 6; i++) if (s.Value[i] > 0) for (int a = 0; a < 6; a++) for (int b = 0; b < 6; b++) k[a, b] += rows[i][a] * rows[i][b];
            }
            for (int c = 0; c < 6; c++)
            {
                int best = c; for (int r = c + 1; r < 6; r++) if (Math.Abs(k[r, c]) > Math.Abs(k[best, c])) best = r;
                if (Math.Abs(k[best, c]) < 1e-9) return false;
                for (int j = 0; j < 6; j++) { double t = k[c, j]; k[c, j] = k[best, j]; k[best, j] = t; }
                for (int r = c + 1; r < 6; r++) { double f = k[r, c] / k[c, c]; for (int j = c; j < 6; j++) k[r, j] -= f * k[c, j]; }
            }
            return true;
        }

        private static void CollectTargets(Dictionary<string, string> attrs, List<string> into)
        {
            string text;
            if (!attrs.TryGetValue(AxKeys.LoadTargets, out text) || string.IsNullOrEmpty(text)) return;
            foreach (string part in text.Split(';'))
            {
                string id = part.Trim();
                if (id.Length > 0 && !into.Contains(id)) into.Add(id);
            }
        }

        /// <summary>Writes one object as point, line or surface(s).</summary>
        private static void ExportOne(AxRecord rec, double tol, ExportModelDto model, ExportResult res)
        {
            string guid = rec.Id, label = rec.Label;
            GeometryBase geometry = rec.Geometry;
            Dictionary<string, string> attrs = rec.Attrs;
            attrs[AxKeys.Guid] = guid;

            switch (AxClassify.KindOf(geometry, attrs))
            {
                case AxGeomKind.Point:
                {
                    double[] xyz;
                    if (GeometryFlattener.TryFlattenPoint(geometry, out xyz))
                    {
                        model.Points.Add(new PointDto { Guid = guid, Xyz = xyz, Attrs = attrs });
                        res.PointCount++;
                    }
                    break;
                }

                case AxGeomKind.Domain:
                    ExportDomain(geometry, guid, attrs, tol, label, model, res);
                    break;

                case AxGeomKind.Line:
                {
                    FlattenedLine fl;
                    string warn;
                    if (!GeometryFlattener.TryFlattenCurve((Curve)geometry, tol, out fl, out warn))
                    {
                        res.Warnings.Add(label + ": the curve could not be converted. Skipped.");
                        break;
                    }
                    if (warn != null) res.Warnings.Add(label + ": " + warn + ".");

                    model.Lines.Add(new LineDto
                    {
                        Guid = guid,
                        Geom = fl.Geom,
                        Start = fl.Start,
                        End = fl.End,
                        ArcMid = fl.ArcMid,
                        Points = fl.Points,
                        Attrs = attrs
                    });
                    res.LineCount++;
                    break;
                }

                default:
                    if (AxClassify.IsTagged(attrs))
                        res.Warnings.Add(label + ": " + Advice(geometry) + ". Skipped.");
                    break;
            }
        }

        /// <summary>
        /// One DomainDto per planar face. A polysurface's faces get "id_f0", "id_f1"... and share the
        /// attributes - except surface point loads, which go only to the face nearest to the load.
        /// </summary>
        private static void ExportDomain(GeometryBase geometry, string guid, Dictionary<string, string> attrs, double tol,
                                         string label, ExportModelDto model, ExportResult res)
        {
            // A mesh is converted once here so the face count and the faces come from the same polysurface.
            GeometryBase geom = geometry is Mesh mesh ? GeometryFlattener.MeshToBrep(mesh, tol) : geometry;

            List<FlattenedFace> faces;
            List<string> warnings;
            if (geom == null || !GeometryFlattener.TryFlattenDomain(geom, tol, out faces, out warnings))
            {
                res.Warnings.Add(label + ": no planar boundary could be extracted. Skipped.");
                return;
            }
            foreach (string w in warnings) res.Warnings.Add(label + ": " + w + ".");

            List<string> pointLoads = AttrReader.GetFamily(attrs, AxKeys.PointLoad);
            int[] owner = new int[pointLoads.Count];
            if (faces.Count > 1)
                for (int i = 0; i < pointLoads.Count; i++) owner[i] = NearestFace(faces, pointLoads[i]);

            // Suffix decided from the ORIGINAL object (not from how many faces survived), the same rule
            // the AxLine hinge-domain picker uses - so a picked "<id>_f2" always matches.
            bool multiFace = OriginalFaceCount(geom) > 1;

            for (int fi = 0; fi < faces.Count; fi++)
            {
                // The Brep face index (not the list position) so ids picked per face in Rhino stay valid.
                int faceIndex = faces[fi].Face != null ? faces[fi].Face.FaceIndex : fi;
                string faceGuid = multiFace ? guid + "_f" + faceIndex : guid;
                var fa = new Dictionary<string, string>(attrs, StringComparer.OrdinalIgnoreCase);
                fa[AxKeys.Guid] = faceGuid;

                if (faces.Count > 1)
                {
                    // Rewrite this face's own point load list.
                    foreach (string k in new List<string>(fa.Keys))
                        if (string.Equals(AxKeys.BaseKey(k), AxKeys.PointLoad, StringComparison.OrdinalIgnoreCase)) fa.Remove(k);
                    int n = 0;
                    for (int i = 0; i < pointLoads.Count; i++)
                        if (owner[i] == fi) fa[AxKeys.FamilyKey(AxKeys.PointLoad, n++)] = pointLoads[i];
                }

                model.Domains.Add(new DomainDto
                {
                    Guid = faceGuid,
                    Contour = faces[fi].Outer,
                    Holes = faces[fi].Holes.Count > 0 ? faces[fi].Holes : null,
                    Attrs = fa
                });
                res.DomainCount++;
            }
        }

        private static int OriginalFaceCount(GeometryBase g)
        {
            if (g is Brep b) return b.Faces.Count;
            if (g is Extrusion e) { Brep eb = e.ToBrep(); return eb != null ? eb.Faces.Count : 1; }
            return 1;
        }

        private static int NearestFace(List<FlattenedFace> faces, string load)
        {
            LoadRow row;
            if (!LoadRow.TryParse(LoadKind.SurfacePoint, load, out row)) return 0;
            var p = new Point3d(row.X, row.Y, row.Z);

            int best = 0;
            double bestD = double.MaxValue;
            for (int i = 0; i < faces.Count; i++)
            {
                BrepFace f = faces[i].Face;
                if (f == null) continue;
                double u, v;
                if (!f.ClosestPoint(p, out u, out v)) continue;
                double d = f.PointAt(u, v).DistanceTo(p);
                if (f.IsPointOnFace(u, v) == PointFaceRelation.Exterior) d += 1e9;   // prefer faces that really contain it
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        private static string ObjLabel(RhinoObject obj)
        {
            string name = obj.Attributes.Name;
            string id = obj.Id.ToString().Substring(0, 8);
            return string.IsNullOrEmpty(name) ? "Object " + id : "'" + name + "' (" + id + ")";
        }
    }
}
