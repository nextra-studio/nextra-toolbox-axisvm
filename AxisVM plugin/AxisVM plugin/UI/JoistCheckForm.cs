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
    /// <summary>Method and use of the joists; beside it every span with its worst check, the span drawn with its use along the length, and all its checks.</summary>
    internal sealed class JoistCheckForm : KitForm
    {
        private JoistOptions options; private readonly JoistModel model; private bool filling = true; private List<JoistResult> results = new List<JoistResult>();
        private readonly Picker method = new Picker(), service = new Picker(); private readonly TextBox restraint = new TextBox { Text = "300" }, gamma = new TextBox { Text = "1.2" }, endLength = new TextBox { Text = "45" }, innerLength = new TextBox { Text = "89" }, instant = new TextBox { Text = "300" }, final = new TextBox { Text = "250" };
        private readonly Tick stiffeners; private readonly DataGridView loads, spans, rows; private readonly Sketch drawing; private readonly Notice notice; private readonly Words about;

        public JoistCheckForm(JoistModel model) : base(ModelScene.Icon("JoistCheck"), "I-joist check", "Bending, shear, bearing and deflection of the selected I-joists, with k_mod from the shortest load of every combination.", 380, 620)
        {
            this.model = model; Card a = Step("Method", null); method.Items.AddRange(new object[] { "Approval (declared values)", "Eurocode 5, 2025 (8.4.1)" }); method.SelectedIndex = 0; a.Put(new Field("Check with", method, null, null, 130, 210)); about = a.Put(Words.Note("")); a.Put(new Field("γ_M", gamma, null, "For the declared values. See your national annex.", 130, 90));

            Card b = Step("The joists", model.Spans.Count + (model.Spans.Count == 1 ? " span, " : " spans, ") + string.Join(", ", model.Spans.Select(s => s.Joist.Name).Distinct().Take(3)) + "."); service.Items.AddRange(new object[] { "As in the model", "1", "2" }); service.SelectedIndex = 0; b.Put(new Field("Service class", service, null, null, 130, 210));
            b.Put(new Field("Side restraints", restraint, "mm", "Largest distance along the compressed flange.", 130, 110)); b.Put(new Field("Bearing at ends", endLength, "mm", null, 130, 110)); b.Put(new Field("Inner supports", innerLength, "mm", null, 130, 110)); stiffeners = b.Put(new Tick("Web stiffeners at the supports", null));

            Card c = Step("Deflection limits", null); c.Put(new Field("At once, l /", instant, null, null, 130, 90)); c.Put(new Field("Final, l /", final, null, "Cantilevers count twice their length.", 130, 90));

            Card d = Step("Load duration", "Sets k_mod. Read from the load cases of the model where it is given there."); loads = d.Put(KitGrid.Style(new DataGridView { AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false, Width = Kit.S(340), EditMode = DataGridViewEditMode.EditOnEnter }));
            loads.Columns.Add("Load case", "Load case"); loads.Columns[0].ReadOnly = true; loads.Columns[0].Width = Kit.S(170); DataGridViewComboBoxColumn pick = new DataGridViewComboBoxColumn { HeaderText = "Duration", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, FlatStyle = FlatStyle.Flat }; pick.Items.AddRange(DesignCombinations.Names); loads.Columns.Add(pick);
            foreach (DesignCase x in model.Cases.Values.Where(x => x.Load.Role != LoadRole.Ignore)) { int i = loads.Rows.Add(x.Load.Name, DesignCombinations.Names[(int)x.Duration]); loads.Rows[i].Tag = x; } loads.Height = Kit.S(40 + 32 * Math.Min(7, loads.Rows.Count));

            Card e = Side.Put(new Card("Spans", null)); spans = e.Put(Table(new[] { "Span", "Joist", "Governing check", "Use" }, new[] { 120, 130, 240 }, 170)); spans.SelectionChanged += delegate { if (!filling) Detail(); };
            drawing = e.Put(new Sketch(580, 210, Draw)); rows = e.Put(Table(new[] { "Check", "Rule", "Effect", "Resistance", "", "Use" }, new[] { 150, 140, 70, 80, 60 }, 262)); notice = e.Put(new Notice("", Tone.Info));

            foreach (ComboBox p in new[] { method, service }) p.SelectedIndexChanged += delegate { if (!filling) Changed(); }; foreach (TextBox t in new[] { restraint, gamma, endLength, innerLength, instant, final }) t.TextChanged += delegate { if (!filling) Changed(); }; stiffeners.CheckedChanged += delegate { if (!filling) Changed(); };
            loads.CurrentCellDirtyStateChanged += delegate { if (loads.IsCurrentCellDirty) loads.CommitEdit(DataGridViewDataErrorContexts.Commit); }; loads.CellValueChanged += (o, x) => { if (filling || x.RowIndex < 0) return; ((DesignCase)loads.Rows[x.RowIndex].Tag).Duration = (LoadDuration)Array.IndexOf(DesignCombinations.Names, (string)loads.Rows[x.RowIndex].Cells[1].Value); Changed(); };
            KitButton paper = new KitButton("Report...", Look.Quiet); paper.Click += delegate { if (results.Count == 0) { Outcome = "There is nothing to report yet."; return; } using (ReportForm w = new ReportForm(ModelScene.Icon("JoistCheck"), ReportForm.NameFor(model.Path, "i-joist-check"), results.Count > 1 ? "span" : null, Paper)) w.ShowDialog(this); }; AddFooterButton(paper);
            Ok.Text = "Close"; CancelButton = Ok; Stack.Show(Cancel, false); Ok.Click += delegate { DialogResult = DialogResult.OK; }; filling = false; Changed();
        }

        private static DataGridView Table(string[] names, int[] widths, int height)
        {
            DataGridView g = KitGrid.Style(new DataGridView { ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false, MultiSelect = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect, Height = Kit.S(height), Width = Kit.S(580) });
            for (int i = 0; i < names.Length; i++) { g.Columns.Add("c" + i, names[i]); g.Columns[i].SortMode = DataGridViewColumnSortMode.NotSortable; if (i < widths.Length) g.Columns[i].Width = Kit.S(widths[i]); else g.Columns[i].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill; } return g;
        }

        private static Color Tint(double eta) { return double.IsNaN(eta) ? Kit.Edge : eta > 1 ? Kit.Bad : eta > 0.9 ? Kit.Warn : Kit.Ok; }
        private static string Percent(double eta) { return double.IsNaN(eta) ? "open" : (eta * 100).ToString("0") + " %"; }
        private JoistResult Current { get { return spans.CurrentRow == null || spans.CurrentRow.Index >= results.Count ? results.FirstOrDefault() : results[spans.CurrentRow.Index]; } }

        private void Changed()
        {
            JoistOptions o = new JoistOptions { Method = (JoistMethod)method.SelectedIndex, Stiffeners = stiffeners.Checked, ServiceClass = service.SelectedIndex }; options = o; string wrong = ""; List<string> notes = new List<string>(model.Notes); int at = spans.CurrentRow == null ? 0 : spans.CurrentRow.Index;
            about.Text = o.Method == JoistMethod.Approval ? "R_d = k_mod R_k / γ_M with the moment, shear and bearing resistance the approval declares." : "Stresses in flanges, web and glue line against EN 1995-1-1:2025, 8.4.1. Bearing has no rule there and stays with the declared values.";
            try
            {
                o.Restraint = FastenerChoice.Number(restraint, "The distance of the side restraints"); o.GammaM = FastenerChoice.Number(gamma, "γ_M"); o.EndLength = FastenerChoice.Number(endLength, "The bearing length at ends"); o.InnerLength = FastenerChoice.Number(innerLength, "The bearing length at inner supports"); o.Instant = FastenerChoice.Number(instant, "The limit at once"); o.Final = FastenerChoice.Number(final, "The final limit"); results = JoistCheckFunction.Check(model, o, notes);
            }
            catch (ArgumentException ex) { wrong = ex.Message; results = new List<JoistResult>(); }
            filling = true; spans.Rows.Clear(); foreach (JoistResult r in results) { JoistWorst g = r.Governing; int i = spans.Rows.Add(r.Span.Label, r.Span.Joist.Name, g == null ? "" : g.Row.Name + (r.Open ? "; some checks open" : ""), Percent(r.Eta)); spans.Rows[i].Cells[3].Style.ForeColor = Tint(r.Eta); }
            if (spans.Rows.Count > 0) spans.CurrentCell = spans.Rows[Math.Min(at, spans.Rows.Count - 1)].Cells[0]; filling = false; int over = results.Count(r => r.Eta > 1), open = results.Count(r => r.Open);
            Outcome = wrong.Length > 0 ? wrong : (over > 0 ? Kit.Count(over, "span is", "spans are") + " over 100 %. " : "All calculated checks are below 100 %. ") + (open > 0 ? Kit.Count(open, "span has", "spans have") + " checks that could not be done." : "");
            noted = notes; notes.Add("Not checked: web holes, notches, fire, vibration (see the tool Timber SLS), loads hung from the lower flange."); notice.Set(string.Join(" ", notes), Tone.Info); Detail();
        }

        private List<string> noted = new List<string>();
        internal ReportPaper Paper(bool every) { return JoistCheckReport.Build(model, results, options, noted, every); }

        private void Detail()
        {
            rows.Rows.Clear(); JoistResult r = Current; if (r != null) foreach (JoistWorst w in r.Rows)
            {
                string f = w.Row.Ed < 10 ? "0.00" : "0.0"; int i = rows.Rows.Add(w.Row.Name, w.Row.Clause, w.Row.Ed.ToString(f), double.IsNaN(w.Row.Rd) ? "" : w.Row.Rd.ToString("0.0#"), w.Row.Unit, Percent(w.Row.Eta)); rows.Rows[i].Cells[5].Style.ForeColor = Tint(w.Row.Eta);
                string tip = w.Combination + ", x = " + w.X.ToString("0.00") + " m" + (w.Row.Note.Length > 0 ? ". " + w.Row.Note : ""); foreach (DataGridViewCell c in rows.Rows[i].Cells) c.ToolTipText = tip; if (!w.Row.Done) rows.Rows[i].Cells[1].Value = w.Row.Note;
            }
            rows.ClearSelection(); drawing.Invalidate();
        }

        private void Draw(Graphics g, RectangleF area) { Draw(g, area, Current); }
        /// <summary>The drawing of one span for the report, twice as fine as on the screen.</summary>
        internal static Bitmap Picture(JoistResult r) { Bitmap b = new Bitmap(1300, 420); using (Graphics g = Graphics.FromImage(b)) { g.Clear(Color.White); g.ScaleTransform(2, 2); g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias; Draw(g, new RectangleF(0, 0, 650, 210), r); } return b; }
        private static void Draw(Graphics g, RectangleF area, JoistResult r)
        {
            if (r == null) return; JoistSpan s = r.Span; Joist j = s.Joist; g.SmoothingMode = SmoothingMode.AntiAlias; float left = 20, wide = area.Width - 190, top = 34, deep = 44, hf = Math.Max(5, deep * (float)(j.Hf / j.H)); Func<double, float> at = x => left + (float)(x / s.Length) * wide; double most = r.Sag.Select(Math.Abs).DefaultIfEmpty(0).Max(); Func<int, float> sag = i => most > 0 ? (float)(r.Sag[i] / most) * 16 : 0;
            using (Font f = new Font("Segoe UI", 12, GraphicsUnit.Pixel)) using (Brush ink = new SolidBrush(Kit.Ink)) using (Brush faint = new SolidBrush(Kit.Faint)) using (Pen edge = new Pen(Color.FromArgb(0x7A, 0x55, 0x2A), 1)) using (Pen line = new Pen(Kit.Edge, 1)) using (Pen limit = new Pen(Kit.Bad, 1) { DashStyle = DashStyle.Dash }) using (Brush ground = new SolidBrush(Kit.Ink2)) using (StringFormat mid = new StringFormat { Alignment = StringAlignment.Center })
            {
                // the joist, bent as it sags (not to scale), its web coloured by the largest use at each place
                for (int i = 1; i < s.X.Length; i++)
                {
                    if (s.X[i] - s.X[i - 1] < 1e-6) continue; float x0 = at(s.X[i - 1]), x1 = at(s.X[i]), y0 = top + sag(i - 1), y1 = top + sag(i); Color c = Tint(Math.Max(r.Along[i], r.Along[i - 1]));
                    using (Brush web = new SolidBrush(Color.FromArgb(120, c))) g.FillPolygon(web, new[] { new PointF(x0, y0 + hf), new PointF(x1 + 0.5f, y1 + hf), new PointF(x1 + 0.5f, y1 + deep - hf), new PointF(x0, y0 + deep - hf) });
                    using (Brush wood = new SolidBrush(Color.FromArgb(0xDD, 0xB2, 0x78))) foreach (float o in new[] { 0, deep - hf }) { g.FillPolygon(wood, new[] { new PointF(x0, y0 + o), new PointF(x1 + 0.5f, y1 + o), new PointF(x1 + 0.5f, y1 + o + hf), new PointF(x0, y0 + o + hf) }); g.DrawLine(edge, x0, y0 + o, x1, y1 + o); g.DrawLine(edge, x0, y0 + o + hf, x1, y1 + o + hf); }
                }
                foreach (bool end in new[] { false, true }) if (!(end ? s.FreeEnd : s.FreeStart)) { float x = at(end ? s.Length : 0), y = top + deep + 2; g.FillPolygon(ground, new[] { new PointF(x, y), new PointF(x - 8, y + 13), new PointF(x + 8, y + 13) }); }
                g.DrawString(s.Length.ToString("0.00") + " m, final deflection " + most.ToString("0.0") + " mm", f, ink, left + wide / 2, 6, mid);
                // use along the length
                float low = area.Height - 20, high = 74, scale = high / (float)Math.Max(1.1, r.Along.Max() * 1.05); g.DrawLine(line, left, low, left + wide, low); g.DrawLine(limit, left, low - scale, left + wide, low - scale); g.DrawString("100 %", f, faint, left + wide + 4, low - scale - 9);
                for (int i = 1; i < s.X.Length; i++) { float x0 = at(s.X[i - 1]), x1 = at(s.X[i]); if (x1 - x0 < 0.01f) continue; using (Brush b = new SolidBrush(Color.FromArgb(170, Tint(Math.Max(r.Along[i], r.Along[i - 1]))))) g.FillPolygon(b, new[] { new PointF(x0, low), new PointF(x1 + 0.5f, low), new PointF(x1 + 0.5f, low - (float)r.Along[i] * scale), new PointF(x0, low - (float)r.Along[i - 1] * scale) }); }
                g.DrawString("Use along the span, forces and stresses", f, faint, left, low + 2);
                // the section to scale
                float k = Math.Min(110f / (float)j.H, 70f / (float)j.Bf), cx = area.Width - 52, cy = 22, w = (float)j.Bf * k, h = (float)j.H * k, tf = (float)j.Hf * k, tw = Math.Max(2, (float)j.Bw * k);
                using (Brush wood = new SolidBrush(Color.FromArgb(0xDD, 0xB2, 0x78))) using (Brush web = new SolidBrush(Color.FromArgb(0xC0, 0x84, 0x2B))) { g.FillRectangle(web, cx - tw / 2, cy + tf * 0.6f, tw, h - 1.2f * tf); foreach (float y in new[] { cy, cy + h - tf }) { g.FillRectangle(wood, cx - w / 2, y, w, tf); g.DrawRectangle(edge, cx - w / 2, y, w, tf); } }
                g.DrawString(j.Bf.ToString("0") + " x " + j.H.ToString("0"), f, ink, cx, cy + h + 4, mid);
            }
        }
    }
}
