using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using AxisVM_plugin.Core;
using Nextra.Ui;

namespace AxisVM_plugin.UI
{
    /// <summary>The new size; null = keep what each member has. In mm.</summary>
    internal sealed class SectionChange { public double? Width, Depth; }

    /// <summary>One selected line as it is now; Problem says why it cannot be changed.</summary>
    internal sealed class SectionNow { public int LineId; public string Name = ""; public double Width, Depth; public string Problem; }

    /// <summary>Width and depth, filled in as they are now. The drawing shows the old outline and the new section to scale.</summary>
    internal class SectionModifierForm : KitForm
    {
        public SectionChange Change { get; private set; }

        private readonly List<SectionNow> good = new List<SectionNow>();
        private readonly int skipped;
        private readonly Scene3 scene;
        private readonly TextBox txtWidth = new TextBox(), txtDepth = new TextBox();
        private readonly string oldWidth, oldDepth;
        private readonly Sketch drawing;
        private readonly View3D view;
        private readonly KitButton btnOk;

        public SectionModifierForm(IList<SectionNow> lines, Scene3 scene)
            : base(ModelScene.Icon("SectionModifier"), "Section size", "Change the width or depth of rectangular members. Everything else about them stays.", 400, 480)
        {
            this.scene = scene ?? new Scene3();
            foreach (SectionNow s in lines) if (s.Problem == null) good.Add(s);
            skipped = lines.Count - good.Count;
            Chip = Kit.Count(good.Count, "member line", "member lines");
            oldWidth = Same(delegate(SectionNow s) { return s.Width; }); oldDepth = Same(delegate(SectionNow s) { return s.Depth; });

            Card size = Step("New size", null);
            size.Put(new Field("Width b", txtWidth, "mm", oldWidth.Length > 0 ? "now " + oldWidth : "they differ now", 90, 130));
            size.Put(new Field("Depth h", txtDepth, "mm", oldDepth.Length > 0 ? "now " + oldDepth : "they differ now", 90, 130));
            size.Put(Words.Note("Leave a field empty to keep what each member has."));
            drawing = size.Put(new Sketch(360, 230, Draw));
            if (skipped > 0)
            {
                string why = ""; foreach (SectionNow s in lines) if (s.Problem != null) { why = "Line " + s.LineId + ": " + s.Problem + "."; break; }
                Step(null, null).Put(new Notice(Kit.Count(skipped, "line is", "lines are") + " left out. " + why, Tone.Warn));
            }

            Card picture = Side.Put(new Card("Your selection with the new size", null));
            picture.Padding = new Padding(Kit.S(8), Kit.S(12), Kit.S(8), Kit.S(8));
            view = picture.Put(new View3D(390));

            btnOk = Ok; Ok.Click += BtnOk_Click;
            txtWidth.Text = oldWidth; txtDepth.Text = oldDepth;
            txtWidth.TextChanged += delegate { Changed(); }; txtDepth.TextChanged += delegate { Changed(); };
            view.Show(this.scene, false);
            Changed();
        }

        private string Same(Func<SectionNow, double> get)
        {
            if (good.Count == 0) return "";
            foreach (SectionNow s in good) if (Math.Abs(get(s) - get(good[0])) > 1e-3) return "";
            return get(good[0]).ToString("0.##", CultureInfo.CurrentCulture);
        }

        private bool Read(out SectionChange c, bool report)
        {
            c = new SectionChange(); double v;
            foreach (TextBox t in new[] { txtWidth, txtDepth })
            {
                if (t.Text.Trim().Length == 0) continue;
                if (!Kit.TryNumber(t.Text, out v) || v <= 0) { if (report) Fail(t, "Enter a size above 0 mm, or leave it empty."); return false; }
                if (t == txtWidth && t.Text != oldWidth) c.Width = v; else if (t == txtDepth && t.Text != oldDepth) c.Depth = v;
            }
            return true;
        }

