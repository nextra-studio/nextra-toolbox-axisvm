using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using AxisVM_plugin.Core;
using AxisVM_plugin.Functions;
using Nextra.Ui;

namespace AxisVM_plugin.UI
{
    /// <summary>
    /// The choices of One-way panels. The view shows the bays the user selected, the span arrow of each and which
    /// members will receive the load; it is worked out by the code that makes the panels.
    /// </summary>
    internal class OneWayLoadPanelForm : KitForm
    {
        // Remembered until AxisVM closes.
        private const int DirAuto = 0, DirX = 1, DirY = 2, DirAngle = 3, DirAutoLong = 4, DirUp = 5;
        private static int lastDir = DirAuto;
        private static string lastAngle = "0", lastJoistSpacing = "600", lastTolerance = "15";
        private static bool lastStrips;

        internal OneWayPanelOptions Options { get; private set; }

        private readonly bool convert;
        private readonly int count;
        private readonly Func<OneWayPanelOptions, OneWayPreview> preview;
        private Tile radAuto, radAutoLong, radX, radY, radAngle, radUp;
        private TextBox txtAngle, txtJoistSpacing, txtTolerance;
        private Tick chkStrips;
        private Field angle, spacing;
        private View3D view;
        private KitButton btnOk;
        private bool restoring = true;

        /// <param name="count">how many panels are converted, or boundaries found in the selected lines</param>
        /// <param name="preview">what the run would make for given options, without changing the model</param>
        public OneWayLoadPanelForm(bool convertPanels, int count, Func<OneWayPanelOptions, OneWayPreview> preview)
            : base(ModelScene.Icon("OneWayLoadPanel"), "One-way panels",
                convertPanels ? "Turn load panels into one-way panels. Their loads are kept." : "Make a one-way load panel in every bay between the selected members.", 470, 540)
        {
            convert = convertPanels; this.count = count; this.preview = preview;
            Chip = convert ? Kit.Count(count, "panel", "panels") : Kit.Count(count, "bay", "bays");

            Card span = Step("Which way does the floor span?", "The members at both ends of the arrow carry the load.");
            radAuto = Way("Shorter way", "Per bay", 90, 1.7f, false);
            radAutoLong = Way("Longer way", "Per bay", 0, 1.7f, false);
            radX = Way("Along x", "Level on a wall", 0, 1.25f, false);
            radY = Way("Along y", "", 90, 1.25f, false);
            radAngle = Way("At an angle", "", 30, 1.25f, false);
            radUp = Way("Up the slope", "Wall or roof", 90, 1.25f, true);
            span.Put(new Columns(3, radAuto, radAutoLong, radX, radY, radAngle, radUp));
            txtAngle = new TextBox();
            angle = span.Put(new Field("Angle", txtAngle, "°", "From the panel's own x axis", 110, 90));

            Card strips = Step("Edge beams", null);
            chkStrips = strips.Put(new Tick("Let the edge beams carry a strip too", "Adds a narrow panel along each beam that runs with the span."));
            txtJoistSpacing = new TextBox();
            spacing = strips.Put(new Field("Joist spacing", txtJoistSpacing, "mm", "", 110, 110));

            More more = Main.Put(new More("more options"));
            Card extra = more.Inner.Put(new Card(null, null));
            txtTolerance = new TextBox();
            extra.Put(new Field("Allowed skew", txtTolerance, "°", "A member this far from square to the span still carries load", 110, 90));

            Card picture = Side.Put(new Card("Your selection", null));
            picture.Padding = new Padding(Kit.S(8), Kit.S(12), Kit.S(8), Kit.S(8));
            view = picture.Put(new View3D(430));

            btnOk = Ok; Ok.Click += BtnOk_Click;
            (lastDir == DirX ? radX : lastDir == DirY ? radY : lastDir == DirAngle ? radAngle : lastDir == DirAutoLong ? radAutoLong : lastDir == DirUp ? radUp : radAuto).Checked = true;
            txtAngle.Text = lastAngle; chkStrips.Checked = lastStrips; txtJoistSpacing.Text = lastJoistSpacing; txtTolerance.Text = lastTolerance;
            foreach (RadioButton r in new RadioButton[] { radAuto, radAutoLong, radX, radY, radAngle, radUp }) r.CheckedChanged += delegate(object s, EventArgs e) { if (((RadioButton)s).Checked) Changed(); };
            chkStrips.CheckedChanged += delegate { Changed(); };
            foreach (TextBox t in new[] { txtAngle, txtJoistSpacing, txtTolerance }) t.TextChanged += delegate { Changed(); };
            restoring = false;
            Changed();
        }

        private int Direction
        {
            get { return radX.Checked ? DirX : radY.Checked ? DirY : radAngle.Checked ? DirAngle : radUp.Checked ? DirUp : radAutoLong.Checked ? DirAutoLong : DirAuto; }
        }

