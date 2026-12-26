using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using AxisVM_plugin.Core;
using Nextra.Report;
using Nextra.Ui;

namespace AxisVM_plugin.UI
{
    /// <summary>Choose an I-joist (family, flange, depth) or type an own one; the values AxisVM gets stand beside it.</summary>
    internal sealed class JoistSectionForm : KitForm
    {
        private const string Own = "New own joist", Saved = "My joists";
        private List<Joist> table; private readonly int lines; private readonly bool choosing; private bool filling, named;
        private readonly Picker family = new Picker(), flange = new Picker(), depth = new Picker(), service = new Picker();
        private readonly Tick assign, ribs; private readonly Sketch drawing; private readonly DataGridView grid; private readonly Field familyField, flangeField, depthField, nameField; private readonly Notice notice; private readonly Card own;
        private readonly TextBox name = new TextBox { Text = "Own joist" }; private readonly Dictionary<string, TextBox> box = new Dictionary<string, TextBox>();

        /// <summary>key, label, unit. The first four are the sizes; the last five are optional and win over what the materials give.</summary>
        private static readonly string[][] Inputs =
        {
            new[] { "b", "Flange width", "mm" }, new[] { "hf", "Flange thickness", "mm" }, new[] { "h", "Depth", "mm" }, new[] { "bw", "Web thickness", "mm" },
            new[] { "EI", "EI, strong axis", "kNm²" }, new[] { "GA", "GA, strong axis", "kN" }, new[] { "EA", "EA", "kN" }, new[] { "EIz", "EI, weak axis", "kNm²" }, new[] { "m", "Mass", "kg/m" }
        };
        private const int Sizes = 4;
        private readonly List<TimberMaterial> materials; private readonly Picker flangeOf = new Picker(), webOf = new Picker(); private readonly Card declared;

