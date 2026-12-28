using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using System.Windows.Media.Media3D;
using AxisVM_plugin.Core;
using AxisVM_plugin.Functions;
using Nextra.Report;
using Nextra.Ui;
using Color = System.Windows.Media.Color;

namespace AxisVM_plugin.UI
{
    /// <summary>Walking on a floor of the model: response at every point from the model's own modes, and the floor performance level.</summary>
    internal sealed class FloorVibrationForm : KitForm
    {
        private static readonly Color Grey = Color.FromRgb(0xC4, 0xC8, 0xCE);
        private static readonly Color[] Shades = { Color.FromRgb(0x0B, 0x6B, 0x3A), Color.FromRgb(0x2E, 0x9E, 0x4F), Color.FromRgb(0x7D, 0xC2, 0x55), Color.FromRgb(0xC9, 0xD9, 0x4A), Color.FromRgb(0xF2, 0xC8, 0x0F), Color.FromRgb(0xF0, 0x98, 0x1C), Color.FromRgb(0xE5, 0x6B, 0x1A), Color.FromRgb(0xCF, 0x43, 0x1D), Color.FromRgb(0x9B, 0x1C, 0x1C) };
        private static readonly double[] Damping = { 0.02, 0.025, 0.03, 0.04 };
        private readonly FloorModel model; private readonly Picker masses = new Picker(), sets = new Picker(), level = new Picker(), pace = new Picker(), damping = new Picker(), target = new Picker(), show = new Picker(); private readonly TextBox count = new TextBox { Text = "20" }, span = new TextBox(); private readonly Tick own, homes; private readonly Field setField;
        private readonly View3D view; private readonly DataGridView results, modes; private readonly Notice notice; private readonly KitButton press; private readonly Picker method = new Picker(), use = new Picker(), look = new Picker(), below = new Picker(); private readonly WalkPlot plot = new WalkPlot(178); private readonly Tick play; private readonly Timer clock = new Timer { Interval = 60 }; private readonly List<LoadSpot> pushed = new List<LoadSpot>(); private readonly List<string> left = new List<string>(); private readonly Tick onSheets, onPanels, onSoft; private readonly DataGridView places; private readonly CalcView calc = new CalcView { Height = Kit.S(360), Width = Kit.S(620), BorderStyle = BorderStyle.FixedSingle }; private int picked; private readonly List<int> nodes = new List<int>(); private int clicked = -1; private double phase = Math.PI / 2; private WalkInput walk = new WalkInput(); private bool filling = true, drawn; private List<FloorMode> now = new List<FloorMode>(); private List<int> numbers = new List<int>(); private WalkResult[] at = new WalkResult[0]; private int[] levels = new int[0];
        private readonly MassTable shares = new MassTable(); private bool Ticked { get { return model.Weigh != null && model.Shares.Count > 0; } } internal MassTable Shares { get { return shares; } }
        public string Problem { get; private set; }
        private int worstLevel = -1; internal int WorstLevel { get { return levels.Length == 0 ? -1 : worstLevel; } }
        internal WalkResult[] Response { get { return at; } }
        internal List<FloorMode> Used { get { return now; } }

