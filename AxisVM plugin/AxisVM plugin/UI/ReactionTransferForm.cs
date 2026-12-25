using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;
using AxisVM;
using AxisVM_plugin.Core;
using Nextra.Ui;

namespace AxisVM_plugin.UI
{
    /// <summary>
    /// The choices of Reaction transfer. The view shows the reactions themselves as arrows with their values, so the user
    /// sees what is taken along, and that there are results at all, before a file is written.
    /// </summary>
    internal class ReactionTransferForm : KitForm
    {
        // Order matches the entries of cbEnvComponent below.
        private static readonly ENodalSupportForce[] EnvComponents =
        {
            ENodalSupportForce.nsfRx, ENodalSupportForce.nsfRy, ENodalSupportForce.nsfRz,
            ENodalSupportForce.nsfRxx, ENodalSupportForce.nsfRyy, ENodalSupportForce.nsfRzz
        };

        public ReactionTransferSettings Settings { get; private set; }

        private readonly string sourceFile;
        private readonly Func<ReactionTransferSettings, ReactionTransferLogic.Preview> preview;
        private readonly Tile rbNewFile, rbExistingFile;
        private readonly TextBox txtFilePath = new TextBox(), txtMatchTolerance = new TextBox();
        private readonly KitButton btnBrowse, btnTransfer;
        private readonly Segment rbLinear, rbNonLinear, rbEnvelope;
        private readonly Picker cbEnvComponent = new Picker(), cbEnvMinMax = new Picker(), cbShow = new Picker();
        private readonly Tick chkTransferSupports;
        private readonly Field file, tolerance;
        private readonly Columns envelope;
        private readonly View3D view;
        private readonly Notice none;
        private ReactionTransferLogic.Preview data;
        private string newPath = "", existingPath = "";
        private bool loading;

        public ReactionTransferForm(string sourceFile, int supports, Func<ReactionTransferSettings, ReactionTransferLogic.Preview> preview)
            : base(ModelScene.Icon("ReactionTransfer"), "Reaction transfer", "Take the reactions of the selected supports to another model, as point loads.", 460, 540)
        {
            this.sourceFile = sourceFile; this.preview = preview;
            Chip = Kit.Count(supports, "support", "supports");

            Card where = Step("Where should they go?", null);
            rbNewFile = new Tile("A new model", "A copy with only what you selected", delegate(Graphics g, RectangleF r) { Files(g, r, true); });
            rbExistingFile = new Tile("An existing model", "Added to it, with a backup first", delegate(Graphics g, RectangleF r) { Files(g, r, false); });
            where.Put(new Columns(2, rbNewFile, rbExistingFile));
            btnBrowse = new KitButton("Choose…", Look.Quiet); btnBrowse.Click += delegate { Browse(); };
            txtFilePath.ReadOnly = true;
            file = where.Put(new Field("File", txtFilePath, "", "", 50, 0, btnBrowse));

            Card which = Step("Which results?", null);
            rbLinear = new Segment("Linear"); rbNonLinear = new Segment("Nonlinear"); rbEnvelope = new Segment("Envelope");
            which.Put(new Columns(3, rbLinear, rbNonLinear, rbEnvelope));
            cbEnvComponent.Items.AddRange(new object[] { "Rx", "Ry", "Rz", "Rxx", "Ryy", "Rzz" }); cbEnvComponent.SelectedIndex = 2;
            cbEnvMinMax.Items.AddRange(new object[] { "largest", "smallest" }); cbEnvMinMax.SelectedIndex = 0;
            envelope = which.Put(new Columns(2, new Field("Where", cbEnvComponent, "", "", 50, 0), new Field("is", cbEnvMinMax, "", "", 24, 0)));

            More more = Main.Put(new More("more options"));
            Card extra = more.Inner.Put(new Card(null, null));
            chkTransferSupports = extra.Put(new Tick("Keep the supports in the new model", "Untick to leave them out of the copy."));
            chkTransferSupports.Checked = true;
            txtMatchTolerance.Text = 1.0.ToString("0.0");
            tolerance = extra.Put(new Field("Same node within", txtMatchTolerance, "mm", "A node this close is used; otherwise a new one is made", 130, 90));

            Card picture = Side.Put(new Card("Reactions", null));
            picture.Padding = new Padding(Kit.S(8), Kit.S(12), Kit.S(8), Kit.S(8));
            picture.Put(new Field("Show", cbShow, "", "", 50, 0));
            none = picture.Put(new Notice("", Tone.Warn));
            view = picture.Put(new View3D(360));

            btnTransfer = Ok; Ok.Click += BtnTransfer_Click; Ok.Text = "Transfer";
            rbNewFile.Checked = true; rbLinear.Checked = true;
            rbNewFile.CheckedChanged += delegate { txtFilePath.Text = rbNewFile.Checked ? newPath : existingPath; Changed(); };
            foreach (Segment s in new[] { rbLinear, rbNonLinear, rbEnvelope }) s.CheckedChanged += delegate(object o, EventArgs e) { if (((Segment)o).Checked) Load3D(); };
            cbEnvComponent.SelectedIndexChanged += delegate { Load3D(); }; cbEnvMinMax.SelectedIndexChanged += delegate { Load3D(); };
            cbShow.SelectedIndexChanged += delegate { if (!loading) ShowCase(true); };
            Load3D();
        }

