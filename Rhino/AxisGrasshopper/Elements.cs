using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using AxisBridge.Attributes;
using AxisBridge.Library;
using AxisBridge.Loads;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Types;
using Rhino.Geometry;

namespace AxisGrasshopper
{
    public class NodeComponent : AxComponent
    {
        public NodeComponent() : base("Node", "Node", "A node with a support, loads, or both.", "1 Elements") { }
        public override Guid ComponentGuid => new Guid("5c0c4a57-6a4e-4d0f-9b5b-2f7e6d1a9c10");
        protected override IEnumerable<Pick> Picks => new[] { On(1, "Support", () => Lists.Supports) };
        protected override void RegisterInputParams(GH_InputParamManager p)
        {
            p.AddPointParameter("Point", "Pt", "Where the node is.", GH_ParamAccess.item);
            p.AddTextParameter("Support", "Supp", "fixed, pinned, roller-z, or the output of Support. Leave empty for no support.", GH_ParamAccess.item);
            p.AddGenericParameter("Loads", "Load", "Point Load.", GH_ParamAccess.list);
            p.AddTextParameter("More", "More", "Other attributes as Ax_Key=value, for example Ax_Parts=Frame A.", GH_ParamAccess.list);
            for (int i = 1; i < 4; i++) p[i].Optional = true;
        }
        protected override void RegisterOutputParams(GH_OutputParamManager p) { p.AddGenericParameter("Element", "Elem", "Goes into Model.", GH_ParamAccess.item); }
        protected override void SolveInstance(IGH_DataAccess da)
        {
            Point3d at = Point3d.Unset; if (!da.GetData(0, ref at)) return;
            AxElement e = new AxElement(IdFor(da, 0), new Rhino.Geometry.Point(at), LabelFor(da));
            e[AxKeys.Support] = Text(da, 1); Loads(da, 2, e, AxGeomKind.Point); More(da, 3, e);
            if (e.Record.Attrs.Count == 0) e[AxKeys.Type] = AxSchema.Simple;
            Fits(e, AxGeomKind.Point); da.SetData(0, new AxElementGoo(e));
        }
    }