        public FloorVibrationForm(FloorModel model)
            : base(ModelScene.Icon("FloorVibration"), "Floor vibration", "Does the floor shake too much when somebody walks on it? Green: hardly felt. Yellow: felt a little. Red: people will complain.", 400, 640)
        {
            this.model = model;
            Card a = Step("Modes of the model", "AxisVM calculates how the floor vibrates, with the supports, hinges, columns and beams of your model. This tool adds a walking person and rates every point by Eurocode 5."); setField = a.Put(new Field("Use", sets, null, null, 130, 220)); if (Ticked) masses.Items.Add("The loads ticked below"); foreach (KeyValuePair<string, int> m in model.Masses) masses.Items.Add(m.Key); a.Put(new Field("Masses from", masses, null, null, 130, 220)); if (Ticked) { shares.Fill(model.Shares); Notice hint = new Notice("Tick the loads that lie on the floor. Dead load counts in full, live load with 10 %: people and furniture, EN 1995-1-1:2025, 9.3.1.2. No roof load, snow or wind. Type another % if you want.", Tone.Info); a.Put(shares); a.Put(hint); masses.SelectedIndexChanged += delegate { Stack.Show(shares, masses.SelectedIndex == 0); Stack.Show(hint, masses.SelectedIndex == 0); }; } own = a.Put(new Tick("Add the own weight of the members", "Only when the load does not have it yet.")); a.Put(new Field("Modes to start with", count, null, "More are calculated when this floor needs them.", 130, 110)); if (masses.Items.Count > 0) masses.SelectedIndex = 0;
            KitButton run = new KitButton("Calculate the modes in AxisVM", Look.Quiet); run.Click += delegate { Calculate(); }; a.Put(run); run.Enabled = model.Calculate != null && masses.Items.Count > 0;
            Card b = Step("Floor and walking", null); method.Items.AddRange(new object[] { "Annex E.3, exact", "9.3.2, as in RFEM" }); method.SelectedIndex = 0; b.Put(new Field("Method", method, null, "E.3: steps with four harmonics. 9.3.2: a sine at the lowest frequency and one impulse, and a limit for 1 kN.", 130, 220)); foreach (FloorLevel l in model.Levels) level.Items.Add(l); level.SelectedIndex = 0; b.Put(new Field("Floor", level, null, null, 130, 220)); b.Put(new Field("Span", span, "m", "For how far the resonance builds up while walking.", 130, 110)); pace.Items.AddRange(new object[] { "1.5 Hz: homes, up to 5 m", "2.0 Hz: other uses, 5 to 10 m", "2.5 Hz: more than 10 m" }); pace.SelectedIndex = 0; b.Put(new Field("Walking", pace, null, "How far one can walk without an obstacle.", 130, 220));
            damping.Items.AddRange(new object[] { "2 %: joists", "2.5 %: slab, ribs, concrete", "3 %: joists, floating floor", "4 %: slab, floating floor" }); damping.SelectedIndex = 0; b.Put(new Field("Damping", damping, null, null, 130, 220)); homes = b.Put(new Tick("Several homes in the building", "Then 8 Hz is the least frequency without resonance.")); foreach (string t in TimberSlsMath.Levels) target.Items.Add("Level " + t); target.SelectedIndex = 4;
            use.Items.Add("My own choice"); for (int u = 0; u < 3; u++) for (int c = 0; c < 3; c++) use.Items.Add(FloorModes.Uses[u] + ", " + FloorModes.Choices[c] + ": " + TimberSlsMath.Levels[FloorModes.Last[u][c]]); use.SelectedIndex = 5; b.Put(new Field("Building", use, null, null, 130, 220)); b.Put(new Field("Wanted", target, null, "I is the best, VIII the worst. By use: Table 9.2.", 130, 220)); KitButton help = new KitButton("Which level for which use?", Look.Quiet); help.Click += delegate { using (LevelGuideForm w = new LevelGuideForm()) w.ShowDialog(this); }; b.Put(help);
            use.SelectedIndexChanged += delegate { int i = use.SelectedIndex - 1; if (i < 0 || filling) return; filling = true; target.SelectedIndex = FloorModes.Last[i / 3][i % 3]; homes.Checked = i / 3 == 0; pace.SelectedIndex = i / 3 == 2 ? Math.Max(1, pace.SelectedIndex) : 0; filling = false; Go(); }; target.SelectedIndexChanged += delegate { if (!filling) use.SelectedIndex = 0; };
            press = new KitButton("Deflection under 1 kN", Look.Quiet); press.Click += delegate { Push(); }; press.Enabled = false; Card e = Step("Stiffness: 1 kN on the floor", "How far each place goes down under 1 kN, without creep. Main beams, columns and hinges of the model give way too. AxisVM calculates it with a load case that is taken away again. When the masses come from a combination, calculate the modes again the next time you open this window."); onSheets = e.Put(new Tick("Middle of every surface", model.Sheets.Count == 0 ? "This model has no level surfaces with a mesh." : null)); onPanels = e.Put(new Tick("Middle of every load panel", model.Panels.Count == 0 ? "This model has no level load panels." : "Its 1 kN goes to the two beams beside it, and they move.")); onSoft = e.Put(new Tick("Softest point of every beam and bay", null)); onSheets.Checked = onSheets.Enabled = model.Sheets.Count > 0; onPanels.Enabled = model.Panels.Count > 0; onSoft.Checked = true; e.Put(press);
            Card d = Side.Put(new Card("The floor", null)); d.Put(new Field("Show", show, null, null, 60, 330)); play = d.Put(new Tick("Move it", null)); view = d.Put(new View3D(330)); look.Items.AddRange(new object[] { "Worst point", "Middle of the floor", "Point clicked in the picture" }); look.SelectedIndex = 0; d.Put(new Field("Look at", look, null, null, 60, 330)); places = d.Put(Table(new[] { "1 kN at", "Goes to", "mm", "Limit 9.3.2", "v_rms, mm/s", "Level" }, new[] { 140, 178, 52, 88, 88 }, 200)); Stack.Show(places, false); results = d.Put(Table(new[] { "At this point", "Value", "Limit", "" }, new[] { 300, 120, 120 }, 146)); below.Items.AddRange(new object[] { "Modes", "Velocity after one step", "Acceleration while walking", "Resonance: how fast one walks", "The calculation, step by step" }); below.SelectedIndex = 2; d.Put(new Field("Draw", below, null, null, 60, 330)); d.Put(plot); d.Put(calc); Stack.Show(calc, false); places.SelectionChanged += delegate { if (filling || places.SelectedRows.Count == 0) return; picked = places.SelectedRows[0].Index; filling = true; show.SelectedIndex = show.Items.Count - 1; filling = false; Paint3(); Draw(); }; modes = d.Put(Table(new[] { "Mode", "Hz", "Modal mass, kg", "Part of the floor" }, new[] { 90, 90, 150 }, 178)); notice = d.Put(new Notice("", Tone.Warn));
            sets.SelectedIndexChanged += delegate { Go(); }; level.SelectedIndexChanged += delegate { pushed.Clear(); clicked = -1; FillSpan(); Go(); }; foreach (ComboBox c in new ComboBox[] { pace, damping, target, method, look }) c.SelectedIndexChanged += delegate { Go(); }; homes.CheckedChanged += delegate { Go(); }; span.TextChanged += delegate { Go(); }; show.SelectedIndexChanged += delegate { if (!filling) { Paint3(); Draw(); } }; below.SelectedIndexChanged += delegate { Draw(); }; view.Picked += delegate(int id) { if (id < 1 || id > nodes.Count) return; clicked = nodes[id - 1]; if (look.SelectedIndex == 2) Go(); else look.SelectedIndex = 2; }; clock.Tick += delegate { phase += 0.35; Paint3(); }; play.CheckedChanged += delegate { clock.Enabled = play.Checked && Moving; if (!play.Checked) { phase = Math.PI / 2; Paint3(); } }; FormClosed += delegate { clock.Dispose(); };
            KitButton paper = new KitButton("Report...", Look.Quiet); paper.Click += delegate { if (here < 0 || at.Length == 0) { Outcome = "There is nothing to report yet."; return; } using (ReportForm f = new ReportForm(ModelScene.Icon("FloorVibration"), ReportForm.NameFor(model.Path, "floor-vibration"), null, x => Paper(true))) f.ShowDialog(this); }; AddFooterButton(paper);
            Ok.Text = "Close"; CancelButton = Ok; Stack.Show(Cancel, false); Ok.Click += delegate { DialogResult = DialogResult.OK; }; FillSpan(); FillSets(null); filling = false; Go();
        }
        private static DataGridView Table(string[] names, int[] widths, int height)
        {
            DataGridView g = KitGrid.Style(new DataGridView { ReadOnly = true, AllowUserToAddRows = false, AllowUserToResizeRows = false, MultiSelect = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect, Height = Kit.S(height), Width = Kit.S(620) });
            for (int i = 0; i < names.Length; i++) { g.Columns.Add("c" + i, names[i]); g.Columns[i].SortMode = DataGridViewColumnSortMode.NotSortable; if (i < widths.Length) g.Columns[i].Width = Kit.S(widths[i]); else g.Columns[i].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill; } return g;
        }
        private FloorLevel Level { get { return level.SelectedItem as FloorLevel; } }
        private void FillSpan() { bool was = filling; filling = true; if (Level != null) span.Text = Level.Span.ToString("0.##"); drawn = false; filling = was; }
        private void FillSets(ModeSet chosen) { bool was = filling; filling = true; sets.Items.Clear(); foreach (ModeSet s in model.Sets) sets.Items.Add("Modes of " + s.Name); if (sets.Items.Count > 0) sets.SelectedIndex = chosen == null ? 0 : model.Sets.IndexOf(chosen); Stack.Show(setField, sets.Items.Count > 0); filling = was; }

