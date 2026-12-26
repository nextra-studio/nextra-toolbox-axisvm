using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using AxisVM_plugin.Core;
using Nextra.Ui;

namespace AxisVM_plugin.UI
{
    /// <summary>Boards above and below the joists of the SLS check: what they are, how they are fixed, and how much stiffer the joist gets.</summary>
    internal sealed class PanelDeckForm : KitForm
    {
        private static readonly Color Board = Color.FromArgb(0xF0, 0xD9, 0xAE), Wood = Color.FromArgb(0xDD, 0xB2, 0x78), Line = Color.FromArgb(0x7A, 0x55, 0x2A);

        /// <summary>The fields of one board.</summary>
        private sealed class BoardCard
        {
            private const string Own = "Own values", OwnK = "Own slip modulus", GluedOn = "Glued, no slip";
            public readonly Tick On; private readonly List<Fastener> all; private readonly Action changed; private bool filling = true; private readonly string name;
            private readonly Picker board = new Picker(), way = new Picker(), hold = new Picker(), size = new Picker(); private readonly TextBox e = new TextBox(), t = new TextBox(), width = new TextBox(), k = new TextBox(), gap = new TextBox(), rows = new TextBox();
            private readonly Field[] body; private readonly Field wayField, sizeField, kField, gapField, rowsField; private double rho = 600;

            public BoardCard(Card c, string name, DeckLayer d, List<TimberMaterial> materials, List<Fastener> all, Action changed)
            {
                this.name = name; this.all = all; this.changed = changed; On = c.Put(new Tick("Board " + name + " the joists", null) { Checked = d.On });
                foreach (TimberMaterial m in materials.Where(m => m.Board).Concat(materials.Where(m => m.Lvl && !m.Board))) board.Items.Add(m); board.Items.Add(Own); way.Items.AddRange(new object[] { "Across the joists", "Along the joists" }); hold.Items.AddRange(new object[] { "Screw", "Nail", OwnK, GluedOn });
                Field b = c.Put(new Field("Board", board, null, null, 130, 220)); wayField = c.Put(new Field("Long side lies", way, null, null, 130, 220)); Field ef = c.Put(new Field("E along the joists", e, "N/mm²", null, 130, 110)), tf = c.Put(new Field("Thickness", t, "mm", null, 130, 110)), wf = c.Put(new Field("Width per joist", width, "mm", "Empty: joist spacing, less what shear lag takes away.", 130, 110)), hf = c.Put(new Field("Held by", hold, null, null, 130, 220));
                sizeField = c.Put(new Field("Size", size, null, null, 130, 220)); kField = c.Put(new Field("K per fastener", k, "N/mm", "In service, K_ser.", 130, 110)); gapField = c.Put(new Field("Distance", gap, "mm", "Between fasteners along the joist.", 130, 110)); rowsField = c.Put(new Field("Rows", rows, null, null, 130, 110)); body = new[] { b, ef, tf, wf, hf };
                Predrilled = d.Predrilled; board.SelectedItem = (object)TimberMaterials.Find(materials, d.Material) ?? (d.Material.Length == 0 ? board.Items[0] : Own); way.SelectedIndex = 0; hold.SelectedItem = d.Glued ? GluedOn : !double.IsNaN(d.Kser) && d.FastenerId.Length == 0 ? OwnK : d.FastenerType; Sizes(); Fastener f = Fasteners.Find(all, d.FastenerId); if (f != null) size.SelectedItem = f;
                t.Text = d.T.ToString("0.#"); width.Text = double.IsNaN(d.Width) ? "" : d.Width.ToString("0"); k.Text = double.IsNaN(d.Kser) ? "" : d.Kser.ToString("0"); gap.Text = d.Spacing.ToString("0"); rows.Text = d.Rows.ToString(); rho = d.Rho; Stiff(); if (d.Material.Length > 0) e.Text = d.E.ToString("0"); filling = false;
                On.CheckedChanged += delegate { changed(); }; board.SelectedIndexChanged += delegate { Stiff(); Tell(); }; way.SelectedIndexChanged += delegate { Stiff(); Tell(); }; hold.SelectedIndexChanged += delegate { Sizes(); Tell(); }; size.SelectedIndexChanged += delegate { Tell(); }; foreach (TextBox x in new[] { e, t, width, k, gap, rows }) x.TextChanged += delegate { Tell(); };
            }
            private readonly bool Predrilled;
            private void Tell() { if (!filling) changed(); }
            private void Stiff() { TimberMaterial m = board.SelectedItem as TimberMaterial; bool was = filling; filling = true; if (m != null) { bool across = m.Board && way.SelectedIndex == 0; e.Text = (across && !double.IsNaN(m.E90) ? m.E90 : m.E).ToString("0"); rho = m.Rho; } filling = was; }
            private void Sizes() { bool was = filling; filling = true; size.Items.Clear(); foreach (Fastener f in all.Where(f => f.Type == (string)hold.SelectedItem)) size.Items.Add(f); if (size.Items.Count > 0) size.SelectedItem = (object)size.Items.Cast<Fastener>().FirstOrDefault(f => f.Id.StartsWith("Screw 4.5x60") || f.Id.StartsWith("Nail 2.8x65")) ?? size.Items[0]; filling = was; }

