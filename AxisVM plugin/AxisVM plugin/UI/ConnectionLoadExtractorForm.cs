using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using AxisVM_plugin.Core;
using AxisVM_plugin.Functions;
using Nextra.Ui;

namespace AxisVM_plugin.UI
{
    /// <summary>
    /// The choices of Connection loads: combinations, results and axes. The view shows the member ends that will be read
    /// and the axes the loads will be given in; "Show in AxisVM" draws those axes on the model as well.
    /// </summary>
    internal class ConnectionLoadExtractorForm : KitForm
    {
        /// <summary>1-based ids of the ticked load combinations.</summary>
        public List<int> SelectedComboIds { get; private set; }
        /// <summary>True = nonlinear static results, false = linear static.</summary>
        public bool NonLinear { get { return radNonLinear.Checked; } }
        /// <summary>Axes the loads are given in and the governing combinations are searched in.</summary>
        public ForceAxes Axes { get { return axes.System; } }
        public CustomAxes Custom { get { return axes.Custom; } }
        /// <summary>True while the axes are drawn on the model; the result window then keeps them.</summary>
        public bool AxesShown { get; private set; }

        private static bool lastNonLinear;

        private readonly CheckedListBox lstCombos;
        private readonly Segment radLinear, radNonLinear;
        private readonly AxesPicker axes;
        private readonly KitButton btnShowAxes, btnOk;
        private readonly View3D view;
        private readonly IList<MemberEnd> ends;
        private readonly Func<ForceAxes, CustomAxes, string> showAxes; // null = no model to draw on
        private readonly Action hideAxes;
        private readonly Timer redrawTimer = new Timer { Interval = 300 };

        public ConnectionLoadExtractorForm(string selection, IList<string> comboNames, IList<MemberEnd> ends, Func<ForceAxes, CustomAxes, string> showAxes, Action hideAxes)
            : base(ModelScene.Icon("ConnectionLoadExtractor"), "Connection loads", "Find the governing loads at the member ends of a connection.", 430, 540)
        {
            SelectedComboIds = new List<int>();
            this.ends = ends; this.showAxes = showAxes; this.hideAxes = hideAxes;
            Chip = selection;

            Card which = Step("Which load combinations?", null);
            lstCombos = new CheckedListBox { CheckOnClick = true, HorizontalScrollbar = true, IntegralHeight = false, BorderStyle = BorderStyle.FixedSingle, Font = Kit.Body, ForeColor = Kit.Ink, Height = Kit.S(190) };
            foreach (string name in comboNames) lstCombos.Items.Add(name, true);
            which.Put(lstCombos);
            KitButton all = new KitButton("All", Look.Quiet), none = new KitButton("None", Look.Quiet);
            all.Click += delegate { Tick(true); }; none.Click += delegate { Tick(false); };
            which.Put(new ButtonRow(all, none));
            radLinear = new Segment("Linear results") { Checked = !lastNonLinear }; radNonLinear = new Segment("Nonlinear results") { Checked = lastNonLinear };
            which.Put(new Columns(2, radLinear, radNonLinear));

            Card how = Step("In which directions?", "The largest and smallest value of each force and moment is searched in these axes. You can change them later without reading again.");
            axes = how.Put(new AxesPicker());
            btnShowAxes = new KitButton("Show in AxisVM", Look.Quiet) { Enabled = showAxes != null };
            btnShowAxes.Click += delegate { ToggleAxes(); };
            how.Put(new ButtonRow(btnShowAxes));

            Card picture = Side.Put(new Card("Your selection and the axes", null));
            picture.Padding = new Padding(Kit.S(8), Kit.S(12), Kit.S(8), Kit.S(8));
            view = picture.Put(new View3D(420));

            btnOk = Ok; Ok.Text = "Find governing loads"; Ok.Click += BtnOk_Click;
            axes.Changed += delegate { Say(lstCombos.CheckedIndices.Count); if (!axes.Valid) return; ShowScene(true); if (AxesShown) { redrawTimer.Stop(); redrawTimer.Start(); } };
            redrawTimer.Tick += delegate { redrawTimer.Stop(); if (AxesShown) DrawAxes(); };
            lstCombos.ItemCheck += delegate(object s, ItemCheckEventArgs e) { Say(lstCombos.CheckedIndices.Count + (e.NewValue == CheckState.Checked ? 1 : -1)); };
            Say(comboNames.Count);
            ShowScene(false);
        }

        private void Say(int combos)
        {
            Ok.Enabled = combos > 0 && axes.Valid;
            Outcome = combos == 0 ? "Tick at least one load combination." : "Searches " + Kit.Count(combos, "combination", "combinations") + " at " + Kit.Count(ends.Count, "member end", "member ends") + ". The model is not changed.";
        }

        private void ShowScene(bool keepView)
        {
            Scene3 s = ConnectionScene.Members(ends);
            ConnectionScene.AddAxes(s, ends, axes.System, axes.Custom);
            view.Show(s, keepView);
        }

        private void ToggleAxes()
        {
            AxesShown = !AxesShown;
            btnShowAxes.Text = AxesShown ? "Hide in AxisVM" : "Show in AxisVM";
            if (AxesShown) DrawAxes(); else hideAxes();
        }

        private void DrawAxes()
        {
            string error = showAxes(axes.System, axes.Custom);
            if (error != null) { AxesShown = false; btnShowAxes.Text = "Show in AxisVM"; Kit.Say(this, ModelScene.Icon("ConnectionLoadExtractor"), Text, "The axes could not be drawn", error, Tone.Warn); }
        }

        private void Tick(bool value) { for (int i = 0; i < lstCombos.Items.Count; i++) lstCombos.SetItemChecked(i, value); }

        private void BtnOk_Click(object sender, EventArgs e)
        {
            SelectedComboIds.Clear();
            foreach (int index in lstCombos.CheckedIndices) SelectedComboIds.Add(index + 1);
            if (SelectedComboIds.Count == 0) { Fail(lstCombos, "Tick at least one load combination."); return; }
            lastNonLinear = NonLinear;
            redrawTimer.Stop();
            DialogResult = DialogResult.OK;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) redrawTimer.Dispose();
            base.Dispose(disposing);
        }
    }
}
