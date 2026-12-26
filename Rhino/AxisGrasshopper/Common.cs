using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;
using AxisBridge.Attributes;
using AxisBridge.Export;
using AxisBridge.Library;
using AxisBridge.Loads;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Data;
using Grasshopper.Kernel.Special;
using Grasshopper.Kernel.Types;
using Rhino;
using Rhino.Display;
using Rhino.Geometry;

namespace AxisGrasshopper
{
    public class AxisGrasshopperInfo : GH_AssemblyInfo
    {
        public override string Name => "Nextra AxisVM";
        public override string Description => "Build AxisVM models in Grasshopper, send them, and read the results back.";
        public override Guid Id => new Guid("5c0c4a57-6a4e-4d0f-9b5b-2f7e6d1a9c01");
        public override string AuthorName => "Nextra";
        public override string AuthorContact => "https://nextra.studio/tools/axisvm-toolbox";
        public override string Version => "1.2.0";
        public override Bitmap Icon => Glyph.Draw("Model");
    }

    /// <summary>
    /// The base of all components. A component names the choices of its inputs in <see cref="Choices"/> or <see cref="Picks"/>; it then has a
    /// drop-down for each of them, and can put them on the canvas as value lists (Menus.cs). A new component is one class.
    /// </summary>
    public abstract partial class AxComponent : GH_Component
    {
        protected AxComponent(string name, string nick, string what, string group) : base(name, nick, what, "Nextra.AxisVM", group) { }
        protected virtual Dictionary<int, string[]> Choices => new Dictionary<int, string[]>();
        protected override Bitmap Icon => Glyph.Draw(GetType().Name.Replace("Component", ""));

        /// <summary>The same id for the same place in the same component, so AxisVM updates instead of building again.</summary>
        protected string IdFor(IGH_DataAccess da, int input)
        {
            string key = InstanceGuid.ToString("N") + "|" + da.ParameterTargetPath(0) + "|" + da.ParameterTargetIndex(0);
            using (MD5 md5 = MD5.Create()) return new Guid(md5.ComputeHash(Encoding.UTF8.GetBytes(key))).ToString();
        }
        protected string LabelFor(IGH_DataAccess da) { return NickName + " " + da.ParameterTargetPath(0) + "[" + da.ParameterTargetIndex(0) + "]"; }

        protected static string Text(IGH_DataAccess da, int i) { string s = null; return da.GetData(i, ref s) ? (s ?? "").Trim() : ""; }
        protected static string N(double v) { return v.ToString("G10", CultureInfo.InvariantCulture); }
        protected static string N(Vector3d v) { return N(v.X) + "," + N(v.Y) + "," + N(v.Z); }

        /// <summary>One of the choices whatever its case; adds an error and gives null when it is none of them.</summary>
        protected string OneOf(string value, string what, params string[] of)
        {
            foreach (string o in of) if (string.Equals(o, value, StringComparison.OrdinalIgnoreCase)) return o;
            AddRuntimeMessage(GH_RuntimeMessageLevel.Error, what + " \"" + value + "\" is not known. Use " + string.Join(", ", of) + "."); return null;
        }

