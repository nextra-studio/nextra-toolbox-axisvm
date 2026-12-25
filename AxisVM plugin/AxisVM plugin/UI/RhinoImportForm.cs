using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;
using AxisVM_plugin.Core;
using Nextra.Ui;

namespace AxisVM_plugin.UI
{
    /// <summary>What the window asks of the open model (all optional: without them it only shows the file).</summary>
    internal class RhinoImportHost
    {
        /// <summary>Writes the catalog lists for Rhino and returns a one-line summary.</summary>
        public Func<string> ExportCatalog;
        /// <summary>What an earlier load of a file, or a send with it, left in the open model.</summary>
        public Func<string, LinkedItems> FindLinked;
        /// <summary>What "only what changed" would rebuild (file, units, merge tolerance in m). Reads only.</summary>
        public Func<string, AxUnits, double, LinkDiffPlan> Plan;
    }

    /// <summary>
    /// One file shared with Rhino (AxExport or AxLink) and the two directions: build or update this model from it, or send
    /// what changed in AxisVM. The picked file is read at once: the 3D view shows what is in it and, for an update, what
    /// will be rebuilt. Units and tolerance start as Rhino recorded them.
    /// </summary>
    internal class RhinoImportForm : KitForm
    {
        public enum FormAction { Load, SendToRhino }

        public FormAction Action { get { return radTo.Checked ? FormAction.SendToRhino : FormAction.Load; } }
        public string FilePath { get { return txtPath.Text.Trim(); } }
        public bool DryRun { get { return chkDryRun.Checked; } }
        public bool AutoIntersect { get { return chkAutoIntersect.Checked; } }
        public bool RemeshRebuilt { get { return chkRemesh.Checked && ReplacePrevious; } }
        /// <summary>The model holds this file already: update that, never build a second copy on top (AxisVM can crash on it).</summary>
        public bool ReplacePrevious { get { return earlierLoad != null && earlierLoad.Total > 0; } }
        public bool OnlyChanges { get { return ReplacePrevious && radOnlyChanges.Checked; } }

        /// <summary>Node merge tolerance in metres (the field is in millimetres).</summary>
        public double ToleranceM { get { double mm; return Kit.TryNumber(txtTolerance.Text, out mm) ? Math.Max(mm, 0.0001) / 1000.0 : 0.001; } }

        public AxUnits Units
        {
            get
            {
                int li = Math.Max(0, cboLength.SelectedIndex), fi = Math.Max(0, cboForce.SelectedIndex);
                return new AxUnits { LengthToM = AxUnits.LengthUnitFactors[li], LengthName = AxUnits.LengthUnitNames[li], ForceSystem = fi, ForceName = fi == 1 ? "N, mm" : "kN, m" };
            }
        }

        private readonly RhinoImportHost host;
        private readonly TextBox txtPath, txtTolerance;
        private readonly Notice info, pending;
        private readonly Tile radFrom, radTo, radOnlyChanges, radRebuild;
        private readonly Tick chkDryRun, chkAutoIntersect, chkRemesh, chkAnyway;
        private readonly Picker cboLength, cboForce;
        private readonly KitButton btnCatalog, btnOk;
        private readonly Field tolerance;
        private readonly Card update, send, picture;
        private readonly More more;
        private readonly Words catalogInfo;
        private readonly View3D view;

        private LinkedItems earlierLoad;
        private RhinoModel rhino;           // the picked file; null when it cannot be read or does not exist yet
        private LinkFile.Status status;
        private bool isLink, reading;
        private string readPath;