        internal void Calculate()
        {
            try
            {
                double n = FastenerChoice.Number(count, "How many modes"); Cursor = Cursors.WaitCursor; Outcome = "AxisVM calculates the modes..."; Refresh(); int from = masses.SelectedIndex - (Ticked ? 1 : 0); shares.EndEdit(); ModeSet s = model.Enough(from < 0 ? model.Weigh() : model.Masses[from].Value, (int)Math.Min(200, Math.Max(1, Math.Round(n))), own.Checked, Level, new WalkInput { Fw = 1.5 + 0.5 * pace.SelectedIndex, Simple = method.SelectedIndex == 1 });
                pushed.Clear(); model.Sets.RemoveAll(x => x.Case == s.Case); model.Sets.Insert(0, s); FillSets(s); Go();
            }
            catch (ArgumentException ex) { Outcome = ex.Message; }
            catch (InvalidOperationException ex) { Outcome = ex.Message; }
            finally { Cursor = Cursors.Default; }
        }

        /// <summary>The places with 1 kN, softest first.</summary>
        internal void Where(bool sheets, bool panels, bool soft) { onSheets.Checked = sheets; onPanels.Checked = panels; onSoft.Checked = soft; }
        internal List<LoadSpot> Pushed { get { return pushed; } }
        internal void Method(int i) { method.SelectedIndex = i; }
        internal void Aim(int i) { look.SelectedIndex = i; }
        internal void Below(int i) { below.SelectedIndex = i; }
        internal DataGridView Rows { get { return results; } }
        private bool Moving { get { return show.SelectedIndex > 2 && show.SelectedIndex < 3 + now.Count; } }
        /// <summary>1 kN on the ticked places.</summary>
        internal void Push()
        {
            Cursor = Cursors.WaitCursor; Outcome = "AxisVM calculates the deflections under 1 kN..."; Refresh();
            try { left.Clear(); List<LoadSpot> spots = model.Places(Level, now, onSheets.Checked, onPanels.Checked, onSoft.Checked, left); if (spots.Count == 0) { pushed.Clear(); Go(); Outcome = "There is no place for the 1 kN. " + (left.Count > 0 ? left[0] : "Tick at least one kind of place above."); return; } spots = model.Load(spots); pushed.Clear(); pushed.AddRange(spots); picked = 0; Go(); show.SelectedIndex = show.Items.Count - 1; }
            catch (InvalidOperationException ex) { Outcome = ex.Message; }
            finally { Cursor = Cursors.Default; }
        }

