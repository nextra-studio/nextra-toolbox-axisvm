using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Nextra.Ui;
using Rhino;
using Rhino.Display;
using Rhino.Geometry;

namespace AxisBridge.Results
{
    /// <summary>
    /// Draws the picture of the results window (force diagrams, deformed members, coloured plates, reactions) over the
    /// Rhino model. Display only: nothing is added to the document. The scene is in metres; the document may not be.
    /// </summary>
    internal sealed class ResultConduit : DisplayConduit
    {
        private sealed class Stroke { public Point3d A, B; public Color Colour; }
        private sealed class Arrow { public Line Line; public Color Colour; public string Label; public bool AtTail; }

        private readonly List<Stroke> strokes = new List<Stroke>();
        private readonly List<Arrow> arrows = new List<Arrow>();
        private readonly List<KeyValuePair<Point3d, string>> labels = new List<KeyValuePair<Point3d, string>>();
        private readonly List<KeyValuePair<Point3d, Color>> dots = new List<KeyValuePair<Point3d, Color>>();
        private readonly List<string> legend = new List<string>(); private readonly List<Color> legendColours = new List<Color>();
        private Mesh mesh; private BoundingBox box = BoundingBox.Empty; private uint document;

        public void Show(Scene3 scene, string title, RhinoDoc doc)
        {
            Clear(); document = doc.RuntimeSerialNumber;
            double k = RhinoMath.UnitScale(UnitSystem.Meters, doc.ModelUnitSystem);
            Func<System.Windows.Media.Media3D.Point3D, Point3d> P = p => new Point3d(p.X * k, p.Y * k, p.Z * k);
            Func<System.Windows.Media.Color, Color> C = c => Color.FromArgb(c.R, c.G, c.B);

            foreach (Bar3 b in scene.Bars.Where(b => b.Values != null))
                for (int i = 0; i + 1 < b.Path.Count; i++) strokes.Add(new Stroke { A = P(b.Path[i]), B = P(b.Path[i + 1]), Colour = C(scene.At((b.Values[i] + b.Values[i + 1]) / 2)) });
            mesh = new Mesh();
            foreach (Face3 f in scene.Faces)
            {
                int n = mesh.Vertices.Count;
                for (int i = 0; i < f.Corners.Length; i++) { mesh.Vertices.Add(P(f.Corners[i])); mesh.VertexColors.Add(C(scene.At(f.Values[i]))); }
                if (f.Corners.Length == 3) mesh.Faces.AddFace(n, n + 1, n + 2); else mesh.Faces.AddFace(n, n + 1, n + 2, n + 3);
            }
            foreach (Stroke s in strokes) { box.Union(s.A); box.Union(s.B); }
            if (mesh.Faces.Count > 0) box.Union(mesh.GetBoundingBox(false));

            BoundingBox all = box; foreach (Bar3 b in scene.Bars) foreach (var p in b.Path) all.Union(P(p));
            foreach (Plate3 b in scene.Plates) foreach (var p in b.Outline) all.Union(P(p));
            foreach (Arrow3 a in scene.Arrows) all.Union(P(a.At));
            double longest = scene.Arrows.Count == 0 ? 0 : scene.Arrows.Max(a => Math.Abs(a.Length)), reach = Math.Max(all.IsValid ? all.Diagonal.Length * 0.1 : 0, k * 0.5);
            foreach (Arrow3 a in scene.Arrows)
            {
                Vector3d d = new Vector3d(a.Direction.X, a.Direction.Y, a.Direction.Z); if (!d.Unitize()) continue;
                d *= reach * (0.15 + 0.85 * Math.Abs(a.Length) / Math.Max(1e-12, longest)); Point3d at = P(a.At);
                Line l = a.PointsAt ? new Line(at - d, at) : new Line(at, at + d);
                arrows.Add(new Arrow { Line = l, Colour = C(a.Colour), Label = a.Label, AtTail = a.PointsAt }); box.Union(l.From); box.Union(l.To);
            }
            foreach (Mark3 m in scene.Marks) { dots.Add(new KeyValuePair<Point3d, Color>(P(m.At), C(m.Colour))); box.Union(P(m.At)); }
            foreach (Mark3 m in scene.Marks) if (!string.IsNullOrEmpty(m.Label)) labels.Add(new KeyValuePair<Point3d, string>(P(m.At), m.Label));

            legend.Add(title); legendColours.Add(Color.Black);
            if (!string.IsNullOrEmpty(scene.ScaleTitle))
                for (int i = 5; i >= 0; i--) { double v = scene.ScaleMin + (scene.ScaleMax - scene.ScaleMin) * i / 5; legend.Add(View3D.Number(v)); legendColours.Add(C(scene.At(v))); }
            Enabled = true; doc.Views.Redraw();
        }