        public RhinoImportForm(string initialPath, RhinoImportHost host, bool showSend)
            : base(ModelScene.Icon("RhinoImport"), "Rhino import", "Build this model from Rhino, update it, or send your AxisVM changes back.", 460, 560)
        {
            this.host = host ?? new RhinoImportHost();

            Card file = Step("Which file do you share with Rhino?", null);
            txtPath = new TextBox();
            KitButton browse = new KitButton("Choose...", Look.Quiet);
            browse.Click += delegate { Browse(); };
            file.Put(new Field("File", txtPath, "", "", 50, 0, browse));
            info = file.Put(new Notice("", Tone.Info));

            Card way = Step("What do you want to do?", null);
            radFrom = new Tile("From Rhino", "Load or update this model", DrawFrom) { Checked = !showSend };
            radTo = new Tile("To Rhino", "Send what you changed here", DrawTo) { Checked = showSend };
            way.Put(new Columns(2, radFrom, radTo));
            pending = way.Put(new Notice("", Tone.Warn));
            chkAnyway = way.Put(new Tick("Load from Rhino anyway", "Where both sides changed the same object, Rhino's version is used."));

            update = Step("This model already holds the file. What should be updated?", null);
            radOnlyChanges = new Tile("Only what changed", "Your AxisVM work stays", DrawChanges) { Checked = true };
            radRebuild = new Tile("Everything", "Deletes and builds all again", DrawAll);
            update.Put(new Columns(2, radOnlyChanges, radRebuild));
            chkRemesh = update.Put(new Tick("Mesh the rebuilt surfaces again", "Can take long in a large model."));

            send = Step("Sections and materials for Rhino", "Lists every AxisVM material and section in Rhino, under AxLibrary. Once per computer is enough.");
            btnCatalog = new KitButton("Export the lists", Look.Quiet) { Enabled = this.host.ExportCatalog != null };
            btnCatalog.Click += delegate { ExportCatalog(); };
            send.Put(new ButtonRow(btnCatalog));
            catalogInfo = send.Put(Words.Note(CatalogStatus()));

            more = Main.Put(new More("more options"));
            Card options = more.Inner.Put(new Card(null, null));
            cboLength = new Picker(); cboLength.Items.AddRange(AxUnits.LengthUnitNames); cboLength.SelectedIndex = 0;
            cboForce = new Picker(); cboForce.Items.AddRange(AxUnits.ForceUnitNames); cboForce.SelectedIndex = 0;
            options.Put(new Field("Rhino length", cboLength, "", "The unit of the Rhino model"));
            options.Put(new Field("Load values", cboForce, "", "", 150, 0));
            txtTolerance = new TextBox { Text = "1.0" };
            tolerance = options.Put(new Field("Same node within", txtTolerance, "mm", "Ends this close become one node"));
            chkAutoIntersect = options.Put(new Tick("Connect crossing lines", "Also points that lie on a line. Springs, links and arcs are not split.") { Checked = true });
            chkDryRun = options.Put(new Tick("Only check, change nothing", "Reports what would be built and every attribute problem."));

            picture = Side.Put(new Card("In the file", null));
            picture.Padding = new Padding(Kit.S(8), Kit.S(12), Kit.S(8), Kit.S(8));
            view = picture.Put(new View3D(460));

            btnOk = Ok; Ok.Click += delegate { Finish(); };
            txtPath.Leave += delegate { if (FilePath != readPath) ReadFile(); };
            foreach (RadioButton r in new RadioButton[] { radFrom, radOnlyChanges }) r.CheckedChanged += delegate { Refresh3D(); };
            foreach (ComboBox c in new ComboBox[] { cboLength, cboForce }) c.SelectedIndexChanged += delegate { Refresh3D(); };
            txtTolerance.Leave += delegate { Refresh3D(); };
            chkAnyway.CheckedChanged += delegate { ShowState(); };
            chkDryRun.CheckedChanged += delegate { ShowState(); };

            txtPath.Text = initialPath ?? "";
            ReadFile();
        }

        // ------------------------------------------------------------------ the file

        private void ReadFile()
        {
            string path = readPath = FilePath;
            rhino = null; status = null; isLink = false; earlierLoad = null;
            if (path.Length == 0) info.Set("Choose the file that AxExport or AxLink wrote in Rhino. To start from AxisVM, name a new file and send.", Tone.Info);
            else if (!File.Exists(path)) info.Set("This file does not exist yet. \"To Rhino\" creates it; AxLink in Rhino can then use it.", Tone.Info);
            else
            {
                try
                {
                    JsonValue root = LinkFile.Read(path);
                    isLink = LinkFile.IsLink(root);
                    if (isLink) status = LinkFile.ReadStatus(root);
                    string note = "";
                    try { rhino = RhinoModel.FromJson(root, new List<string>()); } catch (FormatException ex) { note = ex.Message; }
                    if (rhino == null) info.Set(note, isLink ? Tone.Info : Tone.Bad); else Describe();
                }
                catch (Exception ex) { info.Set("This file could not be read. " + ex.Message, Tone.Bad); }
                if (host.FindLinked != null) try { earlierLoad = host.FindLinked(path); } catch { }
            }
            Refresh3D();
        }