        /// <summary>The point that the table and the line are about.</summary>
        private int Here()
        {
            if (look.SelectedIndex == 2) { int i = Level.Points.IndexOf(clicked); if (i >= 0) return i; }
            if (look.SelectedIndex == 1) { double x = (Level.Points.Max(p => model.Points[p].X) + Level.Points.Min(p => model.Points[p].X)) / 2, y = (Level.Points.Max(p => model.Points[p].Y) + Level.Points.Min(p => model.Points[p].Y)) / 2; return Enumerable.Range(0, at.Length).OrderBy(i => Math.Pow(model.Points[Level.Points[i]].X - x, 2) + Math.Pow(model.Points[Level.Points[i]].Y - y, 2)).First(); }
            return Enumerable.Range(0, at.Length).OrderByDescending(i => levels[i]).ThenByDescending(i => at[i].V).First();
        }
        private int here = -1; private double herePace; private FloorRating rating; private List<string> said = new List<string>();
        internal ReportPaper Paper(bool shot) { return FloorVibrationReport.Build(model, model.Sets[sets.SelectedIndex], Level, walk, rating, target.SelectedIndex, homes.Checked, here, pushed, said.Distinct(), shot ? ReportPaper.Shot(view) : null); }
        /// <summary>The line under the table: with the modes of the part of the floor that the point is in.</summary>
        private void Draw()
        {
            int what = below.SelectedIndex; Stack.Show(modes, what == 0); Stack.Show(plot, what > 0 && what < 4); Stack.Show(calc, what == 4); if (what == 0) return; if (what == 4) { try { calc.Set(here < 0 || at.Length == 0 ? null : Stiff && pushed.Count > 0 ? FloorVibrationReport.Place(model, model.Sets[sets.SelectedIndex], Level, walk, rating, target.SelectedIndex, homes.Checked, pushed[picked]) : Paper(false), "Calculate the modes first."); } catch (InvalidOperationException ex) { calc.Set(null, ex.Message); } return; } if (here < 0 || at.Length == 0) { plot.Curve = null; return; }
            List<FloorMode> live = rating.Near(Level, here, model.Sets[sets.SelectedIndex].TotalMass).Select(i => now[i]).ToList(); if (live.Count == 0) { plot.Curve = null; return; }
            WalkCurve c = what == 1 ? FloorWalk.Step(live, here, walk) : what == 2 ? FloorWalk.Walk(live, here, walk, herePace > 0 ? herePace : walk.Fw) : FloorWalk.Resonance(live, here, walk); if (what == 3) { TimberSlsMath.Table91 lim = new TimberSlsMath.Table91(); double limit = lim.ARmsLim[target.SelectedIndex]; if (!double.IsNaN(limit)) c.Marks.Add(new KeyValuePair<double, string>(limit, "limit " + limit.ToString("0.00"))); } plot.Curve = c;
        }