        /// <param name="section">null: make a section; else: only choose the joist that this section of the model stands for</param>
        public JoistSectionForm(List<Joist> table, string problem, int lines, List<TimberMaterial> materials, string section = null)
            : base(ModelScene.Icon("JoistSection"), section == null ? "I-joist section" : "Which joist is it?", section == null ? "Makes a section with the real EA, EI, GA and torsion of an I-joist such as FJI. Flange and web have different stiffness, so these are set one by one." : "Section " + section + " in the model. Choose its joist, or build your own with one material for the flanges and one for the web. The model stays as it is.", 400, 480)
        {
            this.table = table; this.lines = lines; choosing = section != null; this.materials = materials;
            Card a = Step("Joist", null);
            familyField = a.Put(new Field("Make", family, null, null, 110, 230)); flangeField = a.Put(new Field("Flange", flange, null, null, 110, 230)); depthField = a.Put(new Field("Depth", depth, null, null, 110, 230));
            KitButton load = new KitButton("Load a table...", Look.Quiet); load.Click += delegate { LoadTable(); }; a.Put(new ButtonRow(load)); notice = a.Put(new Notice("", Tone.Info));
            own = Step("Own joist", "Stiffness and mass follow from the sizes and the two materials. The name tells both, so that I-joist check can read it."); nameField = own.Put(new Field("Name", name, null, null, 150, 200));
            own.Put(new Field("Flanges", flangeOf, null, null, 150, 200)); own.Put(new Field("Web", webOf, null, null, 150, 200));
            foreach (TimberMaterial m in materials.Where(m => !m.Board)) flangeOf.Items.Add(m); foreach (TimberMaterial m in materials.Where(m => m.Board).Concat(materials.Where(m => !m.Board))) webOf.Items.Add(m);
            flangeOf.SelectedItem = TimberMaterials.Find(materials, "Kerto-S") ?? TimberMaterials.Find(materials, "C24"); webOf.SelectedItem = materials.FirstOrDefault(m => m.Board);
            own.Put(Words.Note("Plywood or another board: add it to materials.csv in " + (Environment.GetEnvironmentVariable("NEXTRA_TOOLBOX_DATA") == null ? "%APPDATA%\\NextraToolbox\\data." : "the data folder.")));
            flangeOf.SelectedIndexChanged += delegate { if (!filling) Changed(); }; webOf.SelectedIndexChanged += delegate { if (!filling) Changed(); };
            declared = Step("Declared values, if you have them", "From the approval. They win over the calculated ones; leave the others empty.");
            for (int n = 0; n < Inputs.Length; n++) { string[] i = Inputs[n]; TextBox t = new TextBox(); box[i[0]] = t; (n < Sizes ? own : declared).Put(new Field(i[1], t, i[2], null, 150, 110)); t.TextChanged += delegate { if (!filling) Changed(); }; }
            name.TextChanged += delegate { if (filling) return; named = name.Text.Trim().Length > 0; Changed(); };
            Card b = Step("Members", null); assign = b.Put(new Tick("Give it to the " + Kit.Count(lines, "selected line", "selected lines"), null) { Checked = lines > 0, Enabled = lines > 0 });
            ribs = b.Put(new Tick("With shear deformation", "Beams become ribs: AxisVM counts shear only in ribs. An I-joist needs it.") { Checked = true });
            b.Put(new Field("Service class", service, null, "Sets the creep factor kdef: 0.6 or 0.8.", 110, 100)); service.Items.AddRange(new object[] { "1", "2" }); service.SelectedIndex = 0;

            Stack.Show(b, !choosing); if (choosing) assign.Checked = false;
            Card c = Side.Put(new Card(choosing ? "The joist" : "What AxisVM gets", null)); drawing = c.Put(new Sketch(440, 230, Draw));
            grid = c.Put(KitGrid.Style(new DataGridView { ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false, Height = Kit.S(215), Width = Kit.S(440), ScrollBars = ScrollBars.None }));
            foreach (string h in new[] { "Stiffness", "Value", "Unit", "From" }) grid.Columns.Add(h, h); grid.Columns[0].Width = Kit.S(155); grid.Columns[1].Width = Kit.S(75); grid.Columns[2].Width = Kit.S(55); grid.Columns[3].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            if (!choosing) c.Put(Words.Note("Section: a rectangle with this stiffness. AxisVM's own timber design fits it in bending and shear only; use the tool I-joist check for the joist."));

            family.SelectedIndexChanged += delegate { if (!filling) { FillFlanges(); Changed(); } }; flange.SelectedIndexChanged += delegate { if (!filling) { FillDepths(); Changed(); } }; depth.SelectedIndexChanged += delegate { if (!filling) Changed(); };
            assign.CheckedChanged += delegate { ribs.Enabled = service.Enabled = assign.Checked; Changed(); }; ribs.Enabled = service.Enabled = assign.Checked;
            Ok.Click += delegate { if (Joist != null) DialogResult = DialogResult.OK; };
            KitButton paper = new KitButton("Report...", Look.Quiet); paper.Click += delegate { if (Joist == null) return; using (ReportForm w = new ReportForm(ModelScene.Icon("JoistSection"), ReportForm.NameFor(ModelPath, "i-joist-section"), null, Paper)) w.ShowDialog(this); }; AddFooterButton(paper);
            Fill(problem);
        }

        /// <summary>File of the model, for the report.</summary>
        public string ModelPath = "";
        internal ReportPaper Paper(bool every) { return JoistSectionReport.Build(Joist, ServiceClass, ModelPath, Picture(Joist), null); }
        public Joist Joist { get; private set; }
        public bool Assign { get { return assign.Checked; } }
        public bool Ribs { get { return ribs.Checked; } }
        public int ServiceClass { get { return service.SelectedIndex + 1; } }

