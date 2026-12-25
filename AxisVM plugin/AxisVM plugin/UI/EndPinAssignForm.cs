using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using AxisVM_plugin.Core;
using AxisVM_plugin.Functions;
using Nextra.Ui;

namespace AxisVM_plugin.UI
{
    /// <summary>
    /// The choices of End pins. The view at the right shows the user's own members, and rings at the ends that will get
    /// the release; it is worked out by the same code as the run, so it cannot show something else.
    /// </summary>
    internal class EndPinAssignForm : KitForm
    {
        // Remembered until AxisVM closes.
        private static EndPinSettings last = new EndPinSettings();

        public EndPinSettings Settings { get; private set; }

        private readonly Scene3 scene;
        private readonly Func<EndPinSettings, EndPinAssignFunction.ChainPlan> plan;

        private Tile radHinge, radSpring;
        private Segment radBoth, radStart, radEnd, radAxes, radY, radZ;
        private TextBox txtStiffness, txtAngleTolerance;
        private Tick chkReleaseTorsion, chkModifyIntermediate, chkAutoOrient, chkModelContinuity;
        private Field stiffness;
        private View3D view;
        private KitButton btnOk;
        private bool restoring = true;

        /// <param name="scene">the selected members</param>
        /// <param name="plan">works out the chains for given settings, without changing the model; null in the offline preview</param>
        public EndPinAssignForm(Scene3 scene, Func<EndPinSettings, EndPinAssignFunction.ChainPlan> plan)
            : base(ModelScene.Icon("EndPinAssign"), "End pins", "Release the ends of beams and ribs. Joints inside a run stay fixed.", 440, 520)
        {
            this.scene = scene ?? new Scene3(); this.plan = plan;

            Card kind = Step("How is the end connected?", null);
            radHinge = new Tile("Hinge", "Turns freely", delegate(Graphics g, RectangleF r) { Joint(g, r, false); });
            radSpring = new Tile("Spring", "Turns with a stiffness", delegate(Graphics g, RectangleF r) { Joint(g, r, true); });
            kind.Put(new Columns(2, radHinge, radSpring));
            txtStiffness = new TextBox();
            stiffness = kind.Put(new Field("Stiffness", txtStiffness, "kNm/rad", "About each released axis", 110, 140));

            Card where = Step("Which ends?", "Lines that run on in one direction count as one member.");
            radBoth = new Segment("Both ends"); radStart = new Segment("Start only"); radEnd = new Segment("End only");
            where.Put(new Columns(3, radBoth, radStart, radEnd));
            chkModifyIntermediate = where.Put(new Tick("Remove old releases first", "Every selected member becomes fixed before the new release is set."));

            More more = Main.Put(new More("more options"));
            Card extra = more.Inner.Put(new Card(null, null));
            extra.Put(new Words("Released bending", Kit.Strong, Kit.Ink));
            radAxes = new Segment("Both axes"); radY = new Segment("Local y only"); radZ = new Segment("Local z only");
            extra.Put(new Columns(3, radAxes, radY, radZ));
            extra.Put(Words.Note("Local y is the strong axis of an upright section: bending under vertical load."));
            chkReleaseTorsion = extra.Put(new Tick("Also release torsion", "At one end of each member; at both ends it would spin freely."));
            chkAutoOrient = extra.Put(new Tick("Point all lines of a member the same way", "Turns the local x axis where needed, so start and end are clear."));
            chkModelContinuity = extra.Put(new Tick("Look at members that are not selected too", "An end that runs on into another member then gets no release."));
            txtAngleTolerance = new TextBox();
            extra.Put(new Field("Largest bend", txtAngleTolerance, "°", "Up to this bend, two lines are one member", 110, 90));

            Card picture = Side.Put(new Card("Your selection", null));
            picture.Padding = new Padding(Kit.S(8), Kit.S(12), Kit.S(8), Kit.S(8));
            view = picture.Put(new View3D(400));

            btnOk = Ok; Ok.Click += BtnOk_Click;
            Restore();
            foreach (RadioButton r in new RadioButton[] { radHinge, radSpring, radBoth, radStart, radEnd, radAxes, radY, radZ }) r.CheckedChanged += delegate { Changed(); };
            foreach (CheckBox c in new CheckBox[] { chkReleaseTorsion, chkModifyIntermediate, chkAutoOrient, chkModelContinuity }) c.CheckedChanged += delegate { Changed(); };
            txtStiffness.TextChanged += delegate { Changed(); };
            txtAngleTolerance.TextChanged += delegate { Changed(); };
            restoring = false;
            view.Show(this.scene, false);
            Changed();
        }

        private void Restore()
        {
            radHinge.Checked = !last.IsSemiRigid; radSpring.Checked = last.IsSemiRigid;
            radBoth.Checked = last.Target == PinTarget.ChainBothEnds; radStart.Checked = last.Target == PinTarget.ChainStartNode; radEnd.Checked = last.Target == PinTarget.ChainEndNode;
            radAxes.Checked = last.Axes == PinAxes.Both; radY.Checked = last.Axes == PinAxes.LocalY; radZ.Checked = last.Axes == PinAxes.LocalZ;
            txtStiffness.Text = last.Stiffness.ToString("0.###", CultureInfo.CurrentCulture);
            txtAngleTolerance.Text = last.AngleTolerance.ToString("0.###", CultureInfo.CurrentCulture);
            chkReleaseTorsion.Checked = last.ReleaseTorsion; chkModifyIntermediate.Checked = last.ModifyIntermediateReleases;
            chkAutoOrient.Checked = last.AutoOrient; chkModelContinuity.Checked = last.CheckModelContinuity;
        }