        private void Go()
        {
            if (filling) return; press.Enabled = false; here = -1; Problem = ""; List<string> warn = new List<string>(model.Notes); results.Rows.Clear(); modes.Rows.Clear(); at = new WalkResult[0]; levels = new int[0]; now = new List<FloorMode>(); numbers = new List<int>();
            try
            {
                if (sets.SelectedIndex < 0) throw new ArgumentException("There are no modes yet. Choose the masses and calculate them."); ModeSet s = model.Sets[sets.SelectedIndex]; WalkInput w = walk = new WalkInput { Zeta = Damping[damping.SelectedIndex], Fw = 1.5 + 0.5 * pace.SelectedIndex, Span = FastenerChoice.Number(span, "The span"), Simple = method.SelectedIndex == 1 };
                FloorRating q = model.Rate(s, Level, w, homes.Checked); rating = q; said = warn; string heavy = model.OwnWeight == null ? "" : model.OwnWeight(s); if (heavy.Length > 0) warn.Add(heavy); now = q.Modes; numbers = q.Numbers; if (now.Count == 0) throw new ArgumentException("No mode moves this floor. Calculate more modes."); double last = s.F.Max(), needs = q.Needs; if (q.Still > 0) warn.Add("No mode moves " + Kit.Count(q.Still, "part", "parts") + " of this floor (grey): held everywhere, or more modes are needed."); if (last < needs && !s.Complete) warn.Add("The modes end at " + last.ToString("0.0") + " Hz, but count up to " + needs.ToString("0.0") + " Hz: calculate more.");
                at = q.At; levels = q.Level; press.Enabled = model.Flex != null; warn.AddRange(left); here = Here(); WalkResult p = at[here]; herePace = p.AtFw;
                double f1 = double.IsNaN(q.F1[here]) ? q.Lowest : q.F1[here]; int t = target.SelectedIndex, all = levels.Max(); TimberSlsMath.Table91 lim = new TimberSlsMath.Table91(); double free = 4 * w.Fw; if (homes.Checked || t <= 1) free = Math.Max(free, 8); bool resonant = f1 < free; double least = t <= lim.LastFixedFrequency ? lim.F1Min : free;
                Action<string, string, string, bool> row = (name, value, limit, ok) => { results.Rows.Add(name, value, limit, limit.Length == 0 ? "" : ok ? "ok" : "no"); if (limit.Length > 0) results.Rows[results.Rows.Count - 1].Cells[3].Style.ForeColor = ok ? Kit.Green : Kit.Red; };
                results.Columns[0].HeaderText = (look.SelectedIndex == 1 ? "In the middle" : look.SelectedIndex == 2 && Level.Points.IndexOf(clicked) == here ? "At the clicked point" : "At the worst point") + ", node " + (Level.Points[here] + 1);
                row("Lowest frequency of this floor", f1.ToString("0.0") + " Hz", "≥ " + least.ToString("0.0") + " Hz", f1 >= least); row("Velocity, v_rms", (p.V * 1000).ToString("0.00") + " mm/s", "≤ " + (lim.VRmsLim[t] * 1000).ToString("0.0") + " mm/s", p.V <= lim.VRmsLim[t]);
                if (resonant) row("Acceleration, a_rms", p.A.ToString("0.000") + " m/s²", double.IsNaN(lim.ARmsLim[t]) ? "no resonance" : "≤ " + lim.ARmsLim[t].ToString("0.00") + " m/s²", !double.IsNaN(lim.ARmsLim[t]) && p.A <= lim.ARmsLim[t]); else row("Acceleration, a_rms", "no resonance", "", true);
                FillPlaces(s, w, lim.WLim(t, w.Span)); if (pushed.Count > 0) { double mm = pushed[0].Mm, most = lim.WLim(t, w.Span); row("Most under 1 kN: " + pushed[0].Name.ToLowerInvariant(), mm.ToString("0.00") + " mm/kN", w.Simple ? "≤ " + most.ToString("0.00") + " mm" : "", mm <= most); if (w.Simple) all = Math.Max(all, FloorModes.Stiff(mm, w.Span)); } else if (w.Simple) row("Deflection under 1 kN", "press the button", "≤ " + lim.WLim(t, w.Span).ToString("0.00") + " mm", false);
                for (int k = 0; k < now.Count; k++) { double top = now[k].Shape.Max(x => Math.Abs(x)); modes.Rows.Add(numbers[k].ToString(), now[k].F.ToString("0.00"), (now[k].Mass / top / top).ToString("0"), (100 * now[k].Mass / top / top / s.TotalMass).ToString("0") + " % of all mass"); } results.ClearSelection(); modes.ClearSelection();
                if (Level.Points.Count < 12) warn.Add("The floor has few points. Mesh its domains, or divide its beams, so that the middle of every span has one."); if (now.Any(k => k.Mass / Math.Pow(k.Shape.Max(x => Math.Abs(x)), 2) < 700 && k.F <= needs)) warn.Add("The walker weighs more than a tenth of a mode's mass; the method is meant for heavier floors, E.3.1.");
                Outcome = (all > 7 ? "This floor reaches no level." : "The floor reaches level " + TimberSlsMath.Levels[all] + (all <= t ? "." : ", you want " + TimberSlsMath.Levels[t] + ".")) + (w.Simple && pushed.Count == 0 ? " The 1 kN is not checked yet." : ""); worstLevel = all;
            }
            catch (ArgumentException ex) { Problem = Outcome = ex.Message; }
            Stack.Show(notice, warn.Count > 0); if (warn.Count > 0) notice.Set(string.Join(" ", warn.Distinct()), Tone.Warn); FillShow(); Paint3(); Draw();
        }

