using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using AxisBridge.Attributes;
using AxisBridge.Loads;
using AxisVM_plugin.Core;
using Nextra.Ui;

namespace AxisBridge.UI
{
    /// <summary>What the dialog holds now, as the picture needs it.</summary>
    public class AttrValues
    {
        public readonly Dictionary<string, string> Text = new Dictionary<string, string>();
        /// <summary>Keys on which the selected objects differ.</summary>
        public readonly HashSet<string> Varies = new HashSet<string>();
        public readonly List<KeyValuePair<LoadKind, LoadRow>> Loads = new List<KeyValuePair<LoadKind, LoadRow>>();
        public string Unit = "mm";
        public string this[string key] { get { string v; return Text.TryGetValue(key, out v) ? v : ""; } }

        /// <summary>Changes whenever the picture would.</summary>
        public string Stamp()
        {
            return string.Join("\n", Text.Select(k => k.Key + "=" + k.Value)) + "|" + string.Join(",", Varies) + "|" + string.Join("\n", Loads.Select(l => l.Value.Format(l.Key)));
        }
    }

    /// <summary>
    /// The picture beside the AxPoint, AxLine and AxDomain settings: the element with its section, ends, supports and loads as
    /// they stand in the dialog, before anything is written. A sketch, not to scale, except for the shape of the section.
    /// </summary>
    internal sealed class AttrPicture : Control
    {
        private const float W = 250;
        private readonly string kind; private AttrValues now = new AttrValues(); private string stamp = "";
        private static readonly AxUnits Metres = new AxUnits { LengthToM = 1, LengthName = "m" };

        /// <param name="kind">point, line or surface.</param>
        public AttrPicture(string kind)
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            this.kind = kind; TabStop = false; BackColor = Kit.Paper;
        }

        public void Set(AttrValues v)
        {
            string s = v.Stamp(); if (s == stamp) return;
            stamp = s; now = v; Invalidate();
            AccessibleDescription = string.Join(", ", v.Text.Where(k => k.Value.Length > 0).Select(k => k.Key + " " + k.Value));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(Kit.Paper);
            using (Pen p = new Pen(Kit.Line)) g.DrawLine(p, 0, 0, 0, Height);
            if (Width < 40) return;
            g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            float s = Width / W; g.ScaleTransform(s, s);
            float y = 16;
            try { y = kind == "point" ? Point(g, y) : kind == "line" ? Line(g, y) : Surface(g, y); }
            catch (Exception) { Say(g, "This cannot be drawn yet.", 14, y, W - 28, Kit.Faint, false); }
        }

        // ------------------------------------------------------------------ the three pictures

        private float Point(Graphics g, float y)
        {
            Say(g, "The node", 14, y, W - 28, Kit.Ink, true); y += 26;
            PointF at = new PointF(W / 2, y + 84);
            foreach (KeyValuePair<LoadKind, LoadRow> l in Shown()) Force(g, l.Value.V, at, 46);
            double[] k = Stiff(now[AxKeys.Support], false);
            if (k != null) Support(g, at, k);
            Dot(g, at, 5, Kit.Blue);
            y += 134; y = Cases(g, y);
            if (now.Varies.Contains(AxKeys.Support)) return Say(g, "Support: differs between the points", 14, y, W - 28, Kit.Warn, false) + 8;
            if (k == null) return Say(g, now[AxKeys.Support].Length == 0 ? "No support" : "The support is not complete.", 14, y, W - 28, Kit.Faint, false) + 8;
            return Chips(g, "Support", k, "kN/m", y);
        }