        private void Fill(string problem)
        {
            filling = true; family.Items.Clear(); foreach (string f in table.Select(j => j.Family).Distinct()) family.Items.Add(f == JoistTables.OwnFamily ? Saved : f); family.Items.Add(Own); family.SelectedIndex = 0; filling = false;
            string say = problem.Length > 0 ? "The joist table could not be read: " + problem : table.Count == 0 ? "There is no joist table on this PC. Load one, or build your own joist from sizes and materials." : "";
            Stack.Show(notice, say.Length > 0); if (say.Length > 0) notice.Set(say, problem.Length > 0 ? Tone.Bad : Tone.Info);
            FillFlanges(); Changed();
        }
        private bool IsOwn { get { return (string)family.SelectedItem == Own; } }
        private List<Joist> OfFamily { get { return table.Where(j => j.Family == ((string)family.SelectedItem == Saved ? JoistTables.OwnFamily : (string)family.SelectedItem)).ToList(); } }
        private static string FlangeOf(Joist j) { return j.Bf.ToString("0.#") + " x " + j.Hf.ToString("0.#") + " mm"; }

        private static string DepthOf(Joist j) { return j.H.ToString("0.#") + " mm" + (j.Family == JoistTables.OwnFamily ? ", " + j.Name : ""); }

        private void FillFlanges()
        {
            filling = true; string was = flange.SelectedItem as string; flange.Items.Clear(); foreach (string f in OfFamily.OrderBy(j => j.Bf).ThenBy(j => j.Hf).Select(FlangeOf).Distinct()) flange.Items.Add(f);
            int at = was == null ? -1 : flange.Items.IndexOf(was); if (at < 0) at = flange.Items.IndexOf("58 x 39 mm"); if (flange.Items.Count > 0) flange.SelectedIndex = Math.Max(0, at); filling = false;
            foreach (Field f in new[] { flangeField, depthField }) Stack.Show(f, !IsOwn); Stack.Show(own, IsOwn); Stack.Show(declared, IsOwn); FillDepths();
        }
        private void FillDepths()
        {
            filling = true; string was = depth.SelectedItem as string; depth.Items.Clear(); foreach (Joist j in OfFamily.Where(j => FlangeOf(j) == (string)flange.SelectedItem).OrderBy(j => j.H)) depth.Items.Add(DepthOf(j));
            int at = was == null ? -1 : depth.Items.IndexOf(was); if (at < 0) at = depth.Items.IndexOf("300 mm"); if (depth.Items.Count > 0) depth.SelectedIndex = Math.Max(0, at); filling = false;
        }

        /// <summary>Fills in an own joist (for pictures and films).</summary>
        public void BuildOwn(string title, double b, double hf, double h, double bw, string flangeMaterial, string webMaterial)
        {
            family.SelectedItem = Own; filling = true; if (title != null) { name.Text = title; named = true; } double[] size = { b, hf, h, bw }; for (int i = 0; i < Sizes; i++) box[Inputs[i][0]].Text = size[i].ToString("0.#");
            flangeOf.SelectedItem = TimberMaterials.Find(materials, flangeMaterial); webOf.SelectedItem = TimberMaterials.Find(materials, webMaterial); filling = false; Changed();
        }

        /// <summary>True for a joist from "New own joist".</summary>
        public bool Built { get { return IsOwn; } }
        /// <summary>Starts with the joist that was found, or with the sizes of the section.</summary>
        public void Start(JoistMatch m)
        {
            if (m.Joist != null && JoistTables.Find(table, m.Joist.Name) != null) { Choose(m.Joist.Name); return; } double b, hf, h, bw; string f, w; bool form = JoistNames.Read(m.Section, out b, out hf, out h, out bw, out f, out w); if (!form) { b = m.Width; h = m.Depth; } TimberMaterial flangeNow = TimberMaterials.Find(materials, f), webNow = TimberMaterials.Find(materials, w);
            BuildOwn(null, b, double.IsNaN(hf) ? 39 : hf, h, double.IsNaN(bw) ? 10 : bw, flangeNow == null ? ((TimberMaterial)flangeOf.SelectedItem ?? new TimberMaterial()).Name : flangeNow.Name, webNow == null ? ((TimberMaterial)webOf.SelectedItem ?? new TimberMaterial()).Name : webNow.Name);
        }