        private void Describe()
        {
            reading = true;
            int li = AxUnits.LengthIndexFromRhinoName(rhino.UnitSystem);
            cboLength.SelectedIndex = li;
            // Never merge tighter than 0.1 mm or looser than 10 mm without being asked.
            txtTolerance.Text = Math.Max(0.1, Math.Min(10.0, rhino.Tolerance * AxUnits.LengthUnitFactors[li] * 1000.0)).ToString("0.###", CultureInfo.InvariantCulture);
            reading = false;

            string text = Kit.Count(rhino.Lines.Count, "curve", "curves") + ", " + Kit.Count(rhino.Domains.Count, "surface", "surfaces") + ", " + Kit.Count(rhino.Points.Count, "point", "points");
            if (rhino.Library.LoadCases.Count > 0) text += ", " + Kit.Count(rhino.Library.LoadCases.Count, "load case", "load cases");
            text += ".";
            if (status != null && status.RhinoSent.Length > 0) text += " Sent from Rhino " + LinkFile.Local(status.RhinoSent) + (status.RhinoNewer ? ", not loaded here yet." : ", already loaded here.");
            Tone tone = Tone.Info;
            if (rhino.ExportWarnings.Count > 0) { text += "\n" + Kit.Count(rhino.ExportWarnings.Count, "warning", "warnings") + " from Rhino; the report lists them."; tone = Tone.Warn; }
            if (!AxUnits.IsSupportedRhinoUnit(rhino.UnitSystem))
            {
                text += "\nThe Rhino unit is " + (rhino.UnitSystem.Length > 0 ? rhino.UnitSystem : "not recorded") + ". Set the length unit under more options.";
                tone = Tone.Warn; more.Open = true;
            }
            info.Set(text, tone);
        }

        // ------------------------------------------------------------------ what will happen

        private LinkDiffPlan plan;

        private void Refresh3D()
        {
            if (reading || view == null) return;
            plan = null;
            if (rhino != null && radFrom.Checked && OnlyChanges && host.Plan != null)
            {
                Cursor old = Cursor; Cursor = Cursors.WaitCursor;
                try { plan = host.Plan(FilePath, Units, ToleranceM); } catch { } finally { Cursor = old; }
            }
            view.Show(rhino == null ? new Scene3() : RhinoScene.Of(rhino, Units.LengthToM, plan), false);
            ShowState();
        }

        private void ShowState()
        {
            bool from = radFrom.Checked, waits = from && ReplacePrevious && status != null && status.AxisVmPending;
            Stack.Show(update, from && ReplacePrevious); Stack.Show(send, !from); Stack.Show(more, from);
            Stack.Show(chkAnyway, waits);
            bool behind = !from && status != null && status.RhinoNewer && status.AxisVmBasedOnRhino.Length > 0;
            Stack.Show(pending, waits || behind);
            if (waits) pending.Set("You sent " + Kit.Count(status.AxisVmChanges, "change", "changes") + " that Rhino has not loaded yet. To keep them all, load them in Rhino first: AxLink, Load from AxisVM.", Tone.Warn);
            else if (behind) pending.Set("Rhino has sent a newer model that is not loaded here. Rhino will put your changes on top of it.", Tone.Info);

            int total = rhino == null ? 0 : rhino.Points.Count + rhino.Lines.Count + rhino.Domains.Count;
            bool partial = plan != null && !plan.Everything, nothing = partial && plan.Build.Count + plan.Deleted == 0;
            Chip = rhino == null ? "" : Kit.Count(total, "object", "objects");
            if (!from)
            {
                Ok.Text = "Send to Rhino"; Ok.Enabled = FilePath.Length > 0;
                Outcome = "Writes your changes into the file. Then in Rhino: AxLink, Load from AxisVM.";
                return;
            }
            Ok.Enabled = rhino != null && (!waits || chkAnyway.Checked || DryRun);
            Ok.Text = DryRun ? "Check the file" : !ReplacePrevious ? "Load " + Kit.Count(total, "object", "objects") : partial && !nothing ? "Update " + Kit.Count(plan.Build.Count + plan.Deleted, "object", "objects") : "Update";
            Outcome = rhino == null ? "Choose a file from Rhino first."
                : DryRun ? "Reports only. The model is not changed."
                : !ReplacePrevious ? "Builds the file in this model. One Ctrl+Z undoes it."
                : nothing ? "No object changed in Rhino since the last load."
                : partial ? plan.Changed + " changed, " + plan.Added + " new, " + plan.Deleted + " deleted. " + plan.Unchanged + " stay as they are."
                : plan != null ? "Everything is built again: " + plan.Reason + "."
                : "Deletes " + earlierLoad + " and builds them again. One Ctrl+Z undoes it.";
        }

