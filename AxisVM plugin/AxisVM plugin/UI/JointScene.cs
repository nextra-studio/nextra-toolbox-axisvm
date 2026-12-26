using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media.Media3D;
using AxisVM_plugin.Core;
using Nextra.Ui;
using Colour3 = System.Windows.Media.Color;

namespace AxisVM_plugin.UI
{
    /// <summary>A timber joint for the 3D view: see-through members, steel, every fastener coloured by its use, and the forces. Millimetres in, metres out.</summary>
    internal sealed class JointScene
    {
        private static readonly Colour3 WoodA = Colour3.FromRgb(0xD9, 0x9A, 0x4A), WoodB = Colour3.FromRgb(0xA9, 0x6B, 0x2C), Metal = Colour3.FromRgb(0x6E, 0x7E, 0x92), Plain = Colour3.FromRgb(0xC2, 0xCC, 0xD8), Ground = Colour3.FromRgb(0x9A, 0xA3, 0xAD), None = Colour3.FromRgb(0x3A, 0x4A, 0x60);
        private readonly Scene3 s = new Scene3(); private readonly JointInput q; private readonly bool turn; private readonly double mid, slope, skew; private bool first;
        private JointScene(JointInput q) { this.q = q; bool flat = q.Kind == JointKind.Bolts || q.Kind == JointKind.Plates || q.Kind == JointKind.Butt || q.Kind == JointKind.Along || q.Kind == JointKind.Step; turn = !flat && (q.A.Upright || q.Kind == JointKind.HoldDown || q.Kind == JointKind.Base); mid = flat ? 0 : q.A.H / 2; bool uses = !flat && !q.A.Upright && q.Kind != JointKind.OnTop; slope = uses ? q.Slope * Math.PI / 180 : 0; skew = uses ? q.Skew * Math.PI / 180 : 0; }

        /// <summary>From the axes of the joint to the picture. While first is set, points are given in the axes of the sloping, turned first member.</summary>
        private Point3D P(double x, double y, double z)
        {
            if (first && (slope != 0 || skew != 0)) { double d = z + mid, a = x * Math.Cos(slope) - d * Math.Sin(slope); z = -mid + x * Math.Sin(slope) + d * Math.Cos(slope); x = a * Math.Cos(skew) - y * Math.Sin(skew); y = a * Math.Sin(skew) + y * Math.Cos(skew); }
            else if (!first && !turn && q.Slope2 != 0 && q.B != null && !q.B.Upright && q.Kind != JointKind.Bolts) z += y * Math.Tan(q.Slope2 * Math.PI / 180); return turn ? new Point3D((z + mid) / 1000, y / 1000, x / 1000) : (Swap ? new Point3D(x / 1000, z / 1000, y / 1000) : new Point3D(x / 1000, y / 1000, z / 1000));
        }
        private Vector3D D(double x, double y, double z) { return P(x, y, z) - P(0, 0, 0); }

        /// <summary>A body: an outline in x and z, from y0 to y1.</summary>
        private void Body(double[][] o, double y0, double y1, Colour3 c, byte alpha, string tip)
        {
            foreach (double y in new[] { y0, y1 }) Plate(o.Select(p => P(p[0], y, p[1])), c, alpha, tip);
            for (int i = 0; i < o.Length; i++) { double[] a = o[i], b = o[(i + 1) % o.Length]; Plate(new[] { P(a[0], y0, a[1]), P(b[0], y0, b[1]), P(b[0], y1, b[1]), P(a[0], y1, a[1]) }, c, alpha, tip); }
        }
        private void Plate(IEnumerable<Point3D> o, Colour3 c, byte alpha, string tip) { Plate3 p = new Plate3 { Colour = c, Alpha = alpha, Tip = tip }; p.Outline.AddRange(o); s.Plates.Add(p); }
        private void Box(double x0, double x1, double y0, double y1, double z0, double z1, Colour3 c, byte alpha) { Body(new[] { new[] { x0, z0 }, new[] { x1, z0 }, new[] { x1, z1 }, new[] { x0, z1 } }, y0, y1, c, alpha, null); }