        private bool shown;
        private ReactionTransferSettings Now()
        {
            return new ReactionTransferSettings
            {
                TargetFilePath = txtFilePath.Text, ModifyExistingFile = rbExistingFile.Checked, TransferSupports = chkTransferSupports.Checked,
                ResultType = rbEnvelope.Checked ? 2 : rbNonLinear.Checked ? 1 : 0, NodeMatchToleranceM = 0.001,
                EnvelopeComponent = EnvComponents[Math.Max(0, cbEnvComponent.SelectedIndex)], EnvelopeMinMax = cbEnvMinMax.SelectedIndex == 1 ? EMinMaxType.mtMin : EMinMaxType.mtMax
            };
        }

        private void Load3D()
        {
            data = null; string problem = "";
            if (preview != null) try { Cursor = Cursors.WaitCursor; data = preview(Now()); } catch (Exception ex) { problem = ex.Message; } finally { Cursor = Cursors.Default; }
            loading = true;
            string was = cbShow.Text; cbShow.Items.Clear();
            if (data != null) foreach (string n in data.Cases) cbShow.Items.Add(n);
            if (cbShow.Items.Count > 0) cbShow.SelectedIndex = Math.Max(0, cbShow.Items.IndexOf(was));
            loading = false;
            bool empty = cbShow.Items.Count == 0;
            none.Set(problem.Length > 0 ? problem : "No reactions found. Run the analysis in AxisVM and select supports, or choose other results.", Tone.Warn);
            Stack.Show(none, empty); Stack.Show(cbShow.Parent, !empty);
            ShowCase(shown); shown = true;
            Changed();
        }

        private void ShowCase(bool keepView)
        {
            if (data == null) return;
            data.Select(cbShow.SelectedIndex);
            view.Show(data.Scene, keepView);
        }

        private void Changed()
        {
            bool existing = rbExistingFile.Checked;
            Stack.Show(envelope, rbEnvelope.Checked); Stack.Show(chkTransferSupports, !existing); Stack.Show(tolerance, existing);
            int n = data == null ? 0 : data.Count;
            Ok.Enabled = n > 0 || preview == null;
            Ok.Text = "Transfer " + Kit.Count(n, "reaction", "reactions");
            string name = txtFilePath.Text.Length > 0 ? Path.GetFileName(txtFilePath.Text) : "the file you choose";
            Outcome = n == 0 && preview != null ? "There is nothing to transfer yet."
                : existing ? "The loads are added to " + name + ", which then stays open. Nothing in it is deleted."
                : "This model is saved, then " + name + " opens with your selection and the loads.";
        }

        private void Browse()
        {
            string dir = ""; try { dir = Path.GetDirectoryName(sourceFile); } catch { }
            using (FileDialog d = rbNewFile.Checked ? (FileDialog)new SaveFileDialog { Title = "Save the new model as", FileName = Path.GetFileNameWithoutExtension(sourceFile ?? "") + " reactions" } : new OpenFileDialog { Title = "Choose the model to add the loads to", CheckFileExists = true })
            {
                d.Filter = "AxisVM model (*.axs)|*.axs";
                if (Directory.Exists(dir)) d.InitialDirectory = dir;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                if (rbNewFile.Checked) newPath = d.FileName; else existingPath = d.FileName;
                txtFilePath.Text = d.FileName;
            }
            Changed();
        }

        private void BtnTransfer_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(txtFilePath.Text)) Browse();
            if (string.IsNullOrWhiteSpace(txtFilePath.Text)) { Fail(txtFilePath, "Choose a file first."); return; }
            if (ReactionTransferLogic.PathsMatch(txtFilePath.Text, sourceFile)) { Fail(txtFilePath, "That is the model that is open now. Choose another file."); return; }
            ReactionTransferSettings s = Now();
            if (s.ModifyExistingFile)
            {
                double mm;
                if (!Kit.TryNumber(txtMatchTolerance.Text, out mm) || mm <= 0) { Fail(txtMatchTolerance, "Enter a distance above 0 mm."); return; }
                s.NodeMatchToleranceM = mm / 1000.0;
            }
            Settings = s;
            DialogResult = DialogResult.OK;
        }

        /// <summary>A frame on supports, its reactions, and the model below that gets them as loads.</summary>
        private static void Files(Graphics g, RectangleF r, bool fresh)
        {
            float cx = r.Width / 2;
            using (Pen up = new Pen(Kit.Edge, 2.4f)) { g.DrawLine(up, cx - 34, 22, cx - 34, 4); g.DrawLine(up, cx - 35, 4, cx + 35, 4); g.DrawLine(up, cx + 34, 22, cx + 34, 4); }
            using (Pen p = new Pen(Kit.Red, 2)) using (AdjustableArrowCap cap = new AdjustableArrowCap(3.5f, 3.5f)) { p.CustomEndCap = cap; g.DrawLine(p, cx - 34, 24, cx - 34, 39); g.DrawLine(p, cx + 34, 24, cx + 34, 39); }
            using (Pen low = new Pen(Kit.Blue, 3) { DashStyle = fresh ? DashStyle.Dash : DashStyle.Solid }) { g.DrawLine(low, cx - 52, 42, cx + 52, 42); }
            if (!fresh) using (Pen low = new Pen(Kit.Blue, 3)) { g.DrawLine(low, cx - 50, 42, cx - 50, 60); g.DrawLine(low, cx, 42, cx, 60); g.DrawLine(low, cx + 50, 42, cx + 50, 60); }
        }
    }
}
