using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using AxisVM_plugin.Core;
using AxisVM_plugin.Functions;
using Nextra.Report;
using Nextra.Ui;

namespace AxisVM_plugin.UI
{
    /// <summary>Which screws or nails, at which spacing at the edges and inside the sheet, for which limit state; the stiffness per metre stands beside it.</summary>
    internal sealed class PanelFastenerForm : KitForm
    {
        private const string Rectangle = "Rectangle";
        private readonly List<Joist> joists; private readonly List<TimberMaterial> materials; private readonly double thickness; private readonly string sheetMaterial; private bool filling = true;
        private readonly Picker sheetKind = new Picker(), service = new Picker(), section = new Picker(), wood = new Picker(), direction = new Picker(), side = new Picker();
        private readonly TextBox rho1 = new TextBox(), rho2 = new TextBox { Text = "420" }, width = new TextBox { Text = "45" }, depth = new TextBox { Text = "220" }, spacing = new TextBox { Text = "600" }, sheetWidth = new TextBox();
        private readonly Tick make, rim; private readonly Field sectionField, woodField, widthField, depthField, spacingField, directionField, sideField, rho2Field; private readonly Sketch drawing; private readonly DataGridView grid; private readonly Notice notice; private readonly FastenerChoice nails;

        public PanelFastenerForm(int sheets, int members, string sheetMaterial, double thickness, List<Joist> joists, List<TimberMaterial> materials, List<Fastener> fasteners)
            : base(ModelScene.Icon("PanelFastener"), "Panel fasteners", "Gives the connection between sheets and joists or studs the slip of its screws or nails, at the edges and inside each sheet.", 400, 480)
        {
            this.joists = joists; this.materials = materials; this.thickness = thickness; this.sheetMaterial = sheetMaterial; TimberMaterial known = TimberMaterials.Find(materials, sheetMaterial);
            Card a = Step("Sheets", Kit.Count(sheets, "domain", "domains") + " selected, " + sheetMaterial + ", " + thickness.ToString("0.#") + " mm.");
            sheetKind.Items.AddRange(Creep.Kinds); sheetKind.SelectedIndex = Creep.KindOf(sheetMaterial); a.Put(new Field("Kind", sheetKind, null, null, 130, 220)); rho1.Text = (known != null ? known.Rho : sheetKind.SelectedIndex == 0 ? 420 : 600).ToString("0"); a.Put(new Field("Mean density", rho1, "kg/m³", null, 130, 110)); a.Put(new Field("Sheet width", sheetWidth, "mm", "Cuts a domain at the real joints between its sheets, along the studs. Empty: each domain is one sheet.", 130, 110));

            Card b = Step("Joists or studs", members > 0 ? Kit.Count(members, "member is", "members are") + " selected with the sheets." : "No member is selected.");
            make = b.Put(new Tick("Make them", "Ribs at their real distance under or over the sheet, connected to it.") { Checked = members == 0 });
            section.Items.Add(Rectangle); foreach (Joist j in joists) section.Items.Add(j.Name); section.SelectedIndex = 0; sectionField = b.Put(new Field("Section", section, null, null, 130, 220));
            widthField = b.Put(new Field("Width", width, "mm", null, 130, 110)); depthField = b.Put(new Field("Depth", depth, "mm", null, 130, 110)); foreach (TimberMaterial m in materials.Where(m => !m.Board)) wood.Items.Add(m); wood.SelectedItem = TimberMaterials.Find(materials, "C24"); woodField = b.Put(new Field("Material", wood, null, null, 130, 220));
            rho2Field = b.Put(new Field("Mean density", rho2, "kg/m³", "Of the flange for an I-joist.", 130, 110)); spacingField = b.Put(new Field("Spacing", spacing, "mm", null, 130, 110));
            direction.Items.AddRange(new object[] { "Along the shorter side", "Along the longer side" }); direction.SelectedIndex = 0; directionField = b.Put(new Field("Direction", direction, null, null, 130, 220));
            side.Items.AddRange(new object[] { "Below (against local z)", "Above (along local z)" }); side.SelectedIndex = 0; sideField = b.Put(new Field("Side", side, null, null, 130, 220));
            rim = b.Put(new Tick("Members along all edges", "Plates of a wall, rim of a floor. The joists between them get hinged ends.") { Checked = true }); service.Items.AddRange(new object[] { "1", "2" }); service.SelectedIndex = 0; b.Put(new Field("Service class", service, null, null, 130, 110));

            nails = new FastenerChoice(Step("Screws or nails", null), fasteners, "AxisVM itself divides the stiffness of timber members by 1 + kdef. \"With creep\" fits that; \"at once\" is stiffer than the members around it."); nails.Changed += delegate { if (!filling) Changed(); };

            Card d = Side.Put(new Card("What AxisVM gets", null)); drawing = d.Put(new Sketch(440, 250, Draw)); grid = d.Put(KitGrid.Style(new DataGridView { ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false, Height = Kit.S(155), Width = Kit.S(440), ScrollBars = ScrollBars.None }));
            foreach (string h in new[] { "Slip stiffness", "Value", "Unit" }) grid.Columns.Add(h, h); grid.Columns[0].Width = Kit.S(250); grid.Columns[1].Width = Kit.S(80); grid.Columns[2].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill; notice = d.Put(new Notice("", Tone.Info));
            d.Put(Words.Note("Edges and sheet joints: an edge hinge on every sheet. Inside a sheet: a line-to-line link with the slip in the joint, so the sheet itself stays whole. The slip acts in both directions in the plane of the sheet; out of it the connection is rigid."));

            foreach (ComboBox p in new ComboBox[] { sheetKind, service, section, wood, direction, side }) p.SelectedIndexChanged += delegate { if (!filling) Changed(); };
            foreach (TextBox t in new[] { rho1, rho2, width, depth, spacing, sheetWidth }) t.TextChanged += delegate { if (!filling) Changed(); }; foreach (Tick t in new[] { make, rim }) t.CheckedChanged += delegate { if (!filling) Changed(); };
            wood.SelectedIndexChanged += delegate { TimberMaterial m = wood.SelectedItem as TimberMaterial; if (m != null && !double.IsNaN(m.Rho)) rho2.Text = m.Rho.ToString("0"); };
            section.SelectedIndexChanged += delegate { Joist j = Chosen; if (j != null) rho2.Text = (double.IsNaN(j.RhoF) ? 510 : j.RhoF).ToString("0"); };
            this.sheets = sheets; this.members = members; KitButton paper = new KitButton("Report...", Look.Quiet); paper.Click += delegate { if (!Ok.Enabled) return; using (ReportForm w = new ReportForm(ModelScene.Icon("PanelFastener"), ReportForm.NameFor(ModelPath, "panel-fasteners"), null, Paper)) w.ShowDialog(this); }; AddFooterButton(paper);
            make.Enabled = members > 0; Ok.Text = "Connect"; Ok.Click += delegate { if (Ok.Enabled) DialogResult = DialogResult.OK; }; filling = false; Changed();
        }