        /// <summary>The first member with its end cut parallel to the face it meets.</summary>
        private void Cut(double x0, double x1, double y0, double y1, double z0, double z1, Colour3 c, byte alpha)
        {
            first = true; Func<double, double, double> near = (y, z) => ((x0 + y * Math.Sin(skew)) / Math.Cos(skew) + (z + mid) * Math.Sin(slope)) / Math.Cos(slope); Point3D[] n = { P(near(y0, z0), y0, z0), P(near(y1, z0), y1, z0), P(near(y1, z1), y1, z1), P(near(y0, z1), y0, z1) }, g = { P(x1, y0, z0), P(x1, y1, z0), P(x1, y1, z1), P(x1, y0, z1) }; first = false;
            Plate(n, c, alpha, null); Plate(g, c, alpha, null); for (int i = 0; i < 4; i++) { int j = (i + 1) % 4; Plate(new[] { n[i], n[j], g[j], g[i] }, c, alpha, null); }
        }

        /// <summary>Through bolts: every member at its angle, one beside the other.</summary>
        private void Members(JointResult r)
        {
            foreach (double[] at in r.Stack)
            {
                JointLayer l = q.Layers[(int)at[0]]; double t = l.Angle * Math.PI / 180, c = Math.Cos(t), n = Math.Sin(t), h = l.M.H / 2, back = l.Through ? -Math.Max(450, l.M.H * 2.2) : r.Pins.Min(p => p.P[0] * c + p.P[2] * n) - l.End, far = Math.Max(450, l.M.H * 2.2);
                Body(new[] { new[] { back, -h }, new[] { far, -h }, new[] { far, h }, new[] { back, h } }.Select(p => new[] { p[0] * c - p[1] * n, p[0] * n + p[1] * c }).ToArray(), at[1], at[2], (int)at[0] == 0 ? WoodA : Shade((int)at[0]), 90, l.Name);
            }
        }
        /// <summary>Steel plates in one plane, and the members on them.</summary>
        private void Plated(JointResult r)
        {
            PlateLayout l = r.Layout; if (l == null) try { l = PlateLayout.Of(q); } catch (ArgumentException) { return; }
            double b = q.Layers.Min(x => x.M.B), t = q.Steel; double[] at = { 0 }; if (q.Plates == PlateSet.Outside) at = new[] { -(b + t) / 2, (b + t) / 2 }; else if (q.Plates == PlateSet.TwoMiddle) { double outer = q.Outer > 0 ? q.Outer : (b - 2 * t) / 4, y = b / 2 - outer - t / 2; at = new[] { -y, y }; }
            foreach (double y in at) Body(l.Outline.ToArray(), y - t / 2, y + t / 2, Plain, 255, "Steel plate");   // before the wood: what is see-through hides what comes after it
            for (int i = 0; i < l.Places.Count; i++) { PlatePlace m = l.Places[i]; double far = Math.Max(m.C + m.Half + 150, Math.Max(450, m.L.M.H * 2)), h = m.L.M.H / 2, y = m.L.M.B / 2, x0 = m.L.Through ? -far : m.Start; Body(new[] { m.Out(x0, -h), m.Out(far, -h), m.Out(far, h), m.Out(x0, h) }, -y, y, i == 0 ? WoodA : Shade(i), 70, m.L.Name); }
        }
        /// <summary>Two members that meet at a cut, and the part of it that is pressed.</summary>
        private void Mitred(JointResult r)
        {
            ButtLayout o = r.Butt; if (o == null) try { o = ButtLayout.Cut(q); } catch (ArgumentException) { return; }
            for (int i = 0; i < 2; i++) { double h = q.Layers[i].M.H / 2, w = q.Layers[i].M.B / 2, far = Far(o, i), k = (o.T[i][0] * o.N[0] + o.T[i][1] * o.N[1]); Func<double, double> cut = z => -z * (o.W[i][0] * o.N[0] + o.W[i][1] * o.N[1]) / k; Body(new[] { new[] { cut(-h), -h }, new[] { far, -h }, new[] { far, h }, new[] { cut(h), h } }.Select(p => new[] { o.T[i][0] * p[0] + o.W[i][0] * p[1], o.T[i][1] * p[0] + o.W[i][1] * p[1] }).ToArray(), -w, w, i == 0 ? WoodA : WoodB, 70, q.Layers[i].Name); }
        }
        private double Far(ButtLayout o, int i) { double most = o.Face[i] / 2; foreach (ButtScrew w in o.Screws) { double[] p = i == 0 ? w.Head : w.Point; most = Math.Max(most, p[0] * o.T[i][0] + p[1] * o.T[i][1]); } return Math.Max(450, Math.Max(most + 150, q.Layers[i].M.H * 2)); }
        private static Colour3 Shade(int i) { return new[] { WoodB, Colour3.FromRgb(0xC9, 0xB0, 0x7A), Colour3.FromRgb(0x8C, 0x5A, 0x3C), Colour3.FromRgb(0xB8, 0x86, 0x5C) }[(i - 1) % 4]; }

