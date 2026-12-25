using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows.Media.Media3D;
using Nextra.Ui;
using Colour3 = System.Windows.Media.Color;

namespace AxisVM_plugin.Core
{
    /// <summary>The Rhino model of a file as the 3D view shows it, in metres. With a plan: what an update rebuilds, in colour.</summary>
    internal static class RhinoScene
    {
        public static Scene3 Of(RhinoModel rhino, double lengthToM, LinkDiffPlan plan)
        {
            Scene3 s = new Scene3();
            bool partial = plan != null && !plan.Everything;
            Func<RhinoXyz, Point3D> at = p => new Point3D(p.X * lengthToM, p.Y * lengthToM, p.Z * lengthToM);
            Func<RhinoEntity, Colour3, Colour3> colour = (e, normal) => !partial ? normal : !plan.Build.Contains(e.Guid) ? Scene3.Quiet : plan.PulledIn.Contains(e.Guid) ? Scene3.Blue : Scene3.Orange;

            int id = 0;
            foreach (RhinoLine l in rhino.Lines)
            {
                Bar3 b = new Bar3 { Id = ++id, Colour = colour(l, Scene3.Quiet) };
                if (l.IsArc) Arc(at(l.Start), at(l.ArcMid), at(l.End), b.Path); else foreach (RhinoXyz v in l.Vertices) b.Path.Add(at(v));
                string section = l.Attr(AxKeys.Section), type = l.Attr(AxKeys.Type);
                Size(rhino.Library.FindSection(section), section, b);
                b.Tip = (type ?? "Curve") + (section == null ? "" : "\n" + section) + (l.Attr(AxKeys.Material) == null ? "" : "\n" + l.Attr(AxKeys.Material)) + State(plan, l);
                s.Bars.Add(b);
            }
            foreach (RhinoDomain d in rhino.Domains)
            {
                string type = d.Attr(AxKeys.FeType) ?? "";
                bool panel = type.IndexOf("panel", StringComparison.OrdinalIgnoreCase) >= 0;
                Plate3 p = new Plate3 { Id = ++id, Colour = colour(d, panel ? Scene3.Blue : Scene3.Green), Tip = (type.Length > 0 ? type : "Surface") + State(plan, d) };
                foreach (RhinoXyz v in d.Contour) p.Outline.Add(at(v));
                s.Plates.Add(p);
            }
            foreach (RhinoPoint p in rhino.Points)
                if (p.Attr(AxKeys.Support) != null) s.Marks.Add(new Mark3 { At = at(p.Xyz), Sign = Sign3.Support, Colour = Scene3.Green });

            if (partial && plan.Build.Count > 0)
            {
                s.Key.Add(new KeyValuePair<Colour3, string>(Scene3.Orange, "changed or new"));
                if (plan.PulledIn.Count > 0) s.Key.Add(new KeyValuePair<Colour3, string>(Scene3.Blue, "rebuilt with it"));
                s.Key.Add(new KeyValuePair<Colour3, string>(Scene3.Quiet, "stays"));
            }
            return s;
        }

        private static string State(LinkDiffPlan plan, RhinoEntity e)
        {
            if (plan == null || plan.Everything) return "";
            return !plan.Build.Contains(e.Guid) ? "\nstays as it is" : plan.PulledIn.Contains(e.Guid) ? "\nrebuilt with its neighbour" : "\nchanged or new in Rhino";
        }

        /// <summary>Section size for the picture only: from the library, else read from the name ("200x400", "IPE 300").</summary>
        private static void Size(RhinoLibSection lib, string name, Bar3 b)
        {
            b.Width = b.Depth = 0.08;
            if (lib != null && lib.H > 0) { b.Depth = lib.H / 1000; b.Width = (lib.B > 0 ? lib.B : lib.H) / 1000; return; }
            if (name == null) return;
            Match two = Regex.Match(name, @"(\d+(?:\.\d+)?)\s*[xX×/*]\s*(\d+(?:\.\d+)?)");
            Match one = Regex.Match(name, @"^\s*([A-Za-z]+)\s*(\d{2,4})\b");
            double w = 0, h = 0;
            if (two.Success) { w = Mm(two.Groups[1].Value); h = Mm(two.Groups[2].Value); }
            else if (one.Success) { h = Mm(one.Groups[2].Value); w = one.Groups[1].Value.StartsWith("H", StringComparison.OrdinalIgnoreCase) ? Math.Min(h, 300) : h / 2; }
            if (w >= 20 && w <= 2000 && h >= 20 && h <= 3000) { b.Width = w / 1000; b.Depth = h / 1000; }
        }
        private static double Mm(string s) { double v; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0; }

        /// <summary>The arc through three points as short straight pieces.</summary>
        private static void Arc(Point3D a, Point3D m, Point3D b, List<Point3D> path)
        {
            Vector3D u = m - a, v = b - a, n = Vector3D.CrossProduct(u, v);
            double nn = n.LengthSquared;
            if (nn < 1e-18) { path.Add(a); path.Add(b); return; }
            Point3D c = a + (Vector3D.CrossProduct(n, u) * v.LengthSquared + Vector3D.CrossProduct(v, n) * u.LengthSquared) / (2 * nn);
            Vector3D x = a - c, axis = n; axis.Normalize();
            Vector3D y = Vector3D.CrossProduct(axis, x);
            Vector3D e = b - c; double end = Math.Atan2(Vector3D.DotProduct(e, y), Vector3D.DotProduct(e, x));
            if (end <= 0) end += 2 * Math.PI; // a, m, b run the positive way about n
            for (int i = 0; i <= 16; i++) { double t = end * i / 16; path.Add(c + x * Math.Cos(t) + y * Math.Sin(t)); }
        }
    }
}
