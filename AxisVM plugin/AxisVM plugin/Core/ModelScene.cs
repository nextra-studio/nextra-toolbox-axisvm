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
        /// <summary>The rest of the model is drawn up to this many lines; reading more would keep the window waiting.</summary>
        private const int ContextLimit = 1500;

        /// <summary>One step back in AxisVM (Ctrl+Z) for what comes next. Call it before BeginUpdate.</summary>
        public static void UndoStep(IAxisVMModel model, string name) { try { model.SaveUndo(name); } catch { } }

        public static Point3D Node(IAxisVMModel model, int nodeId)
        {
            RNode n = new RNode();
            model.Nodes.GetNode(nodeId, ref n);
            return new Point3D(n.x, n.y, n.z);
        }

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
            foreach (int id in chosen)
            {
                Bar3 bar = Bar(model, id, true);
                if (bar != null) { bar.Colour = colour; scene.Bars.Add(bar); }
            }
            AddContext(model, scene, chosen);
            return scene;
        }

        /// <summary>The corners around a panel or domain in order, from the lines of its contour; null when they form no closed ring.</summary>
        public static List<Point3D> Ring(IAxisVMModel model, Array contourLines)
        {
            if (contourLines == null) return null;
            List<int[]> left = new List<int[]>();
            foreach (object o in contourLines)
            {
                int id = Math.Abs(Convert.ToInt32(o));
                if (id == 0) continue;
                IAxisVMLine line = model.Lines.Item[id];
                left.Add(new int[] { line.StartNode, line.EndNode });
            }
            if (left.Count < 3) return null;
            List<Point3D> ring = new List<Point3D>();
            int first = left[0][0], at = left[0][1];
            ring.Add(Node(model, first)); left.RemoveAt(0);
            while (at != first)
            {
                int i = left.FindIndex(delegate(int[] e) { return e[0] == at || e[1] == at; });
                if (i < 0) return null;
                ring.Add(Node(model, at));
                at = left[i][0] == at ? left[i][1] : left[i][0]; left.RemoveAt(i);
            }
            return ring;
        }

        public static Plate3 Panel(IAxisVMModel model, int panelUid)
        {
            try
            {
                int index = model.LoadPanels.get_IndexOfUID(panelUid);
                Array lines = null;
                if (index <= 0 || model.LoadPanels.Item[index].GetContourLineIDs(ref lines) <= 0) return null;
                List<Point3D> ring = Ring(model, lines);
                return ring == null ? null : new Plate3 { Id = panelUid, Outline = ring, Colour = Scene3.Blue };
            }
            catch { return null; }
        }

        public static Plate3 Domain(IAxisVMModel model, int domainId)
        {
            try
            {
                List<Point3D> ring = Ring(model, model.Domains.Item[domainId].ContourLines);
                return ring == null ? null : new Plate3 { Id = domainId, Outline = ring, Colour = Scene3.Green };
            }
            catch { return null; }
        }

        public static void AddContext(IAxisVMModel model, Scene3 scene, HashSet<int> except)
        {
            int count = 0;
            try { count = model.Lines.Count; } catch { }
            if (count > ContextLimit) return;
            for (int id = 1; id <= count; id++)
            {
                if (except.Contains(id)) continue;
                Bar3 bar = Bar(model, id, false);
                if (bar == null) continue;
                bar.Context = true; scene.Bars.Add(bar);
            }
        }

        /// <summary>The whole model as AxisVM has it now: members with their sections, slabs, load panels. Null when it is too large to read quickly.</summary>
        public static Scene3 Whole(IAxisVMModel model)
        {
            Scene3 scene = new Scene3();
            int lines = model.Lines.Count, domains = model.Domains.Count, panels = model.LoadPanels.Count;
            if (lines > ContextLimit) return null;
            for (int id = 1; id <= lines; id++) { Bar3 b = Bar(model, id, true); if (b != null) scene.Bars.Add(b); }
            for (int id = 1; id <= domains; id++) { Plate3 p = Domain(model, id); if (p != null) { p.Tip = "Domain " + id; scene.Plates.Add(p); } }
            for (int i = 1; i <= panels; i++) { Plate3 p = Panel(model, model.LoadPanels.get_UID(i)); if (p != null) { p.Tip = "Load panel " + i; scene.Plates.Add(p); } }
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