        private bool Stiff { get { return at.Length > 0 && show.SelectedIndex == 3 + now.Count; } }
        internal void PickPlace(int i) { places.ClearSelection(); places.Rows[i].Selected = true; }
        private double allowed;
        /// <summary>The table of the places with 1 kN; a click shows the place.</summary>
        private void FillPlaces(ModeSet s, WalkInput w, double most)
        {
            bool was = filling; filling = true; allowed = most; places.Rows.Clear(); picked = Math.Max(0, Math.Min(picked, pushed.Count - 1)); foreach (LoadSpot x in pushed) { double f; int k; WalkResult r = model.Walk(s, Level, rating, x, w, homes.Checked, out f, out k); int i = places.Rows.Add(x.Name, FloorVibrationReport.Carried(x), x.Mm.ToString("0.00"), "≤ " + most.ToString("0.00"), (r.V * 1000).ToString("0.00"), k < 0 ? "-" : k > 7 ? "none" : TimberSlsMath.Levels[k]); places.Rows[i].Cells[2].Style.ForeColor = x.Mm <= most ? Kit.Green : Kit.Red; }
            places.Height = Kit.S(40) + places.Rows.GetRowsHeight(DataGridViewElementStates.None) > Kit.S(232) ? Kit.S(232) : Kit.S(40) + places.Rows.GetRowsHeight(DataGridViewElementStates.None); Stack.Show(places, pushed.Count > 0); if (pushed.Count > 0) { places.ClearSelection(); places.Rows[picked].Selected = true; } filling = was;
        }

        private void FillShow()
        {
            bool was = filling; filling = true; int had = Math.Max(0, show.SelectedIndex); show.Items.Clear(); show.Items.AddRange(new object[] { "Floor performance level", "Velocity, mm/s", "Acceleration, m/s²" }); for (int k = 0; k < now.Count; k++) show.Items.Add("Mode " + numbers[k] + ", " + now[k].F.ToString("0.00") + " Hz"); if (pushed.Count > 0) show.Items.Add("Deflection under 1 kN, mm/kN"); show.SelectedIndex = Math.Min(had, show.Items.Count - 1); filling = was;
        }
        internal void Choose(int i) { show.SelectedIndex = i; }

