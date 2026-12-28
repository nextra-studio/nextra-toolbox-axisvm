using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Media.Media3D;
using AxisVM;
using Nextra.Ui;

namespace AxisVM_plugin.Core
{
    /// <summary>Reads what the 3D view shows from the open model, and records the undo step. Never changes the model; what cannot be read is left out.</summary>
    internal static class ModelScene
    {
        /// <summary>Up to this many lines the rest of the model is drawn as it is; in a larger model only its beams, ribs and trusses, up to the second number.</summary>
        private const int ContextLimit = 1500, MostMembers = 20000;

        /// <summary>One step back in AxisVM (Ctrl+Z) for what comes next. Call it before BeginUpdate.</summary>
        public static void UndoStep(IAxisVMModel model, string name) { try { model.SaveUndo(name); } catch { } }

        public static Point3D Node(IAxisVMModel model, int nodeId)
        {
            RNode n = new RNode();
            model.Nodes.GetNode(nodeId, ref n);
            return new Point3D(n.x, n.y, n.z);
        }

        private static Point3D Node(ModelTable t, int id) { return new Point3D(t.X[id], t.Y[id], t.Z[id]); }
        /// <summary>The same as Bar from the bulk reading: no calls to AxisVM for each line.</summary>
        private static Bar3 Bar(ModelTable t, int id, bool withSection)
        {
            Bar3 bar = new Bar3(id, Node(t, t.A[id]), Node(t, t.B[id])); bar.Width = bar.Depth = 0.02; ELineType type = t.Type[id]; SectionRow s = withSection && t.IsBuilt(id) ? t.SectionOf(t.Section[id]) : null;
            if (s != null && s.Width > 0 && s.Depth > 0) { bar.Width = s.Width; bar.Depth = s.Depth; }
            string kind = type == ELineType.ltBeam ? "Beam" : type == ELineType.ltRib ? "Rib" : type == ELineType.ltTruss ? "Truss" : "Line";
            bar.Tip = kind + " " + id + "\n" + (s != null && s.Name.Length > 0 ? s.Name + "\n" : "") + t.Length(id).ToString("0.00") + " m"; return bar;
        }
        private static bool Drawn(ModelTable t, int id) { return t.Lines <= ContextLimit || t.IsBuilt(id); }

        /// <summary>One line with its section size; null when it cannot be read.</summary>
        public static Bar3 Bar(IAxisVMModel model, int lineId, bool withSection)
        {
            try
            {
                IAxisVMLine line = model.Lines.Item[lineId];
                Bar3 bar = new Bar3(lineId, Node(model, line.StartNode), Node(model, line.EndNode));
                ELineType type = line.LineType;
                string kind = type == ELineType.ltBeam ? "Beam" : type == ELineType.ltRib ? "Rib" : type == ELineType.ltTruss ? "Truss" : "Line";
                bar.Tip = kind + " " + lineId + "\n" + (bar.Path[1] - bar.Path[0]).Length.ToString("0.00") + " m";
                bar.Width = bar.Depth = 0.02;
                if (withSection) ReadSection(model, line, type, bar);
                return bar;
            }
            catch { return null; }
        }

        private static void ReadSection(IAxisVMModel model, IAxisVMLine line, ELineType type, Bar3 bar)
        {
            try
            {
                int material, start = 0, end;
                RPoint3d e1 = new RPoint3d(), e2 = new RPoint3d();
                ELineNonLinearity truss; double resistance;
                if (type == ELineType.ltBeam) line.GetBeamData(out material, out start, out end, ref e1, ref e2);
                else if (type == ELineType.ltRib) line.GetRibData(out material, out start, out end, ref e1, ref e2);
                else if (type == ELineType.ltTruss) line.GetTrussData(out material, out start, out truss, out resistance);
                if (start <= 0) return;
                IAxisVMCrossSection section = model.CrossSections.Item[start];
                // AxisVM: Hy and Hz are the overall sizes along the local axes, in m
                if (section.Hy > 0 && section.Hz > 0) { bar.Width = section.Hy; bar.Depth = section.Hz; }
                bar.Tip = bar.Tip.Replace("\n", "\n" + section.Name + "\n");
            }
            catch { }
        }

        /// <summary>The given lines in the given colour, and the rest of the model thin and grey around them.</summary>
        public static Scene3 Lines(IAxisVMModel model, IEnumerable<int> lineIds, System.Windows.Media.Color colour)
        {
            Scene3 scene = new Scene3();
            HashSet<int> chosen = new HashSet<int>(lineIds);
            ModelTable table = null; try { table = new ModelTable(model); } catch { }
            foreach (int id in chosen)
            {
                Bar3 bar = table == null ? Bar(model, id, true) : table.Has(id) ? Bar(table, id, true) : null;
                if (bar != null) { bar.Colour = colour; scene.Bars.Add(bar); }
            }
            AddContext(table, scene, chosen);
            return scene;
        }