        private void StepJoint()
        {
            double g = q.Gamma * Math.PI / 180, tan = Math.Tan(g), wide = q.A.H / Math.Sin(g), h = q.B.Into, t1 = q.Depth1, end = q.Step == StepKind.Heel ? q.Front1 - (wide - t1 / tan - t1 * tan) : q.Front1, L = Math.Max(400, q.A.H * 2.5), far = wide + 250; bool heel = q.Step == StepKind.Heel, two = q.Step == StepKind.Double; double deep = two ? q.Depth2 : t1;
            List<double[]> cut = new List<double[]> { new[] { 0.0, 0 } }; if (!heel) cut.Add(new[] { t1 * Math.Tan(g / 2), -t1 }); if (heel || two) { double vx = wide - deep / tan, up = vx - deep * tan; if (up > cut[cut.Count - 1][0]) cut.Add(new[] { up, 0.0 }); cut.Add(new[] { vx, -deep }); } cut.Add(new[] { wide, 0.0 }); double w = q.A.B / 2, wb = q.B.Face / 2, ax = L * Math.Cos(g), az = L * Math.Sin(g);
            Body(cut.Concat(new[] { new[] { wide + ax, az }, new[] { ax, az } }).ToArray(), -w, w, WoodA, 70, null); Body(new[] { new[] { -Math.Max(20, end), 0.0 } }.Concat(cut).Concat(new[] { new[] { far, 0.0 }, new[] { far, -h }, new[] { -Math.Max(20, end), -h } }).ToArray(), -wb, wb, WoodB, 58, null);
        }

        public static Colour3 Tint(double use) { return double.IsNaN(use) ? None : use > 1 ? Scene3.Red : use > 0.9 ? Scene3.Orange : Scene3.Green; }

        public static Scene3 Of(JointInput q, JointResult r, JointForce f) { return new JointScene(q).Make(r, f); }