    public class MemberComponent : AxComponent
    {
        public MemberComponent() : base("Member", "Member", "A beam, rib, truss, spring or link on a line, an arc or a polyline.", "1 Elements") { }
        public override Guid ComponentGuid => new Guid("5c0c4a57-6a4e-4d0f-9b5b-2f7e6d1a9c11");
        protected override int[] Extra => new[] { 1, 4, 6, 7, 8, 9 };
        protected override IEnumerable<Pick> Picks
        {
            get
            {
                string t = AxSchema.NormalizeLineType(Reaches(1)); bool solid = t == AxSchema.Beam || t == AxSchema.Rib || t == AxSchema.Truss;
                return new[] { On(1, "Type", () => AxSchema.LineTypes), On(2, "Material", Lists.Materials, !solid), On(3, "Section", Lists.Sections, !solid), On(4, "Ends", () => Lists.Ends, !solid || t == AxSchema.Truss, true, "", "rigid"), On(8, "Line support", () => Lists.Supports, false, true, "", "none") };
            }
        }
        protected override void RegisterInputParams(GH_InputParamManager p)
        {
            p.AddCurveParameter("Curve", "Curve", "The axis. Local x runs from its start to its end.", GH_ParamAccess.item);
            p.AddTextParameter("Type", "Type", string.Join(", ", AxSchema.LineTypes) + ".", GH_ParamAccess.item, AxSchema.Beam);
            p.AddTextParameter("Material", "Mat", "Name in the AxisVM catalogue, for example S355, C30/37 or GL24h.", GH_ParamAccess.item);
            p.AddGenericParameter("Section", "Sec", "A profile name (IPE300), a rectangle in mm (300x500), or the output of Section.", GH_ParamAccess.item);
            p.AddTextParameter("Release", "Ends", "fix, pin, semi-pin, or the output of Release. Leave empty for rigid ends.", GH_ParamAccess.item);
            p.AddGenericParameter("Loads", "Load", "Point Load and Distributed Load.", GH_ParamAccess.list);
            p.AddVectorParameter("Local z", "LZ", "Direction of local z. Leave empty for AxisVM's own.", GH_ParamAccess.item);
            p.AddVectorParameter("Eccentricity", "Ecc", "Offset of the axis, in the units of the model.", GH_ParamAccess.item);
            p.AddTextParameter("Support", "Supp", "A support along the line (per metre): fixed, pinned, roller-z, or the output of Support.", GH_ParamAccess.item);
            p.AddTextParameter("More", "More", "Other attributes as Ax_Key=value, for example Ax_Stiffness=1000,1000,1000,0,0,0 for a spring.", GH_ParamAccess.list);
            for (int i = 2; i < 10; i++) p[i].Optional = true;
        }
        protected override void RegisterOutputParams(GH_OutputParamManager p) { p.AddGenericParameter("Element", "Elem", "Goes into Model.", GH_ParamAccess.item); }
        protected override void SolveInstance(IGH_DataAccess da)
        {
            Curve c = null; if (!da.GetData(0, ref c) || c == null) return;
            string raw = Text(da, 1), type = AxSchema.NormalizeLineType(raw); if (type == null) { OneOf(raw, "The type", AxSchema.LineTypes); return; }
            AxElement e = new AxElement(IdFor(da, 0), c.DuplicateCurve(), LabelFor(da)); e[AxKeys.Type] = type;
            e[AxKeys.Material] = Text(da, 2);
            object s = null; if (da.GetData(3, ref s) && s != null && !(s is GH_String && string.IsNullOrWhiteSpace(((GH_String)s).Value)))
            {
                AxSectionGoo g = s as AxSectionGoo; if (g == null) { g = new AxSectionGoo(); if (!g.CastFrom(s)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "The section must be a name or the output of Section."); return; } }
                e[AxKeys.Section] = g.Value.Name; e.Sections.Add(g.Value);
            }
            e[AxKeys.Release] = Text(da, 4); Loads(da, 5, e, AxGeomKind.Line);
            Vector3d v = Vector3d.Zero; if (da.GetData(6, ref v) && !v.IsTiny()) e[AxKeys.LocalAxis] = N(v); v = Vector3d.Zero; if (da.GetData(7, ref v) && !v.IsTiny()) e[AxKeys.Eccentricity] = N(v);
            e[AxKeys.Support] = Text(da, 8); More(da, 9, e); Fits(e, AxGeomKind.Line);
            if (type == AxSchema.Beam || type == AxSchema.Rib || type == AxSchema.Truss) { if (e[AxKeys.Material].Length == 0) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, "Give a material: AxisVM cannot calculate the member without one."); if (e[AxKeys.Section].Length == 0) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, "Give a section: AxisVM cannot calculate the member without one."); }
            da.SetData(0, new AxElementGoo(e));
        }
    }

    public class SurfaceComponent : AxComponent
    {
        public SurfaceComponent() : base("Surface", "Surface", "A shell, plate or membrane, or a load panel, on a planar surface, a polysurface or a mesh.", "1 Elements") { }
        public override Guid ComponentGuid => new Guid("5c0c4a57-6a4e-4d0f-9b5b-2f7e6d1a9c12");
        protected override int[] Extra => new[] { 1, 5, 6, 7, 8 };
        protected override IEnumerable<Pick> Picks
        {
            get { string t = AxSchema.NormalizeSurfaceType(Reaches(1)); bool panel = t != null && AxSchema.IsLoadPanel(t); return new[] { On(1, "Type", () => AxSchema.SurfaceTypes), On(2, "Material", Lists.Materials, panel), On(6, "Spans", () => Lists.Spans, !panel || !AxSchema.SurfaceKeyApplies(t, AxKeys.SpanDirection)) }; }
        }
        protected override void RegisterInputParams(GH_InputParamManager p)
        {
            p.AddGeometryParameter("Surface", "Srf", "A surface, polysurface or mesh. Each flat face becomes one domain.", GH_ParamAccess.item);
            p.AddTextParameter("Type", "Type", string.Join(", ", AxSchema.SurfaceTypes) + ".", GH_ParamAccess.item, AxSchema.Shell);
            p.AddTextParameter("Material", "Mat", "Name in the AxisVM catalogue, for example C30/37. Not for load panels.", GH_ParamAccess.item);
            p.AddNumberParameter("Thickness", "t", "In the units of the model. Not for load panels.", GH_ParamAccess.item);
            p.AddGenericParameter("Loads", "Load", "Distributed Load (per area), or Point Load with a Point.", GH_ParamAccess.list);
            p.AddTextParameter("Foundation", "Found", "Elastic foundation in kN/m/m²: kz, or kx,ky,kz.", GH_ParamAccess.item);
            p.AddTextParameter("Span", "Span", "One-way load panel: auto (shorter span), autolong, x, y, z, or a direction as x,y,z.", GH_ParamAccess.item);
            p.AddGenericParameter("Load targets", "To", "Two-way load panel: the elements that receive its load. Leave empty for all.", GH_ParamAccess.list);
            p.AddTextParameter("More", "More", "Other attributes as Ax_Key=value.", GH_ParamAccess.list);
            for (int i = 2; i < 9; i++) p[i].Optional = true;
        }
        protected override void RegisterOutputParams(GH_OutputParamManager p) { p.AddGenericParameter("Element", "Elem", "Goes into Model.", GH_ParamAccess.item); }
        protected override void SolveInstance(IGH_DataAccess da)
        {
            IGH_GeometricGoo g = null; if (!da.GetData(0, ref g) || g == null) return;
            GeometryBase geo = GH_Convert.ToGeometryBase(g); Curve edge = geo as Curve;
            if (edge != null) { Brep[] made = edge.IsClosed ? Brep.CreatePlanarBreps(edge, 0.001) : null; geo = made == null || made.Length == 0 ? null : made[0]; }
            if (geo is Surface sf) geo = sf.ToBrep(); if (geo is Extrusion ex) geo = ex.ToBrep();
            if (!(geo is Brep) && !(geo is Mesh)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Give a surface, a polysurface, a mesh or a closed flat curve."); return; }
            string raw = Text(da, 1), type = AxSchema.NormalizeSurfaceType(raw); if (type == null) { OneOf(raw, "The type", AxSchema.SurfaceTypes); return; }
            AxElement e = new AxElement(IdFor(da, 0), geo.Duplicate(), LabelFor(da)); e[AxKeys.FeType] = type; e[AxKeys.Material] = Text(da, 2);
            double t = 0; if (da.GetData(3, ref t)) { if (t <= 0) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "The thickness must be more than 0."); return; } e[AxKeys.Thickness] = N(t); }
            Loads(da, 4, e, AxGeomKind.Domain); e[AxKeys.SurfaceSupport] = Text(da, 5); e[AxKeys.SpanDirection] = Text(da, 6);
            List<AxElementGoo> to = new List<AxElementGoo>(); if (da.GetDataList(7, to)) e[AxKeys.LoadTargets] = string.Join(";", to.Where(x => x != null && x.IsValid).Select(x => x.Value.Record.Id));
            More(da, 8, e); Fits(e, AxGeomKind.Domain);
            if (!AxSchema.IsLoadPanel(type)) { if (e[AxKeys.Material].Length == 0) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, "Give a material: AxisVM cannot calculate the surface without one."); if (t <= 0) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, "Give a thickness, or AxisVM uses 200 mm."); }
            da.SetData(0, new AxElementGoo(e));
        }
    }

    public class SupportComponent : AxComponent
    {
        public SupportComponent() : base("Support", "Support", "A support by direction: fix, free, or a stiffness.", "2 Attributes") { }
        public override Guid ComponentGuid => new Guid("5c0c4a57-6a4e-4d0f-9b5b-2f7e6d1a9c13");
        private static readonly string[] Names = { "X", "Y", "Z", "XX", "YY", "ZZ" };
        private static readonly string[] Presets = { "Pinned\tfix,fix,fix,free,free,free", "Fixed\tfix,fix,fix,fix,fix,fix", "Roller, only Z held\tfree,free,fix,free,free,free", "Slides along X\tfree,fix,fix,free,free,free", "Slides along Y\tfix,free,fix,free,free,free", "Held sideways, free in Z\tfix,fix,free,free,free,free" };
        protected override int[] Extra => new[] { 0, 1, 2, 3, 4, 5 };
        protected override IEnumerable<Pick> Picks
        {
            get
            {
                yield return new Pick { Label = "Preset", From = () => Presets, Now = () => { string v = string.Join(",", Enumerable.Range(0, 6).Select(Own)); return Presets.Any(p => p.EndsWith("\t" + v)) ? v : "your own"; }, Set = v => { string[] six = v.Split(','); for (int i = 0; i < 6; i++) if (Params.Input[i].SourceCount == 0) Fill(i, six[i]); } };
                for (int i = 0; i < 6; i++) yield return On(i, i < 3 ? "Along " + Names[i] : "About " + Names[i].Substring(1), () => Lists.Stiffness, false, true);
            }
        }
        protected override void RegisterInputParams(GH_InputParamManager p)
        {
            for (int i = 0; i < 6; i++) p.AddTextParameter(Names[i], Names[i], (i < 3 ? "Movement along " + Names[i] + ": fix, free, or a stiffness in kN/m" : "Rotation about " + Names[i].Substring(1) + ": fix, free, or a stiffness in kNm/rad") + " (per metre when the support is on a line).", GH_ParamAccess.item, i < 3 ? "fix" : "free");
        }
        protected override void RegisterOutputParams(GH_OutputParamManager p) { p.AddTextParameter("Support", "Supp", "For Node, or for Member (a line support).", GH_ParamAccess.item); }
        protected override void SolveInstance(IGH_DataAccess da)
        {
            string[] v = new string[6];
            for (int i = 0; i < 6; i++) { v[i] = Stiffness(Text(da, i)); if (v[i] == null) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, Names[i] + " must be fix, free, or a stiffness of 0 or more."); return; } }
            da.SetData(0, string.Join(",", v));
        }
        /// <summary>fix / true = rigid, free / false = 0, or the number itself; null when it is none of these.</summary>
        internal static string Stiffness(string s)
        {
            switch (s.ToLowerInvariant()) { case "fix": case "fixed": case "rigid": case "true": return "1E10"; case "free": case "hinge": case "false": case "": return "0"; }
            double d; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d) && d >= 0 ? N(d) : null;
        }
    }

    public class ReleaseComponent : AxComponent
    {
        public ReleaseComponent() : base("Release", "Release", "End releases of a member, different at both ends if you like.", "2 Attributes") { }
        public override Guid ComponentGuid => new Guid("5c0c4a57-6a4e-4d0f-9b5b-2f7e6d1a9c14");
        protected override IEnumerable<Pick> Picks => new[] { On(0, "Start", () => Lists.End, false, false, "start: "), On(1, "End", () => Lists.End, false, false, "end: ") };
        protected override void RegisterInputParams(GH_InputParamManager p)
        {
            string how = ": fix, pin (free to bend about y and z), semi-pin (1 kNm/rad), or six values x,y,z,xx,yy,zz as fix, free or a stiffness.";
            p.AddTextParameter("Start", "Start", "The start of the curve" + how, GH_ParamAccess.item, "pin"); p.AddTextParameter("End", "End", "The end of the curve" + how, GH_ParamAccess.item, "pin");
        }
        protected override void RegisterOutputParams(GH_OutputParamManager p) { p.AddTextParameter("Release", "Ends", "For Member.", GH_ParamAccess.item); }
        protected override void SolveInstance(IGH_DataAccess da)
        {
            string a = One(Text(da, 0)), b = One(Text(da, 1)); if (a == null || b == null) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Use fix, pin, semi-pin, or six values: x,y,z,xx,yy,zz."); return; }
            da.SetData(0, "start=" + a + "; end=" + b);
        }
        private static string One(string s)
        {
            const string R = "1E10";
            switch (s.ToLowerInvariant()) { case "": case "fix": case "fixed": return string.Join(",", R, R, R, R, R, R); case "pin": case "pinned": return string.Join(",", R, R, R, R, "0", "0"); case "semi-pin": case "semipin": return string.Join(",", R, R, R, R, "1", "1"); }
            string[] v = s.Split(',').Select(x => SupportComponent.Stiffness(x.Trim())).ToArray(); return v.Length == 6 && v.All(x => x != null) ? string.Join(",", v) : null;
        }
    }

    public class SectionComponent : AxComponent
    {
        public SectionComponent() : base("Section", "Section", "A cross-section by its dimensions. For a profile of the catalogue use Profile, or choose it on Member.", "2 Attributes") { }
        public override Guid ComponentGuid => new Guid("5c0c4a57-6a4e-4d0f-9b5b-2f7e6d1a9c15");
        protected override Dictionary<int, string[]> Choices => new Dictionary<int, string[]> { { 0, new[] { "Rectangle", "Circle", "Pipe", "Hollow rectangle\tRectHollow" } } };
        protected override void RegisterInputParams(GH_InputParamManager p)
        {
            p.AddTextParameter("Shape", "Shape", "Rectangle, Circle, Pipe or RectHollow.", GH_ParamAccess.item, LibSection.Rectangle);
            p.AddNumberParameter("Height", "H", "Height, or the diameter of a circle or pipe [mm].", GH_ParamAccess.item); p.AddNumberParameter("Width", "B", "Width of a rectangle [mm].", GH_ParamAccess.item);
            p.AddNumberParameter("Wall", "T", "Wall thickness of a hollow section [mm].", GH_ParamAccess.item); p.AddTextParameter("Name", "Name", "Leave empty to name it by its size.", GH_ParamAccess.item);
            for (int i = 2; i < 5; i++) p[i].Optional = true;
        }
        protected override void RegisterOutputParams(GH_OutputParamManager p) { p.AddGenericParameter("Section", "Sec", "For Member.", GH_ParamAccess.item); }
        protected override void SolveInstance(IGH_DataAccess da)
        {
            string shape = OneOf(Text(da, 0), "The shape", LibSection.Shapes.Skip(1).ToArray()); if (shape == null) return;
            double h = 0, b = 0, t = 0; if (!da.GetData(1, ref h)) return; da.GetData(2, ref b); da.GetData(3, ref t);
            bool wide = shape == LibSection.Rectangle || shape == LibSection.RectHollow, wall = shape == LibSection.Pipe || shape == LibSection.RectHollow;
            if (h <= 0 || (wide && b <= 0) || (wall && (t <= 0 || 2 * t >= h || (wide && 2 * t >= b)))) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Give" + (wide ? " the height and the width" : " the diameter") + (wall ? ", and a wall that fits inside" : "") + ", in mm."); return; }
            LibSection s = new LibSection { Shape = shape, H = h, B = wide ? b : 0, T = wall ? t : 0 }; string n = Text(da, 4); s.Name = n.Length > 0 ? n : s.AutoName(); da.SetData(0, new AxSectionGoo(s));
        }
    }

    public class PointLoadComponent : AxComponent
    {
        public PointLoadComponent() : base("Point Load", "PLoad", "A force and a moment at one place. On a node, on a member (Position), or on a surface (Point).", "3 Loads") { }
        public override Guid ComponentGuid => new Guid("5c0c4a57-6a4e-4d0f-9b5b-2f7e6d1a9c16");
        protected override int[] Extra => new[] { 3, 4, 5 };
        protected override IEnumerable<Pick> Picks => new[] { On(0, "Load case", CasesInUse), On(5, "Direction", () => new[] { "Global", "Local" }, false, true) };
        protected override void RegisterInputParams(GH_InputParamManager p)
        {
            p.AddTextParameter("Case", "Case", "Load case. It is made in AxisVM when it does not exist.", GH_ParamAccess.item, "Dead"); p.AddGenericParameter("Force", "F", "kN. A number is so much downwards, 3 and -3 alike; a vector x,y,z is any direction.", GH_ParamAccess.item); p.AddVectorParameter("Moment", "M", "kNm.", GH_ParamAccess.item);
            p.AddNumberParameter("Position", "x", "On a member: 0 is the start, 1 the end.", GH_ParamAccess.item, 0.5); p.AddPointParameter("Point", "P", "On a surface: where it stands.", GH_ParamAccess.item); p.AddTextParameter("System", "Dir", "Global or Local (members only).", GH_ParamAccess.item, "Global");
            p[1].Optional = p[2].Optional = p[4].Optional = true;
        }
        protected override void RegisterOutputParams(GH_OutputParamManager p) { p.AddGenericParameter("Load", "Load", "For Node, Member or Surface.", GH_ParamAccess.item); }
        protected override void SolveInstance(IGH_DataAccess da)
        {
            Vector3d f = Vector3d.Zero, m = Vector3d.Zero; Force(da, 1, out f); da.GetData(2, ref m); if (f.IsTiny() && m.IsTiny()) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, "Give a force or a moment."); return; }
            string s = OneOf(Text(da, 5), "The system", "Global", "Local"); double x = 0.5; da.GetData(3, ref x); if (s == null) return;
            if (x < 0 || x > 1) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "The position lies between 0 and 1."); return; }
            Point3d at = Point3d.Unset; bool placed = da.GetData(4, ref at); LoadRow r = new LoadRow { Case = Text(da, 0), System = s, Pos = x, V = new[] { f.X, f.Y, f.Z, m.X, m.Y, m.Z } }; if (placed) { r.X = at.X; r.Y = at.Y; r.Z = at.Z; }
            da.SetData(0, new AxLoadGoo(new AxLoad { Row = r, Concentrated = true, Placed = placed }));
        }
    }

    public class DistributedLoadComponent : AxComponent
    {
        public DistributedLoadComponent() : base("Distributed Load", "DLoad", "A load per metre on a member, or per square metre on a surface.", "3 Loads") { }
        public override Guid ComponentGuid => new Guid("5c0c4a57-6a4e-4d0f-9b5b-2f7e6d1a9c17");
        protected override int[] Extra => new[] { 2, 3, 4, 5 };
        protected override IEnumerable<Pick> Picks => new[] { On(0, "Load case", CasesInUse), On(5, "Direction", () => new[] { "Global", "Local", "Per plan area (snow)\tProjected" }, false, true) };
        protected override void RegisterInputParams(GH_InputParamManager p)
        {
            p.AddTextParameter("Case", "Case", "Load case. It is made in AxisVM when it does not exist.", GH_ParamAccess.item, "Dead"); p.AddGenericParameter("Load", "q", "kN/m on a member, kN/m² on a surface. A number is so much downwards, 3 and -3 alike; a vector x,y,z is any direction.", GH_ParamAccess.item); p.AddGenericParameter("Load at the end", "q2", "On a member, a number or a vector as q: leave empty for the same load everywhere.", GH_ParamAccess.item);
            p.AddNumberParameter("From", "x1", "On a member: 0 is the start, 1 the end.", GH_ParamAccess.item, 0.0); p.AddNumberParameter("To", "x2", "On a member.", GH_ParamAccess.item, 1.0); p.AddTextParameter("System", "Dir", "Global, Local, or Projected (surfaces only: per m² of the plan, such as snow).", GH_ParamAccess.item, "Global"); p[2].Optional = true;
        }
        protected override void RegisterOutputParams(GH_OutputParamManager p) { p.AddGenericParameter("Load", "Load", "For Member or Surface.", GH_ParamAccess.item); }
        protected override void SolveInstance(IGH_DataAccess da)
        {
            Vector3d q = Vector3d.Zero, e = Vector3d.Zero; if (!Force(da, 1, out q)) return; bool two = Force(da, 2, out e); double a = 0, b = 1; da.GetData(3, ref a); da.GetData(4, ref b); string s = OneOf(Text(da, 5), "The system", "Global", "Local", "Projected"); if (s == null) return;
            if (q.IsTiny() && e.IsTiny()) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, "The load is 0."); return; }
            if (a < 0 || b > 1 || a >= b) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "From and To lie between 0 and 1, From before To."); return; }
            da.SetData(0, new AxLoadGoo(new AxLoad { Row = new LoadRow { Case = Text(da, 0), System = s, From = a, To = b, V = new[] { q.X, q.Y, q.Z, 0, 0, 0 }, V2 = two ? new[] { e.X, e.Y, e.Z, 0, 0, 0 } : null } }));
        }
    }

    public class CombinationComponent : AxComponent
    {
        public CombinationComponent() : base("Combination", "Comb", "A load combination.", "3 Loads") { }
        public override Guid ComponentGuid => new Guid("5c0c4a57-6a4e-4d0f-9b5b-2f7e6d1a9c18");
        protected override Dictionary<int, string[]> Choices => new Dictionary<int, string[]> { { 1, new[] { "ULS", "SLS characteristic\tSLSChar", "SLS frequent\tSLSFreq", "SLS quasi-permanent\tSLSQuasi", "Other" } } };
        protected override void RegisterInputParams(GH_InputParamManager p)
        {
            p.AddTextParameter("Name", "Name", "Name in AxisVM.", GH_ParamAccess.item); p.AddTextParameter("Type", "Type", "ULS, SLSChar, SLSFreq, SLSQuasi or Other.", GH_ParamAccess.item, "ULS"); p.AddTextParameter("Cases", "Cases", "Load cases.", GH_ParamAccess.list); p.AddNumberParameter("Factors", "Fact", "One factor per case.", GH_ParamAccess.list);
        }
        protected override void RegisterOutputParams(GH_OutputParamManager p) { p.AddGenericParameter("Combination", "Comb", "For Model.", GH_ParamAccess.item); }
        protected override void SolveInstance(IGH_DataAccess da)
        {
            List<string> c = new List<string>(); List<double> f = new List<double>(); string n = Text(da, 0); if (n.Length == 0 || !da.GetDataList(2, c) || !da.GetDataList(3, f)) return;
            if (c.Count != f.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, c.Count + " cases but " + f.Count + " factors. Give one factor per case."); return; }
            da.SetData(0, new AxCombinationGoo(new LibCombination { Name = n, Type = Text(da, 1), Terms = c.Select((x, i) => new LibCombinationTerm { Case = AxisBridge.Loads.LoadRow.Sanitize(x), Factor = f[i] }).ToList() }));
        }
    }
}
