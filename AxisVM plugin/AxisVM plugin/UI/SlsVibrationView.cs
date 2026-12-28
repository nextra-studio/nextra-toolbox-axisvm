using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using AxisVM_plugin.Core;
using AxisVM_plugin.Functions;
using Nextra.Ui;

namespace AxisVM_plugin.UI
{
    /// <summary>The vibration of one span at a glance: the beam with its floor, each value on a bar with its limit, the levels it reaches, and what the check leaves out.</summary>
    internal sealed class SlsVibrationView : Control
    {
        private SpanResult r; private string limits = "", none = "";
        public SlsVibrationView() { DoubleBuffered = true; BackColor = Kit.Paper; SetStyle(ControlStyles.ResizeRedraw, true); }
        public void Set(SpanResult result, string limitations, string without) { r = result; limits = limitations ?? ""; none = without ?? ""; Invalidate(); }
        private static string N(double x) { return TimberSlsMath.Sig(x); }

        private sealed class Bar { public string Name, Value, Limit; public double Use; public bool Info; }
        /// <summary>Values and limits; Use over 1 fails.</summary>
        private static List<Bar> Bars(SpanResult r)
        {
            List<Bar> b = new List<Bar>();
            if (r.Vib25 != null)
            {
                TimberSlsMath.En2025Input i = r.Vib25In; TimberSlsMath.En2025Result v = r.Vib25; int t = i.TargetLevel; double least = t <= i.Table.LastFixedFrequency ? i.Table.F1Min : v.F1Lim[t], w = i.Table.WLim(t, i.Span);
                b.Add(new Bar { Name = "Frequency f1", Value = N(v.F1) + " Hz", Limit = "at least " + N(least), Use = v.F1 > 0 ? least / v.F1 : double.PositiveInfinity }); b.Add(new Bar { Name = "Deflection under 1 kN", Value = N(v.W1kN) + " mm", Limit = "at most " + N(w), Use = v.W1kN / w }); if (i.Single) return b;
                b.Add(new Bar { Name = "Velocity", Value = N(1000 * v.VRms) + " mm/s", Limit = "at most " + N(1000 * i.Table.VRmsLim[t]), Use = v.VRms / i.Table.VRmsLim[t] });
                if (v.Resonant[t]) b.Add(new Bar { Name = "Acceleration", Value = N(v.ARms) + " m/s²", Limit = double.IsNaN(i.Table.ARmsLim[t]) ? "f1 too low" : "at most " + N(i.Table.ARmsLim[t]), Use = double.IsNaN(i.Table.ARmsLim[t]) ? double.PositiveInfinity : v.ARms / i.Table.ARmsLim[t] });
            }
            else if (r.Vib04 != null)
            {
                TimberSlsMath.Ec5VibResult v = r.Vib04; b.Add(new Bar { Name = "Frequency f1", Value = N(v.F1) + " Hz", Limit = "over 8, else study it apart", Use = v.F1 > 0 ? 8 / v.F1 : double.PositiveInfinity, Info = true }); b.Add(new Bar { Name = "Deflection under 1 kN", Value = N(v.A) + " mm", Limit = "at most " + N(v.ALim), Use = v.UcA });
                if (!r.Vib04In.Single) b.Add(new Bar { Name = "Velocity v", Value = N(v.V), Limit = "at most " + N(v.VLim), Use = v.UcV });
            }
            return b;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(BackColor); int m = Kit.S(12), w = Width - 2 * m; if (w < Kit.S(120)) return;
            Action<string, Font, Rectangle, Color, TextFormatFlags> text = (t, font, at, c, how) => TextRenderer.DrawText(g, t, font, at, c, how | TextFormatFlags.NoPrefix); Font small = Kit.Text(12f, false); List<Bar> bars = r == null ? new List<Bar>() : Bars(r);
            if (bars.Count == 0) { text(r == null ? none : "No vibration check for this span" + (string.IsNullOrEmpty(r.VibNote) ? "." : ": " + r.VibNote + "."), Kit.Body, new Rectangle(m, m, w, Height - 2 * m), Kit.Faint, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak); return; }
            int y = Kit.S(8), t0 = r.Vib25 == null ? -1 : r.Vib25In.TargetLevel, got = r.Vib25 == null ? -1 : r.Vib25.AchievedLevel; bool ok = r.VibUc <= 1 + 1e-9; Color verdict = ok ? Kit.Ok : Kit.Bad;
            string head = r.Vib25 != null ? (got < 0 ? "No level reached" : "Reaches level " + TimberSlsMath.Levels[got]) + ", wanted " + TimberSlsMath.Levels[t0] : ok ? r.Vib04.F1Above8 ? "Passes" : "Values pass, but f1 is not over 8 Hz" : "Does not pass";
            text(head, Kit.Text(15f, true), new Rectangle(m, y, w, Kit.S(24)), verdict, TextFormatFlags.EndEllipsis); text("use " + TimberSlsMath.Num(r.VibUc, 2), Kit.Text(15f, true), new Rectangle(m, y, w, Kit.S(24)), verdict, TextFormatFlags.Right); y += Kit.S(24);
            FloorField f = r.Span.Field; text(r.Span.Label + (r.SingleBeam ? ", beam without joists" : ", joist floor"), small, new Rectangle(m, y, w, Kit.S(18)), Kit.Faint, TextFormatFlags.EndEllipsis); y += Kit.S(20);

            int limitsHigh = TextRenderer.MeasureText(g, limits, small, new Size(w - Kit.S(16), 1000), TextFormatFlags.WordBreak).Height + Kit.S(12), ladder = r.Vib25 != null ? Kit.S(46) : 0, rows = bars.Count * Kit.S(38), sketch = Math.Min(Kit.S(150), Height - y - rows - ladder - limitsHigh - Kit.S(12));
            if (sketch > Kit.S(74)) { Sketch(g, new Rectangle(m, y, w, sketch), f, small); y += sketch; }
            foreach (Bar b in bars)
            {
                bool good = b.Use <= 1 + 1e-9; Color c = good ? Kit.Ok : b.Info ? Kit.Warn : Kit.Bad; text(b.Name, Kit.Body, new Rectangle(m, y, w, Kit.S(18)), Kit.Ink, TextFormatFlags.Left); text(b.Value + "   " + b.Limit, small, new Rectangle(m, y, w, Kit.S(18)), good ? Kit.Ink2 : c, TextFormatFlags.Right);
                Rectangle track = new Rectangle(m, y + Kit.S(21), w, Kit.S(8)); using (Brush k = new SolidBrush(Color.FromArgb(0xE6, 0xEB, 0xF1))) g.FillRectangle(k, track);
                double top = 1.5; int full = (int)(track.Width * Math.Min(1, (double.IsInfinity(b.Use) ? top : b.Use) / top)), at1 = track.X + (int)(track.Width / top); using (Brush k = new SolidBrush(SlsColours.Of(double.IsInfinity(b.Use) ? 9 : b.Use))) g.FillRectangle(k, track.X, track.Y, full, track.Height);
                using (Pen p = new Pen(Kit.Ink, Kit.S(2))) g.DrawLine(p, at1, track.Y - Kit.S(3), at1, track.Bottom + Kit.S(3)); y += Kit.S(38);
            }
            if (ladder > 0)
            {
                text("Levels", small, new Rectangle(m, y, Kit.S(50), Kit.S(26)), Kit.Faint, TextFormatFlags.VerticalCenter); int x = m + Kit.S(52), each = (w - Kit.S(52)) / 8;
                for (int k = 0; k < 8; k++)
                {
                    Rectangle box = new Rectangle(x + k * each, y, each - Kit.S(4), Kit.S(26)); bool pass = r.Vib25.Pass[k]; using (Brush b = new SolidBrush(pass ? Color.FromArgb(0xD9, 0xEF, 0xE0) : Color.FromArgb(0xF9, 0xE1, 0xDF))) g.FillRectangle(b, box);
                    if (k == t0) using (Pen p = new Pen(Kit.Ink, Kit.S(2))) g.DrawRectangle(p, box); text(TimberSlsMath.Levels[k] + (pass ? " ✓" : " ✕"), k == t0 ? Kit.Strong : small, box, pass ? Kit.Ok : Kit.Bad, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
                text("Level I is the best. The frame is the wanted level.", small, new Rectangle(x, y + Kit.S(27), w - Kit.S(52), Kit.S(17)), Kit.Faint, TextFormatFlags.EndEllipsis); y += ladder;
            }
            Rectangle say = new Rectangle(m, y + Kit.S(4), w, limitsHigh); using (Brush b = new SolidBrush(Color.FromArgb(0xFD, 0xF3, 0xE1))) g.FillRectangle(b, say); using (Brush b = new SolidBrush(Kit.Warn)) g.FillRectangle(b, say.X, say.Y, Kit.S(3), say.Height); text(limits, small, new Rectangle(say.X + Kit.S(10), say.Y + Kit.S(6), say.Width - Kit.S(16), say.Height), Kit.Ink2, TextFormatFlags.WordBreak);
        }

        /// <summary>The beam in its first mode on rigid supports, and beside it the strip of floor that it carries.</summary>
        private void Sketch(Graphics g, Rectangle a, FloorField f, Font small)
        {
            int left = a.X + Kit.S(8), wide = (int)(a.Width * 0.54), mid = a.Y + (int)(a.Height * 0.42), sag = Math.Min(Kit.S(26), a.Height / 5); PointF[] low = new PointF[31], high = new PointF[31];
            for (int i = 0; i <= 30; i++) { float x = left + wide * i / 30f; double s = Math.Sin(Math.PI * i / 30) * sag; low[i] = new PointF(x, (float)(mid + s)); high[i] = new PointF(x, (float)(mid - s)); }
            using (Pen p = new Pen(Color.FromArgb(0x9F, 0xBB, 0xE8), Kit.S(2)) { DashStyle = DashStyle.Dash }) g.DrawLines(p, high); using (Pen p = new Pen(Kit.Blue, Kit.S(4))) g.DrawLines(p, low);
            foreach (int x in new[] { left, left + wide }) using (Brush b = new SolidBrush(Kit.Ink2)) g.FillPolygon(b, new[] { new Point(x, mid + Kit.S(3)), new Point(x - Kit.S(7), mid + Kit.S(15)), new Point(x + Kit.S(7), mid + Kit.S(15)) });
            double f1 = r.Vib25 != null ? r.Vib25.F1 : r.Vib04.F1; TextFormatFlags c = TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix; TextRenderer.DrawText(g, "first mode, f1 = " + N(f1) + " Hz", small, new Rectangle(left, a.Bottom - Kit.S(36), wide, Kit.S(17)), Kit.Ink, c); TextRenderer.DrawText(g, "l = " + TimberSlsMath.Num(r.Span.Length, 2) + " m, rigid supports", small, new Rectangle(left, a.Bottom - Kit.S(20), wide, Kit.S(17)), Kit.Faint, c);
            if (r.Support1.Length + r.Support2.Length > 0) TextRenderer.DrawText(g, "on " + string.Join(", ", new[] { r.Support1, r.Support2 }.Where(x => x.Length > 0)), small, new Rectangle(left, a.Y, wide, Kit.S(17)), Kit.Faint, c);
            // cross section: beams beside each other, the strip of this one filled
            int x0 = left + wide + Kit.S(26), x1 = a.Right - Kit.S(6), beam = Kit.S(9), deep = Kit.S(26), top = mid - Kit.S(8), centre = (x0 + x1) / 2, half = (x1 - x0) / 2 - Kit.S(8); if (half < Kit.S(30)) return;
            using (Brush b = new SolidBrush(Color.FromArgb(0xE3, 0xE8, 0xEF))) g.FillRectangle(b, x0, top - Kit.S(7), x1 - x0, Kit.S(7)); using (Brush b = new SolidBrush(Color.FromArgb(0x8F, 0xB2, 0xEE))) g.FillRectangle(b, centre - half / 2, top - Kit.S(7), half, Kit.S(7));
            foreach (int k in new[] { -1, 0, 1 }) { if (k != 0 && r.Span.Field.Role == FloorRole.Beam && double.IsNaN(k < 0 ? f.Left : f.Right)) continue; using (Brush b = new SolidBrush(k == 0 ? Kit.Blue : Color.FromArgb(0xB4, 0xBF, 0xCB))) g.FillRectangle(b, centre + k * half - beam / 2, top, beam, deep); }
            using (Pen p = new Pen(Kit.Ink2, 1) { StartCap = LineCap.ArrowAnchor, EndCap = LineCap.ArrowAnchor }) g.DrawLine(p, centre - half / 2, top - Kit.S(14), centre + half / 2, top - Kit.S(14));
            TextRenderer.DrawText(g, (r.SingleBeam ? "width " : "spacing ") + TimberSlsMath.Num(f.Each, 2) + " m", small, new Rectangle(x0, top - Kit.S(34), x1 - x0, Kit.S(17)), Kit.Ink, c); TextRenderer.DrawText(g, r.SingleBeam ? "floor on this beam" : "floor on this joist", small, new Rectangle(x0, a.Bottom - Kit.S(36), x1 - x0, Kit.S(17)), Kit.Ink, c); if (!r.SingleBeam) TextRenderer.DrawText(g, "whole floor " + TimberSlsMath.Num(f.Width, 2) + " m wide", small, new Rectangle(x0, a.Bottom - Kit.S(20), x1 - x0, Kit.S(17)), Kit.Faint, c);
        }
    }
}