        /// <summary>Chooses a joist of the table by name (for pictures and films).</summary>
        public void Choose(string joist)
        {
            Joist j = JoistTables.Find(table, joist); if (j == null) return; family.SelectedItem = j.Family == JoistTables.OwnFamily ? Saved : j.Family; flange.SelectedItem = FlangeOf(j); depth.SelectedItem = DepthOf(j);
        }

        private Joist Read(out string wrong)
        {
            wrong = "";
            if (!IsOwn) return OfFamily.FirstOrDefault(j => FlangeOf(j) == (string)flange.SelectedItem && DepthOf(j) == (string)depth.SelectedItem);
            Dictionary<string, double> v = new Dictionary<string, double>();
            for (int i = 0; i < Inputs.Length; i++)
            {
                double x; string t = box[Inputs[i][0]].Text.Trim(); if (t.Length == 0 && i >= Sizes) { v[Inputs[i][0]] = double.NaN; continue; }
                if (!Kit.TryNumber(t, out x) || x <= 0) { wrong = t.Length == 0 ? Inputs[i][1] + " is still empty." : Inputs[i][1] + " is not a number above 0."; return null; } v[Inputs[i][0]] = x;
            }
            TimberMaterial f0 = flangeOf.SelectedItem as TimberMaterial, w0 = webOf.SelectedItem as TimberMaterial; if (!named && f0 != null && w0 != null) { bool was = filling; filling = true; name.Text = JoistNames.Own(v["b"], v["hf"], v["h"], v["bw"], f0.Name, w0.Name); filling = was; }
            if (name.Text.Trim().Length == 0) { wrong = "Give it a name."; return null; } if (v["h"] <= 2 * v["hf"]) { wrong = "The depth must be more than two flanges."; return null; }
            TimberMaterial f = flangeOf.SelectedItem as TimberMaterial, w = webOf.SelectedItem as TimberMaterial; if (f == null) { wrong = "Choose the material of the flanges."; return null; }
            if (w == null) { wrong = "Choose the material of the web."; return null; }
            Joist made = TimberMaterials.Joist(name.Text.Trim(), v["b"], v["hf"], v["h"], v["bw"], f, w); made.EI = v["EI"]; made.GA = v["GA"]; made.Weight = v["m"]; made.EAFlange = v["EA"] / 2; made.EIzFlange = v["EIz"] / 2;
            if (f.Unverified || w.Unverified) made.Source += "; check the values of " + (f.Unverified ? f.Name : w.Name); return made;
        }

        private void Changed()
        {
            string wrong; Joist = Read(out wrong); grid.Rows.Clear();
            if (Joist != null)
                try
                {
                    JoistSectionValues v = JoistSectionValues.Of(Joist); foreach (JoistValue x in v.Values)
                    {
                        // no thousands separator: "1.011" beside "0.901" would be read as about 1
                        int row = grid.Rows.Add(x.Name, x.Value.ToString(x.Value < 10 ? "0.000" : x.Value < 100 ? "0.0" : "0"), x.Unit, x.Declared ? "declared" : "calculated"); foreach (DataGridViewCell cell in grid.Rows[row].Cells) cell.ToolTipText = x.From;
                    }
                    grid.Rows.Add("Mass", v.Mass.ToString("0.00"), "kg/m", Joist.Weight > 0 ? "declared" : "calculated"); grid.ClearSelection();
                }
                catch (ArgumentException ex) { wrong = ex.Message; Joist = null; }
            Ok.Enabled = Joist != null; Ok.Text = choosing ? "Use this joist" : Assign ? "Give it to " + Kit.Count(lines, "line", "lines") : "Make the section";
            Outcome = Joist == null ? wrong : Joist.Name + (Joist.Source.Length > 0 ? ", " + Joist.Source : "") + "."; drawing.Invalidate();
        }

