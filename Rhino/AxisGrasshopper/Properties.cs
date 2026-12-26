using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AxisBridge.Export;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Data;
using Grasshopper.Kernel.Types;
using Nextra.Results;

namespace AxisGrasshopper
{
    /// <summary>What Results, Properties and Section Data share: the results file, read once and again when it changes.</summary>
    internal sealed class FileOnce
    {
        private ResultFile file; private string read = ""; public ResultFile File { get { return file; } }
        /// <summary>Null, with a message on the component, when there is nothing to read.</summary>
        public ResultFile Read(GH_Component c, string path)
        {
            path = path.Trim('"'); if (path.Length == 0) return null; if (!path.EndsWith(ResultFile.Extension, StringComparison.OrdinalIgnoreCase)) path = ResultFile.PathFor(path);
            if (!System.IO.File.Exists(path)) { c.AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, "There is no results file at " + path + ". In AxisVM, open N. Results and choose Send to Rhino."); return null; }
            string stamp = path + System.IO.File.GetLastWriteTimeUtc(path).Ticks;
            if (file == null || stamp != read) try { file = ResultFile.Read(path); read = stamp; } catch (Exception ex) { c.AddRuntimeMessage(GH_RuntimeMessageLevel.Error, ex.Message); return null; }
            if (file.Properties.Count == 0) { c.AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, "This file has no section and material values: it was written by an older toolbox. Send it again from AxisVM."); return null; }
            return file;
        }
    }

    /// <summary>The section, material and stiffness of every member and surface, as AxisVM has them.</summary>
    public class PropertiesComponent : AxComponent
    {
        private static readonly string[] Main = { "EA", "EIy", "EIz", "GAy", "GAz", "GIt", "mass" };
        public PropertiesComponent() : base("Properties", "Props", "The section, material and stiffness AxisVM has for every member and surface. Needs no analysis.", "5 Results") { }
        public override Guid ComponentGuid => new Guid("5c0c4a57-6a4e-4d0f-9b5b-2f7e6d1a9c40");
        private readonly FileOnce once = new FileOnce();
        protected override int[] Extra => new[] { 3 };
        protected override IEnumerable<Pick> Picks => new[] { On(2, "Value", () => once.File == null ? Main : once.File.Model.Where(e => e.Material.Length > 0).GroupBy(e => e.What + e.Section + e.Material).SelectMany(g => ResultAttributes.Of(g.First(), once.File.Properties)).GroupBy(p => p.Key).Select(g => g.First()).Select(p => p.Name.Replace("|", "/") + (p.Unit.Length > 0 ? " [" + p.Unit + "]" : "") + "\t" + p.Key)) };
        protected override void RegisterInputParams(GH_InputParamManager p)
        {
            p.AddTextParameter("File", "File", "The file ending in " + ResultFile.Extension + ", or the link file it belongs to (the output of Send).", GH_ParamAccess.item);
            p.AddGenericParameter("Elements", "Elem", "Only these elements, one branch each in the same order. Leave empty for all.", GH_ParamAccess.list);
            p.AddTextParameter("Value", "Value", "The value for the output Value: EIy, sec_A, mat_fmk ... See the output Names.", GH_ParamAccess.item, "EIy");
            p.AddBooleanParameter("Read", "Read", "Change this to read the file again.", GH_ParamAccess.item, true); p[1].Optional = p[2].Optional = p[3].Optional = true;
        }
        protected override void RegisterOutputParams(GH_OutputParamManager p)
        {
            p.AddTextParameter("Element", "Elem", "AxisVM element of each branch.", GH_ParamAccess.tree); p.AddTextParameter("Section", "Sec", "Name of the section.", GH_ParamAccess.tree); p.AddTextParameter("Material", "Mat", "Name of the material.", GH_ParamAccess.tree);
            string[] about = { "Axial stiffness, kN.", "Bending stiffness about y (the strong axis of most sections), kNm².", "Bending stiffness about z, kNm².", "Shear stiffness along y, kN.", "Shear stiffness along z, kN.", "Torsional stiffness, kNm².", "Mass, kg/m; of surfaces kg/m²." };
            for (int i = 0; i < Main.Length; i++) p.AddNumberParameter(Main[i], Main[i], about[i], GH_ParamAccess.tree);
            p.AddGenericParameter("Value", "Val", "The value chosen at the input Value.", GH_ParamAccess.tree);
            p.AddTextParameter("Names", "Name", "All values there are, with their units.", GH_ParamAccess.tree); p.AddGenericParameter("All", "All", "All values, in the order of Names.", GH_ParamAccess.tree);
        }
        internal static IGH_Goo Goo(PropertyValue v) { return v == null ? null : v.IsText ? (IGH_Goo)new GH_String(v.Text) : new GH_Number(v.Value); }

        protected override void SolveInstance(IGH_DataAccess da)
        {
            ResultFile f = once.Read(this, Text(da, 0)); if (f == null) return; string want = Text(da, 2); if (want.Length == 0) want = "EIy";
            List<ResultElement> all = f.Model.Where(e => e.Material.Length > 0).ToList(); List<AxElementGoo> only = new List<AxElementGoo>(); bool some = da.GetDataList(1, only); GH_Path root = new GH_Path(da.Iteration);
            GH_Structure<GH_String>[] names = Enumerable.Range(0, 3).Select(i => new GH_Structure<GH_String>()).ToArray(); GH_Structure<GH_Number>[] main = Main.Select(m => new GH_Structure<GH_Number>()).ToArray();
            GH_Structure<IGH_Goo> value = new GH_Structure<IGH_Goo>(), rest = new GH_Structure<IGH_Goo>(); GH_Structure<GH_String> keys = new GH_Structure<GH_String>(); int missing = 0, without = 0; string unit = "";
            Action<GH_Path, ResultElement> put = (p, e) =>
            {
                List<PropertyValue> v = ResultAttributes.Of(e, f.Properties); names[0].Append(new GH_String(e.Title), p); names[1].Append(new GH_String(e.Section), p); names[2].Append(new GH_String(e.Material), p);
                for (int i = 0; i < Main.Length; i++) { PropertyValue m = v.FirstOrDefault(x => x.Key == Main[i]); if (m != null) main[i].Append(new GH_Number(m.Value), p); else main[i].EnsurePath(p); }
                PropertyValue w = v.FirstOrDefault(x => string.Equals(x.Key, want, StringComparison.OrdinalIgnoreCase)) ?? v.FirstOrDefault(x => x.Key.EndsWith("_" + want, StringComparison.OrdinalIgnoreCase));
                if (w == null) { without++; value.EnsurePath(p); } else { value.Append(Goo(w), p); unit = w.Unit; }
                foreach (PropertyValue x in v) { keys.Append(new GH_String(x.Key + (x.Unit.Length > 0 ? " [" + x.Unit + "]" : "")), p); rest.Append(Goo(x), p); }
            };
            if (some) for (int i = 0; i < only.Count; i++)
            {
                string id = only[i] == null || !only[i].IsValid ? "?" : ResultAttributes.ObjectOf(only[i].Value.Record.Id); GH_Path p = root.AppendElement(i); List<ResultElement> mine = all.Where(e => e.Rhino.Any(r => ResultAttributes.ObjectOf(r) == id)).ToList();
                if (mine.Count == 0) { missing++; foreach (var t in names) t.EnsurePath(p); foreach (var t in main) t.EnsurePath(p); value.EnsurePath(p); keys.EnsurePath(p); rest.EnsurePath(p); }
                // a curve that AxisVM divided has the same section all along: one value, not one per piece
                foreach (ResultElement e in mine.GroupBy(e => e.What + "|" + e.Section + "|" + e.Material + "|" + e.Thickness + "|" + e.Kdef).Select(g => g.First())) put(p, e);
            }
            else for (int i = 0; i < all.Count; i++) put(root.AppendElement(i), all[i]);
            if (missing > 0) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, missing + " element(s) are not in the file. Load the model in AxisVM and send the results again.");
            if (without > 0) AddRuntimeMessage(without == all.Count ? GH_RuntimeMessageLevel.Warning : GH_RuntimeMessageLevel.Remark, without + " element(s) have no value \"" + want + "\". The output Names shows what there is.");
            for (int i = 0; i < 3; i++) da.SetDataTree(i, names[i]); for (int i = 0; i < Main.Length; i++) da.SetDataTree(3 + i, main[i]); da.SetDataTree(10, value); da.SetDataTree(11, keys); da.SetDataTree(12, rest);
            Message = want + (unit.Length > 0 ? " [" + unit + "]" : "");
        }
    }

    /// <summary>All values of one section or material of the AxisVM model.</summary>
    public class SectionDataComponent : AxComponent
    {
        public SectionDataComponent() : base("Section Data", "SecData", "All values AxisVM has for one section or material: A, Iy, W, E, G, strengths.", "5 Results") { }
        public override Guid ComponentGuid => new Guid("5c0c4a57-6a4e-4d0f-9b5b-2f7e6d1a9c41");
        private readonly FileOnce once = new FileOnce();
        protected override int[] Extra => new[] { 3 };
        private PropertySet Chosen(string name) { return once.File == null ? null : once.File.Properties.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) ?? once.File.Properties.FirstOrDefault(p => string.Equals(p.Name.Replace(" ", ""), name.Replace(" ", ""), StringComparison.OrdinalIgnoreCase)); }
        protected override IEnumerable<Pick> Picks => new[]
        {
            On(1, "Name", () => once.File == null ? new[] { "First connect the results file\t" } : once.File.Properties.Select(p => (p.What == "section" ? "Sections" : "Materials") + "|" + p.Name.Replace("|", "/") + "\t" + p.Name)),
            On(2, "Value", () => { PropertySet s = Chosen(Reaches(1)); return s == null ? new[] { "Area\tA", "Moment of inertia about y\tIy", "Moment of inertia about z\tIz", "Modulus of elasticity\tE", "Shear modulus\tG", "Density\trho" } : s.Items.Select(i => i.Name.Replace("|", "/") + (i.Unit.Length > 0 ? " [" + i.Unit + "]" : "") + "\t" + i.Key); })
        };
        protected override void RegisterInputParams(GH_InputParamManager p)
        {
            p.AddTextParameter("File", "File", "The file ending in " + ResultFile.Extension + ", or the link file it belongs to (the output of Send).", GH_ParamAccess.item);
            p.AddTextParameter("Name", "Name", "Name of the section or material. Leave empty for the first.", GH_ParamAccess.item); p.AddTextParameter("Value", "Value", "For example Iy, A, E or fmk. Leave empty for the first.", GH_ParamAccess.item);
            p.AddBooleanParameter("Read", "Read", "Change this to read the file again.", GH_ParamAccess.item, true); p[1].Optional = p[2].Optional = p[3].Optional = true;
        }
        protected override void RegisterOutputParams(GH_OutputParamManager p)
        {
            p.AddGenericParameter("Value", "Val", "The chosen value.", GH_ParamAccess.item); p.AddTextParameter("Unit", "Unit", "Its unit.", GH_ParamAccess.item);
            p.AddTextParameter("Names", "Name", "All values there are.", GH_ParamAccess.list); p.AddGenericParameter("All", "All", "All values, in the order of Names.", GH_ParamAccess.list); p.AddTextParameter("Units", "Units", "All units.", GH_ParamAccess.list); p.AddTextParameter("In the model", "List", "All sections and materials.", GH_ParamAccess.list);
        }
        protected override void SolveInstance(IGH_DataAccess da)
        {
            ResultFile f = once.Read(this, Text(da, 0)); if (f == null) return; string name = Text(da, 1), want = Text(da, 2); PropertySet s = name.Length == 0 ? f.Properties[0] : Chosen(name); da.SetDataList(5, f.Properties.Select(p => p.Name));
            if (s == null) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "The model has no \"" + name + "\". It has " + string.Join(", ", f.Properties.Select(p => p.Name)) + "."); return; }
            da.SetDataList(2, s.Items.Select(i => i.Key)); da.SetDataList(3, s.Items.Select(PropertiesComponent.Goo)); da.SetDataList(4, s.Items.Select(i => i.Unit));
            PropertyValue v = want.Length == 0 ? s.Items.FirstOrDefault(i => !i.IsText) : s[want]; if (v == null) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, s.Name + " has no \"" + want + "\". Use " + string.Join(", ", s.Items.Select(i => i.Key)) + "."); return; }
            da.SetData(0, PropertiesComponent.Goo(v)); da.SetData(1, v.Unit); Message = s.Name + "\n" + v.Key + (v.Unit.Length > 0 ? " [" + v.Unit + "]" : "");
        }
    }
}