            public DeckLayer Read(List<string> warn)
            {
                bool on = On.Checked, glued = (string)hold.SelectedItem == GluedOn, own = (string)hold.SelectedItem == OwnK; TimberMaterial m = board.SelectedItem as TimberMaterial; foreach (Field f in body) Stack.Show(f, on); Stack.Show(wayField, on && m != null && m.Board && !double.IsNaN(m.E90)); Stack.Show(sizeField, on && !glued && !own); Stack.Show(kField, on && own); Stack.Show(gapField, on && !glued); Stack.Show(rowsField, on && !glued);
                DeckLayer d = new DeckLayer { On = on }; if (!on) return d; string it = "of the board " + name; d.Material = m == null ? "Own" : m.Name; d.Rho = m == null ? 600 : rho; d.E = FastenerChoice.Number(e, "E " + it); d.T = FastenerChoice.Number(t, "The thickness " + it); d.Width = width.Text.Trim().Length == 0 ? double.NaN : FastenerChoice.Number(width, "The width " + it); d.Glued = glued; d.Predrilled = Predrilled; if (m != null && m.Unverified) warn.Add("The list marks " + m.Name + " as not checked yet.");
                if (glued) return d; d.Spacing = FastenerChoice.Number(gap, "The distance of the fasteners " + it); d.Rows = Math.Max(1, (int)Math.Round(FastenerChoice.Number(rows, "The number of rows " + it))); if (own) { d.FastenerId = ""; d.Kser = FastenerChoice.Number(k, "K " + it); return d; }
                Fastener x = size.SelectedItem as Fastener; if (x == null) throw new ArgumentException("Choose the fasteners " + it + "."); d.FastenerId = x.Id; d.FastenerType = x.Type; d.D = x.D; if (x.L > 0 && x.L < d.T + 6 * x.D) warn.Add(x.Id + " is short for " + d.T.ToString("0.#") + " mm."); return d;
            }
        }

        private readonly Tick use, floor, roof, creep; private readonly BoardCard top, bottom; private readonly Picker joist = new Picker(); private readonly List<DeckJoist> joists; private readonly Sketch picture; private readonly DataGridView grid; private readonly Notice notice; private readonly bool ready;
        public DeckSettings Deck { get; private set; }
        public DeckResult Result { get; private set; }