        private float Line(Graphics g, float y)
        {
            string t = now[AxKeys.Type]; bool varies = now.Varies.Contains(AxKeys.Type), frame = t == AxSchema.Beam || t == AxSchema.Rib || t == AxSchema.Truss;
            Say(g, varies ? "The curves (types differ)" : t == AxSchema.Rib ? "The rib, on a slab" : "The " + (t.Length == 0 ? "curve" : Title(t)), 14, y, W - 28, Kit.Ink, true); y += 26;
            PointF a = new PointF(26, y + 72), b = new PointF(W - 26, y + 72);
            if (frame || varies)
            {
                foreach (KeyValuePair<LoadKind, LoadRow> l in Shown()) MemberLoad(g, l, a, b);
                if (t == AxSchema.Rib) using (Brush f = new SolidBrush(Color.FromArgb(0xE3, 0xE7, 0xEC))) g.FillRectangle(f, a.X - 12, a.Y - 9, b.X - a.X + 24, 6);
                using (Pen p = new Pen(Kit.Blue, 5) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(p, a, b);
                double[] sup = t == AxSchema.Truss ? null : Stiff(now[AxKeys.Support], true); if (sup != null) Springs(g, a, b, sup);
                Ends(g, t, a, b);
                y += 112; y = Cases(g, y);
                if (!varies) y = Profile(g, y);
                if (sup != null) y = Chips(g, "Line support, per metre", sup, "kN/m²", y);
                return y;
            }
            using (Pen p = new Pen(t == AxSchema.Simple ? Kit.Edge : Kit.Blue, 3)) if (t == AxSchema.Spring) Coil(g, p, a, b); else { if (t == AxSchema.EdgeHinge) p.DashStyle = DashStyle.Dash; g.DrawLine(p, a, b); }
            Dot(g, a, 4, Kit.Blue); Dot(g, b, 4, Kit.Blue);
            double[] k = t == AxSchema.Simple ? Stiff(now[AxKeys.Support], true) : t == AxSchema.NodeLink ? Coupled() : t == AxSchema.Spring || t == AxSchema.EdgeHinge ? Six(now[AxKeys.Stiffness]) : null;
            if (t == AxSchema.Simple && k != null) Springs(g, a, b, k);
            y += 112;
            if (t == AxSchema.RigidLink) return Say(g, "Both ends move together as one rigid body.", 14, y, W - 28, Kit.Ink2, false) + 8;
            if (k == null) return Say(g, t == AxSchema.Simple ? "A plain line without support" : "Give six values.", 14, y, W - 28, Kit.Faint, false) + 8;
            return Chips(g, t == AxSchema.Simple ? "Edge support, per metre" : t == AxSchema.NodeLink ? "Coupled directions" : t == AxSchema.EdgeHinge ? "Hinge along the edge, per metre" : "Spring", k, "kN/m", y);
        }

        private float Surface(Graphics g, float y)
        {
            string t = now[AxKeys.FeType]; bool one = t == AxSchema.OneWayLoadPanel, panel = one || t == AxSchema.LoadPanel;
            Say(g, now.Varies.Contains(AxKeys.FeType) ? "The surfaces (types differ)" : one ? "One-way load panel" : panel ? "Load panel" : "The " + Title(t.Length == 0 ? "surface" : t), 14, y, W - 28, Kit.Ink, true); y += 26;
            float d = panel ? 0 : 9; PointF[] top = { new PointF(20, y + 104), new PointF(158, y + 104), new PointF(230, y + 58), new PointF(92, y + 58) };
            if (d > 0)
                using (Brush f = new SolidBrush(Color.FromArgb(0xB9, 0xC9, 0xE8)))
                {
                    g.FillPolygon(f, new[] { top[0], top[1], new PointF(top[1].X, top[1].Y + d), new PointF(top[0].X, top[0].Y + d) });
                    g.FillPolygon(f, new[] { top[1], top[2], new PointF(top[2].X, top[2].Y + d), new PointF(top[1].X, top[1].Y + d) });
                }
            using (Brush f = new SolidBrush(panel ? Color.FromArgb(0xFB, 0xEE, 0xDF) : Color.FromArgb(0xDD, 0xE7, 0xFA))) g.FillPolygon(f, top);
            using (Pen p = new Pen(panel ? Kit.Orange : Kit.Blue, 1.4f)) { if (panel) p.DashStyle = DashStyle.Dash; g.DrawPolygon(p, top); }
            if (!panel && now[AxKeys.SurfaceSupport].Length > 0) using (Pen p = new Pen(Kit.Green, 1.4f)) for (int i = 0; i < 6; i++) Coil(g, p, new PointF(30 + i * 24, y + 104 + d), new PointF(30 + i * 24, y + 128 + d));
            if (one)
            {
                // the span is drawn along the short side; where it really runs is shown by the arrow in the viewport
                using (Pen p = new Pen(Kit.Blue, 2.2f) { CustomStartCap = new AdjustableArrowCap(4, 5), CustomEndCap = new AdjustableArrowCap(4, 5) }) g.DrawLine(p, 95, y + 99, 155, y + 63);
                using (Pen p = new Pen(Kit.Orange, 3)) { g.DrawLine(p, top[0], top[1]); g.DrawLine(p, top[3], top[2]); }
            }
            foreach (KeyValuePair<LoadKind, LoadRow> l in Shown())
                if (l.Key == LoadKind.SurfacePoint) Force(g, l.Value.V, new PointF(125, y + 81), 44);
                else for (int i = 0; i < 3; i++) for (int j = 0; j < 2; j++) Force(g, l.Value.V, new PointF(62 + i * 44 + j * 36, y + 93 - j * 23), 30);
            y += 146; y = Cases(g, y);
            if (panel)
                return Say(g, one ? "Span: " + Span(now[AxKeys.SpanDirection]) + ". The orange edges take the load." : now[AxKeys.LoadTargets].Length > 0 ? "The load goes to the members you picked." : "The load goes to all members around it.", 14, y, W - 28, Kit.Ink2, false) + 8;
            y = Pair(g, "Thickness", now.Varies.Contains(AxKeys.Thickness) ? "differs" : now[AxKeys.Thickness].Length == 0 ? "not given" : now[AxKeys.Thickness] + " " + now.Unit, y);
            y = Pair(g, "Material", now.Varies.Contains(AxKeys.Material) ? "differs" : now[AxKeys.Material], y);
            if (now[AxKeys.SurfaceSupport].Length > 0) y = Pair(g, "Bedding", now[AxKeys.SurfaceSupport] + " kN/m³", y);
            return y;
        }

        // ------------------------------------------------------------------ parts

        /// <summary>The loads of the first load case; the others are named below the picture.</summary>
        private IEnumerable<KeyValuePair<LoadKind, LoadRow>> Shown() { return now.Loads.Where(l => l.Value.Case == now.Loads[0].Value.Case); }

        private float Cases(Graphics g, float y)
        {
            if (now.Varies.Contains(AxKeys.NodalLoad) || now.Varies.Contains(AxKeys.DistLoad) || now.Varies.Contains(AxKeys.PointLoad)) y = Say(g, "Loads differ between the objects", 14, y, W - 28, Kit.Warn, false) + 6;
            if (now.Loads.Count == 0) return y;
            List<string> names = now.Loads.Select(l => l.Value.Case).Distinct().ToList();
            using (Brush b = new SolidBrush(Kit.Red)) g.FillEllipse(b, 16, y + 5, 6, 6);
            y = Say(g, names[0] + " is drawn" + (names.Count > 1 ? "; also " + string.Join(", ", names.Skip(1)) : ""), 28, y, W - 42, Kit.Ink2, false);
            return y + 8;
        }

        private float Profile(Graphics g, float y)
        {
            string text = now[AxKeys.Section], name = text.Split(';')[0].Trim(); bool differs = now.Varies.Contains(AxKeys.Section);
            if (differs) { y = Pair(g, "Section", "differs", y); return Pair(g, "Material", now.Varies.Contains(AxKeys.Material) ? "differs" : now[AxKeys.Material], y) + 8; }
            RectangleF box = new RectangleF(14, y, 74, 82); Kit.Box(g, Rectangle.Round(box), 6, Color.FromArgb(0xF3, 0xF6, 0xFA), Kit.Line, 1);
            if (name.Length > 0) Shape(g, name, RectangleF.Inflate(box, -12, -10));
            float x = 98, w = W - x - 12, yy = y + 2;
            yy = Say(g, text.Length == 0 ? "No section" : text, x, yy, w, Kit.Ink, true);
            yy = Say(g, now.Varies.Contains(AxKeys.Material) ? "Materials differ" : now[AxKeys.Material], x, yy, w, Kit.Ink2, false);
            if (now[AxKeys.Eccentricity].Length > 0) yy = Say(g, "Offset " + now[AxKeys.Eccentricity], x, yy, w, Kit.Ink2, false);
            return Math.Max(y + 82, yy) + 12;
        }

        private static void Shape(Graphics g, string name, RectangleF r)
        {
            string n = name.ToUpperInvariant().Replace(" ", ""); double[] d = n.Split(new[] { 'X', '*' }).Select(Number).ToArray(); float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
            using (Brush b = new SolidBrush(Kit.Blue))
            {
                if (char.IsDigit(n[0]) && d.Length >= 2 && d[0] > 0 && d[1] > 0) { float s = (float)Math.Min(r.Width / d[0], r.Height / d[1]), w = (float)d[0] * s, h = (float)d[1] * s; g.FillRectangle(b, cx - w / 2, cy - h / 2, w, h); return; }
                float wide = n.StartsWith("HE") || n.StartsWith("UC") ? 46 : 30, high = n.StartsWith("HE") || n.StartsWith("UC") ? 46 : 56; RectangleF q = new RectangleF(cx - wide / 2, cy - high / 2, wide, high);
                if (n.StartsWith("CHS") || n.StartsWith("O")) using (Pen p = new Pen(Kit.Blue, 6)) { g.DrawEllipse(p, cx - 22, cy - 22, 44, 44); return; }
                if (n.StartsWith("RHS") || n.StartsWith("SHS") || n.StartsWith("QRO") || n.StartsWith("RRO"))
                    using (Pen p = new Pen(Kit.Blue, 5)) { double[] v = n.Substring(3).Split('X').Select(Number).ToArray(); float k = v.Length > 2 && v[0] > 0 && v[1] > 0 ? (float)(Math.Min(v[0], v[1]) / Math.Max(v[0], v[1])) : 1; g.DrawRectangle(p, cx - 23 * k, cy - 23, 46 * k, 46); return; }
                if (n.StartsWith("U") && !n.StartsWith("UB") && !n.StartsWith("UC")) { g.FillRectangle(b, q.X, q.Y, 5, high); g.FillRectangle(b, q.X, q.Y, wide, 6); g.FillRectangle(b, q.X, q.Bottom - 6, wide, 6); return; }
                if (n.StartsWith("L")) { g.FillRectangle(b, q.X, q.Y, 6, high); g.FillRectangle(b, q.X, q.Bottom - 6, wide + 8, 6); return; }
                if (n.StartsWith("IPE") || n.StartsWith("HE") || n.StartsWith("I") || n.StartsWith("UB") || n.StartsWith("UC") || n.StartsWith("HD") || n.StartsWith("HP")) { g.FillRectangle(b, q.X, q.Y, wide, 6); g.FillRectangle(b, q.X, q.Bottom - 6, wide, 6); g.FillRectangle(b, cx - 2, q.Y, 4, high); return; }
            }
            Say(g, "shape as in AxisVM", r.X - 6, cy - 14, r.Width + 12, Kit.Faint, false);
        }

        /// <summary>A ring where the end can turn about the strong axis, an amber ring where it is a spring, nothing where it is rigid.</summary>
        private void Ends(Graphics g, string type, PointF a, PointF b)
        {
            if (type == AxSchema.Truss) { Ring(g, a, Kit.Blue); Ring(g, b, Kit.Blue); return; }
            ReleaseSpec r; string err; string v = now[AxKeys.Release]; if (v.Length == 0 || now.Varies.Contains(AxKeys.Release) || !AttributeParser.TryParseRelease(v, Metres, out r, out err)) return;
            int i = 0; foreach (ReleaseSet set in new[] { r.Start, r.End }) { PointF at = i++ == 0 ? new PointF(a.X + 10, a.Y) : new PointF(b.X - 10, b.Y); if (set.Dof[4].Kind != 1) Ring(g, at, set.Dof[4].Kind == 2 ? Kit.Orange : Kit.Blue); }
        }

        private static void Ring(Graphics g, PointF p, Color c) { using (Brush b = new SolidBrush(Kit.Paper)) g.FillEllipse(b, p.X - 5, p.Y - 5, 10, 10); using (Pen q = new Pen(c, 2)) g.DrawEllipse(q, p.X - 5, p.Y - 5, 10, 10); }
        private static void Dot(Graphics g, PointF p, float r, Color c) { using (Brush b = new SolidBrush(c)) g.FillEllipse(b, p.X - r, p.Y - r, 2 * r, 2 * r); }

        private static void Coil(Graphics g, Pen p, PointF a, PointF b)
        {
            float dx = b.X - a.X, dy = b.Y - a.Y, l = (float)Math.Sqrt(dx * dx + dy * dy), nx = -dy / l, ny = dx / l, w = l > 60 ? 9 : 4; int n = l > 60 ? 14 : 6; List<PointF> q = new List<PointF> { a };
            for (int i = 1; i < n; i++) { float t = 0.15f + 0.7f * i / n, s = i % 2 == 0 ? w : -w; q.Add(new PointF(a.X + dx * t + nx * s, a.Y + dy * t + ny * s)); }
            q.Add(b); g.DrawLines(p, q.ToArray());
        }

        private static void Springs(Graphics g, PointF a, PointF b, double[] k)
        {
            bool rigid = k[2] >= 1e9;
            using (Pen p = new Pen(Kit.Green, 1.5f)) for (int i = 0; i <= 6; i++) { float x = a.X + (b.X - a.X) * i / 6; if (rigid) g.DrawPolygon(p, new[] { new PointF(x, a.Y + 4), new PointF(x - 6, a.Y + 15), new PointF(x + 6, a.Y + 15) }); else if (k[2] > 0) Coil(g, p, new PointF(x, a.Y + 4), new PointF(x, a.Y + 24)); }
        }

        private static void Support(Graphics g, PointF p, double[] k)
        {
            using (Pen q = new Pen(Kit.Green, 2)) using (Brush f = new SolidBrush(Color.FromArgb(0xDD, 0xEF, 0xE3)))
            {
                float y = p.Y + 5;
                if (k[3] >= 1e9 && k[4] >= 1e9) { g.FillRectangle(f, p.X - 20, y, 40, 14); g.DrawRectangle(q, p.X - 20, y, 40, 14); y += 14; }
                else if (k[2] >= 1e9) { PointF[] t = { new PointF(p.X, y), new PointF(p.X - 15, y + 22), new PointF(p.X + 15, y + 22) }; g.FillPolygon(f, t); g.DrawPolygon(q, t); y += 22; if (k[0] < 1e9) { g.DrawEllipse(q, p.X - 12, y + 1, 6, 6); g.DrawEllipse(q, p.X + 6, y + 1, 6, 6); y += 8; } }
                else { Coil(g, q, new PointF(p.X, y), new PointF(p.X, y + 26)); y += 26; }
                g.DrawLine(q, p.X - 26, y, p.X + 26, y); q.Width = 1; for (int i = -26; i < 26; i += 8) g.DrawLine(q, p.X + i + 6, y, p.X + i, y + 6);
            }
        }

        /// <summary>A force in a sketch: x to the right, z up, y slantwise into the paper. It ends at the point when it presses on it.</summary>
        private static void Force(Graphics g, double[] v, PointF at, float size)
        {
            double x = v[0] + 0.55 * v[1], z = v[2] + 0.4 * v[1], l = Math.Sqrt(x * x + z * z);
            using (Pen p = new Pen(Kit.Red, 1.8f) { CustomEndCap = new AdjustableArrowCap(3.4f, 4.5f) })
            {
                if (l > 1e-9) { float dx = (float)(x / l) * size, dy = (float)(-z / l) * size; if (z > 0 && Math.Abs(z) > Math.Abs(x)) g.DrawLine(p, at.X, at.Y - 4, at.X + dx, at.Y + dy - 4); else g.DrawLine(p, at.X - dx, at.Y - dy - (dy > 0 ? 4 : 0), at.X, at.Y - (dy > 0 ? 4 : 0)); }
                if (v.Length > 5 && (v[3] != 0 || v[4] != 0 || v[5] != 0)) g.DrawArc(p, at.X - 17, at.Y - 17, 34, 34, 200, 220);
            }
        }

        private static void MemberLoad(Graphics g, KeyValuePair<LoadKind, LoadRow> l, PointF a, PointF b)
        {
            LoadRow r = l.Value; Func<double, float> x = t => a.X + (b.X - a.X) * (float)Math.Max(0, Math.Min(1, t));
            if (l.Key == LoadKind.MemberPoint) { Force(g, r.V, new PointF(x(r.ByLength ? 0.5 : r.Pos), a.Y), 46); return; }
            double from = r.ByLength ? 0 : r.From, to = r.ByLength ? 1 : r.To; double[] q1 = r.V, q2 = r.V2 ?? r.V; double top = Math.Max(Size6(q1), Size6(q2)); if (top <= 0 || to <= from) return;
            List<PointF> crest = new List<PointF>(); int n = Math.Max(2, (int)Math.Round(8 * (to - from)));
            for (int i = 0; i <= n; i++)
            {
                double t = i / (double)n; double[] q = q1.Zip(q2, (p, s) => p + (s - p) * t).ToArray(); float h = 34f * (float)(Size6(q) / top), px = x(from + (to - from) * t);
                crest.Add(new PointF(px, a.Y - 4 - h)); if (h > 5) Force(g, q, new PointF(px, a.Y), h);
            }
            if (q1[2] < 0 && Math.Abs(q1[0]) + Math.Abs(q1[1]) < 1e-9) using (Pen p = new Pen(Kit.Red, 1.4f)) g.DrawLines(p, crest.ToArray());
            string text = Kit6(q1) + (r.V2 != null && !LoadRow.Same(q1, r.V2) ? " to " + Kit6(r.V2) : "") + " kN/m"; using (Font f = Font0(false)) { SizeF s = g.MeasureString(text, f); using (Brush br = new SolidBrush(Kit.Red)) g.DrawString(text, f, br, (a.X + b.X - s.Width) / 2, a.Y - 68); }
        }
        private static double Size6(double[] v) { return Math.Sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]); }
        private static string Kit6(double[] v) { return Size6(v).ToString("0.##", CultureInfo.InvariantCulture); }

        /// <summary>Six directions: green is held, amber is a spring, an empty one is free.</summary>
        private static float Chips(Graphics g, string title, double[] k, string unit, float y)
        {
            y = Say(g, title, 14, y, W - 28, Kit.Ink, true) + 4; string[] n = { "X", "Y", "Z", "XX", "YY", "ZZ" }; const float w = 70;
            for (int i = 0; i < 6; i++)
            {
                bool held = k[i] >= 1e9, free = k[i] == 0; Rectangle r = Rectangle.Round(new RectangleF(14 + (i % 3) * (w + 6), y + (i / 3) * 46, w, 40));
                Kit.Box(g, r, 6, held ? Color.FromArgb(0xE3, 0xF1, 0xE8) : free ? Kit.Paper : Color.FromArgb(0xFB, 0xF0, 0xE0), held ? Kit.Ok : free ? Kit.Line : Kit.Warn, 1);
                Say(g, n[i], r.X + 7, r.Y + 3, w - 10, Kit.Ink, true); Say(g, held ? "held" : free ? "free" : k[i].ToString("0.###", CultureInfo.InvariantCulture), r.X + 7, r.Y + 20, w - 8, held ? Kit.Ok : free ? Kit.Faint : Kit.Warn, false);
            }
            y += 94; return k.Any(v => v > 0 && v < 1e9) ? Say(g, "Numbers: " + unit + ", rotations kNm/rad.", 14, y, W - 28, Kit.Faint, false) + 8 : y;
        }

        private static float Pair(Graphics g, string name, string value, float y) { Say(g, name, 14, y, 76, Kit.Ink2, false); return Say(g, value.Length == 0 ? "not given" : value, 92, y, W - 104, Kit.Ink, true) + 4; }

        private static Font Font0(bool strong) { return new Font(strong ? "Segoe UI Semibold" : "Segoe UI", 12f, GraphicsUnit.Pixel); }
        /// <summary>Text that wraps; returns where the next line starts.</summary>
        private static float Say(Graphics g, string text, float x, float y, float width, Color c, bool strong)
        {
            if (string.IsNullOrEmpty(text)) return y;
            using (Font f = Font0(strong)) using (Brush b = new SolidBrush(c)) { SizeF s = g.MeasureString(text, f, (int)width); g.DrawString(text, f, b, new RectangleF(x, y, width, s.Height + 2)); return y + s.Height + 1; }
        }

        // ------------------------------------------------------------------ values

        private double[] Coupled() { double[] k; string err; return AttributeParser.TryParseCoupledDofs(now[AxKeys.CoupledDof], Metres, out k, out err) ? k : null; }
        private static double[] Six(string text) { double[] k; string err; return text.Length > 0 && AttributeParser.TryParseStiffness(text, Metres, out k, out err) ? k : null; }
        private static double[] Stiff(string text, bool perLength) { double[] k; string err; return text.Length > 0 && text != "-" && AttributeParser.TryParseSupport(text, Metres, perLength, out k, out err) ? k : null; }
        private static double Number(string s) { double v; return double.TryParse(new string(s.TakeWhile(c => char.IsDigit(c) || c == '.').ToArray()), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0; }
        private static string Title(string t) { string s = ""; foreach (char c in t) s += char.IsUpper(c) && s.Length > 0 ? " " + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString(); return s; }
        private static string Span(string v) { string k = v.Trim().ToLowerInvariant(); return k.Length == 0 || k == "auto" ? "the shorter side" : k.StartsWith("auto") ? "the longer side" : k == "x" || k == "y" || k == "z" ? "global " + k.ToUpperInvariant() : v; }
    }
}
