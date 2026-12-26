using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using AxisVM_plugin.Core;
using Nextra.Ui;

namespace AxisVM_plugin.UI
{
    /// <summary>Draws one line over time or frequency, with its marks. The value under the pointer is shown.</summary>
    internal sealed class WalkPlot : Control, IFit
    {
        private readonly int high; private WalkCurve curve = new WalkCurve(); private int hot = -1;
        public WalkPlot(int logicalHeight) { high = logicalHeight; Height = Kit.S(high); BackColor = Kit.Paper; Font = Kit.Small; SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); }
        public int FitHeight(int width) { return Kit.S(high); }
        public WalkCurve Curve { get { return curve; } set { curve = value ?? new WalkCurve(); hot = -1; Invalidate(); } }

        private Rectangle Area { get { return new Rectangle(Kit.S(58), Kit.S(26), Math.Max(10, Width - Kit.S(74)), Math.Max(10, Height - Kit.S(54))); } }
        private static double Nice(double raw) { if (!(raw > 0)) return 1; double p = Math.Pow(10, Math.Floor(Math.Log10(raw))), m = raw / p; return (m < 1.5 ? 1 : m < 3.5 ? 2 : m < 7.5 ? 5 : 10) * p; }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (curve.X.Length < 2) return; Rectangle a = Area; double t = (e.X - a.Left) / (double)a.Width; int i = t < 0 || t > 1 ? -1 : (int)Math.Round(t * (curve.X.Length - 1)); if (i != hot) { hot = i; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = -1; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(Kit.Paper); if (curve.X.Length < 2) { TextRenderer.DrawText(g, "No line to draw yet.", Font, ClientRectangle, Kit.Faint, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter); return; }
            Rectangle a = Area; double x0 = curve.X[0], x1 = curve.X.Last(), top = Math.Max(1e-12, Math.Max(curve.Y.Max(), curve.Marks.Count > 0 ? curve.Marks.Max(m => m.Key) : 0)), low = Math.Min(0, curve.Y.Min()), step = Nice((top - low) / 4), xs = Nice((x1 - x0) / 8); top = Math.Ceiling(top / step) * step; low = Math.Floor(low / step) * step;
            Func<double, float> px = x => (float)(a.Left + (x - x0) / (x1 - x0) * a.Width), py = y => (float)(a.Bottom - (y - low) / (top - low) * a.Height); g.SmoothingMode = SmoothingMode.AntiAlias; string form = step >= 1 ? "0" : "0." + new string('0', Math.Min(6, (int)Math.Ceiling(-Math.Log10(step) - 1e-9)));
            using (Pen net = new Pen(Kit.Line), zero = new Pen(Kit.Faint))
            {
                for (double y = low; y <= top + step / 2; y += step) { g.DrawLine(Math.Abs(y) < step / 2 ? zero : net, a.Left, py(y), a.Right, py(y)); TextRenderer.DrawText(g, (Math.Abs(y) < step / 1e6 ? 0 : y).ToString(form), Font, new Rectangle(0, (int)py(y) - Kit.S(9), a.Left - Kit.S(6), Kit.S(18)), Kit.Faint, TextFormatFlags.Right | TextFormatFlags.VerticalCenter); }
                for (double x = Math.Ceiling(x0 / xs - 1e-9) * xs; x <= x1 + 1e-9; x += xs) { g.DrawLine(net, px(x), a.Top, px(x), a.Bottom); TextRenderer.DrawText(g, x.ToString("0.##"), Font, new Rectangle((int)px(x) - Kit.S(30), a.Bottom + Kit.S(4), Kit.S(60), Kit.S(18)), Kit.Faint, TextFormatFlags.HorizontalCenter); }
            }
            TextRenderer.DrawText(g, curve.Title + ", " + curve.Unit, Kit.Body, new Point(a.Left, Kit.S(2)), Kit.Ink); TextRenderer.DrawText(g, curve.Across, Font, new Rectangle(a.Right - Kit.S(24), a.Bottom + Kit.S(4), Kit.S(38), Kit.S(18)), Kit.Faint, TextFormatFlags.Right);
            using (Pen line = new Pen(Color.FromArgb(0x1F, 0x55, 0xD6), Kit.S(2) * 0.8f) { LineJoin = LineJoin.Round }) g.DrawLines(line, curve.X.Select((x, i) => new PointF(px(x), py(curve.Y[i]))).ToArray());
            using (Pen dash = new Pen(Color.FromArgb(0xD9, 0x6A, 0x0B), 1.5f) { DashStyle = DashStyle.Dash }) foreach (KeyValuePair<double, string> m in curve.Marks) { g.DrawLine(dash, a.Left, py(m.Key), a.Right, py(m.Key)); Size z = TextRenderer.MeasureText(m.Value, Font); TextRenderer.DrawText(g, m.Value, Font, new Point(a.Right - z.Width, (int)py(m.Key) - z.Height), dash.Color, Kit.Paper); }
            if (hot >= 0) { using (Brush b = new SolidBrush(Color.FromArgb(0x1F, 0x55, 0xD6))) g.FillEllipse(b, px(curve.X[hot]) - Kit.S(3), py(curve.Y[hot]) - Kit.S(3), Kit.S(6), Kit.S(6)); TextRenderer.DrawText(g, curve.X[hot].ToString("0.00") + " " + curve.Across + ": " + curve.Y[hot].ToString(form + "0"), Font, new Rectangle(a.Left, Kit.S(2), a.Width, Kit.S(20)), Kit.Ink, TextFormatFlags.Right); }
        }
    }
}