        protected void Loads(IGH_DataAccess da, int input, AxElement e, AxGeomKind kind)
        {
            List<AxLoadGoo> loads = new List<AxLoadGoo>(); if (!da.GetDataList(input, loads)) return;
            foreach (AxLoadGoo g in loads.Where(x => x != null && x.Value != null))
            {
                LoadKind k; string why = g.Value.KindOn(kind, out k);
                if (why != null) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, why); continue; }
                e.AddLoad(k, g.Value);
            }
        }

        /// <summary>Extra attributes as "Ax_Key=value", for what has no input of its own.</summary>
        protected void More(IGH_DataAccess da, int input, AxElement e)
        {
            List<string> more = new List<string>(); if (!da.GetDataList(input, more)) return;
            foreach (string m in more) { string why = e.Set(m); if (why != null) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, why); }
        }

        protected void Fits(AxElement e, AxGeomKind kind)
        {
            foreach (string gone in e.DropWhatDoesNotFit(kind)) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, gone);
        }
    }

    /// <summary>One element of the AxisVM model: geometry with Ax_* attributes, exactly what an object tagged in Rhino is.</summary>
    public sealed class AxElement
    {
        public readonly AxRecord Record;
        /// <summary>Sections defined on the wire, so the model's library gets them without a separate component.</summary>
        public readonly List<LibSection> Sections = new List<LibSection>();
        public readonly List<KeyValuePair<LoadKind, LoadRow>> LoadRows = new List<KeyValuePair<LoadKind, LoadRow>>();
        public AxElement(string id, GeometryBase g, string label) { Record = new AxRecord { Id = id, Geometry = g, Label = label }; }
        public AxElement(AxElement o)
        {
            Record = new AxRecord { Id = o.Record.Id, Geometry = o.Record.Geometry, Label = o.Record.Label, Attrs = new Dictionary<string, string>(o.Record.Attrs, StringComparer.OrdinalIgnoreCase) };
            Sections.AddRange(o.Sections); LoadRows.AddRange(o.LoadRows);
        }
        public AxGeomKind Kind { get { return AxClassify.KindOf(Record.Geometry, Record.Attrs); } }
        public string this[string key] { get { string v; return Record.Attrs.TryGetValue(key, out v) ? v : ""; } set { if (string.IsNullOrWhiteSpace(value)) Record.Attrs.Remove(key); else Record.Attrs[key] = value.Trim(); } }

        public void AddLoad(LoadKind kind, AxLoad load)
        {
            string family = kind == LoadKind.Nodal ? AxKeys.NodalLoad : kind == LoadKind.MemberPoint || kind == LoadKind.SurfacePoint ? AxKeys.PointLoad : AxKeys.DistLoad;
            Record.Attrs[AxKeys.FamilyKey(family, AttrReader.GetFamily(Record.Attrs, family).Count)] = load.Row.Format(kind);
            LoadRows.Add(new KeyValuePair<LoadKind, LoadRow>(kind, load.Row));
        }

        /// <summary>The loads that stand in the attributes, of an object tagged in Rhino or typed into More: for the list of load cases and the arrows.</summary>
        public void ReadLoads()
        {
            AxGeomKind on = Kind; LoadRows.Clear();
            foreach (string family in new[] { AxKeys.NodalLoad, AxKeys.PointLoad, AxKeys.DistLoad })
            {
                LoadKind kind = family == AxKeys.NodalLoad ? LoadKind.Nodal : on == AxGeomKind.Domain ? (family == AxKeys.PointLoad ? LoadKind.SurfacePoint : LoadKind.SurfaceArea) : family == AxKeys.PointLoad ? LoadKind.MemberPoint : LoadKind.MemberDist;
                foreach (string text in AttrReader.GetFamily(Record.Attrs, family)) if (LoadRow.TryParse(kind, text, out LoadRow row)) LoadRows.Add(new KeyValuePair<LoadKind, LoadRow>(kind, row));
            }
        }

        /// <summary>"Ax_Key=value"; null when it was set, otherwise what is wrong with it.</summary>
        public string Set(string text)
        {
            int at = (text ?? "").IndexOf('='); if (at <= 0) return "\"" + text + "\" is not Ax_Key=value.";
            string key = text.Substring(0, at).Trim(); if (!key.StartsWith(AxKeys.Prefix, StringComparison.OrdinalIgnoreCase)) key = AxKeys.Prefix + key;
            if (!AxKeys.IsKnown(key)) return key + " is not an attribute AxisVM knows.";
            this[key] = text.Substring(at + 1); string b = AxKeys.BaseKey(key); if (b == AxKeys.NodalLoad || b == AxKeys.PointLoad || b == AxKeys.DistLoad) ReadLoads(); return null;
        }

        public List<string> DropWhatDoesNotFit(AxGeomKind kind)
        {
            List<string> gone = new List<string>();
            foreach (string key in Record.Attrs.Keys.ToList())
            {
                string b = AxKeys.BaseKey(key);
                bool ok = kind == AxGeomKind.Point ? AxSchema.PointKeyApplies(b) : kind == AxGeomKind.Line ? AxSchema.LineKeyApplies(this[AxKeys.Type], b) : AxSchema.SurfaceKeyApplies(this[AxKeys.FeType], b);
                if (ok) continue;
                Record.Attrs.Remove(key); gone.Add(b.Substring(3) + " does not belong on a " + (kind == AxGeomKind.Line ? this[AxKeys.Type] : kind == AxGeomKind.Domain ? this[AxKeys.FeType] : "node") + " and is left out.");
            }
            return gone;
        }
        public override string ToString()
        {
            string[] about = { this[AxKeys.Section], this[AxKeys.Material], this[AxKeys.Thickness].Length > 0 ? "t " + this[AxKeys.Thickness] : "", this[AxKeys.Support].Length > 0 ? "support " + this[AxKeys.Support] : "", LoadRows.Count > 0 ? LoadRows.Count + (LoadRows.Count == 1 ? " load" : " loads") : "" };
            string type = Kind == AxGeomKind.Line ? this[AxKeys.Type] : Kind == AxGeomKind.Domain ? this[AxKeys.FeType] : "Node";
            return string.Join(", ", new[] { type }.Concat(about).Where(s => s.Length > 0));
        }
    }

    public sealed class AxElementGoo : GH_Goo<AxElement>, IGH_PreviewData
    {
        public AxElementGoo() { }
        public AxElementGoo(AxElement e) { Value = e; }
        public override bool IsValid => Value != null && Value.Record.Geometry != null;
        public override string TypeName => "AxisVM element";
        public override string TypeDescription => "Geometry with the attributes AxisVM needs";
        public override IGH_Goo Duplicate() { return new AxElementGoo(Value == null ? null : new AxElement(Value)); }
        public override string ToString() { return Value == null ? "Empty" : Value.ToString(); }
        public override bool CastTo<Q>(ref Q target)
        {
            if (Value == null) return false;
            if (typeof(Q).IsAssignableFrom(typeof(GH_String))) { target = (Q)(object)new GH_String(Value.ToString()); return true; }
            object g = GH_Convert.ToGoo(Value.Record.Geometry.Duplicate()); if (g is Q) { target = (Q)g; return true; }
            return false;
        }
        public BoundingBox ClippingBox => IsValid ? Value.Record.Geometry.GetBoundingBox(false) : BoundingBox.Empty;
        public void DrawViewportWires(GH_PreviewWireArgs args) { if (IsValid) Preview.Wires(Value, args.Pipeline, args.Color); }
        public void DrawViewportMeshes(GH_PreviewMeshArgs args) { if (IsValid) Preview.Shaded(Value, args.Pipeline, args.Material); }
    }

    /// <summary>A load before it is put on something: the element decides whether it is nodal, on a member or on a surface.</summary>
    public sealed class AxLoad
    {
        public LoadRow Row; public bool Concentrated, Placed;
        public string KindOn(AxGeomKind on, out LoadKind kind)
        {
            kind = LoadKind.Nodal;
            if (on == AxGeomKind.Point) return Concentrated ? null : "A distributed load cannot stand on a node; it is left out.";
            if (on == AxGeomKind.Line) { kind = Concentrated ? LoadKind.MemberPoint : LoadKind.MemberDist; return Row.System == "Projected" ? "Projected loads are for surfaces only; it is left out." : null; }
            if (Concentrated && !Placed) return "A point load on a surface needs its Point; it is left out.";
            kind = Concentrated ? LoadKind.SurfacePoint : LoadKind.SurfaceArea; return null;
        }
        public override string ToString() { return Row.Case + ": " + Row.Summary(Concentrated ? LoadKind.MemberPoint : LoadKind.MemberDist); }
    }
    public sealed class AxLoadGoo : GH_Goo<AxLoad>
    {
        public AxLoadGoo() { }
        public AxLoadGoo(AxLoad l) { Value = l; }
        public override bool IsValid => Value != null;
        public override string TypeName => "AxisVM load";
        public override string TypeDescription => "A point load or a distributed load";
        public override IGH_Goo Duplicate() { return new AxLoadGoo(Value == null ? null : new AxLoad { Row = Value.Row.Clone(), Concentrated = Value.Concentrated, Placed = Value.Placed }); }
        public override string ToString() { return Value == null ? "Empty" : Value.ToString(); }
    }

    public sealed class AxSectionGoo : GH_Goo<LibSection>
    {
        public AxSectionGoo() { }
        public AxSectionGoo(LibSection s) { Value = s; }
        public override bool IsValid => Value != null && Value.Name.Length > 0;
        public override string TypeName => "AxisVM section";
        public override string TypeDescription => "A cross-section";
        public override IGH_Goo Duplicate() { return new AxSectionGoo(Value); }
        public override string ToString() { return Value == null ? "Empty" : Value.Name + " (" + Value.Describe() + ")"; }
        public override bool CastFrom(object source) { string s; if (!GH_Convert.ToString(source, out s, GH_Conversion.Both) || string.IsNullOrWhiteSpace(s)) return false; Value = Parse(s); return true; }
        public override bool CastTo<Q>(ref Q target) { if (Value != null && typeof(Q).IsAssignableFrom(typeof(GH_String))) { target = (Q)(object)new GH_String(Value.Name); return true; } return false; }

        /// <summary>"300x500" is a rectangle in mm, as in the dialogs; anything else is a profile of the AxisVM catalogue.</summary>
        public static LibSection Parse(string name)
        {
            double b, h; name = name.Trim();
            return AxLibrary.TryParseRect(name, out b, out h) ? new LibSection { Name = name, Shape = LibSection.Rectangle, B = b, H = h } : new LibSection { Name = name };
        }
    }

    public sealed class AxCombinationGoo : GH_Goo<LibCombination>
    {
        public AxCombinationGoo() { }
        public AxCombinationGoo(LibCombination c) { Value = c; }
        public override bool IsValid => Value != null && Value.Terms.Count > 0;
        public override string TypeName => "AxisVM combination";
        public override string TypeDescription => "A load combination";
        public override IGH_Goo Duplicate() { return new AxCombinationGoo(Value); }
        public override string ToString() { return Value == null ? "Empty" : Value.Name + " (" + Value.Type + ") = " + string.Join(" + ", Value.Terms.Select(t => t.Factor.ToString("0.###", CultureInfo.InvariantCulture) + " " + t.Case)); }
    }

    /// <summary>The whole model, checked and ready to send.</summary>
    public sealed class AxModel
    {
        public ExportModelDto Dto; public ExportResult Result; public List<AxElement> Elements;
        public override string ToString() { return Result.PointCount + " nodes, " + Result.LineCount + " members, " + Result.DomainCount + " surfaces, " + Dto.Library.LoadCases.Count + " load cases"; }
    }
    public sealed class AxModelGoo : GH_Goo<AxModel>
    {
        public AxModelGoo() { }
        public AxModelGoo(AxModel m) { Value = m; }
        public override bool IsValid => Value != null;
        public override string TypeName => "AxisVM model";
        public override string TypeDescription => "All elements and the library";
        public override IGH_Goo Duplicate() { return new AxModelGoo(Value); }
        public override string ToString() { return Value == null ? "Empty" : Value.ToString(); }
    }

    /// <summary>How elements look in the viewport: members, slabs, supports and load arrows.</summary>
    internal static class Preview
    {
        private static readonly Color Support = Color.FromArgb(0x13, 0x8A, 0x3E), Load = Color.FromArgb(0xC0, 0x27, 0x1B);
        public static void Wires(AxElement e, DisplayPipeline d, Color c)
        {
            GeometryBase g = e.Record.Geometry; double unit = RhinoMath.UnitScale(UnitSystem.Meters, RhinoDoc.ActiveDoc == null ? UnitSystem.Meters : RhinoDoc.ActiveDoc.ModelUnitSystem);
            Curve curve = g as Curve; Rhino.Geometry.Point p = g as Rhino.Geometry.Point; Brep b = g as Brep;
            if (curve != null) d.DrawCurve(curve, c, e[AxKeys.Type] == AxSchema.Simple ? 1 : 4);
            if (b != null) d.DrawBrepWires(b, c, 0);
            if (g is Mesh m) d.DrawMeshWires(m, c);
            if (p != null) d.DrawPoint(p.Location, e[AxKeys.Support].Length > 0 ? PointStyle.Square : PointStyle.RoundSimple, 7, e[AxKeys.Support].Length > 0 ? Support : c);
            foreach (KeyValuePair<LoadKind, LoadRow> l in e.LoadRows) Arrow(e, l.Key, l.Value, d, unit);
        }
        private static void Arrow(AxElement e, LoadKind k, LoadRow r, DisplayPipeline d, double unit)
        {
            Vector3d f = new Vector3d(r.V[0], r.V[1], r.V[2]); if (!f.Unitize()) return; f *= 0.6 * unit;
            Curve c = e.Record.Geometry as Curve;
            if (k == LoadKind.Nodal) One(d, ((Rhino.Geometry.Point)e.Record.Geometry).Location, f);
            else if (k == LoadKind.MemberPoint && c != null) One(d, r.ByLength ? c.PointAtLength(r.Pos) : c.PointAtNormalizedLength(r.Pos), f);
            else if (k == LoadKind.MemberDist && c != null) for (int i = 0; i <= 6; i++) { double t = r.From + ((double.IsNaN(r.To) ? 1 : r.To) - r.From) * i / 6; One(d, r.ByLength ? c.PointAtNormalizedLength(i / 6.0) : c.PointAtNormalizedLength(t), f * 0.6); }
            else if (k == LoadKind.SurfacePoint) One(d, new Point3d(r.X, r.Y, r.Z), f);
            else { BoundingBox b = e.Record.Geometry.GetBoundingBox(false); One(d, b.Center, f); }
        }
        private static void One(DisplayPipeline d, Point3d at, Vector3d f) { d.DrawArrow(new Line(at - f, at), Load, 0, 0.3); }
        public static void Shaded(AxElement e, DisplayPipeline d, DisplayMaterial m) { Brep b = e.Record.Geometry as Brep; if (b != null) d.DrawBrepShaded(b, m); Mesh s = e.Record.Geometry as Mesh; if (s != null) d.DrawMeshShaded(s, m); }
    }

    /// <summary>The component pictures, drawn here so a new component needs no picture file.</summary>
    internal static class Glyph
    {
        private static readonly Color Ink = Color.FromArgb(0x0E, 0x1A, 0x2B), Blue = Color.FromArgb(0x1F, 0x55, 0xD6), Red = Color.FromArgb(0xC0, 0x27, 0x1B), Green = Color.FromArgb(0x13, 0x8A, 0x3E);
        public static Bitmap Draw(string name)
        {
            Bitmap b = new Bitmap(24, 24);
            using (Graphics g = Graphics.FromImage(b)) using (Pen ink = new Pen(Ink, 1.6f)) using (Pen blue = new Pen(Blue, 2.6f)) using (Pen red = new Pen(Red, 1.8f) { CustomEndCap = new AdjustableArrowCap(3, 3) }) using (Pen green = new Pen(Green, 1.8f)) using (Brush soft = new SolidBrush(Color.FromArgb(90, Blue))) using (Brush solid = new SolidBrush(Blue)) using (Brush white = new SolidBrush(Color.White))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias; PointF[] plate = { new PointF(2, 15), new PointF(9, 8), new PointF(22, 8), new PointF(15, 15) }, tri = { new PointF(12, 9), new PointF(6, 19), new PointF(18, 19) };
                switch (name)
                {
                    case "Node": g.FillEllipse(solid, 7, 3, 10, 10); g.DrawLine(green, 5, 20, 19, 20); g.DrawLine(green, 12, 13, 12, 20); break;
                    case "Member": g.DrawLine(blue, 3, 19, 21, 6); g.FillEllipse(white, 1, 17, 5, 5); g.DrawEllipse(ink, 1, 17, 5, 5); g.FillEllipse(white, 18, 3, 5, 5); g.DrawEllipse(ink, 18, 3, 5, 5); break;
                    case "Surface": g.FillPolygon(soft, plate); g.DrawPolygon(ink, plate); break;
                    case "Support": g.DrawPolygon(green, tri); g.DrawLine(green, 3, 21, 21, 21); g.DrawLine(blue, 3, 7, 21, 7); break;
                    case "Release": g.DrawLine(blue, 2, 12, 8, 12); g.DrawLine(blue, 16, 12, 22, 12); g.DrawEllipse(ink, 8, 8, 8, 8); break;
                    case "Section": g.DrawLine(blue, 5, 4, 19, 4); g.DrawLine(blue, 5, 20, 19, 20); g.DrawLine(blue, 12, 4, 12, 20); break;
                    case "PointLoad": g.DrawLine(red, 12, 2, 12, 16); g.DrawLine(blue, 3, 19, 21, 19); break;
                    case "DistributedLoad": for (int i = 0; i < 4; i++) g.DrawLine(red, 4 + 5.3f * i, 4, 4 + 5.3f * i, 16); g.DrawLine(ink, 3, 4, 21, 4); g.DrawLine(blue, 3, 19, 21, 19); break;
                    case "Combination": g.DrawLine(red, 6, 3, 6, 13); g.DrawLine(red, 18, 3, 18, 13); g.DrawLine(ink, 9, 8, 15, 8); g.DrawLine(ink, 12, 5, 12, 11); g.DrawLine(blue, 3, 19, 21, 19); break;
                    case "Material": g.FillRectangle(soft, 4, 4, 16, 16); g.DrawRectangle(ink, 4, 4, 16, 16); g.DrawLine(blue, 5, 19, 19, 5); break;
                    case "Profile": g.DrawLine(blue, 3, 4, 15, 4); g.DrawLine(blue, 3, 20, 15, 20); g.DrawLine(blue, 9, 4, 9, 20); g.DrawLine(ink, 17, 10, 23, 10); g.DrawLine(ink, 17, 14, 23, 14); break;
                    case "LoadCase": g.DrawRectangle(ink, 3, 3, 18, 18); g.DrawLine(red, 12, 5, 12, 18); break;
                    case "Spring": g.DrawLines(blue, new[] { new PointF(2, 12), new PointF(6, 12), new PointF(8, 5), new PointF(12, 19), new PointF(16, 5), new PointF(18, 12), new PointF(22, 12) }); break;
                    case "Example": g.DrawEllipse(ink, 3, 3, 18, 18); g.FillPolygon(Brushes.RoyalBlue, new[] { new PointF(10, 7), new PointF(17, 12), new PointF(10, 17) }); break;
                    case "Send": g.DrawRectangle(ink, 2, 6, 9, 12); g.DrawLine(red, 8, 12, 22, 12); break;
                    case "Bake": g.FillPolygon(soft, plate); g.DrawPolygon(ink, plate); g.DrawLine(red, 12, 1, 12, 11); break;
                    case "FromRhino": g.DrawRectangle(ink, 13, 6, 9, 12); g.DrawLine(red, 2, 12, 15, 12); break;
                    case "EditElement": g.DrawLine(blue, 2, 19, 14, 10); for (int i = 0; i < 3; i++) g.DrawLine(ink, 13, 4 + 4 * i, 22, 4 + 4 * i); break;
                    case "Properties": g.DrawLine(blue, 2, 5, 12, 5); g.DrawLine(blue, 2, 19, 12, 19); g.DrawLine(blue, 7, 5, 7, 19); for (int i = 0; i < 3; i++) g.DrawLine(ink, 14, 7 + 5 * i, 22, 7 + 5 * i); break;
                    case "SectionData": g.FillRectangle(soft, 2, 4, 9, 16); g.DrawRectangle(ink, 2, 4, 9, 16); for (int i = 0; i < 3; i++) g.DrawLine(ink, 14, 7 + 5 * i, 22, 7 + 5 * i); break;
                    case "Results": g.DrawLine(ink, 2, 6, 22, 6); using (GraphicsPath p = new GraphicsPath()) { p.AddBezier(2, 6, 7, 24, 17, 24, 22, 6); p.CloseFigure(); g.FillPath(soft, p); g.DrawPath(blue, p); } break;
                    default: g.DrawLine(blue, 4, 21, 4, 8); g.DrawLine(blue, 20, 21, 20, 8); g.DrawLine(blue, 3, 8, 21, 8); g.FillPolygon(soft, new[] { new PointF(4, 8), new PointF(8, 3), new PointF(23, 3), new PointF(20, 8) }); break;
                }
            }
            return b;
        }
    }
}
