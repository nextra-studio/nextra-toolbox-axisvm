// A calculation on the screen: the same headings, formulas with numbers and checks as in the report, drawn by the window itself. C# 5.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using Nextra.Ui;

namespace Nextra.Report
{
    internal sealed class CalcView : Panel
    {
        private ReportPaper paper; private string empty = "";
        public CalcView() { DoubleBuffered = true; AutoScroll = true; BackColor = Kit.Paper; SetStyle(ControlStyles.ResizeRedraw, true); }

        /// <summary>paper null: the text instead.</summary>
        public void Set(ReportPaper p, string without) { paper = p; empty = without ?? ""; AutoScrollPosition = new Point(0, 0); Measure(); Invalidate(); }
        private void Measure()
        {
            if (paper == null || Width < 40) { AutoScrollMinSize = Size.Empty; return; }
            using (Graphics g = CreateGraphics()) AutoScrollMinSize = new Size(0, (int)Draw(g, ClientSize.Width, 0, false) + Kit.S(12));
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); Measure(); }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); if (FindForm() != null && FindForm().ContainsFocus) Focus(); }   // so the wheel scrolls here
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit; g.Clear(BackColor);
            if (paper == null) { TextRenderer.DrawText(g, empty, Kit.Body, ClientRectangle, Kit.Faint, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak); return; }
            Draw(g, ClientSize.Width, AutoScrollPosition.Y, true);
        }

        /// <summary>Draws from top on and returns the height; paint false: measures only.</summary>
        private float Draw(Graphics g, float width, float top, bool paint)
        {
            float left = Kit.S(12), right = width - Kit.S(12), room = Math.Max(Kit.S(120), right - left), y = top + Kit.S(8), small = Kit.S(12); Font body = Kit.Body, strong = Kit.Strong, note = Kit.Text(12f, false);
            Func<string, Font, Color, float, float, float> words = (t, f, c, x, w) => { SizeF s = g.MeasureString(t, f, (int)Math.Max(20, w)); if (paint && y + s.Height > 0 && y < Height) using (Brush b = new SolidBrush(c)) g.DrawString(t, f, b, new RectangleF(x, y, w, s.Height + 2)); return s.Height; };
            foreach (ReportPaper.Item i in paper.Items)
            {
                switch (i.Kind)
                {
                    case 'h': y += Kit.S(10); y += words(i.Text, Kit.Text(14f, true), Kit.Ink, left, room) + Kit.S(4); break;
                    case 't': y += words(i.Text, body, Kit.Ink, left, room) + Kit.S(4); break;
                    case 'n': y += words(i.Text, note, Kit.Faint, left, room) + Kit.S(6); break;
                    case 'g':
                        {
                            int n = i.Align.Length; if (n == 0) break; bool facts = i.Head == null; List<string[]> all = i.Head == null ? i.Rows : new[] { i.Head }.Concat(i.Rows).ToList(); float pad = Kit.S(12); float[] w = new float[n];
                            for (int c = 0; c < n; c++) w[c] = all.Max(r => c < r.Length ? CellWidth(g, r[c], note) : 0) + pad; float sum = w.Sum(); if (facts) { w[0] = Math.Min(w[0], room * 0.42f); w[1] = room - w[0]; } else if (sum > room) for (int c = 0; c < n; c++) w[c] *= room / sum;
                            for (int r = 0; r < all.Count; r++)
                            {
                                bool head = !facts && r == 0; float x = left, high = Kit.S(18);
                                for (int c = 0; c < n && c < all[r].Length; c++) if (!all[r][c].StartsWith("$")) high = Math.Max(high, g.MeasureString(all[r][c], note, (int)Math.Max(20, w[c])).Height);
                                if (paint && y + high > 0 && y < Height)
                                {
                                    for (int c = 0; c < n && c < all[r].Length; c++)
                                    {
                                        string t = all[r][c]; Color ink = head || facts && c == 0 ? Kit.Faint : i.Align[c] == 'u' && t.Length > 0 ? ReportPaper.Over(t) ? Kit.Bad : Kit.Ok : Kit.Ink;
                                        if (t.StartsWith("$")) { Formula.Box b = Formula.NameBox(g, t.Substring(1), small); b.Draw(g, x + 2, y + Kit.S(13), ink); }
                                        else using (Brush b = new SolidBrush(ink)) using (StringFormat f = new StringFormat { Alignment = i.Align[c] == 'l' ? StringAlignment.Near : StringAlignment.Far }) g.DrawString(t, note, b, new RectangleF(x, y, w[c], high + 2), f);
                                        x += w[c];
                                    }
                                    using (Pen p = new Pen(Color.FromArgb(0xE3, 0xE8, 0xEF))) g.DrawLine(p, left, y + high + 1, right, y + high + 1);
                                }
                                y += high + Kit.S(3);
                            }
                            y += Kit.S(6); break;
                        }
                    case 's':
                        {
                            float clause = i.Clause.Length > 0 ? Math.Min(room * 0.24f, g.MeasureString(i.Clause, note).Width + Kit.S(6)) : 0; bool first = true;
                            foreach (Formula.Box b in i.Formula.Lines(g, i.Values, i.Result, i.Unit, Kit.S(16), room - clause - Kit.S(10)))
                            {
                                y += Kit.S(4); if (paint && y + b.Up + b.Down > 0 && y < Height) { b.Draw(g, left + Kit.S(first ? 6 : 24), y + b.Up, Kit.Ink); if (first && clause > 0) using (Brush k = new SolidBrush(Kit.Faint)) using (StringFormat f = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center }) g.DrawString(i.Clause, note, k, new RectangleF(right - clause, y, clause, Math.Max(b.Up + b.Down, Kit.S(18))), f); }
                                y += b.Up + b.Down; first = false;
                            }
                            y += Kit.S(4); break;
                        }
                    case 'c':
                        {
                            float h = Kit.S(i.Clause.Length > 0 ? 44 : 28); Color c = i.Good == null ? Kit.Warn : i.Good.Value ? Kit.Ok : Kit.Bad; y += Kit.S(4);
                            if (paint && y + h > 0 && y < Height)
                            {
                                RectangleF r = new RectangleF(left, y, room, h); using (Brush b = new SolidBrush(Color.FromArgb(0xF6, 0xF8, 0xFB))) g.FillRectangle(b, r); using (Brush b = new SolidBrush(c)) g.FillRectangle(b, left, y, Kit.S(4), h);
                                Rectangle line = new Rectangle((int)left + Kit.S(10), (int)y + Kit.S(4), (int)room - Kit.S(18), Kit.S(20)); TextRenderer.DrawText(g, i.Text, strong, line, Kit.Ink, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix); TextRenderer.DrawText(g, i.Unit, strong, line, c, TextFormatFlags.Right | TextFormatFlags.NoPrefix);
                                if (i.Clause.Length > 0) TextRenderer.DrawText(g, i.Clause, note, new Rectangle(line.X, line.Y + Kit.S(19), line.Width, Kit.S(18)), Kit.Faint, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                            }
                            y += h + Kit.S(4); break;
                        }
                }
            }
            return y - top;
        }
        private static float CellWidth(Graphics g, string t, Font f) { return t.StartsWith("$") ? Formula.NameBox(g, t.Substring(1), Kit.S(12)).W : g.MeasureString(t, f).Width; }
    }
}