        public void Hide()
        {
            Enabled = false; Clear();
            RhinoDoc doc = RhinoDoc.FromRuntimeSerialNumber(document); if (doc != null) doc.Views.Redraw();
        }

        private void Clear() { strokes.Clear(); arrows.Clear(); labels.Clear(); dots.Clear(); legend.Clear(); legendColours.Clear(); box = BoundingBox.Empty; if (mesh != null) mesh.Dispose(); mesh = null; }

        private bool Mine(DrawEventArgs e) { return e.RhinoDoc != null && e.RhinoDoc.RuntimeSerialNumber == document; }

        protected override void CalculateBoundingBox(CalculateBoundingBoxEventArgs e) { if (Mine(e) && box.IsValid) e.IncludeBoundingBox(box); }

        /// <summary>
        /// The colours lie exactly on the slabs, and Rhino would show a bit of each. So they are drawn a little nearer to the
        /// camera, in the direction of sight: the picture stays where it is.
        /// </summary>
        protected override void PostDrawObjects(DrawEventArgs e)
        {
            if (!Mine(e)) return;
            if (dots.Count > 0) { e.Display.EnableDepthTesting(false); foreach (KeyValuePair<Point3d, Color> d in dots) e.Display.DrawPoint(d.Key, PointStyle.RoundSimple, 5, d.Value); e.Display.EnableDepthTesting(true); }   // here and not in front, where they would cover the numbers
            if (mesh == null || mesh.Faces.Count == 0) return;
            Vector3d sight = e.Viewport.CameraDirection; sight.Unitize();
            Transform nearer = e.Viewport.IsPerspectiveProjection ? Transform.Scale(e.Viewport.CameraLocation, 0.99) : Transform.Translation(sight * (-0.01 * box.Diagonal.Length));
            e.Display.PushModelTransform(nearer);
            try { e.Display.DrawMeshFalseColors(mesh); } finally { e.Display.PopModelTransform(); }
        }

        protected override void DrawForeground(DrawEventArgs e)
        {
            if (!Mine(e)) return;
            foreach (Stroke s in strokes) e.Display.DrawLine(s.A, s.B, s.Colour, 5);
            foreach (Arrow a in arrows)
            {
                e.Display.DrawArrow(a.Line, a.Colour, 14, 0);
                if (!string.IsNullOrEmpty(a.Label)) e.Display.DrawDot(a.AtTail ? a.Line.From : a.Line.To, a.Label, Color.White, a.Colour);
            }
            foreach (KeyValuePair<Point3d, string> l in labels)
            {   // above its point, not under the points around it
                Point2d at = e.Viewport.WorldToClient(l.Key); at.Y -= 26; e.Display.DrawDot((float)at.X, (float)at.Y, l.Value, Color.FromArgb(0x1F, 0x55, 0xD6), Color.White);
            }
            for (int i = 0; i < legend.Count; i++)
            {
                int y = 40 + i * 20;
                if (i > 0) e.Display.Draw2dRectangle(new Rectangle(16, y - 8, 14, 20), legendColours[i], 0, legendColours[i]);
                e.Display.Draw2dText(legend[i], Color.Black, new Point2d(i > 0 ? 38 : 16, y - 7), false, 14);
            }
        }
    }
}