        /// <summary>File of the model, for the report.</summary>
        public string ModelPath = ""; private readonly int sheets, members;
        internal ReportPaper Paper(bool every)
        {
            SlipBasis b = nails.Basis; b.Sheet = sheetMaterial; b.Wood = Row == null ? "" : Row.Joist != null ? "flange of " + Row.Joist.Name : Row.Material.Name; return PanelFastenerReport.Build(b, Row, sheets, members, SheetWidth, ModelPath, Picture(Row == null ? 600 : Row.Spacing, b.AtEdges, b.Inside, SheetWidth), nails.Warnings);
        }
        public JoistRow Row { get; private set; }
        /// <summary>kN/m per metre.</summary>
        public double AtEdges { get; private set; }
        public double Inside { get; private set; }
        /// <summary>mm; 0: leave the domains as they are.</summary>
        public double SheetWidth { get; private set; }
        private Joist Chosen { get { return section.SelectedIndex > 0 ? joists[section.SelectedIndex - 1] : null; } }

        private static double Number(TextBox t, string what) { return FastenerChoice.Number(t, what); }

        private void Changed()
        {
            bool rectangle = Chosen == null, on = make.Checked; foreach (Field f in new[] { sectionField, spacingField, directionField, sideField }) Stack.Show(f, on); foreach (Field f in new[] { widthField, depthField, woodField }) Stack.Show(f, on && rectangle); Stack.Show(rim, on);
            grid.Rows.Clear(); string wrong = "";
            try
            {
                SheetWidth = sheetWidth.Text.Trim().Length == 0 ? 0 : Number(sheetWidth, "The sheet width"); if (SheetWidth > 0 && SheetWidth < 200) throw new ArgumentException("The sheet width must be at least 200 mm.");
                nails.Read(Number(rho1, "The density of the sheet"), Number(rho2, "The density of the joists"), sheetKind.SelectedIndex, service.SelectedIndex + 1, thickness); AtEdges = Slip.PerMetre(nails.K, nails.Rows, nails.AtEdges); Inside = Slip.PerMetre(nails.K, nails.Rows, nails.Inside); nails.Show(grid);
                grid.Rows.Add("Edges and sheet joints", AtEdges.ToString("0"), "kN/m per m"); grid.Rows.Add("Inside the sheet", Inside.ToString("0"), "kN/m per m"); grid.ClearSelection();
                Row = !on ? null : new JoistRow { Joist = Chosen, Width = rectangle ? Number(width, "The width") : 0, Depth = rectangle ? Number(depth, "The depth") : 0, Material = wood.SelectedItem as TimberMaterial, Spacing = Number(spacing, "The spacing of the joists"), AlongShorter = direction.SelectedIndex == 0, OtherSide = side.SelectedIndex == 1, Rim = rim.Checked, ServiceClass = service.SelectedIndex + 1 };
                if (on && rectangle && Row.Material == null) throw new ArgumentException("Choose the material of the joists.");
            }
            catch (ArgumentException ex) { wrong = ex.Message; }
            Stack.Show(notice, nails.Warnings.Count > 0 && wrong.Length == 0); if (nails.Warnings.Count > 0) notice.Set(string.Join(" ", nails.Warnings), Tone.Warn); Ok.Enabled = wrong.Length == 0; Outcome = wrong.Length > 0 ? wrong : "Edges " + AtEdges.ToString("0") + ", inside " + Inside.ToString("0") + " kN/m per m."; drawing.Invalidate();
        }