        private Scene3 Make(JointResult r, JointForce f)
        {
            if (q.Kind == JointKind.Bolts || q.Kind == JointKind.Plates || q.Kind == JointKind.Butt)
            {
                if (q.Kind == JointKind.Butt) Mitred(r); else if (q.Kind == JointKind.Plates) Plated(r); else if (r.Stack != null && r.Stack.Count > 0) Members(r); foreach (JointPin p in r.Pins) Pin(q.Kind == JointKind.Plates && p.Head <= p.D ? Proud(p, 8) : p, 1); if (f.Layers != null) for (int i = 0; i < q.Layers.Count && i < f.Layers.Count; i++) { double[] v = f.Layers[i]; double size = Math.Sqrt(v[0] * v[0] + v[1] * v[1]), t0 = q.Layers[i].Angle * Math.PI / 180, x0 = Math.Max(450, q.Layers[i].M.H * 2.2); double turn = v.Length > 2 ? v[2] : 0; if (r.Layout != null) x0 = Math.Max(450, Math.Max(q.Layers[i].M.H * 2, r.Layout.Places[i].C + r.Layout.Places[i].Half + 150)); if (r.Butt != null) x0 = Far(r.Butt, i); string moment = Math.Abs(turn) < 0.05 ? "" : ", " + turn.ToString("0.0") + " kNm"; if (size < 0.01 && moment == "") continue; if (size < 0.01) { v = new[] { Math.Cos(t0), Math.Sin(t0) }; size = 0.01; } bool away = v[0] * Math.Cos(t0) + v[1] * Math.Sin(t0) >= 0; s.Arrows.Add(new Arrow3 { At = P(x0 * Math.Cos(t0), 0, x0 * Math.Sin(t0)), Direction = new Vector3D(v[0], 0, v[1]), PointsAt = !away, Length = size, OnTop = true, Colour = Scene3.Blue, Label = size.ToString("0.0") + " kN" + moment }); }
                Key(r); return s;
            }
            JointMember a = q.A, b = q.B; double H = a.H, w = a.B / 2, reach = r.Pins.SelectMany(p => new[] { p.P[0], p.Q[0] }).DefaultIfEmpty(0).Max(), len = Math.Max(reach + Math.Max(100, H * 0.4), H * 1.3), run = b == null ? 0 : Math.Max(b.Face, b.Into) * 0.8 + w; const byte clear = 58;
            if (q.Kind == JointKind.Step) StepJoint();
            else if (q.Kind == JointKind.Along)
            {
                len = r.Pins.Count == 0 ? 600 : r.Pins.SelectMany(p => new[] { p.P[0], p.Q[0] }).Select(Math.Abs).Max() + 120; if (q.Side) { Swap = true; Box(-len, len, -a.H / 2, a.H / 2, 0, a.B, WoodA, clear); Box(-len, len, -b.Face / 2, b.Face / 2, -b.Into, 0, WoodB, clear); } else { Box(-len, len, -w, w, 0, H, WoodA, clear); Box(-len, len, -b.Into / 2, b.Into / 2, -b.Face, 0, WoodB, clear); }
            }
            else if (q.Kind == JointKind.OnTop && !a.Upright && Math.Abs(q.Slope) > 0.5)
            {
                double tan = Math.Tan(q.Slope * Math.PI / 180), hv = H / Math.Cos(q.Slope * Math.PI / 180), x0 = -q.Rest - q.Behind, far = len * Math.Cos(q.Slope * Math.PI / 180); List<double[]> o = new List<double[]> { new[] { 0.0, 0 }, new[] { far, far * tan }, new[] { far, far * tan + hv }, new[] { x0, x0 * tan + hv } }; if (q.Slope > 0) { if (q.Behind > 0) { o.Add(new[] { x0, x0 * tan }); o.Add(new[] { -q.Rest, -q.Rest * tan }); } o.Add(new[] { -q.Rest, 0.0 }); } else { o[0] = new[] { 0.0, 0.0 }; o.Add(new[] { x0, 0.0 }); }
                Body(o.ToArray(), -w, w, WoodA, clear, null); if (b.Upright) Box(-b.Into, 0, -b.Face / 2, b.Face / 2, -Math.Max(300, H * 1.5), 0, WoodB, clear); else Box(-b.Into, 0, -run, run, -b.Face, 0, WoodB, clear);
            }
            else if (q.Kind == JointKind.OnTop)
            {
                double hef = H - (a.Upright ? 0 : q.Notch), x0 = a.Upright ? 0 : -q.Rest - q.Behind, corner = -q.Rest / 2 + q.NotchTo;
                if (a.Upright) Box(0, len, -w, w, -H, 0, WoodA, clear); else Body(q.Notch > 0 ? new[] { new[] { x0, 0.0 }, new[] { corner, 0.0 }, new[] { corner, -q.Notch }, new[] { len, -q.Notch }, new[] { len, hef }, new[] { x0, hef } } : new[] { new[] { x0, 0.0 }, new[] { len, 0.0 }, new[] { len, hef }, new[] { x0, hef } }, -w, w, WoodA, clear, null);
                if (a.Upright && b.Upright) Box(-Math.Max(300, H * 1.5), 0, -b.Face / 2, b.Face / 2, -mid - b.Into / 2, -mid + b.Into / 2, WoodB, clear); else if (a.Upright) Box(-b.Into, 0, -run, run, -mid - b.Face / 2, -mid + b.Face / 2, WoodB, clear); else if (b.Upright) Box(-b.Into, 0, -b.Face / 2, b.Face / 2, -Math.Max(300, H * 1.5), 0, WoodB, clear); else Box(-b.Into, 0, -run, run, -b.Face, 0, WoodB, clear);
            }
            else if (q.Kind == JointKind.SideBySide)
            {
                double back = (q.Columns - 1) * q.A1 / 2 + q.A3, tb = b.Upright ? b.Face : b.Into; Box(-back, len, -w, w, -H, 0, WoodA, clear);
                foreach (int side in q.Both ? new[] { 1, -1 } : new[] { 1 }) { double y0 = side > 0 ? w : -w - tb; if (b.Upright) Box(-b.Into / 2, b.Into / 2, y0, y0 + tb, -H - H * 0.5, H * 0.5, WoodB, clear); else Box(-len, back, y0, y0 + tb, -mid - b.Face / 2, -mid + b.Face / 2, WoodB, clear); }
            }
            else
            {
                bool splice = q.Kind == JointKind.Splice || q.Kind == JointKind.SplicePlates || q.Kind == JointKind.SpliceBoards; double gap = q.Kind == JointKind.InclinedScrews || q.Kind == JointKind.Tenon || q.Kind == JointKind.EndGrain ? 0 : splice ? q.Gap / 2 : q.Kind == JointKind.HoldDown || q.Kind == JointKind.Base && q.Stands ? 0 : q.Gap; Cut(gap, len, -w, w, -H, 0, WoodA, clear); if (splice) Box(-len, -gap, -w, w, -H, 0, WoodB, clear);
                if (q.Kind == JointKind.HoldDown) Box(-160, 0, -w - 160, w + 160, -mid - 200, -mid + 200, Ground, 80);
                else if (q.Kind == JointKind.Base) Box(-140, -q.Steel, -w - 140, w + 140, -mid - H / 2 - 140, -mid + H / 2 + 140, Ground, 80);
                else if (!splice) { if (b.Upright) Box(-b.Into, 0, -b.Face / 2, b.Face / 2, -H - H * 0.7, H * 0.7, WoodB, clear); else Box(-b.Into, 0, -run, run, -b.Face, 0, WoodB, clear); }
                if (q.Kind == JointKind.Tenon) { double use = r.Rows.Where(x => x.Row.Name.StartsWith("Tenon") && x.Row.Done).Select(x => x.Row.Eta).DefaultIfEmpty(double.NaN).Max(); Box(-q.TenonL, 0, -q.TenonB / 2, q.TenonB / 2, -H + q.Below, -H + q.Below + q.TenonH, Tint(use), 170); } else Steel(gap);
            }
            foreach (JointPin p in r.Pins) { first = !p.Second && q.Kind != JointKind.InclinedScrews && q.Kind != JointKind.EndGrain; Pin(p, 1); if (q.Kind == JointKind.Splice || q.Kind == JointKind.SplicePlates || q.Kind == JointKind.SpliceBoards) Pin(p, -1); } first = false;
            double most = Math.Max(Math.Abs(f.V), Math.Abs(f.N)), top = q.Kind == JointKind.OnTop && !a.Upright ? H - q.Notch : 0, at = len * 0.86; bool steps = q.Kind == JointKind.Step, together = q.Kind == JointKind.Along; if (steps && most > 0.01) { double t = q.Gamma * Math.PI / 180, L = Math.Max(400, H * 2.5), m = H / Math.Sin(t) / 2; s.Arrows.Add(new Arrow3 { At = P(m + L * Math.Cos(t), 0, L * Math.Sin(t)), Direction = new Vector3D(f.N < 0 ? -Math.Cos(t) : Math.Cos(t), 0, f.N < 0 ? -Math.Sin(t) : Math.Sin(t)), PointsAt = f.N < 0, Length = Math.Abs(f.N), OnTop = true, Colour = Scene3.Blue, Label = Math.Abs(f.N).ToString("0.0") + " kN" }); }
            if (Math.Abs(f.Side) > 0.02 * most && Math.Abs(f.Side) > 0.01) { double t = q.Gamma * Math.PI / 180, L = Math.Max(400, H * 2.5) * 0.8; s.Arrows.Add(new Arrow3 { At = steps ? P(H / Math.Sin(t) / 2 + L * Math.Cos(t), -w, L * Math.Sin(t)) : together ? P(0, -w, (q.Side ? a.B : H) / 2) : P(at, -w, top - mid), Direction = new Vector3D(0, 1, 0), PointsAt = true, Length = Math.Abs(f.Side), OnTop = true, Colour = Scene3.Blue, Label = "Sideways " + Math.Abs(f.Side).ToString("0.0") + (together ? " kN/m" : " kN") }); }
            if (together && Math.Abs(f.N) > 0.01) s.Arrows.Add(new Arrow3 { At = P(-len, 0, (q.Side ? a.B : H) / 2), Direction = new Vector3D(1, 0, 0), PointsAt = true, Length = Math.Abs(f.N), OnTop = true, Colour = Scene3.Blue, Label = Math.Abs(f.N).ToString("0.0") + " kN/m" }); bool leans = q.Kind == JointKind.OnTop && !a.Upright && Math.Abs(q.Slope) > 0.5; if (leans) top = len * 0.86 * Math.Sin(q.Slope * Math.PI / 180) + H; first = !leans; if (!steps && !together && most > 0.01)
            {
                if (Math.Abs(f.V) > 0.02 * most) s.Arrows.Add(new Arrow3 { At = P(at, 0, f.V > 0 ? top : top - H), Direction = D(0, 0, f.V > 0 ? -1 : 1), Length = Math.Abs(f.V), PointsAt = true, OnTop = true, Colour = Scene3.Blue, Label = "V " + Math.Abs(f.V).ToString("0.0") + " kN" });
                if (Math.Abs(f.N) > 0.02 * most) s.Arrows.Add(new Arrow3 { At = P(len, 0, top - mid), Direction = D(f.N > 0 ? 1 : -1, 0, 0), PointsAt = f.N < 0, Length = Math.Abs(f.N), OnTop = true, Colour = Scene3.Blue, Label = (f.N > 0 ? "Tension " : "Compression ") + Math.Abs(f.N).ToString("0.0") + " kN" });
            }
            first = false; Key(r); return s;
        }
        private bool Swap;