        private void Paint3()
        {
            Scene3 s = new Scene3(); if (Level == null) return; Dictionary<int, int> place = new Dictionary<int, int>(); for (int i = 0; i < Level.Points.Count; i++) place[Level.Points[i]] = i; int what = show.SelectedIndex; bool stiff = at.Length > 0 && what == 3 + now.Count, has = at.Length > 0 && !stiff; double[] v = null; double high = 0; Stack.Show(play, Moving); if (!Moving && clock.Enabled) clock.Stop(); else if (Moving && play.Checked && !clock.Enabled) clock.Start();
            if (has)
            {
                if (what == 0) { v = levels.Select(x => (double)x).ToArray(); s.ScaleMin = 0; s.ScaleMax = 8; s.Paint = x => x < -0.5 ? Grey : Shades[Math.Max(0, Math.Min(8, (int)Math.Round(x)))]; foreach (int k in levels.Distinct().OrderBy(x => x)) s.Key.Add(new KeyValuePair<Color, string>(k < 0 ? Grey : Shades[k], k < 0 ? "not rated" : k > 7 ? "no level" : TimberSlsMath.Levels[k])); }
                else { v = what == 1 ? at.Select(x => x.V * 1000).ToArray() : what == 2 ? at.Select(x => x.A).ToArray() : now[what - 3].Shape; if (what > 2) { double top = v.Max(x => Math.Abs(x)); v = v.Select(x => x / top * Math.Sin(phase)).ToArray(); high = 0.12 * Level.Span; s.ScaleMin = -1; s.ScaleMax = 1; s.ScaleTitle = "shape"; } else { s.ScaleMin = 0; s.ScaleMax = Math.Max(v.Max(), 1e-9); s.ScaleTitle = what == 1 ? "v_rms, mm/s" : "a_rms, m/s²"; } }
            }
            else if (stiff) { s.Paint = x => Color.FromRgb(0xDD, 0xE3, 0xEA); s.Key.Add(new KeyValuePair<Color, string>(Shades[1], "up to " + allowed.ToString("0.00") + " mm, " + target.Text)); s.Key.Add(new KeyValuePair<Color, string>(Scene3.Red, "more")); }
            Func<int, Point3D> p = n => { Point3D q = model.Points[n]; int i; if (high > 0 && place.TryGetValue(n, out i)) q.Z += high * v[i]; return q; }; int id = 0; nodes.Clear(); bool sheets = false;
            foreach (int[] f in model.Faces) if (f.All(place.ContainsKey)) { int most = at.Length > 0 ? f.OrderByDescending(n => at[place[n]].V).First() : f[0]; nodes.Add(most); sheets = true; s.Faces.Add(new Face3 { Id = ++id, Corners = f.Select(p).ToArray(), Values = f.Select(n => has ? what == 0 ? f.Max(q => v[place[q]]) : v[place[n]] : 0).ToArray(), Tip = has ? Tip(most, place) : null }); }
            foreach (int[] l in model.Lines) if (l.All(place.ContainsKey)) { int most = at.Length > 0 ? l.OrderByDescending(n => at[place[n]].V).First() : l[0]; nodes.Add(most); s.Bars.Add(new Bar3(++id, p(l[0]), p(l[1])) { Width = 0.05, Depth = 0.05, Values = has && !sheets ? new[] { v[place[l[0]]], v[place[l[1]]] } : null, Tip = has ? Tip(most, place) : null }); }
            if (Level.All) foreach (int[] l in model.Lines) if (!l.All(place.ContainsKey)) s.Bars.Add(new Bar3(-1, model.Points[l[0]], model.Points[l[1]]) { Width = 0.05, Depth = 0.05, Context = true });
            if (stiff) for (int i = 0; i < pushed.Count; i++)
                {
                    LoadSpot x = pushed[i]; Color c = x.Mm <= allowed ? Shades[1] : Scene3.Red; Point3D mid = new Point3D(x.X, x.Y, x.Z); s.Marks.Add(new Mark3 { At = mid, Sign = i == picked ? Sign3.Hinge : Sign3.Dot, Colour = c, Label = i == picked || pushed.Count <= 25 || i < 12 ? x.Mm.ToString("0.00") : null });
                    if (x.Outline != null) s.Plates.Add(new Plate3 { Id = -1, Outline = x.Outline.Select(o => new Point3D(o[0], o[1], o[2] + 0.01)).ToList(), Colour = c, Alpha = (byte)(i == picked ? 110 : 45) }); if (i != picked) continue;
                    s.Arrows.Add(new Arrow3 { At = mid, Direction = new Vector3D(0, 0, -1), PointsAt = true, Metres = 0.16 * Level.Span, Colour = c, Label = "1 kN" }); if (x.Nodes.Length > 1) for (int j = 0; j < x.Nodes.Length; j++) { Point3D b = model.Points[x.Nodes[j]]; s.Arrows.Add(new Arrow3 { At = b, Direction = new Vector3D(0, 0, -1), PointsAt = true, Metres = 0.12 * Level.Span * x.Share[j], Colour = Scene3.Blue, Label = (100 * x.Share[j]).ToString("0") + " %, " + x.NodeMm[j].ToString("0.00") + " mm" }); }
                }
            else if (has && what < 3 && here >= 0) s.Marks.Add(new Mark3 { At = model.Points[Level.Points[here]], Sign = Sign3.Dot, Colour = Scene3.Dark, Label = look.SelectedIndex == 1 ? "middle" : look.SelectedIndex == 2 ? "node " + (Level.Points[here] + 1) : "worst point" });
            System.Diagnostics.Stopwatch took = System.Diagnostics.Stopwatch.StartNew(); view.Show(s, drawn && (view.Moved || play.Checked)); drawn = true; clock.Interval = Math.Max(60, (int)Math.Min(2000, 2 * took.ElapsedMilliseconds));   // a large floor moves in fewer pictures, and the window stays usable
        }
        private string Tip(int node, Dictionary<int, int> place) { WalkResult r = at[place[node]]; int k = levels[place[node]]; return "Node " + (node + 1) + "\n" + (k < 0 ? "no mode moves it" : k > 7 ? "no level" : "level " + TimberSlsMath.Levels[k]) + "\nv_rms " + (r.V * 1000).ToString("0.00") + " mm/s" + (r.A > 0 ? "\na_rms " + r.A.ToString("0.000") + " m/s² at " + r.AtFw.ToString("0.0") + " Hz walking" : ""); }
    }