        public PanelDeckForm(DeckSettings now, List<DeckJoist> joists, List<TimberMaterial> materials, List<Fastener> fasteners)
            : base(ModelScene.Icon("TimberSls"), "Boards on the joists", "Boards held by screws or nails make the joists stiffer. The deflections go down in the same ratio, and the vibration uses the higher EI.", 400, 520)
        {
            this.joists = joists; Card a = Step("Use it", null); use = a.Put(new Tick("Count the boards", "Only when the model has the joists without boards.") { Checked = now.On }); floor = a.Put(new Tick("Floor", null) { Checked = now.Floor }); roof = a.Put(new Tick("Roof", null) { Checked = now.Roof }); creep = a.Put(new Tick("Deflection with the smaller gain after creep", "Boards and fasteners creep more than the joist. The vibration always uses the stiffness at once.") { Checked = now.AfterCreep });
            top = new BoardCard(Step("Above", null), "above", now.Top, materials, fasteners, Changed); bottom = new BoardCard(Step("Below", null), "below", now.Bottom, materials, fasteners, Changed);
            Card d = Side.Put(new Card("Joist and boards", null)); foreach (DeckJoist j in joists) joist.Items.Add(j.Name); if (joist.Items.Count > 0) joist.SelectedIndex = 0; d.Put(new Field("Show for", joist, null, null, 90, 330)); picture = d.Put(new Sketch(480, 220, Draw)); grid = d.Put(KitGrid.Style(new DataGridView { ReadOnly = true, AllowUserToAddRows = false, AllowUserToResizeRows = false, RowHeadersVisible = false, Height = Kit.S(326) }));
            foreach (string t in new[] { "Stiffness", "Value", "Unit" }) grid.Columns.Add(t, t); grid.Columns[0].Width = Kit.S(290); grid.Columns[1].Width = Kit.S(90); grid.Columns[2].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill; notice = d.Put(new Notice("", Tone.Warn)); d.Put(Words.Note("EN 1995-1-1 Annex B. The joints between the boards must pass on their force: glued, or on battens."));
            foreach (CheckBox c in new CheckBox[] { use, floor, roof, creep }) c.CheckedChanged += delegate { Changed(); }; joist.SelectedIndexChanged += delegate { Changed(); }; Ok.Text = "Use"; Ok.Click += delegate { if (Ok.Enabled) DialogResult = DialogResult.OK; }; ready = true; Changed();
        }

        private void Changed()
        {
            if (!ready) return; grid.Rows.Clear(); List<string> warn = new List<string>(); string wrong = ""; Result = null;
            try
            {
                DeckSettings s = new DeckSettings { On = use.Checked, Floor = floor.Checked, Roof = roof.Checked, AfterCreep = creep.Checked, Top = top.Read(warn), Bottom = bottom.Read(warn) }; Deck = s; DeckJoist j = joists.ElementAtOrDefault(joist.SelectedIndex);
                if (!s.Top.On && !s.Bottom.On) throw new ArgumentException("Tick a board above or below."); if (j == null) throw new ArgumentException("Put members into Floor or Roof first."); if (s.On && !s.Floor && !s.Roof) throw new ArgumentException("Tick Floor or Roof."); DeckResult r = PanelDeck.Of(s, j); Result = r;
                Action<string, double, string, string> add = (n, v, f, u) => grid.Rows.Add(n, v.ToString(f), u); add("Joist alone, EI", r.Joist / 1e9, "0", "kNm²"); add("Together with the boards, EI", r.Together / 1e9, "0", "kNm²"); add("If they were glued, EI", r.Rigid / 1e9, "0", "kNm²"); add("Deflection goes down to", 100 / (s.AfterCreep ? r.RatioAfterCreep : r.Ratio), "0", "%");
                foreach (int side in new[] { 0, 1 }) { DeckLayer d = side == 0 ? s.Top : s.Bottom; if (!d.On) continue; string at = side == 0 ? "above" : "below"; add("Board " + at + ": connection works to, γ", (side == 0 ? r.GammaTop : r.GammaBottom) * 100, "0", "%"); add("Board " + at + ": width that works", side == 0 ? r.WidthTop : r.WidthBottom, "0", "mm"); if (!d.Glued) add("Board " + at + ": K_ser per fastener", side == 0 ? r.KTop : r.KBottom, "0", "N/mm"); }
                add("Gain after creep", (r.RatioAfterCreep - 1) * 100, "0", "%"); grid.ClearSelection(); if (!s.AfterCreep && r.Ratio - r.RatioAfterCreep > 0.05 * r.Ratio) warn.Add("After creep the gain is smaller. Tick the box on the left to be on the safe side with the final deflection.");
            }
            catch (ArgumentException ex) { wrong = ex.Message; }
            Stack.Show(notice, warn.Count > 0 && wrong.Length == 0); if (warn.Count > 0) notice.Set(string.Join(" ", warn.Distinct()), Tone.Warn); Ok.Enabled = wrong.Length == 0 || !use.Checked; Outcome = wrong.Length > 0 ? wrong : "EI is " + Result.Ratio.ToString("0.00") + " times that of the joist alone" + (use.Checked ? "." : ". Tick \"Count the boards\" to use it."); picture.Invalidate();
        }