        /// <summary>The settings as they stand; a wrong number is reported at its field when <paramref name="report"/> is set.</summary>
        private bool Read(out EndPinSettings s, bool report)
        {
            s = new EndPinSettings
            {
                IsSemiRigid = radSpring.Checked,
                Target = radStart.Checked ? PinTarget.ChainStartNode : radEnd.Checked ? PinTarget.ChainEndNode : PinTarget.ChainBothEnds,
                Axes = radY.Checked ? PinAxes.LocalY : radZ.Checked ? PinAxes.LocalZ : PinAxes.Both,
                ReleaseTorsion = chkReleaseTorsion.Checked, ModifyIntermediateReleases = chkModifyIntermediate.Checked,
                AutoOrient = chkAutoOrient.Checked, CheckModelContinuity = chkModelContinuity.Checked, Stiffness = 0
            };
            if (!TryFiniteNonNegative(txtAngleTolerance.Text, out s.AngleTolerance) || s.AngleTolerance > 90)
            { if (report) Fail(txtAngleTolerance, "Enter an angle from 0 to 90 degrees."); return false; }
            if (s.IsSemiRigid && !TryFiniteNonNegative(txtStiffness.Text, out s.Stiffness))
            { if (report) Fail(txtStiffness, "Enter a stiffness of 0 or more."); return false; }
            return true;
        }

        private void Changed()
        {
            if (restoring) return;
            Stack.Show(stiffness, radSpring.Checked);
            EndPinSettings s;
            if (!Read(out s, false)) { Outcome = "Check the marked number."; return; }
            if (plan != null) scene.Marks.Clear();
            int lines = 0, ends = plan == null ? scene.Marks.Count : 0; string note = "";
            if (plan != null)
            {
                try
                {
                    EndPinAssignFunction.ChainPlan p = plan(s);
                    List<EndPinAssignFunction.PinEnd> targets = EndPinAssignFunction.Targets(p, s);
                    foreach (EndPinAssignFunction.PinEnd e in targets) scene.Marks.Add(EndPinAssignFunction.Mark(e, s));
                    lines = p.LineIds.Count; ends = targets.Count;
                    if (p.Unordered.Count > 0 && s.Target != PinTarget.ChainBothEnds) note = " Members that branch or close have no start or end and are skipped.";
                    Chip = Kit.Count(lines, "line", "lines") + " · " + Kit.Count(p.Chains, "member", "members");
                }
                catch (Exception ex) { Outcome = ex.Message; Ok.Enabled = false; return; }
            }
            view.Show(scene, true);
            string joint = s.IsSemiRigid ? "a spring" : "a hinge";
            bool useful = plan == null || ends > 0 || (s.ModifyIntermediateReleases && lines > 0);
            Ok.Enabled = useful;
            Ok.Text = ends > 0 || plan == null ? "Release " + Kit.Count(ends, "end", "ends") : "Remove releases";
            Outcome = !useful ? "No end here can take a release." + note
                : ends == 0 && plan != null ? "All ends become fixed; none gets a release." + note
                : Kit.Count(ends, "end gets", "ends get") + " " + joint + ". " + (s.ModifyIntermediateReleases ? "All other ends become fixed." : "Other ends stay as they are.") + note;
        }

        // Accept the user's decimal separator and the dot used in the dialog defaults.
        // Thousands separators are deliberately excluded to avoid misreading 1.5 as 15.
        internal static bool TryFiniteNonNegative(string text, out double value) { return Kit.TryNumber(text, out value) && value >= 0; }

        private void BtnOk_Click(object sender, EventArgs e)
        {
            EndPinSettings s;
            if (!Read(out s, true)) return;
            Settings = last = s;
            DialogResult = DialogResult.OK;
        }

        /// <summary>A beam end at a column: a ring for a hinge, a coil around it for a spring.</summary>
        private static void Joint(Graphics g, RectangleF r, bool spring)
        {
            float y = r.Height / 2, x = r.Width * 0.30f, end = r.Width * 0.86f;
            using (Brush b = new SolidBrush(Kit.Line)) g.FillRectangle(b, x - 22, 4, 9, r.Height - 8);
            using (Pen beam = new Pen(Kit.Ink, 5)) g.DrawLine(beam, x, y, end, y);
            using (Pen blue = new Pen(Kit.Blue, 2.4f))
            {
                using (Pen link = new Pen(Kit.Ink, 5)) g.DrawLine(link, x - 13, y, x - 6, y);
                g.FillEllipse(Brushes.White, x - 7, y - 7, 14, 14); g.DrawEllipse(blue, x - 7, y - 7, 14, 14);
                if (spring)
                {
                    PointF[] coil = new PointF[60];
                    for (int i = 0; i < coil.Length; i++) { double t = i / 59.0, a = -Math.PI * 0.75 + t * Math.PI * 3.4, q = 11 + 9 * t; coil[i] = new PointF(x + (float)(q * Math.Cos(a)), y + (float)(q * Math.Sin(a))); }
                    g.DrawLines(blue, coil);
                }
            }
            if (spring) return;
            using (Pen turned = new Pen(Color.FromArgb(120, Kit.Blue), 3) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash }) g.DrawLine(turned, x + 7, y + 3, end - 4, y + 20);
        }
    }
}