    /// <summary>Which floor performance level for which use, with the limits: Tables 9.1 and 9.2 of EN 1995-1-1:2025.</summary>
    internal sealed class LevelGuideForm : KitForm
    {
        public LevelGuideForm()
            : base(ModelScene.Icon("FloorVibration"), "Which level for which use?", "Level I is the best and level VIII the worst. Agree on the level with the owner of the building.", 860, 0)
        {
            Card a = Step("Uses, Table 9.2", "Premium: for people who expect more. Standard: what is usual. Base: the least. Your national annex may have other values."); a.Put(Grid(new[] { "Level", "Several homes", "One home", "Office" }, Enumerable.Range(0, 8).Select(k => new[] { TimberSlsMath.Levels[k] }.Concat(Enumerable.Range(0, 3).Select(u => { string c = FloorModes.ChoiceOf(u, k); return c.Length > 0 ? c : "too low"; })).ToArray())));
            TimberSlsMath.Table91 t = new TimberSlsMath.Table91(); Card b = Step("Limits, Table 9.1", "Level IV and below: the limit for 1 kN gets smaller for spans above 3.6 m, down to 0.5 mm. It counts for the method of 9.3.2, not for Annex E.3."); b.Put(Grid(new[] { "Level", "Velocity v_rms", "Acceleration a_rms, with resonance", "Under 1 kN" }, Enumerable.Range(0, 8).Select(k => new[] { TimberSlsMath.Levels[k], (t.VRmsLim[k] * 1000).ToString("0.0") + " mm/s", double.IsNaN(t.ARmsLim[k]) ? "resonance not allowed" : t.ARmsLim[k].ToString("0.00") + " m/s²", t.WLimMax[k].ToString("0.00") + " mm" }).ToArray()));
            Ok.Text = "Close"; CancelButton = Ok; Stack.Show(Cancel, false); Ok.Click += delegate { DialogResult = DialogResult.OK; };
        }
        private static DataGridView Grid(string[] names, IEnumerable<string[]> rows)
        {
            DataGridView g = KitGrid.Style(new DataGridView { ReadOnly = true, AllowUserToAddRows = false, AllowUserToResizeRows = false, Width = Kit.S(800), Height = Kit.S(246) }); foreach (string n in names) { int i = g.Columns.Add(n, n); g.Columns[i].SortMode = DataGridViewColumnSortMode.NotSortable; g.Columns[i].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill; } g.Columns[0].FillWeight = 40; foreach (string[] r in rows) g.Rows.Add(r); g.ClearSelection(); return g;
        }
    }
}