        private void Key(JointResult r)
        {
            s.Key.Add(new KeyValuePair<Colour3, string>(Scene3.Green, "fastener below 90 %")); s.Key.Add(new KeyValuePair<Colour3, string>(Scene3.Orange, "90 to 100 %")); s.Key.Add(new KeyValuePair<Colour3, string>(Scene3.Red, "above 100 %")); if (r.Pins.Any(p => double.IsNaN(p.Use))) s.Key.Add(new KeyValuePair<Colour3, string>(None, "not counted"));
        }

        private void Steel(double gap)
        {
            if (q.Kind == JointKind.InclinedScrews || q.Kind == JointKind.EndGrain) return; if (q.Kind == JointKind.SpliceBoards) { double side = (q.Columns - 1) * q.A1 + 2 * q.A3 + gap, hb = q.B.Face / 2; foreach (int k in new[] { 1, -1 }) Box(-side, side, k > 0 ? q.A.B / 2 : -q.A.B / 2 - q.B.Into, k > 0 ? q.A.B / 2 + q.B.Into : -q.A.B / 2, -mid - hb, -mid + hb, WoodB, 90); return; } double t = q.Steel, w = q.A.B / 2, half = (q.Rows - 1) * q.A2 / 2 + Math.Max(25, 2 * q.First.D), end = gap + q.A3 + (q.Columns - 1) * q.A1 + Math.Max(25, 2 * q.First.D), z0 = -mid - half, z1 = -mid + half; const byte solid = 150; first = true; try {
            if (q.Kind == JointKind.PlateInside) Box(t, end, -t / 2, t / 2, z0, z1, Metal, solid); if (q.Kind == JointKind.Splice) Box(-end, end, -t / 2, t / 2, z0, z1, Metal, solid); if (q.Kind == JointKind.SplicePlates) foreach (int k in new[] { 1, -1 }) Box(-end, end, k > 0 ? w : -w - t, k > 0 ? w + t : -w, z0, z1, Metal, solid);
            if (q.Kind == JointKind.Base) { double bw = (q.FootB > 0 ? q.FootB : q.A.B) / 2, bh = (q.FootH > 0 ? q.FootH : q.A.H) / 2, r0 = Math.Max(bw, w) + 45, g0 = Math.Max(bh, half) + 10; Box(-t, 0, -r0, r0, -mid - g0, -mid + g0, Metal, solid); foreach (double y in q.Outside ? new[] { w + t / 2, -w - t / 2 } : new[] { 0.0 }) Box(0, end, y - t / 2, y + t / 2, z0, z1, Metal, solid); foreach (int k in new[] { 1, -1 }) foreach (int m in new[] { 1, -1 }) s.Bars.Add(new Bar3 { Round = true, Width = 0.012, Colour = Metal, Path = { P(-110, k * (r0 - 20), -mid + m * (g0 - 25)), P(25, k * (r0 - 20), -mid + m * (g0 - 25)) } }); }
            if (q.Kind == JointKind.HoldDown) { Box(0, end, w, w + t, z0, z1, Metal, solid); Box(0, t * 2, w, w + 70, z0, z1, Metal, solid); s.Bars.Add(new Bar3 { Round = true, Width = 0.016, Colour = Metal, Path = { P(-130, w + 35, -mid), P(50, w + 35, -mid) } }); }
            if (q.Kind == JointKind.Hanger)
            {
                double high = -mid + (q.Rows2 - 1) * q.Up2 / 2 + 20, y = Math.Max((q.Columns2 - 1) * q.Side2 / 2 + 20, w + 30), up = Math.Max(z1, high); Box(0, end, -w - t, w + t, -2 * mid - t, -2 * mid, Metal, solid);
                foreach (int k in new[] { 1, -1 }) { Box(0, end, k > 0 ? w : -w - t, k > 0 ? w + t : -w, -2 * mid, up, Metal, solid); first = false; Box(0, t, k > 0 ? w : -y, k > 0 ? y : -w, -2 * mid, up, Metal, solid); first = true; } return;
            }
            if (q.Kind != JointKind.PlateInside && q.Kind != JointKind.Angles) return; double b0 = (q.Rows2 - 1) * q.Up2 / 2 + 25, y1 = (q.Columns2 - 1) * q.Side2 / 2 + 25; if (q.Kind == JointKind.PlateInside) { first = false; Box(0, t, -y1, y1, -mid - b0, -mid + b0, Metal, solid); }
            else foreach (int k in new[] { 1, -1 }) { Box(0, end, k > 0 ? w : -w - t, k > 0 ? w + t : -w, z0, z1, Metal, solid); first = false; Box(0, t, k > 0 ? w : -Math.Max(y1, w + 30), k > 0 ? Math.Max(y1, w + 30) : -w, -mid - b0, -mid + b0, Metal, solid); first = true; }
            } finally { first = false; }
        }