        private void LoadTable()
        {
            using (OpenFileDialog d = new OpenFileDialog { Title = "Joist table", Filter = "Joist table (*.csv)|*.csv" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    List<Joist> read = JoistTables.Read(d.FileName); if (read.Count == 0) throw new InvalidDataException("It has no joists.");
                    if (File.Exists(JoistTables.File) && table.Count > 0 && Path.GetFullPath(d.FileName) != Path.GetFullPath(JoistTables.File)) File.Copy(JoistTables.File, JoistTables.File + ".old", true);
                    Directory.CreateDirectory(JoistTables.Folder); if (Path.GetFullPath(d.FileName) != Path.GetFullPath(JoistTables.File)) File.Copy(d.FileName, JoistTables.File, true); table = read; Fill("");
                }
                catch (Exception ex) { Stack.Show(notice, true); notice.Set("This table was not taken: " + ex.Message, Tone.Bad); }
            }
        }

        private void Draw(Graphics g, RectangleF r)
        {
            if (Joist != null) Shape(g, r, Joist);
        }
        internal static Bitmap Picture(Joist j) { return Picture(440, 230, (g, r) => Shape(g, r, j)); }
        private static void Shape(Graphics g, RectangleF r, Joist j)
        {
            float k = (float)Math.Min((r.Height - 46) / j.H, 110 / j.Bf), h = (float)j.H * k, w = (float)j.Bf * k, tf = (float)j.Hf * k, tw = Math.Max(3, (float)j.Bw * k), top = (r.Height - h) / 2 - 8;
            float x1 = r.Width * .24f, x2 = r.Width * .74f; g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Brush lvl = new SolidBrush(Color.FromArgb(0xE3, 0xBD, 0x86))) using (Brush osb = new SolidBrush(Color.FromArgb(0xC9, 0x9A, 0x5B))) using (Pen edge = new Pen(Color.FromArgb(0x7A, 0x55, 0x2A), 1.2f)) using (Pen blue = new Pen(Kit.Blue, 2f)) using (HatchBrush hatch = new HatchBrush(HatchStyle.WideUpwardDiagonal, Color.FromArgb(0xC9, 0xD9, 0xF5), Kit.Soft))
            using (Font f = new Font("Segoe UI", 12, GraphicsUnit.Pixel)) using (Brush ink = new SolidBrush(Kit.Ink)) using (Pen dim = new Pen(Kit.Ink2, 1)) using (StringFormat mid = new StringFormat { Alignment = StringAlignment.Center })
            {
                RectangleF web = new RectangleF(x1 - tw / 2, top + tf * .7f, tw, h - 1.4f * tf); g.FillRectangle(osb, web); g.DrawRectangle(edge, web.X, web.Y, web.Width, web.Height);
                foreach (float y in new[] { top, top + h - tf }) { g.FillRectangle(lvl, x1 - w / 2, y, w, tf); g.DrawRectangle(edge, x1 - w / 2, y, w, tf); }
                g.FillRectangle(hatch, x2 - w / 2, top, w, h); g.DrawRectangle(blue, x2 - w / 2, top, w, h);
                using (Pen arrow = new Pen(Kit.Edge, 2) { CustomEndCap = new AdjustableArrowCap(4, 5) }) g.DrawLine(arrow, r.Width * .43f, top + h / 2, r.Width * .56f, top + h / 2);
                float dx = x1 - w / 2 - 14; g.DrawLine(dim, dx, top, dx, top + h); g.DrawLine(dim, dx - 4, top, dx + 4, top); g.DrawLine(dim, dx - 4, top + h, dx + 4, top + h);
                using (StringFormat right = new StringFormat { Alignment = StringAlignment.Far }) g.DrawString(j.H.ToString("0.#"), f, ink, dx - 6, top + h / 2 - 8, right);
                g.DrawString("Flange " + j.Bf.ToString("0.#") + " x " + j.Hf.ToString("0.#") + ", web " + j.Bw.ToString("0.#"), f, ink, x1, top + h + 8, mid); g.DrawString("same EA, EI, GA, torsion, mass", f, ink, x2, top + h + 8, mid);
            }
        }
    }
}
