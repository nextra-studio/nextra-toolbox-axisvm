using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using AxisBridge.Attributes;
using AxisBridge.Export;
using AxisBridge.Layers;
using AxisBridge.Library;
using AxisBridge.Link;
using AxisBridge.Loads;
using Grasshopper;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Data;
using Grasshopper.Kernel.Types;
using Nextra.Results;
using Newtonsoft.Json.Linq;
using Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;

namespace AxisGrasshopper
{
    public class ModelComponent : AxComponent
    {
        public ModelComponent() : base("Model", "Model", "Puts all elements together. Materials, sections and load cases are collected from them.", "4 Model") { }
        public override Guid ComponentGuid => new Guid("5c0c4a57-6a4e-4d0f-9b5b-2f7e6d1a9c20");
        protected override void RegisterInputParams(GH_InputParamManager p)
        {
            p.AddGenericParameter("Elements", "Elem", "Node, Member, Surface and From Rhino. Any tree; it is read as one list.", GH_ParamAccess.tree);
            p.AddTextParameter("Load cases", "Cases", "Only to set their order, or to add a case without loads.", GH_ParamAccess.list); p.AddGenericParameter("Combinations", "Comb", "Load combinations.", GH_ParamAccess.list); p[1].Optional = p[2].Optional = true;
        }
        protected override void RegisterOutputParams(GH_OutputParamManager p) { p.AddGenericParameter("Model", "Model", "For Send and Bake.", GH_ParamAccess.item); p.AddTextParameter("Report", "Report", "What the model holds, and what needs attention.", GH_ParamAccess.list); }
        protected override void SolveInstance(IGH_DataAccess da)
        {
            GH_Structure<IGH_Goo> tree; if (!da.GetDataTree(0, out tree)) return;
            List<AxElement> all = new List<AxElement>(); int other = 0;
            foreach (IGH_Goo g in tree.AllData(true)) { AxElementGoo e = g as AxElementGoo; if (e != null && e.IsValid) all.Add(e.Value); else other++; }
            if (other > 0) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, other + " input(s) are not elements and are left out. Give geometry its attributes with Node, Member or Surface first.");
            AxLibrary lib = new AxLibrary(); List<string> cases = new List<string>(); da.GetDataList(1, cases); foreach (string c in cases.Where(c => !string.IsNullOrWhiteSpace(c))) lib.EnsureLoadCase(c.Trim());
            bool clash = false;
            foreach (AxElement e in all)
            {
                foreach (LibSection s in e.Sections)
                {
                    LibSection old = lib.FindSection(s.Name);
                    if (old == null) lib.Sections.Add(s);
                    else if (AxLibrary.Differ(old, s)) { clash = true; AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Two different sections are called " + s.Name + ": " + old.Describe() + " and " + s.Describe() + ". Give one another name."); }
                    else if (!string.IsNullOrEmpty(s.CatalogTable) && string.IsNullOrEmpty(old.CatalogTable)) lib.Sections[lib.Sections.IndexOf(old)] = s;
                }
                if (e[AxKeys.Material].Length > 0) lib.EnsureMaterial(e[AxKeys.Material]); if (e[AxKeys.Section].Length > 0) lib.EnsureSection(e[AxKeys.Section]);
                foreach (KeyValuePair<LoadKind, LoadRow> l in e.LoadRows) lib.EnsureLoadCase(l.Value.Case);
            }
            if (clash) return;   // a model with the wrong section must not reach AxisVM
            List<AxCombinationGoo> combos = new List<AxCombinationGoo>(); da.GetDataList(2, combos);
            foreach (LibCombination c in combos.Where(c => c != null && c.IsValid).Select(c => c.Value))
            {
                lib.Combinations.Add(c);
                foreach (LibCombinationTerm t in c.Terms) if (!lib.LoadCaseNames().Any(n => AxLibrary.SameName(n, t.Case))) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, c.Name + " uses the load case " + t.Case + ", but no element has a load in it.");
            }
            RhinoDoc doc = RhinoDoc.ActiveDoc; ExportResult res;
            SourceDto source = new SourceDto { File = OnPingDocument() == null ? "" : OnPingDocument().FilePath ?? "", UnitSystem = (doc == null ? UnitSystem.Meters : doc.ModelUnitSystem).ToString(), Tolerance = doc == null ? 0.001 : doc.ModelAbsoluteTolerance };
            ExportModelDto dto = ModelExporter.Build(all.Select(e => new AxElement(e).Record), source, lib, null, out res);
            foreach (string w in res.Warnings) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, w);
            if (!all.Any(e => e[AxKeys.Support].Length > 0 || e[AxKeys.SurfaceSupport].Length > 0)) AddRuntimeMessage(GH_RuntimeMessageLevel.Remark, "The model has no support yet.");
            AxModel m = new AxModel { Dto = dto, Result = res, Elements = all }; Message = res.PointCount + res.LineCount + res.DomainCount + " elements";
            List<string> report = new List<string> { m.ToString(), "Materials: " + string.Join(", ", lib.MaterialNames()), "Sections: " + string.Join(", ", lib.SectionNames()), "Load cases: " + string.Join(", ", lib.LoadCaseNames()) }; report.AddRange(res.Warnings);
            da.SetData(0, new AxModelGoo(m)); da.SetDataList(1, report);
        }
    }

    public class SendComponent : AxComponent
    {
        public SendComponent() : base("Send", "Send", "Writes the model to the link file that N. Rhino Import reads in AxisVM. The second time, AxisVM changes only what is different.", "4 Model") { }
        public override Guid ComponentGuid => new Guid("5c0c4a57-6a4e-4d0f-9b5b-2f7e6d1a9c21");
        private string last = "";
        protected override void RegisterInputParams(GH_InputParamManager p)
        {
            p.AddGenericParameter("Model", "Model", "From Model.", GH_ParamAccess.item); p.AddTextParameter("File", "File", "The link file; the name ends in .axlink.json. Leave empty to put it next to the Grasshopper file.", GH_ParamAccess.item); p.AddBooleanParameter("Send", "Send", "Connect a button to send once, or a toggle to send every change.", GH_ParamAccess.item, false); p[1].Optional = true;
        }
        protected override void RegisterOutputParams(GH_OutputParamManager p) { p.AddTextParameter("File", "File", "The link file. Open it once in AxisVM with N. Rhino Import.", GH_ParamAccess.item); p.AddTextParameter("Report", "Report", "What was sent.", GH_ParamAccess.item); }
        protected override void SolveInstance(IGH_DataAccess da)
        {
            AxModelGoo m = null; bool go = false; if (!da.GetData(0, ref m) || m == null || !m.IsValid) return; da.GetData(2, ref go);
            string path = Text(da, 1).Trim('"');
            if (path.Length == 0) { string gh = OnPingDocument() == null ? null : OnPingDocument().FilePath; if (string.IsNullOrEmpty(gh)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, "Give a file, or save the Grasshopper file first."); return; } path = Path.Combine(Path.GetDirectoryName(gh), Path.GetFileNameWithoutExtension(gh) + ".axlink.json"); }
            else if (!path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) path += ".axlink.json";
            da.SetData(0, path);
            if (go)
            {
                try { last = Write(m.Value, path) ? "Sent " + DateTime.Now.ToString("T") + ": " + m.Value : "Nothing changed since the last time: " + m.Value; Message = "Sent"; }
                catch (Exception ex) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Not sent: " + ex.Message); Message = "Not sent"; return; }
            }
            else Message = last.Length > 0 ? "Sent before" : "Not sent yet";
            da.SetData(1, last);
        }

        /// <summary>Writes the model into the link file; false when the file already holds exactly this model.</summary>
        public static bool Write(AxModel m, string path)
        {
            string folder = Path.GetDirectoryName(Path.GetFullPath(path)); if (!Directory.Exists(folder)) throw new DirectoryNotFoundException("the folder " + folder + " does not exist.");
            JObject now = JObject.FromObject(m.Dto);
            if (File.Exists(path))
            {
                JObject old = AxLinkSync.Read(path); JObject part = old == null ? null : old["rhino"] as JObject;
                if (part != null) { JObject same = (JObject)part.DeepClone(); foreach (string k in new[] { "sent", "basedOnAxisvm", "seenAxisvmGuids" }) same.Remove(k); if (JToken.DeepEquals(same, now)) return false; }
            }
            AxLinkSync.Update(path, root =>
            {
                JObject before = root["rhino"] as JObject;
                now["sent"] = AxLinkSync.Now();
                // Grasshopper does not take over changes made in AxisVM; saying which state it has seen keeps them from being read as deleted here
                now["basedOnAxisvm"] = before != null && before["basedOnAxisvm"] != null ? before["basedOnAxisvm"] : ""; now["seenAxisvmGuids"] = before != null && before["seenAxisvmGuids"] != null ? before["seenAxisvmGuids"] : new JArray();
                root["rhino"] = now;
            });
            return true;
        }
    }

    public class BakeComponent : AxComponent
    {
        public BakeComponent() : base("Bake", "Bake", "Puts the model into Rhino with its attributes, as if it was tagged with AxPoint, AxLine and AxDomain. Baking again replaces the same objects.", "4 Model") { }
        public override Guid ComponentGuid => new Guid("5c0c4a57-6a4e-4d0f-9b5b-2f7e6d1a9c22");
        private List<Guid> ids = new List<Guid>();
        protected override void RegisterInputParams(GH_InputParamManager p) { p.AddGenericParameter("Model", "Model", "From Model.", GH_ParamAccess.item); p.AddTextParameter("Layer", "Layer", "Parent layer.", GH_ParamAccess.item, "AxisVM Grasshopper"); p.AddBooleanParameter("Bake", "Bake", "Connect a button.", GH_ParamAccess.item, false); }
        protected override void RegisterOutputParams(GH_OutputParamManager p) { p.AddGenericParameter("Objects", "Obj", "The Rhino object ids.", GH_ParamAccess.list); }
        protected override void SolveInstance(IGH_DataAccess da)
        {
            AxModelGoo m = null; bool go = false; if (!da.GetData(0, ref m) || m == null || !m.IsValid) return; da.GetData(2, ref go);
            if (go) { RhinoDoc doc = RhinoDoc.ActiveDoc; if (doc == null) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "No Rhino file is open."); return; } ids = Put(doc, m.Value, Text(da, 1)); Message = ids.Count + " objects"; }
            da.SetDataList(0, ids.Select(i => new GH_Guid(i)));
        }

        /// <summary>One Undo step. The Rhino object gets the id of the element, so results and the link find it.</summary>
        public static List<Guid> Put(RhinoDoc doc, AxModel m, string layer)
        {
            List<Guid> done = new List<Guid>(); uint undo = doc.BeginUndoRecord("Bake AxisVM model"); bool redraw = doc.Views.RedrawEnabled; doc.Views.RedrawEnabled = false;
            try
            {
                AxLibrary lib = AxLibrary.Load(doc);
                foreach (LibMaterial x in m.Dto.Library.Materials) if (!lib.Materials.Any(y => AxLibrary.SameName(x.Name, y.Name))) lib.Materials.Add(x);
                foreach (LibSection x in m.Dto.Library.Sections) if (lib.FindSection(x.Name) == null) lib.Sections.Add(x);
                foreach (LibLoadCase x in m.Dto.Library.LoadCases) lib.EnsureLoadCase(x.Name);
                foreach (LibCombination x in m.Dto.Library.Combinations) if (!lib.Combinations.Any(y => AxLibrary.SameName(x.Name, y.Name))) lib.Combinations.Add(x);
                lib.Save(doc);
                foreach (AxElement e in m.Elements)
                {
                    Guid id = Guid.Parse(e.Record.Id); string type = e.Kind == AxGeomKind.Line ? AxClassify.LineTypeName(e.Record.Attrs) : e.Kind == AxGeomKind.Domain ? AxClassify.DomainTypeName(e.Record.Attrs) : "Node";
                    ObjectAttributes a = new ObjectAttributes { ObjectId = id, LayerIndex = AxLayers.EnsureLayer(doc, (string.IsNullOrWhiteSpace(layer) ? "AxisVM Grasshopper" : layer.Trim()) + AxLayers.Sep + type) };
                    foreach (KeyValuePair<string, string> kv in e.Record.Attrs) a.SetUserString(kv.Key, kv.Value); a.SetUserString(AxKeys.Guid, e.Record.Id);
                    RhinoObject old = doc.Objects.FindId(id); if (old != null && !old.IsDeleted) doc.Objects.Delete(old, true, true);
                    Guid got = doc.Objects.Add(e.Record.Geometry, a);
                    if (got == Guid.Empty) continue;
                    if (got != id) { RhinoObject o = doc.Objects.FindId(got); o.Attributes.SetUserString(AxKeys.Guid, got.ToString()); o.CommitChanges(); }
                    done.Add(got);
                }
            }
            finally { doc.Views.RedrawEnabled = redraw; doc.EndUndoRecord(undo); doc.Views.Redraw(); }
            return done;
        }
    }

    public class FromRhinoComponent : AxComponent
    {
        public FromRhinoComponent() : base("From Rhino", "FromRh", "Elements from Rhino objects that were tagged with AxPoint, AxLine or AxDomain.", "1 Elements") { }
        public override Guid ComponentGuid => new Guid("5c0c4a57-6a4e-4d0f-9b5b-2f7e6d1a9c23");
        protected override void RegisterInputParams(GH_InputParamManager p) { p.AddParameter(new Grasshopper.Kernel.Parameters.Param_Guid(), "Objects", "Obj", "Rhino object ids. Leave empty for every tagged object in the file.", GH_ParamAccess.list); p.AddBooleanParameter("Read", "Read", "Change this to read again after you changed attributes in Rhino.", GH_ParamAccess.item, true); p[0].Optional = p[1].Optional = true; }
        protected override void RegisterOutputParams(GH_OutputParamManager p) { p.AddGenericParameter("Elements", "Elem", "Go into Model.", GH_ParamAccess.list); }
        protected override void SolveInstance(IGH_DataAccess da)
        {
            RhinoDoc doc = RhinoDoc.ActiveDoc; if (doc == null) return; List<Guid> ids = new List<Guid>(); bool some = da.GetDataList(0, ids);
            List<RhinoObject> objects = some ? ids.Select(i => doc.Objects.FindId(i)).Where(o => o != null && !o.IsDeleted).ToList() : doc.Objects.Where(o => !o.IsDeleted && AxClassify.HasAnyAxAttribute(o)).ToList();
            if (some && objects.Count < ids.Count) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, ids.Count - objects.Count + " object(s) are not in this Rhino file.");
            List<AxElementGoo> all = new List<AxElementGoo>(); int plain = 0; AxLibrary lib = AxLibrary.Load(doc);
            foreach (RhinoObject o in objects)
            {
                Dictionary<string, string> at = AttrReader.GetAxAttributes(o); if (!AxClassify.IsTagged(at)) { plain++; continue; }
                AxElement e = new AxElement(o.Id.ToString(), o.Geometry.Duplicate(), string.IsNullOrEmpty(o.Name) ? "Rhino object " + o.Id.ToString().Substring(0, 8) : o.Name); foreach (KeyValuePair<string, string> kv in at) e.Record.Attrs[kv.Key] = kv.Value; e.ReadLoads(); LibSection s = e[AxKeys.Section].Length > 0 ? lib.FindSection(e[AxKeys.Section]) : null; if (s != null) e.Sections.Add(s); all.Add(new AxElementGoo(e));
            }
            if (plain > 0) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, plain + " object(s) have no AxisVM attributes and are left out.");
            Message = all.Count + " elements"; da.SetDataList(0, all);
        }
    }

    public class EditElementComponent : AxComponent
    {
        public EditElementComponent() : base("Edit Element", "Edit", "Shows what an element holds, and changes or adds attributes.", "2 Attributes") { }
        public override Guid ComponentGuid => new Guid("5c0c4a57-6a4e-4d0f-9b5b-2f7e6d1a9c24");
        protected override void RegisterInputParams(GH_InputParamManager p) { p.AddGenericParameter("Element", "Elem", "Any element.", GH_ParamAccess.item); p.AddTextParameter("Set", "Set", "Ax_Key=value. An empty value removes the attribute. For example Ax_Section=IPE360.", GH_ParamAccess.list); p[1].Optional = true; }
        protected override void RegisterOutputParams(GH_OutputParamManager p) { p.AddGenericParameter("Element", "Elem", "With the changes.", GH_ParamAccess.item); p.AddGeometryParameter("Geometry", "Geo", "Its geometry.", GH_ParamAccess.item); p.AddTextParameter("Keys", "Keys", "Attributes.", GH_ParamAccess.list); p.AddTextParameter("Values", "Val", "Their values.", GH_ParamAccess.list); p.AddTextParameter("Id", "Id", "The id AxisVM and the results know it by.", GH_ParamAccess.item); }
        protected override void SolveInstance(IGH_DataAccess da)
        {
            AxElementGoo g = null; if (!da.GetData(0, ref g) || g == null || !g.IsValid) return; AxElement e = new AxElement(g.Value); More(da, 1, e);
            da.SetData(0, new AxElementGoo(e)); da.SetData(1, e.Record.Geometry); List<string> keys = e.Record.Attrs.Keys.Where(k => k != AxKeys.Guid).OrderBy(k => k).ToList(); da.SetDataList(2, keys); da.SetDataList(3, keys.Select(k => e[k])); da.SetData(4, e.Record.Id);
        }
    }

    public class ResultsComponent : AxComponent
    {
        public ResultsComponent() : base("Results", "Results", "Reads the results AxisVM sent (N. Results, Send to Rhino). One branch per element.", "5 Results") { }
        public override Guid ComponentGuid => new Guid("5c0c4a57-6a4e-4d0f-9b5b-2f7e6d1a9c25");
        private ResultFile file; private string read = "";
        private readonly List<KeyValuePair<Line, Color>> drawn = new List<KeyValuePair<Line, Color>>(); private Mesh faces; private BoundingBox box = BoundingBox.Empty;

        protected override int[] Extra => new[] { 1, 2, 3, 5, 6 };
        protected override Dictionary<int, string[]> Choices
        {
            get
            {
                ResultKind k = file == null || Params.Input[1].VolatileDataCount == 0 ? null : ResultKind.Find((Params.Input[1].VolatileData.AllData(true).Select(g => g.ToString()).FirstOrDefault() ?? ""));
                return new Dictionary<int, string[]> { { 1, (file == null ? ResultKind.All.ToList() : file.Kinds).Select(x => x.Name + "\t" + x.Key).ToArray() }, { 2, file == null ? new[] { "Largest of all\tmax", "Smallest of all\tmin" } : file.Cases.Select(c => c.Title.Replace("|", "/") + "\t" + c.Title).Concat(new[] { "Largest of all\tmax", "Smallest of all\tmin" }).ToArray() }, { 3, (k ?? ResultKind.Find("line_forces")).Components.Select(c => c.Name).ToArray() } };
            }
        }
        protected override void RegisterInputParams(GH_InputParamManager p)
        {
            p.AddTextParameter("File", "File", "The file ending in " + ResultFile.Extension + ", or the link file it belongs to (the output of Send).", GH_ParamAccess.item);
            p.AddTextParameter("Result", "Result", string.Join(", ", ResultKind.All.Select(k => k.Key)) + ".", GH_ParamAccess.item, "line_forces");
            p.AddTextParameter("Case", "Case", "Load case or combination. max or min: the largest or smallest of all. Leave empty for the first.", GH_ParamAccess.item);
            p.AddTextParameter("Value", "Value", "For example My, Rz, eZ or mx. Leave empty for the first.", GH_ParamAccess.item);
            p.AddGenericParameter("Elements", "Elem", "Only these elements, one branch each in the same order. Leave empty for all.", GH_ParamAccess.list);
            p.AddTextParameter("Place", "Place", "Only this place, for surface stresses: top, middle or bottom.", GH_ParamAccess.item);
            p.AddBooleanParameter("Read", "Read", "Change this to read the file again.", GH_ParamAccess.item, true);
            for (int i = 2; i < 7; i++) p[i].Optional = true;
        }
        protected override void RegisterOutputParams(GH_OutputParamManager p)
        {
            p.AddNumberParameter("Values", "Val", "One branch per element.", GH_ParamAccess.tree); p.AddPointParameter("Points", "Pt", "Where each value is.", GH_ParamAccess.tree); p.AddTextParameter("Places", "Place", "On the element: x = 1.2 m, top, centre.", GH_ParamAccess.tree);
            p.AddTextParameter("Names", "Name", "AxisVM element of each branch, with type, section and material.", GH_ParamAccess.tree); p.AddTextParameter("Governing", "Gov", "For max and min: the load case each value comes from.", GH_ParamAccess.tree);
            p.AddIntervalParameter("Range", "Range", "Smallest and largest value.", GH_ParamAccess.item); p.AddTextParameter("About", "Info", "What is shown, its unit and axes, and warnings.", GH_ParamAccess.list);
        }
        protected override void BeforeSolveInstance() { drawn.Clear(); faces = null; box = BoundingBox.Empty; base.BeforeSolveInstance(); }
        protected override void SolveInstance(IGH_DataAccess da)
        {
            string path = Text(da, 0).Trim('"'); if (path.Length == 0) return; if (!path.EndsWith(ResultFile.Extension, StringComparison.OrdinalIgnoreCase)) path = ResultFile.PathFor(path);
            if (!File.Exists(path)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, "There are no results at " + path + ". In AxisVM, open N. Results and choose Send to Rhino."); return; }
            string stamp = path + File.GetLastWriteTimeUtc(path).Ticks; if (file == null || stamp != read) { try { file = ResultFile.Read(path); read = stamp; } catch (Exception ex) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, ex.Message); return; } }
            ResultKind kind = file.Kinds.FirstOrDefault(k => string.Equals(k.Key, Text(da, 1), StringComparison.OrdinalIgnoreCase) || string.Equals(k.Name, Text(da, 1), StringComparison.OrdinalIgnoreCase));
            if (kind == null) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "The file has no \"" + Text(da, 1) + "\". It has " + string.Join(", ", file.Kinds.Select(k => k.Key)) + "."); return; }
            string want = Text(da, 3); int part = want.Length == 0 ? 0 : Array.FindIndex(kind.Components, c => string.Equals(c.Name, want, StringComparison.OrdinalIgnoreCase));
            if (part < 0) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, kind.Name + " has no \"" + want + "\". Use " + string.Join(", ", kind.Components.Select(c => c.Name)) + "."); return; }
            string name = Text(da, 2); bool max = string.Equals(name, "max", StringComparison.OrdinalIgnoreCase), min = string.Equals(name, "min", StringComparison.OrdinalIgnoreCase);
            List<KeyValuePair<ResultRow, ResultCase>> rows; List<string> notes; string title;
            if (max || min) { List<ResultTable> all = file.Cases.Select(c => file.Table(kind, c)).ToList(); rows = ResultMath.Envelope(all, part, max); notes = all.SelectMany(t => t.Notes).Distinct().ToList(); title = (max ? "largest" : "smallest") + " of " + all.Count + " load cases"; }
            else
            {
                ResultCase c = name.Length == 0 ? file.Cases.FirstOrDefault() : file.Cases.FirstOrDefault(x => string.Equals(x.Title, name, StringComparison.OrdinalIgnoreCase)) ?? file.Cases.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
                if (c == null) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "The file has no load case \"" + name + "\". It has " + string.Join(", ", file.Cases.Select(x => x.Title)) + "."); return; }
                ResultTable t = file.Table(kind, c); rows = t.Rows.Select(r => new KeyValuePair<ResultRow, ResultCase>(r, c)).ToList(); notes = t.Notes; title = c.Title;
            }
            string place = Text(da, 5); if (place.Length > 0) rows = rows.Where(r => string.Equals(r.Key.At, place, StringComparison.OrdinalIgnoreCase)).ToList();
            rows = rows.Where(r => !double.IsNaN(r.Key.Values[part])).ToList();

            List<AxElementGoo> only = new List<AxElementGoo>(); bool some = da.GetDataList(4, only); List<IGrouping<ResultElement, KeyValuePair<ResultRow, ResultCase>>> groups = rows.GroupBy(r => r.Key.Element).ToList();
            GH_Structure<GH_Number> v = new GH_Structure<GH_Number>(); GH_Structure<GH_Point> pts = new GH_Structure<GH_Point>(); GH_Structure<GH_String> at = new GH_Structure<GH_String>(), names = new GH_Structure<GH_String>(), gov = new GH_Structure<GH_String>();
            double k2 = RhinoMath.UnitScale(UnitSystem.Meters, RhinoDoc.ActiveDoc == null ? UnitSystem.Meters : RhinoDoc.ActiveDoc.ModelUnitSystem), lo = double.MaxValue, hi = double.MinValue; int missing = 0;
            Action<GH_Path, IGrouping<ResultElement, KeyValuePair<ResultRow, ResultCase>>> put = (p, g) =>
            {
                ResultElement e = g.Key; names.Append(new GH_String(string.Join(", ", new[] { e.Title, e.Type, e.Section, e.Material }.Where(s => !string.IsNullOrEmpty(s)))), p);
                foreach (KeyValuePair<ResultRow, ResultCase> r in g) { double x = r.Key.Values[part]; lo = Math.Min(lo, x); hi = Math.Max(hi, x); v.Append(new GH_Number(x), p); double[] q = r.Key.Point ?? (e.Points.Count > 0 ? new[] { e.Points.Average(z => z[0]), e.Points.Average(z => z[1]), e.Points.Average(z => z[2]) } : null); pts.Append(q == null ? null : new GH_Point(P(q, k2)), p); at.Append(new GH_String(r.Key.At), p); if (max || min) gov.Append(new GH_String(r.Value.Title), p); }
            };
            GH_Path root = new GH_Path(DA(da)); List<IGrouping<ResultElement, KeyValuePair<ResultRow, ResultCase>>> shown = new List<IGrouping<ResultElement, KeyValuePair<ResultRow, ResultCase>>>();
            if (some) for (int i = 0; i < only.Count; i++)
            {
                string id = only[i] == null || !only[i].IsValid ? "?" : only[i].Value.Record.Id; GH_Path p = root.AppendElement(i);
                var mine = groups.Where(g => g.Key.Rhino.Any(r => r.Equals(id, StringComparison.OrdinalIgnoreCase) || r.StartsWith(id + "_f", StringComparison.OrdinalIgnoreCase))).ToList();
                if (mine.Count == 0) { missing++; v.EnsurePath(p); pts.EnsurePath(p); at.EnsurePath(p); names.EnsurePath(p); } foreach (var g in mine) { put(p, g); shown.Add(g); }
            }
            else for (int i = 0; i < groups.Count; i++) { put(root.AppendElement(i), groups[i]); shown.Add(groups[i]); }
            if (missing > 0) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, missing + " element(s) have no such result in the file.");
            foreach (string n in notes) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, n);
            if (hi >= lo) Colours(shown, part, lo, hi, k2);
            da.SetDataTree(0, v); da.SetDataTree(1, pts); da.SetDataTree(2, at); da.SetDataTree(3, names); da.SetDataTree(4, gov); if (hi >= lo) da.SetData(5, new Interval(lo, hi));
            Message = kind.Components[part].Name + " [" + kind.Components[part].Unit + "]"; List<string> about = new List<string> { kind.Name + ", " + Message + ", " + title, "Axes: " + kind.Axes, file.Title }; about.AddRange(notes); da.SetDataList(6, about);
        }
        private static int DA(IGH_DataAccess da) { return da.Iteration; }
        private static Point3d P(double[] q, double k) { return new Point3d(q[0] * k, q[1] * k, q[2] * k); }

        private static readonly Color[] Ramp = { Color.FromArgb(0x2B, 0x3F, 0xC9), Color.FromArgb(0x1E, 0x9B, 0xD8), Color.FromArgb(0x2F, 0xB5, 0x6B), Color.FromArgb(0xE8, 0xC5, 0x2A), Color.FromArgb(0xE8, 0x7A, 0x1E), Color.FromArgb(0xC9, 0x22, 0x1C) };
        private static Color At(double v, double lo, double hi) { double t = hi > lo ? (v - lo) / (hi - lo) * 5 : 0; int i = Math.Max(0, Math.Min(4, (int)t)); double f = Math.Max(0, Math.Min(1, t - i)); Color a = Ramp[i], b = Ramp[i + 1]; return Color.FromArgb((int)(a.R + (b.R - a.R) * f), (int)(a.G + (b.G - a.G) * f), (int)(a.B + (b.B - a.B) * f)); }
        private void Colours(List<IGrouping<ResultElement, KeyValuePair<ResultRow, ResultCase>>> groups, int part, double lo, double hi, double k)
        {
            Mesh m = new Mesh();
            foreach (var g in groups)
            {
                List<ResultRow> r = g.Select(x => x.Key).ToList();
                if (g.Key.What == "surface" && g.Key.Points.Count > 2) { int n = m.Vertices.Count; Color c = At(r[0].Values[part], lo, hi); foreach (double[] q in g.Key.Points) { m.Vertices.Add(P(q, k)); m.VertexColors.Add(c); } if (g.Key.Points.Count == 3) m.Faces.AddFace(n, n + 1, n + 2); else m.Faces.AddFace(n, n + 1, n + 2, n + 3); }
                else for (int i = 0; i + 1 < r.Count; i++) if (r[i].Point != null && r[i + 1].Point != null) drawn.Add(new KeyValuePair<Line, Color>(new Line(P(r[i].Point, k), P(r[i + 1].Point, k)), At((r[i].Values[part] + r[i + 1].Values[part]) / 2, lo, hi)));
            }
            foreach (KeyValuePair<Line, Color> l in drawn) box.Union(l.Key.BoundingBox); if (m.Faces.Count > 0) { faces = m; box.Union(m.GetBoundingBox(false)); }
        }
        public override BoundingBox ClippingBox { get { BoundingBox b = base.ClippingBox; b.Union(box); return b; } }
        public override void DrawViewportWires(IGH_PreviewArgs args) { if (Hidden || Locked) return; foreach (KeyValuePair<Line, Color> l in drawn) args.Display.DrawLine(l.Key, l.Value, 5); }
        public override void DrawViewportMeshes(IGH_PreviewArgs args) { if (!Hidden && !Locked && faces != null) args.Display.DrawMeshFalseColors(faces); }
    }
}
