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
    /// <summary>Sheet, fasteners and hold-downs of a stud wall; beside it the wall as built, how it sways, what makes it sway, and the diagonal that stands for it.</summary>
    internal sealed class WallBraceForm : KitForm
    {
        private const string Typed = "Type a stiffness", None = "Stiff, or not wanted", Made = "From its fasteners";
        private static readonly Color Nails = Kit.Blue, Board = Color.FromArgb(0xC0, 0x84, 0x2B), Foot = Kit.Green;
        private readonly List<WallBraceFunction.Found> walls; private readonly List<TimberMaterial> materials; private readonly List<Fastener> fasteners; private bool filling = true;
        private readonly Picker sheet = new Picker(), sides = new Picker(), service = new Picker(), wood = new Picker(), hold = new Picker(), holdFastener = new Picker(), footIn = new Picker(), shape = new Picker();
        private readonly TextBox thickness = new TextBox { Text = "12" }, g = new TextBox(), sheetWidth = new TextBox { Text = "1200" }, studs = new TextBox { Text = "600" }, width = new TextBox { Text = "45" }, depth = new TextBox { Text = "145" }, holdK = new TextBox { Text = "10" }, holdN = new TextBox { Text = "10" }, rod = new TextBox { Text = "16" }, rodLength = new TextBox { Text = "300" }, press = new TextBox();
        private readonly Tick frame, remove; private readonly Field holdKField, holdFastenerField, holdNField, rodField, rodLengthField, pressField, footField; private readonly FastenerChoice nails; private readonly Sketch drawing, share; private readonly DataGridView grid; private readonly Notice notice;

        public WallBraceForm(List<WallBraceFunction.Found> walls, List<TimberMaterial> materials, List<Fastener> fasteners)
            : base(ModelScene.Icon("WallBrace"), "Stud wall brace", "Turns a sheathed stud wall into diagonals that sway just as much: sheet, screws or nails, and hold-downs count.", 400, 520)
        {
            this.walls = walls; this.materials = materials; this.fasteners = fasteners; WallBraceFunction.Found f = walls[0];
            Card a = Step("Wall", walls.Count == 1 ? "From " + f.Name + ": " + f.B.ToString("0.00") + " m long, " + f.H.ToString("0.00") + " m high." : walls.Count + " walls; the picture shows " + f.Name + ", " + f.B.ToString("0.00") + " x " + f.H.ToString("0.00") + " m.");
            foreach (TimberMaterial m in materials.Where(m => m.Board)) sheet.Items.Add(m); sheet.Items.Add(Typed); sheet.SelectedItem = TimberMaterials.Find(materials, f.Material); if (sheet.SelectedIndex < 0) sheet.SelectedIndex = 0; if (f.T > 0) thickness.Text = f.T.ToString("0.#");
            a.Put(new Field("Sheet", sheet, null, null, 130, 220)); a.Put(new Field("Thickness", thickness, "mm", null, 130, 110)); a.Put(new Field("Shear modulus G", g, "N/mm²", null, 130, 110)); sides.Items.AddRange(new object[] { "One side", "Both sides" }); sides.SelectedIndex = 0; a.Put(new Field("Sheets on", sides, null, null, 130, 220)); a.Put(new Field("Sheet width", sheetWidth, "mm", null, 130, 110));
            foreach (TimberMaterial m in materials.Where(m => !m.Board)) wood.Items.Add(m); wood.SelectedItem = TimberMaterials.Find(materials, "C24"); a.Put(new Field("Studs", wood, null, null, 130, 220)); a.Put(new Field("Stud spacing", studs, "mm", null, 130, 110)); service.Items.AddRange(new object[] { "1", "2" }); service.SelectedIndex = 0; a.Put(new Field("Service class", service, null, null, 130, 110));

            nails = new FastenerChoice(Step("Screws or nails of the sheet", null), fasteners, null); nails.Changed += delegate { if (!filling) Changed(); };

            Card h = Step("Hold-downs", "At the foot of both end studs."); hold.Items.AddRange(new object[] { Made, Typed, None }); hold.SelectedIndex = 0; h.Put(new Field("Stiffness", hold, null, null, 130, 220)); holdKField = h.Put(new Field("In tension", holdK, "kN/mm", "From its approval.", 130, 110));
            foreach (Fastener x in fasteners.Where(x => x.Type != "Dowel")) holdFastener.Items.Add(x); holdFastener.SelectedItem = Fasteners.Find(fasteners, "Nail 4x60 ring"); holdFastenerField = h.Put(new Field("Into the stud", holdFastener, null, null, 130, 220)); holdNField = h.Put(new Field("How many", holdN, null, null, 130, 110));
            rodField = h.Put(new Field("Anchor rod", rod, "mm", "Empty: stiff.", 130, 110)); rodLengthField = h.Put(new Field("Rod length", rodLength, "mm", "The free length that stretches.", 130, 110)); pressField = h.Put(new Field("In compression", press, "kN/mm", "End stud on the rail. Empty: stiff.", 130, 110));
            footIn.Items.AddRange(new object[] { "In the diagonals", "Springs under the end studs" }); footIn.SelectedIndex = 0; footField = h.Put(new Field("Put it", footIn, null, "Springs only where the wall stands on the ground.", 130, 220));

            Card c = Step("In the model", null); shape.Items.AddRange(new object[] { "Two crossing diagonals", "One diagonal", "Two, tension only (nonlinear)" }); shape.SelectedIndex = 0; c.Put(new Field("Diagonals", shape, null, null, 130, 220)); bool domain = f.DomainUid > 0;
            frame = c.Put(new Tick("Make studs and rails", "Studs with hinged ends between a bottom and a top rail.") { Checked = domain }); c.Put(new Field("Width", width, "mm", null, 130, 110)); c.Put(new Field("Depth", depth, "mm", null, 130, 110)); remove = c.Put(new Tick("Take the sheet out of the model", "Otherwise the wall counts twice. Its loads and supports go with it.") { Checked = domain }); Stack.Show(remove, domain);

            Card d = Side.Put(new Card("The wall and its brace", null)); drawing = d.Put(new Sketch(480, 330, Draw)); d.Put(Words.Note("What makes the top move:")); share = d.Put(new Sketch(480, 58, Share)); grid = d.Put(KitGrid.Style(new DataGridView { ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false, Height = Kit.S(220), Width = Kit.S(480), ScrollBars = ScrollBars.None }));
            foreach (string t in new[] { "Stiffness", "Value", "Unit" }) grid.Columns.Add(t, t); grid.Columns[0].Width = Kit.S(270); grid.Columns[1].Width = Kit.S(80); grid.Columns[2].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill; notice = d.Put(new Notice("", Tone.Warn));

            foreach (ComboBox p in new ComboBox[] { sides, service, wood, hold, holdFastener, footIn, shape }) p.SelectedIndexChanged += delegate { if (!filling) Changed(); }; foreach (TextBox t in new[] { thickness, g, sheetWidth, studs, width, depth, holdK, holdN, rod, rodLength, press }) t.TextChanged += delegate { if (!filling) Changed(); }; foreach (Tick t in new[] { frame, remove }) t.CheckedChanged += delegate { if (!filling) Changed(); };
            KitButton paper = new KitButton("Report...", Look.Quiet); paper.Click += delegate { if (Wall == null) return; using (ReportForm q = new ReportForm(ModelScene.Icon("WallBrace"), ReportForm.NameFor(ModelPath, "stud-wall-brace"), walls.Count > 1 ? "wall" : null, Paper)) q.ShowDialog(this); }; AddFooterButton(paper);
            sheet.SelectedIndexChanged += delegate { FillG(); if (!filling) Changed(); }; Ok.Text = walls.Count == 1 ? "Make the brace" : "Make the braces"; Ok.Click += delegate { if (Ok.Enabled) DialogResult = DialogResult.OK; }; FillG(); filling = false; Changed();
        }

        /// <summary>File of the model, for the report.</summary>
        public string ModelPath = ""; private double sheetG; private List<string> warned = new List<string>();
        internal ReportPaper Paper(bool every) { return WallBraceReport.Build(nails.Basis, Wall, sheetG, Choice, walls, ModelPath, warned, every); }
        public StudWall Wall { get; private set; }
        public BraceChoice Choice { get; private set; }
        internal FastenerChoice Fasteners_ { get { return nails; } }
        private void FillG() { TimberMaterial m = sheet.SelectedItem as TimberMaterial; bool was = filling; filling = true; if (m != null) g.Text = m.G.ToString("0"); filling = was; }
        private static double Number(TextBox t, string what) { return FastenerChoice.Number(t, what); }

        private void Changed()
        {
            string way = (string)hold.SelectedItem; foreach (Field x in new[] { holdFastenerField, holdNField, rodField, rodLengthField }) Stack.Show(x, way == Made); Stack.Show(holdKField, way == Typed); Stack.Show(pressField, way != None); Stack.Show(footField, way != None); grid.Rows.Clear(); string wrong = ""; Wall = null; List<string> warn = new List<string>();
            try
            {
                TimberMaterial board = sheet.SelectedItem as TimberMaterial, stud = wood.SelectedItem as TimberMaterial; if (stud == null) throw new ArgumentException("Choose the material of the studs."); int sc = service.SelectedIndex + 1, kind = board == null ? 1 : Creep.KindOf(board.Name); double t = Number(thickness, "The thickness"), shear = Number(g, "The shear modulus"); sheetG = shear;
                nails.Read(board == null ? 600 : board.Rho, stud.Rho, kind, sc, t); nails.Basis.Sheet = board == null ? "own values" : board.Name; nails.Basis.Wood = stud.Name; warn.AddRange(nails.Warnings); if (board != null && board.Unverified) warn.Add("The list marks " + board.Name + " as not checked yet."); if (nails.Use == SlipFor.Final) shear /= 1 + Creep.Of(kind, sc);
                HoldDown foot = new HoldDown(); double v;
                if (way == Typed) foot.Tension = Number(holdK, "The hold-down stiffness") * 1000;
                if (way == Made)
                {
                    Fastener x = holdFastener.SelectedItem as Fastener; double n = Number(holdN, "The number of hold-down fasteners"), d = rod.Text.Trim().Length == 0 ? 0 : Number(rod, "The anchor rod"); foot = HoldDown.From(x, (int)Math.Round(n), stud.Rho, nails.Use, sc, d, d > 0 ? Number(rodLength, "The rod length") : 0);
                    if (x.Type == "Bolt") warn.Add("Bolts have play in their holes, about 1 mm, before they carry. That is not in the stiffness."); if (x.Unverified) warn.Add("The list marks " + x.Id + " as not checked yet.");
                }
                if (way != None && press.Text.Trim().Length > 0) foot.Compression = Number(press, "The compression stiffness") * 1000;
                StudWall w = new StudWall { SheetWidth = Number(sheetWidth, "The sheet width") / 1000, StudSpacing = Number(studs, "The stud spacing") / 1000, T = t, G = shear, K = nails.K * nails.Rows, AtEdges = nails.AtEdges, Inside = nails.Inside, Sides = sides.SelectedIndex + 1, Foot = foot }; w = WallBraceFunction.Sized(w, walls[0]);
                Choice = new BraceChoice { One = shape.SelectedIndex == 1, TensionOnly = shape.SelectedIndex == 2, Foot = way == None ? FootIn.Nowhere : footIn.SelectedIndex == 0 ? FootIn.Brace : FootIn.Springs, Frame = frame.Checked, Width = Number(width, "The stud width"), Depth = Number(depth, "The stud depth"), Material = stud, ServiceClass = sc, RemoveSheet = remove.Checked && walls[0].DomainUid > 0 }; Wall = w;
                nails.Show(grid); grid.Rows.Add("Sheets and their fasteners", (w.Racking / 1000).ToString("0.00"), "kN/mm"); if (way != None) grid.Rows.Add("Hold-down in tension", (foot.Tension / 1000).ToString("0.0"), "kN/mm"); grid.Rows.Add("Whole wall", (w.Total / 1000).ToString("0.00"), "kN/mm"); double k = Choice.Foot == FootIn.Brace ? w.Total : w.Racking;
                grid.Rows.Add("EA of " + (Choice.One ? "the diagonal" : "each diagonal"), (w.EA(k) * (Choice.One || Choice.TensionOnly ? 1 : 0.5)).ToString("0"), "kN"); grid.ClearSelection(); if (walls.Any(x => x.H / x.B > 4)) warn.Add("A wall narrower than a quarter of its height does not count as a shear wall in EN 1995-1-1 9.2.4.2.");
            }
            catch (ArgumentException ex) { wrong = ex.Message; }
            warned = warn; Stack.Show(notice, warn.Count > 0 && wrong.Length == 0); if (warn.Count > 0) notice.Set(string.Join(" ", warn), Tone.Warn); Ok.Enabled = wrong.Length == 0; Outcome = wrong.Length > 0 ? wrong : "10 kN at the top moves this wall " + (10 / Wall.Total * 1000).ToString("0.0") + " mm."; drawing.Invalidate(); share.Invalidate();
        }

        private void Draw(Graphics g, RectangleF r) { if (Wall != null) Shape(g, r, Wall, Choice); }
        internal static Bitmap Picture(StudWall w, BraceChoice c) { return Picture(520, 340, (g, r) => Shape(g, r, w, c)); }
        private static void Shape(Graphics g, RectangleF r, StudWall w, BraceChoice choice)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; float left = 58, right = 74, top = 34, low = 44, k = Math.Min((r.Width - left - right) / (float)w.B, (r.Height - top - low) / (float)w.H), W = (float)w.B * k, H = (float)w.H * k, x0 = left + (r.Width - left - right - W) / 2, y0 = r.Height - low;
            // the sway is drawn to scale among the parts, not in size: the softest wall leans 12 % of its height
            float lean = Math.Min(0.12f, 0.03f + (float)(0.35 / w.Total * 1000 * 0.12)) * H; Func<double, double, PointF> at = (u, z) => new PointF(x0 + (float)u * k + lean * (float)(z / w.H), y0 - (float)z * k), was = (u, z) => new PointF(x0 + (float)u * k, y0 - (float)z * k);
            using (Brush board = new SolidBrush(Color.FromArgb(0xF3, 0xE3, 0xC8))) using (Brush timber = new SolidBrush(Color.FromArgb(0xDD, 0xB2, 0x78))) using (Pen edge = new Pen(Color.FromArgb(0x7A, 0x55, 0x2A), 1)) using (Pen ghost = new Pen(Kit.Edge, 1) { DashStyle = DashStyle.Dash }) using (Pen brace = new Pen(Kit.Orange, 3.4f)) using (Pen thin = new Pen(Kit.Orange, 3.4f) { DashStyle = DashStyle.Dash })
            using (Brush dot = new SolidBrush(Nails)) using (Pen foot = new Pen(Foot, 2.6f)) using (Brush footFill = new SolidBrush(Foot)) using (Brush ink = new SolidBrush(Kit.Ink)) using (Font f = new Font("Segoe UI", 12, GraphicsUnit.Pixel)) using (Pen push = new Pen(Kit.Red, 2.4f) { CustomEndCap = new AdjustableArrowCap(5, 6) }) using (Pen ground = new Pen(Kit.Ink2, 1.4f)) using (StringFormat mid = new StringFormat { Alignment = StringAlignment.Center })
            {
                g.DrawPolygon(ghost, new[] { was(0, 0), was(w.B, 0), was(w.B, w.H), was(0, w.H) }); g.FillPolygon(board, new[] { at(0, 0), at(w.B, 0), at(w.B, w.H), at(0, w.H) }); double s = 0.045;
                Action<double, double, double, double> stick = (u0, z0, u1, z1) => { PointF[] p = { at(u0, z0), at(u1, z0), at(u1, z1), at(u0, z1) }; g.FillPolygon(timber, p); g.DrawPolygon(edge, p); };
                foreach (double u in w.Studs) { double c = Math.Min(Math.Max(u, s / 2), w.B - s / 2); stick(c - s / 2, s, c + s / 2, w.H - s); } stick(0, 0, w.B, s); stick(0, w.H - s, w.B, w.H);
                List<double> cuts = w.Sheets; for (int i = 0; i + 1 < cuts.Count; i++)
                {
                    double b = cuts[i + 1] - cuts[i]; g.DrawPolygon(edge, new[] { at(cuts[i], 0), at(cuts[i + 1], 0), at(cuts[i + 1], w.H), at(cuts[i], w.H) });
                    foreach (double[] p in StudWall.Points(b, w.H, w.AtEdges, w.Inside, w.Studs.Where(u => u > cuts[i] + 1e-6 && u < cuts[i + 1] - 1e-6).Select(u => u - cuts[i]))) { double u = cuts[i] + b / 2 + p[0] * (1 - 0.05 / b), z = w.H / 2 + p[1] * (1 - 0.05 / w.H); PointF q = at(u, z); g.FillEllipse(dot, q.X - 1.7f, q.Y - 1.7f, 3.4f, 3.4f); }
                }
                g.DrawLine(brace, at(0, 0), at(w.B, w.H)); if (!choice.One) g.DrawLine(thin, at(w.B, 0), at(0, w.H)); g.DrawLine(ground, x0 - 26, y0 + 9, x0 + W + 26, y0 + 9); for (float x = x0 - 22; x < x0 + W + 26; x += 11) g.DrawLine(ground, x, y0 + 9, x - 6, y0 + 15);
                if (choice.Foot != FootIn.Nowhere) foreach (float x in new[] { x0 - 7, x0 + W + 7 }) { g.DrawLine(foot, x, y0 - 34, x, y0 + 14); g.DrawLine(foot, x, y0, x + (x < x0 ? 9 : -9), y0); for (int i = 0; i < 3; i++) g.FillEllipse(footFill, x - 3, y0 - 32 + i * 9, 6, 6); }
                PointF t0 = at(0, w.H); g.DrawLine(push, t0.X - 42, t0.Y + 3, t0.X - 6, t0.Y + 3); PointF tr = at(w.B, w.H); g.DrawString((1 / w.Total * 10 * 1000).ToString("0.0") + " mm", f, ink, tr.X + 6, tr.Y - 8); g.DrawString("10 kN", f, ink, t0.X - 50, t0.Y - 18);
                g.DrawString(w.B.ToString("0.00") + " m", f, ink, x0 + W / 2, y0 + 20, mid); g.DrawString(w.H.ToString("0.00") + " m", f, ink, x0 + W + 18, y0 - H / 2);
            }
        }

        private void Share(Graphics g, RectangleF r)
        {
            StudWall w = Wall; if (w == null) return; g.SmoothingMode = SmoothingMode.AntiAlias; double all = 1 / w.Total; float x = 0, width = r.Width - 2; string[] name = { "screws or nails", "sheet", "hold-downs" }; double[] part = { w.FromFasteners, w.FromSheet, w.FromFoot }; Color[] colour = { Nails, Board, Foot };
            using (Font f = new Font("Segoe UI", 12, GraphicsUnit.Pixel)) using (Brush ink = new SolidBrush(Kit.Ink))
            {
                for (int i = 0; i < 3; i++) { float s = (float)(part[i] / all) * width; if (s <= 0) continue; using (Brush b = new SolidBrush(colour[i])) g.FillRectangle(b, x, 4, Math.Max(1, s - 2), 20); x += s; }
                float at = 0; for (int i = 0; i < 3; i++) { string t = name[i] + " " + (part[i] / all * 100).ToString("0") + " %"; using (Brush b = new SolidBrush(colour[i])) g.FillRectangle(b, at, 36, 10, 10); g.DrawString(t, f, ink, at + 14, 32); at += g.MeasureString(t, f).Width + 30; }
            }
        }
    }
}