        private void Draw(Graphics g, RectangleF r)
        {
            double s = 600, v; if (make.Checked && Kit.TryNumber(spacing.Text, out v)) s = v; Sheet(g, r, s, nails.AtEdges, nails.Inside, SheetWidth);
        }
        internal static Bitmap Picture(double studs, double edge, double inside, double sheetWidth) { return Picture(440, 250, (g, r) => Sheet(g, r, studs, edge, inside, sheetWidth)); }
        /// <summary>A sheet of 2.4 x 1.2 m with its members and fasteners to scale.</summary>
        private static void Sheet(Graphics g, RectangleF r, double studs, double edge, double inside, double sheetWidth)
        {
            float k = Math.Min((r.Width - 40) / 2400f, (r.Height - 46) / 1200f), x0 = (r.Width - 2400 * k) / 2, y0 = 10, w = 2400 * k, h = 1200 * k; double s = studs >= 200 ? studs : 600, a = edge >= 20 ? edge : 150, b = inside >= 20 ? inside : 300; g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Brush sheet = new SolidBrush(Color.FromArgb(0xF3, 0xE3, 0xC8))) using (Brush stud = new SolidBrush(Color.FromArgb(0xE3, 0xBD, 0x86))) using (Pen line = new Pen(Color.FromArgb(0x7A, 0x55, 0x2A), 1.2f)) using (Brush at = new SolidBrush(Kit.Blue)) using (Brush mid = new SolidBrush(Kit.Orange)) using (Font f = new Font("Segoe UI", 12, GraphicsUnit.Pixel)) using (Brush ink = new SolidBrush(Kit.Ink))
            {
                g.FillRectangle(sheet, x0, y0, w, h); float t = 60 * k; List<float> xs = new List<float> { 0 }; for (double x = s; x < 2380; x += s) xs.Add((float)x); foreach (float x in xs.Skip(1)) g.FillRectangle(stud, x0 + x * k - t / 2, y0, t, h);
                g.FillRectangle(stud, x0, y0, t, h); g.FillRectangle(stud, x0 + w - t, y0, t, h); g.FillRectangle(stud, x0, y0, w, t); g.FillRectangle(stud, x0, y0 + h - t, w, t); g.DrawRectangle(line, x0, y0, w, h); float dot = 2.2f;
                Action<Brush, float, float> put = (c, x, y) => g.FillEllipse(c, x - dot, y - dot, 2 * dot, 2 * dot); int nx = (int)Math.Ceiling(2400 / a), ny = (int)Math.Ceiling(1200 / a), ni = (int)Math.Ceiling(1200 / b);
                for (int i = 0; i <= nx; i++) { float x = x0 + t / 2 + (w - t) * i / nx; put(at, x, y0 + t / 2); put(at, x, y0 + h - t / 2); } for (int i = 0; i <= ny; i++) { float y = y0 + t / 2 + (h - t) * i / ny; put(at, x0 + t / 2, y); put(at, x0 + w - t / 2, y); }
                foreach (float x in xs.Skip(1)) for (int i = 1; i < ni; i++) put(mid, x0 + x * k, y0 + h * i / ni);
                if (sheetWidth >= 200) for (double x = sheetWidth; x < 2380; x += sheetWidth)
                {
                    float c = x0 + (float)x * k; g.FillRectangle(stud, c - t / 2, y0, t, h); g.DrawLine(line, c, y0, c, y0 + h); for (int i = 0; i <= ny; i++) { float y = y0 + t / 2 + (h - t) * i / ny; put(at, c - t / 4, y); put(at, c + t / 4, y); }
                }
                float ly = y0 + h + 14; put(at, x0 + 6, ly + 8); g.DrawString("edges, " + a.ToString("0") + " mm", f, ink, x0 + 14, ly); put(mid, x0 + 146, ly + 8); g.DrawString("inside, " + b.ToString("0") + " mm", f, ink, x0 + 154, ly);
            }
        }
    }
}