        private void Finish()
        {
            if (FilePath != readPath) { ReadFile(); return; } // Enter in the file field: show it first
            double mm;
            if (radFrom.Checked && (!Kit.TryNumber(txtTolerance.Text, out mm) || mm <= 0)) { more.Open = true; tolerance.Error = "Enter a distance above 0."; txtTolerance.Focus(); return; }
            DialogResult = DialogResult.OK;
        }

        // ------------------------------------------------------------------ actions

        private void Browse()
        {
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                // A save dialog, so a new link file can be named here too ("To Rhino" creates it).
                dlg.Title = "Choose the file shared with Rhino";
                dlg.Filter = "Files from Rhino (*.json)|*.json|All files (*.*)|*.*";
                dlg.OverwritePrompt = false;
                try
                {
                    string dir = Path.GetDirectoryName(FilePath);
                    if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) dlg.InitialDirectory = dir;
                    if (FilePath.Length > 0) dlg.FileName = Path.GetFileName(FilePath);
                }
                catch (ArgumentException) { }
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                txtPath.Text = dlg.FileName;
                ReadFile();
            }
        }

        private static string CatalogStatus()
        {
            string file = Path.Combine(CatalogExport.DefaultFolder(), CatalogExport.SectionsFile);
            return File.Exists(file) ? "Last exported " + File.GetLastWriteTime(file).ToString("yyyy-MM-dd HH:mm") + "." : "Not exported yet.";
        }

        private void ExportCatalog()
        {
            Cursor old = Cursor; Cursor = Cursors.WaitCursor;
            try { catalogInfo.Text = host.ExportCatalog() + " In Rhino: AxLibrary, From AxisVM catalog."; }
            catch (Exception ex) { catalogInfo.Text = "The lists could not be written. " + ex.Message; }
            finally { Cursor = old; }
        }

        // ------------------------------------------------------------------ pictures

        private static void DrawFrom(Graphics g, RectangleF r) { Transfer(g, r, true); }
        private static void DrawTo(Graphics g, RectangleF r) { Transfer(g, r, false); }

        /// <summary>A Rhino surface at the left, an analysis frame at the right, an arrow between them.</summary>
        private static void Transfer(Graphics g, RectangleF r, bool right)
        {
            float u = Math.Min(r.Width / 120f, r.Height / 44f), x = r.X + (r.Width - 120 * u) / 2, y = r.Y + (r.Height - 44 * u) / 2;
            using (Pen rhino = new Pen(Kit.Ink2, 1.6f * u)) using (Pen axis = new Pen(Kit.Action, 2.4f * u)) using (Pen go = new Pen(Color.FromArgb(0xC0, 0x27, 0x1B), 2f * u)) using (Brush fill = new SolidBrush(Kit.Soft))
            {
                PointF[] s = { new PointF(x + 2 * u, y + 34 * u), new PointF(x + 12 * u, y + 10 * u), new PointF(x + 42 * u, y + 10 * u), new PointF(x + 32 * u, y + 34 * u) };
                g.FillPolygon(fill, s); g.DrawPolygon(rhino, s);
                g.DrawLines(axis, new[] { new PointF(x + 84 * u, y + 38 * u), new PointF(x + 84 * u, y + 10 * u), new PointF(x + 116 * u, y + 10 * u), new PointF(x + 116 * u, y + 38 * u) });
                go.CustomEndCap = new System.Drawing.Drawing2D.AdjustableArrowCap(3.2f, 3.6f);
                float a = x + 50 * u, b = x + 74 * u, m = y + 23 * u;
                if (right) g.DrawLine(go, a, m, b, m); else g.DrawLine(go, b, m, a, m);
            }
        }

        private static void DrawChanges(Graphics g, RectangleF r) { Boxes(g, r, false); }
        private static void DrawAll(Graphics g, RectangleF r) { Boxes(g, r, true); }

        private static void Boxes(Graphics g, RectangleF r, bool all)
        {
            float u = Math.Min(r.Width / 100f, r.Height / 40f), x = r.X + (r.Width - 92 * u) / 2, y = r.Y + (r.Height - 34 * u) / 2;
            using (Brush on = new SolidBrush(Color.FromArgb(0xD9, 0x6A, 0x0B))) using (Brush off = new SolidBrush(Color.FromArgb(0xC9, 0xD2, 0xDD)))
                for (int i = 0; i < 8; i++) g.FillRectangle(all || i == 2 ? on : off, x + i % 4 * 24 * u, y + i / 4 * 19 * u, 20 * u, 15 * u);
        }
    }
}