        private void Changed()
        {
            SectionChange c;
            if (!Read(out c, false)) { Outcome = "One size is not valid."; return; }
            bool any = c.Width.HasValue || c.Depth.HasValue;
            Ok.Enabled = any && good.Count > 0;
            Ok.Text = "Change " + Kit.Count(good.Count, "line", "lines");
            Outcome = good.Count == 0 ? "No rectangular beam, rib or truss is selected."
                : !any ? "Type a new width or depth."
                : (c.Width.HasValue ? "Width " + Mm(c.Width.Value) : "Width stays") + ", " + (c.Depth.HasValue ? "depth " + Mm(c.Depth.Value) : "depth stays") + ".";
            foreach (Bar3 b in scene.Bars)
            {
                SectionNow s = good.Find(delegate(SectionNow x) { return x.LineId == b.Id; });
                if (s == null || b.Context) continue;
                b.Width = (c.Width ?? s.Width) / 1000; b.Depth = (c.Depth ?? s.Depth) / 1000; b.Colour = any ? Scene3.Blue : Scene3.Quiet;
            }
            view.Show(scene, true);
            drawing.Invalidate();
        }

        private static string Mm(double v) { return v.ToString("0.##", CultureInfo.CurrentCulture) + " mm"; }

        private void Draw(Graphics g, RectangleF r)
        {
            SectionChange c;
            if (good.Count == 0 || !Read(out c, false)) return;
            double b0 = good[0].Width, h0 = good[0].Depth, b1 = c.Width ?? b0, h1 = c.Depth ?? h0;
            double k = Math.Min((r.Width - 130) / Math.Max(b0, b1), (r.Height - 60) / Math.Max(h0, h1));
            float cx = r.Width / 2 - 14, cy = r.Height / 2 - 10, w = (float)(b1 * k), h = (float)(h1 * k);
            RectangleF now = new RectangleF(cx - w / 2, cy - h / 2, w, h);
            using (HatchBrush hatch = new HatchBrush(HatchStyle.WideUpwardDiagonal, Color.FromArgb(0xC9, 0xD9, 0xF5), Kit.Soft)) g.FillRectangle(hatch, now);
            using (Pen p = new Pen(Kit.Blue, 2.2f)) g.DrawRectangle(p, now.X, now.Y, now.Width, now.Height);
            if (c.Width.HasValue || c.Depth.HasValue)
                using (Pen p = new Pen(Kit.Edge, 1.4f) { DashStyle = DashStyle.Dash }) { float w0 = (float)(b0 * k), hh = (float)(h0 * k); g.DrawRectangle(p, cx - w0 / 2, cy - hh / 2, w0, hh); }
            using (Font f = new Font("Segoe UI", 12, GraphicsUnit.Pixel)) using (Brush ink = new SolidBrush(Kit.Ink)) using (Pen dim = new Pen(Kit.Ink2, 1))
            using (StringFormat mid = new StringFormat { Alignment = StringAlignment.Center })
            {
                float y = (float)(cy + Math.Max(h0, h1) * k / 2 + 12), x = (float)(cx + Math.Max(b0, b1) * k / 2 + 14);
                g.DrawLine(dim, now.Left, y, now.Right, y); g.DrawLine(dim, now.Left, y - 4, now.Left, y + 4); g.DrawLine(dim, now.Right, y - 4, now.Right, y + 4);
                g.DrawString("b " + Mm(b1), f, ink, cx, y + 4, mid);
                g.DrawLine(dim, x, now.Top, x, now.Bottom); g.DrawLine(dim, x - 4, now.Top, x + 4, now.Top); g.DrawLine(dim, x - 4, now.Bottom, x + 4, now.Bottom);
                g.DrawString("h " + Mm(h1), f, ink, x + 7, cy - 8);
            }
        }

        private void BtnOk_Click(object sender, EventArgs e)
        {
            SectionChange c;
            if (!Read(out c, true)) return;
            if (!c.Width.HasValue && !c.Depth.HasValue) { Fail(txtWidth, "Type a new width or depth first."); return; }
            Change = c;
            DialogResult = DialogResult.OK;
        }
    }
}