        private bool Read(out OneWayPanelOptions opt, bool report)
        {
            opt = new OneWayPanelOptions { SpanAngleIsLocal = true, NoSpacing = !chkStrips.Checked };
            switch (Direction)
            {
                case DirX: opt.UseSpanAngle = true; opt.SpanAngleDeg = 0; break;
                case DirY: opt.UseSpanAngle = true; opt.SpanAngleDeg = 90; break;
                case DirAngle:
                    opt.UseSpanAngle = true;
                    if (!OneWayPanelOptions.TryParseNumber(txtAngle.Text, out opt.SpanAngleDeg)) { if (report) Fail(txtAngle, "Enter the angle in degrees."); return false; }
                    break;
                case DirAutoLong: opt.SpanningDirection = 3; break;
                case DirUp: opt.SpanVector = new double[] { 0, 0, 1 }; break;
            }
            if (chkStrips.Checked)
            {
                double w;
                if (!OneWayPanelOptions.TryParseNumber(txtJoistSpacing.Text, out w) || w <= 0.002) { if (report) Fail(txtJoistSpacing, "Enter a joist spacing above 0 mm."); return false; }
                opt.EdgeSpacingMm = w / 2; // the edge beam takes half a joist bay
            }
            if (!OneWayPanelOptions.TryParseNumber(txtTolerance.Text, out opt.AngleToleranceDeg) || opt.AngleToleranceDeg < 0 || opt.AngleToleranceDeg >= 45)
            { if (report) Fail(txtTolerance, "Enter an angle from 0 up to 45 degrees."); return false; }
            return true;
        }

        private bool shown;
        private void Changed()
        {
            if (restoring) return;
            Stack.Show(angle, radAngle.Checked);
            Stack.Show(spacing, chkStrips.Checked);
            Ok.Text = (convert ? "Convert " : "Create ") + Kit.Count(count, "panel", "panels");
            OneWayPanelOptions opt;
            if (!Read(out opt, false)) { Outcome = "One number is missing or not valid."; return; }
            if (chkStrips.Checked) spacing.Hint = "Each strip is " + (opt.EdgeSpacingMm).ToString("0.#") + " mm wide: half a joist bay";
            if (preview == null) return;
            OneWayPreview p;
            try { p = preview(opt); }
            catch (Exception ex) { Outcome = ex.Message; return; }
            view.Show(p.Scene, shown); shown = true;
            int good = count - p.Problems.Count;
            Ok.Enabled = good > 0;
            if (good > 0) Ok.Text = (convert ? "Convert " : "Create ") + Kit.Count(good, "panel", "panels");
            Outcome = p.Problems.Count > 0 ? p.Problems[0] + (p.Problems.Count > 1 ? " " + (p.Problems.Count - 1) + " more cannot be used." : "")
                : convert ? "The old " + (count == 1 ? "panel is" : "panels are") + " replaced; loads move to the new ones."
                : chkStrips.Checked ? "Every bay becomes one panel and two edge strips." : "Blue members receive the load.";
        }

        private void BtnOk_Click(object sender, EventArgs e)
        {
            OneWayPanelOptions opt;
            if (!Read(out opt, true)) return;
            Options = opt;
            lastDir = Direction; lastAngle = txtAngle.Text; lastStrips = chkStrips.Checked; lastJoistSpacing = txtJoistSpacing.Text; lastTolerance = txtTolerance.Text;
            DialogResult = DialogResult.OK;
        }

        /// <summary>A bay with its span arrows; the two sides that carry it are blue.</summary>
        private static Tile Way(string text, string hint, double deg, float ratio, bool slope)
        {
            return new Tile(text, hint, delegate(Graphics g, RectangleF r)
            {
                float h = 44, w = Math.Min(r.Width - 6, h * ratio), x = (r.Width - w) / 2, y = (r.Height - h) / 2;
                PointF tl = new PointF(x, y), tr = new PointF(x + w, y), br = new PointF(x + w, y + h), bl = new PointF(x, y + h);
                if (slope) { tl.X += 14; tr.X += 14; bl.X -= 8; br.X -= 8; }
                using (Brush b = new SolidBrush(Color.FromArgb(36, Kit.Blue))) g.FillPolygon(b, new[] { tl, tr, br, bl });
                bool across = deg > 45;
                using (Pen on = new Pen(Kit.Blue, 4)) using (Pen off = new Pen(Kit.Line, 2))
                {
                    g.DrawLine(across ? on : off, tl, tr); g.DrawLine(across ? on : off, bl, br);
                    g.DrawLine(across ? off : on, tl, bl); g.DrawLine(across ? off : on, tr, br);
                }
                double a = deg * Math.PI / 180; float cx = (tl.X + br.X) / 2, cy = y + h / 2, half = across ? 15 : w * 0.34f;
                float dx = (float)Math.Cos(a) * half + (slope ? 5 : 0), dy = -(float)Math.Sin(a) * half;
                using (Pen p = new Pen(Kit.Red, 2)) using (AdjustableArrowCap cap = new AdjustableArrowCap(3.5f, 3.5f)) { p.CustomEndCap = cap; if (!slope) p.CustomStartCap = cap; g.DrawLine(p, cx - dx, cy - dy, cx + dx, cy + dy); }
            }) { PictureHeight = 54 };
        }
    }

    /// <summary>What a run with certain options would make.</summary>
    internal sealed class OneWayPreview { public Scene3 Scene = new Scene3(); public List<string> Problems = new List<string>(); }
}