        /// <summary>The corners around a panel or domain in order, from the lines of its contour; null when they form no closed ring.</summary>
        public static List<Point3D> Ring(IAxisVMModel model, Array contourLines) { return Ring(model, contourLines, null); }
        private static List<Point3D> Ring(IAxisVMModel model, Array contourLines, ModelTable t)
        {
            Func<int, Point3D> node = n => t == null ? Node(model, n) : new Point3D(t.X[n], t.Y[n], t.Z[n]);
            if (contourLines == null) return null;
            List<int[]> left = new List<int[]>();
            foreach (object o in contourLines)
            {
                int id = Math.Abs(Convert.ToInt32(o));
                if (id == 0) continue;
                if (t != null && t.Has(id)) { left.Add(new int[] { t.A[id], t.B[id] }); continue; }
                IAxisVMLine line = model.Lines.Item[id];
                left.Add(new int[] { line.StartNode, line.EndNode });
            }
            if (left.Count < 3) return null;
            List<Point3D> ring = new List<Point3D>();
            int first = left[0][0], at = left[0][1];
            ring.Add(node(first)); left.RemoveAt(0);
            while (at != first)
            {
                int i = left.FindIndex(delegate(int[] e) { return e[0] == at || e[1] == at; });
                if (i < 0) return null;
                ring.Add(node(at));
                at = left[i][0] == at ? left[i][1] : left[i][0]; left.RemoveAt(i);
            }
            return ring;
        }

        public static Plate3 Panel(IAxisVMModel model, int panelUid, ModelTable t = null)
        {
            try
            {
                int index = model.LoadPanels.get_IndexOfUID(panelUid);
                Array lines = null;
                if (index <= 0 || model.LoadPanels.Item[index].GetContourLineIDs(ref lines) <= 0) return null;
                List<Point3D> ring = Ring(model, lines, t);
                return ring == null ? null : new Plate3 { Id = panelUid, Outline = ring, Colour = Scene3.Blue };
            }
            catch { return null; }
        }

        public static Plate3 Domain(IAxisVMModel model, int domainId, ModelTable t = null)
        {
            try
            {
                List<Point3D> ring = Ring(model, model.Domains.Item[domainId].ContourLines, t);
                return ring == null ? null : new Plate3 { Id = domainId, Outline = ring, Colour = Scene3.Green };
            }
            catch { return null; }
        }

        public static void AddContext(IAxisVMModel model, Scene3 scene, HashSet<int> except)
        {
            try { AddContext(new ModelTable(model), scene, except); } catch { }
        }
        private static void AddContext(ModelTable t, Scene3 scene, HashSet<int> except)
        {
            if (t == null) return; List<int> rest = new List<int>(); for (int id = 1; id <= t.Lines; id++) if (!except.Contains(id) && Drawn(t, id)) rest.Add(id);
            if (rest.Count > MostMembers) return; foreach (int id in rest) { Bar3 bar = Bar(t, id, false); bar.Context = true; if (t.Lines > ContextLimit) bar.Tip = null; scene.Bars.Add(bar); }
        }

        /// <summary>The whole model as AxisVM has it now: members with their sections, slabs, load panels. Null when it is too large to read quickly.</summary>
        public static Scene3 Whole(IAxisVMModel model)
        {
            Scene3 scene = new Scene3();
            int domains = model.Domains.Count, panels = model.LoadPanels.Count; ModelTable t = new ModelTable(model); List<int> lines = new List<int>(); for (int id = 1; id <= t.Lines; id++) if (Drawn(t, id)) lines.Add(id);
            if (lines.Count > MostMembers) return null; foreach (int id in lines) scene.Bars.Add(Bar(t, id, true));
            for (int id = 1; id <= domains; id++) { Plate3 p = Domain(model, id, t); if (p != null) { p.Tip = "Domain " + id; scene.Plates.Add(p); } }
            for (int i = 1; i <= panels; i++) { Plate3 p = Panel(model, model.LoadPanels.get_UID(i), t); if (p != null) { p.Tip = "Load panel " + i; scene.Plates.Add(p); } }
            if (domains > 0 && panels > 0)
            {
                scene.Key.Add(new KeyValuePair<System.Windows.Media.Color, string>(Scene3.Green, "domain"));
                scene.Key.Add(new KeyValuePair<System.Windows.Media.Color, string>(Scene3.Blue, "load panel"));
            }
            return scene;
        }

        /// <summary>The add-on's toolbar picture for the header of its window.</summary>
        public static Bitmap Icon(string name)
        {
            Bitmap b = AddonIcons.Preview(name);
            b.MakeTransparent(Color.Magenta);
            Bitmap big = new Bitmap(96, 96);
            using (Graphics g = Graphics.FromImage(big))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                g.DrawImage(b, new Rectangle(0, 0, 96, 96));
            }
            b.Dispose();
            return big;
        }
    }
}