        /// <summary>A dowel drawn a little longer than it is, so that its ends show in front of the wood.</summary>
        private static JointPin Proud(JointPin p, double more) { double s = p.Q[1] > p.P[1] ? more : -more; return new JointPin { P = new[] { p.P[0], p.P[1] - s, p.P[2] }, Q = new[] { p.Q[0], p.Q[1] + s, p.Q[2] }, D = p.D, Head = p.Head, Use = p.Use }; }
        private void Pin(JointPin p, int mirror)
        {
            Point3D a = P(mirror * p.P[0], p.P[1], p.P[2]), b = P(mirror * p.Q[0], p.Q[1], p.Q[2]); Vector3D d = b - a; if (d.Length < 1e-6) return; d.Normalize(); Colour3 c = Tint(p.Use); string tip = double.IsNaN(p.Use) ? "Not counted" : (p.Use * 100).ToString("0") + " % used"; double t = Math.Max(0.003, p.D * 0.35 / 1000);
            s.Bars.Add(new Bar3 { Round = true, Width = p.D / 1000, Colour = c, Tip = tip, Path = { a, b } }); if (p.Head > p.D) { s.Bars.Add(new Bar3 { Round = true, Width = p.Head / 1000, Colour = c, Tip = tip, Path = { a - d * t, a } }); if (p.HeadBoth) s.Bars.Add(new Bar3 { Round = true, Width = p.Head / 1000, Colour = c, Tip = tip, Path = { b, b + d * t } }); }
        }
    }
}