        private void Draw(Graphics g, RectangleF r)
        {
            DeckJoist j = joists.ElementAtOrDefault(joist.SelectedIndex); if (j == null || Result == null) return; g.SmoothingMode = SmoothingMode.AntiAlias; DeckLayer a = Deck.Top, b = Deck.Bottom; double ta = a.On ? a.T : 0, tb = b.On ? b.T : 0, s = j.Spacing * 1000, all = j.H + ta + tb, wide = s * 2 + j.B + 160;
            float k = Math.Min((r.Width - 40) / (float)wide, (r.Height - 92) / (float)all), cx = r.Width / 2, y0 = 40; Func<double, double, double, double, RectangleF> box = (x, y, w, h) => new RectangleF(cx + (float)(x * k), y0 + (float)(y * k), (float)(w * k), (float)(h * k));
            using (Brush fill = new SolidBrush(Board)) using (Brush wood = new SolidBrush(Wood)) using (Brush strong = new SolidBrush(Color.FromArgb(0xE6, 0xB9, 0x5C))) using (Pen edge = new Pen(Line, 1)) using (Pen nail = new Pen(Kit.Blue, 2.2f)) using (Brush ink = new SolidBrush(Kit.Ink)) using (Font f = new Font("Segoe UI", 12, GraphicsUnit.Pixel)) using (Pen dim = new Pen(Kit.Ink2, 1)) using (StringFormat mid = new StringFormat { Alignment = StringAlignment.Center })
            {
                Action<Brush, RectangleF> part = (c, q) => { g.FillRectangle(c, q); g.DrawRectangle(edge, q.X, q.Y, q.Width, q.Height); };
                foreach (double x in new[] { -s, s }) part(wood, box(x - j.B / 2, ta, j.B, j.H)); if (a.On) { part(fill, box(-wide / 2, 0, wide, ta)); part(strong, box(-Result.WidthTop / 2, 0, Result.WidthTop, ta)); } if (b.On) { part(fill, box(-wide / 2, ta + j.H, wide, tb)); part(strong, box(-Result.WidthBottom / 2, ta + j.H, Result.WidthBottom, tb)); } part(wood, box(-j.B / 2, ta, j.B, j.H));
                Action<DeckLayer, bool> pins = (d, up) => { if (!d.On || d.Glued) return; double len = Math.Max(d.T * 2.4, 40), y = up ? 0 : ta + j.H + tb; for (int i = 0; i < d.Rows; i++) { double x = (i - (d.Rows - 1) / 2.0) * j.B / (d.Rows + 1); PointF p = box(x, y, 0, 0).Location, q = box(x, up ? len : y - len, 0, 0).Location; g.DrawLine(nail, p, q); g.DrawLine(nail, p.X - 4, p.Y, p.X + 4, p.Y); } }; pins(a, true); pins(b, false);
                string label = (a.On ? a.T.ToString("0.#") + " mm above" + (a.Glued ? ", glued" : ", every " + a.Spacing.ToString("0") + " mm") : "") + (a.On && b.On ? "      " : "") + (b.On ? b.T.ToString("0.#") + " mm below" + (b.Glued ? ", glued" : ", every " + b.Spacing.ToString("0") + " mm") : ""); g.DrawString(label, f, ink, cx, 8, mid);
                float yd = y0 + (float)(all * k) + 16; PointF l = box(0, 0, 0, 0).Location, e2 = box(s, 0, 0, 0).Location; if (e2.X < r.Width - 6) { g.DrawLine(dim, l.X, yd, e2.X, yd); g.DrawLine(dim, l.X, yd - 4, l.X, yd + 4); g.DrawLine(dim, e2.X, yd - 4, e2.X, yd + 4); g.DrawString(s.ToString("0") + " mm", f, ink, (l.X + e2.X) / 2, yd + 4, mid); } g.DrawString("EI x " + Result.Ratio.ToString("0.00"), f, ink, box(-s / 2, 0, 0, 0).X, yd + 4, mid);
            }
        }
    }
}
